using Microsoft.Extensions.Logging;
using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;
using Verus.Companies.Application.Relevance;
using Verus.Companies.Application.Validation;
using Verus.Companies.Domain.Abstractions;
using Verus.Companies.Domain.Entities;

namespace Verus.Companies.Application.Services;

/// <summary>
/// Implements the company use cases. This is where the business rules live — the
/// specification is explicit that controllers must not host business logic, so the
/// controllers below this are thin adapters that translate HTTP to these calls.
///
/// Every collaborator is an interface owned by this layer, which is what allows the
/// whole class to be unit-tested with no database and no HTTP host.
/// </summary>
public sealed class CompanyService : ICompanyService
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly IRelevanceStrategy _relevanceStrategy;
    private readonly IClock _clock;
    private readonly ILogger<CompanyService> _logger;

    public CompanyService(
        IUnitOfWork unitOfWork,
        IRelevanceStrategy relevanceStrategy,
        IClock clock,
        ILogger<CompanyService> logger)
    {
        _unitOfWork = unitOfWork;
        _relevanceStrategy = relevanceStrategy;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<CreateCompanyResponse>> CreateAsync(
        CreateCompanyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. Shape and format rules, via the domain value objects.
        var validation = CompanyInputValidator.Validate(request.Name, request.WebsiteUrl);

        if (validation.IsFailure)
        {
            _logger.LogInformation(
                "Rejected company submission for {Name}: {Errors}",
                request.Name,
                string.Join("; ", validation.Errors.Select(static e => e.Message)));

            return Result<CreateCompanyResponse>.Failure(validation.Errors);
        }

        var (name, website) = (validation.Value.Name, validation.Value.Website);

        // 2. Relevance rule — the name must actually relate to the site.
        var assessment = await _relevanceStrategy
            .AssessAsync(name, website, cancellationToken)
            .ConfigureAwait(false);

        if (!assessment.IsRelevant)
        {
            _logger.LogInformation(
                "Rejected company submission for {Name} against {Url}: {Explanation}",
                name.Value,
                website.Value,
                assessment.Explain());

            return Result<CreateCompanyResponse>.Failure(Error.Validation(
                $"Company name '{name.Value}' does not appear to be relevant to '{website.Host}' ({assessment.Explain()}).",
                "name"));
        }

        // 3. Uniqueness rule — one record per site.
        var duplicate = await _unitOfWork.Companies
            .ExistsByRegistrableDomainAsync(website.RegistrableDomain, excludingId: null, cancellationToken)
            .ConfigureAwait(false);

        if (duplicate)
        {
            _logger.LogInformation(
                "Rejected duplicate company submission for domain {Domain}",
                website.RegistrableDomain);

            return Result<CreateCompanyResponse>.Failure(Error.Conflict(
                $"A company is already registered for the domain '{website.RegistrableDomain}'.",
                "websiteUrl"));
        }

        var company = Company.Create(name, website, assessment.Score, _clock);

        await _unitOfWork.Companies.AddAsync(company, cancellationToken).ConfigureAwait(false);
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Created company {CompanyId} ({Name} -> {Url}) with relevance {Score:0.000}",
            company.Id,
            company.Name.Value,
            company.Website.Value,
            company.RelevanceScore);

        return Result<CreateCompanyResponse>.Success(new CreateCompanyResponse
        {
            Company = CompanyResponse.FromEntity(company),
            Relevance = ToReport(assessment)
        });
    }

    public async Task<Result<CompanyResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var company = await _unitOfWork.Companies
            .GetByIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (company is null)
        {
            _logger.LogInformation("Company {CompanyId} was not found", id);
            return Result<CompanyResponse>.Failure(Error.NotFound($"No company exists with id '{id}'."));
        }

        return Result<CompanyResponse>.Success(CompanyResponse.FromEntity(company));
    }

    public async Task<Result<IReadOnlyList<CompanyResponse>>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var companies = await _unitOfWork.Companies
            .GetAllAsync(cancellationToken)
            .ConfigureAwait(false);

        // An empty collection is a legitimate result, not an error: the endpoint
        // returns 200 with [] rather than 404. Absence of matches is not absence
        // of the resource.
        IReadOnlyList<CompanyResponse> items = companies
            .Select(CompanyResponse.FromEntity)
            .ToList();

        return Result<IReadOnlyList<CompanyResponse>>.Success(items);
    }

    public async Task<Result<PagedResponse<CompanySearchHit>>> SearchAsync(
        CompanyQueryRequest query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var criteriaResult = BuildCriteria(query);

        if (criteriaResult.IsFailure)
        {
            return Result<PagedResponse<CompanySearchHit>>.Failure(criteriaResult.Errors);
        }

        var criteria = criteriaResult.Value;

        var total = await _unitOfWork.Companies
            .CountAsync(criteria, cancellationToken)
            .ConfigureAwait(false);

        var matches = await _unitOfWork.Companies
            .SearchAsync(criteria, cancellationToken)
            .ConfigureAwait(false);

        var searchTerm = FirstNonEmpty(query.Q, query.Name, query.Domain);

        var hits = matches
            .Select(company => ScoreHit(company, searchTerm))
            .ToList();

        // When the caller supplied a term and asked for relevance ordering, rank by
        // how well each record matches THAT term, not by the stored creation-time
        // score. The store cannot compute this, so it is done here after the
        // filtering and paging have already reduced the set.
        if (criteria.SortBy == CompanySortBy.Relevance && !string.IsNullOrWhiteSpace(searchTerm))
        {
            hits = criteria.Descending
                ? hits.OrderByDescending(static h => h.MatchScore)
                      .ThenBy(static h => h.Company.Name, StringComparer.OrdinalIgnoreCase)
                      .ToList()
                : hits.OrderBy(static h => h.MatchScore)
                      .ThenBy(static h => h.Company.Name, StringComparer.OrdinalIgnoreCase)
                      .ToList();
        }

        if (hits.Count == 0)
        {
            _logger.LogInformation(
                "Company search returned no results for name={Name}, domain={Domain}, q={Term}",
                query.Name,
                query.Domain,
                query.Q);
        }

        var response = PagedResponse<CompanySearchHit>.Create(hits, criteria.Page, criteria.PageSize, total);

        return Result<PagedResponse<CompanySearchHit>>.Success(response);
    }

    public async Task<Result<CompanyResponse>> UpdateAsync(
        Guid id,
        UpdateCompanyRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var company = await _unitOfWork.Companies
            .GetByIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (company is null)
        {
            return Result<CompanyResponse>.Failure(Error.NotFound($"No company exists with id '{id}'."));
        }

        var validation = CompanyInputValidator.Validate(request.Name, request.WebsiteUrl);

        if (validation.IsFailure)
        {
            return Result<CompanyResponse>.Failure(validation.Errors);
        }

        var (name, website) = (validation.Value.Name, validation.Value.Website);

        var assessment = await _relevanceStrategy
            .AssessAsync(name, website, cancellationToken)
            .ConfigureAwait(false);

        if (!assessment.IsRelevant)
        {
            return Result<CompanyResponse>.Failure(Error.Validation(
                $"Company name '{name.Value}' does not appear to be relevant to '{website.Host}' ({assessment.Explain()}).",
                "name"));
        }

        var duplicate = await _unitOfWork.Companies
            .ExistsByRegistrableDomainAsync(website.RegistrableDomain, excludingId: id, cancellationToken)
            .ConfigureAwait(false);

        if (duplicate)
        {
            return Result<CompanyResponse>.Failure(Error.Conflict(
                $"A different company is already registered for the domain '{website.RegistrableDomain}'.",
                "websiteUrl"));
        }

        company.Update(name, website, assessment.Score, _clock);

        _unitOfWork.Companies.Update(company);
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Updated company {CompanyId}", company.Id);

        return Result<CompanyResponse>.Success(CompanyResponse.FromEntity(company));
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var company = await _unitOfWork.Companies
            .GetByIdAsync(id, cancellationToken)
            .ConfigureAwait(false);

        if (company is null)
        {
            return Result.Failure(Error.NotFound($"No company exists with id '{id}'."));
        }

        _unitOfWork.Companies.Remove(company);
        await _unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Deleted company {CompanyId}", id);

        return Result.Success();
    }

    /// <summary>Translates the public query contract into the repository's criteria object.</summary>
    private static Result<CompanySearchCriteria> BuildCriteria(CompanyQueryRequest query)
    {
        CompanySortBy sortBy;

        switch ((query.SortBy ?? "relevance").Trim().ToLowerInvariant())
        {
            case "relevance" or "":
                sortBy = CompanySortBy.Relevance;
                break;
            case "name":
                sortBy = CompanySortBy.Name;
                break;
            case "createdat" or "created":
                sortBy = CompanySortBy.CreatedAt;
                break;
            default:
                return Result<CompanySearchCriteria>.Failure(Error.Validation(
                    "sortBy must be one of: relevance, name, createdAt.",
                    "sortBy"));
        }

        bool descending;

        switch ((query.SortDirection ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "":
                // Relevance and recency read best highest-first; names read best A-Z.
                descending = sortBy != CompanySortBy.Name;
                break;
            case "desc" or "descending":
                descending = true;
                break;
            case "asc" or "ascending":
                descending = false;
                break;
            default:
                return Result<CompanySearchCriteria>.Failure(Error.Validation(
                    "sortDirection must be either 'asc' or 'desc'.",
                    "sortDirection"));
        }

        return Result<CompanySearchCriteria>.Success(new CompanySearchCriteria
        {
            Name = NullIfBlank(query.Name),
            Domain = NullIfBlank(query.Domain),
            Term = NullIfBlank(query.Q),
            MinimumRelevance = query.MinRelevance,
            SortBy = sortBy,
            Descending = descending,
            Page = query.Page < 1 ? 1 : query.Page,
            PageSize = Math.Clamp(query.PageSize, 1, 200)
        });
    }

    /// <summary>
    /// Scores one record against the caller's search term and states why, so the
    /// ordering of the result set is explainable rather than opaque.
    /// </summary>
    private static CompanySearchHit ScoreHit(Company company, string? term)
    {
        var response = CompanyResponse.FromEntity(company);

        if (string.IsNullOrWhiteSpace(term))
        {
            // No term: fall back to the stored name-to-URL relevance.
            return new CompanySearchHit
            {
                Company = response,
                MatchScore = Math.Round(company.RelevanceScore, 4),
                MatchReason = "No search term supplied; ranked by stored name-to-URL relevance."
            };
        }

        var needle = term.Trim().ToLowerInvariant();
        var haystackName = company.NormalizedName;
        var haystackDomain = company.RegistrableDomain;

        double score;
        string reason;

        if (haystackName.Equals(needle, StringComparison.Ordinal))
        {
            score = 1d;
            reason = "Exact name match.";
        }
        else if (haystackDomain.Equals(needle, StringComparison.Ordinal))
        {
            score = 0.97d;
            reason = "Exact domain match.";
        }
        else if (haystackName.StartsWith(needle, StringComparison.Ordinal))
        {
            score = 0.90d;
            reason = "Name starts with the search term.";
        }
        else if (haystackName.Contains(needle, StringComparison.Ordinal))
        {
            score = 0.80d;
            reason = "Name contains the search term.";
        }
        else if (haystackDomain.Contains(needle, StringComparison.Ordinal))
        {
            score = 0.70d;
            reason = "Domain contains the search term.";
        }
        else
        {
            var nameSimilarity = StringSimilarity.JaroWinkler(needle, haystackName);
            var domainSimilarity = StringSimilarity.JaroWinkler(needle, haystackDomain);
            score = Math.Max(nameSimilarity, domainSimilarity) * 0.6d;
            reason = $"Fuzzy match (name {nameSimilarity:0.00}, domain {domainSimilarity:0.00}).";
        }

        return new CompanySearchHit
        {
            Company = response,
            MatchScore = Math.Round(Math.Clamp(score, 0d, 1d), 4),
            MatchReason = reason
        };
    }

    private static RelevanceReport ToReport(RelevanceAssessment assessment) => new()
    {
        Score = Math.Round(assessment.Score, 4),
        Threshold = assessment.Threshold,
        IsRelevant = assessment.IsRelevant,
        Strategy = assessment.Strategy,
        Signals = assessment.Signals
            .Select(static s => new RelevanceSignalReport
            {
                Name = s.Name,
                Score = Math.Round(s.Score, 4),
                Weight = s.Weight,
                Detail = s.Detail
            })
            .ToList()
    };

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(static v => !string.IsNullOrWhiteSpace(v));
}
