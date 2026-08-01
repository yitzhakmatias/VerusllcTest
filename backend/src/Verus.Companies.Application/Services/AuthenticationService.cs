using Microsoft.Extensions.Logging;
using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.Abstractions;

namespace Verus.Companies.Application.Services;

/// <summary>
/// Verifies credentials and issues an access token. The token format, the hashing
/// algorithm and the user store are all behind ports, so this class expresses only
/// the policy: look the user up, verify the password, issue a token.
/// </summary>
public sealed class AuthenticationService : IAuthenticationService
{
    private readonly IUserRepository _users;
    private readonly IAccessTokenIssuer _tokenIssuer;
    private readonly IClock _clock;
    private readonly ILogger<AuthenticationService> _logger;

    public AuthenticationService(
        IUserRepository users,
        IAccessTokenIssuer tokenIssuer,
        IClock clock,
        ILogger<AuthenticationService> logger)
    {
        _users = users;
        _tokenIssuer = tokenIssuer;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<AuthenticationResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Result<AuthenticationResponse>.Failure(
                Error.Validation("Username and password are required."));
        }

        var user = await _users
            .FindByUsernameAsync(request.Username.Trim(), cancellationToken)
            .ConfigureAwait(false);

        // Deliberately identical response for "no such user" and "wrong password":
        // distinguishing them would let an attacker enumerate valid usernames.
        if (user is null)
        {
            _logger.LogWarning("Failed login attempt for unknown user {Username}", request.Username);
            return Result<AuthenticationResponse>.Failure(
                Error.Unauthorized("Invalid username or password."));
        }

        var passwordValid = await _users
            .VerifyPasswordAsync(user, request.Password, cancellationToken)
            .ConfigureAwait(false);

        if (!passwordValid)
        {
            _logger.LogWarning("Failed login attempt for user {Username}", user.Username);
            return Result<AuthenticationResponse>.Failure(
                Error.Unauthorized("Invalid username or password."));
        }

        var token = _tokenIssuer.Issue(user);
        var expiresIn = (int)Math.Max(0d, (token.ExpiresAtUtc - _clock.UtcNow).TotalSeconds);

        _logger.LogInformation("User {Username} authenticated successfully", user.Username);

        return Result<AuthenticationResponse>.Success(new AuthenticationResponse
        {
            AccessToken = token.Value,
            TokenType = token.TokenType,
            ExpiresIn = expiresIn,
            ExpiresAtUtc = token.ExpiresAtUtc,
            User = new UserProfileResponse
            {
                Username = user.Username,
                DisplayName = user.DisplayName,
                Roles = user.Roles
            }
        });
    }
}
