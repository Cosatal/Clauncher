using System.Text.Json;
using System.Text.RegularExpressions;

namespace Clauncher;

public record Source(string Repo, string Ref);
public record GetInfo(string? ReleaseAsset, JsonElement? Build, string Exe);
public record Variant(List<string> Gpu, Dictionary<string, string> Env);
public record Display(string? TestedGpu, double Fps, List<string>? Screenshots);
public record Recipe(string Id, string Name, string Project, string? Description, Source Source, string License, GetInfo Get,
    List<string> Prepare, string Launch, Dictionary<string, Dictionary<string, string>> Profiles, List<Variant> Variants, Display? Display, List<string>? Gpu = null, List<string>? Caches = null);
public record BuildInfo(string Tag, string Url, string Sha256, string Commit, DateTimeOffset Date, long Size);
public record Entry(Recipe Recipe, BuildInfo Build);
public record IndexFile(int Version, string? Generated, List<JsonElement>? Builds);

public static class Catalog
{
    public const string CatalogRepo = "Cosatal/launcher-catalog";
    public const string UrlPrefix = $"https://github.com/{CatalogRepo}/releases/download/";
    public const string IndexUrl = UrlPrefix + "index/index.json";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Entrées valides de l'index ; chaque entrée invalide est ignorée avec un message dans <paramref name="errors"/>.</summary>
    public static List<Entry> Parse(string json, List<string> errors)
    {
        IndexFile? index;
        try { index = JsonSerializer.Deserialize<IndexFile>(json, Json); }
        catch (JsonException ex) { errors.Add("index.json illisible : " + ex.Message); return []; }

        var list = new List<Entry>();
        var i = 0;
        foreach (var el in index?.Builds ?? [])
        {
            i++;
            try
            {
                var e = el.Deserialize<Entry>(Json);
                var err = Check(e);
                if (err != null) errors.Add($"Entrée {i} ignorée : {err}");
                else list.Add(e! with { Recipe = e.Recipe with { Prepare = e.Recipe.Prepare ?? [], Variants = e.Recipe.Variants ?? [] } });
            }
            catch (JsonException ex) { errors.Add($"Entrée {i} ignorée : {ex.Message}"); }
        }
        return list;
    }

    static bool Bad(string? s, string pattern) => s == null || !Regex.IsMatch(s, pattern);

    static string? Check(Entry? e)
    {
        if (e?.Recipe == null || e.Build == null) return "recipe ou build manquant";
        var (r, b) = (e.Recipe, e.Build);
        if (Bad(r.Id, @"^[a-z0-9-]+\z")) return "id invalide";
        if (new[] { r.Name, r.Project, r.License, r.Launch, r.Source?.Ref }.Any(string.IsNullOrWhiteSpace)) return "champ obligatoire manquant";
        if (Bad(r.Source!.Repo, @"^[\w.-]+/[\w.-]+\z")) return "source.repo invalide";
        // Nom de fichier simple : l'exe doit rester dans le dossier de la build.
        if (Bad(r.Get?.Exe, @"^[\w-][\w.-]*\z")) return "get.exe invalide";
        if (r.Get!.Build is { } bd && (bd.ValueKind != JsonValueKind.Object
            || !bd.TryGetProperty("command", out var c) || c.ValueKind != JsonValueKind.String
            || !bd.TryGetProperty("output", out var o) || o.ValueKind != JsonValueKind.String)) return "get.build invalide";
        if (r.Profiles == null || r.Profiles.Count == 0 || r.Profiles.Values.Any(p => p == null)) return "profiles manquant";
        if (r.Prepare?.Any(string.IsNullOrWhiteSpace) == true) return "prepare invalide";
        if (r.Variants?.Any(v => v?.Env == null || v.Gpu == null || v.Gpu.Any(string.IsNullOrEmpty)) == true) return "variants invalide";
        if (Bad(b.Sha256, @"^[0-9a-f]{64}\z")) return "sha256 invalide";
        if (Bad(b.Commit, @"^[0-9a-f]{40}\z")) return "commit invalide";
        // Sécurité : on ne télécharge que depuis les releases du dépôt catalogue (AbsoluteUri normalise les "..").
        if (!Uri.TryCreate(b.Url, UriKind.Absolute, out var u) || !u.AbsoluteUri.StartsWith(UrlPrefix, StringComparison.Ordinal))
            return "url hors du dépôt catalogue";
        return null;
    }

    /// <summary>Index distant, relu au plus une fois par heure ; cache si le réseau est KO.</summary>
    public static async Task<List<Entry>> Load(HttpClient http, string root, List<string> errors)
    {
        var cache = Path.Combine(root, "index-cache.json");
        if (!File.Exists(cache) || DateTime.UtcNow - File.GetLastWriteTimeUtc(cache) > TimeSpan.FromHours(1))
        {
            try
            {
                var text = await http.GetStringAsync(IndexUrl);
                JsonDocument.Parse(text).Dispose(); // ne pas écraser un bon cache par une réponse illisible
                Directory.CreateDirectory(root);
                File.WriteAllText(cache, text);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                errors.Add("Catalogue injoignable" + (File.Exists(cache) ? ", utilisation du cache" : "") + " : " + ex.Message);
            }
        }
        return File.Exists(cache) ? Parse(File.ReadAllText(cache), errors) : [];
    }
}
