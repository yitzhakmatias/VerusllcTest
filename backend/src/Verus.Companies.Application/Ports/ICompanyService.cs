using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;

namespace Verus.Companies.Application.Ports;

/// <summary>
/// Driving port: the complete set of company use cases the application offers.
/// Controllers depend on this interface, never on the concrete service, so the
/// same use cases can be exercised from tests or a different transport without
/// an HTTP stack in the way.
/// </summary>
public interface ICompanyService
{
    Task<Result<CreateCompanyResponse>> CreateAsync(
        CreateCompanyRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<CompanyResponse>> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<Result<IReadOnlyList<CompanyResponse>>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<CompanySearchHit>>> SearchAsync(
        CompanyQueryRequest query,
        CancellationToken cancellationToken = default);

    Task<Result<CompanyResponse>> UpdateAsync(
        Guid id,
        UpdateCompanyRequest request,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
