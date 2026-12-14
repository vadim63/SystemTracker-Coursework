namespace SystemTracker.Infrastructure;

public static class DateLimits
{
    public static DateTime FirstSnapshot { get; private set; } = DateTime.Today;
    public static DateTime FirstRecord { get; private set; } = DateTime.Today;
    public static DateTime Today => DateTime.Today;
    public static DateTime Tomorrow => DateTime.Today.AddDays(1);
    public static DateTime Future => DateTime.Today.AddYears(30);

    private sealed class Row
    {
        public DateTime? FirstSnapshot { get; set; }
        public DateTime? FirstRecord { get; set; }
    }

    public static async Task LoadAsync()
    {
        var r = await Db.QueryFirstAsync<Row>(
            "SELECT (SELECT min(taken_at)::date FROM snapshots) AS first_snapshot, " +
            "LEAST((SELECT min(taken_at)::date FROM snapshots), " +
            "(SELECT min(registered_at)::date FROM computers), " +
            "(SELECT min(installed_on) FROM hardware_components), " +
            "(SELECT min(created_at)::date FROM incidents), " +
            "(SELECT min(performed_at)::date FROM maintenance_records)) AS first_record");
        FirstSnapshot = Min(r?.FirstSnapshot?.Date ?? DateTime.Today, DateTime.Today);
        FirstRecord = Min(r?.FirstRecord?.Date ?? DateTime.Today, FirstSnapshot);
    }

    public static DateTime Clamp(DateTime value, DateTime min, DateTime max) =>
        value < min ? min : value > max ? max : value;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;
}
