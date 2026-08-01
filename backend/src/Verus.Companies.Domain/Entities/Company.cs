using Verus.Companies.Domain.Abstractions;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Domain.Entities;

/// <summary>
/// Aggregate root. A Company can only exist in a valid state: the constructor is
/// private and every creation path goes through <see cref="Create"/>, which takes
/// already-validated value objects.
/// </summary>
public sealed class Company
{
    // Required by EF Core materialisation. Never call this from application code.
    private Company()
    {
        Name = null!;
        Website = null!;
        NormalizedName = null!;
        RegistrableDomain = null!;
    }

    private Company(
        Guid id,
        CompanyName name,
        WebsiteUrl website,
        double relevanceScore,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        Name = name;
        Website = website;
        RelevanceScore = relevanceScore;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
        NormalizedName = name.Normalized;
        RegistrableDomain = website.RegistrableDomain;
    }

    public Guid Id { get; private set; }

    public CompanyName Name { get; private set; }

    public WebsiteUrl Website { get; private set; }

    /// <summary>
    /// Name-to-URL relevance score in [0,1] computed at the time the record was
    /// accepted. Persisted rather than recomputed so that results remain
    /// reproducible and the decision is auditable after the fact.
    /// </summary>
    public double RelevanceScore { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>
    /// Denormalised, persisted projection of <see cref="CompanyName.Normalized"/>.
    /// Exists so name search can be pushed down to the store as a translatable
    /// predicate instead of being evaluated client-side after loading every row.
    /// </summary>
    public string NormalizedName { get; private set; }

    /// <summary>
    /// Denormalised, persisted projection of <see cref="WebsiteUrl.RegistrableDomain"/>,
    /// for the same reason as <see cref="NormalizedName"/>.
    /// </summary>
    public string RegistrableDomain { get; private set; }

    public static Company Create(
        CompanyName name,
        WebsiteUrl website,
        double relevanceScore,
        IClock clock,
        Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(website);
        ArgumentNullException.ThrowIfNull(clock);

        return new Company(
            id ?? Guid.CreateVersion7(),
            name,
            website,
            Math.Clamp(relevanceScore, 0d, 1d),
            clock.UtcNow);
    }

    /// <summary>
    /// Present so the aggregate is ready for the "extensible to updates" requirement;
    /// the derived projections are kept in step here rather than by the caller.
    /// </summary>
    public void Update(CompanyName name, WebsiteUrl website, double relevanceScore, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(website);
        ArgumentNullException.ThrowIfNull(clock);

        Name = name;
        Website = website;
        RelevanceScore = Math.Clamp(relevanceScore, 0d, 1d);
        NormalizedName = name.Normalized;
        RegistrableDomain = website.RegistrableDomain;
        UpdatedAtUtc = clock.UtcNow;
    }
}
