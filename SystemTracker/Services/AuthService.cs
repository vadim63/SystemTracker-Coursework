using SystemTracker.Data;
using SystemTracker.Models;

namespace SystemTracker.Services;

public sealed class AuthService
{
    private readonly AuthRepository _repo = new();

    public async Task<UserSession?> LoginAsync(string login, string password)
    {
        if (string.IsNullOrWhiteSpace(login) || string.IsNullOrEmpty(password)) return null;
        var user = await _repo.AuthenticateAsync(login.Trim(), password);
        if (user is not null) Session.Begin(user);
        return user;
    }

    public Task<DateTime?> LockedUntilAsync(string login) => _repo.LockedUntilAsync(login.Trim());
}
