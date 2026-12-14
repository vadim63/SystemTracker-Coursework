using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class AdminRepository
{
    public Task<IReadOnlyList<AdminRow>> ListAdminsAsync() =>
        Db.QueryAsync<AdminRow>(
            "SELECT a.admin_id, a.login::text AS login, a.full_name::text AS full_name, a.email::text AS email, " +
            "r.title::text AS role_title, a.is_active, a.last_login_at " +
            "FROM administrators a JOIN roles r USING (role_id) ORDER BY a.admin_id");

    public Task<int> CreateAdminAsync(int actor, string login, string password, string fullName, string? email, string roleCode) =>
        Db.ScalarAsync<int>("SELECT fn_create_admin(@actor, @login, @password, @fullName, @email::varchar, @roleCode)",
            new { actor, login, password, fullName, email = string.IsNullOrWhiteSpace(email) ? null : email, roleCode });

    public Task SetPasswordAsync(int actor, int adminId, string newPassword) =>
        Db.ScalarAsync<object>("SELECT fn_set_admin_password(@actor, @adminId, @newPassword)", new { actor, adminId, newPassword });

    public Task SetActiveAsync(int actor, int adminId, bool active) =>
        Db.ScalarAsync<object>("SELECT fn_set_admin_active(@actor, @adminId, @active)", new { actor, adminId, active });

    public Task<IReadOnlyList<ActionRow>> ActionsAsync(int limit = 300) =>
        Db.QueryAsync<ActionRow>(
            "SELECT x.action_id, x.performed_at, a.login::text AS admin_login, c.host_name::text AS host_name, " +
            "x.action_type::text AS action_type, x.target_name::text AS target_name, x.is_success, x.details " +
            "FROM admin_actions x JOIN administrators a USING (admin_id) LEFT JOIN computers c USING (computer_id) " +
            "ORDER BY x.performed_at DESC LIMIT @limit", new { limit });

    public Task LogActionAsync(int adminId, int? computerId, string type, int? pid, string? name, bool success, string? details) =>
        Db.ExecuteAsync("CALL sp_log_action(@adminId, @computerId::int, @type, @pid::int, @name::varchar, @success, @details)",
            new { adminId, computerId, type, pid, name, success, details });

    public Task ArchiveAsync(int adminId, int? computerId, int? olderThanDays) =>
        Db.ExecuteAsync("CALL sp_archive_old_snapshots(@adminId, @computerId::int, @olderThanDays::int)",
            new { adminId, computerId, olderThanDays });

    public Task<IReadOnlyList<DbStatRow>> StatsAsync() =>
        Db.QueryAsync<DbStatRow>("SELECT table_name, row_estimate, total_size FROM fn_db_stats()");
}
