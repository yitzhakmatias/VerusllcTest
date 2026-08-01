using System.Text.RegularExpressions;
using Verus.Companies.Domain.Exceptions;

namespace Verus.Companies.Domain.ValueObjects;

/// <summary>
/// A validated company name. Construction is the only way to obtain one, so an
/// instance of this type is proof that the "not empty / at least a few characters"
/// rule from the specification has already been satisfied.
/// </summary>
public sealed partial record CompanyName
{
    public const int MinLength = 2;
    public const int MaxLength = 200;

    private CompanyName(string value) => Value = value;

    public string Value { get; }

    /// <summary>
    /// Name with punctuation and corporate suffixes stripped, lowercased.
    /// Used by the relevance strategy; precomputed here because it is a stable
    /// property of the name itself, not of any particular comparison.
    /// </summary>
    public string Normalized => Normalize(Value);

    public static CompanyName Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(
                nameof(CompanyName),
                "Company name must not be empty.");
        }

        var trimmed = CollapseWhitespace(value.Trim());

        if (trimmed.Length < MinLength)
        {
            throw new DomainValidationException(
                nameof(CompanyName),
                $"Company name must contain at least {MinLength} characters.");
        }

        if (trimmed.Length > MaxLength)
        {
            throw new DomainValidationException(
                nameof(CompanyName),
                $"Company name must not exceed {MaxLength} characters.");
        }

        if (!HasLetterOrDigit(trimmed))
        {
            throw new DomainValidationException(
                nameof(CompanyName),
                "Company name must contain at least one letter or digit.");
        }

        return new CompanyName(trimmed);
    }

    /// <summary>
    /// Non-throwing counterpart of <see cref="Create"/>, for call sites that
    /// want to accumulate several validation errors rather than fail on the first.
    /// </summary>
    public static bool TryCreate(string? value, out CompanyName? name, out string? error)
    {
        try
        {
            name = Create(value);
            error = null;
            return true;
        }
        catch (DomainValidationException ex)
        {
            name = null;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Lowercases, strips diacritics-free punctuation, removes common legal
    /// suffixes (inc, llc, ltd, gmbh...) and collapses whitespace.
    /// Kept deterministic and culture-invariant so tests are stable everywhere.
    /// </summary>
    public static string Normalize(string value)
    {
        var lowered = value.ToLowerInvariant();
        var cleaned = NonAlphanumeric().Replace(lowered, " ");
        var tokens = cleaned
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(static token => !LegalSuffixes.Contains(token))
            .ToArray();

        // If the name is nothing but suffixes ("LLC"), keep the original tokens
        // rather than returning an empty string.
        if (tokens.Length == 0)
        {
            tokens = cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        return string.Join(' ', tokens);
    }

    /// <summary>Normalized tokens, e.g. "Acme Widgets, Inc." => ["acme", "widgets"].</summary>
    public IReadOnlyList<string> Tokens =>
        Normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static readonly HashSet<string> LegalSuffixes = new(StringComparer.Ordinal)
    {
        "inc", "incorporated", "llc", "llp", "lp", "ltd", "limited", "co", "corp",
        "corporation", "company", "gmbh", "ag", "sa", "sas", "srl", "bv", "nv",
        "plc", "pty", "oy", "ab", "as", "kk", "spa", "sl", "the", "group", "holdings"
    };

    private static bool HasLetterOrDigit(string value)
    {
        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                return true;
            }
        }

        return false;
    }

    private static string CollapseWhitespace(string value) =>
        Whitespace().Replace(value, " ");

    public override string ToString() => Value;

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonAlphanumeric();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
