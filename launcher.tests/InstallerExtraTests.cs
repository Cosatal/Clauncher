using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Clauncher;
using Xunit;

namespace Launcher.Tests;

public class InstallerExtraTests
{
    const string Commit = "1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f9a0b";

    sealed class FakeHttp(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }

    static byte[] Zip()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        using (var writer = new StreamWriter(zip.CreateEntry("game.exe").Open())) writer.Write("exe-data");
        return ms.ToArray();
    }

    static Entry EntryFor(byte[] bytes, string commit = Commit)
    {
        var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var json = $$"""
        { "version": 1, "builds": [{ "recipe": {
          "id": "extra-test", "name": "Test", "project": "Projet", "description": "Desc",
          "source": { "repo": "owner/project", "ref": "main" }, "license": "MIT",
          "get": { "releaseAsset": "*.zip", "exe": "game.exe" }, "prepare": [], "launch": "{exe}",
          "profiles": { "default": {} }, "variants": []
        }, "build": { "tag": "test", "url": "https://github.com/Cosatal/launcher-catalog/releases/download/test/test.zip",
          "sha256": "{{sha}}", "commit": "{{commit}}", "date": "2026-12-02T03:00:00Z", "size": {{bytes.Length}} } }] }
        """;
        return Assert.Single(Catalog.Parse(json, []));
    }

    static string TempRoot() => Path.Combine(Path.GetTempPath(), "clauncher-extra-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SizeBytes_et_InstalledCommit_refletent_build_et_sources()
    {
        var bytes = Zip();
        var entry = EntryFor(bytes);
        var root = TempRoot();
        try
        {
            await Installer.Install(new HttpClient(new FakeHttp(bytes)), entry, root, "C:\\Jeux", null, default);
            var buildBytes = Directory.GetFiles(Installer.BuildDir(root, entry)).Sum(f => new FileInfo(f).Length); // game.exe + .prepared
            Directory.CreateDirectory(Installer.SourceDir(root, entry.Recipe.Id));
            File.WriteAllText(Path.Combine(Installer.SourceDir(root, entry.Recipe.Id), "source.dat"), "source");
            Assert.Equal(Commit[..7], Installer.InstalledCommit(root, entry.Recipe.Id));
            Assert.Equal(buildBytes + 6, Installer.SizeBytes(root, entry.Recipe.Id));
            Installer.Uninstall(root, entry.Recipe.Id);
            Assert.Null(Installer.InstalledCommit(root, entry.Recipe.Id));
            Assert.Equal(0, Installer.SizeBytes(root, entry.Recipe.Id));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void Gpu_Compatible_selon_le_champ_gpu_de_la_recette()
    {
        var r = EntryFor(Zip()).Recipe;
        Assert.Null(Gpu.Compatible(r, ["NVIDIA GeForce RTX 4070"]));             // pas de champ gpu
        var amd = r with { Gpu = ["AMD", "Radeon"] };
        Assert.True(Gpu.Compatible(amd, ["AMD Radeon RX 9070 XT"]));
        Assert.False(Gpu.Compatible(amd, ["NVIDIA GeForce RTX 4070"]));
        Assert.Null(Gpu.Compatible(amd, []));                                    // carte inconnue (WMI KO)
    }

    [Fact]
    public void Gpu_Dedicated_ignore_la_puce_integree_si_une_carte_dediee_existe()
    {
        Assert.Equal(["NVIDIA GeForce RTX 4060"], Gpu.Dedicated(["NVIDIA GeForce RTX 4060", "AMD Radeon(TM) Graphics"]));
        Assert.Equal(["AMD Radeon RX 9070 XT"], Gpu.Dedicated(["Intel(R) UHD Graphics 770", "AMD Radeon RX 9070 XT"]));
        Assert.Equal(["AMD Radeon(TM) Graphics"], Gpu.Dedicated(["AMD Radeon(TM) Graphics"])); // seule carte : gardée
    }

    [Fact]
    public async Task Install_annulation_immediate_ne_laisse_aucun_dossier_build()
    {
        var bytes = Zip();
        var entry = EntryFor(bytes);
        var root = TempRoot();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Installer.Install(
                new HttpClient(new FakeHttp(bytes)), entry, root, "C:\\Jeux", null, cts.Token));
            Assert.False(Directory.Exists(Path.Combine(root, "builds", entry.Recipe.Id + "-" + Commit[..7])));
            Assert.Empty(Directory.GetFiles(Path.Combine(root, "builds")));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
