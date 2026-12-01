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

    private static readonly string[] Forbidden = BuildForbidden();

    private static string[] BuildForbidden()
    {
        var list = new List<string>();
        foreach (var sf in new[]
                 {
                     Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86,
                     Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData,
                     Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
                     Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                     Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                     Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
                 })
        {
            var p = Environment.GetFolderPath(sf);
            if (!string.IsNullOrWhiteSpace(p)) list.Add(p.TrimEnd('\\'));
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(profile)) list.Add(Path.Combine(profile, "Downloads"));
        return list.ToArray();
    }

    /// <summary>
    /// Védelem: a takarítandó mappa nem lehet meghajtó-gyökér, kiemelt rendszer-/felhasználói mappa,
    /// és nem lehet olyan mappa sem, amelyen belül ilyen kiemelt mappa van (pl. C:\Users).
    /// Rövid útvonal (pl. D:\Temp) engedélyezett.
    /// </summary>
    private static bool IsSafe(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full;
        try { full = Path.GetFullPath(path).TrimEnd('\\'); }
        catch { return false; }
        var root = (Path.GetPathRoot(full) ?? "").TrimEnd('\\');
        if (root.Length == 0 || string.Equals(root, full, StringComparison.OrdinalIgnoreCase)) return false;
        foreach (var f in Forbidden)
        {
            if (string.Equals(f, full, StringComparison.OrdinalIgnoreCase)) return false;
            if (f.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)) return false; // a mappa egy kiemelt mappa szülője
        }
        return true;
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
        int inUse = 0, denied = 0;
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
                    catch (UnauthorizedAccessException) { denied++; } // nincs jogosultság
                    catch { inUse++; }                                // használatban lévő fájl – kihagyjuk
                }
                // üres almappák törlése, a legmélyebbtől kezdve
                foreach (var dir in root.EnumerateDirectories("*", Opts)
                             .OrderByDescending(d => d.FullName.Length).ToList())
                {
                    try
                    {
                        if ((dir.Attributes & FileAttributes.ReadOnly) != 0) dir.Attributes &= ~FileAttributes.ReadOnly;
                        dir.Delete(false);
                    }
                    catch { }
                }
            }
            catch (Exception ex) { log($"  Hiba ({f}): {ex.Message}"); }
        }
        if (inUse > 0) log($"  {inUse} fájl használatban volt, kihagyva.");
        if (denied > 0) log($"  {denied} fájlhoz nincs jogosultság{(RequiresAdmin ? " – futtasd rendszergazdaként" : "")}.");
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
        return Math.Max(0, before - Query()); // a ténylegesen felszabadult méret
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

    public override async Task<long> CleanAsync(Action<string> log)
    {
        long before = await Task.Run(() => _sizeProbe?.Invoke() ?? 0);
        var psi = new ProcessStartInfo("cmd.exe", $"/c {_exe} {_args}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        bool success = false;
        try
        {
            using var p = Process.Start(psi)!;
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            // stdout és stderr párhuzamos olvasása (nincs holtpont), időkorláttal
            var outTask = p.StandardOutput.ReadToEndAsync(cts.Token);
            var errTask = p.StandardError.ReadToEndAsync(cts.Token);
            try
            {
                await p.WaitForExitAsync(cts.Token);
                string output = await outTask + await errTask;
                foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(6))
                    log("  " + line.TrimEnd());
                success = p.ExitCode == 0;
                if (!success) log($"  Kilépési kód: {p.ExitCode}");
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                log("  Időtúllépés.");
            }
        }
        catch (Exception ex) { log($"  Hiba: {ex.Message}"); }

        if (!success || _sizeProbe is null) return 0; // sikertelen vagy nem mérhető: nem állítunk fel mennyiséget
        long after = await Task.Run(() => _sizeProbe() ?? 0);
        return Math.Max(0, before - after);
    }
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
                Path.Combine(Local, "AMD", "DxCache"),
                Path.Combine(Local, "AMD", "GLCache"),
                Path.Combine(Local, "Intel", "ShaderCache"),
            })
            { Name = "Shader gyorsítótárak (GPU / DirectX)", Description = "NVIDIA, AMD, Intel és DirectX shader cache – játékindításkor újraépül" },

        new FolderTask(new[]
            {
                Path.Combine(Roaming, "Code", "Cache"),
                Path.Combine(Roaming, "Code", "CachedData"),
                Path.Combine(Roaming, "Cursor", "Cache"),
                Path.Combine(Roaming, "Cursor", "CachedData"),
            })
            { Name = "VS Code / Cursor gyorsítótár", Description = "Csak a Cache és CachedData almappák (beállítások, bővítmények megmaradnak)" },

        new FolderTask(BrowserCachePaths())
            { Name = "Böngésző gyorsítótárak", Description = "Chrome, Edge, Brave, Vivaldi, Opera, Firefox cache (jelszavak, könyvjelzők, munkamenetek érintetlenek) – zárd be a böngészőt" },

        new FolderTask(new[] { Path.Combine(Local, "CapCut", "User Data", "Cache") })
            { Name = "CapCut gyorsítótár", Description = "Előnézeti/proxy fájlok – a projektek nem vesznek el" },

        new FolderTask(new[] { Path.Combine(Common, "NVIDIA Corporation", "Downloader") })
            { Name = "NVIDIA driver letöltések", Description = "C:\\ProgramData\\NVIDIA Corporation\\Downloader – régi telepítők", RequiresAdmin = true },

        // Az "npm cache clean --force" csak a _cacache mappát üríti, ezért csak azt mérjük
        new CommandTask("npm", "cache clean --force", () => DirSize(Path.Combine(Local, "npm-cache", "_cacache")) ?? 0)
            { Name = "npm cache", Description = "npm cache clean --force (_cacache)" },
        new FolderTask(new[]
            {
                Path.Combine(Local, "npm-cache", "_npx"),
                Path.Combine(Local, "npm-cache", "_libvips"),
                Path.Combine(Local, "npm-cache", "_prebuilds"),
                Path.Combine(Local, "npm-cache", "_logs"),
            })
            { Name = "npx és egyéb npm cache", Description = "npm-cache\\_npx, _libvips, _prebuilds, _logs – szükség esetén újra letöltődnek" },
        new CommandTask("pnpm", "store prune")
            { Name = "pnpm store", Description = "pnpm store prune" },
        new CommandTask("yarn", "cache clean", () => DirSize(Path.Combine(Local, "Yarn", "Cache")) ?? 0)
            { Name = "Yarn cache", Description = "yarn cache clean" },
        new CommandTask("pip", "cache purge", () => DirSize(Path.Combine(Local, "pip", "Cache")) ?? 0)
            { Name = "pip cache", Description = "pip cache purge" },
        new CommandTask("dotnet", "nuget locals all --clear", NuGetSize)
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
            Path.Combine(Local, "Vivaldi", "User Data"),
        };
        string[] cacheDirs = { "Cache", "Code Cache", "GPUCache" };
        foreach (var root in userDataRoots.Where(Directory.Exists))
            foreach (var profile in Directory.EnumerateDirectories(root)
                         .Where(d => { var n = Path.GetFileName(d); return n == "Default" || n.StartsWith("Profile ", StringComparison.Ordinal); }))
                foreach (var c in cacheDirs) result.Add(Path.Combine(profile, c));

        // Opera / Opera GX: a gyorsítótár közvetlenül a profilmappában van
        foreach (var opera in new[] { "Opera Stable", "Opera GX Stable" })
        {
            var dir = Path.Combine(Roaming, "Opera Software", opera);
            if (Directory.Exists(dir))
                foreach (var c in cacheDirs) result.Add(Path.Combine(dir, c));
        }

        var ff = Path.Combine(Local, "Mozilla", "Firefox", "Profiles");
        if (Directory.Exists(ff))
            foreach (var p in Directory.EnumerateDirectories(ff)) result.Add(Path.Combine(p, "cache2"));
        return result.ToArray();
    }

    private static long? NuGetSize()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        long total = 0;
        foreach (var p in new[] { Path.Combine(profile, ".nuget", "packages"), Path.Combine(Local, "NuGet", "v3-cache"), Path.Combine(Local, "NuGet", "plugins-cache") })
            total += DirSize(p) ?? 0;
        return total;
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
