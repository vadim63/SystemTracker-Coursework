using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Data;

public sealed class AuthRepository
{
    private sealed class AuthRow
    {
        public string? Token { get; init; }
        public int OAdminId { get; init; }
        public string OFullName { get; init; } = "";
        public string ORoleCode { get; init; } = "";
    }

    public async Task<UserSession?> AuthenticateAsync(string login, string password)
    {
        var row = await Db.QueryFirstAsync<AuthRow>(
            "SELECT current_setting('tracker.token', true) AS token, o_admin_id, o_full_name::text AS o_full_name, o_role_code::text AS o_role_code " +
            "FROM fn_authenticate(@login, @password)", new { login, password });
        Db.SetToken(row?.Token);
        return row is null ? null : new UserSession { AdminId = row.OAdminId, FullName = row.OFullName, RoleCode = row.ORoleCode };
    }

    public Task<DateTime?> LockedUntilAsync(string login) =>
        Db.ScalarAsync<DateTime?>("SELECT o_locked_until FROM fn_login_state(@login)", new { login });
}
