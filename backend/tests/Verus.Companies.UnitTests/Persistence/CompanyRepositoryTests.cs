using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Verus.Companies.Application.Ports;
using Verus.Companies.Domain.Entities;
using Verus.Companies.Domain.ValueObjects;
using Verus.Companies.Infrastructure.Persistence;
using Verus.Companies.Infrastructure.Persistence.Repositories;

namespace Verus.Companies.UnitTests.Persistence;

/// <summary>
/// Runs the real EF adapter against the real in-memory provider, so the value
/// converters, the denormalised columns and the query translation are all
/// genuinely exercised rather than mocked away.
/// </summary>
[TestFixture]
public sealed class CompanyRepositoryTests
{
    private CompaniesDbContext _context = null!;
    private CompanyRepository _repository = null!;
    private UnitOfWork _unitOfWork = null!;
    private FixedClock _clock = null!;

    [SetUp]
    public async Task SetUp()
    {
        var options = new DbContextOptionsBuilder<CompaniesDbContext>()
            // A unique database name per test keeps fixtures isolated; a shared
            // name would let one test's rows leak into another's assertions.
            .UseInMemoryDatabase($"repo-tests-{Guid.NewGuid()}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        _context = new CompaniesDbContext(options);
        _repository = new CompanyRepository(_context);
        _unitOfWork = new UnitOfWork(_context, _repository, NullLogger<UnitOfWork>.Instance);
        _clock = new FixedClock();

        await SeedAsync();
    }

    [TearDown]
    public void TearDown() => _context.Dispose();

    // ---------------------------------------------------------------------
    // Round-trip
    // ---------------------------------------------------------------------

    [Test]
    public async Task AddAsync_ThenSaveChanges_PersistsTheRecord()
    {
        var company = Build("Litware", "https://litware.com");

        await _repository.AddAsync(company);
        var affected = await _unitOfWork.SaveChangesAsync();

        var reloaded = await _repository.GetByIdAsync(company.Id);

        Assert.Multiple(() =>
        {
            Assert.That(affected, Is.EqualTo(1));
            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.Name.Value, Is.EqualTo("Litware"));
        });
    }

    [Test]
    public async Task AddAsync_WithoutSaveChanges_DoesNotPersist()
    {
        // Proves the unit of work really does own the commit boundary.
        var company = Build("Litware", "https://litware.com");

        await _repository.AddAsync(company);

        var count = await _repository.CountAsync(CompanySearchCriteria.Empty);

        Assert.That(count, Is.EqualTo(3), "The uncommitted record should not be visible.");
    }

    [Test]
    public async Task ValueObjects_SurviveARoundTrip()
    {
        var company = Build("Acme Widgets, Inc.", "https://www.acme-widgets.co.uk");

        await _repository.AddAsync(company);
        await _unitOfWork.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var reloaded = await _repository.GetByIdAsync(company.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded!.Name.Value, Is.EqualTo("Acme Widgets, Inc."));
            Assert.That(reloaded.Name.Normalized, Is.EqualTo("acme widgets"));
            Assert.That(reloaded.Website.RegistrableDomain, Is.EqualTo("acme-widgets.co.uk"));
            Assert.That(reloaded.Website.DomainLabel, Is.EqualTo("acme-widgets"));
        });
    }

    [Test]
    public async Task GetByIdAsync_WithAnUnknownId_ReturnsNull()
    {
        Assert.That(await _repository.GetByIdAsync(Guid.NewGuid()), Is.Null);
    }

    [Test]
    public async Task GetAllAsync_ReturnsEverythingOrderedByRelevance()
    {
        var all = await _repository.GetAllAsync();

        Assert.Multiple(() =>
        {
            Assert.That(all, Has.Count.EqualTo(3));
            Assert.That(all.Select(c => c.RelevanceScore), Is.Ordered.Descending);
        });
    }

    // ---------------------------------------------------------------------
    // Filtering
    // ---------------------------------------------------------------------

    [Test]
    public async Task SearchAsync_ByPartialName_MatchesCaseInsensitively()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria { Name = "CONT" });

        Assert.That(results.Select(c => c.Name.Value), Is.EquivalentTo(new[] { "Contoso Manufacturing" }));
    }

    [Test]
    public async Task SearchAsync_ByName_IgnoresLegalSuffixes()
    {
        // The stored form is normalised, so searching for "Fabrikam Ltd" still
        // finds the record saved as "Fabrikam Residences".
        var results = await _repository.SearchAsync(new CompanySearchCriteria { Name = "Fabrikam Ltd" });

        Assert.That(results, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task SearchAsync_ByFullDomain_ReturnsTheMatch()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria { Domain = "contoso.com" });

        Assert.That(results, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task SearchAsync_ByPartialDomain_ReturnsTheMatch()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria { Domain = "fabrikam" });

        Assert.That(results, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task SearchAsync_ByTerm_MatchesEitherNameOrDomain()
    {
        var byName = await _repository.SearchAsync(new CompanySearchCriteria { Term = "northwind" });
        var byDomain = await _repository.SearchAsync(new CompanySearchCriteria { Term = "contoso.com" });

        Assert.Multiple(() =>
        {
            Assert.That(byName, Has.Count.EqualTo(1));
            Assert.That(byDomain, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task SearchAsync_WithNoMatch_ReturnsAnEmptyList()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria { Name = "nonexistent" });

        Assert.That(results, Is.Empty);
    }

    [Test]
    public async Task SearchAsync_FiltersByMinimumRelevance()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria { MinimumRelevance = 0.85d });

        Assert.That(results.All(c => c.RelevanceScore >= 0.85d), Is.True);
    }

    [Test]
    public async Task SearchAsync_CombinesFiltersWithAnd()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria
        {
            Name = "contoso",
            Domain = "fabrikam"
        });

        Assert.That(results, Is.Empty, "Criteria must intersect, not union.");
    }

    // ---------------------------------------------------------------------
    // Sorting and paging
    // ---------------------------------------------------------------------

    [Test]
    public async Task SearchAsync_SortedByName_IsAlphabetical()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria
        {
            SortBy = CompanySortBy.Name,
            Descending = false
        });

        Assert.That(results.Select(c => c.NormalizedName), Is.Ordered);
    }

    [Test]
    public async Task SearchAsync_SortedByCreatedAtDescending_IsNewestFirst()
    {
        var results = await _repository.SearchAsync(new CompanySearchCriteria
        {
            SortBy = CompanySortBy.CreatedAt,
            Descending = true
        });

        Assert.That(results.Select(c => c.CreatedAtUtc), Is.Ordered.Descending);
    }

    [Test]
    public async Task SearchAsync_AppliesPaging()
    {
        var firstPage = await _repository.SearchAsync(new CompanySearchCriteria { Page = 1, PageSize = 2 });
        var secondPage = await _repository.SearchAsync(new CompanySearchCriteria { Page = 2, PageSize = 2 });

        Assert.Multiple(() =>
        {
            Assert.That(firstPage, Has.Count.EqualTo(2));
            Assert.That(secondPage, Has.Count.EqualTo(1));
            Assert.That(firstPage.Select(c => c.Id), Is.Not.EquivalentTo(secondPage.Select(c => c.Id)));
        });
    }

    [Test]
    public async Task CountAsync_IgnoresPagingAndCountsTheWholeMatch()
    {
        // Paging the count would make the client's page arithmetic wrong.
        var count = await _repository.CountAsync(new CompanySearchCriteria { Page = 1, PageSize = 1 });

        Assert.That(count, Is.EqualTo(3));
    }

    // ---------------------------------------------------------------------
    // Uniqueness, update, delete
    // ---------------------------------------------------------------------

    [Test]
    public async Task ExistsByRegistrableDomainAsync_WhenPresent_IsTrue()
    {
        Assert.That(await _repository.ExistsByRegistrableDomainAsync("contoso.com"), Is.True);
    }

    [Test]
    public async Task ExistsByRegistrableDomainAsync_WhenAbsent_IsFalse()
    {
        Assert.That(await _repository.ExistsByRegistrableDomainAsync("nowhere.com"), Is.False);
    }

    [Test]
    public async Task ExistsByRegistrableDomainAsync_ExcludesTheGivenId()
    {
        var existing = (await _repository.GetAllAsync())
            .First(c => c.RegistrableDomain == "contoso.com");

        var exists = await _repository.ExistsByRegistrableDomainAsync("contoso.com", existing.Id);

        Assert.That(exists, Is.False, "A record must not count as its own duplicate.");
    }

    [Test]
    public async Task Update_ThenSaveChanges_PersistsTheNewValuesAndProjections()
    {
        var company = (await _repository.GetAllAsync()).First(c => c.RegistrableDomain == "contoso.com");

        _clock.Advance(TimeSpan.FromDays(1));
        company.Update(
            CompanyName.Create("Contoso Group Holdings"),
            WebsiteUrl.Create("https://www.contoso.co.uk"),
            0.91d,
            _clock);

        _repository.Update(company);
        await _unitOfWork.SaveChangesAsync();
        _context.ChangeTracker.Clear();

        var reloaded = await _repository.GetByIdAsync(company.Id);

        Assert.Multiple(() =>
        {
            Assert.That(reloaded!.Name.Value, Is.EqualTo("Contoso Group Holdings"));
            Assert.That(reloaded.RegistrableDomain, Is.EqualTo("contoso.co.uk"));
            Assert.That(reloaded.NormalizedName, Is.EqualTo("contoso"));
            Assert.That(reloaded.UpdatedAtUtc, Is.EqualTo(_clock.UtcNow));
        });
    }

    [Test]
    public async Task Remove_ThenSaveChanges_DeletesTheRecord()
    {
        var company = (await _repository.GetAllAsync()).First();

        _repository.Remove(company);
        await _unitOfWork.SaveChangesAsync();

        Assert.That(await _repository.GetByIdAsync(company.Id), Is.Null);
    }

    [Test]
    public async Task BeginTransactionAsync_OnTheInMemoryProvider_ReturnsANoOpScope()
    {
        // Documents the degradation explicitly: callers must not rely on rollback
        // semantics the configured store does not provide.
        await using var scope = await _unitOfWork.BeginTransactionAsync();

        Assert.That(scope, Is.Not.Null);
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private async Task SeedAsync()
    {
        _context.Companies.AddRange(
            Build("Contoso Manufacturing", "https://www.contoso.com", 0.95d),
            Build("Fabrikam Residences", "https://fabrikam.com", 0.71d),
            Build("Northwind Traders", "https://northwind.com", 0.88d));

        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private Company Build(string name, string url, double relevance = 0.9d)
    {
        var company = Company.Create(
            CompanyName.Create(name),
            WebsiteUrl.Create(url),
            relevance,
            _clock);

        // Stagger creation times so "sort by created date" has something to order.
        _clock.Advance(TimeSpan.FromMinutes(1));

        return company;
    }
}
