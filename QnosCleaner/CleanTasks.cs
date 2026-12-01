using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace QnosCleaner;

/// <summary>Egy takarítási feladat (pl. Lomtár, Temp, npm cache).</summary>
public abstract class CleanTask
{
    public required string Name { get; init; }
    public string Description { get; init; } = "";
    public bool DefaultChecked { get; init; } = true;
    public bool RequiresAdmin { get; init; }

    /// <summary>Becsült felszabadítható méret bájtban; null = ismeretlen; -1 = nem elérhető.</summary>
    public abstract Task<long?> ScanAsync();

    /// <summary>Elvégzi a takarítást, visszaadja a felszabadított bájtokat (ha ismert).</summary>
    public abstract Task<long> CleanAsync(Action<string> log);
}

/// <summary>Mappák TARTALMÁNAK törlése (maga a mappa megmarad). Linkeket/junctionöket nem követ.</summary>
public sealed class FolderTask : CleanTask
{
    private readonly string[] _folders;

    public FolderTask(string[] folders) => _folders = folders;

    private static readonly EnumerationOptions Opts = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint, // junction/symlink soha ne legyen követve
        ReturnSpecialDirectories = false,
    };

    private bool IsSafe(string path)
    {
        // Védelem: csak értelmes mélységű útvonalakat engedünk (soha meghajtó gyökér / Windows / AppData gyökér).
        if (string.IsNullOrWhiteSpace(path)) return false;
        var full = Path.GetFullPath(path).TrimEnd('\\');
        if (full.Length < 12 || !full.Contains('\\')) return false;
        string[] forbidden =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        };
        return !forbidden.Any(f => string.Equals(f.TrimEnd('\\'), full, StringComparison.OrdinalIgnoreCase));
    }

    public override Task<long?> ScanAsync() => Task.Run<long?>(() =>
    {
        long total = 0;
        bool any = false;
        foreach (var f in _folders.Where(IsSafe).Where(Directory.Exists))
        {
            any = true;
            try
            {
                foreach (var file in new DirectoryInfo(f).EnumerateFiles("*", Opts))
                {
                    try { total += file.Length; } catch { }
                }
            }
            catch { }
        }
        return any ? total : -1;
    });

    public override Task<long> CleanAsync(Action<string> log) => Task.Run(() =>
    {
        long freed = 0;
        int failed = 0;
        foreach (var f in _folders.Where(IsSafe).Where(Directory.Exists))
        {
            var root = new DirectoryInfo(f);
            try
            {
                foreach (var file in root.EnumerateFiles("*", Opts).ToList())
                {
                    try
                    {
                        long len = file.Length;
                        if (file.IsReadOnly) file.IsReadOnly = false;
                        file.Delete();
                        freed += len;
                    }
                    catch { failed++; } // használatban lévő fájl – kihagyjuk
                }
                // üres almappák törlése, a legmélyebbtől kezdve
                foreach (var dir in root.EnumerateDirectories("*", Opts)
                             .OrderByDescending(d => d.FullName.Length).ToList())
                {
                    try { dir.Delete(false); } catch { }
                }
            }
            catch (Exception ex) { log($"  Hiba ({f}): {ex.Message}"); }
        }
        if (failed > 0) log($"  {failed} fájl használatban volt, kihagyva.");
        return freed;
    });
}

/// <summary>Windows Lomtár ürítése (összes meghajtó).</summary>
public sealed class RecycleBinTask : CleanTask
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? pszRootPath, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? pszRootPath, uint flags);

    private const uint NoConfirmation = 0x1, NoProgressUi = 0x2, NoSound = 0x4;

    private static long Query()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.i64Size : 0;
    }

    public override Task<long?> ScanAsync() => Task.Run<long?>(() => Query());

    public override Task<long> CleanAsync(Action<string> log) => Task.Run(() =>
    {
        long before = Query();
        int hr = SHEmptyRecycleBin(IntPtr.Zero, null, NoConfirmation | NoProgressUi | NoSound);
        // 0 = siker, 0x8000FFFF-féle hiba is előfordul, ha a lomtár már üres
        if (hr != 0 && before > 0) log($"  Lomtár ürítés figyelmeztetés (HRESULT 0x{hr:X8}).");
        return before;
    });
}

/// <summary>Parancssori eszköz futtatása (npm, pip, dotnet ...).</summary>
public sealed class CommandTask : CleanTask
{
    private readonly string _exe;
    private readonly string _args;
    private readonly Func<long?>? _sizeProbe;

    public CommandTask(string exe, string args, Func<long?>? sizeProbe = null)
    {
        _exe = exe;
        _args = args;
        _sizeProbe = sizeProbe;
    }

    private static string? FindOnPath(string exe)
    {
        var dirs = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        var exts = new[] { ".exe", ".cmd", ".bat", "" };
        foreach (var d in dirs)
            foreach (var e in exts)
            {
                try
                {
                    var p = Path.Combine(d.Trim('"'), exe + e);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
        return null;
    }

    public override Task<long?> ScanAsync() => Task.Run<long?>(() =>
    {
        if (FindOnPath(_exe) is null) return -1;
        return _sizeProbe?.Invoke();
    });

    public override Task<long> CleanAsync(Action<string> log) => Task.Run(() =>
    {
        long before = _sizeProbe?.Invoke() ?? 0;
        var psi = new ProcessStartInfo("cmd.exe", $"/c {_exe} {_args}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        try
        {
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            if (!p.WaitForExit(120_000)) { try { p.Kill(true); } catch { } log("  Időtúllépés."); }
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(6))
                log("  " + line.TrimEnd());
            if (p.HasExited && p.ExitCode != 0) log($"  Kilépési kód: {p.ExitCode}");
        }
        catch (Exception ex) { log($"  Hiba: {ex.Message}"); }
        return before;
    });
}

public static class TaskCatalog
{
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string Common => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    private static string Win => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public static List<CleanTask> Build() => new()
    {
        new RecycleBinTask { Name = "Lomtár", Description = "Az összes meghajtó Lomtárának ürítése" },

        new FolderTask(new[] { Path.GetTempPath() })
            { Name = "Felhasználói Temp", Description = "%LOCALAPPDATA%\\Temp – a használatban lévő fájlokat kihagyja" },
        new FolderTask(new[] { Path.Combine(Win, "Temp") })
            { Name = "Windows Temp", Description = "C:\\Windows\\Temp", RequiresAdmin = true },
        new FolderTask(new[] { Path.Combine(Local, "CrashDumps") })
            { Name = "Összeomlási memóriaképek", Description = "%LOCALAPPDATA%\\CrashDumps" },

        new FolderTask(new[]
            {
                Path.Combine(Local, "NVIDIA", "DXCache"),
                Path.Combine(Local, "NVIDIA", "GLCache"),
                Path.Combine(Local, "D3DSCache"),
            })
            { Name = "Shader gyorsítótárak (NVIDIA / DirectX)", Description = "DXCache, GLCache, D3DSCache – játékindításkor újraépül" },

        new FolderTask(new[]
            {
                Path.Combine(Roaming, "Code", "Cache"),
                Path.Combine(Roaming, "Code", "CachedData"),
                Path.Combine(Roaming, "Cursor", "Cache"),
                Path.Combine(Roaming, "Cursor", "CachedData"),
            })
            { Name = "VS Code / Cursor gyorsítótár", Description = "Csak a Cache és CachedData almappák (beállítások, bővítmények megmaradnak)" },

        new FolderTask(BrowserCachePaths())
            { Name = "Böngésző gyorsítótárak", Description = "Chrome, Edge, Brave, Firefox cache (jelszavak, könyvjelzők, munkamenetek érintetlenek) – zárd be a böngészőt" },

        new FolderTask(new[] { Path.Combine(Local, "CapCut", "User Data", "Cache") })
            { Name = "CapCut gyorsítótár", Description = "Előnézeti/proxy fájlok – a projektek nem vesznek el" },

        new FolderTask(new[] { Path.Combine(Common, "NVIDIA Corporation", "Downloader") })
            { Name = "NVIDIA driver letöltések", Description = "C:\\ProgramData\\NVIDIA Corporation\\Downloader – régi telepítők", RequiresAdmin = true },

        new CommandTask("npm", "cache clean --force", () => DirSize(Path.Combine(Local, "npm-cache")))
            { Name = "npm cache", Description = "npm cache clean --force" },
        new CommandTask("pnpm", "store prune")
            { Name = "pnpm store", Description = "pnpm store prune" },
        new CommandTask("yarn", "cache clean")
            { Name = "Yarn cache", Description = "yarn cache clean" },
        new CommandTask("pip", "cache purge")
            { Name = "pip cache", Description = "pip cache purge" },
        new CommandTask("dotnet", "nuget locals all --clear")
            { Name = "NuGet cache", Description = "dotnet nuget locals all --clear" },
    };

    private static string[] BrowserCachePaths()
    {
        var result = new List<string>();
        string[] userDataRoots =
        {
            Path.Combine(Local, "Google", "Chrome", "User Data"),
            Path.Combine(Local, "Microsoft", "Edge", "User Data"),
            Path.Combine(Local, "BraveSoftware", "Brave-Browser", "User Data"),
        };
        string[] cacheDirs = { "Cache", "Code Cache", "GPUCache" };
        foreach (var root in userDataRoots.Where(Directory.Exists))
            foreach (var profile in Directory.EnumerateDirectories(root)
                         .Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal); }))
                foreach (var c in cacheDirs) result.Add(Path.Combine(profile, c));

        var ff = Path.Combine(Local, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(ff))
            foreach (var p in Directory.EnumerateDirectories(ff)) result.Add(Path.Combine(p, "cache2"));
        return result.ToArray();
    }

    private static long? DirSize(string path)
    {
        if (!Directory.Exists(path)) return null;
        long t = 0;
        try
        {
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions
                     { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
                try { t += f.Length; } catch { }
        }
        catch { }
        return t;
    }
}
