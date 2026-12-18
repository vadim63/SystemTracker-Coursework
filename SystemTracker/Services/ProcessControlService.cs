using System.Runtime.InteropServices;
using SystemTracker.Infrastructure;
using SystemTracker.Models;
using System.Diagnostics;
using SystemTracker.Data;

namespace SystemTracker.Services;

public sealed class ProcessControlService
{
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "Registry",
    };

    private readonly AdminRepository _admin = new();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsProcessCritical(IntPtr handle, out bool critical);

    public static string? Check(UserSession user, ProcessItem item)
    {
        if (!user.CanKillProcesses) return "Завершать процессы может только системный администратор.";
        if (item.Pid <= 4 || item.Pid == Environment.ProcessId || Protected.Contains(item.Name))
            return "Этот процесс защищён от завершения.";
        if (item.Started == DateTime.MinValue) return "Не удалось проверить время запуска процесса.";
        return null;
    }

    public async Task<string> KillAsync(ProcessItem item)
    {
        var state = Session.Current;
        var error = Check(state.User, item);
        if (error is null)
        {
            try
            {
                const string sql = "SELECT EXISTS (SELECT 1 FROM administrators a JOIN roles r USING(role_id) " +
                    "WHERE a.admin_id = @id AND a.is_active AND r.code = 'sysadmin' AND fn_actor_matches(a.admin_id))";
                if (!await Db.ScalarAsync<bool>(sql, new { id = state.User.AdminId }))
                    throw new UnauthorizedAccessException();
                using var current = Process.GetCurrentProcess();
                using var p = Process.GetProcessById(item.Pid);
                // Keep a handle open while checking identity to prevent PID reuse.
                if (!IsProcessCritical(p.Handle, out var critical) || critical ||
                    p.SessionId != current.SessionId ||
                    p.StartTime != item.Started || p.ProcessName != item.Name)
                    error = "Процесс изменился, защищён или принадлежит другому сеансу.";
                else
                {
                    p.Kill(entireProcessTree: false);
                    if (!await Task.Run(() => p.WaitForExit(3000)))
                        error = "Завершение процесса не подтверждено за 3 секунды.";
                }
            }
            catch (Npgsql.NpgsqlException ex)
            {
                Log.Error("Kill.Access", ex);
                error = "Проверка прав не выполнена. Проверьте подключение и обновление базы через db/upgrade.sql.";
            }
            catch (Exception ex)
            {
                Log.Error("Kill", ex);
                error = "Не удалось завершить процесс. Проверьте права и обновите список.";
            }
        }

        Log.Info("Kill", $"admin={state.User.AdminId} pid={item.Pid} {item.Name} {error ?? "OK"}");
        try
        {
            await _admin.LogActionAsync(state.User.AdminId, state.Computer.ComputerId, "kill_process",
                item.Pid, item.Name, error is null, error);
        }
        catch (Exception ex)
        {
            Log.Error("Audit.Kill", ex);
            return (error ?? "Процесс завершён.") + " Не удалось записать действие в БД.";
        }
        return error ?? "";
    }
}
