using System.Diagnostics;

namespace Clauncher;

public class MainForm : Form
{
    readonly Config cfg;
    readonly string? indexFile;
    readonly HttpClient http = new();
    readonly List<string> gpus = Gpu.Names();
    readonly FlowLayoutPanel list = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new(6) };
    readonly TextBox search = new() { Width = 210, PlaceholderText = "Rechercher…", BackColor = Color.FromArgb(34, 22, 62), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
    readonly Button updateAll = NeonButton("TOUT METTRE À JOUR", Color.FromArgb(255, 138, 61));
    readonly ToolTip tips = new();
    readonly Dictionary<string, Func<Task>> installers = [];
    string filter = "Toutes";
    List<Entry> entries = [];

    // Palette « Miami » : nuit violette, coucher de soleil rose-orange, néons cyan.
    static readonly Color Night = Color.FromArgb(20, 12, 38), CardBg = Color.FromArgb(34, 22, 62), CardHover = Color.FromArgb(44, 29, 80),
        Pink = Color.FromArgb(255, 46, 136), Orange = Color.FromArgb(255, 138, 61), Cyan = Color.FromArgb(0, 229, 255),
        Text1 = Color.FromArgb(245, 240, 255), Muted = Color.FromArgb(170, 155, 205);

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
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, BackColor = Night, Padding = new(12, 7, 8, 4), WrapContents = false };
        bar.Controls.Add(search);
        search.TextChanged += (_, _) => ApplyFilters();
        foreach (var name in new[] { "Toutes", "Compatibles", "Installées" })
        {
            var button = new Button { Text = name, AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Text1, BackColor = CardBg, Height = 32 };
            button.FlatAppearance.BorderColor = name == filter ? Cyan : Muted;
            button.Click += (_, _) =>
            {
                filter = name;
                foreach (var other in bar.Controls.OfType<Button>().Where(x => x != updateAll)) other.FlatAppearance.BorderColor = other == button ? Cyan : Muted;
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

    async Task RunInstall(Entry e, Button main, Button more, Label status, NeonBar bar, Action refresh, bool incompatible)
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
                var graphics = GraphicsFor(r);
                var log = Runner.Play(e, Config.Root, cfg.GameDir!, Profile(r), Commands.AllEnvKeys(entries.Select(x => x.Recipe)), gpus, graphics);
                status.Text = "Lancé. Log : " + Path.GetFileName(log);
            }
            catch (Exception ex) { status.Text = "Erreur : " + ex.Message; MessageBox.Show(this, ex.Message, "Erreur", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            return;
        }

        using var cts = new CancellationTokenSource();
        main.Text = "ANNULER"; Tint(main, Orange); main.Enabled = true; more.Enabled = false;
        main.Tag = cts;
        bar.Visible = true;
        status.ForeColor = Muted;
        var progress = new Progress<(int Pct, string Text)>(p => { bar.Value = p.Pct; status.Text = p.Text; });
        try
        {
            await Installer.Install(http, e, Config.Root, cfg.GameDir!, progress, cts.Token,
                Commands.AllEnvKeys(entries.Select(x => x.Recipe)), Commands.Env(r, Profile(r), gpus));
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

    static string FormatSize(long bytes) => bytes >= 1024L * 1024 * 1024
        ? (bytes / (1024d * 1024 * 1024)).ToString("0.0") + " Go"
        : (bytes / (1024d * 1024)).ToString("0") + " Mo";

    Control Header()
    {
        var h = new Panel { Dock = DockStyle.Top, Height = 84 };
        var choose = NeonButton("Dossier du jeu…", Color.FromArgb(70, 50, 115));
        choose.Font = new Font("Segoe UI", 8.5f);
        choose.Size = new(128, 30);
        choose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        choose.Location = new Point(Width - 150, 12);
        tips.SetToolTip(choose, cfg.GameDir ?? "Dossier du jeu");
        choose.Click += (_, _) => { var prior = cfg.GameDir; cfg.GameDir = null; if (!AskGameDir()) cfg.GameDir = prior; tips.SetToolTip(choose, cfg.GameDir ?? "Dossier du jeu"); };
        h.Controls.Add(choose);
        h.Resize += (_, _) => choose.Location = new Point(h.Width - choose.Width - 14, 12);
        h.Paint += (_, pe) =>
        {
            var g = pe.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var sunset = new System.Drawing.Drawing2D.LinearGradientBrush(h.ClientRectangle, Pink, Orange, 0f))
                g.FillRectangle(sunset, h.ClientRectangle);
            using (var line = new SolidBrush(Cyan)) g.FillRectangle(line, 0, h.Height - 3, h.Width, 3);
            using var big = new Font("Segoe UI", 22, FontStyle.Bold | FontStyle.Italic);
            using var small = new Font("Segoe UI", 9.5f);
            TextRenderer.DrawText(g, "CLAUNCHER", big, new Point(18, 10), Color.White);
            TextRenderer.DrawText(g, "Choisis ta build · Installer · Jouer", small, new Point(22, 52), Color.FromArgb(255, 235, 245));
        };
        h.Resize += (_, _) => h.Invalidate();
        return h;
    }

    static Button NeonButton(string text, Color color)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White, Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 10, FontStyle.Bold) };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    static void Tint(Button b, Color color)
    {
        b.BackColor = color;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.25f);
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color, 0.1f);
    }

    /// <summary>Barre de progression fine aux couleurs du thème ; Value &lt; 0 = durée inconnue (segment qui défile).</summary>
    sealed class NeonBar : Control
    {
        readonly System.Windows.Forms.Timer tick = new() { Interval = 30 };
        int value, offset;
        public NeonBar() { DoubleBuffered = true; BackColor = Color.FromArgb(55, 40, 95); tick.Tick += (_, _) => { offset = (offset + 6) % (Width + 120); Invalidate(); }; }
        public int Value { get => value; set { this.value = value; tick.Enabled = value < 0 && Visible; Invalidate(); } }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); tick.Enabled = value < 0 && Visible; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var r = value < 0 ? new Rectangle(offset - 120, 0, 120, Height) : new Rectangle(0, 0, Width * Math.Clamp(value, 0, 100) / 100, Height);
            if (r.Width <= 0) return;
            using var brush = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, Math.Max(Width, 1), Height), Cyan, Pink, 0f);
            e.Graphics.FillRectangle(brush, r);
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

    string Profile(Recipe r) => cfg.Profiles.TryGetValue(r.Id, out var p) && r.Profiles.ContainsKey(p) ? p : r.Profiles.Keys.First();

    Control Card(Entry e)
    {
        var (r, b) = (e.Recipe, e.Build);
        var card = new Panel { Size = new(CardWidth, 170), BackColor = CardBg, Margin = new(0, 0, 0, 12), Tag = e };
        var stripe = new Panel { Dock = DockStyle.Left, Width = 5, BackColor = Cyan };
        var title = new Label { Text = r.Name, Location = new(20, 10), AutoSize = true, ForeColor = Text1, Font = new Font("Segoe UI", 13, FontStyle.Bold) };
        var meta = new Label
        {
            Location = new(22, 40), AutoSize = true, ForeColor = Muted,
            Text = $"{r.Project}  ·  build du {b.Date.LocalDateTime:d}  ·  commit {b.Commit[..7]}",
        };
        var fps = new Label
        {
            Location = new(22, 60), AutoSize = true, ForeColor = Cyan, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Text = r.Display?.Fps > 0 ? $"{r.Display.Fps} FPS" + (r.Display.TestedGpu != null ? $"  ·  testé sur {r.Display.TestedGpu}" : "") : "FPS non communiqués",
        };
        var desc = new Label { Location = new(22, 82), Size = new(card.Width - 190, 36), AutoEllipsis = true, ForeColor = Text1, Text = r.Description };
        var compat = Gpu.Compatible(r, gpus);
        var badge = new Label { Text = compat == true ? "✔ Compatible avec ta carte" : compat == false ? "⚠ Pas prévue pour ta carte" : "", Location = new(22, 122), AutoSize = true, ForeColor = compat == true ? Cyan : Orange, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
        var main = NeonButton("", Pink);
        main.Size = new(130, 42);
        var more = NeonButton("•••", Color.FromArgb(70, 50, 115));
        Tint(more, more.BackColor);
        more.Size = new(42, 42);
        var bar = new NeonBar { Location = new(22, 144), Size = new(card.Width - 44, 5), Visible = false };
        var status = new Label { Location = new(22, 150), Size = new(card.Width - 44, 18), AutoEllipsis = true, ForeColor = Muted, Font = new Font("Segoe UI", 8.5f) };
        card.Controls.AddRange([stripe, title, meta, fps, desc, badge, main, more, bar, status]);
        void PlaceControls()
        {
            main.Location = new(card.Width - 196, 14);
            more.Location = new(card.Width - 58, 14);
            desc.Width = card.Width - 220;
            bar.Width = status.Width = card.Width - 44;
        }
        card.Resize += (_, _) => PlaceControls();
        PlaceControls();
        // Survol : la carte s'éclaire (aussi quand la souris passe sur ses textes).
        foreach (Control c in new Control[] { card, title, meta, fps, desc, status })
        {
            c.MouseEnter += (_, _) => card.BackColor = CardHover;
            c.MouseLeave += (_, _) => { if (!card.ClientRectangle.Contains(card.PointToClient(Cursor.Position))) card.BackColor = CardBg; };
        }

        void UpdateButton()
        {
            var state = Installer.GetState(Config.Root, e);
            main.Text = state switch { State.Installe => "▶  JOUER", State.MiseAJour => "METTRE À JOUR", _ => "INSTALLER" };
            Tint(main, state switch { State.Installe => Pink, State.MiseAJour => Orange, _ => Color.FromArgb(0, 170, 200) });
            stripe.BackColor = state == State.Installe ? Pink : Cyan;
        }
        UpdateButton();

        installers[r.Id] = () => RunInstall(e, main, more, status, bar, UpdateButton, compat == false);
        main.Click += async (_, _) => { if (main.Tag is CancellationTokenSource cancel) cancel.Cancel(); else await installers[r.Id](); };
        _ = Task.Run(() => Installer.SizeBytes(Config.Root, r.Id)).ContinueWith(t =>
        {
            if (t.Status == TaskStatus.RanToCompletion && !card.IsDisposed && Installer.GetState(Config.Root, e) != State.NonInstalle)
                BeginInvoke(() => meta.Text += "  ·  " + FormatSize(t.Result));
        }, TaskScheduler.Default);
        var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new MenuColors()), ForeColor = Text1, ShowImageMargin = false };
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
        var advanced = new ToolStripMenuItem("Réglages avancés");
        {
            var graphics = new ToolStripMenuItem("Réglages graphiques…");
            graphics.Click += (_, _) =>
            {
                using var dialog = new GraphicsSettingsForm(GraphicsFor(r), GraphicsForBuild(r));
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                cfg.Graphics[r.Id] = dialog.Options;
                cfg.Save();
            };
            advanced.DropDownItems.Add(graphics);
            advanced.DropDownItems.Add(new ToolStripSeparator());
        }
        foreach (var name in r.Profiles.Keys)
            advanced.DropDownItems.Add(new ToolStripMenuItem("Profil : " + name, null, (_, _) => { cfg.Profiles[r.Id] = name; cfg.Save(); }) { Tag = name });
        advanced.DropDownOpening += (_, _) =>
        {
            foreach (ToolStripMenuItem item in advanced.DropDownItems.OfType<ToolStripMenuItem>())
                item.Checked = item.Tag is string name && name == Profile(r);
        };
        menu.Items.Add(advanced);
        more.Click += (_, _) => menu.Show(more, new Point(0, more.Height));
        return card;
    }

    GraphicsOptions GraphicsFor(Recipe r)
    {
        if (cfg.Graphics.TryGetValue(r.Id, out var saved)) return saved;
        var env = Commands.Env(r, Profile(r), gpus);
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
