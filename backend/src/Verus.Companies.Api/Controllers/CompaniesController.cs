using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Verus.Companies.Api.Contracts;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;

namespace Verus.Companies.Api.Controllers;

/// <summary>
/// HTTP adapter for the company use cases.
///
/// Every action follows the same three steps: hand the request to the service,
/// map a failure onto a problem response, map a success onto a 2xx. There is no
/// business logic here by design — the specification requires it to live below
/// this layer, and keeping the controller this thin is what makes that verifiable
/// at a glance.
/// </summary>
[ApiController]
[Route("api/companies")]
[Authorize]
[Produces("application/json")]
public sealed class CompaniesController : ControllerBase
{
    private readonly ICompanyService _companies;
    private readonly ILogger<CompaniesController> _logger;

    public CompaniesController(ICompanyService companies, ILogger<CompaniesController> logger)
    {
        _companies = companies;
        _logger = logger;
    }

    /// <summary>Submits a new company. Returns 201 with a Location header on success.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(CreateCompanyResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreateCompanyResponse>> CreateAsync(
        [FromBody] CreateCompanyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _companies.CreateAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.ToProblem(this);
        }

        // Addressed by route name rather than by action name: ASP.NET Core strips
        // the "Async" suffix from action names by default, so nameof(GetByIdAsync)
        // would not resolve and the Location header would fail to generate.
        return CreatedAtRoute(
            routeName: "GetCompanyById",
            routeValues: new { id = result.Value.Company.Id },
            value: result.Value);
    }

    /// <summary>Returns every stored company. An empty store yields 200 with an empty array.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<CompanyResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<CompanyResponse>>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        var result = await _companies.GetAllAsync(cancellationToken);

        return result.IsFailure
            ? result.ToProblem(this)
            : Ok(result.Value);
    }

    /// <summary>
    /// Filtered, sorted, paged search. Supports partial or full name, website
    /// domain, and a free-text term; results are relevance-ordered by default.
    /// No match is 200 with an empty page, not 404 — the collection exists, it is
    /// simply empty for this query.
    /// </summary>
    [HttpGet("search")]
    [ProducesResponseType(typeof(PagedResponse<CompanySearchHit>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResponse<CompanySearchHit>>> SearchAsync(
        [FromQuery] CompanyQueryRequest query,
        CancellationToken cancellationToken)
    {
        var result = await _companies.SearchAsync(query, cancellationToken);

        return result.IsFailure
            ? result.ToProblem(this)
            : Ok(result.Value);
    }

    /// <summary>Returns a single company, or 404 if no record has that id.</summary>
    [HttpGet("{id:guid}", Name = "GetCompanyById")]
    [ProducesResponseType(typeof(CompanyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CompanyResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _companies.GetByIdAsync(id, cancellationToken);

        return result.IsFailure
            ? result.ToProblem(this)
            : Ok(result.Value);
    }

    /// <summary>Replaces a company's details. Revalidates name, URL and relevance.</summary>
    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(CompanyResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CompanyResponse>> UpdateAsync(
        Guid id,
        [FromBody] UpdateCompanyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _companies.UpdateAsync(id, request, cancellationToken);

        return result.IsFailure
            ? result.ToProblem(this)
            : Ok(result.Value);
    }

    /// <summary>Deletes a company. Returns 204 on success, 404 if it did not exist.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var result = await _companies.DeleteAsync(id, cancellationToken);

        if (result.IsFailure)
        {
            return result.ToProblem(this);
        }

        _logger.LogInformation("Company {CompanyId} deleted via API", id);

        return NoContent();
    }
}
