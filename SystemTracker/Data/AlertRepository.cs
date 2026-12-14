using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class AlertRepository
{
    public Task<IReadOnlyList<AlertRow>> OpenAsync(int? computerId = null, int limit = 500) =>
        Db.QueryAsync<AlertRow>(
            "SELECT alert_id, computer_id, host_name::text AS host_name, taken_at, metric_title::text AS metric_title, " +
            "unit::text AS unit, severity::text AS severity, metric_value::float8 AS metric_value, threshold::float8 AS threshold " +
            "FROM v_open_alerts WHERE (@computerId::int IS NULL OR computer_id = @computerId::int) " +
            "ORDER BY (severity = 'critical') DESC, taken_at DESC LIMIT @limit",
            new { computerId, limit });

    public async Task<int> CountOpenAsync(int computerId) =>
        await Db.ScalarAsync<int>("SELECT count(*)::int FROM v_open_alerts WHERE computer_id = @computerId", new { computerId });

    public Task AcknowledgeAsync(int adminId, int? computerId, long? alertId) =>
        Db.ExecuteAsync("CALL sp_acknowledge_alerts(@adminId, @computerId::int, @alertId::bigint)",
            new { adminId, computerId, alertId });
}
