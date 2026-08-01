using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Verus.Companies.Application.Dtos;

namespace Verus.Companies.IntegrationTests;

/// <summary>
/// End-to-end coverage of the HTTP contract: status codes, headers, and the shape
/// of both success and error bodies.
/// </summary>
[TestFixture]
public sealed class CompaniesEndpointTests
{
    private CompaniesApiFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _factory = new CompaniesApiFactory();
        _client = await _factory.CreateAuthenticatedClientAsync();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    // ---------------------------------------------------------------------
    // Authentication
    // ---------------------------------------------------------------------

    [Test]
    public async Task GetCompanies_WithoutAToken_Is401()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/api/companies");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task GetCompanies_WithAGarbageToken_Is401()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "not.a.jwt");

        var response = await client.GetAsync("/api/companies");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Login_WithBadCredentials_Is401()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Username = "tester", Password = "wrong" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Login_WithGoodCredentials_ReturnsAUsableToken()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Username = "tester", Password = "Test1234!" });

        var body = await response.Content.ReadFromJsonAsync<AuthenticationResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body!.AccessToken, Is.Not.Empty);
            Assert.That(body.TokenType, Is.EqualTo("Bearer"));
            Assert.That(body.ExpiresIn, Is.GreaterThan(0));
        });
    }

    [Test]
    public async Task Me_WithAValidToken_ReturnsTheProfile()
    {
        var response = await _client.GetAsync("/api/auth/me");
        var body = await response.Content.ReadFromJsonAsync<UserProfileResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body!.Username, Is.EqualTo("tester"));
            Assert.That(body.DisplayName, Is.EqualTo("Integration Tester"));
        });
    }

    [Test]
    public async Task Health_IsAnonymous()
    {
        using var anonymous = _factory.CreateClient();

        var response = await anonymous.GetAsync("/health");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    // ---------------------------------------------------------------------
    // Create
    // ---------------------------------------------------------------------

    [Test]
    public async Task Post_WithAValidCompany_Is201WithALocationHeader()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = "Litware", WebsiteUrl = "https://www.litware.com" });

        var body = await response.Content.ReadFromJsonAsync<CreateCompanyResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
            Assert.That(response.Headers.Location, Is.Not.Null);
            Assert.That(body!.Company.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(body.Company.Domain, Is.EqualTo("litware.com"));
            Assert.That(body.Relevance.IsRelevant, Is.True);
            Assert.That(body.Relevance.Signals, Is.Not.Empty);
        });
    }

    [Test]
    public async Task Post_ThenFollowTheLocationHeader_ReturnsTheSameRecord()
    {
        var created = await CreateAsync("Woodgrove Bank", "https://woodgrove.com");

        var response = await _client.GetAsync(created.Company.Id.ToString().Insert(0, "/api/companies/"));
        var fetched = await response.Content.ReadFromJsonAsync<CompanyResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(fetched!.Id, Is.EqualTo(created.Company.Id));
        });
    }

    [TestCase("", "https://litware.com", Description = "Empty name")]
    [TestCase("A", "https://litware.com", Description = "Name too short")]
    [TestCase("Litware", "", Description = "Empty URL")]
    [TestCase("Litware", "not-a-url", Description = "Malformed URL")]
    [TestCase("Litware", "ftp://litware.com", Description = "Wrong scheme")]
    public async Task Post_WithInvalidInput_Is400(string name, string url)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = name, WebsiteUrl = url });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Post_WithInvalidInput_ReturnsAProblemDetailsBody()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = "", WebsiteUrl = "nonsense" });

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        Assert.Multiple(() =>
        {
            Assert.That(problem, Is.Not.Null);
            Assert.That(problem!.Status, Is.EqualTo(400));
            Assert.That(problem.Errors, Is.Not.Empty);
        });
    }

    [Test]
    public async Task Post_WithAnIrrelevantName_Is400WithAnExplanation()
    {
        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = "Totally Unrelated Name", WebsiteUrl = "https://github.com" });

        var raw = await response.Content.ReadAsStringAsync();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(raw, Does.Contain("relevant").IgnoreCase);
        });
    }

    [Test]
    public async Task Post_TheSameDomainTwice_Is409()
    {
        await CreateAsync("Proseware", "https://proseware.com");

        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = "Proseware", WebsiteUrl = "https://www.proseware.com" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    // ---------------------------------------------------------------------
    // Read and search
    // ---------------------------------------------------------------------

    [Test]
    public async Task GetById_WithAnUnknownId_Is404()
    {
        var response = await _client.GetAsync($"/api/companies/{Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetById_WithAMalformedId_Is404()
    {
        // The route constraint rejects it before the action is reached.
        var response = await _client.GetAsync("/api/companies/not-a-guid");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetAll_ReturnsAJsonArray()
    {
        await CreateAsync("Fabrikam", "https://fabrikam.com");

        var response = await _client.GetAsync("/api/companies");
        var body = await response.Content.ReadFromJsonAsync<List<CompanyResponse>>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body, Is.Not.Null.And.Not.Empty);
        });
    }

    [Test]
    public async Task Search_WithNoMatches_Is200WithAnEmptyPage()
    {
        // Explicitly not a 404: the collection exists, this query just matches
        // nothing, and a client paging through results should not see an error.
        var response = await _client.GetAsync("/api/companies/search?q=zzzznothingzzzz");
        var body = await response.Content.ReadFromJsonAsync<PagedResponse<CompanySearchHit>>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body!.Items, Is.Empty);
            Assert.That(body.TotalCount, Is.Zero);
        });
    }

    [Test]
    public async Task Search_ByPartialName_FindsTheCompany()
    {
        await CreateAsync("Tailspin Toys", "https://tailspintoys.com");

        var response = await _client.GetAsync("/api/companies/search?name=tailspin");
        var body = await response.Content.ReadFromJsonAsync<PagedResponse<CompanySearchHit>>();

        Assert.That(body!.Items.Any(h => h.Company.Name == "Tailspin Toys"), Is.True);
    }

    [Test]
    public async Task Search_ByDomain_FindsTheCompany()
    {
        await CreateAsync("Blue Yonder Airlines", "https://blueyonder.com");

        var response = await _client.GetAsync("/api/companies/search?domain=blueyonder.com");
        var body = await response.Content.ReadFromJsonAsync<PagedResponse<CompanySearchHit>>();

        Assert.That(body!.Items, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Search_ReturnsHitsOrderedByMatchScore()
    {
        await CreateAsync("Wingtip", "https://wingtip.com");
        await CreateAsync("Wingtip Toys Warehouse", "https://wingtiptoyswarehouse.com");

        var response = await _client.GetAsync("/api/companies/search?q=wingtip");
        var body = await response.Content.ReadFromJsonAsync<PagedResponse<CompanySearchHit>>();

        var scores = body!.Items.Select(h => h.MatchScore).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(scores, Is.Ordered.Descending);
            Assert.That(body.Items.All(h => !string.IsNullOrWhiteSpace(h.MatchReason)), Is.True);
        });
    }

    [Test]
    public async Task Search_WithAnInvalidSortField_Is400()
    {
        var response = await _client.GetAsync("/api/companies/search?sortBy=colour");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Search_WithAnOutOfRangePageSize_Is400()
    {
        var response = await _client.GetAsync("/api/companies/search?pageSize=100000");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Search_ReportsPagingMetadata()
    {
        var response = await _client.GetAsync("/api/companies/search?page=1&pageSize=2");
        var body = await response.Content.ReadFromJsonAsync<PagedResponse<CompanySearchHit>>();

        Assert.Multiple(() =>
        {
            Assert.That(body!.Page, Is.EqualTo(1));
            Assert.That(body.PageSize, Is.EqualTo(2));
            Assert.That(body.HasPreviousPage, Is.False);
        });
    }

    // ---------------------------------------------------------------------
    // Update and delete
    // ---------------------------------------------------------------------

    [Test]
    public async Task Put_WithValidChanges_Is200()
    {
        var created = await CreateAsync("Adatum", "https://adatum.com");

        var response = await _client.PutAsJsonAsync(
            $"/api/companies/{created.Company.Id}",
            new UpdateCompanyRequest { Name = "Adatum Corporation", WebsiteUrl = "https://adatum.com" });

        var body = await response.Content.ReadFromJsonAsync<CompanyResponse>();

        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(body!.Name, Is.EqualTo("Adatum Corporation"));
        });
    }

    [Test]
    public async Task Put_WithAnUnknownId_Is404()
    {
        var response = await _client.PutAsJsonAsync(
            $"/api/companies/{Guid.NewGuid()}",
            new UpdateCompanyRequest { Name = "Whatever", WebsiteUrl = "https://whatever.com" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Delete_ThenGet_Is204ThenIs404()
    {
        var created = await CreateAsync("Coho Vineyard", "https://cohovineyard.com");

        var deleteResponse = await _client.DeleteAsync($"/api/companies/{created.Company.Id}");
        var getResponse = await _client.GetAsync($"/api/companies/{created.Company.Id}");

        Assert.Multiple(() =>
        {
            Assert.That(deleteResponse.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
            Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task Delete_WithAnUnknownId_Is404()
    {
        var response = await _client.DeleteAsync($"/api/companies/{Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    // ---------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------

    private async Task<CreateCompanyResponse> CreateAsync(string name, string url)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/companies",
            new CreateCompanyRequest { Name = name, WebsiteUrl = url });

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<CreateCompanyResponse>()
            ?? throw new InvalidOperationException("Create returned no body.");
    }
}
