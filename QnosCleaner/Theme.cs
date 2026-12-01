using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace QnosCleaner;

/// <summary>Világos / sötét téma kézi alkalmazása WinForms vezérlőkre.</summary>
public static class Theme
{
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hWnd, string? appName, string? idList);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hWnd, int attr, ref int value, int size);

    public static bool Dark { get; private set; }

    public static Color Bg => Dark ? Color.FromArgb(30, 30, 30) : SystemColors.Control;
    public static Color Surface => Dark ? Color.FromArgb(37, 37, 38) : SystemColors.Window;
    public static Color Fg => Dark ? Color.FromArgb(230, 230, 230) : SystemColors.ControlText;
    public static Color Muted => Dark ? Color.FromArgb(130, 130, 130) : SystemColors.GrayText;
    private static Color ButtonBg => Dark ? Color.FromArgb(55, 55, 60) : SystemColors.Control;
    private static Color Border => Dark ? Color.FromArgb(85, 85, 90) : SystemColors.ControlDark;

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
        if (form.IsHandleCreated) SetTitleBar(form.Handle, dark);
        else form.HandleCreated += (_, _) => SetTitleBar(form.Handle, Dark);
        Style(form);
        form.ResumeLayout(true);
        form.Invalidate(true);
    }

    private static void SetTitleBar(IntPtr h, bool dark)
    {
        int v = dark ? 1 : 0;
        DwmSetWindowAttribute(h, 20, ref v, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(h, 19, ref v, sizeof(int)); // régebbi Win10 buildekhez
    }

    private static void Style(Control c)
    {
        switch (c)
        {
            case Button b:
                b.FlatStyle = Dark ? FlatStyle.Flat : FlatStyle.Standard;
                b.UseVisualStyleBackColor = !Dark;
                b.BackColor = ButtonBg;
                b.ForeColor = Fg;
                b.FlatAppearance.BorderColor = Border;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(70, 70, 76);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(90, 90, 98);
                break;
            case ListView lv:
                lv.BackColor = Surface;
                lv.ForeColor = Fg;
                lv.BorderStyle = Dark ? BorderStyle.None : BorderStyle.Fixed3D;
                SetWindowTheme(lv.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                if (!lv.OwnerDraw)
                {
                    // A fejléc saját rajzolása (a rendszer-téma fehér vagy olvashatatlan lenne sötétben)
                    lv.OwnerDraw = true;
                    lv.DrawItem += (_, e) => e.DrawDefault = true;
                    lv.DrawSubItem += (_, e) => e.DrawDefault = true;
                    lv.DrawColumnHeader += (_, e) =>
                    {
                        if (!Dark) { e.DrawDefault = true; return; }
                        using var bg = new SolidBrush(Color.FromArgb(45, 45, 48));
                        e.Graphics.FillRectangle(bg, e.Bounds);
                        using var line = new Pen(Color.FromArgb(85, 85, 90));
                        e.Graphics.DrawLine(line, e.Bounds.Right - 1, e.Bounds.Top, e.Bounds.Right - 1, e.Bounds.Bottom);
                        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine
                                    | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
                        var r = Rectangle.Inflate(e.Bounds, -6, 0);
                        TextRenderer.DrawText(e.Graphics, e.Header!.Text, e.Font, r, Fg, flags);
                    };
                }
                break;
            case TextBox tb:
                tb.BackColor = Surface;
                tb.ForeColor = Fg;
                tb.BorderStyle = Dark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
                SetWindowTheme(tb.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);
                break;
            case CheckBox:
            case Label:
                c.ForeColor = Fg;
                c.BackColor = Color.Transparent;
                break;
            default:
                c.BackColor = Bg;
                c.ForeColor = Fg;
                break;
        }
        foreach (Control child in c.Controls) Style(child);
    }
}
