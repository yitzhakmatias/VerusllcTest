using Verus.Companies.Domain.Exceptions;

namespace Verus.Companies.Domain.ValueObjects;

/// <summary>
/// A validated, well-formed absolute http(s) URL, together with the derived
/// parts the relevance strategy needs (registrable domain, label tokens).
/// </summary>
public sealed record WebsiteUrl
{
    public const int MaxLength = 2048;

    private WebsiteUrl(string value, string host, string domainLabel, string publicSuffix)
    {
        Value = value;
        Host = host;
        DomainLabel = domainLabel;
        PublicSuffix = publicSuffix;
    }

    /// <summary>The canonical absolute URL, e.g. "https://www.example.com/".</summary>
    public string Value { get; }

    /// <summary>Lowercased host, e.g. "www.example.com".</summary>
    public string Host { get; }

    /// <summary>
    /// The significant label of the host with "www" and the public suffix removed,
    /// e.g. "www.acme-widgets.co.uk" => "acme-widgets". This is what actually
    /// carries the brand signal for relevance scoring.
    /// </summary>
    public string DomainLabel { get; }

    /// <summary>The suffix stripped from the host, e.g. "co.uk".</summary>
    public string PublicSuffix { get; }

    /// <summary>
    /// Registrable domain used for the "search by website domain" query,
    /// e.g. "acme-widgets.co.uk".
    /// </summary>
    public string RegistrableDomain =>
        string.IsNullOrEmpty(PublicSuffix) ? DomainLabel : $"{DomainLabel}.{PublicSuffix}";

    /// <summary>
    /// Domain label split on hyphens and digit boundaries, e.g.
    /// "acme-widgets" => ["acme", "widgets"], "acme2go" => ["acme", "2", "go"].
    /// </summary>
    public IReadOnlyList<string> DomainTokens => SplitLabel(DomainLabel);

    public static WebsiteUrl Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                "Website URL must not be empty.");
        }

        var candidate = value.Trim();

        if (candidate.Length > MaxLength)
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                $"Website URL must not exceed {MaxLength} characters.");
        }

        // A scheme is required. We deliberately do NOT silently prepend "https://":
        // the specification calls for a well-formed URL and quietly repairing input
        // hides user mistakes such as "htp://example.com".
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                "Website URL must be a valid, well-formed absolute URL, for example https://www.example.com.");
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                "Website URL must use the http or https scheme.");
        }

        var host = uri.Host.ToLowerInvariant();

        if (string.IsNullOrEmpty(host))
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                "Website URL must include a host name, for example https://www.example.com.");
        }

        if (!host.Contains('.') && !host.Equals("localhost", StringComparison.Ordinal))
        {
            throw new DomainValidationException(
                nameof(WebsiteUrl),
                "Website URL host must include a domain suffix, for example https://www.example.com.");
        }

        var (label, suffix) = SplitHost(host);

        return new WebsiteUrl(uri.AbsoluteUri, host, label, suffix);
    }

    public static bool TryCreate(string? value, out WebsiteUrl? url, out string? error)
    {
        try
        {
            url = Create(value);
            error = null;
            return true;
        }
        catch (DomainValidationException ex)
        {
            url = null;
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Splits a host into (significant label, public suffix).
    /// Uses a small list of well-known multi-part suffixes rather than embedding a
    /// full Public Suffix List; that keeps the domain dependency-free. If the list
    /// ever needs to be exhaustive, swap this for an injected IPublicSuffixResolver.
    /// </summary>
    private static (string Label, string Suffix) SplitHost(string host)
    {
        var stripped = host.StartsWith("www.", StringComparison.Ordinal)
            ? host[4..]
            : host;

        var parts = stripped.Split('.', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 1)
        {
            return (parts[0], string.Empty);
        }

        // Check for a two-part suffix such as "co.uk" or "com.au".
        if (parts.Length >= 3)
        {
            var lastTwo = $"{parts[^2]}.{parts[^1]}";
            if (MultiPartSuffixes.Contains(lastTwo))
            {
                return (parts[^3], lastTwo);
            }
        }

        return (parts[^2], parts[^1]);
    }

    private static IReadOnlyList<string> SplitLabel(string label)
    {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var currentIsDigit = false;

        foreach (var c in label)
        {
            if (c is '-' or '_')
            {
                Flush(tokens, current);
                continue;
            }

            var isDigit = char.IsDigit(c);
            if (current.Length > 0 && isDigit != currentIsDigit)
            {
                Flush(tokens, current);
            }

            currentIsDigit = isDigit;
            current.Append(c);
        }

        Flush(tokens, current);
        return tokens;

        static void Flush(List<string> sink, System.Text.StringBuilder buffer)
        {
            if (buffer.Length > 0)
            {
                sink.Add(buffer.ToString());
                buffer.Clear();
            }
        }
    }

    private static readonly HashSet<string> MultiPartSuffixes = new(StringComparer.Ordinal)
    {
        "co.uk", "org.uk", "ac.uk", "gov.uk", "me.uk", "net.uk",
        "com.au", "net.au", "org.au", "edu.au", "gov.au",
        "co.nz", "net.nz", "org.nz",
        "co.jp", "or.jp", "ne.jp", "ac.jp",
        "com.br", "net.br", "org.br",
        "co.za", "org.za",
        "com.mx", "com.ar", "com.co", "com.sg", "com.hk", "com.tr",
        "co.in", "net.in", "org.in", "co.kr", "com.cn", "net.cn", "org.cn"
    };

    public override string ToString() => Value;
}
