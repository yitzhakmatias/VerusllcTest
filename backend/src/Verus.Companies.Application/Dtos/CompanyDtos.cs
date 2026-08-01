using System.ComponentModel.DataAnnotations;
using Verus.Companies.Domain.Entities;

namespace Verus.Companies.Application.Dtos;

/// <summary>
/// Inbound contract for creating a company. Data annotations give a cheap first
/// pass at the API edge; the authoritative rules still live in the domain value
/// objects, so a caller that bypasses the controller cannot skip validation.
/// </summary>
public sealed record CreateCompanyRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Company name must not be empty.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Company name must be between 2 and 200 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Website URL must not be empty.")]
    [StringLength(2048, ErrorMessage = "Website URL must not exceed 2048 characters.")]
    [Url(ErrorMessage = "Website URL must be a valid, well-formed URL, for example https://www.example.com.")]
    public string WebsiteUrl { get; init; } = string.Empty;
}

/// <summary>Inbound contract for a full update. Same shape as create, separate type so the two can diverge.</summary>
public sealed record UpdateCompanyRequest
{
    [Required(AllowEmptyStrings = false, ErrorMessage = "Company name must not be empty.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Company name must be between 2 and 200 characters.")]
    public string Name { get; init; } = string.Empty;

    [Required(AllowEmptyStrings = false, ErrorMessage = "Website URL must not be empty.")]
    [StringLength(2048, ErrorMessage = "Website URL must not exceed 2048 characters.")]
    [Url(ErrorMessage = "Website URL must be a valid, well-formed URL, for example https://www.example.com.")]
    public string WebsiteUrl { get; init; } = string.Empty;
}

/// <summary>
/// Outbound representation of a company. The entity itself is never serialised:
/// this type is the published contract and can stay stable while the aggregate
/// changes shape behind it.
/// </summary>
public sealed record CompanyResponse
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public required string WebsiteUrl { get; init; }

    public required string Domain { get; init; }

    /// <summary>Name-to-URL relevance recorded when the company was accepted, in [0,1].</summary>
    public required double RelevanceScore { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    /// <summary>Maps the aggregate onto the wire contract. Kept here so the domain stays unaware of it.</summary>
    public static CompanyResponse FromEntity(Company company) => new()
    {
        Id = company.Id,
        Name = company.Name.Value,
        WebsiteUrl = company.Website.Value,
        Domain = company.Website.RegistrableDomain,
        RelevanceScore = Math.Round(company.RelevanceScore, 4),
        CreatedAtUtc = company.CreatedAtUtc,
        UpdatedAtUtc = company.UpdatedAtUtc
    };
}

/// <summary>
/// A search hit: the company plus why it ranked where it did. Returned by the
/// relevance-ordered search endpoint so the ordering is inspectable by the client.
/// </summary>
public sealed record CompanySearchHit
{
    public required CompanyResponse Company { get; init; }

    /// <summary>Score of this record against the caller's query, in [0,1].</summary>
    public required double MatchScore { get; init; }

    public required string MatchReason { get; init; }
}

/// <summary>Envelope for any paged collection. Generic so future endpoints reuse it unchanged.</summary>
public sealed record PagedResponse<T>
{
    public required IReadOnlyList<T> Items { get; init; }

    public required int Page { get; init; }

    public required int PageSize { get; init; }

    public required int TotalCount { get; init; }

    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling((double)TotalCount / PageSize);

    public bool HasPreviousPage => Page > 1;

    public bool HasNextPage => Page < TotalPages;

    public static PagedResponse<T> Create(IReadOnlyList<T> items, int page, int pageSize, int totalCount) => new()
    {
        Items = items,
        Page = page,
        PageSize = pageSize,
        TotalCount = totalCount
    };
}

/// <summary>Query parameters accepted by the search endpoint.</summary>
public sealed record CompanyQueryRequest
{
    /// <summary>Partial or full company name.</summary>
    public string? Name { get; init; }

    /// <summary>Website domain, full ("example.com") or partial ("example").</summary>
    public string? Domain { get; init; }

    /// <summary>Free-text term matched against name or domain.</summary>
    public string? Q { get; init; }

    [Range(0d, 1d, ErrorMessage = "minRelevance must be between 0 and 1.")]
    public double? MinRelevance { get; init; }

    /// <summary>One of: relevance, name, createdAt. Defaults to relevance.</summary>
    public string? SortBy { get; init; }

    /// <summary>One of: asc, desc.</summary>
    public string? SortDirection { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "page must be 1 or greater.")]
    public int Page { get; init; } = 1;

    [Range(1, 200, ErrorMessage = "pageSize must be between 1 and 200.")]
    public int PageSize { get; init; } = 25;
}

/// <summary>
/// Returned on a successful create so the client can show the user why the
/// submission was accepted, and with what confidence.
/// </summary>
public sealed record CreateCompanyResponse
{
    public required CompanyResponse Company { get; init; }

    public required RelevanceReport Relevance { get; init; }
}

/// <summary>Serialisable form of a relevance assessment.</summary>
public sealed record RelevanceReport
{
    public required double Score { get; init; }

    public required double Threshold { get; init; }

    public required bool IsRelevant { get; init; }

    public required string Strategy { get; init; }

    public required IReadOnlyList<RelevanceSignalReport> Signals { get; init; }
}

/// <summary>Serialisable form of a single relevance signal.</summary>
public sealed record RelevanceSignalReport
{
    public required string Name { get; init; }

    public required double Score { get; init; }

    public required double Weight { get; init; }

    public required string Detail { get; init; }
}
