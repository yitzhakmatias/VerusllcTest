using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Microsoft.Extensions.Options;
using Verus.Companies.Infrastructure.Security;

namespace Verus.Companies.Api.DependencyInjection;

/// <summary>Web-host concerns: authentication, CORS, model binding and OpenAPI.</summary>
public static class ApiServiceCollectionExtensions
{
    public const string FrontendCorsPolicy = "frontend";

    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // Resolve JwtOptions when the authentication handler is created instead of
        // taking an early configuration snapshot. This keeps token issuance and
        // validation on the same settings when a host adds late configuration
        // sources (for example WebApplicationFactory or environment variables).
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((options, configuredJwt) =>
            {
                var jwt = configuredJwt.Value;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    // Every one of these is switched on deliberately. Leaving issuer
                    // or audience validation off would accept a correctly signed
                    // token minted for a different application.
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),

                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(jwt.ClockSkewSeconds),

                    RoleClaimType = System.Security.Claims.ClaimTypes.Role
                };

                options.Events = new JwtBearerEvents
                {
                    OnAuthenticationFailed = context =>
                    {
                        // Lets the client distinguish "log in again" from "you are
                        // not allowed", instead of guessing from a bare 401.
                        if (context.Exception is SecurityTokenExpiredException)
                        {
                            context.Response.Headers.Append("x-token-expired", "true");
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        services.AddAuthorization();

        return services;
    }

    /// <summary>
    /// CORS for the Angular dev server. Origins come from configuration rather than
    /// being hardcoded, and <c>AllowAnyOrigin</c> is never used because the client
    /// sends an Authorization header.
    /// </summary>
    public static IServiceCollection AddFrontendCors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var origins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? ["http://localhost:4200"];

        services.AddCors(options =>
        {
            options.AddPolicy(FrontendCorsPolicy, policy => policy
                .WithOrigins(origins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .WithExposedHeaders("x-token-expired"));
        });

        return services;
    }

    /// <summary>
    /// Routes model-binding failures through the same ProblemDetails shape the
    /// application layer produces, so the client parses one error format.
    /// </summary>
    public static IServiceCollection AddApiBehaviour(this IServiceCollection services)
    {
        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
            {
                var problem = new ValidationProblemDetails(context.ModelState)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Detail = "One or more fields failed validation.",
                    Instance = context.HttpContext.Request.Path
                };

                return new BadRequestObjectResult(problem)
                {
                    ContentTypes = { "application/problem+json" }
                };
            };
        });

        return services;
    }

    /// <summary>Swagger with a bearer-token input, so the API can be exercised from the UI.</summary>
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Verus Companies API",
                Version = "v1",
                Description =
                    "Company submission, retrieval and relevance-ordered search. " +
                    "All company endpoints require a bearer token from POST /api/auth/login."
            });

            var scheme = new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Paste the accessToken returned by /api/auth/login."
            };

            options.AddSecurityDefinition("Bearer", scheme);
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document, externalResource: null)] = []
            });

            var xmlPath = Path.Combine(
                AppContext.BaseDirectory,
                $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml");

            if (File.Exists(xmlPath))
            {
                options.IncludeXmlComments(xmlPath);
            }
        });

        return services;
    }
}
