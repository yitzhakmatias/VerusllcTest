using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Application.Relevance;

/// <summary>
/// Decides whether a company name is relevant to its website URL by comparing the
/// name against the registrable domain label. Fully offline and deterministic: no
/// network call, no external service, so it is fast, testable and cannot fail
/// because a third party is down.
///
/// Four independent signals are combined as a weighted sum:
///
///   1. Direct match     - normalised name, with separators removed, versus the
///                         domain label. Catches "Acme Widgets" / acmewidgets.com.
///   2. Token coverage   - what fraction of the name's words appear in the domain,
///                         weighted by word length so "Systems" counts for less
///                         than "Cloudflare". Catches partial-brand domains.
///   3. Fuzzy similarity - Jaro-Winkler and Dice over the compact forms. Absorbs
///                         typos, plurals and minor abbreviations.
///   4. Acronym          - initials of the name versus the domain label. Catches
///                         "International Business Machines" / ibm.com.
///
/// The weighted sum is then lifted by the strongest single signal, so one decisive
/// piece of evidence (an exact match) is not diluted by the others being weak.
/// Every signal is returned alongside the score, which is what makes a rejection
/// explainable to the user rather than an opaque "not relevant".
/// </summary>
public sealed class DomainSimilarityRelevanceStrategy : IRelevanceStrategy
{
    private static readonly HashSet<string> GenericTokens = new(StringComparer.Ordinal)
    {
        "systems", "solutions", "services", "technologies", "technology", "software",
        "consulting", "partners", "ventures", "labs", "digital", "global", "international",
        "enterprises", "industries", "media", "studio", "studios", "works", "agency"
    };

    private readonly RelevanceOptions _options;
    private readonly ILogger<DomainSimilarityRelevanceStrategy> _logger;

    public DomainSimilarityRelevanceStrategy(
        IOptions<RelevanceOptions> options,
        ILogger<DomainSimilarityRelevanceStrategy> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public string Name => "domain-similarity/v1";

    public Task<RelevanceAssessment> AssessAsync(
        CompanyName name,
        WebsiteUrl website,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(website);

        cancellationToken.ThrowIfCancellationRequested();

        if (_options.AllowLocalHosts && IsLocalHost(website.Host))
        {
            var bypass = new RelevanceAssessment(
                Score: 1d,
                Threshold: _options.Threshold,
                Strategy: Name,
                Signals: [new RelevanceSignal("local-host-bypass", 1d, 1d, $"Host '{website.Host}' is local; relevance check skipped.")]);

            return Task.FromResult(bypass);
        }

        var nameCompact = Compact(name.Normalized);
        var domainCompact = Compact(website.DomainLabel);
        var nameTokens = name.Tokens;
        var domainTokens = website.DomainTokens;

        var direct = DirectMatchSignal(nameCompact, domainCompact);
        var coverage = TokenCoverageSignal(nameTokens, domainCompact);
        var fuzzy = FuzzySignal(nameCompact, domainCompact);
        var acronym = AcronymSignal(nameTokens, domainCompact, domainTokens);

        IReadOnlyList<RelevanceSignal> signals = [direct, coverage, fuzzy, acronym];

        var totalWeight = direct.Weight + coverage.Weight + fuzzy.Weight + acronym.Weight;
        var weighted = totalWeight > 0d
            ? signals.Sum(s => s.Score * s.Weight) / totalWeight
            : 0d;

        // A single conclusive signal should be able to carry the decision on its own,
        // because evidence of relevance is disjunctive rather than cumulative: an
        // exact acronym match settles the question even though the other three
        // signals stay quiet. Blending the mean with the strongest signal does that
        // without letting one weak-but-nonzero signal push a bad match over the line,
        // since an unrelated pair has no strong signal to be lifted by.
        var strongest = signals.Max(static s => s.Score);
        var blend = Math.Clamp(_options.MeanBlend, 0d, 1d);
        var score = Math.Clamp((weighted * blend) + (strongest * (1d - blend)), 0d, 1d);

        var assessment = new RelevanceAssessment(score, _options.Threshold, Name, signals);

        _logger.LogDebug(
            "Relevance assessed for {CompanyName} against {Host}: score {Score:0.000}, threshold {Threshold:0.000}, relevant {IsRelevant}",
            name.Value,
            website.Host,
            score,
            _options.Threshold,
            assessment.IsRelevant);

        return Task.FromResult(assessment);
    }

    /// <summary>Signal 1: how close the whole name is to the whole domain label.</summary>
    private RelevanceSignal DirectMatchSignal(string nameCompact, string domainCompact)
    {
        double score;
        string detail;

        if (nameCompact.Length == 0 || domainCompact.Length == 0)
        {
            score = 0d;
            detail = "One side is empty after normalisation.";
        }
        else if (string.Equals(nameCompact, domainCompact, StringComparison.Ordinal))
        {
            score = 1d;
            detail = $"Name '{nameCompact}' equals domain label '{domainCompact}'.";
        }
        else if (domainCompact.Contains(nameCompact, StringComparison.Ordinal))
        {
            // Full name inside the domain. Scale by how much of the domain it explains,
            // so "ai" inside "openai" is not treated as strongly as "openai" itself.
            var ratio = (double)nameCompact.Length / domainCompact.Length;
            score = 0.75d + (0.25d * ratio);
            detail = $"Domain label '{domainCompact}' contains the full name '{nameCompact}'.";
        }
        else if (nameCompact.Contains(domainCompact, StringComparison.Ordinal))
        {
            var ratio = (double)domainCompact.Length / nameCompact.Length;
            score = 0.70d + (0.25d * ratio);
            detail = $"Name '{nameCompact}' contains the domain label '{domainCompact}'.";
        }
        else
        {
            var common = StringSimilarity.LongestCommonSubstring(nameCompact, domainCompact);
            var shortest = Math.Min(nameCompact.Length, domainCompact.Length);

            // Require a run of at least 3 characters before treating overlap as evidence;
            // shorter runs occur by chance between unrelated words.
            score = common >= 3 ? (double)common / shortest * 0.7d : 0d;
            detail = $"Longest shared run between '{nameCompact}' and '{domainCompact}' is {common} character(s).";
        }

        return new RelevanceSignal("direct-match", Math.Clamp(score, 0d, 1d), _options.DirectMatchWeight, detail);
    }

    /// <summary>Signal 2: fraction of the name's words present in the domain label.</summary>
    private RelevanceSignal TokenCoverageSignal(IReadOnlyList<string> nameTokens, string domainCompact)
    {
        if (nameTokens.Count == 0 || domainCompact.Length == 0)
        {
            return new RelevanceSignal("token-coverage", 0d, _options.TokenCoverageWeight, "No tokens to compare.");
        }

        double matchedWeight = 0d;
        double totalWeight = 0d;
        var matched = new List<string>();

        foreach (var token in nameTokens)
        {
            // Longer, more distinctive words carry more evidence than short generic
            // ones; "Cloudflare" matching matters far more than "Systems" matching.
            var weight = GenericTokens.Contains(token) ? 0.35d : Math.Min(token.Length, 12);
            totalWeight += weight;

            if (token.Length >= 3 && domainCompact.Contains(token, StringComparison.Ordinal))
            {
                matchedWeight += weight;
                matched.Add(token);
            }
            else if (token.Length >= 4)
            {
                // Allow a near-miss on longer tokens to catch plurals and typos.
                var similarity = StringSimilarity.JaroWinkler(token, domainCompact);
                if (similarity >= 0.88d)
                {
                    matchedWeight += weight * 0.8d;
                    matched.Add($"{token}~");
                }
            }
        }

        var score = totalWeight > 0d ? matchedWeight / totalWeight : 0d;

        var detail = matched.Count > 0
            ? $"Matched name token(s) [{string.Join(", ", matched)}] within domain label '{domainCompact}'."
            : $"No name token appears in domain label '{domainCompact}'.";

        return new RelevanceSignal("token-coverage", Math.Clamp(score, 0d, 1d), _options.TokenCoverageWeight, detail);
    }

    /// <summary>Signal 3: character-level fuzzy similarity, tolerant of typos.</summary>
    private RelevanceSignal FuzzySignal(string nameCompact, string domainCompact)
    {
        if (nameCompact.Length == 0 || domainCompact.Length == 0)
        {
            return new RelevanceSignal("fuzzy-similarity", 0d, _options.FuzzyWeight, "One side is empty after normalisation.");
        }

        var jaroWinkler = StringSimilarity.JaroWinkler(nameCompact, domainCompact);
        var dice = StringSimilarity.DiceCoefficient(nameCompact, domainCompact);
        var score = (jaroWinkler * 0.6d) + (dice * 0.4d);

        return new RelevanceSignal(
            "fuzzy-similarity",
            Math.Clamp(score, 0d, 1d),
            _options.FuzzyWeight,
            $"Jaro-Winkler {jaroWinkler:0.00}, Dice {dice:0.00} between '{nameCompact}' and '{domainCompact}'.");
    }

    /// <summary>Signal 4: the name's initials versus the domain label.</summary>
    private RelevanceSignal AcronymSignal(
        IReadOnlyList<string> nameTokens,
        string domainCompact,
        IReadOnlyList<string> domainTokens)
    {
        if (nameTokens.Count < 2 || domainCompact.Length == 0)
        {
            return new RelevanceSignal("acronym", 0d, _options.AcronymWeight, "Name has too few words to form an acronym.");
        }

        var acronym = StringSimilarity.Acronym(nameTokens);

        if (string.Equals(acronym, domainCompact, StringComparison.Ordinal))
        {
            return new RelevanceSignal("acronym", 1d, _options.AcronymWeight,
                $"Name initials '{acronym}' equal domain label '{domainCompact}'.");
        }

        // Also try the acronym of the domain's own words, for hyphenated domains.
        var domainAcronym = StringSimilarity.Acronym(domainTokens);
        if (domainTokens.Count >= 2 && string.Equals(acronym, domainAcronym, StringComparison.Ordinal))
        {
            return new RelevanceSignal("acronym", 0.9d, _options.AcronymWeight,
                $"Name initials '{acronym}' equal domain initials '{domainAcronym}'.");
        }

        if (acronym.Length >= 2 && domainCompact.Contains(acronym, StringComparison.Ordinal))
        {
            return new RelevanceSignal("acronym", 0.65d, _options.AcronymWeight,
                $"Domain label '{domainCompact}' contains name initials '{acronym}'.");
        }

        return new RelevanceSignal("acronym", 0d, _options.AcronymWeight,
            $"Name initials '{acronym}' do not appear in domain label '{domainCompact}'.");
    }

    /// <summary>Strips every separator so "acme-widgets" and "acme widgets" compare equal.</summary>
    private static string Compact(string value)
    {
        Span<char> buffer = value.Length <= 256 ? stackalloc char[value.Length] : new char[value.Length];
        var length = 0;

        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                buffer[length++] = char.ToLowerInvariant(c);
            }
        }

        return new string(buffer[..length]);
    }

    private static bool IsLocalHost(string host) =>
        host.Equals("localhost", StringComparison.Ordinal)
        || host.Equals("127.0.0.1", StringComparison.Ordinal)
        || host.Equals("::1", StringComparison.Ordinal)
        || host.EndsWith(".local", StringComparison.Ordinal)
        || System.Net.IPAddress.TryParse(host, out _);
}
