using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;

namespace Verus.Companies.Application.Ports;

/// <summary>Driving port for authentication use cases.</summary>
public interface IAuthenticationService
{
    Task<Result<AuthenticationResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Driven port for issuing access tokens. Named for what it does, not for JWT
/// specifically, so the token format can change without the use case knowing.
/// </summary>
public interface IAccessTokenIssuer
{
    IssuedToken Issue(AuthenticatedUser user);
}

/// <summary>Driven port for looking up and verifying users.</summary>
public interface IUserRepository
{
    Task<AuthenticatedUser?> FindByUsernameAsync(
        string username,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Verifies a plaintext password against the stored credential. Implemented in
    /// Infrastructure so the hashing algorithm never leaks into the application layer.
    /// </summary>
    Task<bool> VerifyPasswordAsync(
        AuthenticatedUser user,
        string password,
        CancellationToken cancellationToken = default);
}

/// <summary>An authenticated principal, free of any credential material.</summary>
public sealed record AuthenticatedUser(
    Guid Id,
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles);

/// <summary>A token and its expiry, as returned by the issuer.</summary>
public sealed record IssuedToken(string Value, DateTimeOffset ExpiresAtUtc, string TokenType = "Bearer");
