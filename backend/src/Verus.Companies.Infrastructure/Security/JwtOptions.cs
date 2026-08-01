using System.ComponentModel.DataAnnotations;

namespace Verus.Companies.Infrastructure.Security;

/// <summary>
/// JWT signing and validation settings. Bound from configuration and validated at
/// startup so a misconfigured secret fails fast rather than at the first login.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>
    /// HMAC-SHA256 signing key. Must be at least 32 bytes.
    /// In a real deployment this comes from a secret store or environment variable,
    /// never from a checked-in appsettings file.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [MinLength(32, ErrorMessage = "The JWT signing key must be at least 32 characters.")]
    public string SigningKey { get; set; } = string.Empty;

    [Required(AllowEmptyStrings = false)]
    public string Issuer { get; set; } = "verus-companies-api";

    [Required(AllowEmptyStrings = false)]
    public string Audience { get; set; } = "verus-companies-client";

    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 60;

    /// <summary>
    /// Allowance for clock drift between the issuer and the validator.
    /// Kept small; the framework default of five minutes is unnecessarily generous.
    /// </summary>
    [Range(0, 300)]
    public int ClockSkewSeconds { get; set; } = 30;
}
