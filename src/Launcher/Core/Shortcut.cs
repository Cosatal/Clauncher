namespace Clauncher;

/// <summary>Raccourci bureau « Jouer à X » : Launcher.exe --play &lt;id&gt;.</summary>
public static class Shortcut
{
    public static string Create(string exe, Recipe r)
    {
        var name = string.Concat(("Jouer à " + r.Name).Split(Path.GetInvalidFileNameChars()));
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var s = shell.CreateShortcut(lnk);
        s.TargetPath = exe;
        s.Arguments = "--play " + r.Id;
        s.WorkingDirectory = Path.GetDirectoryName(exe);
        s.Description = r.Name + " (Clauncher)";
        s.Save();
        return lnk;
    }

    /// <summary>
    /// Lance directement la build installée et attend la fin du jeu (le launcher garde le log ouvert).
    /// false : il faut la fenêtre (pas installée, mise à jour à faire, commit pas encore accepté, dossier du jeu absent).
    /// </summary>
    public static bool Play(Config cfg, string id)
    {
        if (cfg.GameDir == null || !Directory.Exists(cfg.GameDir)) return false;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var errors = new List<string>();
        var entries = Catalog.Load(http, Config.Root, errors).GetAwaiter().GetResult();
        var e = entries.FirstOrDefault(x => x.Recipe.Id == id);
        if (e == null || Installer.GetState(Config.Root, e) != State.Installe || cfg.Approved.GetValueOrDefault(id) != e.Build.Commit) return false;
        try
        {
            var gpus = Gpu.Names();
            var (_, exited) = Runner.Play(e, Config.Root, cfg.GameDir, cfg.Profile(e.Recipe), Commands.AllEnvKeys(entries.Select(x => x.Recipe)), gpus, cfg.Graphics.GetValueOrDefault(e.Recipe.Id));
            exited.Wait();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Clauncher", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        return true;
    }
}
