using System.Diagnostics;

namespace Clauncher;

public class MainForm : Form
{
    readonly Config cfg;
    readonly string? indexFile;
    readonly HttpClient http = new();
    readonly List<string> gpus = Gpu.Names();
    readonly FlowLayoutPanel list = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(6) };
    readonly SearchBox searchBox = new("Rechercher une build…") { Size = new(230, 32), Margin = new(0, 0, 14, 0) };
    TextBox search => searchBox.Box;
    readonly NeonButton updateAll = new("⟳  TOUT METTRE À JOUR", Theme.Orange) { Height = 32, Margin = new(14, 0, 0, 0) };
    readonly ToolTip tips = new();
    readonly Dictionary<string, Func<Task>> installers = [];
    string filter = "Toutes";
    List<Entry> entries = [];

    // Palette « Miami » : nuit violette, coucher de soleil rose-orange, néons cyan (voir Theme).
    static readonly Color Night = Theme.Night, CardBg = Theme.CardBg, Pink = Theme.Pink, Orange = Theme.Orange, Cyan = Theme.Cyan,
        Text1 = Theme.Text1, Muted = Theme.Muted;

    public MainForm(Config cfg, string? indexFile)
    {
        (this.cfg, this.indexFile) = (cfg, indexFile);
        Text = "Clauncher";
        ClientSize = new(780, 640);
        MinimumSize = new(600, 400);
        BackColor = Night;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.5f);
        list.BackColor = Night;
        list.Padding = new(14, 10, 14, 10);
        list.SizeChanged += (_, _) => { foreach (Control c in list.Controls) c.Width = CardWidth; };
        Controls.Add(list);
        Controls.Add(FilterBar()); // Dock.Top : le dernier ajouté passe au-dessus
        Controls.Add(Header());
        HandleCreated += (_, _) => { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int)); }; // barre de titre sombre
        // Shown (pas avant) : la fenêtre existe, le choix du dossier s'ouvre par-dessus au lieu d'être invisible.
        Shown += async (_, _) => { if (AskGameDir()) await LoadIndex(); else Close(); };
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    int CardWidth => list.ClientSize.Width - list.Padding.Horizontal - 8;

    Control FilterBar()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, BackColor = Night, Padding = new(14, 12, 14, 6), WrapContents = false };
        bar.Controls.Add(searchBox);
        search.TextChanged += (_, _) => ApplyFilters();
        foreach (var name in new[] { "Toutes", "Compatibles", "Installées" })
        {
            var button = new NeonButton(name, Cyan, ButtonKind.Outline) { AutoSize = true, Height = 32, Radius = 16, Margin = new(0, 0, 8, 0), Selected = name == filter };
            button.Click += (_, _) =>
            {
                filter = name;
                foreach (var other in bar.Controls.OfType<NeonButton>().Where(x => x != updateAll)) other.Selected = other == button;
                ApplyFilters();
            };
            bar.Controls.Add(button);
        }
        updateAll.AutoSize = true;
        updateAll.Visible = false;
        updateAll.Click += async (_, _) =>
        {
            updateAll.Enabled = false;
            try { foreach (var e in entries.Where(e => Installer.GetState(Config.Root, e) == State.MiseAJour).ToArray()) if (installers.TryGetValue(e.Recipe.Id, out var action)) await action(); }
            finally { updateAll.Enabled = true; RefreshCards(); }
        };
        bar.Controls.Add(updateAll);
        return bar;
    }

    void RefreshCards() { ApplyFilters(); updateAll.Visible = entries.Any(e => Installer.GetState(Config.Root, e) == State.MiseAJour); }

    void ApplyFilters()
    {
        foreach (Control c in list.Controls)
        {
            if (c.Tag is not Entry e) continue;
            var r = e.Recipe;
            var compatible = Gpu.Compatible(r, gpus);
            var matches = (r.Name + " " + r.Project + " " + r.Description).Contains(search.Text, StringComparison.OrdinalIgnoreCase);
            c.Visible = matches && (filter switch { "Compatibles" => compatible == true, "Installées" => Installer.GetState(Config.Root, e) != State.NonInstalle, _ => true });
        }
        updateAll.Visible = entries.Any(e => Installer.GetState(Config.Root, e) == State.MiseAJour);
    }

    async Task RunInstall(Entry e, NeonButton main, NeonButton more, Label status, NeonBar bar, Action refresh, bool incompatible)
    {
        var (r, b) = (e.Recipe, e.Build);
        if (incompatible && MessageBox.Show(this, "Cette build n'est pas prévue pour ta carte graphique. Continuer ?", "Compatibilité GPU", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        if (cfg.Approved.GetValueOrDefault(r.Id) != b.Commit)
        {
            var msg = $"Ce programme va être téléchargé et exécuté sur votre PC.\n\nProjet : {r.Project}\nDépôt source : https://github.com/{r.Source.Repo}\nCommit : {b.Commit}\nLicence : {r.License}\n\nContinuer ?";
            if (MessageBox.Show(this, msg, "Premier lancement de ce commit", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            cfg.Approved[r.Id] = b.Commit;
            cfg.Save();
        }
        if (Installer.GetState(Config.Root, e) == State.Installe)
        {
            try
            {
                var (log, exited) = Runner.Play(e, Config.Root, cfg.GameDir!, cfg.Profile(r), Commands.AllEnvKeys(entries.Select(x => x.Recipe)), gpus, GraphicsFor(r));
                status.Text = "Lancé. Log : " + Path.GetFileName(log);
                _ = exited.ContinueWith(_ => { if (!IsDisposed) BeginInvoke(() => { status.Text = "Partie terminée."; ShowFps(r.Id); }); }, TaskScheduler.Default);
            }
            catch (Exception ex) { status.Text = "Erreur : " + ex.Message; MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            return;
        }

        using var cts = new CancellationTokenSource();
        main.Text = "✕  ANNULER"; main.Accent = Orange; main.Enabled = true; more.Enabled = false;
        main.Tag = cts;
        bar.Visible = true;
        status.ForeColor = Muted;
        var progress = new Progress<(int Pct, string Text)>(p => { bar.Value = p.Pct; status.Text = p.Text; });
        try
        {
            await Installer.Install(http, e, Config.Root, cfg.GameDir!, progress, cts.Token,
                Commands.AllEnvKeys(entries.Select(x => x.Recipe)), Commands.Env(r, cfg.Profile(r), gpus));
            status.Text = "Installé.";
        }
        catch (OperationCanceledException) { status.Text = "Installation annulée."; }
        catch (Exception ex)
        {
            status.ForeColor = Pink; status.Text = "Erreur : " + ex.Message;
            MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            main.Tag = null; bar.Visible = false; more.Enabled = true; refresh();
            try
            {
                var bytes = await Task.Run(() => Installer.SizeBytes(Config.Root, r.Id));
                var meta = main.Parent?.Controls.OfType<Label>().FirstOrDefault(c => c.Location.Y == 40);
                if (meta != null && Installer.GetState(Config.Root, e) != State.NonInstalle)
                    meta.Text = $"{r.Project}  ·  build du {b.Date.LocalDateTime:d}  ·  commit {b.Commit[..7]}  ·  {FormatSize(bytes)}";
            }
            catch (Exception) { }
            RefreshCards();
        }
    }

    readonly Dictionary<string, Label> fpsLabels = [];

    /// <summary>Fps annoncés par la recette, puis ceux de la dernière partie sur ce PC (relevés dans le titre de la fenêtre).</summary>
    void ShowFps(string id)
    {
        if (!fpsLabels.TryGetValue(id, out var label) || label.Tag is not Recipe r) return;
        var announced = r.Display?.Fps > 0 ? $"{r.Display.Fps} FPS" + (r.Display.TestedGpu != null ? $" annoncés sur {r.Display.TestedGpu}" : "") : "FPS non communiqués";
        var last = Runner.LastFps(Config.Root, id);
        label.Text = announced + (last is { } f ? $"  ·  dernière partie chez toi : {f:0} fps" : "");
    }

    static string FormatSize(long bytes) => bytes >= 1024L * 1024 * 1024
        ? (bytes / (1024d * 1024 * 1024)).ToString("0.0") + " Go"
        : (bytes / (1024d * 1024)).ToString("0") + " Mo";

    Control Header()
    {
        var h = new DoubleBufferedPanel { Dock = DockStyle.Top, Height = 88 };
        var choose = new NeonButton("📁  Dossier du jeu", Color.White, ButtonKind.Glass) { Radius = 15 };
        choose.Font = new Font("Segoe UI Semibold", 9f);
        choose.Size = new(150, 30);
        choose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        choose.Location = new Point(Width - 150, 12);
        tips.SetToolTip(choose, cfg.GameDir ?? "Dossier du jeu");
        choose.Click += (_, _) => { var prior = cfg.GameDir; cfg.GameDir = null; if (!AskGameDir()) cfg.GameDir = prior; tips.SetToolTip(choose, cfg.GameDir ?? "Dossier du jeu"); };
        h.Controls.Add(choose);
        var disk = new NeonButton("💾  Espace disque", Color.White, ButtonKind.Glass) { Radius = 15, Font = choose.Font, Size = choose.Size, Anchor = choose.Anchor };
        disk.Click += (_, _) => { using var f = new DiskForm(Config.Root, entries.Select(x => x.Recipe), FormatSize); f.ShowDialog(this); RefreshCards(); };
        h.Controls.Add(disk);
        h.Resize += (_, _) =>
        {
            choose.Location = new Point(h.Width - choose.Width - 16, (h.Height - 3 - choose.Height) / 2);
            disk.Location = new Point(choose.Left - disk.Width - 10, choose.Top);
        };
        h.Paint += (_, pe) =>
        {
            var g = pe.Graphics;
            var rect = h.ClientRectangle;
            using var sunset = new System.Drawing.Drawing2D.LinearGradientBrush(rect, Pink, Orange, 0f);
            g.FillRectangle(sunset, rect);
            // Soleil couchant rayé, à droite, derrière le bouton : clin d'œil rétro discret.
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var sun = new RectangleF(h.Width - 300, 18, 150, 150);
            using (var sunBrush = new System.Drawing.Drawing2D.LinearGradientBrush(sun, Theme.Alpha(Color.FromArgb(255, 220, 120), 110), Theme.Alpha(Pink, 40), 90f))
                g.FillEllipse(sunBrush, sun);
            for (int y = 46, gap = 2; y < h.Height; y += 9, gap++) g.FillRectangle(sunset, sun.X - 2, y, sun.Width + 4, gap);
            // Horizon néon : trait cyan + halo.
            using (var halo = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, h.Height - 12, 1, 12), Theme.Alpha(Cyan, 0), Theme.Alpha(Cyan, 90), 90f))
                g.FillRectangle(halo, 0, h.Height - 12, h.Width, 9);
            using (var line = new SolidBrush(Cyan)) g.FillRectangle(line, 0, h.Height - 3, h.Width, 3);
            using var big = new Font("Segoe UI Black", 24, FontStyle.Italic);
            using var small = new Font("Segoe UI Semibold", 9.5f);
            TextRenderer.DrawText(g, "CLAUNCHER", big, new Point(20, 12), Theme.Alpha(Color.FromArgb(120, 0, 60), 255));
            TextRenderer.DrawText(g, "CLAUNCHER", big, new Point(18, 10), Color.White);
            TextRenderer.DrawText(g, "CHOISIS TA BUILD  ·  INSTALLE  ·  JOUE", small, new Point(24, 56), Color.FromArgb(255, 235, 245));
        };
        h.Resize += (_, _) => h.Invalidate();
        return h;
    }

    sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>Barre de progression fine aux couleurs du thème ; Value &lt; 0 = durée inconnue (segment qui défile).</summary>
    sealed class NeonBar : Control
    {
        readonly System.Windows.Forms.Timer tick = new() { Interval = 30 };
        int value, offset;
        public NeonBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            tick.Tick += (_, _) => { offset = (offset + 6) % (Width + 120); Invalidate(); };
        }
        public int Value { get => value; set { this.value = value; tick.Enabled = value < 0 && Visible; Invalidate(); } }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); tick.Enabled = value < 0 && Visible; }
        protected override void OnPaintBackground(PaintEventArgs e) { using var b = new SolidBrush(Theme.BackOf(Parent)); e.Graphics.FillRectangle(b, ClientRectangle); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var track = new RectangleF(0, 0, Width - 1, Height - 1);
            using var trackPath = Theme.Round(track, Height / 2f);
            using (var t = new SolidBrush(Theme.Track)) g.FillPath(t, trackPath);
            var r = value < 0 ? new Rectangle(offset - 120, 0, 120, Height) : new Rectangle(0, 0, Width * Math.Clamp(value, 0, 100) / 100, Height);
            if (r.Width <= 0) return;
            g.SetClip(trackPath);
            using var fillPath = Theme.Round(r, Height / 2f);
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, Math.Max(Width, 1), Height), Cyan, Pink, 0f);
            g.FillPath(brush, fillPath);
        }
        protected override void Dispose(bool disposing) { if (disposing) tick.Dispose(); base.Dispose(disposing); }
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => CardBg;
        public override Color ImageMarginGradientBegin => CardBg;
        public override Color ImageMarginGradientMiddle => CardBg;
        public override Color ImageMarginGradientEnd => CardBg;
        public override Color MenuItemSelected => Color.FromArgb(90, 30, 90);
        public override Color MenuItemBorder => Pink;
        public override Color MenuBorder => Pink;
        public override Color CheckBackground => Color.FromArgb(0, 90, 110);
        public override Color CheckSelectedBackground => Color.FromArgb(0, 110, 130);
        public override Color SeparatorDark => Muted;
    }

    bool AskGameDir()
    {
        while (cfg.GameDir == null || !new[] { "game_scarlett_master.exe", "America.exe" }.Any(f => File.Exists(Path.Combine(cfg.GameDir, f))))
        {
            if (cfg.GameDir != null) MessageBox.Show(this, "game_scarlett_master.exe est introuvable dans ce dossier.", "Clauncher");
            using var d = new FolderBrowserDialog { Description = "Choisissez le dossier du jeu (celui qui contient game_scarlett_master.exe)", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) != DialogResult.OK) return false;
            cfg.GameDir = d.SelectedPath;
        }
        cfg.Save();
        return true;
    }

    async Task LoadIndex()
    {
        var errors = new List<string>();
        try { entries = indexFile != null ? Catalog.Parse(File.ReadAllText(indexFile), errors) : await Catalog.Load(http, Config.Root, errors); }
        catch (IOException ex) { errors.Add(ex.Message); }
        foreach (var e in entries.OrderBy(e => Gpu.Compatible(e.Recipe, gpus) switch { true => 0, null => 1, false => 2 }).ThenByDescending(e => e.Recipe.Display?.Fps ?? 0)) list.Controls.Add(Card(e));
        if (entries.Count == 0) list.Controls.Add(new Label { Text = "Aucune build disponible.", AutoSize = true, ForeColor = Muted, Margin = new(4, 20, 4, 4) });
        RefreshCards();
        if (errors.Count > 0) MessageBox.Show(this, string.Join("\n", errors), "Catalogue", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    Control Card(Entry e)
    {
        var (r, b) = (e.Recipe, e.Build);
        var card = new CardPanel { Size = new(CardWidth, 172), Margin = new(0, 0, 0, 12), Tag = e };
        var title = new Label { Text = r.Name, Location = new(20, 10), AutoSize = true, ForeColor = Text1, Font = new Font("Segoe UI", 13, FontStyle.Bold) };
        var meta = new Label
        {
            Location = new(22, 40), AutoSize = true, ForeColor = Muted,
            Text = $"{r.Project}  ·  build du {b.Date.LocalDateTime:d}  ·  commit {b.Commit[..7]}",
        };
        var fps = new Label
        {
            Location = new(22, 60), AutoSize = true, ForeColor = Cyan, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Tag = r,
        };
        fpsLabels[r.Id] = fps;
        ShowFps(r.Id);
        var desc = new Label { Location = new(22, 82), Size = new(card.Width - 190, 36), AutoEllipsis = true, ForeColor = Text1, Text = r.Description };
        var compat = Gpu.Compatible(r, gpus);
        var badge = new Label { Text = compat == true ? "✔ Compatible avec ta carte" : compat == false ? "⚠ Pas prévue pour ta carte" : "", Location = new(22, 122), AutoSize = true, ForeColor = compat == true ? Cyan : Orange, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
        var main = new NeonButton("", Pink) { Size = new(148, 42), Radius = 10, Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        var more = new NeonButton("•••", Cyan, ButtonKind.Outline) { Size = new(42, 42), Radius = 10 };
        tips.SetToolTip(more, "Plus d'options");
        var bar = new NeonBar { Location = new(22, 146), Size = new(card.Width - 44, 6), Visible = false };
        var status = new Label { Location = new(22, 152), Size = new(card.Width - 44, 18), AutoEllipsis = true, ForeColor = Muted, Font = new Font("Segoe UI", 8.5f) };
        card.Controls.AddRange([title, meta, fps, desc, badge, main, more, bar, status]);
        // Réglages : un profil de la recette (le premier est le recommandé), gardé dans config.json.
        var profile = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Size = new(198, 26), FlatStyle = FlatStyle.Flat, BackColor = Night, ForeColor = Text1, Visible = r.Profiles.Count > 1,
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20 };
        // Dessiné à la main : Windows ignore BackColor sur une liste déroulante fermée.
        profile.DrawItem += (_, de) =>
        {
            if (de.Index < 0) return;
            var hot = (de.State & DrawItemState.Selected) != 0 && (de.State & DrawItemState.ComboBoxEdit) == 0;
            using (var bg = new SolidBrush(hot ? Theme.CardHover : Night)) de.Graphics.FillRectangle(bg, de.Bounds);
            TextRenderer.DrawText(de.Graphics, (string)profile.Items[de.Index], profile.Font, de.Bounds, hot ? Cyan : Text1, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        profile.Items.AddRange([.. r.Profiles.Keys]);
        profile.SelectedItem = cfg.Profile(r);
        profile.SelectedIndexChanged += (_, _) => { cfg.Profiles[r.Id] = (string)profile.SelectedItem!; cfg.Save(); };
        tips.SetToolTip(profile, "Réglages utilisés au prochain « Jouer »");
        card.Controls.Add(profile);
        void PlaceControls()
        {
            profile.Location = new(card.Width - 216, 68);
            main.Location = new(card.Width - 216, 16);
            more.Location = new(card.Width - 60, 16);
            desc.Width = card.Width - 240;
            bar.Width = status.Width = card.Width - 44;
        }
        card.Resize += (_, _) => PlaceControls();
        PlaceControls();
        // Survol : la carte s'éclaire (aussi quand la souris passe sur ses textes ou ses boutons).
        foreach (Control c in new Control[] { card, title, meta, fps, desc, badge, status, main, more })
        {
            c.MouseEnter += (_, _) => card.Hot = true;
            c.MouseLeave += (_, _) => { if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position))) card.Hot = false; };
        }

        void UpdateButton()
        {
            var state = Installer.GetState(Config.Root, e);
            main.Text = state switch { State.Installe => "▶  JOUER", State.MiseAJour => "⟳  METTRE À JOUR", _ => "⤓  INSTALLER" };
            main.Accent = state switch { State.Installe => Pink, State.MiseAJour => Orange, _ => Theme.Teal };
            card.Accent = state switch { State.Installe => Pink, State.MiseAJour => Orange, _ => Cyan };
        }
        UpdateButton();

        installers[r.Id] = () => RunInstall(e, main, more, status, bar, UpdateButton, compat == false);
        main.Click += async (_, _) => { if (main.Tag is CancellationTokenSource cancel) cancel.Cancel(); else await installers[r.Id](); };
        _ = Task.Run(() => Installer.SizeBytes(Config.Root, r.Id)).ContinueWith(t =>
        {
            if (t.Status == TaskStatus.RanToCompletion && !card.IsDisposed && Installer.GetState(Config.Root, e) != State.NonInstalle)
                BeginInvoke(() => meta.Text += "  ·  " + FormatSize(t.Result));
        }, TaskScheduler.Default);
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = true }, ForeColor = Text1, ShowImageMargin = false, Font = new Font("Segoe UI", 9.5f), Padding = new(2, 4, 2, 4) };
        menu.Items.Add("Voir les logs", null, (_, _) => new LogsForm(Config.Root, r.Id).Show(this));
        menu.Items.Add("Ouvrir le dossier des logs", null, (_, _) =>
            Process.Start(new ProcessStartInfo(Directory.CreateDirectory(Path.Combine(Config.Root, "logs")).FullName) { UseShellExecute = true }));
        menu.Items.Add("Page GitHub du projet", null, (_, _) => Process.Start(new ProcessStartInfo($"https://github.com/{r.Source.Repo}") { UseShellExecute = true }));
        var changes = new ToolStripMenuItem("Voir les changements") { Visible = Installer.GetState(Config.Root, e) == State.MiseAJour };
        changes.Click += (_, _) =>
        {
            var installed = Installer.InstalledCommit(Config.Root, r.Id);
            if (installed != null) Process.Start(new ProcessStartInfo($"https://github.com/{r.Source.Repo}/compare/{installed}...{b.Commit}") { UseShellExecute = true });
        };
        menu.Items.Add(changes);
        menu.Opening += (_, _) => changes.Visible = Installer.GetState(Config.Root, e) == State.MiseAJour;
        menu.Items.Add("Désinstaller", null, (_, _) =>
        {
            if (MessageBox.Show(this, $"Désinstaller {r.Name} ?", "Désinstaller", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            try { Installer.Uninstall(Config.Root, r.Id); status.Text = "Désinstallé."; }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            UpdateButton();
            RefreshCards();
        });
        menu.Items.Add("Réglages graphiques…", null, (_, _) =>
        {
            using var dialog = new GraphicsSettingsForm(GraphicsFor(r), GraphicsForBuild(r));
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            cfg.Graphics[r.Id] = dialog.Options;
            cfg.Save();
        });
        var shortcut = new ToolStripMenuItem("Créer un raccourci sur le bureau", null, (_, _) =>
        {
            try { status.Text = "Raccourci créé : " + Path.GetFileName(Shortcut.Create(Environment.ProcessPath!, r)); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        });
        menu.Items.Add(shortcut);
        menu.Opening += (_, _) => shortcut.Enabled = Installer.GetState(Config.Root, e) != State.NonInstalle;
        more.Click += (_, _) => menu.Show(more, new Point(0, more.Height));
        return card;
    }

    GraphicsOptions GraphicsFor(Recipe r)
    {
        if (cfg.Graphics.TryGetValue(r.Id, out var saved)) return saved;
        var env = Commands.Env(r, cfg.Profile(r), gpus);
        return new GraphicsOptions
        {
            Console = r.Launch.Contains("--console series-s", StringComparison.OrdinalIgnoreCase) ? "series-s" : "series-x",
            Dlss = env.GetValueOrDefault("LEONIDA_UPSCALE") == "dlss" ? "quality" : "off",
        };
    }

    static GraphicsCapabilities GraphicsForBuild(Recipe r)
    {
        if (Runner.IsLeonida(r) || r.Source.Repo.Equals("tyr0nsur/Darner", StringComparison.OrdinalIgnoreCase))
            return new(true, true, true, "La génération d’images nécessite une carte compatible ; DLSS Quality est activé si nécessaire.");
        if (r.Launch.Contains("--console series-s", StringComparison.OrdinalIgnoreCase))
            return new(true, false, false, "Cette build règle le DLSS et la génération d’images depuis son menu en jeu (F1).");
        return new(false, false, false, "Cette build gère ses options graphiques dans son propre lanceur ou menu en jeu.");
    }
}
