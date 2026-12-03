using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Clauncher;

public enum State { NonInstalle, Installe, MiseAJour }

public static class Installer
{
    public static string BuildDir(string root, Entry e) => Path.Combine(root, "builds", $"{e.Recipe.Id}-{e.Build.Commit[..7]}");

    static IEnumerable<string> Dirs(string root, string id)
    {
        var builds = Path.Combine(root, "builds");
        return Directory.Exists(builds)
            ? Directory.GetDirectories(builds).Where(d => Regex.IsMatch(Path.GetFileName(d), $@"^{Regex.Escape(id)}-[0-9a-f]{{7}}\z"))
            : [];
    }

    static bool Prepared(string dir) => File.Exists(Path.Combine(dir, ".prepared"));

    public static long SizeBytes(string root, string id)
    {
        long total = 0;
        foreach (var dir in Dirs(root, id).Append(SourceDir(root, id)).Where(Directory.Exists))
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                try { total += new FileInfo(file).Length; } catch (FileNotFoundException) { }
        return total;
    }

    public static string? InstalledCommit(string root, string id) =>
        Dirs(root, id).Where(Prepared).Select(Path.GetFileName)
            .Select(name => name![(id.Length + 1)..]).FirstOrDefault();

    public static State GetState(string root, Entry e) =>
        Prepared(BuildDir(root, e)) ? State.Installe
        : Dirs(root, e.Recipe.Id).Any(Prepared) ? State.MiseAJour
        : State.NonInstalle;

    public static string SourceDir(string root, string id) => Path.Combine(root, "sources", id);

    public static void Uninstall(string root, string id, string? keepName = null)
    {
        foreach (var d in Dirs(root, id).Where(d => Path.GetFileName(d) != keepName)) Directory.Delete(d, true);
        if (keepName == null && Directory.Exists(SourceDir(root, id))) Directory.Delete(SourceDir(root, id), true);
    }

    /// <summary>Remplaçable par les tests (évite d'installer Rust et MSVC).</summary>
    public static Func<HttpClient, IProgress<(int Pct, string Text)>?, CancellationToken, Task> EnsureTools = Toolchain.Ensure;

    /// <summary>
    /// Recette « build » : <paramref name="tmp"/> contient la source (zip vérifié). Elle est compilée dans sources\&lt;id&gt;\,
    /// puis <paramref name="tmp"/> ne garde que l'exe, son .pdb, les licences et SOURCE.txt.
    /// </summary>
    static async Task Compile(HttpClient http, Recipe r, JsonElement build, string root, string tmp,
        IProgress<(int Pct, string Text)>? progress, CancellationToken ct)
    {
        var command = build.GetProperty("command").GetString()!;
        var output = build.GetProperty("output").GetString()!;
        // Un dossier par recette : la source est remplacée à chaque mise à jour, target\ est gardé (recompilation plus rapide).
        var src = Path.GetFullPath(SourceDir(root, r.Id));
        Directory.CreateDirectory(src);
        foreach (var d in Directory.GetDirectories(src).Where(d => Path.GetFileName(d) != "target")) Directory.Delete(d, true);
        foreach (var f in Directory.GetFiles(src)) File.Delete(f);
        foreach (var d in Directory.GetDirectories(tmp)) Directory.Move(d, Path.Combine(src, Path.GetFileName(d)));
        foreach (var f in Directory.GetFiles(tmp)) File.Move(f, Path.Combine(src, Path.GetFileName(f)));

        var exeOut = Path.GetFullPath(Path.Combine(src, output));
        if (!exeOut.StartsWith(src + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("get.build.output sort du dossier de compilation.");

        await EnsureTools(http, progress, ct);

        progress?.Report((-1, "Compilation… (10 à 30 min la première fois)"));
        var logPath = Runner.NewLogPath(root, r.Id);
        using (var log = new StreamWriter(logPath) { AutoFlush = true })
        {
            log.WriteLine("> " + command);
            using var p = Runner.Start("cmd /c " + command, src, log, line => progress?.Report((-1, line)), null, Toolchain.BuildEnv());
            try { await p.WaitForExitAsync(ct); }
            catch (OperationCanceledException) { p.Kill(true); throw; }
            if (p.ExitCode != 0) throw new Exception($"La compilation a échoué (code {p.ExitCode}). Détails : {logPath}");
        }
        if (!File.Exists(exeOut)) throw new Exception($"La compilation n'a pas produit {output}.");

        File.Copy(exeOut, Path.Combine(tmp, r.Get.Exe));
        var pdb = Path.ChangeExtension(exeOut, ".pdb");
        if (File.Exists(pdb)) File.Copy(pdb, Path.Combine(tmp, Path.ChangeExtension(r.Get.Exe, ".pdb")));
        foreach (var f in Directory.GetFiles(src).Where(f => Regex.IsMatch(Path.GetFileName(f), @"^(LICENSE|COPYING|SOURCE\.txt)", RegexOptions.IgnoreCase)))
            File.Copy(f, Path.Combine(tmp, Path.GetFileName(f)));
    }

    /// <summary>progress : (pourcentage, texte) ; pourcentage -1 = préparation (durée inconnue).</summary>
    public static async Task<string> Install(HttpClient http, Entry e, string root, string gameDir,
        IProgress<(int Pct, string Text)>? progress, CancellationToken ct,
        IEnumerable<string>? clearKeys = null, IReadOnlyDictionary<string, string>? env = null)
    {
        var (r, b) = (e.Recipe, e.Build);
        var final = BuildDir(root, e);
        Directory.CreateDirectory(Path.GetDirectoryName(final)!);
        var zip = final + ".zip.part";
        var tmp = final + ".tmp";
        var movedFinal = false;
        try
        {
            progress?.Report((0, "Téléchargement…"));
            using (var resp = await http.GetAsync(b.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                var total = resp.Content.Headers.ContentLength ?? b.Size;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(zip);
                var buf = new byte[81920];
                long done = 0;
                for (int n; (n = await src.ReadAsync(buf, ct)) > 0;)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0) progress?.Report(((int)Math.Min(100, done * 100 / total), $"Téléchargement… {done / 1048576} / {total / 1048576} Mo"));
                }
            }

            string hash;
            await using (var f = File.OpenRead(zip)) hash = Convert.ToHexString(await SHA256.HashDataAsync(f, ct)).ToLowerInvariant();
            if (hash != b.Sha256)
                throw new InvalidDataException($"Fichier corrompu ou modifié (SHA-256 attendu {b.Sha256}, obtenu {hash}). Rien n'a été installé.");

            progress?.Report((100, "Extraction…"));
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
            var tmpFull = Path.GetFullPath(tmp) + Path.DirectorySeparatorChar;
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var z in archive.Entries)
                {
                    var dest = Path.GetFullPath(Path.Combine(tmpFull, z.FullName));
                    if (!dest.StartsWith(tmpFull, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Zip refusé : l'entrée « " + z.FullName + " » sort du dossier de la build.");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                    if (z.Name != "") z.ExtractToFile(dest, true);
                }
            if (r.Get.Build is { ValueKind: JsonValueKind.Object } build) await Compile(http, r, build, root, tmp, progress, ct);
            if (!File.Exists(Path.Combine(tmp, r.Get.Exe))) throw new InvalidDataException($"{r.Get.Exe} absent du zip.");
            if (Directory.Exists(final)) Directory.Delete(final, true);
            Directory.Move(tmp, final);
            movedFinal = true;
        }
        finally
        {
            File.Delete(zip);
            if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        }

        if (r.Prepare.Count > 0)
        {
          try
          {
            var logPath = Runner.NewLogPath(root, r.Id);
            using var log = new StreamWriter(logPath) { AutoFlush = true };
            var exe = Path.Combine(final, r.Get.Exe);
            foreach (var template in r.Prepare)
            {
                var cmd = Commands.Expand(template, exe, gameDir, Environment.ProcessorCount, final);
                progress?.Report((-1, "Préparation…"));
                log.WriteLine("> " + cmd);
                using var p = Runner.Start(cmd, final, log, line => progress?.Report((-1, line)), clearKeys, env); // même environnement que « Jouer » (le cache de shaders en dépend)
                try { await p.WaitForExitAsync(ct); }
                catch (OperationCanceledException) { p.Kill(true); throw; }
                if (p.ExitCode != 0) throw new Exception($"La préparation a échoué (code {p.ExitCode}). Détails : {logPath}");
            }
          }
          catch
          {
              if (movedFinal && Directory.Exists(final)) Directory.Delete(final, true);
              throw;
          }
        }
        File.WriteAllText(Path.Combine(final, ".prepared"), DateTime.Now.ToString("o"));

        try { Uninstall(root, r.Id, Path.GetFileName(final)); } // mise à jour : l'ancienne build part
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // encore utilisée : resupprimée à la prochaine install
        return final;
    }
}
