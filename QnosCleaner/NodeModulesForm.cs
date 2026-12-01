namespace QnosCleaner;

/// <summary>node_modules mappák keresése és törlése (npkill-szerűen) egy kiválasztott gyökérmappa alatt.</summary>
public sealed class NodeModulesForm : Form
{
    private readonly TextBox _root = new() { BorderStyle = BorderStyle.None, Tag = "flat", Font = Theme.FBody };
    private readonly SurfacePanel _rootCard = new() { Padding = new Padding(14, 0, 14, 0) };
    private readonly ModernButton _browse = new() { Text = "Tallózás", Glyph = "", Style = BtnStyle.Secondary };
    private readonly ModernButton _scan = new() { Text = "Keresés", Glyph = "", Style = BtnStyle.Primary };
    private readonly ModernButton _delete = new() { Text = "Kijelöltek törlése", Glyph = "", Style = BtnStyle.Secondary };
    private readonly ModernButton _stop = new() { Text = "Megállítás", Glyph = "", Style = BtnStyle.Secondary, Enabled = false };
    private readonly Label _head = new() { Text = "node_modules kereső", AutoSize = true, Font = Theme.FHead };
    private readonly SurfacePanel _listCard = new() { Padding = new Padding(6) };
    private readonly ListView _list = new();
    private readonly Label _info = new() { AutoSize = false, Text = "Válassz egy projektek gyökérmappát (pl. D:\\Projects).", Font = Theme.FSmall, Tag = "muted" };
    private CancellationTokenSource? _cts;

    private static readonly EnumerationOptions Opts = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public NodeModulesForm()
    {
        Text = "node_modules kereső és törlő";
        Font = Theme.FBody;
        AutoScaleMode = AutoScaleMode.None;
        Size = new Size(960, 620);
        MinimumSize = new Size(760, 460);
        StartPosition = FormStartPosition.CenterParent;

        _root.Dock = DockStyle.None;
        _rootCard.Controls.Add(_root);

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.CheckBoxes = true;
        _list.FullRowSelect = true;
        _list.Columns.Add("Projekt / útvonal", 560);
        _list.Columns.Add("Méret", 100, HorizontalAlignment.Right);
        _list.Columns.Add("Projekt utoljára módosítva", 190);
        _listCard.Controls.Add(_list);

        Controls.AddRange(new Control[] { _head, _rootCard, _browse, _scan, _stop, _delete, _listCard, _info });

        _browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "Projektek gyökérmappája", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) == DialogResult.OK) _root.Text = d.SelectedPath;
        };
        _scan.Click += async (_, _) => await ScanAsync();
        _stop.Click += (_, _) => _cts?.Cancel();
        _delete.Click += async (_, _) => await DeleteAsync();
        FormClosing += (_, _) => _cts?.Cancel();
        ClientSizeChanged += (_, _) => DoLayout();
        Load += (_, _) => DoLayout();

        Theme.Apply(this, Theme.Dark);
        DoLayout();
    }

    private void DoLayout()
    {
        int W = ClientSize.Width, H = ClientSize.Height;
        if (W <= 0 || H <= 0) return;
        int m = Gfx.S(this, 24), h = Gfx.S(this, 42), g = Gfx.S(this, 8);
        _head.Location = new Point(m, m - Gfx.S(this, 4));
        int y = _head.Bottom + Gfx.S(this, 14);

        // jobbról balra: Törlés, Megállítás, Keresés, Tallózás, majd a beviteli kártya tölti ki a maradékot
        int right = W - m;
        _delete.SetBounds(right - Gfx.S(this, 170), y, Gfx.S(this, 170), h); right = _delete.Left - g;
        _stop.SetBounds(right - Gfx.S(this, 140), y, Gfx.S(this, 140), h); right = _stop.Left - g;
        _scan.SetBounds(right - Gfx.S(this, 120), y, Gfx.S(this, 120), h); right = _scan.Left - g;
        _browse.SetBounds(right - Gfx.S(this, 120), y, Gfx.S(this, 120), h); right = _browse.Left - g;
        _rootCard.SetBounds(m, y, Math.Max(Gfx.S(this, 120), right - m), h);
        _root.SetBounds(Gfx.S(this, 14), (h - _root.PreferredHeight) / 2, _rootCard.Width - Gfx.S(this, 28), _root.PreferredHeight);

        int infoH = Gfx.S(this, 24);
        _info.SetBounds(m, H - m - infoH + Gfx.S(this, 8), W - 2 * m, infoH);
        int top = y + h + Gfx.S(this, 16);
        _listCard.SetBounds(m, top, W - 2 * m, Math.Max(Gfx.S(this, 80), _info.Top - Gfx.S(this, 8) - top));

        // az utolsó oszlop kitölti a maradék szélességet (nincs üres fejléc-rész)
        int fixedW = _list.Columns[0].Width + _list.Columns[1].Width;
        _list.Columns[2].Width = Math.Max(Gfx.S(this, 120), _list.ClientSize.Width - fixedW - Gfx.S(this, 8));
    }

    private void SetBusy(bool busy)
    {
        _scan.Enabled = _delete.Enabled = _browse.Enabled = !busy;
        _stop.Enabled = busy;
        UseWaitCursor = busy;
    }

    private async Task ScanAsync()
    {
        var root = _root.Text.Trim();
        if (!Directory.Exists(root))
        {
            MessageBox.Show(this, "Érvényes mappát adj meg.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (IsBlockedRoot(root))
        {
            MessageBox.Show(this,
                "Ez a mappa rendszer- vagy programmappa (vagy a rendszermeghajtó gyökere), itt nem keresek, mert a Windows és a telepített programok saját node_modules mappái is itt vannak.\n\nVálassz egy projektmappát, például D:\\Projects.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _list.Items.Clear();
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        SetBusy(true);
        _info.Text = "Keresés...";
        var found = new List<string>();
        try
        {
            await Task.Run(() => Find(root, found, ct), ct);
        }
        catch (OperationCanceledException) { }
        if (IsDisposed) return;

        foreach (var path in found)
        {
            var parent = Directory.GetParent(path)!;
            var item = new ListViewItem(path) { Checked = false, Tag = path };
            item.SubItems.Add("...");
            item.SubItems.Add(parent.LastWriteTime.ToString("yyyy-MM-dd"));
            _list.Items.Add(item);
        }
        _info.Text = $"{found.Count} node_modules mappa. Méretek számolása...";

        long total = 0;
        try
        {
            foreach (ListViewItem item in _list.Items)
            {
                ct.ThrowIfCancellationRequested();
                long size = await Task.Run(() => DirSize((string)item.Tag!, ct), ct);
                if (IsDisposed) return;
                item.SubItems[1].Text = MainForm.FormatSize(size);
                total += size;
            }
            _info.Text = $"{found.Count} node_modules mappa, összesen {MainForm.FormatSize(total)}. Jelöld ki a törölni kívántakat.";
        }
        catch (OperationCanceledException) { if (IsDisposed) return; _info.Text = "Megállítva."; }
        if (IsDisposed) return;
        SetBusy(false);
    }

    private static readonly string[] SkipPaths = new[]
    {
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
        Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
    }.Select(f => Environment.GetFolderPath(f).TrimEnd('\\')).Where(p => p.Length > 0).ToArray();

    private static bool IsSkippedDir(string full, string name)
    {
        if (name.Equals("AppData", StringComparison.OrdinalIgnoreCase)
            || name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase)
            || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)) return true;
        full = full.TrimEnd('\\');
        return SkipPaths.Any(p => string.Equals(p, full, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tiltott keresési gyökér: a rendszermeghajtó gyökere, vagy a Windows / Program Files / ProgramData / AppData (és alattuk).</summary>
    private static bool IsBlockedRoot(string root)
    {
        string full;
        try { full = Path.GetFullPath(root).TrimEnd('\\'); }
        catch { return true; }
        var sysDrive = (Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ?? "").TrimEnd('\\');
        if (string.Equals(full, sysDrive, StringComparison.OrdinalIgnoreCase)) return true;
        return SkipPaths.Any(p => full.Equals(p, StringComparison.OrdinalIgnoreCase)
                                  || full.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase));
    }

    private static void Find(string root, List<string> found, CancellationToken ct)
    {
        var stack = new Stack<string>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            IEnumerable<string> subs;
            try { subs = Directory.EnumerateDirectories(dir, "*", Opts).ToList(); }
            catch { continue; }
            foreach (var s in subs)
            {
                var name = Path.GetFileName(s);
                if (name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) found.Add(s); // belsejébe nem megyünk
                else if (!name.StartsWith('.') && !IsSkippedDir(s, name)) stack.Push(s);
            }
        }
    }

    private static long DirSize(string path, CancellationToken ct)
    {
        long t = 0;
        try
        {
            var o = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", o))
            {
                ct.ThrowIfCancellationRequested();
                try { t += f.Length; } catch { }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        return t;
    }

    private async Task DeleteAsync()
    {
        var items = _list.CheckedItems.Cast<ListViewItem>().ToList();
        if (items.Count == 0) return;
        if (MessageBox.Show(this, $"{items.Count} node_modules mappa véglegesen törlődik. Az `npm install` később visszaállítja őket.\n\nFolytatod?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        SetBusy(true);
        int ok = 0, fail = 0;
        foreach (var item in items)
        {
            var path = (string)item.Tag!;
            _info.Text = $"Törlés: {path}";
            // Biztonsági ellenőrzés: kizárólag "node_modules" nevű mappát törlünk.
            if (!Path.GetFileName(path).Equals("node_modules", StringComparison.OrdinalIgnoreCase)) { fail++; continue; }
            bool deleted = await Task.Run(() => TryDelete(path));
            if (IsDisposed) return;
            if (deleted) { ok++; _list.Items.Remove(item); AppLog.Write($"node_modules törölve: {path}"); }
            else { fail++; item.SubItems[1].Text = "hiba"; AppLog.Write($"node_modules törlés sikertelen: {path}"); }
        }
        _info.Text = $"Törölve: {ok}, sikertelen: {fail}.";
        SetBusy(false);
    }

    private static bool TryDelete(string path)
    {
        try { Directory.Delete(path, true); return true; }
        catch
        {
            try
            {
                foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions
                         { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                    try { f.Attributes = FileAttributes.Normal; } catch { }
                Directory.Delete(path, true);
                return true;
            }
            catch { return false; }
        }
    }
}
