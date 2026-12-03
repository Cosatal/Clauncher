using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Clauncher;

public class LogsForm : Form
{
    static readonly Color Night = Color.FromArgb(20, 12, 38), PanelBg = Color.FromArgb(34, 22, 62),
        Pink = Color.FromArgb(255, 46, 136), Cyan = Color.FromArgb(0, 170, 200),
        Text1 = Color.FromArgb(245, 240, 255);

    readonly string logsDir, recipeId;
    readonly ComboBox combo;
    readonly TextBox viewer;
    readonly Button copyBtn;
    readonly System.Windows.Forms.Timer copyTimer = new() { Interval = 2000 };

    public LogsForm(string root, string recipeId)
    {
        this.recipeId = recipeId;
        logsDir = Path.Combine(root, "logs");

        Text = "Logs — " + recipeId;
        Size = new(820, 560);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Night;
        ForeColor = Text1;
        Font = new Font("Segoe UI", 9.5f);
        MinimumSize = new(480, 320);

        var top = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = PanelBg, Padding = new(10, 10, 10, 8) };
        combo = new ComboBox
        {
            Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Night, ForeColor = Text1, FlatStyle = FlatStyle.Flat,
        };
        top.Controls.Add(combo);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = PanelBg, Padding = new(10, 10, 10, 10) };
        copyBtn = FlatButton("Copier", Pink);
        var refreshBtn = FlatButton("Actualiser", Cyan);
        var openBtn = FlatButton("Ouvrir le dossier", Cyan);
        copyBtn.Width = 110; refreshBtn.Width = 110; openBtn.Width = 150;
        copyBtn.Dock = DockStyle.Left; refreshBtn.Dock = DockStyle.Left; openBtn.Dock = DockStyle.Left;
        bottom.Controls.Add(openBtn);
        bottom.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8, BackColor = PanelBg });
        bottom.Controls.Add(refreshBtn);
        bottom.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8, BackColor = PanelBg });
        bottom.Controls.Add(copyBtn);

        viewer = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            WordWrap = false, BackColor = Night, ForeColor = Text1,
            Font = new Font("Consolas", 9f), BorderStyle = BorderStyle.None,
        };

        Controls.Add(viewer);
        Controls.Add(bottom);
        Controls.Add(top);

        combo.SelectedIndexChanged += (_, _) => LoadSelected();
        copyBtn.Click += (_, _) =>
        {
            if (viewer.Text.Length > 0) Clipboard.SetText(viewer.Text);
            copyBtn.Text = "Copié ✔";
            copyTimer.Stop();
            copyTimer.Start();
        };
        copyTimer.Tick += (_, _) => { copyTimer.Stop(); copyBtn.Text = "Copier"; };
        refreshBtn.Click += (_, _) => RefreshList(keepSelection: true);
        openBtn.Click += (_, _) =>
        {
            Directory.CreateDirectory(logsDir);
            Process.Start(new ProcessStartInfo("explorer", logsDir) { UseShellExecute = true });
        };

        HandleCreated += (_, _) => { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, sizeof(int)); };
        Shown += (_, _) => RefreshList(keepSelection: false);
    }

    static Button FlatButton(string text, Color color)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White,
            Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Height = 32,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color, 0.25f);
        b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color, 0.1f);
        return b;
    }

    void RefreshList(bool keepSelection)
    {
        var prev = combo.SelectedItem as string;
        combo.Items.Clear();
        if (Directory.Exists(logsDir))
        {
            var prefix = recipeId + "-";
            var files = Directory.EnumerateFiles(logsDir, prefix + "*.txt")
                .Select(Path.GetFileName)!
                .Where(n => n != null && n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Cast<string>()
                .OrderByDescending(n => n)
                .ToArray();
            foreach (var f in files) combo.Items.Add(f);
        }

        if (combo.Items.Count == 0)
        {
            viewer.Text = "Aucun log pour cette build.";
            return;
        }

        if (keepSelection && prev != null)
        {
            var i = combo.Items.IndexOf(prev);
            combo.SelectedIndex = i >= 0 ? i : 0;
        }
        else combo.SelectedIndex = 0;

        if (combo.SelectedIndex < 0) LoadSelected();
    }

    void LoadSelected()
    {
        if (combo.SelectedItem is not string name)
        {
            viewer.Text = "Aucun log pour cette build.";
            return;
        }
        var path = Path.Combine(logsDir, name);
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            const long max = 2L * 1024 * 1024;
            if (fs.Length > max) fs.Seek(-max, SeekOrigin.End);
            using var reader = new StreamReader(fs);
            viewer.Text = reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            viewer.Text = "Impossible de lire le log : " + ex.Message;
        }
        viewer.SelectionStart = viewer.Text.Length;
        viewer.ScrollToCaret();
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void Dispose(bool disposing)
    {
        if (disposing) copyTimer.Dispose();
        base.Dispose(disposing);
    }
}
