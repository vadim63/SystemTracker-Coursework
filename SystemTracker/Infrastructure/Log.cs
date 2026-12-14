using System;
using System.IO;

namespace SystemTracker.Infrastructure;

public static class Log
{
    private static readonly string PathName = System.IO.Path.Combine(AppContext.BaseDirectory, "systracker.log");

    public static void Info(string where, string text)
    {
        try { File.AppendAllText(PathName, $"{DateTime.Now:HH:mm:ss} [{where}] {text}\n"); }
        catch (Exception e) { try { File.WriteAllText(PathName + ".err", e.ToString()); } catch { } }
    }

    public static void Error(string where, Exception ex) => Info(where, ex.ToString());
}
