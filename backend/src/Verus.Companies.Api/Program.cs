using Verus.Companies.Api.DependencyInjection;
using Verus.Companies.Api.Middleware;
using Verus.Companies.Application.DependencyInjection;
using Verus.Companies.Infrastructure.DependencyInjection;
using Verus.Companies.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Composition root.
//
// Each layer contributes its own registrations. Read top to bottom this is the
// whole dependency graph of the application: the API knows about Application and
// Infrastructure, Infrastructure knows about Application and Domain, and Domain
// knows about nobody.
// ---------------------------------------------------------------------------

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddApiBehaviour();
builder.Services.AddProblemDetails();
builder.Services.AddJwtAuthentication();
builder.Services.AddFrontendCors(builder.Configuration);
builder.Services.AddApiDocumentation();
builder.Services.AddHealthChecks();

builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields =
        Microsoft.AspNetCore.HttpLogging.HttpLoggingFields.RequestMethod |
        Microsoft.AspNetCore.HttpLogging.HttpLoggingFields.RequestPath |
        Microsoft.AspNetCore.HttpLogging.HttpLoggingFields.ResponseStatusCode |
        Microsoft.AspNetCore.HttpLogging.HttpLoggingFields.Duration;
});

var app = builder.Build();

// ---------------------------------------------------------------------------
// Pipeline. Order matters: exception handling wraps everything, CORS runs before
// authentication so a rejected preflight still carries the right headers, and
// authentication precedes authorization.
// ---------------------------------------------------------------------------

app.UseExceptionHandling();

if (app.Environment.IsDevelopment())
{
    app.UseHttpLogging();
}

// Swagger is normally development-only. It is enabled by default here because the
// exercise asks for the endpoints to be exercisable directly, and a reviewer may
// not run in the Development environment. Set "Swagger:Enabled": false to turn it
// off for a real deployment.
// app.Configuration rather than builder.Configuration: the builder's
// ConfigurationManager should not be read once Build() has been called.
if (app.Configuration.GetValue("Swagger:Enabled", defaultValue: true))
{
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "Verus Companies API v1");
        options.DocumentTitle = "Verus Companies API";

        // Serves the UI at the application root so http://localhost:5000 lands
        // straight on the endpoint explorer.
        options.RoutePrefix = "swagger";
    });

    // Bare root redirects to the explorer rather than returning 404.
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
}

app.UseCors(ApiServiceCollectionExtensions.FrontendCorsPolicy);

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

// Bring the store up before serving traffic: applies migrations on a relational
// provider, materialises the model on the in-memory one, and seeds sample rows.
using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
    await initializer.InitializeAsync();
}

app.Run();

/// <summary>
/// Exposed so the integration test project can drive the real pipeline through
/// WebApplicationFactory rather than testing a re-assembled approximation of it.
/// </summary>
public partial class Program;
