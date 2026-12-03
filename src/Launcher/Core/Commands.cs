using System.Text.RegularExpressions;

namespace Clauncher;

public static class Commands
{
    public static string Expand(string template, string exe, string jeu, int cores, string buildDir) =>
        Regex.Replace(template, @"\{(exe|jeu|cores|build)\}", m => m.Groups[1].Value switch
        {
            "exe" => exe.Contains(' ') ? $"\"{exe}\"" : exe,
            "jeu" => jeu,
            "cores" => cores.ToString(),
            _ => buildDir,
        });

    /// <summary>Premier jeton (guillemets respectés) = programme, le reste = arguments.</summary>
    public static (string File, string Args) Split(string command)
    {
        var c = command.Trim();
        if (c.StartsWith('"') && c.IndexOf('"', 1) is var end and > 0)
            return (c[1..end], c[(end + 1)..].TrimStart());
        var i = c.IndexOfAny([' ', '\t']);
        return i < 0 ? (c, "") : (c[..i], c[(i + 1)..].TrimStart());
    }

    /// <summary>Profil (le premier si inconnu), puis variantes dont un motif gpu est contenu dans un nom de carte.</summary>
    public static Dictionary<string, string> Env(Recipe r, string? profile, IEnumerable<string> gpuNames)
    {
        var env = new Dictionary<string, string>(profile != null && r.Profiles.TryGetValue(profile, out var p) ? p : r.Profiles.Values.First());
        foreach (var v in r.Variants.Where(v => v.Gpu.Any(m => gpuNames.Any(g => g.Contains(m, StringComparison.OrdinalIgnoreCase)))))
            foreach (var (k, val) in v.Env) env[k] = val;
        return env;
    }

    /// <summary>
    /// Dossier de cache d'une recette (« %LOCALAPPDATA%\leonida\cache ») : chemin complet, ou null s'il n'est pas un
    /// sous-dossier de %LOCALAPPDATA% hors de Clauncher (le launcher ne supprime rien d'autre).
    /// </summary>
    public static string? CacheDir(string template, string localAppData)
    {
        if (!template.StartsWith(@"%LOCALAPPDATA%\", StringComparison.OrdinalIgnoreCase)) return null;
        var baseDir = Path.GetFullPath(localAppData).TrimEnd('\\') + "\\";
        var full = Path.GetFullPath(Path.Combine(baseDir, template[15..])).TrimEnd('\\');
        // Au moins deux niveaux (« leonida\cache », pas « leonida » entier, qui garde aussi des données du joueur).
        if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) || !full[baseDir.Length..].Contains('\\')) return null;
        var top = full[baseDir.Length..].Split('\\')[0];
        return top.Equals("Clauncher", StringComparison.OrdinalIgnoreCase) || top.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)
            || top.Equals("Temp", StringComparison.OrdinalIgnoreCase) || top.Equals("Packages", StringComparison.OrdinalIgnoreCase) ? null : full;
    }

    public static HashSet<string> AllEnvKeys(IEnumerable<Recipe> recipes) =>
        recipes.SelectMany(r => r.Profiles.Values.SelectMany(p => p.Keys).Concat(r.Variants.SelectMany(v => v.Env.Keys)))
               .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
