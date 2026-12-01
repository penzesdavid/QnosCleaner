namespace QnosCleaner;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--auto", StringComparer.OrdinalIgnoreCase))
            return RunAuto();

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }

    /// <summary>Csendes mód (ütemezett futás): a mentett kijelölés szerint takarít, naplóz, ablak nélkül.</summary>
    private static int RunAuto()
    {
        var settings = AppSettings.Load();
        AppLog.Write("=== Automatikus tisztítás indul ===");
        long freed = 0;
        bool isAdmin;
        using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
            isAdmin = new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        foreach (var t in TaskCatalog.Build())
        {
            bool enabled = settings.Checked.TryGetValue(t.Name, out var c) ? c : t.DefaultChecked;
            if (!enabled) continue;
            if (t.RequiresAdmin && !isAdmin) { AppLog.Write($"– {t.Name}: kihagyva (rendszergazdai jog kell)"); continue; }
            try
            {
                AppLog.Write($"▶ {t.Name}");
                long f = t.CleanAsync(m => AppLog.Write(m.Trim())).GetAwaiter().GetResult();
                freed += f;
                AppLog.Write($"  Felszabadítva: {MainForm.FormatSize(f)}");
            }
            catch (Exception ex) { AppLog.Write($"  Hiba ({t.Name}): {ex.Message}"); }
        }
        AppLog.Write($"=== Kész, összesen felszabadítva: {MainForm.FormatSize(freed)} ===");
        return 0;
    }
}
