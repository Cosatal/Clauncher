using System.ComponentModel;
using System.Diagnostics;

namespace Clauncher;

/// <summary>Outils pour compiler les recettes « build » chez le joueur : Rust (rustup) et MSVC (Build Tools). Installés une fois.</summary>
public static class Toolchain
{
    // Sources officielles uniquement, en HTTPS.
    const string RustupUrl = "https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe";
    const string BuildToolsUrl = "https://aka.ms/vs/17/release/vs_BuildTools.exe";

    public static string CargoBin => Path.Combine(Environment.GetEnvironmentVariable("CARGO_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cargo"), "bin");

    static bool HasRust() => File.Exists(Path.Combine(CargoBin, "cargo.exe"));

    static bool HasMsvc()
    {
        var vswhere = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft Visual Studio\Installer\vswhere.exe");
        if (!File.Exists(vswhere)) return false;
        var psi = new ProcessStartInfo(vswhere, "-products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output.Trim().Length > 0;
    }

    /// <summary>Variables pour lancer cargo même si rustup vient d'être installé (PATH du launcher pas encore à jour).</summary>
    public static Dictionary<string, string> BuildEnv() =>
        // RUSTUP_AUTO_INSTALL : installe la version de Rust demandée par rust-toolchain.toml du projet.
        new() { ["PATH"] = CargoBin + ";" + Environment.GetEnvironmentVariable("PATH"), ["RUSTUP_AUTO_INSTALL"] = "1" };

    public static async Task Ensure(HttpClient http, IProgress<(int Pct, string Text)>? progress, CancellationToken ct)
    {
        if (!HasMsvc())
        {
            progress?.Report((-1, "Installation des outils de compilation Microsoft (une seule fois, 10 à 20 min, environ 5 Go)…"));
            var exe = await Download(http, BuildToolsUrl, "vs_BuildTools.exe", ct);
            int code;
            try
            {
                // Demande les droits administrateur (fenêtre Windows) : obligatoire pour les Build Tools.
                using var p = Process.Start(new ProcessStartInfo(exe,
                    "--quiet --wait --norestart --nocache --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended")
                    { UseShellExecute = true, Verb = "runas" })!;
                await p.WaitForExitAsync(ct);
                code = p.ExitCode;
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new Exception("Installation des outils de compilation annulée : elle a besoin de l'autorisation administrateur.");
            }
            finally { Directory.Delete(Path.GetDirectoryName(exe)!, true); }
            // 3010 = installé, redémarrage conseillé.
            if ((code != 0 && code != 3010) || !HasMsvc())
                throw new Exception($"L'installation des outils de compilation Microsoft a échoué (code {code}).");
        }
        if (!HasRust())
        {
            progress?.Report((-1, "Installation de Rust (une seule fois, quelques minutes)…"));
            var exe = await Download(http, RustupUrl, "rustup-init.exe", ct);
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, "-y --profile minimal --default-toolchain stable")
                    { UseShellExecute = false, CreateNoWindow = true })!;
                await p.WaitForExitAsync(ct);
                if (p.ExitCode != 0 || !HasRust()) throw new Exception($"L'installation de Rust a échoué (code {p.ExitCode}).");
            }
            finally { Directory.Delete(Path.GetDirectoryName(exe)!, true); }
        }
    }

    static async Task<string> Download(HttpClient http, string url, string name, CancellationToken ct)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "clauncher-" + Guid.NewGuid())).FullName;
        var path = Path.Combine(dir, name);
        await using (var src = await http.GetStreamAsync(url, ct))
        await using (var dst = File.Create(path))
            await src.CopyToAsync(dst, ct);
        return path;
    }
}
