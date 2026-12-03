using System.Diagnostics;

namespace Clauncher;

public static class Runner
{
    public static string NewLogPath(string root, string id)
    {
        var dir = Directory.CreateDirectory(Path.Combine(root, "logs")).FullName;
        return Path.Combine(dir, $"{id}-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
    }

    /// <summary>Démarre la commande, stdout/stderr vers <paramref name="log"/> (et <paramref name="onLine"/>).</summary>
    public static Process Start(string command, string cwd, StreamWriter log, Action<string>? onLine = null,
        IEnumerable<string>? clearKeys = null, IReadOnlyDictionary<string, string>? env = null)
    {
        var (file, args) = Commands.Split(command);
        var psi = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false, WorkingDirectory = cwd, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var k in clearKeys ?? []) psi.Environment.Remove(k);
        foreach (var (k, v) in env ?? new Dictionary<string, string>()) psi.Environment[k] = v;

        var p = new Process { StartInfo = psi };
        DataReceivedEventHandler h = (_, e) =>
        {
            if (e.Data == null) return;
            lock (log) log.WriteLine(e.Data);
            onLine?.Invoke(e.Data);
        };
        p.OutputDataReceived += h;
        p.ErrorDataReceived += h;
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        return p;
    }

    /// <summary>Lance la build installée ; renvoie le chemin du log.</summary>
    public static string Play(Entry e, string root, string gameDir, string? profile, IEnumerable<string> allEnvKeys, IEnumerable<string> gpuNames,
        GraphicsOptions? graphics = null)
    {
        var (r, b) = (e.Recipe, e.Build);
        var dir = Installer.BuildDir(root, e);
        var env = Commands.Env(r, profile, gpuNames);
        var cmd = Commands.Expand(r.Launch, Path.Combine(dir, r.Get.Exe), gameDir, Environment.ProcessorCount, dir);
        if (graphics != null && IsLeonida(r)) cmd = LeonidaCommand(root, r.Id, gameDir, graphics, env);
        else if (graphics != null && r.Source.Repo.Equals("tyr0nsur/Darner", StringComparison.OrdinalIgnoreCase))
        {
            cmd = cmd.Replace("--console series-s", "--console " + graphics.Console, StringComparison.OrdinalIgnoreCase);
            env["DARNER_MENU_DLSS"] = graphics.FrameGeneration > 0 && graphics.Dlss == "off" ? "quality" : graphics.Dlss switch { "ultra" => "ultraperformance", var mode => mode };
            env["DARNER_MENU_FRAMEGEN"] = graphics.FrameGeneration.ToString();
            env["DARNER_MENU_CONSOLE"] = graphics.Console;
        }
        else if (graphics != null && r.Launch.Contains("--console series-s", StringComparison.OrdinalIgnoreCase))
            cmd = cmd.Replace("--console series-s", "--console " + graphics.Console, StringComparison.OrdinalIgnoreCase);
        var path = NewLogPath(root, r.Id);
        var log = new StreamWriter(path) { AutoFlush = true };
        log.WriteLine($"Recette : {r.Id}\nCommit : {b.Commit}\nCommande : {cmd}\nProfil : {profile ?? r.Profiles.Keys.First()}");
        if (graphics != null)
            log.WriteLine($"Graphismes : Series {(graphics.Console == "series-s" ? "S" : "X")}, DLSS {graphics.Dlss}, Frame Generation {(graphics.FrameGeneration == 0 ? "désactivée" : graphics.FrameGeneration + "x")}");
        log.WriteLine("Variables : " + string.Join(" ", env.Select(kv => $"{kv.Key}={kv.Value}")) + "\n");
        try
        {
            var p = Start(cmd, dir, log, null, allEnvKeys, env);
            _ = Task.Run(() => { p.WaitForExit(); p.Dispose(); log.Dispose(); });
        }
        catch { log.Dispose(); throw; }
        return path;
    }

    public static bool IsLeonida(Recipe recipe) => recipe.Source.Repo.Equals("ProjectLeonida/mandy", StringComparison.OrdinalIgnoreCase);

    static string LeonidaCommand(string root, string id, string gameDir, GraphicsOptions options, Dictionary<string, string> env)
    {
        var script = Path.Combine(Installer.SourceDir(root, id), "scripts", "play-d3d12.ps1");
        if (!File.Exists(script)) throw new FileNotFoundException("Le script de lancement de cette build est introuvable.", script);

        var dlss = options.FrameGeneration > 0 && options.Dlss == "off" ? "quality" : options.Dlss;
        if (dlss == "off") env.Remove("LEONIDA_UPSCALE");
        else env["LEONIDA_UPSCALE"] = "dlss";

        var args = new List<string> { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Quote(script), "-Game", Quote(gameDir) };
        if (options.Console == "series-s") args.Add("-SeriesS");
        if (dlss == "off") args.Add("-NoDlss");
        else args.AddRange(["-Dlss", dlss]);
        if (options.FrameGeneration is >= 2 and <= 6) args.AddRange(["-FrameGen", options.FrameGeneration.ToString()]);
        else args.Add("-NoFrameGen");
        return "powershell.exe " + string.Join(" ", args);
    }

    static string Quote(string value) => "\"" + value + "\"";
}
