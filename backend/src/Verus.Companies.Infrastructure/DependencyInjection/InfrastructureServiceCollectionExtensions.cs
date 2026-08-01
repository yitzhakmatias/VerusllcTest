using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Verus.Companies.Application.Ports;
using Verus.Companies.Application.Relevance;
using Verus.Companies.Infrastructure.Persistence;
using Verus.Companies.Infrastructure.Persistence.Repositories;
using Verus.Companies.Infrastructure.Security;

namespace Verus.Companies.Infrastructure.DependencyInjection;

/// <summary>
/// Composition root for the driven adapters. This is the single place where a port
/// is bound to a concrete implementation, so "what is this application actually
/// running against?" has exactly one answer to read.
/// </summary>
public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddOptions<PersistenceOptions>()
            .Bind(configuration.GetSection(PersistenceOptions.SectionName))
            .ValidateOnStart();

        services.AddOptions<RelevanceOptions>()
            .Bind(configuration.GetSection(RelevanceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<DemoUsersOptions>()
            .Bind(configuration.GetSection(DemoUsersOptions.SectionName));

        var persistence = configuration
            .GetSection(PersistenceOptions.SectionName)
            .Get<PersistenceOptions>() ?? new PersistenceOptions();

        services.AddDbContext<CompaniesDbContext>(options =>
        {
            switch (persistence.Provider)
            {
                case PersistenceProvider.Sqlite:
                    options.UseSqlite(
                        RequireConnectionString(persistence, "SQLite"),
                        sqlite => sqlite.MigrationsAssembly(typeof(CompaniesDbContext).Assembly.FullName));
                    break;

                case PersistenceProvider.SqlServer:
                    options.UseSqlServer(
                        RequireConnectionString(persistence, "SQL Server"),
                        sql =>
                        {
                            sql.MigrationsAssembly(typeof(CompaniesDbContext).Assembly.FullName);
                            sql.EnableRetryOnFailure();
                        });
                    break;

                case PersistenceProvider.InMemory:
                default:
                    // Default per the exercise brief: no database.
                    options.UseInMemoryDatabase(persistence.InMemoryDatabaseName);

                    // The in-memory provider raises a warning for transactions
                    // because it silently ignores them. Suppressed here because the
                    // unit of work already degrades to a no-op scope deliberately.
                    options.ConfigureWarnings(w =>
                        w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning));
                    break;
            }
        });

        // Swapping the storage technology means changing the two lines above.
        // These registrations, and everything above them, stay exactly as they are.
        services.AddScoped<ICompanyRepository, CompanyRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<DatabaseInitializer>();

        services.AddSingleton<IAccessTokenIssuer, JwtAccessTokenIssuer>();
        services.AddSingleton<IUserRepository, DemoUserRepository>();

        return services;
    }

    private static string RequireConnectionString(PersistenceOptions options, string providerName) =>
        string.IsNullOrWhiteSpace(options.ConnectionString)
            ? throw new InvalidOperationException(
                $"Persistence:ConnectionString must be set when Persistence:Provider is '{providerName}'.")
            : options.ConnectionString;
}
