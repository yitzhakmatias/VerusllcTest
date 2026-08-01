using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.Abstractions;
using Verus.Companies.Domain.Entities;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Infrastructure.Persistence;

/// <summary>
/// Brings the store up to a usable state at startup: applies migrations when the
/// provider is relational, and optionally seeds a few example records so the UI
/// has something to show on first run.
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly CompaniesDbContext _context;
    private readonly IRelevanceStrategy _relevanceStrategy;
    private readonly IClock _clock;
    private readonly PersistenceOptions _options;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        CompaniesDbContext context,
        IRelevanceStrategy relevanceStrategy,
        IClock clock,
        IOptions<PersistenceOptions> options,
        ILogger<DatabaseInitializer> logger)
    {
        _context = context;
        _relevanceStrategy = relevanceStrategy;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_context.Database.IsInMemory())
        {
            // The in-memory provider has no schema and no migration history;
            // EnsureCreated simply materialises the model.
            await _context.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("In-memory store ready (database name: {Name}).", _options.InMemoryDatabaseName);
        }
        else if (_options.ApplyMigrationsOnStartup)
        {
            var pending = await _context.Database
                .GetPendingMigrationsAsync(cancellationToken)
                .ConfigureAwait(false);

            var pendingList = pending.ToList();

            if (pendingList.Count > 0)
            {
                _logger.LogInformation(
                    "Applying {Count} pending migration(s): {Migrations}",
                    pendingList.Count,
                    string.Join(", ", pendingList));

                await _context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _logger.LogInformation("Database schema is up to date; no migrations to apply.");
            }
        }

        if (_options.SeedSampleData)
        {
            await SeedAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await _context.Companies.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        // Seed rows go through the same relevance strategy as user submissions, so
        // the sample data cannot contain records the API itself would have rejected.
        (string Name, string Url)[] samples =
        [
            ("Contoso Manufacturing", "https://www.contoso.com"),
            ("Fabrikam Residences", "https://fabrikam.com"),
            ("Northwind Traders", "https://www.northwindtraders.com"),
            ("Adventure Works Cycles", "https://adventure-works.com"),
            ("Tailspin Toys", "https://www.tailspintoys.com")
        ];

        foreach (var (name, url) in samples)
        {
            if (!CompanyName.TryCreate(name, out var companyName, out _) ||
                !WebsiteUrl.TryCreate(url, out var website, out _))
            {
                continue;
            }

            var assessment = await _relevanceStrategy
                .AssessAsync(companyName!, website!, cancellationToken)
                .ConfigureAwait(false);

            if (!assessment.IsRelevant)
            {
                _logger.LogWarning(
                    "Skipped seed record {Name}: {Explanation}",
                    name,
                    assessment.Explain());
                continue;
            }

            _context.Companies.Add(Company.Create(companyName!, website!, assessment.Score, _clock));
        }

        var inserted = await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Seeded {Count} sample company record(s).", inserted);
    }
}
