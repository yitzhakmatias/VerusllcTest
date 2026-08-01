using Verus.Companies.Domain.Entities;

namespace Verus.Companies.Application.Ports;

/// <summary>
/// Driven port for company persistence. The application layer owns this contract;
/// Infrastructure supplies the adapter. Note what is absent: no IQueryable escapes,
/// no EF types, no in-memory collection is exposed. Callers can only ask questions
/// this interface anticipates, which is what keeps the storage choice swappable
/// and satisfies the specification's "internal storage structures must not be
/// exposed outside the application layer".
/// </summary>
public interface ICompanyRepository
{
    Task<Company?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Company>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Filtered query. All criteria are optional and combine with AND.
    /// Ordering and paging are applied by the adapter so they can be pushed down
    /// to the store rather than materialising the whole table first.
    /// </summary>
    Task<IReadOnlyList<Company>> SearchAsync(
        CompanySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<int> CountAsync(
        CompanySearchCriteria criteria,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Used to enforce uniqueness on the registrable domain, so the same site
    /// cannot be registered twice under two different names.
    /// </summary>
    Task<bool> ExistsByRegistrableDomainAsync(
        string registrableDomain,
        Guid? excludingId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(Company company, CancellationToken cancellationToken = default);

    void Update(Company company);

    void Remove(Company company);
}

/// <summary>How the caller wants a search result set ordered.</summary>
public enum CompanySortBy
{
    /// <summary>Highest stored relevance score first — the specification's default for search.</summary>
    Relevance,
    Name,
    CreatedAt
}

/// <summary>
/// Query object for <see cref="ICompanyRepository.SearchAsync"/>. Grouping the
/// criteria into one type means adding a new filter later does not change the
/// port's method signature or break existing adapters.
/// </summary>
public sealed record CompanySearchCriteria
{
    /// <summary>Partial or full company name, matched case-insensitively against the normalised name.</summary>
    public string? Name { get; init; }

    /// <summary>Website domain, matched against the registrable domain, e.g. "example.com" or just "example".</summary>
    public string? Domain { get; init; }

    /// <summary>Free-text term matched against either name or domain.</summary>
    public string? Term { get; init; }

    /// <summary>Excludes records whose stored relevance score falls below this value.</summary>
    public double? MinimumRelevance { get; init; }

    public CompanySortBy SortBy { get; init; } = CompanySortBy.Relevance;

    public bool Descending { get; init; } = true;

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 25;

    public int Skip => (Page - 1) * PageSize;

    public static CompanySearchCriteria Empty => new();
}
