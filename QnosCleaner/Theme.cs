using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QnosCleaner;

/// <summary>Világos / sötét téma: színpaletta, betűk és a hagyományos vezérlők kézi témázása.</summary>
public static class Theme
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? appName, string? idList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);

    public static bool Dark { get; private set; }

    private static Color Rgb(int r, int g, int b) => Color.FromArgb(r, g, b);

    // ---- Paletta ----
    public static Color Bg => Dark ? Rgb(13, 15, 19) : Rgb(243, 245, 248);
    public static Color Sidebar => Dark ? Rgb(18, 20, 25) : Rgb(234, 238, 243);
    public static Color Card => Dark ? Rgb(24, 27, 33) : Color.White;
    public static Color CardHover => Dark ? Rgb(32, 36, 44) : Rgb(245, 247, 250);
    public static Color Line => Dark ? Rgb(40, 45, 55) : Rgb(224, 228, 235);
    public static Color Fg => Dark ? Rgb(232, 234, 238) : Rgb(21, 26, 34);
    public static Color Muted => Dark ? Rgb(138, 146, 160) : Rgb(107, 116, 128);
    public static Color Accent => Dark ? Rgb(45, 212, 191) : Rgb(13, 148, 136);
    public static Color AccentFg => Dark ? Rgb(5, 28, 25) : Color.White;
    public static Color AccentSoft => Gfx.Blend(Card, Accent, Dark ? 0.16f : 0.12f);
    public static Color Warn => Dark ? Rgb(251, 191, 36) : Rgb(180, 103, 6);
    public static Color Track => Dark ? Rgb(44, 49, 60) : Rgb(226, 230, 237);
    public static Color Used => Dark ? Rgb(104, 116, 140) : Rgb(140, 152, 172);

    /// <summary>A hagyományos vezérlők (TextBox, ListView) felülete.</summary>
    public static Color Surface => Card;

    // ---- Betűk ----
    private static Font Mk(string family, float pt, FontStyle st = FontStyle.Regular) => new(family, pt, st, GraphicsUnit.Point);
    public static readonly Font FTitle = Mk("Segoe UI Semibold", 21f);
    public static readonly Font FHero = Mk("Segoe UI Semibold", 23f);
    public static readonly Font FHead = Mk("Segoe UI Semibold", 10.5f);
    public static readonly Font FBody = Mk("Segoe UI", 9.5f);
    public static readonly Font FBodyBold = Mk("Segoe UI Semibold", 9.5f);
    public static readonly Font FSmall = Mk("Segoe UI", 8.75f);
    public static readonly Font FTiny = Mk("Segoe UI Semibold", 7.5f);
    public static readonly Font FMono = Mk("Cascadia Mono", 9f);

    private static readonly string IconFamily =
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    private static readonly Dictionary<float, Font> IconFonts = new();

    internal static Font Icon(float pt)
    {
        lock (IconFonts)
        {
            if (!IconFonts.TryGetValue(pt, out var f)) IconFonts[pt] = f = Mk(IconFamily, pt);
            return f;
        }
    }

    public static bool SystemPrefersDark()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
        catch { return false; }
    }

    public static void Apply(Form form, bool dark)
    {
        Dark = dark;
        form.SuspendLayout();
        form.BackColor = Bg;
        form.ForeColor = Fg;
        if (form.IsHandleCreated) SetTitleBar(form.Handle);
        else form.HandleCreated += (_, _) => SetTitleBar(form.Handle);
        Style(form);
        form.ResumeLayout(true);
        form.Invalidate(true);
    }

    private static void SetTitleBar(IntPtr h)
    {
        int d = Dark ? 1 : 0;
        DwmSetWindowAttribute(h, 20, ref d, sizeof(int)); // sötét címsor
        DwmSetWindowAttribute(h, 19, ref d, sizeof(int)); // régebbi Win10 buildekhez
        // Win11: a címsor színe illeszkedik az ablak hátteréhez (régebbi rendszeren hatástalan)
        int cap = Dark ? ToRef(Bg) : unchecked((int)0xFFFFFFFF);
        int txt = Dark ? ToRef(Fg) : unchecked((int)0xFFFFFFFF);
        DwmSetWindowAttribute(h, 35, ref cap, sizeof(int));
        DwmSetWindowAttribute(h, 36, ref txt, sizeof(int));
    }

    private static int ToRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    private static void Style(Control c)
    {
        switch (c)
        {
            case IThemed:
                c.Invalidate();
                break;
            case Button b:
                b.FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                b.UseVisualStyleBackColor = !Dark;
                b.BackColor = Card;
                b.ForeColor = Fg;
                b.FlatAppearance.BorderColor = Line;
                break;
            case ListView lv:
                lv.BackColor = Surface;
                lv.ForeColor = Fg;
                lv.BorderStyle = BorderStyle.None;
                SetWindowTheme(lv.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                if (!lv.OwnerDraw)
                {
                    // Saját fejléc-rajzolás (a rendszer-téma sötétben fehér vagy olvashatatlan lenne)
                    lv.OwnerDraw = true;
                    lv.DrawItem += (_, e) => e.DrawDefault = true;
                    lv.DrawSubItem += (_, e) => e.DrawDefault = true;
                    lv.DrawColumnHeader += (_, e) =>
                    {
                        using var bg = new SolidBrush(Gfx.Blend(Card, Fg, 0.05f));
                        e.Graphics.FillRectangle(bg, e.Bounds);
                        using var line = new Pen(Line);
                        e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine
                                    | TextFormatFlags.NoPadding
                                    | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
                        var r = Rectangle.Inflate(e.Bounds, -10, 0);
                        TextRenderer.DrawText(e.Graphics, e.Header!.Text, FBodyBold, r, Muted, flags);
                    };
                }
                break;
            case TextBox tb:
                tb.BackColor = Surface;
                tb.ForeColor = Fg;
                tb.BorderStyle = tb.Tag as string == "flat" ? BorderStyle.None : (Dark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D);
                SetWindowTheme(tb.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                break;
            case CheckBox:
            case Label:
                c.ForeColor = c.Tag as string == "muted" ? Muted : (c.Tag as string == "accent" ? Accent : Fg);
                c.BackColor = Color.Transparent;
                break;
            case Panel p when p.AutoScroll:
                p.BackColor = Bg;
                SetWindowTheme(p.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                break;
            default:
                c.BackColor = Bg;
                c.ForeColor = Fg;
                break;
        }
        foreach (Control child in c.Controls) Style(child);
    }
}
