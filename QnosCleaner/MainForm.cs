using System.Diagnostics;
using System.Security.Principal;

namespace QnosCleaner;

public sealed class MainForm : Form
{
    private const string ScheduleName = "QnosCleaner";

    private readonly List<CleanTask> _tasks = TaskCatalog.Build();
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly ListView _list = new();
    private readonly Button _scanBtn = new() { Text = "Elemzés" };
    private readonly Button _cleanBtn = new() { Text = "Tisztítás" };
    private readonly Button _nodeBtn = new() { Text = "node_modules kereső" };
    private readonly Button _cleanmgrBtn = new() { Text = "Lemezkarbantartó (cleanmgr)" };
    private readonly Button _scheduleBtn = new() { Text = "Heti ütemezés: ..." };
    private readonly Button _logBtn = new() { Text = "Napló megnyitása" };
    private readonly Button _adminBtn = new() { Text = "Újraindítás rendszergazdaként" };
    private readonly CheckBox _darkChk = new() { Text = "Sötét téma", AutoSize = true, Margin = new Padding(12, 7, 0, 0) };
    private readonly ProgressBar _progress = new() { Style = ProgressBarStyle.Continuous };
    private readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Label _status = new() { AutoSize = true, Text = "Kész." };
    private readonly Label _total = new() { AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
    private readonly Label _disk = new() { AutoSize = true };
    private bool _busy;
    private bool _scheduled;

    private static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public MainForm()
    {
        Text = "QnosCleaner – Lemeztisztító" + (IsAdmin() ? " (rendszergazda)" : "");
        Font = new Font("Segoe UI", 9f);
        MinimumSize = new Size(820, 540);
        Size = new Size(980, 680);
        StartPosition = FormStartPosition.CenterScreen;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        foreach (var b in new[] { _scanBtn, _cleanBtn, _nodeBtn, _cleanmgrBtn, _scheduleBtn, _logBtn, _adminBtn })
        {
            b.AutoSize = true;
            b.Padding = new Padding(8, 3, 8, 3);
            top.Controls.Add(b);
        }
        top.Controls.Add(_darkChk);
        _adminBtn.Visible = !IsAdmin();

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.CheckBoxes = true;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.Columns.Add("Elem", 280);
        _list.Columns.Add("Méret", 100, HorizontalAlignment.Right);
        _list.Columns.Add("Megjegyzés", 540);
        foreach (var t in _tasks)
        {
            bool chk = _settings.Checked.TryGetValue(t.Name, out var saved) ? saved : t.DefaultChecked;
            var item = new ListViewItem(t.Name + (t.RequiresAdmin ? "  (admin)" : "")) { Checked = chk, Tag = t };
            item.SubItems.Add("—");
            item.SubItems.Add(t.Description);
            _list.Items.Add(item);
        }

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 240, Padding = new Padding(8) };
        _log.Dock = DockStyle.Fill;
        var barPanel = new Panel { Dock = DockStyle.Top, Height = 72 };
        _progress.SetBounds(0, 0, 100, 18);
        _status.Location = new Point(0, 24);
        _disk.Location = new Point(0, 46);
        barPanel.Controls.AddRange(new Control[] { _progress, _status, _total, _disk });
        void Relayout()
        {
            _progress.Width = barPanel.Width;
            _total.Location = new Point(barPanel.Width - _total.Width, 24);
        }
        barPanel.Resize += (_, _) => Relayout();
        _total.SizeChanged += (_, _) => Relayout();
        bottom.Controls.Add(_log);
        bottom.Controls.Add(barPanel);

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(top);

        _scanBtn.Click += async (_, _) => await ScanAsync();
        _cleanBtn.Click += async (_, _) => await CleanAsync();
        _adminBtn.Click += (_, _) => RestartAsAdmin();
        _nodeBtn.Click += (_, _) => { using var f = new NodeModulesForm(); f.ShowDialog(this); };
        _logBtn.Click += (_, _) => OpenLog();
        _scheduleBtn.Click += async (_, _) => await ToggleScheduleAsync();
        _cleanmgrBtn.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d C") { UseShellExecute = true }); }
            catch (Exception ex) { Log("cleanmgr hiba: " + ex.Message); }
        };

        bool dark = _settings.Dark ?? Theme.SystemPrefersDark();
        _darkChk.Checked = dark;
        Theme.Apply(this, dark);
        _darkChk.CheckedChanged += (_, _) =>
        {
            Theme.Apply(this, _darkChk.Checked);
            RefreshDimmedItems();
            _settings.Dark = _darkChk.Checked;
            _settings.Save();
        };

        FormClosing += (_, _) => SaveChecked();
        Shown += async (_, _) =>
        {
            UpdateDisk();
            _ = RefreshScheduleStateAsync();
            await ScanAsync();
        };
    }

    private void SaveChecked()
    {
        foreach (ListViewItem item in _list.Items)
            _settings.Checked[((CleanTask)item.Tag!).Name] = item.Checked;
        _settings.Dark = _darkChk.Checked;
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
        _scanBtn.Enabled = _cleanBtn.Enabled = _nodeBtn.Enabled = _scheduleBtn.Enabled = !busy;
        _list.Enabled = !busy;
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

    private void RefreshDimmedItems()
    {
        foreach (ListViewItem item in _list.Items)
            item.ForeColor = item.SubItems[1].Text == "nincs" ? Theme.Muted : Theme.Fg;
    }

    private void UpdateDisk()
    {
        try
        {
            var root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows))!;
            var d = new DriveInfo(root);
            _disk.Text = $"{root.TrimEnd('\\')} szabad hely: {FormatSize(d.AvailableFreeSpace)} / {FormatSize(d.TotalSize)}";
        }
        catch { _disk.Text = ""; }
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
        _status.Text = "Elemzés...";
        _progress.Maximum = _list.Items.Count;
        _progress.Value = 0;
        long total = 0;
        foreach (ListViewItem item in _list.Items)
        {
            var t = (CleanTask)item.Tag!;
            item.SubItems[1].Text = "...";
            long? size = null;
            try { size = await t.ScanAsync(); } catch (Exception ex) { Log($"{t.Name}: {ex.Message}"); }
            item.SubItems[1].Text = SizeText(size);
            if (size == -1) item.Checked = false;
            else if (size > 0 && item.Checked) total += size.Value;
            _progress.Value++;
        }
        RefreshDimmedItems();
        _total.Text = $"Kijelölve: ~{FormatSize(total)}";
        _status.Text = "Elemzés kész.";
        UpdateDisk();
        SetBusy(false);
    }

    private async Task CleanAsync()
    {
        if (_busy) return;
        var selected = _list.CheckedItems.Cast<ListViewItem>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(this, "Nincs kijelölt elem.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var names = string.Join("\n", selected.Select(i => "• " + ((CleanTask)i.Tag!).Name));
        if (MessageBox.Show(this, $"A következő elemek törlődnek:\n\n{names}\n\nA törlés nem vonható vissza. Folytatod?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SaveChecked();
        SetBusy(true);
        _progress.Maximum = selected.Count;
        _progress.Value = 0;
        long freed = 0;
        foreach (var item in selected)
        {
            var t = (CleanTask)item.Tag!;
            _status.Text = $"Tisztítás: {t.Name}";
            Log($"▶ {t.Name}");
            try
            {
                long f = await t.CleanAsync(Log);
                freed += f;
                Log($"  Felszabadítva: {FormatSize(f)}");
                item.SubItems[1].Text = "0 B";
            }
            catch (Exception ex) { Log($"  Hiba: {ex.Message}"); }
            _progress.Value++;
        }
        _status.Text = "Tisztítás kész.";
        _total.Text = $"Felszabadítva: {FormatSize(freed)}";
        Log($"✔ Összesen felszabadítva: {FormatSize(freed)}");
        UpdateDisk();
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
        _scheduleBtn.Text = "Heti ütemezés: " + (_scheduled ? "BE" : "KI");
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
