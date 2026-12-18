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

    public string ConnectionString => new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = DbHost, Port = DbPort, Database = DbName, Username = DbUser, Password = DbPassword,
        SearchPath = "tracker,public", MaxPoolSize = 8, Timeout = 8, CommandTimeout = 30,
        ApplicationName = "SystemTracker"
    }.ConnectionString;

    public static AppSettings Load() =>
        Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
             Environment.GetEnvironmentVariable("SYSTEMTRACKER_DB_PASSWORD"));

    public static AppSettings Load(string path, string? password)
    {
        if (!File.Exists(path))
            throw new InvalidDataException("Нет appsettings.json. Скопируйте appsettings.example.json в appsettings.json и заполните параметры подключения.");
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var db = doc.RootElement.GetProperty("Database");
            var mon = doc.RootElement.TryGetProperty("Monitoring", out var m) ? m : default;
            if (mon.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Object))
                throw new JsonException();
            var settings = new AppSettings
            {
                DbHost = Required(db, "Host"),
                DbPort = db.GetProperty("Port").GetInt32(),
                DbName = Required(db, "Name"),
                DbUser = Required(db, "User"),
                DbPassword = password ?? db.GetProperty("Password").GetString() ?? "",
                LiveIntervalMs = Number(mon, "LiveIntervalMs", 1000, 250, 10000),
                LiveHistoryPoints = Number(mon, "LiveHistoryPoints", 120, 30, 1200),
                ProcessCacheMs = Number(mon, "ProcessCacheMs", 900, 100, 10000)
            };
            if (settings.DbPort is < 1 or > 65535) throw new JsonException();
            if (string.IsNullOrWhiteSpace(settings.DbPassword) || settings.DbPassword == "YOUR_PASSWORD")
                throw new InvalidDataException("Задайте пароль роли PostgreSQL в SYSTEMTRACKER_DB_PASSWORD или Database.Password.");
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("Проверьте формат appsettings.json и значения Database и Monitoring по образцу appsettings.example.json.", ex);
        }
    }

    private static string Required(JsonElement db, string key) =>
        db.GetProperty(key).GetString()?.Trim() is { Length: > 0 } value ? value : throw new JsonException();

    private static int Number(JsonElement mon, string key, int fallback, int min, int max)
    {
        if (mon.ValueKind == JsonValueKind.Undefined || !mon.TryGetProperty(key, out var element)) return fallback;
        int value = element.GetInt32();
        return value >= min && value <= max ? value : throw new JsonException();
    }
}
