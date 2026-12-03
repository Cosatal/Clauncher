using System.Drawing.Drawing2D;

namespace Clauncher;

/// <summary>Palette « Miami » (nuit violette, coucher de soleil rose-orange, néons cyan) et contrôles dessinés à la main.</summary>
static class Theme
{
    public static readonly Color Night = Color.FromArgb(20, 12, 38), CardBg = Color.FromArgb(34, 22, 62), CardHover = Color.FromArgb(44, 29, 80),
        Pink = Color.FromArgb(255, 46, 136), Orange = Color.FromArgb(255, 138, 61), Cyan = Color.FromArgb(0, 229, 255),
        Teal = Color.FromArgb(0, 170, 200), Violet = Color.FromArgb(70, 50, 115), Track = Color.FromArgb(55, 40, 95),
        Text1 = Color.FromArgb(245, 240, 255), Muted = Color.FromArgb(170, 155, 205);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    public static Color Alpha(Color c, int a) => Color.FromArgb(Math.Clamp(a, 0, 255), c);

    /// <summary>Fond du parent sous un contrôle « transparent » : couleur unie, ou ce que le parent peint (dégradé de l'en-tête).</summary>
    public static Color BackOf(Control? c) => c == null ? Night : c.BackColor.A == 255 ? c.BackColor : BackOf(c.Parent);
}

public enum ButtonKind
{
    /// <summary>Plein, dégradé de la couleur d'accent : actions principales.</summary>
    Solid,
    /// <summary>Contour fin, fond discret : actions secondaires et filtres.</summary>
    Outline,
    /// <summary>Verre dépoli blanc : posé sur le dégradé de l'en-tête.</summary>
    Glass,
}

/// <summary>Bouton arrondi aux couleurs du thème, avec états survol / appui / désactivé / sélectionné.</summary>
public class NeonButton : Button
{
    bool hover, down, selected;
    Color accent = Theme.Pink;
    ButtonKind kind;
    int radius = 8;

    public NeonButton(string text, Color accent, ButtonKind kind = ButtonKind.Solid)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        (Text, this.accent, this.kind) = (text, accent, kind);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = Color.White;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI Semibold", 9.75f);
        Padding = new(14, 0, 14, 0);
    }

    public Color Accent { get => accent; set { accent = value; Invalidate(); } }
    public ButtonKind Kind { get => kind; set { kind = value; Invalidate(); } }
    public bool Selected { get => selected; set { selected = value; Invalidate(); } }
    public int Radius { get => radius; set { radius = value; Invalidate(); } }

    public override Size GetPreferredSize(Size proposed)
    {
        var t = TextRenderer.MeasureText(Text, Font);
        return new(t.Width + Padding.Horizontal + 4, Math.Max(Height, t.Height + 14));
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        // Les coins arrondis laissent voir le parent : on se redessine quand il change de couleur (survol des cartes).
        if (Parent != null) Parent.BackColorChanged += (_, _) => Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { hover = down = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        InvokePaintBackground(this, e); // coins : le parent (couleur unie ou dégradé) transparaît
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (down) r.Offset(0, 1);
        using var path = Theme.Round(r, radius);
        Color fore = ForeColor;

        if (!Enabled)
        {
            using var b = new SolidBrush(Theme.Alpha(Theme.Mix(accent, Theme.Night, 0.55f), 200));
            g.FillPath(b, path);
            fore = Theme.Alpha(Theme.Text1, 120);
        }
        else if (kind == ButtonKind.Solid)
        {
            var top = hover ? ControlPaint.Light(accent, 0.35f) : ControlPaint.Light(accent, 0.12f);
            var bottom = down ? ControlPaint.Dark(accent, 0.15f) : accent;
            using (var b = new LinearGradientBrush(Rectangle.Ceiling(r), top, bottom, 90f)) g.FillPath(b, path);
            // Reflet néon : liseré clair en haut, bord légèrement plus vif au survol.
            using (var hl = new Pen(Theme.Alpha(Color.White, hover ? 90 : 55))) g.DrawLine(hl, r.X + radius, r.Y + 1, r.Right - radius, r.Y + 1);
            using (var border = new Pen(Theme.Alpha(ControlPaint.Light(accent, 0.5f), hover ? 200 : 90))) g.DrawPath(border, path);
        }
        else if (kind == ButtonKind.Outline)
        {
            var on = selected || hover;
            using (var b = new SolidBrush(Theme.Alpha(accent, selected ? (hover ? 70 : 50) : hover ? 30 : 0))) g.FillPath(b, path);
            using (var border = new Pen(on ? accent : Theme.Alpha(Theme.Muted, 110), selected ? 1.6f : 1f)) g.DrawPath(border, path);
            fore = selected ? Color.White : hover ? Theme.Text1 : Theme.Muted;
        }
        else // Glass
        {
            using (var b = new SolidBrush(Theme.Alpha(Color.White, down ? 70 : hover ? 55 : 35))) g.FillPath(b, path);
            using (var border = new Pen(Theme.Alpha(Color.White, hover ? 200 : 120))) g.DrawPath(border, path);
        }

        if (Focused && ShowFocusCues)
        {
            using var inner = Theme.Round(RectangleF.Inflate(r, -3, -3), Math.Max(radius - 3, 2));
            using var focus = new Pen(Theme.Alpha(Color.White, 140)) { DashStyle = DashStyle.Dot };
            g.DrawPath(focus, inner);
        }

        var textRect = Rectangle.Round(r);
        TextRenderer.DrawText(g, Text, Font, textRect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Carte arrondie : bord fin, liseré d'accent à gauche, éclairage au survol.</summary>
public class CardPanel : Panel
{
    Color accent = Theme.Cyan;
    bool hot;

    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.CardBg;
    }

    public Color Accent { get => accent; set { accent = value; Invalidate(); } }

    public bool Hot
    {
        get => hot;
        set { if (hot == value) return; hot = value; BackColor = value ? Theme.CardHover : Theme.CardBg; Invalidate(); }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var outside = new SolidBrush(Theme.BackOf(Parent))) g.FillRectangle(outside, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Theme.Round(r, 12);
        using (var fill = new SolidBrush(BackColor)) g.FillPath(fill, path);
        // Liseré d'accent, découpé par l'arrondi de la carte.
        var clip = g.Clip;
        g.SetClip(path);
        using (var glow = new LinearGradientBrush(new Rectangle(0, 0, 18, Height), Theme.Alpha(accent, hot ? 70 : 40), Theme.Alpha(accent, 0), 0f))
            g.FillRectangle(glow, 0, 0, 18, Height);
        using (var stripe = new SolidBrush(accent)) g.FillRectangle(stripe, 0, 0, 4, Height);
        g.Clip = clip;
        using var border = new Pen(hot ? Theme.Alpha(accent, 150) : Theme.Alpha(Theme.Muted, 45));
        g.DrawPath(border, path);
    }
}

/// <summary>Champ de recherche arrondi avec loupe.</summary>
public class SearchBox : Control
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None, BackColor = Theme.CardBg, ForeColor = Theme.Text1 };
    bool focused;

    public SearchBox(string placeholder)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        Box.PlaceholderText = placeholder;
        Box.GotFocus += (_, _) => { focused = true; Invalidate(); };
        Box.LostFocus += (_, _) => { focused = false; Invalidate(); };
        Controls.Add(Box);
        Cursor = Cursors.IBeam;
        Click += (_, _) => Box.Focus();
    }


    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Box.Font = Font; PerformLayout(); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Box.Location = new(32, (Height - Box.Height) / 2);
        Box.Width = Math.Max(Width - 44, 10);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        using (var outside = new SolidBrush(Theme.BackOf(Parent))) g.FillRectangle(outside, ClientRectangle);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Height / 2f);
        using (var fill = new SolidBrush(Theme.CardBg)) g.FillPath(fill, path);
        using (var border = new Pen(focused ? Theme.Cyan : Theme.Alpha(Theme.Muted, 110), focused ? 1.6f : 1f)) g.DrawPath(border, path);
        // Loupe
        var cy = Height / 2f;
        using var lens = new Pen(focused ? Theme.Cyan : Theme.Muted, 1.6f);
        g.DrawEllipse(lens, 12, cy - 6, 10, 10);
        g.DrawLine(lens, 20.5f, cy + 2.5f, 24, cy + 6);
    }
}
