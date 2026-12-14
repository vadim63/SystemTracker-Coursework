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

    public async Task<string> KillAsync(int pid, string name)
    {
        string error = "";
        if (pid == Environment.ProcessId) error = "Нельзя завершить саму программу мониторинга.";
        else if (Protected.Contains(name)) error = $"Процесс «{name}» защищён от завершения.";
        else
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Kill(entireProcessTree: false);
                p.WaitForExit(3000);
            }
            catch (Exception ex) { error = ex.Message; }
        }

        try
        {
            await _admin.LogActionAsync(Session.User.AdminId, Session.Computer.ComputerId, "kill_process",
                pid, name, error.Length == 0, error.Length == 0 ? null : error);
        }
        catch { }
        return error;
    }
}
