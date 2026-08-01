using System.ComponentModel.DataAnnotations;

namespace Verus.Companies.Application.Dtos;

/// <summary>Credentials submitted to the login endpoint.</summary>
public sealed record LoginRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Username is required.")]
    public string Username { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Password is required.")]
    public string Password { get; init; } = string.Empty;
}

/// <summary>Issued access token and the metadata a client needs to use it.</summary>
public sealed record AuthenticationResponse
{
    public required string AccessToken { get; init; }

    public required string TokenType { get; init; }

    /// <summary>Lifetime in seconds, so the client can schedule a re-login before expiry.</summary>
    public required int ExpiresIn { get; init; }

    public required DateTimeOffset ExpiresAtUtc { get; init; }

    public required UserProfileResponse User { get; init; }
}

/// <summary>Non-sensitive user details. Never carries a password or a hash.</summary>
public sealed record UserProfileResponse
{
    public required string Username { get; init; }

    public required string DisplayName { get; init; }

    public required IReadOnlyList<string> Roles { get; init; }
}
