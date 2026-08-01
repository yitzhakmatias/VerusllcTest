using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Application.Ports;

/// <summary>
/// Driven port for deciding whether a company name is relevant to a website URL.
/// Modelled as a strategy because the specification explicitly leaves the technique
/// open: swapping domain matching for page-content inspection or an ML scorer must
/// not require touching the service that consumes it.
/// </summary>
public interface IRelevanceStrategy
{
    /// <summary>Human-readable identifier, surfaced in responses and logs so a score can be traced to the algorithm that produced it.</summary>
    string Name { get; }

    Task<RelevanceAssessment> AssessAsync(
        CompanyName name,
        WebsiteUrl website,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// The verdict plus the reasoning behind it. The specification asks for an
/// "explainable" technique, so the signals that produced the score travel with it
/// rather than being discarded.
/// </summary>
public sealed record RelevanceAssessment(
    double Score,
    double Threshold,
    string Strategy,
    IReadOnlyList<RelevanceSignal> Signals)
{
    public bool IsRelevant => Score >= Threshold;

    /// <summary>One-line summary suitable for a 400 response body.</summary>
    public string Explain()
    {
        var top = Signals
            .OrderByDescending(static s => s.Score)
            .Take(3)
            .Select(static s => $"{s.Name} {s.Score:0.00}");

        return $"relevance {Score:0.00} (threshold {Threshold:0.00}); strongest signals: {string.Join(", ", top)}";
    }
}

/// <summary>A single named contribution to the overall score, in [0,1].</summary>
public sealed record RelevanceSignal(string Name, double Score, double Weight, string Detail);
