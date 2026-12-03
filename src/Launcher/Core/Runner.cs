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
    public static string Play(Entry e, string root, string gameDir, string? profile, IEnumerable<string> allEnvKeys, IEnumerable<string> gpuNames)
    {
        var (r, b) = (e.Recipe, e.Build);
        var dir = Installer.BuildDir(root, e);
        var cmd = Commands.Expand(r.Launch, Path.Combine(dir, r.Get.Exe), gameDir, Environment.ProcessorCount, dir);
        var env = Commands.Env(r, profile, gpuNames);
        var path = NewLogPath(root, r.Id);
        var log = new StreamWriter(path) { AutoFlush = true };
        log.WriteLine($"Recette : {r.Id}\nCommit : {b.Commit}\nCommande : {cmd}\nProfil : {profile ?? r.Profiles.Keys.First()}");
        log.WriteLine("Variables : " + string.Join(" ", env.Select(kv => $"{kv.Key}={kv.Value}")) + "\n");
        try
        {
            var p = Start(cmd, dir, log, null, allEnvKeys, env);
            _ = Task.Run(() => { p.WaitForExit(); p.Dispose(); log.Dispose(); });
        }
        catch { log.Dispose(); throw; }
        return path;
    }
}
