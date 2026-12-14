using System.Data;
using Dapper;
using Npgsql;

namespace SystemTracker.Infrastructure;

public static class Db
{
    private static NpgsqlDataSource? _source;

    public static void Init(AppSettings settings)
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        _source?.Dispose();
        _source = NpgsqlDataSource.Create(settings.ConnectionString);
    }

    private static NpgsqlDataSource Source =>
        _source ?? throw new InvalidOperationException("База данных не инициализирована");

    public static async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? args = null, CancellationToken ct = default)
    {
        await using var con = await Source.OpenConnectionAsync(ct);
        var rows = await con.QueryAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct));
        return rows.AsList();
    }

    public static async Task<T?> QueryFirstAsync<T>(string sql, object? args = null, CancellationToken ct = default)
    {
        await using var con = await Source.OpenConnectionAsync(ct);
        return await con.QueryFirstOrDefaultAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct));
    }

    public static async Task<T?> ScalarAsync<T>(string sql, object? args = null, CancellationToken ct = default)
    {
        await using var con = await Source.OpenConnectionAsync(ct);
        return await con.ExecuteScalarAsync<T>(new CommandDefinition(sql, args, cancellationToken: ct));
    }

    public static async Task<int> ExecuteAsync(string sql, object? args = null, CancellationToken ct = default)
    {
        await using var con = await Source.OpenConnectionAsync(ct);
        return await con.ExecuteAsync(new CommandDefinition(sql, args, cancellationToken: ct));
    }

    public static async Task<bool> PingAsync()
    {
        try { return await ScalarAsync<int>("SELECT 1") == 1; }
        catch { return false; }
    }
}
