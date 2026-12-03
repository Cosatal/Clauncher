namespace Clauncher;

/// <summary>Espace disque : sources compilées, caches déclarés par les recettes, logs, restes de builds retirées.</summary>
public class DiskForm : Form
{
    static readonly Color Night = Color.FromArgb(20, 12, 38), PanelBg = Color.FromArgb(34, 22, 62),
        Pink = Color.FromArgb(255, 46, 136), Text1 = Color.FromArgb(245, 240, 255);

    public record Item(string Label, string Path, string Note);

    /// <summary>Ce qui peut être supprimé sans casser une build installée.</summary>
    public static List<Item> Items(string root, IEnumerable<Recipe> recipes, string localAppData)
    {
        var list = new List<Item>();
        var known = recipes.ToList();
        foreach (var r in known)
        {
            var src = Installer.SourceDir(root, r.Id);
            if (Directory.Exists(src)) list.Add(new($"Sources compilées : {r.Name}", src, "la prochaine mise à jour recompile tout"));
        }
        foreach (var dir in known.SelectMany(r => r.Caches ?? []).Select(c => Commands.CacheDir(c, localAppData)).OfType<string>()
                     .Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            var users = string.Join(", ", known.Where(r => (r.Caches ?? []).Any(c => string.Equals(Commands.CacheDir(c, localAppData), dir, StringComparison.OrdinalIgnoreCase))).Select(r => r.Name));
            list.Add(new($"Cache : {users}", dir, "refait au prochain lancement (plus lent la première fois)"));
        }
        var logs = Path.Combine(root, "logs");
        if (Directory.Exists(logs)) list.Add(new("Logs", logs, "les fps de la dernière partie sont lus dedans"));
        var ids = known.Select(r => r.Id).ToHashSet();
        foreach (var sub in new[] { "builds", "sources" })
        {
            var dir = Path.Combine(root, sub);
            if (!Directory.Exists(dir)) continue;
            foreach (var d in Directory.GetDirectories(dir))
            {
                var name = Path.GetFileName(d);
                var id = sub == "builds" ? System.Text.RegularExpressions.Regex.Replace(name, @"-[0-9a-f]{7}(\.tmp)?\z", "") : name;
                if (!ids.Contains(id)) list.Add(new($"Reste d'une build retirée du catalogue : {name}", d, ""));
            }
        }
        return list;
    }

    public static long DirBytes(string dir)
    {
        long total = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                try { total += new FileInfo(f).Length; } catch (IOException) { }
        }
        catch (IOException) { }
        return total;
    }

    public DiskForm(string root, IEnumerable<Recipe> recipes, Func<long, string> format)
    {
        Text = "Espace disque";
        Size = new(760, 420);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Night; ForeColor = Text1; Font = new Font("Segoe UI", 9.5f);
        var view = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true,
            BackColor = PanelBg, ForeColor = Text1, BorderStyle = BorderStyle.None,
        };
        view.Columns.Add("Élément", 330); view.Columns.Add("Taille", 80); view.Columns.Add("Si supprimé", 320);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = PanelBg, Padding = new(10) };
        var delete = new Button { Text = "Supprimer la sélection", Dock = DockStyle.Left, Width = 190, FlatStyle = FlatStyle.Flat, BackColor = Pink, ForeColor = Color.White };
        delete.FlatAppearance.BorderSize = 0;
        var total = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, ForeColor = Text1 };
        bottom.Controls.Add(total); bottom.Controls.Add(delete);
        Controls.Add(view); Controls.Add(bottom);

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        async Task Fill()
        {
            view.Items.Clear();
            total.Text = "Calcul…";
            var rows = await Task.Run(() => Items(root, recipes, localAppData).Select(i => (Item: i, Bytes: DirBytes(i.Path))).ToList());
            foreach (var (item, bytes) in rows)
                view.Items.Add(new ListViewItem([item.Label, format(bytes), item.Note]) { Tag = item.Path, ToolTipText = item.Path });
            view.ShowItemToolTips = true;
            total.Text = "Total : " + format(rows.Sum(r => r.Bytes));
        }
        Shown += async (_, _) => await Fill();
        delete.Click += async (_, _) =>
        {
            var paths = view.CheckedItems.Cast<ListViewItem>().Select(i => (string)i.Tag!).ToList();
            if (paths.Count == 0) return;
            if (MessageBox.Show(this, "Supprimer définitivement :\n\n" + string.Join("\n", paths), "Espace disque", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            var errors = new List<string>();
            foreach (var p in paths)
                try { Directory.Delete(p, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { errors.Add($"{p} : {ex.Message} (jeu ou installation en cours ?)"); }
            if (errors.Count > 0) MessageBox.Show(this, string.Join("\n", errors), "Espace disque", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await Fill();
        };
    }
}
