using System.ComponentModel.DataAnnotations;

namespace Verus.Companies.Application.Relevance;

/// <summary>
/// Tuning knobs for <see cref="DomainSimilarityRelevanceStrategy"/>, bound from
/// configuration so the threshold can be adjusted per environment without a rebuild.
/// </summary>
public sealed class RelevanceOptions
{
    public const string SectionName = "Relevance";

    /// <summary>
    /// Minimum combined score for a submission to be accepted. 0.55 is the default
    /// because it accepts "Acme Widgets" for acme-widgets.com and rejects
    /// "Acme Widgets" for google.com, while leaving room for abbreviations.
    /// </summary>
    [Range(0d, 1d)]
    public double Threshold { get; set; } = 0.55d;

    /// <summary>Weight of exact/near-exact match between the name and the domain label.</summary>
    [Range(0d, 1d)]
    public double DirectMatchWeight { get; set; } = 0.45d;

    /// <summary>Weight of per-token containment of name words inside the domain label.</summary>
    [Range(0d, 1d)]
    public double TokenCoverageWeight { get; set; } = 0.30d;

    /// <summary>Weight of fuzzy character-level similarity.</summary>
    [Range(0d, 1d)]
    public double FuzzyWeight { get; set; } = 0.15d;

    /// <summary>
    /// Weight of the acronym/initialism signal. Higher than its rarity might
    /// suggest because when it fires exactly it is close to conclusive:
    /// "International Business Machines" / ibm.com is not a coincidence.
    /// </summary>
    [Range(0d, 1d)]
    public double AcronymWeight { get; set; } = 0.20d;

    /// <summary>
    /// How much of the final score comes from the weighted mean of all signals,
    /// with the remainder coming from the single strongest signal.
    ///
    /// Below 0.5 on purpose. Evidence of relevance is disjunctive: an exact
    /// acronym match or an exact name match each settles the question on its own,
    /// and averaging them against three necessarily-quiet signals would bury them.
    /// The mean still contributes enough that several weak signals together can
    /// carry a partial match such as "Fabrikam Residences" / fabrikam.com.
    ///
    /// The default was chosen by sweeping this value and <see cref="AcronymWeight"/>
    /// against a labelled set of matched and mismatched pairs; see
    /// backend/tests/verify_relevance.py.
    /// </summary>
    [Range(0d, 1d)]
    public double MeanBlend { get; set; } = 0.40d;

    /// <summary>
    /// When true, hosts such as "localhost" and IP literals bypass the relevance
    /// gate. Useful for local development and integration tests; off in production.
    /// </summary>
    public bool AllowLocalHosts { get; set; }
}
