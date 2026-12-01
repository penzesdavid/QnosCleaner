using System.Drawing.Drawing2D;

namespace QnosCleaner;

/// <summary>Egy takarítási elem súgója: figyelmeztetés-e, és a következmények rövid leírása.</summary>
internal sealed record HelpInfo(bool Caution, string Text);

internal static class HelpTexts
{
    private static readonly Dictionary<string, HelpInfo> Map = new()
    {
        ["Lomtár"] = new(true,
            "Véglegesen törli a Lomtárban lévő összes fájlt, utána már nem állíthatók vissza. Futtatás előtt érdemes átnézni, nincs-e benne még szükséges fájl."),
        ["Felhasználói Temp"] = new(false,
            "Programok által ideiglenesen létrehozott fájlok. A használatban lévőket a program kihagyja. Nem veszik el semmi fontos, legfeljebb egy-egy program indul lassabban elsőre."),
        ["Windows Temp"] = new(false,
            "A Windows és a telepítők ideiglenes fájljai. Veszélytelen, a használatban lévőket kihagyja. Rendszergazdai jog kell hozzá, anélkül csak részben fut le."),
        ["Összeomlási memóriaképek"] = new(false,
            "Összeomlott programok hibakeresési képei. Csak fejlesztőknek vagy hibajelentéshez hasznosak, a törlésük nem okoz problémát."),
        ["Shader gyorsítótárak (GPU / DirectX)"] = new(false,
            "Játékok előre lefordított shaderei. Játékindításkor újraépülnek, ezért az első indítás vagy az első pályák kicsit lassabbak, akadozóbbak lehetnek."),
        ["VS Code / Cursor gyorsítótár"] = new(false,
            "Csak a Cache és CachedData mappákat törli. A beállításaid, bővítményeid és munkaterületeid megmaradnak. Az első indítás kicsit lassabb lehet, érdemes előtte bezárni az editort."),
        ["Böngésző gyorsítótárak"] = new(false,
            "Csak a gyorsítótárat törli (Chrome, Edge, Brave, Vivaldi, Opera, Firefox). A jelszavak, könyvjelzők és bejelentkezések megmaradnak. Az oldalak első betöltése lassabb lehet. Zárd be a böngészőt, különben kevesebbet tud törölni."),
        ["CapCut gyorsítótár"] = new(false,
            "Előnézeti és proxy fájlok. A mentett projektek nem vesznek el, a CapCut megnyitáskor újragenerálja őket (ez eltarthat egy ideig)."),
        ["NVIDIA driver letöltések"] = new(true,
            "Régi, már telepített driver-telepítők. A futó drivert nem érinti. Ha később korábbi driververzióra szeretnél visszatérni, újra le kell tölteni. Rendszergazdai jog kell hozzá."),
        ["npm cache"] = new(false,
            "Letöltött npm csomagok másolatai. A következő npm install újra letölti őket, ehhez internet kell, és lassabb lesz. A projekteid nem sérülnek."),
        ["npx és egyéb npm cache"] = new(false,
            "Az npx által letöltött csomagok és az npm előre épített bináris- és naplófájljai. Ezeket az npm cache clean nem törli, ezért külön elem. Az npx következő használatakor újra letöltődnek, ehhez internet kell."),
        ["pnpm store"] = new(false,
            "Csak a már egyetlen projekt által sem használt csomagokat távolítja el. A projektjeid nem sérülnek, a hiányzó csomagok szükség esetén újra letöltődnek."),
        ["Yarn cache"] = new(false,
            "Letöltött Yarn csomagok másolatai. A következő telepítésnél újra letöltődnek, ehhez internet kell. A projekteid nem sérülnek."),
        ["pip cache"] = new(false,
            "Letöltött Python csomagok és buildelt wheel-ek. A következő pip install újra letölti őket. A telepített csomagokat nem érinti."),
        ["NuGet cache"] = new(false,
            "Letöltött .NET csomagok az összes helyi gyorsítótárból. Az első build lassabb lesz, mert a csomagok újra letöltődnek, offline fordításnál gondot okozhat."),
    };

    public static HelpInfo Get(string name) =>
        Map.TryGetValue(name, out var h) ? h : new(false, "Ideiglenes vagy gyorsítótár jellegű fájlok. Törlésük általában nem okoz problémát, a programok újra létrehozzák őket.");
}

/// <summary>Kis, kattintásra megjelenő súgó-felugró. Elveszett fókusznál vagy Esc-re bezárul.</summary>
internal sealed class HelpPopup : Form
{
    private readonly string _title;
    private readonly HelpInfo _info;
    private readonly float _k;

    public HelpPopup(string title, HelpInfo info, Control anchor, Rectangle anchorScreenRect)
    {
        _title = title;
        _info = info;
        _k = anchor.DeviceDpi / 96f;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        DoubleBuffered = true;

        int w = (int)(380 * _k), pad = (int)(18 * _k);
        int textH;
        using (var mg = CreateGraphics())
        {
            _lines = Wrap(mg, info.Text, Theme.FBody, w - 2 * pad);
            _lineH = TextRenderer.MeasureText(mg, "Ag", Theme.FBody, Size.Empty, TextFormatFlags.NoPadding).Height + (int)(3 * _k);
            textH = _lines.Count * _lineH;
        }
        int h = pad + (int)(22 * _k) + (int)(8 * _k) + (int)(20 * _k) + (int)(12 * _k) + textH + pad;
        Size = new Size(w, h);

        var wa = Screen.FromRectangle(anchorScreenRect).WorkingArea;
        int x = Math.Clamp(anchorScreenRect.Right - w, wa.Left + 8, wa.Right - w - 8);
        int y = anchorScreenRect.Bottom + (int)(6 * _k);
        if (y + h > wa.Bottom - 8) y = anchorScreenRect.Top - h - (int)(6 * _k);
        Location = new Point(x, Math.Max(wa.Top + 8, y));

        BackColor = Theme.Card;
        Deactivate += (_, _) => Close();
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    protected override bool ShowWithoutActivation => false;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Card);
        using (var pen = new Pen(Theme.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

        int pad = (int)(18 * _k);
        int w = Width - 2 * pad;
        int y = pad;
        Gfx.Text(g, _title, Theme.FHead, new Rectangle(pad, y, w, (int)(22 * _k)), Theme.Fg);
        y += (int)(30 * _k);

        string label = _info.Caution ? "FIGYELEM" : "VESZÉLYTELEN";
        var col = _info.Caution ? Theme.Warn : Theme.Accent;
        int pw = Gfx.TextWidth(g, label, Theme.FTiny) + (int)(18 * _k);
        var pill = new RectangleF(pad, y, pw, 20 * _k);
        Gfx.Fill(g, Gfx.Blend(Theme.Card, col, 0.2f), pill, 10 * _k);
        Gfx.Text(g, label, Theme.FTiny, Rectangle.Round(pill), col, TextFormatFlags.HorizontalCenter);
        y += (int)(32 * _k);

        for (int i = 0; i < _lines.Count; i++)
            TextRenderer.DrawText(g, _lines[i], Theme.FBody, new Point(pad, y + i * _lineH), Theme.Fg, TextFormatFlags.NoPadding);
    }

    private readonly List<string> _lines;
    private readonly int _lineH;

    /// <summary>Saját szóköz-alapú tördelés (a rendszer tördelője itt szót vágott ketté).</summary>
    private static List<string> Wrap(Graphics g, string text, Font f, int width)
    {
        var lines = new List<string>();
        string cur = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string cand = cur.Length == 0 ? word : cur + " " + word;
            if (cur.Length > 0 && TextRenderer.MeasureText(g, cand, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width > width)
            {
                lines.Add(cur);
                cur = word;
            }
            else cur = cand;
        }
        if (cur.Length > 0) lines.Add(cur);
        return lines;
    }
}
