using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Verus.Companies.Application.Common;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;
using Verus.Companies.Application.Services;
using Verus.Companies.Domain.Entities;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.UnitTests.Services;

/// <summary>
/// Exercises the use-case layer in isolation. Every collaborator is substituted,
/// so a failure here is a business-logic failure and never a database or HTTP one —
/// which is the practical payoff of the ports-and-adapters split.
/// </summary>
[TestFixture]
public sealed class CompanyServiceTests
{
    private ICompanyRepository _repository = null!;
    private IUnitOfWork _unitOfWork = null!;
    private IRelevanceStrategy _relevance = null!;
    private FixedClock _clock = null!;
    private CompanyService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _repository = Substitute.For<ICompanyRepository>();
        _unitOfWork = Substitute.For<IUnitOfWork>();
        _unitOfWork.Companies.Returns(_repository);

        _relevance = Substitute.For<IRelevanceStrategy>();
        _relevance.Name.Returns("test-strategy");
        StubRelevance(score: 0.9d);

        _clock = new FixedClock();

        _service = new CompanyService(
            _unitOfWork,
            _relevance,
            _clock,
            NullLogger<CompanyService>.Instance);
    }

    // ---------------------------------------------------------------------
    // Create
    // ---------------------------------------------------------------------

    [Test]
    public async Task CreateAsync_WithValidRelevantInput_Succeeds()
    {
        var result = await _service.CreateAsync(Request("Contoso", "https://contoso.com"));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Company.Name, Is.EqualTo("Contoso"));
            Assert.That(result.Value.Company.Domain, Is.EqualTo("contoso.com"));
            Assert.That(result.Value.Relevance.IsRelevant, Is.True);
        });
    }

    [Test]
    public async Task CreateAsync_OnSuccess_PersistsAndCommitsExactlyOnce()
    {
        await _service.CreateAsync(Request("Contoso", "https://contoso.com"));

        await _repository.Received(1).AddAsync(Arg.Any<Company>(), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_StampsTheEntityWithTheInjectedClock()
    {
        Company? captured = null;

        // Configures a callback rather than asserting on a call, so the entity the
        // service actually built can be inspected.
        _ = _repository.AddAsync(Arg.Do<Company>(c => captured = c), Arg.Any<CancellationToken>());

        await _service.CreateAsync(Request("Contoso", "https://contoso.com"));

        Assert.That(captured?.CreatedAtUtc, Is.EqualTo(_clock.UtcNow));
    }

    [Test]
    public async Task CreateAsync_StoresTheAssessedRelevanceScore()
    {
        StubRelevance(score: 0.72d);

        var result = await _service.CreateAsync(Request("Contoso", "https://contoso.com"));

        Assert.That(result.Value.Company.RelevanceScore, Is.EqualTo(0.72d).Within(0.0001d));
    }

    [TestCase("", "https://contoso.com", "name")]
    [TestCase("  ", "https://contoso.com", "name")]
    [TestCase("C", "https://contoso.com", "name")]
    [TestCase("Contoso", "", "websiteUrl")]
    [TestCase("Contoso", "not-a-url", "websiteUrl")]
    [TestCase("Contoso", "ftp://contoso.com", "websiteUrl")]
    public async Task CreateAsync_WithInvalidInput_FailsValidationOnTheRightField(
        string name,
        string url,
        string expectedProperty)
    {
        var result = await _service.CreateAsync(Request(name, url));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Errors.Any(e => e.Property == expectedProperty), Is.True);
        });
    }

    [Test]
    public async Task CreateAsync_WithTwoBadFields_ReportsBothInOneResponse()
    {
        // Reporting one error at a time would force the user through two
        // round trips to fix a two-field form.
        var result = await _service.CreateAsync(Request("", "nonsense"));

        Assert.Multiple(() =>
        {
            Assert.That(result.Errors, Has.Count.EqualTo(2));
            Assert.That(result.Errors.Select(e => e.Property), Is.EquivalentTo(new[] { "name", "websiteUrl" }));
        });
    }

    [Test]
    public async Task CreateAsync_WithInvalidInput_DoesNotTouchTheStore()
    {
        await _service.CreateAsync(Request("", "nonsense"));

        await _repository.DidNotReceive().AddAsync(Arg.Any<Company>(), Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_WhenNotRelevant_FailsWithAnExplanation()
    {
        StubRelevance(score: 0.10d);

        var result = await _service.CreateAsync(Request("Contoso", "https://google.com"));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Validation));
            Assert.That(result.Errors[0].Message, Does.Contain("relevant"));
            Assert.That(result.Errors[0].Message, Does.Contain("google.com"));
        });
    }

    [Test]
    public async Task CreateAsync_WhenNotRelevant_DoesNotPersist()
    {
        StubRelevance(score: 0.10d);

        await _service.CreateAsync(Request("Contoso", "https://google.com"));

        await _repository.DidNotReceive().AddAsync(Arg.Any<Company>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task CreateAsync_WhenDomainAlreadyRegistered_ReturnsConflict()
    {
        _repository
            .ExistsByRegistrableDomainAsync("contoso.com", null, Arg.Any<CancellationToken>())
            .Returns(true);

        var result = await _service.CreateAsync(Request("Contoso", "https://contoso.com"));

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Conflict));
        });
    }

    // ---------------------------------------------------------------------
    // Read
    // ---------------------------------------------------------------------

    [Test]
    public async Task GetByIdAsync_WhenPresent_ReturnsTheCompany()
    {
        var company = SampleCompany("Contoso", "https://contoso.com");
        _repository.GetByIdAsync(company.Id, Arg.Any<CancellationToken>()).Returns(company);

        var result = await _service.GetByIdAsync(company.Id);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.EqualTo(company.Id));
        });
    }

    [Test]
    public async Task GetByIdAsync_WhenMissing_ReturnsNotFound()
    {
        _repository
            .GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns((Company?)null);

        var result = await _service.GetByIdAsync(Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.NotFound));
        });
    }

    [Test]
    public async Task GetAllAsync_WhenStoreIsEmpty_SucceedsWithAnEmptyList()
    {
        // An empty store is not an error. This is what lets the controller answer
        // 200 with [] rather than 404.
        _repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns(Array.Empty<Company>());

        var result = await _service.GetAllAsync();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.Empty);
        });
    }

    // ---------------------------------------------------------------------
    // Search
    // ---------------------------------------------------------------------

    [Test]
    public async Task SearchAsync_WithNoMatches_SucceedsWithAnEmptyPage()
    {
        _repository.SearchAsync(Arg.Any<CompanySearchCriteria>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<Company>());
        _repository.CountAsync(Arg.Any<CompanySearchCriteria>(), Arg.Any<CancellationToken>()).Returns(0);

        var result = await _service.SearchAsync(new CompanyQueryRequest { Q = "nothing" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Items, Is.Empty);
            Assert.That(result.Value.TotalCount, Is.Zero);
        });
    }

    [Test]
    public async Task SearchAsync_OrdersResultsByRelevanceToTheSearchTerm()
    {
        // The store returns these in an arbitrary order; the service must rank the
        // exact name match above the mere domain match.
        var exact = SampleCompany("Contoso", "https://contoso.com");
        var partial = SampleCompany("Contoso Manufacturing", "https://contoso-manufacturing.com");
        var weak = SampleCompany("Fabrikam", "https://contoso-partners.com");

        StubSearch(weak, partial, exact);

        var result = await _service.SearchAsync(new CompanyQueryRequest { Q = "contoso" });

        var names = result.Value.Items.Select(h => h.Company.Name).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(names[0], Is.EqualTo("Contoso"), "Exact name match should rank first.");
            Assert.That(result.Value.Items[0].MatchScore, Is.GreaterThan(result.Value.Items[^1].MatchScore));
        });
    }

    [Test]
    public async Task SearchAsync_EveryHitCarriesAMatchReason()
    {
        StubSearch(SampleCompany("Contoso", "https://contoso.com"));

        var result = await _service.SearchAsync(new CompanyQueryRequest { Q = "contoso" });

        Assert.That(result.Value.Items.All(h => !string.IsNullOrWhiteSpace(h.MatchReason)), Is.True);
    }

    [Test]
    public async Task SearchAsync_PassesTheNameFilterThroughToTheStore()
    {
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { Name = "contoso" });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => c.Name == "contoso"),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SearchAsync_PassesTheDomainFilterThroughToTheStore()
    {
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { Domain = "contoso.com" });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => c.Domain == "contoso.com"),
            Arg.Any<CancellationToken>());
    }

    [TestCase("name", CompanySortBy.Name)]
    [TestCase("createdAt", CompanySortBy.CreatedAt)]
    [TestCase("relevance", CompanySortBy.Relevance)]
    [TestCase(null, CompanySortBy.Relevance)]
    public async Task SearchAsync_MapsTheSortField(string? sortBy, CompanySortBy expected)
    {
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { SortBy = sortBy });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => c.SortBy == expected),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SearchAsync_WithAnUnknownSortField_ReturnsValidationFailure()
    {
        var result = await _service.SearchAsync(new CompanyQueryRequest { SortBy = "colour" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Errors[0].Property, Is.EqualTo("sortBy"));
        });
    }

    [Test]
    public async Task SearchAsync_WithAnUnknownSortDirection_ReturnsValidationFailure()
    {
        var result = await _service.SearchAsync(new CompanyQueryRequest { SortDirection = "sideways" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Errors[0].Property, Is.EqualTo("sortDirection"));
        });
    }

    [Test]
    public async Task SearchAsync_SortingByName_DefaultsToAscending()
    {
        // Names read naturally A-Z, whereas relevance and recency read best
        // highest-first. The default direction follows the field.
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { SortBy = "name" });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => !c.Descending),
            Arg.Any<CancellationToken>());
    }

    [TestCase(0, 1)]
    [TestCase(-5, 1)]
    public async Task SearchAsync_ClampsAnOutOfRangePageToOne(int requested, int expected)
    {
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { Page = requested });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => c.Page == expected),
            Arg.Any<CancellationToken>());
    }

    [TestCase(0, 1)]
    [TestCase(5000, 200)]
    public async Task SearchAsync_ClampsPageSizeToTheSupportedRange(int requested, int expected)
    {
        // An unbounded page size is a denial-of-service vector on a large store.
        StubSearch();

        await _service.SearchAsync(new CompanyQueryRequest { PageSize = requested });

        await _repository.Received(1).SearchAsync(
            Arg.Is<CompanySearchCriteria>(c => c.PageSize == expected),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task SearchAsync_ReportsTheTotalCountForPaging()
    {
        StubSearch(SampleCompany("Contoso", "https://contoso.com"));
        _repository.CountAsync(Arg.Any<CompanySearchCriteria>(), Arg.Any<CancellationToken>()).Returns(137);

        var result = await _service.SearchAsync(new CompanyQueryRequest { PageSize = 10 });

        Assert.Multiple(() =>
        {
            Assert.That(result.Value.TotalCount, Is.EqualTo(137));
            Assert.That(result.Value.TotalPages, Is.EqualTo(14));
            Assert.That(result.Value.HasNextPage, Is.True);
            Assert.That(result.Value.HasPreviousPage, Is.False);
        });
    }

    // ---------------------------------------------------------------------
    // Update and delete
    // ---------------------------------------------------------------------

    [Test]
    public async Task UpdateAsync_WhenMissing_ReturnsNotFound()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Company?)null);

        var result = await _service.UpdateAsync(
            Guid.NewGuid(),
            new UpdateCompanyRequest { Name = "Contoso", WebsiteUrl = "https://contoso.com" });

        Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.NotFound));
    }

    [Test]
    public async Task UpdateAsync_RevalidatesRelevance()
    {
        var company = SampleCompany("Contoso", "https://contoso.com");
        _repository.GetByIdAsync(company.Id, Arg.Any<CancellationToken>()).Returns(company);
        StubRelevance(score: 0.05d);

        var result = await _service.UpdateAsync(
            company.Id,
            new UpdateCompanyRequest { Name = "Contoso", WebsiteUrl = "https://unrelated-site.com" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.Validation));
        });
    }

    [Test]
    public async Task UpdateAsync_ExcludesItselfFromTheDuplicateCheck()
    {
        // Re-saving a company without changing its URL must not collide with itself.
        var company = SampleCompany("Contoso", "https://contoso.com");
        _repository.GetByIdAsync(company.Id, Arg.Any<CancellationToken>()).Returns(company);

        await _service.UpdateAsync(
            company.Id,
            new UpdateCompanyRequest { Name = "Contoso", WebsiteUrl = "https://contoso.com" });

        await _repository.Received(1).ExistsByRegistrableDomainAsync(
            "contoso.com",
            company.Id,
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task UpdateAsync_OnSuccess_AdvancesUpdatedAtButKeepsCreatedAt()
    {
        var company = SampleCompany("Contoso", "https://contoso.com");
        var createdAt = company.CreatedAtUtc;
        _repository.GetByIdAsync(company.Id, Arg.Any<CancellationToken>()).Returns(company);

        _clock.Advance(TimeSpan.FromHours(3));

        var result = await _service.UpdateAsync(
            company.Id,
            new UpdateCompanyRequest { Name = "Contoso Group", WebsiteUrl = "https://contoso.com" });

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.CreatedAtUtc, Is.EqualTo(createdAt));
            Assert.That(result.Value.UpdatedAtUtc, Is.EqualTo(_clock.UtcNow));
        });
    }

    [Test]
    public async Task DeleteAsync_WhenPresent_RemovesAndCommits()
    {
        var company = SampleCompany("Contoso", "https://contoso.com");
        _repository.GetByIdAsync(company.Id, Arg.Any<CancellationToken>()).Returns(company);

        var result = await _service.DeleteAsync(company.Id);

        Assert.That(result.IsSuccess, Is.True);
        _repository.Received(1).Remove(company);
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task DeleteAsync_WhenMissing_ReturnsNotFound()
    {
        _repository.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns((Company?)null);

        var result = await _service.DeleteAsync(Guid.NewGuid());

        Assert.That(result.PrimaryErrorType, Is.EqualTo(ErrorType.NotFound));
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private static CreateCompanyRequest Request(string name, string url) =>
        new() { Name = name, WebsiteUrl = url };

    private void StubRelevance(double score)
    {
        _relevance
            .AssessAsync(Arg.Any<CompanyName>(), Arg.Any<WebsiteUrl>(), Arg.Any<CancellationToken>())
            .Returns(new RelevanceAssessment(
                score,
                Threshold: 0.55d,
                Strategy: "test-strategy",
                Signals: [new RelevanceSignal("stub", score, 1d, "stubbed for test")]));
    }

    private void StubSearch(params Company[] companies)
    {
        _repository
            .SearchAsync(Arg.Any<CompanySearchCriteria>(), Arg.Any<CancellationToken>())
            .Returns(companies);

        _repository
            .CountAsync(Arg.Any<CompanySearchCriteria>(), Arg.Any<CancellationToken>())
            .Returns(companies.Length);
    }

    private Company SampleCompany(string name, string url, double relevance = 0.9d) =>
        Company.Create(
            CompanyName.Create(name),
            WebsiteUrl.Create(url),
            relevance,
            _clock);
}
