namespace QnosCleaner;

/// <summary>node_modules mappák keresése és törlése (npkill-szerűen) egy kiválasztott gyökérmappa alatt.</summary>
public sealed class NodeModulesForm : Form
{
    private readonly TextBox _root = new() { Width = 420 };
    private readonly Button _browse = new() { Text = "Tallózás..." };
    private readonly Button _scan = new() { Text = "Keresés" };
    private readonly Button _delete = new() { Text = "Kijelöltek törlése" };
    private readonly Button _stop = new() { Text = "Megállítás", Enabled = false };
    private readonly ListView _list = new();
    private readonly Label _info = new() { AutoSize = true, Text = "Válassz egy projektek gyökérmappát (pl. D:\\Projects)." };
    private CancellationTokenSource? _cts;

    private static readonly EnumerationOptions Opts = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public NodeModulesForm()
    {
        Text = "node_modules kereső és törlő";
        Font = new Font("Segoe UI", 9f);
        Size = new Size(860, 540);
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterParent;

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8) };
        foreach (var b in new[] { _browse, _scan, _stop, _delete }) { b.AutoSize = true; b.Padding = new Padding(8, 3, 8, 3); }
        top.Controls.AddRange(new Control[] { _root, _browse, _scan, _stop, _delete });

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.CheckBoxes = true;
        _list.FullRowSelect = true;
        _list.Columns.Add("Projekt / útvonal", 520);
        _list.Columns.Add("Méret", 90, HorizontalAlignment.Right);
        _list.Columns.Add("Projekt utoljára módosítva", 170);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(10, 8, 0, 0) };
        bottom.Controls.Add(_info);

        Controls.Add(_list);
        Controls.Add(bottom);
        Controls.Add(top);

        _browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { Description = "Projektek gyökérmappája", UseDescriptionForTitle = true };
            if (d.ShowDialog(this) == DialogResult.OK) _root.Text = d.SelectedPath;
        };
        _scan.Click += async (_, _) => await ScanAsync();
        _stop.Click += (_, _) => _cts?.Cancel();
        _delete.Click += async (_, _) => await DeleteAsync();
        FormClosing += (_, _) => _cts?.Cancel();

        Theme.Apply(this, Theme.Dark);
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

        foreach (var path in found)
        {
            var parent = Directory.GetParent(path)!;
            var item = new ListViewItem(path) { Checked = true, Tag = path };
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
                item.SubItems[1].Text = MainForm.FormatSize(size);
                total += size;
            }
            _info.Text = $"{found.Count} node_modules mappa, összesen {MainForm.FormatSize(total)}.";
        }
        catch (OperationCanceledException) { _info.Text = "Megállítva."; }
        SetBusy(false);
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
                else if (!name.StartsWith('.')) stack.Push(s);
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
