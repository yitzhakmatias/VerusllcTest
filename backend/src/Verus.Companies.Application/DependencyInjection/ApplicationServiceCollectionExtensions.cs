using Microsoft.Extensions.DependencyInjection;
using Verus.Companies.Application.Ports;
using Verus.Companies.Application.Relevance;
using Verus.Companies.Application.Services;
using Verus.Companies.Domain.Abstractions;

namespace Verus.Companies.Application.DependencyInjection;

/// <summary>
/// Registers the application layer's own services. Each layer owns its composition,
/// so the host's Program.cs stays a short list of AddX calls rather than a place
/// where every implementation detail of every layer has to be repeated.
/// </summary>
public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICompanyService, CompanyService>();
        services.AddScoped<IAuthenticationService, AuthenticationService>();

        // The relevance strategy is stateless and cheap, so a singleton is fine.
        // Swapping in a different IRelevanceStrategy here is the only change needed
        // to replace the algorithm wholesale.
        services.AddSingleton<IRelevanceStrategy, DomainSimilarityRelevanceStrategy>();

        services.AddSingleton<IClock>(SystemClock.Instance);

        return services;
    }
}
