using SystemTracker.Models;

namespace SystemTracker.Services;

public sealed record SessionState(UserSession User, ComputerInfo Computer, MonitoringPolicy Policy);

public static class Session
{
    private static SessionState _state = new(new(), new(), new());
    public static SessionState Current => Volatile.Read(ref _state);
    public static UserSession User => Current.User;
    public static ComputerInfo Computer => Current.Computer;
    public static MonitoringPolicy Policy => Current.Policy;

    internal static void Begin(UserSession user) =>
        Interlocked.Exchange(ref _state, new SessionState(user, new(), new()));

    internal static void Initialize(ComputerInfo computer, MonitoringPolicy policy) =>
        Interlocked.Exchange(ref _state, new SessionState(User, computer, policy));

    internal static void SetPolicy(MonitoringPolicy policy)
    {
        SessionState snapshot;
        do
        {
            snapshot = Current;
            if (snapshot.Computer.ComputerId != policy.ComputerId)
                throw new InvalidOperationException("Сеанс изменился.");
        }
        while (!ReferenceEquals(Interlocked.CompareExchange(ref _state,
            snapshot with { Policy = policy }, snapshot), snapshot));
    }
}
