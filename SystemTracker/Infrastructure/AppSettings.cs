using System.IO;
using System.Text.Json;

namespace SystemTracker.Infrastructure;

public sealed class AppSettings
{
    public string DbHost { get; init; } = "localhost";
    public int DbPort { get; init; } = 5432;
    public string DbName { get; init; } = "systracker";
    public string DbUser { get; init; } = "tracker_app";
    public string DbPassword { get; init; } = "";
    public int LiveIntervalMs { get; init; } = 1000;
    public int LiveHistoryPoints { get; init; } = 120;
    public int ProcessCacheMs { get; init; } = 900;

    public string ConnectionString =>
        $"Host={DbHost};Port={DbPort};Database={DbName};Username={DbUser};Password={DbPassword};" +
        "Search Path=tracker,public;Pooling=true;Maximum Pool Size=8;Timeout=8;Command Timeout=30;" +
        "Application Name=SystemTracker";

    public static AppSettings Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path)) return new AppSettings();

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        var db = root.TryGetProperty("Database", out var d) ? d : default;
        var mon = root.TryGetProperty("Monitoring", out var m) ? m : default;

        return new AppSettings
        {
            DbHost = Str(db, "Host", "localhost"),
            DbPort = Int(db, "Port", 5432),
            DbName = Str(db, "Name", "systracker"),
            DbUser = Str(db, "User", "tracker_app"),
            DbPassword = Str(db, "Password", ""),
            LiveIntervalMs = Math.Clamp(Int(mon, "LiveIntervalMs", 1000), 250, 10_000),
            LiveHistoryPoints = Math.Clamp(Int(mon, "LiveHistoryPoints", 120), 30, 1200),
            ProcessCacheMs = Math.Clamp(Int(mon, "ProcessCacheMs", 900), 100, 10_000),
        };
    }

    private static string Str(JsonElement e, string name, string def) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? def : def;

    private static int Int(JsonElement e, string name, int def) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.TryGetInt32(out var i) ? i : def;
}
