using System.Text.Json;

namespace Clauncher;

public class Config
{
    public string? GameDir { get; set; }
    public Dictionary<string, string> Profiles { get; set; } = [];
    public Dictionary<string, string> Approved { get; set; } = [];
    public Dictionary<string, GraphicsOptions> Graphics { get; set; } = [];

    public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Clauncher");
    static string FilePath => Path.Combine(Root, "config.json");

    public static Config Load()
    {
        try { return JsonSerializer.Deserialize<Config>(File.ReadAllText(FilePath), Catalog.Json) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Root);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Catalog.Json));
    }
}

public class GraphicsOptions
{
    public string Console { get; set; } = "series-x";
    public string Dlss { get; set; } = "off";
    public int FrameGeneration { get; set; }
}

public record GraphicsCapabilities(bool Console, bool Dlss, bool FrameGeneration, string Help);
