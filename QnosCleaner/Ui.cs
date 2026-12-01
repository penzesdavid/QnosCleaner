using System.Drawing.Drawing2D;

namespace QnosCleaner;

/// <summary>Jelölő: a Theme.Apply csak újrarajzoltatja (a vezérlő maga rajzolja a színeit a Theme-ből).</summary>
internal interface IThemed { }

internal static class Gfx
{
    public static int S(Control c, float v) => (int)Math.Round(v * c.DeviceDpi / 96f);
    public static float Sf(Control c, float v) => v * c.DeviceDpi / 96f;

    public static Color Blend(Color a, Color b, float t) => Color.FromArgb(
        255,
        (int)(a.R + (b.R - a.R) * t),
        (int)(a.G + (b.G - a.G) * t),
        (int)(a.B + (b.B - a.B) * t));

    public static GraphicsPath RoundPath(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, Color c, RectangleF r, float radius)
    {
        using var b = new SolidBrush(c);
        using var p = RoundPath(r, radius);
        g.FillPath(b, p);
    }

    public static void Stroke(Graphics g, Color c, RectangleF r, float radius, float w = 1f)
    {
        using var pen = new Pen(c, w);
        using var p = RoundPath(r, radius);
        g.DrawPath(pen, p);
    }

    public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags extra = TextFormatFlags.Left)
        => TextRenderer.DrawText(g, s, f, r, c,
            TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | extra);

    public static void Glyph(Graphics g, string glyph, float pt, Rectangle r, Color c)
        => TextRenderer.DrawText(g, glyph, Theme.Icon(pt), r, c,
            TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping);

    public static int TextWidth(Graphics g, string s, Font f)
        => TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;

    /// <summary>Kapcsoló (toggle switch). t: 0 = ki, 1 = be (animált átmenet).</summary>
    public static void DrawSwitch(Graphics g, Rectangle r, float t, bool enabled)
    {
        var off = Theme.Dark ? Color.FromArgb(72, 78, 91) : Color.FromArgb(188, 196, 208);
        var col = Blend(off, Theme.Accent, t);
        if (!enabled) col = Blend(col, Theme.Card, 0.55f);
        Fill(g, col, r, r.Height / 2f);
        float pad = r.Height * 0.2f;
        float d = r.Height - 2 * pad;
        float x = r.X + pad + (r.Width - 2 * pad - d) * t;
        using var b = new SolidBrush(enabled ? Color.White : Blend(Color.White, Theme.Card, 0.4f));
        g.FillEllipse(b, x, r.Y + pad, d, d);
    }
}

/// <summary>Kapcsoló animáció: a tulajdonos vezérlő T értékét 0..1 között mozgatja.</summary>
internal sealed class SwitchAnim
{
    private readonly Control _owner;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private bool _target;
    public float T { get; private set; }

    public SwitchAnim(Control owner)
    {
        _owner = owner;
        _timer.Tick += (_, _) =>
        {
            T = _target ? Math.Min(1f, T + 0.2f) : Math.Max(0f, T - 0.2f);
            _owner.Invalidate();
            if (T == (_target ? 1f : 0f)) _timer.Stop();
        };
        owner.Disposed += (_, _) => _timer.Dispose();
    }

    public void Set(bool on, bool animate)
    {
        _target = on;
        if (!animate || !_owner.IsHandleCreated)
        {
            T = on ? 1f : 0f;
            _timer.Stop();
            _owner.Invalidate();
        }
        else _timer.Start();
    }
}

internal abstract class DoubleBufferedControl : Control, IThemed
{
    protected DoubleBufferedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Font = Theme.FBody;
    }
}

/// <summary>Kártya / oldalsáv felület lekerekített sarkokkal.</summary>
internal sealed class SurfacePanel : Panel, IThemed
{
    public enum Kinds { Card, Sidebar }
    public Kinds Kind { get; set; } = Kinds.Card;

    public SurfacePanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Kind == Kinds.Sidebar)
        {
            g.Clear(Theme.Sidebar);
            using var pen = new Pen(Theme.Line);
            g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
            return;
        }
        g.Clear(Parent?.BackColor ?? Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Gfx.Fill(g, Theme.Card, r, Gfx.Sf(this, 12));
        Gfx.Stroke(g, Theme.Line, r, Gfx.Sf(this, 12));
    }
}

internal enum BtnStyle { Primary, Secondary, Ghost }

internal sealed class ModernButton : DoubleBufferedControl
{
    private bool _hover, _down;
    public BtnStyle Style { get; set; } = BtnStyle.Secondary;
    public string Glyph { get; set; } = "";
    public bool LeftAlign { get; set; }

    public ModernButton()
    {
        Cursor = Cursors.Hand;
        TabStop = true;
        Size = new Size(120, 40);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Gfx.Sf(this, 1);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        float rad = 9 * k;

        Color fg, bg = Color.Transparent, border = Color.Transparent;
        bool on = Enabled;
        switch (Style)
        {
            case BtnStyle.Primary:
                bg = !on ? Theme.Track : _down ? Gfx.Blend(Theme.Accent, Color.Black, 0.15f) : _hover ? Gfx.Blend(Theme.Accent, Color.White, 0.14f) : Theme.Accent;
                fg = on ? Theme.AccentFg : Theme.Muted;
                break;
            case BtnStyle.Secondary:
                bg = _down ? Theme.Track : _hover && on ? Theme.CardHover : Theme.Card;
                border = Theme.Line;
                fg = on ? Theme.Fg : Theme.Muted;
                break;
            default: // Ghost
                if (_down && on) bg = Gfx.Blend(Theme.Sidebar, Theme.Fg, 0.12f);
                else if (_hover && on) bg = Gfx.Blend(Theme.Sidebar, Theme.Fg, 0.07f);
                fg = on ? Theme.Fg : Theme.Muted;
                break;
        }
        if (bg != Color.Transparent) Gfx.Fill(g, bg, r, rad);
        if (border != Color.Transparent) Gfx.Stroke(g, border, r, rad);
        if (Focused && ShowFocusCues) Gfx.Stroke(g, Theme.Accent, new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), rad, 2f);

        int iconW = Glyph.Length > 0 ? (int)(22 * k) : 0;
        int gap = Glyph.Length > 0 ? (int)(10 * k) : 0;
        var flagsAlign = LeftAlign ? TextFormatFlags.Left : TextFormatFlags.Left;
        if (LeftAlign)
        {
            int x = (int)(14 * k);
            if (iconW > 0) Gfx.Glyph(g, Glyph, 12f, new Rectangle(x, 0, iconW, Height), Style == BtnStyle.Primary ? fg : (on ? Theme.Accent : fg));
            Gfx.Text(g, Text, Font, new Rectangle(x + iconW + gap, 0, Width - x - iconW - gap - (int)(8 * k), Height), fg, flagsAlign);
        }
        else
        {
            int tw = Gfx.TextWidth(g, Text, Style == BtnStyle.Primary ? Theme.FBodyBold : Font);
            int total = iconW + gap + tw;
            int x = Math.Max((int)(8 * k), (Width - total) / 2);
            if (iconW > 0) Gfx.Glyph(g, Glyph, 12f, new Rectangle(x, 0, iconW, Height), Style == BtnStyle.Primary ? fg : (on ? Theme.Accent : fg));
            Gfx.Text(g, Text, Style == BtnStyle.Primary ? Theme.FBodyBold : Font,
                new Rectangle(x + iconW + gap, 0, Width - x - iconW - gap, Height), fg, flagsAlign);
        }
    }
}

/// <summary>Ikon + felirat + kapcsoló sor (oldalsávhoz). A kattintás csak jelez – az állapotot a tulajdonos állítja.</summary>
internal sealed class SwitchRow : DoubleBufferedControl
{
    private readonly SwitchAnim _anim;
    private bool _checked, _hover;
    public string Glyph { get; set; } = "";
    public event EventHandler? Toggled;

    public SwitchRow()
    {
        _anim = new SwitchAnim(this);
        Cursor = Cursors.Hand;
        Size = new Size(200, 42);
    }

    public bool Checked
    {
        get => _checked;
        set { _checked = value; _anim.Set(value, true); }
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Toggled?.Invoke(this, EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Gfx.Sf(this, 1);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (_hover && Enabled) Gfx.Fill(g, Gfx.Blend(Theme.Sidebar, Theme.Fg, 0.07f), r, 9 * k);
        var fg = Enabled ? Theme.Fg : Theme.Muted;
        int x = (int)(14 * k);
        Gfx.Glyph(g, Glyph, 12f, new Rectangle(x, 0, (int)(22 * k), Height), Enabled ? Theme.Accent : Theme.Muted);
        int sw = (int)(40 * k), sh = (int)(20 * k);
        var swr = new Rectangle(Width - (int)(14 * k) - sw, (Height - sh) / 2, sw, sh);
        Gfx.Text(g, Text, Font, new Rectangle(x + (int)(32 * k), 0, swr.X - x - (int)(40 * k), Height), fg);
        Gfx.DrawSwitch(g, swr, _anim.T, Enabled);
    }
}

/// <summary>Egy takarítási tétel kártyája: ikon, név, leírás, méret + arány-sáv, kapcsoló.</summary>
internal sealed class TaskRow : DoubleBufferedControl
{
    private readonly string _glyph;
    private readonly SwitchAnim _anim;
    private bool _checked, _hover, _unavailable, _working;
    private float _fraction = -1f;

    public CleanTask Task { get; }
    public bool Locked { get; set; }
    public string SizeText { get; set; } = "—";
    public long? SizeBytes { get; set; }
    public event EventHandler? CheckedChanged;

    public TaskRow(CleanTask task, string glyph)
    {
        Task = task;
        _glyph = glyph;
        _anim = new SwitchAnim(this);
        Cursor = Cursors.Hand;
        Height = 72;
    }

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            _anim.Set(value, true);
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool Unavailable
    {
        get => _unavailable;
        set { _unavailable = value; Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); }
    }

    public bool Working { get => _working; set { _working = value; Invalidate(); } }
    public float Fraction { get => _fraction; set { _fraction = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    public event EventHandler? HelpClicked;
    private bool _helpHover;

    /// <summary>A „?” súgó gomb helye a soron belül.</summary>
    public Rectangle HelpRect
    {
        get
        {
            float k = Gfx.Sf(this, 1);
            int cy = (int)(4 * k + (Height - 8 * k) / 2);
            int swX = Width - (int)(18 * k) - (int)(42 * k);
            int sizeX = swX - (int)(20 * k) - (int)(120 * k);
            return new Rectangle(sizeX - (int)(40 * k), cy - (int)(13 * k), (int)(26 * k), (int)(26 * k));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool h = HelpRect.Contains(e.Location);
        if (h != _helpHover) { _helpHover = h; Invalidate(); }
        Cursor = h || !_unavailable ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (HelpRect.Contains(e.Location)) { HelpClicked?.Invoke(this, EventArgs.Empty); return; }
        if (!Locked && !_unavailable) Checked = !Checked;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Gfx.Sf(this, 1);
        bool dim = _unavailable;
        var card = new RectangleF(0.5f, 4 * k, Width - 1.5f, Height - 8 * k);
        Gfx.Fill(g, _hover && !Locked && !dim ? Theme.CardHover : Theme.Card, card, 10 * k);
        Gfx.Stroke(g, _checked && !dim ? Gfx.Blend(Theme.Line, Theme.Accent, 0.6f) : Theme.Line, card, 10 * k);

        int cy = (int)(card.Y + card.Height / 2);

        // ikon-jelvény
        int bs = (int)(40 * k);
        var badge = new Rectangle((int)(16 * k), cy - bs / 2, bs, bs);
        Gfx.Fill(g, dim ? Theme.Track : Theme.AccentSoft, badge, 10 * k);
        Gfx.Glyph(g, _glyph, 13f, badge, dim ? Theme.Muted : Theme.Accent);

        // kapcsoló
        int sw = (int)(42 * k), sh = (int)(22 * k);
        var swr = new Rectangle(Width - (int)(18 * k) - sw, cy - sh / 2, sw, sh);
        Gfx.DrawSwitch(g, swr, _anim.T, !dim && !Locked);

        // méret + arány-sáv
        int sizeW = (int)(120 * k);
        int sizeX = swr.X - (int)(20 * k) - sizeW;
        string st = dim ? "Nem található" : SizeText;
        var stColor = _working ? Theme.Accent : dim ? Theme.Muted : Theme.Fg;
        Gfx.Text(g, st, Theme.FBodyBold, new Rectangle(sizeX, cy - (int)(19 * k), sizeW, (int)(20 * k)), stColor, TextFormatFlags.Right);
        if (!dim && _fraction >= 0)
        {
            var tr = new RectangleF(sizeX + sizeW - 90 * k, cy + 8 * k, 90 * k, 4 * k);
            Gfx.Fill(g, Theme.Track, tr, 2 * k);
            if (_fraction > 0) Gfx.Fill(g, Theme.Accent, new RectangleF(tr.X, tr.Y, Math.Max(4 * k, tr.Width * _fraction), tr.Height), 2 * k);
        }

        // név + ADMIN jelvény + leírás
        int tx = badge.Right + (int)(14 * k);
        // súgó gomb: kis kör kérdőjellel
        var hr = HelpRect;
        var hc = _helpHover ? Theme.Accent : Theme.Muted;
        if (_helpHover) Gfx.Fill(g, Theme.AccentSoft, new RectangleF(hr.X, hr.Y, hr.Width, hr.Height), hr.Width / 2f);
        using (var pen = new Pen(hc, 1.4f * k))
            g.DrawEllipse(pen, hr.X + 2 * k, hr.Y + 2 * k, hr.Width - 4 * k, hr.Height - 4 * k);
        Gfx.Text(g, "?", Theme.FBodyBold, hr, hc, TextFormatFlags.HorizontalCenter);

        int tw = hr.X - (int)(14 * k) - tx;
        int pillW = 0;
        if (Task.RequiresAdmin) pillW = Gfx.TextWidth(g, "ADMIN", Theme.FTiny) + (int)(14 * k);
        int nameW = Math.Min(Gfx.TextWidth(g, Task.Name, Theme.FHead) + 2, tw - (pillW > 0 ? pillW + (int)(8 * k) : 0));
        Gfx.Text(g, Task.Name, Theme.FHead, new Rectangle(tx, cy - (int)(22 * k), Math.Max(nameW, 10), (int)(20 * k)), dim ? Theme.Muted : Theme.Fg);
        if (pillW > 0)
        {
            var pill = new RectangleF(tx + nameW + 8 * k, cy - 18 * k, pillW, 15 * k);
            Gfx.Fill(g, Gfx.Blend(Theme.Card, Theme.Warn, 0.2f), pill, 7.5f * k);
            Gfx.Text(g, "ADMIN", Theme.FTiny, Rectangle.Round(pill), Theme.Warn, TextFormatFlags.HorizontalCenter);
        }
        Gfx.Text(g, Task.Description, Theme.FSmall, new Rectangle(tx, cy + (int)(1 * k), tw, (int)(18 * k)), Theme.Muted);
    }
}

/// <summary>Meghajtó-kártya: szabad hely, felszabadítható mennyiség és szegmentált sáv.</summary>
internal sealed class DiskCard : DoubleBufferedControl
{
    public string Drive { get; set; } = "C:";
    public long Free { get; set; }
    public long Total { get; set; }
    public long Reclaim { get; set; }
    public string ReclaimCaption { get; set; } = "FELSZABADÍTHATÓ";
    public bool ReclaimDone { get; set; }

    public void Set(long free, long total, long reclaim, string caption, bool done)
    {
        Free = free; Total = total; Reclaim = reclaim; ReclaimCaption = caption; ReclaimDone = done;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Gfx.Sf(this, 1);
        var card = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Gfx.Fill(g, Theme.Card, card, 14 * k);
        Gfx.Stroke(g, Theme.Line, card, 14 * k);

        int pad = (int)(24 * k);
        int innerW = Width - 2 * pad;

        // bal oldal: szabad hely
        Gfx.Text(g, $"{Drive} MEGHAJTÓ  ·  SZABAD HELY", Theme.FTiny, new Rectangle(pad, (int)(16 * k), innerW / 2, (int)(16 * k)), Theme.Muted);
        string freeTxt = MainForm.FormatSize(Free);
        int fw = Gfx.TextWidth(g, freeTxt, Theme.FHero);
        Gfx.Text(g, freeTxt, Theme.FHero, new Rectangle(pad, (int)(32 * k), fw + 4, (int)(38 * k)), Theme.Fg);
        Gfx.Text(g, $"/ {MainForm.FormatSize(Total)}", Theme.FBody,
            new Rectangle(pad + fw + (int)(8 * k), (int)(40 * k), innerW / 2, (int)(28 * k)), Theme.Muted);

        // jobb oldal: felszabadítható / felszabadítva
        var right = new Rectangle(pad + innerW / 2, (int)(16 * k), innerW / 2, (int)(16 * k));
        Gfx.Text(g, ReclaimCaption, Theme.FTiny, right, Theme.Muted, TextFormatFlags.Right);
        Gfx.Text(g, MainForm.FormatSize(Reclaim), Theme.FHero,
            new Rectangle(pad + innerW / 2, (int)(32 * k), innerW / 2, (int)(38 * k)), Reclaim > 0 ? Theme.Accent : Theme.Muted, TextFormatFlags.Right);

        // szegmentált sáv
        var bar = new RectangleF(pad, 84 * k, innerW, 10 * k);
        float rad = bar.Height / 2;
        Gfx.Fill(g, Theme.Track, bar, rad);
        if (Total > 0)
        {
            long used = Math.Max(0, Total - Free);
            long rc = ReclaimDone ? 0 : Math.Min(Reclaim, used);
            float usedW = bar.Width * used / Total;
            float rcW = rc > 0 ? Math.Max(4 * k, bar.Width * rc / Total) : 0;
            using var clip = Gfx.RoundPath(bar, rad);
            var old = g.Clip;
            g.SetClip(clip);
            using (var b = new SolidBrush(Theme.Used))
                g.FillRectangle(b, bar.X, bar.Y, Math.Max(0, usedW - rcW), bar.Height);
            if (rcW > 0)
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillRectangle(b, bar.X + Math.Max(0, usedW - rcW), bar.Y, rcW, bar.Height);
            g.Clip = old;
        }

        // jelmagyarázat
        int ly = (int)(106 * k);
        int x = pad;
        long usedBytes = Math.Max(0, Total - Free);
        x = Legend(g, x, ly, k, Theme.Used, $"Használt  {MainForm.FormatSize(usedBytes)}");
        if (!ReclaimDone && Reclaim > 0) x = Legend(g, x, ly, k, Theme.Accent, $"Felszabadítható  {MainForm.FormatSize(Reclaim)}");
        Legend(g, x, ly, k, Theme.Track, $"Szabad  {MainForm.FormatSize(Free)}");
    }

    private static int Legend(Graphics g, int x, int y, float k, Color dot, string text)
    {
        Gfx.Fill(g, dot, new RectangleF(x, y + 5 * k, 9 * k, 9 * k), 4.5f * k);
        int w = Gfx.TextWidth(g, text, Theme.FSmall);
        Gfx.Text(g, text, Theme.FSmall, new Rectangle(x + (int)(15 * k), y, w + 6, (int)(20 * k)), Theme.Muted);
        return x + (int)(15 * k) + w + (int)(26 * k);
    }
}

/// <summary>Vékony, lekerekített folyamatjelző.</summary>
internal sealed class ThinProgress : DoubleBufferedControl
{
    private int _max = 1, _value;
    public int Maximum { get => _max; set { _max = Math.Max(1, value); Invalidate(); } }
    public int Value { get => _value; set { _value = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width, Height);
        Gfx.Fill(g, Theme.Track, r, Height / 2f);
        float w = Width * Math.Clamp(_value / (float)_max, 0f, 1f);
        if (w > 0) Gfx.Fill(g, Theme.Accent, new RectangleF(0, 0, Math.Max(w, Height), Height), Height / 2f);
    }
}
