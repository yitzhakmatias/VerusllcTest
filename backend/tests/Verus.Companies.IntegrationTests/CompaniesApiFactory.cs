using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Verus.Companies.Application.Dtos;

namespace Verus.Companies.IntegrationTests;

/// <summary>
/// Boots the real application — real pipeline, real middleware, real DI graph —
/// with only the store name overridden so each fixture gets a clean database.
///
/// Testing through the actual host is the point: a re-assembled approximation
/// would not catch a broken filter order, a missing registration or an
/// authentication policy that never gets applied.
/// </summary>
public sealed class CompaniesApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"integration-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Persistence:Provider"] = "InMemory",
                ["Persistence:InMemoryDatabaseName"] = _databaseName,

                // Seed data would make count assertions depend on the seed list.
                ["Persistence:SeedSampleData"] = "false",

                ["Jwt:SigningKey"] = "integration-test-signing-key-that-is-long-enough-0123456789",
                ["Jwt:Issuer"] = "verus-companies-api",
                ["Jwt:Audience"] = "verus-companies-client",
                ["Jwt:AccessTokenMinutes"] = "60",

                ["Relevance:AllowLocalHosts"] = "false",

                ["DemoUsers:Users:0:Username"] = "tester",
                ["DemoUsers:Users:0:Password"] = "Test1234!",
                ["DemoUsers:Users:0:DisplayName"] = "Integration Tester",
                ["DemoUsers:Users:0:Roles:0"] = "user"
            });
        });
    }

    /// <summary>A client that has already logged in and carries a bearer token.</summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync()
    {
        var client = CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest { Username = "tester", Password = "Test1234!" });

        response.EnsureSuccessStatusCode();

        var auth = await response.Content.ReadFromJsonAsync<AuthenticationResponse>()
            ?? throw new InvalidOperationException("Login returned no body.");

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        return client;
    }
}
