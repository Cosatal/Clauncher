using Clauncher;
using Xunit;

namespace Launcher.Tests;

public class FeaturesTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("clauncher-features-").FullName;
    public void Dispose() => Directory.Delete(root, true);

    static Recipe R(string id, List<string>? caches = null) => new(id, id.ToUpperInvariant(), "P", null, new("o/r", "main"), "MIT",
        new(null, null, "x.exe"), [], "{exe}", new() { ["recommandé"] = [], ["rapide"] = new() { ["A"] = "1" } }, [], null, null, caches);

    [Fact]
    public void Fps_lus_dans_le_titre()
    {
        Assert.Equal(15, Runner.FpsInTitle("Jeu | Leonida 15 fps 66.1 ms/frame 3000 draws/frame"));
        Assert.Equal(12.5, Runner.FpsInTitle("FPS: 0 | 12.5 FPS"));
        Assert.Null(Runner.FpsInTitle("Chargement…"));
    }

    [Fact]
    public void Derniere_partie_mediane_et_logs_d_installation_ignores()
    {
        var logs = Directory.CreateDirectory(Path.Combine(root, "logs")).FullName;
        Assert.Null(Runner.LastFps(root, "mandy-dlss"));
        File.WriteAllText(Path.Combine(logs, "mandy-dlss-20261201-100000.txt"), "Recette : mandy-dlss\n[Clauncher] fps 30\n");
        File.WriteAllText(Path.Combine(logs, "mandy-dlss-20261202-100000.txt"), "Recette : mandy-dlss\nbla 99 fps\n[Clauncher] fps 14\n[Clauncher] fps 16\n[Clauncher] fps 2\n");
        File.WriteAllText(Path.Combine(logs, "mandy-dlss-20261203-100000.txt"), "> leonida.exe shaders\n[Clauncher] fps 99\n"); // installation
        File.WriteAllText(Path.Combine(logs, "mandy-dlss-old-20261204-100000.txt"), "Recette : autre\n[Clauncher] fps 1\n");   // autre recette
        Assert.Equal(14, Runner.LastFps(root, "mandy-dlss"));
    }

    [Fact]
    public void Cache_seulement_sous_localappdata()
    {
        var lad = Path.Combine(root, "lad");
        Assert.Equal(Path.Combine(lad, "leonida", "cache"), Commands.CacheDir(@"%LOCALAPPDATA%\leonida\cache", lad));
        Assert.Null(Commands.CacheDir(@"%LOCALAPPDATA%\leonida", lad));                 // un seul niveau
        Assert.Null(Commands.CacheDir(@"%LOCALAPPDATA%\..\Documents\x", lad));
        Assert.Null(Commands.CacheDir(@"%LOCALAPPDATA%\leonida\..\..\x\y", lad));
        Assert.Null(Commands.CacheDir(@"%LOCALAPPDATA%\Clauncher\builds", lad));
        Assert.Null(Commands.CacheDir(@"%LOCALAPPDATA%\Microsoft\Windows", lad));
        Assert.Null(Commands.CacheDir(@"C:\Windows\Temp", lad));
        Assert.Null(Commands.CacheDir(@"%APPDATA%\x\y", lad));
    }

    [Fact]
    public void Espace_disque_liste_sources_caches_logs_et_restes()
    {
        var lad = Path.Combine(root, "lad");
        Directory.CreateDirectory(Path.Combine(lad, "leonida", "cache"));
        Directory.CreateDirectory(Installer.SourceDir(root, "mandy-main"));
        Directory.CreateDirectory(Path.Combine(root, "builds", "mandy-main-1234567")); // installée : pas proposée
        Directory.CreateDirectory(Path.Combine(root, "builds", "retiree-abcdef0"));
        Directory.CreateDirectory(Path.Combine(root, "logs"));
        var cache = @"%LOCALAPPDATA%\leonida\cache";
        var items = DiskForm.Items(root, [R("mandy-main", [cache]), R("mandy-dlss", [cache, @"%LOCALAPPDATA%\absent\x"])], lad);
        Assert.Equal(
            [Installer.SourceDir(root, "mandy-main"), Path.Combine(lad, "leonida", "cache"), Path.Combine(root, "logs"), Path.Combine(root, "builds", "retiree-abcdef0")],
            items.Select(i => i.Path));
        Assert.Contains("MANDY-MAIN, MANDY-DLSS", items[1].Label);
    }

    [Fact]
    public void Profil_choisi_ou_recommande()
    {
        var cfg = new Config();
        Assert.Equal("recommandé", cfg.Profile(R("a")));
        cfg.Profiles["a"] = "rapide";
        Assert.Equal("rapide", cfg.Profile(R("a")));
        cfg.Profiles["a"] = "supprimé";
        Assert.Equal("recommandé", cfg.Profile(R("a")));
    }
}
