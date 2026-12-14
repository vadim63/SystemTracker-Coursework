using SystemTracker.Models;

namespace SystemTracker.Services;

public static class Session
{
    public static UserSession User { get; set; } = new();
    public static ComputerInfo Computer { get; set; } = new();
    public static MonitoringPolicy Policy { get; set; } = new();
}
