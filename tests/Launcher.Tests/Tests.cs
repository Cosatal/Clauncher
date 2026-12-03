using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Clauncher;
using Xunit;

namespace Launcher.Tests;

public class Tests
{
    const string Commit = "1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f9a0b";

    static JsonNode Sample(string sha = "") => JsonNode.Parse($$"""
        { "version": 1, "generated": "2026-12-02T03:00:00Z", "builds": [ {
          "recipe": {
            "id": "victory-main", "name": "VIctory (main)", "project": "VIctory", "description": "Build de référence.",
            "source": { "repo": "owner/VIctory", "ref": "main" }, "license": "GPL-3.0",
            "get": { "releaseAsset": "victory-*.zip", "exe": "victory.exe" },
            "prepare": [],
            "launch": "{exe} run \"{jeu}\\America.exe\" --execute",
            "profiles": { "recommandé": { "VICTORY_PROFILE": "fast" }, "qualité": { "VICTORY_PROFILE": "quality" } },
            "variants": [ { "gpu": ["AMD", "Radeon"], "env": { "VICTORY_SHADER_OPT": "59" } } ],
            "display": { "testedGpu": "RTX 3070", "fps": 144 }
          },
          "build": {
            "tag": "victory-main-1a2b3c4",
            "url": "https://github.com/Cosatal/launcher-catalog/releases/download/victory-main-1a2b3c4/victory-main-1a2b3c4.zip",
            "sha256": "{{(sha == "" ? new string('a', 64) : sha)}}", "commit": "{{Commit}}", "date": "2026-12-02T03:00:00Z", "size": 100
          } } ] }
        """)!;

    static (List<Entry> Entries, List<string> Errors) Parse(JsonNode n)
    {
        var errors = new List<string>();
        return (Catalog.Parse(n.ToJsonString(), errors), errors);
    }

    static Entry One(JsonNode n) => Assert.Single(Parse(n).Entries);

    // --- index ---

    [Fact]
    public void Index_valide()
    {
        var (entries, errors) = Parse(Sample());
        Assert.Empty(errors);
        var e = Assert.Single(entries);
        Assert.Equal("victory-main", e.Recipe.Id);
        Assert.Equal("recommandé", e.Recipe.Profiles.Keys.First());
        Assert.Equal(144, e.Recipe.Display!.Fps);
    }

    [Fact]
    public void Index_json_invalide()
    {
        var errors = new List<string>();
        Assert.Empty(Catalog.Parse("{ pas du json", errors));
        Assert.Single(errors);
    }

    [Theory]
    [InlineData("license")]
    [InlineData("launch")]
    [InlineData("profiles")]
    public void Index_champ_obligatoire_manquant(string field)
    {
        var n = Sample();
        n["builds"]![0]!["recipe"]!.AsObject().Remove(field);
        var (entries, errors) = Parse(n);
        Assert.Empty(entries);
        Assert.Single(errors);
    }

    [Theory]
    [InlineData("https://github.com/attaquant/launcher-catalog/releases/download/x/x.zip")]
    [InlineData("https://github.com/Cosatal/launcher-catalog/releases/download/../../../attaquant/r/releases/download/x/x.zip")]
    [InlineData("http://github.com/Cosatal/launcher-catalog/releases/download/x/x.zip")]
    [InlineData("https://evil.com/Cosatal/launcher-catalog/releases/download/x/x.zip")]
    public void Index_url_hors_catalogue_rejetee(string url)
    {
        var n = Sample();
        n["builds"]![0]!["build"]!["url"] = url;
        Assert.Contains("url", Assert.Single(Parse(n).Errors));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Index_sha_mal_forme_rejete(string sha)
    {
        var n = Sample();
        n["builds"]![0]!["build"]!["sha256"] = sha;
        Assert.Contains("sha256", Assert.Single(Parse(n).Errors));
    }

    [Fact]
    public void Index_une_entree_invalide_n_empeche_pas_les_autres()
    {
        var n = Sample();
        var bad = Sample()["builds"]![0]!.DeepClone();
        bad["build"]!["commit"] = "123";
        n["builds"]!.AsArray().Add(bad);
        var (entries, errors) = Parse(n);
        Assert.Single(entries);
        Assert.Single(errors);
    }

    // --- installation ---

    class FakeHttp(byte[] data) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(data) });
    }

    static byte[] Zip(params string[] names)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            foreach (var name in names)
                using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write("contenu");
        return ms.ToArray();
    }

    static string TempRoot() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "clauncher tests " + Guid.NewGuid())).FullName;

    static string Sha(byte[] d) => Convert.ToHexString(SHA256.HashData(d)).ToLowerInvariant();

    [Fact]
    public async Task Install_bon_sha_installe_et_prepare()
    {
        var zip = Zip("victory.exe", "LICENSE", "SOURCE.txt");
        var n = Sample(Sha(zip));
        n["builds"]![0]!["recipe"]!["prepare"] = new JsonArray("cmd /c echo pret {cores}");
        var e = One(n);
        var root = TempRoot();
        var dir = await Installer.Install(new HttpClient(new FakeHttp(zip)), e, root, @"C:\Jeux\America", null, default);
        Assert.Equal(Path.Combine(root, "builds", "victory-main-1a2b3c4"), dir);
        Assert.True(File.Exists(Path.Combine(dir, "victory.exe")));
        Assert.True(File.Exists(Path.Combine(dir, ".prepared")));
        Assert.Equal(State.Installe, Installer.GetState(root, e));
        Assert.Contains("pret", File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(root, "logs")))));
        Assert.Empty(Directory.GetFiles(Path.Combine(root, "builds"))); // pas de .zip.part qui traîne

        // Nouveau commit : MiseAJour, puis l'ancienne build est supprimée après installation.
        var e2 = e with { Build = e.Build with { Commit = "ffffff" + Commit[6..] } };
        Assert.Equal(State.MiseAJour, Installer.GetState(root, e2));
        await Installer.Install(new HttpClient(new FakeHttp(zip)), e2, root, @"C:\Jeux\America", null, default);
        Assert.Equal(["victory-main-ffffff4"], Directory.GetDirectories(Path.Combine(root, "builds")).Select(Path.GetFileName));
        Directory.Delete(root, true);
    }

    [Fact]
    public async Task Install_mauvais_sha_rien_installe()
    {
        var zip = Zip("victory.exe");
        var root = TempRoot();
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() =>
            Installer.Install(new HttpClient(new FakeHttp(zip)), One(Sample()), root, "C:\\Jeux", null, default));
        Assert.Contains("SHA-256", ex.Message);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, "builds")));
        Directory.Delete(root, true);
    }

    [Fact]
    public async Task Install_zip_qui_sort_du_dossier_refuse()
    {
        var zip = Zip("victory.exe", "../evil.txt");
        var root = TempRoot();
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Installer.Install(new HttpClient(new FakeHttp(zip)), One(Sample(Sha(zip))), root, "C:\\Jeux", null, default));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(root, "builds")));
        Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
        Directory.Delete(root, true);
    }

    [Fact]
    public async Task Install_recette_build_compile_la_source()
    {
        var zip = Zip("LICENSE", "SOURCE.txt", "src/main.rs");
        var n = Sample(Sha(zip));
        n["builds"]![0]!["recipe"]!["get"] = JsonNode.Parse("""{ "build": { "command": "copy LICENSE built.exe", "output": "built.exe" }, "exe": "victory.exe" }""");
        var e = One(n);
        var root = TempRoot();
        var tools = 0;
        Installer.EnsureTools = (_, _, _) => { tools++; return Task.CompletedTask; };
        try
        {
            var dir = await Installer.Install(new HttpClient(new FakeHttp(zip)), e, root, "C:\\Jeux", null, default);
            Assert.Equal(1, tools);
            Assert.Equal(new[] { "LICENSE", "SOURCE.txt", "victory.exe", ".prepared" }.Order(), Directory.GetFiles(dir).Select(Path.GetFileName).Order());
            Assert.True(File.Exists(Path.Combine(Installer.SourceDir(root, "victory-main"), "src", "main.rs")));
            Assert.Equal(State.Installe, Installer.GetState(root, e));

            Installer.Uninstall(root, "victory-main");
            Assert.False(Directory.Exists(Installer.SourceDir(root, "victory-main")));
        }
        finally { Installer.EnsureTools = Toolchain.Ensure; Directory.Delete(root, true); }
    }

    [Fact]
    public void Index_build_sans_commande_rejete()
    {
        var n = Sample();
        n["builds"]![0]!["recipe"]!["get"] = JsonNode.Parse("""{ "build": { "output": "x.exe" }, "exe": "victory.exe" }""");
        Assert.Contains("get.build", Assert.Single(Parse(n).Errors));
    }

    // --- commandes ---

    [Fact]
    public void Expand_et_Split_avec_espaces()
    {
        var r = One(Sample()).Recipe;
        var cmd = Commands.Expand(r.Launch, @"C:\Users\Jean Dupont\Clauncher\builds\v\victory.exe", @"D:\Mes Jeux\America", 8, @"C:\b");
        Assert.Equal(@"""C:\Users\Jean Dupont\Clauncher\builds\v\victory.exe"" run ""D:\Mes Jeux\America\America.exe"" --execute", cmd);
        var (file, args) = Commands.Split(cmd);
        Assert.Equal(@"C:\Users\Jean Dupont\Clauncher\builds\v\victory.exe", file);
        Assert.Equal(@"run ""D:\Mes Jeux\America\America.exe"" --execute", args);

        Assert.Equal(@"C:\b\victory.exe --jobs 8 C:\b", Commands.Expand("{exe} --jobs {cores} {build}", @"C:\b\victory.exe", "", 8, @"C:\b"));
        Assert.Equal(("victory.exe", "a b"), Commands.Split("  victory.exe a b"));
        Assert.Equal(("victory.exe", ""), Commands.Split("victory.exe"));
    }

    [Fact]
    public void Env_selon_carte_et_profil()
    {
        var r = One(Sample()).Recipe;
        var nvidia = Commands.Env(r, null, ["NVIDIA GeForce RTX 3070"]);
        Assert.Equal("fast", nvidia["VICTORY_PROFILE"]);
        Assert.False(nvidia.ContainsKey("VICTORY_SHADER_OPT"));

        var amd = Commands.Env(r, "recommandé", ["Intel(R) UHD Graphics", "AMD Radeon RX 6800"]);
        Assert.Equal("59", amd["VICTORY_SHADER_OPT"]);

        Assert.Equal("quality", Commands.Env(r, "qualité", [])["VICTORY_PROFILE"]);
        Assert.Equal("fast", Commands.Env(r, "profil supprimé", [])["VICTORY_PROFILE"]);
        Assert.Equal(["VICTORY_PROFILE", "VICTORY_SHADER_OPT"], Commands.AllEnvKeys([r]).Order());
    }
}
