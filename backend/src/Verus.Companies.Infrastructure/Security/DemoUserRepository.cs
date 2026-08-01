using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Verus.Companies.Application.Ports;

namespace Verus.Companies.Infrastructure.Security;

/// <summary>Seed accounts, supplied by configuration.</summary>
public sealed class DemoUsersOptions
{
    public const string SectionName = "DemoUsers";

    public List<DemoUserSeed> Users { get; set; } = [];
}

/// <summary>A single configured account. Passwords are hashed on load, never stored as given.</summary>
public sealed class DemoUserSeed
{
    public string Username { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public List<string> Roles { get; set; } = [];
}

/// <summary>
/// In-memory user store for the exercise. It exists behind <see cref="IUserRepository"/>
/// for the same reason the company repository does: replacing it with an EF-backed
/// or identity-provider-backed implementation is a registration change in
/// <c>AddInfrastructure</c>, and nothing in the application layer moves.
///
/// Even though the accounts are fixed, passwords are still PBKDF2-hashed and
/// compared in fixed time — a demo store that verifies with <c>==</c> teaches the
/// wrong pattern to whoever copies it next.
/// </summary>
public sealed class DemoUserRepository : IUserRepository
{
    private readonly ConcurrentDictionary<string, StoredUser> _users;

    public DemoUserRepository(IOptions<DemoUsersOptions> options)
    {
        _users = new ConcurrentDictionary<string, StoredUser>(StringComparer.OrdinalIgnoreCase);

        foreach (var seed in options.Value.Users)
        {
            if (string.IsNullOrWhiteSpace(seed.Username) || string.IsNullOrWhiteSpace(seed.Password))
            {
                continue;
            }

            var user = new StoredUser(
                new AuthenticatedUser(
                    // Deterministic id from the username, so a restart does not
                    // invalidate a token that is still within its lifetime.
                    DeterministicId(seed.Username),
                    seed.Username,
                    string.IsNullOrWhiteSpace(seed.DisplayName) ? seed.Username : seed.DisplayName,
                    seed.Roles.Count > 0 ? seed.Roles : ["user"]),
                PasswordHasher.Hash(seed.Password));

            _users[seed.Username] = user;
        }
    }

    public Task<AuthenticatedUser?> FindByUsernameAsync(
        string username,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var found = _users.TryGetValue(username, out var stored) ? stored.User : null;

        return Task.FromResult(found);
    }

    public Task<bool> VerifyPasswordAsync(
        AuthenticatedUser user,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        cancellationToken.ThrowIfCancellationRequested();

        if (!_users.TryGetValue(user.Username, out var stored))
        {
            return Task.FromResult(false);
        }

        return Task.FromResult(PasswordHasher.Verify(password, stored.PasswordHash));
    }

    private static Guid DeterministicId(string username)
    {
        var bytes = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(username.ToLowerInvariant()));

        return new Guid(bytes.AsSpan(0, 16));
    }

    private sealed record StoredUser(AuthenticatedUser User, string PasswordHash);
}
