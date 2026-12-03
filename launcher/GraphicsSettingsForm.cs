namespace Clauncher;

public sealed class GraphicsSettingsForm : Form
{
    static readonly Color Night = Color.FromArgb(20, 12, 38), Card = Color.FromArgb(34, 22, 62), Cyan = Color.FromArgb(0, 229, 255),
        Text1 = Color.FromArgb(245, 240, 255), Muted = Color.FromArgb(170, 155, 205);
    readonly ComboBox console = Choice("Series X", "Series S");
    readonly ComboBox dlss = Choice("Désactivé", "Quality", "Balanced", "Performance", "Ultra Performance");
    readonly ComboBox frameGeneration = Choice("Désactivée", "2x", "3x", "4x", "5x", "6x");
    readonly bool supportsDlss;

    public GraphicsOptions Options => new()
    {
        Console = console.SelectedIndex == 1 ? "series-s" : "series-x",
        Dlss = supportsDlss ? dlss.SelectedIndex switch
        {
            1 => "quality", 2 => "balanced", 3 => "performance", 4 => "ultra", _ => "off",
        } : "off",
        FrameGeneration = frameGeneration.SelectedIndex > 0 ? frameGeneration.SelectedIndex + 1 : 0,
    };

    public GraphicsSettingsForm(GraphicsOptions current, bool supportsDlss)
    {
        this.supportsDlss = supportsDlss;
        Text = "Réglages graphiques";
        ClientSize = new(420, supportsDlss ? 330 : 245);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Night;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.5f);

        var title = new Label { Text = "Options de la build", Font = new Font("Segoe UI", 15, FontStyle.Bold), ForeColor = Text1, AutoSize = true, Location = new(22, 18) };
        var form = new TableLayoutPanel { Location = new(22, 64), Size = new(376, supportsDlss ? 164 : 58), ColumnCount = 2, RowCount = supportsDlss ? 3 : 1 };
        form.ColumnStyles.Add(new(SizeType.Percent, 42));
        form.ColumnStyles.Add(new(SizeType.Percent, 58));
        AddSetting(form, 0, "Profil console", console);
        console.SelectedIndex = current.Console == "series-s" ? 1 : 0;
        if (supportsDlss)
        {
            AddSetting(form, 1, "DLSS", dlss);
            AddSetting(form, 2, "Frame Generation", frameGeneration);
            dlss.SelectedIndex = Array.IndexOf(new[] { "off", "quality", "balanced", "performance", "ultra" }, current.Dlss);
            if (dlss.SelectedIndex < 0) dlss.SelectedIndex = 0;
            frameGeneration.SelectedIndex = current.FrameGeneration is >= 2 and <= 6 ? current.FrameGeneration - 1 : 0;
            frameGeneration.SelectedIndexChanged += (_, _) =>
            {
                if (frameGeneration.SelectedIndex > 0 && dlss.SelectedIndex == 0) dlss.SelectedIndex = 1;
            };
        }

        var note = new Label
        {
            Text = supportsDlss
                ? "La génération d’images exige DLSS et une carte RTX 40 ou 50. Elle active DLSS Quality si nécessaire."
                : "Cette build ne fournit pas DLSS ni Frame Generation. Choisis la build DLSS pour ces options.",
            Location = new(22, supportsDlss ? 232 : 140), Size = new(376, 42), ForeColor = Muted,
        };
        var save = new Button { Text = "Enregistrer", DialogResult = DialogResult.OK, Location = new(250, supportsDlss ? 282 : 192), Size = new(148, 34), FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Cyan };
        var cancel = new Button { Text = "Annuler", DialogResult = DialogResult.Cancel, Location = new(150, save.Top), Size = new(88, 34), FlatStyle = FlatStyle.Flat, BackColor = Card, ForeColor = Text1 };
        Controls.AddRange([title, form, note, cancel, save]);
        AcceptButton = save;
        CancelButton = cancel;
    }

    static ComboBox Choice(params string[] values)
    {
        var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, BackColor = Card, ForeColor = Text1, FlatStyle = FlatStyle.Flat };
        box.Items.AddRange(values);
        return box;
    }

    static void AddSetting(TableLayoutPanel panel, int row, string label, ComboBox input)
    {
        panel.RowStyles.Add(new(SizeType.Absolute, 48));
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Text1 }, 0, row);
        panel.Controls.Add(input, 1, row);
    }
}
