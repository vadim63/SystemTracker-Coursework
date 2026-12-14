using System.Net;
using SystemTracker.Infrastructure;
using SystemTracker.Models;

namespace SystemTracker.Collectors;

public static class NetworkCollector
{
    private static readonly string[] TcpStates =
    {
        "", "CLOSED", "LISTEN", "SYN_SENT", "SYN_RCVD", "ESTABLISHED", "FIN_WAIT1",
        "FIN_WAIT2", "CLOSE_WAIT", "CLOSING", "LAST_ACK", "TIME_WAIT", "DELETE_TCB",
    };

    public static List<ConnectionItem> Collect(IReadOnlyDictionary<int, string>? processNames = null)
    {
        var list = new List<ConnectionItem>(512);

        foreach (var t in WinApi.GetTcpTable())
        {
            var listening = t.RemoteAddr == 0 && t.RemotePort == 0;
            list.Add(new ConnectionItem
            {
                Pid = t.Pid,
                ProcessName = Name(processNames, t.Pid),
                Protocol = "TCP",
                LocalAddress = new IPAddress(t.LocalAddr).ToString(),
                LocalPort = t.LocalPort,
                RemoteAddress = listening ? null : new IPAddress(t.RemoteAddr).ToString(),
                RemotePort = listening ? 0 : t.RemotePort,
                State = t.State < TcpStates.Length ? TcpStates[t.State] : "UNKNOWN",
            });
        }

        foreach (var u in WinApi.GetUdpTable())
        {
            list.Add(new ConnectionItem
            {
                Pid = u.Pid,
                ProcessName = Name(processNames, u.Pid),
                Protocol = "UDP",
                LocalAddress = new IPAddress(u.LocalAddr).ToString(),
                LocalPort = u.LocalPort,
                RemoteAddress = null,
                RemotePort = 0,
                State = "",
            });
        }
        return list;
    }

    private static string Name(IReadOnlyDictionary<int, string>? names, int pid) =>
        names is not null && names.TryGetValue(pid, out var n) ? n : pid == 0 ? "Idle" : $"PID {pid}";
}
