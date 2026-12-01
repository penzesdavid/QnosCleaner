using System.Diagnostics;
using System.Security.Principal;

namespace QnosCleaner;

public sealed class MainForm : Form
{
    private const string ScheduleName = "QnosCleaner";

    private readonly List<CleanTask> _tasks = TaskCatalog.Build();
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly List<TaskRow> _rows = new();
    private readonly ToolTip _tip = new() { InitialDelay = 400, ReshowDelay = 200 };

    // oldalsáv
    private readonly SurfacePanel _sidebar = new() { Kind = SurfacePanel.Kinds.Sidebar };
    private readonly ModernButton _scanBtn = new() { Text = "Újraelemzés", Glyph = "", Style = BtnStyle.Ghost, LeftAlign = true };
    private readonly ModernButton _nodeBtn = new() { Text = "node_modules kereső", Glyph = "", Style = BtnStyle.Ghost, LeftAlign = true };
    private readonly ModernButton _cleanmgrBtn = new() { Text = "Lemezkarbantartó", Glyph = "", Style = BtnStyle.Ghost, LeftAlign = true };
    private readonly ModernButton _logBtn = new() { Text = "Napló megnyitása", Glyph = "", Style = BtnStyle.Ghost, LeftAlign = true };
    private readonly SwitchRow _scheduleRow = new() { Text = "Heti ütemezés", Glyph = "" };
    private readonly SwitchRow _themeRow = new() { Text = "Sötét téma", Glyph = "" };
    private readonly ModernButton _adminBtn = new() { Text = "Futtatás adminként", Glyph = "", Style = BtnStyle.Secondary };

    // tartalom
    private readonly Label _title = new() { Text = "Lemeztisztítás", AutoSize = true, Font = Theme.FTitle };
    private readonly Label _subtitle = new() { Text = "Válaszd ki, mit szeretnél törölni. A méretek az elemzés után jelennek meg.", AutoSize = true, Font = Theme.FBody, Tag = "muted" };
    private readonly DiskCard _disk = new();
    private readonly Label _listTitle = new() { Text = "Takarítási elemek", AutoSize = true, Font = Theme.FHead };
    private readonly Label _countLabel = new() { AutoSize = false, TextAlign = ContentAlignment.MiddleRight, Font = Theme.FSmall, Tag = "muted" };
    private readonly ModernButton _allBtn = new() { Text = "Mind", Style = BtnStyle.Secondary, Font = Theme.FSmall };
    private readonly ModernButton _noneBtn = new() { Text = "Egyik sem", Style = BtnStyle.Secondary, Font = Theme.FSmall };
    private readonly Panel _list = new() { AutoScroll = true };
    private readonly Panel _host = new();

    // alsó sáv
    private readonly Label _status = new() { Text = "Kész.", AutoSize = false, Font = Theme.FBody, Tag = "muted" };
    private readonly ThinProgress _progress = new() { Visible = false };
    private readonly ModernButton _logToggle = new() { Text = "Napló", Glyph = "", Style = BtnStyle.Secondary };
    private readonly ModernButton _cleanBtn = new() { Text = "Tisztítás indítása", Glyph = "", Style = BtnStyle.Primary };
    private readonly SurfacePanel _logCard = new() { Visible = false, Padding = new Padding(12, 10, 8, 10) };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Tag = "flat", Dock = DockStyle.Fill, Font = Theme.FMono };

    private bool _busy;
    private bool _scheduled;
    private bool _logOpen;
    private bool _afterClean;

    private static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private int S(float v) => Gfx.S(this, v);

    private static string GlyphFor(string name)
    {
        if (name.StartsWith("Lomtár")) return "";
        if (name.Contains("Temp")) return "";
        if (name.Contains("Összeomlás")) return "";
        if (name.Contains("Shader")) return "";
        if (name.Contains("Code") || name.Contains("Cursor")) return "";
        if (name.Contains("Böngésző")) return "";
        if (name.Contains("CapCut")) return "";
        if (name.Contains("NVIDIA")) return "";
        return ""; // csomag / cache
    }

    public MainForm()
    {
        Text = "QnosCleaner – Lemeztisztító" + (IsAdmin() ? " (rendszergazda)" : "");
        Font = Theme.FBody;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        MinimumSize = new Size(940, 640);
        Size = new Size(1120, 780);
        StartPosition = FormStartPosition.CenterScreen;

        // sorok
        foreach (var t in _tasks)
        {
            bool chk = _settings.Checked.TryGetValue(t.Name, out var saved) ? saved : t.DefaultChecked;
            var row = new TaskRow(t, GlyphFor(t.Name)) { Checked = chk };
            row.CheckedChanged += (_, _) => { _afterClean = false; UpdateSelection(); };
            _tip.SetToolTip(row, t.Description);
            row.HelpClicked += (_, _) => ShowHelp(row);
            _rows.Add(row);
            _host.Controls.Add(row);
        }
        _list.Controls.Add(_host);

        _sidebar.Controls.AddRange(new Control[] { _scanBtn, _nodeBtn, _cleanmgrBtn, _logBtn, _scheduleRow, _themeRow, _adminBtn });
        _adminBtn.Visible = !IsAdmin();
        _sidebar.Paint += (_, e) => PaintBrand(e.Graphics);

        _logCard.Controls.Add(_log);

        Controls.AddRange(new Control[]
        {
            _title, _subtitle, _disk, _listTitle, _countLabel, _allBtn, _noneBtn, _list,
            _status, _progress, _logToggle, _cleanBtn, _logCard, _sidebar,
        });

        // események
        _scanBtn.Click += async (_, _) => await ScanAsync();
        _cleanBtn.Click += async (_, _) => await CleanAsync();
        _adminBtn.Click += (_, _) => RestartAsAdmin();
        _nodeBtn.Click += (_, _) => { using var f = new NodeModulesForm(); f.ShowDialog(this); };
        _logBtn.Click += (_, _) => OpenLog();
        _scheduleRow.Toggled += async (_, _) => await ToggleScheduleAsync();
        _cleanmgrBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d C") { UseShellExecute = true }); }
            catch (Exception ex) { Log("cleanmgr hiba: " + ex.Message); }
        };
        _allBtn.Click += (_, _) => { foreach (var r in _rows.Where(r => !r.Unavailable)) r.Checked = true; };
        _noneBtn.Click += (_, _) => { foreach (var r in _rows) r.Checked = false; };
        _logToggle.Click += (_, _) => SetLogOpen(!_logOpen);
        _list.ClientSizeChanged += (_, _) => LayoutRows();
        ClientSizeChanged += (_, _) => DoLayout();
        Load += (_, _) => DoLayout();

        // téma
        bool dark = _settings.Dark ?? Theme.SystemPrefersDark();
        _themeRow.Checked = dark;
        Theme.Apply(this, dark);
        _themeRow.Toggled += (_, _) =>
        {
            _themeRow.Checked = !_themeRow.Checked;
            Theme.Apply(this, _themeRow.Checked);
            _settings.Dark = _themeRow.Checked;
            _settings.Save();
        };

        FormClosing += (_, e) =>
        {
            if (_busy && MessageBox.Show(this, "Épp folyamatban van egy művelet. Biztosan kilépsz?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            SaveChecked();
        };
        Shown += async (_, _) =>
        {
            UpdateDisk();
            _ = RefreshScheduleStateAsync();
            await ScanAsync();
        };

        DoLayout();
        UpdateSelection();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        DoLayout();
    }

    // ---- Megjelenés ----

    private void PaintBrand(Graphics g)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float k = Gfx.Sf(this, 1);
        var badge = new Rectangle((int)(20 * k), (int)(26 * k), (int)(44 * k), (int)(44 * k));
        Gfx.Fill(g, Theme.Accent, badge, 12 * k);
        Gfx.Glyph(g, "", 16f, badge, Theme.AccentFg);
        Gfx.Text(g, "QnosCleaner", Theme.FHead, new Rectangle(badge.Right + (int)(12 * k), badge.Y, (int)(160 * k), (int)(24 * k)), Theme.Fg);
        Gfx.Text(g, IsAdmin() ? "Rendszergazda mód" : "Lemeztisztító", Theme.FSmall,
            new Rectangle(badge.Right + (int)(12 * k), badge.Y + (int)(22 * k), (int)(160 * k), (int)(20 * k)),
            IsAdmin() ? Theme.Warn : Theme.Muted);
    }

    private HelpPopup? _help;

    private void ShowHelp(TaskRow row)
    {
        _help?.Close();
        var rect = row.RectangleToScreen(row.HelpRect);
        _help = new HelpPopup(row.Task.Name, HelpTexts.Get(row.Task.Name), row, rect);
        _help.FormClosed += (_, _) => _help = null;
        _help.Show(this);
    }

    private void SetLogOpen(bool open)
    {
        _logOpen = open;
        _logToggle.Glyph = open ? "" : "";
        _logCard.Visible = open;
        _logToggle.Invalidate();
        DoLayout();
    }

    private void DoLayout()
    {
        int W = ClientSize.Width, H = ClientSize.Height;
        if (W <= 0 || H <= 0 || _sidebar == null) return;
        SuspendLayout();

        // oldalsáv
        int sbw = S(250);
        _sidebar.SetBounds(0, 0, sbw, H);
        int pad = S(16), bw = sbw - 2 * pad, bh = S(42), gap = S(4);
        int y = S(100);
        foreach (var b in new[] { _scanBtn, _nodeBtn, _cleanmgrBtn, _logBtn })
        {
            b.SetBounds(pad, y, bw, bh);
            y += bh + gap;
        }
        y += S(12);
        _scheduleRow.SetBounds(pad, y, bw, bh);
        int by = H - pad - bh;
        _themeRow.SetBounds(pad, by, bw, bh);
        _adminBtn.SetBounds(pad, by - S(12) - bh, bw, bh);

        // tartalom
        int x0 = sbw + S(32), cw = W - x0 - S(32);
        if (cw < S(300)) { ResumeLayout(); return; }
        _title.Location = new Point(x0, S(22));
        _subtitle.Location = new Point(x0, _title.Bottom + S(2));
        _disk.SetBounds(x0, S(98), cw, S(144));

        int ly = _disk.Bottom + S(22), hb = S(30);
        _listTitle.Location = new Point(x0, ly + (hb - _listTitle.Height) / 2);
        _noneBtn.SetBounds(x0 + cw - S(92), ly, S(92), hb);
        _allBtn.SetBounds(_noneBtn.Left - S(6) - S(62), ly, S(62), hb);
        _countLabel.SetBounds(_allBtn.Left - S(10) - S(170), ly, S(170), hb);

        int actionH = S(84), actionTop = H - actionH;
        int logH = _logOpen ? S(180) : 0;
        int listTop = ly + hb + S(8);
        int listBottom = actionTop - logH - S(4);
        _list.SetBounds(x0, listTop, cw, Math.Max(S(80), listBottom - listTop));

        if (_logOpen) _logCard.SetBounds(x0, actionTop - logH + S(6), cw, logH - S(14));

        int btnH = S(46), aby = actionTop + (actionH - btnH) / 2;
        _cleanBtn.SetBounds(x0 + cw - S(270), aby, S(270), btnH);
        _logToggle.SetBounds(_cleanBtn.Left - S(10) - S(112), aby, S(112), btnH);
        int sw = Math.Max(S(100), _logToggle.Left - S(18) - x0);
        _status.SetBounds(x0, aby + S(2), sw, S(22));
        _progress.SetBounds(x0, aby + S(30), sw, S(6));

        ResumeLayout(true);
        LayoutRows();
    }

    private void LayoutRows()
    {
        int w = _list.ClientSize.Width;
        if (w <= 0) return;
        int rh = S(72);
        for (int i = 0; i < _rows.Count; i++) _rows[i].SetBounds(0, i * rh, w, rh);
        _host.Width = w;
        _host.Height = _rows.Count * rh;
    }

    private void RecomputeFractions()
    {
        long max = _rows.Where(r => r.SizeBytes > 0).Select(r => r.SizeBytes!.Value).DefaultIfEmpty(0).Max();
        foreach (var row in _rows)
            row.Fraction = row.SizeBytes > 0 && max > 0 ? (float)row.SizeBytes.Value / max : 0f;
    }

    private void UpdateSelection()
    {
        long total = _rows.Where(r => r.Checked && r.SizeBytes > 0).Sum(r => r.SizeBytes!.Value);
        int n = _rows.Count(r => r.Checked);
        _countLabel.Text = $"{n} / {_rows.Count} kijelölve";
        if (!_afterClean) _disk.Set(_disk.Free, _disk.Total, total, "KIJELÖLT, FELSZABADÍTHATÓ", false);
        _cleanBtn.Text = total > 0 ? $"Tisztítás indítása  ·  {FormatSize(total)}" : "Tisztítás indítása";
        _cleanBtn.Invalidate();
    }

    // ---- Logika (változatlan működés) ----

    private void SaveChecked()
    {
        foreach (var row in _rows)
            _settings.Checked[row.Task.Name] = row.Checked;
        _settings.Dark = _themeRow.Checked;
        _settings.Save();
    }

    private void Log(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(msg)); return; }
        _log.AppendText(msg + Environment.NewLine);
        AppLog.Write(msg.Trim());
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _scanBtn.Enabled = _cleanBtn.Enabled = _nodeBtn.Enabled = _scheduleRow.Enabled = _allBtn.Enabled = _noneBtn.Enabled = !busy;
        foreach (var r in _rows) r.Locked = busy;
        _progress.Visible = busy;
        foreach (var r in _rows) r.Invalidate();
        UseWaitCursor = busy;
    }

    public static string FormatSize(long bytes)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.##} {u[i]}";
    }

    private static string SizeText(long? s) => s switch
    {
        null => "ismeretlen",
        -1 => "nincs",
        _ => FormatSize(s.Value),
    };

    private void UpdateDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
            var d = new DriveInfo(root);
            _disk.Drive = root.TrimEnd('\\');
            _disk.Set(d.AvailableFreeSpace, d.TotalSize, _disk.Reclaim, _disk.ReclaimCaption, _disk.ReclaimDone);
        }
        catch { }
    }

    private static long? SystemDriveFree()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch { return null; }
    }

    private void OpenLog()
    {
        try
        {
            if (!File.Exists(AppLog.FilePath)) { Directory.CreateDirectory(AppSettings.Dir); File.WriteAllText(AppLog.FilePath, ""); }
            Process.Start(new ProcessStartInfo(AppLog.FilePath) { UseShellExecute = true });
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
    }

    private async Task ScanAsync()
    {
        if (_busy) return;
        SetBusy(true);
        _afterClean = false;
        _status.Text = "Elemzés...";
        _progress.Maximum = _rows.Count;
        _progress.Value = 0;
        foreach (var row in _rows)
        {
            var t = row.Task;
            row.SizeText = "...";
            row.Invalidate();
            long? size = null;
            try { size = await t.ScanAsync(); } catch (Exception ex) { Log($"{t.Name}: {ex.Message}"); }
            row.SizeBytes = size;
            row.SizeText = SizeText(size);
            row.Unavailable = size == -1;
            if (size == -1) row.Checked = false;
            _progress.Value++;
        }
        RecomputeFractions();
        _status.Text = "Elemzés kész.";
        UpdateDisk();
        UpdateSelection();
        SetBusy(false);
    }

    private async Task CleanAsync()
    {
        if (_busy) return;
        var selected = _rows.Where(r => r.Checked).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Nincs kijelölt elem.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var names = string.Join("\n", selected.Select(r => "• " + r.Task.Name));
        if (MessageBox.Show(this, $"A következő elemek törlődnek:\n\n{names}\n\nA törlés nem vonható vissza. Folytatod?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SaveChecked();
        SetBusy(true);
        SetLogOpen(true);
        _progress.Maximum = selected.Count;
        _progress.Value = 0;
        long freed = 0;
        long? freeBefore = SystemDriveFree();
        foreach (var row in selected)
        {
            var t = row.Task;
            _status.Text = $"Tisztítás: {t.Name}";
            row.Working = true;
            row.SizeText = "törlés...";
            Log($"▶ {t.Name}");
            try
            {
                long f = await t.CleanAsync(Log);
                freed += f;
                Log($"  Felszabadítva: {FormatSize(f)}");
                // A valós maradék méretet mérjük újra (használatban lévő fájlok ott maradhatnak)
                long? left = null;
                try { left = await t.ScanAsync(); } catch { }
                row.SizeBytes = left;
                row.Unavailable = left == -1;
                row.SizeText = SizeText(left);
                if (left > 0) Log($"  Maradt: {FormatSize(left.Value)} (használatban lévő vagy védett fájlok)");
            }
            catch (Exception ex) { Log($"  Hiba: {ex.Message}"); row.SizeText = "hiba"; }
            row.Working = false;
            _progress.Value++;
        }
        RecomputeFractions();
        _status.Text = "Tisztítás kész.";
        // A feladatok a fájlok logikai méretét összegzik; a lemezen ténylegesen felszabaduló hely
        // ennél több (fürtméretre kerekítés, MFT-bejegyzések, mérés nélküli feladatok pl. pnpm).
        // Ezért a rendszermeghajtó szabad helyének tényleges változását is mérjük és ezt mutatjuk.
        long? freeAfter = SystemDriveFree();
        long? driveDelta = freeBefore is long b && freeAfter is long a ? a - b : null;
        Log($"✔ Összesen felszabadítva (fájlméretek alapján): {FormatSize(freed)}");
        if (driveDelta is long dd)
            Log($"✔ A {_disk.Drive} meghajtón ténylegesen felszabadult: {FormatSize(Math.Max(0, dd))}");
        _afterClean = true;
        UpdateDisk();
        long shown = driveDelta is long d2 && d2 > 0 ? d2 : freed;
        _disk.Set(_disk.Free, _disk.Total, shown, "FELSZABADÍTVA", true);
        _cleanBtn.Text = "Tisztítás indítása";
        SetBusy(false);
    }

    // ---- Heti ütemezés (Windows Feladatütemező, aktuális felhasználó) ----

    private static Task<int> RunSchtasks(string args) => Task.Run(() =>
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode;
        }
        catch { return -1; }
    });

    private async Task RefreshScheduleStateAsync()
    {
        _scheduled = await RunSchtasks($"/Query /TN {ScheduleName}") == 0;
        _scheduleRow.Checked = _scheduled;
    }

    private async Task ToggleScheduleAsync()
    {
        if (_scheduled)
        {
            if (MessageBox.Show(this, "Kikapcsolod a heti automatikus tisztítást?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            await RunSchtasks($"/Delete /TN {ScheduleName} /F");
        }
        else
        {
            SaveChecked();
            if (MessageBox.Show(this,
                    "Minden vasárnap 12:00-kor (ha a gép be van kapcsolva) csendben lefut a tisztítás a jelenleg kipipált elemekkel, a felhasználói jogoddal. A rendszergazdai elemeket ilyenkor kihagyja.\n\nBekapcsolod?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string exe = Environment.ProcessPath!;
            int code = await RunSchtasks($"/Create /TN {ScheduleName} /SC WEEKLY /D SUN /ST 12:00 /F /TR \"\\\"{exe}\\\" --auto\"");
            if (code != 0) MessageBox.Show(this, "Az ütemezés létrehozása nem sikerült.", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        await RefreshScheduleStateAsync();
    }

    private void RestartAsAdmin()
    {
        try
        {
            SaveChecked();
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (System.ComponentModel.Win32Exception) { /* a felhasználó elutasította az UAC-t */ }
    }
}
