using System.Security.Cryptography;
using System.Text.Json;

namespace Clauncher;

/// Mise à jour du launcher lui-même depuis la release 'launcher' du catalogue.
public static class Updater
{
    public const string JsonUrl = Catalog.UrlPrefix + "launcher/launcher.json";
    public const string ExeUrl = Catalog.UrlPrefix + "launcher/Launcher.exe";

    public static bool IsNewer(string remote, Version current) =>
        Version.TryParse(remote, out var v) && v > current;

    public static async Task<bool> TryUpdate(HttpClient http, string exePath, Version current, Func<string, bool> confirm, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await http.GetStringAsync(JsonUrl, ct));
        var version = doc.RootElement.GetProperty("version").GetString() ?? "";
        var sha = doc.RootElement.GetProperty("sha256").GetString() ?? "";
        if (!IsNewer(version, current) || !confirm(version)) return false;

        var tmp = exePath + ".new";
        var data = await http.GetByteArrayAsync(ExeUrl, ct);
        await File.WriteAllBytesAsync(tmp, data, ct);
        if (!Convert.ToHexString(SHA256.HashData(data)).Equals(sha, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tmp);
            throw new InvalidDataException("SHA-256 du nouveau launcher invalide");
        }
        // Windows autorise le renommage d'un exe en cours d'exécution, pas son écrasement.
        File.Move(exePath, exePath + ".old", true);
        File.Move(tmp, exePath);
        return true;
    }

    public static void CleanOld(string exePath)
    {
        try { File.Delete(exePath + ".old"); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
