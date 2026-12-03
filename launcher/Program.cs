namespace Clauncher;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var exe = Environment.ProcessPath ?? "";
        Updater.CleanOld(exe);
        if (!args.Contains("--index") && !args.Contains("--no-update")
            && exe.EndsWith("Launcher.exe", StringComparison.OrdinalIgnoreCase)
            && !exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                var current = typeof(Program).Assembly.GetName().Version ?? new Version(0, 0);
                if (Updater.TryUpdate(http, exe, current,
                        v => MessageBox.Show($"Une nouvelle version du launcher ({v}) est disponible. Mettre à jour maintenant ?",
                            "Clauncher", MessageBoxButtons.YesNo) == DialogResult.Yes,
                        CancellationToken.None).GetAwaiter().GetResult())
                {
                    System.Diagnostics.Process.Start(exe, args);
                    return;
                }
            }
            catch { }   // hors ligne, 404, json ou sha invalide : on lance la version actuelle
        }
        var cfg = Config.Load();
        // --play <id> : raccourci bureau ; sinon (pas installée, à mettre à jour…) la fenêtre s'ouvre.
        var play = Array.IndexOf(args, "--play");
        if (play >= 0 && play + 1 < args.Length && Shortcut.Play(cfg, args[play + 1])) return;
        // --index <fichier> : index local, pour tester sans GitHub.
        var i = Array.IndexOf(args, "--index");
        Application.Run(new MainForm(cfg, i >= 0 && i + 1 < args.Length ? args[i + 1] : null));
    }
}
