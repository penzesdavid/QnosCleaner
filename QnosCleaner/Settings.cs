using System.Text.Json;

namespace QnosCleaner;

/// <summary>Mentett beállítások: téma és a kipipált elemek. Helye: %APPDATA%\QnosCleaner\settings.json</summary>
public sealed class AppSettings
{
    public bool? Dark { get; set; }
    public Dictionary<string, bool> Checked { get; set; } = new();

    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QnosCleaner");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

/// <summary>Egyszerű naplózás fájlba: %APPDATA%\QnosCleaner\log.txt (1 MB felett újrakezdi).</summary>
public static class AppLog
{
    private static readonly object Gate = new();
    public static string FilePath => Path.Combine(AppSettings.Dir, "log.txt");

    public static void Write(string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppSettings.Dir);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
                File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
