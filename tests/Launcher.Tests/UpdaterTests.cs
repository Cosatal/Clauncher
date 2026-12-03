using System.Net;
using System.Security.Cryptography;
using System.Text;
using Clauncher;
using Xunit;

namespace Launcher.Tests;

public class UpdaterTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("updater-").FullName;
    readonly string exe;
    static readonly byte[] OldExe = Encoding.UTF8.GetBytes("ancien");
    static readonly byte[] NewExe = Encoding.UTF8.GetBytes("nouveau");
    static readonly Version Current = new(1, 0, 0);

    public UpdaterTests()
    {
        exe = Path.Combine(dir, "Launcher.exe");
        File.WriteAllBytes(exe, OldExe);
    }

    public void Dispose() => Directory.Delete(dir, true);

    [Theory]
    [InlineData("1.0.1", true)]
    [InlineData("2.0", true)]
    [InlineData("1.0.0", false)]
    [InlineData("0.9.9", false)]
    [InlineData("pas une version", false)]
    [InlineData("", false)]
    public void IsNewer(string remote, bool expected) => Assert.Equal(expected, Updater.IsNewer(remote, Current));

    static HttpClient Http(string version, string sha) => new(new Fake(new()
    {
        [Updater.JsonUrl] = Encoding.UTF8.GetBytes($$"""{ "version": "{{version}}", "sha256": "{{sha}}" }"""),
        [Updater.ExeUrl] = NewExe,
    }));

    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    [Fact]
    public async Task UpdateReplacesExe()
    {
        Assert.True(await Updater.TryUpdate(Http("1.0.1", Sha(NewExe)), exe, Current, _ => true, default));
        Assert.Equal(NewExe, File.ReadAllBytes(exe));
        Assert.Equal(OldExe, File.ReadAllBytes(exe + ".old"));
        Assert.False(File.Exists(exe + ".new"));
        Updater.CleanOld(exe);
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public async Task BadShaKeepsExe()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Updater.TryUpdate(Http("1.0.1", Sha(OldExe)), exe, Current, _ => true, default));
        Assert.Equal(OldExe, File.ReadAllBytes(exe));
        Assert.False(File.Exists(exe + ".new"));
        Assert.False(File.Exists(exe + ".old"));
    }

    [Fact]
    public async Task DeclinedChangesNothing()
    {
        string? asked = null;
        Assert.False(await Updater.TryUpdate(Http("1.0.1", Sha(NewExe)), exe, Current, v => { asked = v; return false; }, default));
        Assert.Equal("1.0.1", asked);
        Assert.Equal(OldExe, File.ReadAllBytes(exe));
        Assert.Single(Directory.GetFiles(dir));
    }

    [Fact]
    public async Task SameVersionDoesNotAsk()
    {
        Assert.False(await Updater.TryUpdate(Http("1.0.0", Sha(NewExe)), exe, Current, _ => throw new Exception("confirm appelé"), default));
        Assert.Equal(OldExe, File.ReadAllBytes(exe));
        Assert.Single(Directory.GetFiles(dir));
    }

    class Fake(Dictionary<string, byte[]> responses) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(responses.TryGetValue(r.RequestUri!.AbsoluteUri, out var b)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(b) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
