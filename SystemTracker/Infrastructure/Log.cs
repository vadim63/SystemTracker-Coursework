using System.IO;
using Npgsql;

namespace SystemTracker.Infrastructure;

public static class Log
{
    private static readonly object Gate = new();
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SystemTracker");
    private static readonly string FileName = Path.Combine(Folder, "systracker.log");
    private static readonly Dictionary<string, long> LastWarning = new();

    public static void Info(string where, string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (File.Exists(FileName) && new FileInfo(FileName).Length >= 2 * 1024 * 1024)
                    File.Move(FileName, FileName + ".1", true);
                var line = text.Replace('\r', ' ').Replace('\n', ' ');
                File.AppendAllText(FileName, $"{DateTime.Now:O} [{where}] {line}\n");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine($"SystemTracker log: {ex.GetType().Name}");
            }
        }
    }

    public static void Error(string where, Exception ex)
    {
        var reason = ex.GetBaseException();
        var code = ex is PostgresException pg ? pg.SqlState : reason.HResult.ToString("X");
        Info(where, $"{reason.GetType().Name} {code} {reason.TargetSite?.Name}");
    }

    // A protected or disappearing process can fail on every refresh.
    public static void Occasional(string where, Exception ex)
    {
        lock (Gate)
        {
            var now = Environment.TickCount64;
            var key = where + ex.GetType().Name;
            if (LastWarning.TryGetValue(key, out long last) && now - last < 60000) return;
            LastWarning[key] = now;
        }
        Error(where, ex);
    }
}
