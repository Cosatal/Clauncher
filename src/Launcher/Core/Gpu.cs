using System.Management;

namespace Clauncher;

public static class Gpu
{
    public static List<string> Names()
    {
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController");
            return Dedicated(s.Get().Cast<ManagementObject>().Select(o => o["Name"] as string).OfType<string>().ToList());
        }
        catch (Exception) { return []; } // WMI indisponible : pas de variante GPU
    }

    /// <summary>
    /// Avec plusieurs cartes, ignore la puce intégrée au processeur (« AMD Radeon(TM) Graphics », « Intel(R) UHD Graphics ») :
    /// le jeu tourne sur la carte dédiée. shortcut: se fie au nom (les cartes dédiées Radeon ont « RX »), à revoir si une recette vise Intel Arc.
    /// </summary>
    public static List<string> Dedicated(List<string> names)
    {
        var dedicated = names.Where(n => !n.Contains("Graphics", StringComparison.OrdinalIgnoreCase) || n.Contains(" RX ", StringComparison.OrdinalIgnoreCase)).ToList();
        return dedicated.Count > 0 ? dedicated : names;
    }

    /// <summary>null = recette sans champ « gpu » ou carte inconnue ; sinon un motif est-il contenu dans un nom de carte ?</summary>
    public static bool? Compatible(Recipe r, IEnumerable<string> gpuNames) =>
        r.Gpu is not { Count: > 0 } || !gpuNames.Any() ? null
        : r.Gpu.Any(m => gpuNames.Any(g => g.Contains(m, StringComparison.OrdinalIgnoreCase)));
}
