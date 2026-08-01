using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.Abstractions;

namespace Verus.Companies.Infrastructure.Security;

/// <summary>
/// Issues signed JWT access tokens. This is the only place in the solution that
/// knows the token is a JWT; the application layer sees just
/// <see cref="IAccessTokenIssuer"/> and an opaque string.
/// </summary>
public sealed class JwtAccessTokenIssuer : IAccessTokenIssuer
{
    /// <summary>Claim type carrying the user's display name. Shared with the API layer.</summary>
    public const string DisplayNameClaimType = "display_name";

    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly SigningCredentials _credentials;

    public JwtAccessTokenIssuer(IOptions<JwtOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        _credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public IssuedToken Issue(AuthenticatedUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        var issuedAt = _clock.UtcNow;
        var expiresAt = issuedAt.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.UniqueName, user.Username),

            // A custom claim type rather than the registered "name": with inbound
            // claim mapping enabled both "name" and "unique_name" collapse onto
            // ClaimTypes.Name, and the display name would shadow the username.
            new(DisplayNameClaimType, user.DisplayName),

            // A unique token id makes individual tokens revocable if a deny-list
            // is added later.
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),

            new(JwtRegisteredClaimNames.Iat,
                issuedAt.ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64)
        };

        claims.AddRange(user.Roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issuedAt.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: _credentials);

        var encoded = new JwtSecurityTokenHandler().WriteToken(token);

        return new IssuedToken(encoded, expiresAt);
    }
}
