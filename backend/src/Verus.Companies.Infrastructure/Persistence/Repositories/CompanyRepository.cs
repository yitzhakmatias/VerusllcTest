using Microsoft.EntityFrameworkCore;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.Entities;

namespace Verus.Companies.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core adapter for <see cref="ICompanyRepository"/>.
///
/// Two deliberate constraints:
///  * No <c>IQueryable</c> ever leaves this class. Callers receive materialised
///    lists, so the storage technology cannot leak upward through a deferred query
///    that only fails once someone enumerates it in a controller.
///  * No <c>SaveChanges</c> is called here. Committing belongs to the unit of work.
/// </summary>
public sealed class CompanyRepository : ICompanyRepository
{
    private readonly CompaniesDbContext _context;

    public CompanyRepository(CompaniesDbContext context)
    {
        _context = context;
    }

    public async Task<Company?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _context.Companies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Company>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await _context.Companies
            .AsNoTracking()
            .OrderByDescending(c => c.RelevanceScore)
            .ThenBy(c => c.NormalizedName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<Company>> SearchAsync(
        CompanySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var query = ApplyFilters(_context.Companies.AsNoTracking(), criteria);

        query = criteria.SortBy switch
        {
            CompanySortBy.Name => criteria.Descending
                ? query.OrderByDescending(c => c.NormalizedName)
                : query.OrderBy(c => c.NormalizedName),

            CompanySortBy.CreatedAt => criteria.Descending
                ? query.OrderByDescending(c => c.CreatedAtUtc)
                : query.OrderBy(c => c.CreatedAtUtc),

            // Relevance ordering uses the stored score here. When the caller also
            // supplied a search term, the application layer re-ranks the page
            // against that term — a comparison the store cannot express.
            _ => criteria.Descending
                ? query.OrderByDescending(c => c.RelevanceScore).ThenBy(c => c.NormalizedName)
                : query.OrderBy(c => c.RelevanceScore).ThenBy(c => c.NormalizedName)
        };

        return await query
            .Skip(criteria.Skip)
            .Take(criteria.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> CountAsync(
        CompanySearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        return await ApplyFilters(_context.Companies.AsNoTracking(), criteria)
            .CountAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> ExistsByRegistrableDomainAsync(
        string registrableDomain,
        Guid? excludingId = null,
        CancellationToken cancellationToken = default)
    {
        var normalized = registrableDomain.ToLowerInvariant();

        return await _context.Companies
            .AsNoTracking()
            .AnyAsync(
                c => c.RegistrableDomain == normalized && (excludingId == null || c.Id != excludingId),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task AddAsync(Company company, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(company);

        await _context.Companies
            .AddAsync(company, cancellationToken)
            .ConfigureAwait(false);
    }

    public void Update(Company company)
    {
        ArgumentNullException.ThrowIfNull(company);

        // Entities are read with AsNoTracking, so an explicit Update is required to
        // attach the instance and mark it modified.
        _context.Companies.Update(company);
    }

    public void Remove(Company company)
    {
        ArgumentNullException.ThrowIfNull(company);

        _context.Companies.Remove(company);
    }

    /// <summary>
    /// Builds the WHERE clause. Written against the denormalised columns so the
    /// predicate is translatable to SQL rather than forcing client evaluation.
    /// <c>string.Contains</c> is used in preference to <c>EF.Functions.Like</c>
    /// because the in-memory provider does not support the latter.
    /// </summary>
    private static IQueryable<Company> ApplyFilters(IQueryable<Company> query, CompanySearchCriteria criteria)
    {
        if (!string.IsNullOrWhiteSpace(criteria.Name))
        {
            var name = Domain.ValueObjects.CompanyName.Normalize(criteria.Name);

            if (name.Length > 0)
            {
                query = query.Where(c => c.NormalizedName.Contains(name));
            }
        }

        if (!string.IsNullOrWhiteSpace(criteria.Domain))
        {
            var domain = criteria.Domain.Trim().ToLowerInvariant();
            query = query.Where(c => c.RegistrableDomain.Contains(domain));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Term))
        {
            var term = criteria.Term.Trim().ToLowerInvariant();
            query = query.Where(c =>
                c.NormalizedName.Contains(term) || c.RegistrableDomain.Contains(term));
        }

        if (criteria.MinimumRelevance is { } minimum)
        {
            query = query.Where(c => c.RelevanceScore >= minimum);
        }

        return query;
    }
}
