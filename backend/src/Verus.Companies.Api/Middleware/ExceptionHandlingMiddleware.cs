using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Verus.Companies.Domain.Exceptions;

namespace Verus.Companies.Api.Middleware;

/// <summary>
/// Converts anything that escapes a controller into an RFC 7807 ProblemDetails
/// response. Two reasons this exists rather than try/catch in each action:
/// error shape stays identical across every endpoint, and an unexpected exception
/// can never leak a stack trace to the caller.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context).ConfigureAwait(false);
        }
        catch (DomainValidationException ex)
        {
            // A domain invariant was violated on a path that did not go through the
            // Result-returning validator. Still the caller's fault, so 400.
            _logger.LogWarning(ex, "Domain validation failed: {Message}", ex.Message);

            await WriteProblemAsync(
                context,
                StatusCodes.Status400BadRequest,
                "Validation failed",
                ex.Message,
                ex.PropertyName).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client went away. Not an error worth logging at warning level.
            _logger.LogDebug("Request {Path} was cancelled by the client.", context.Request.Path);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unhandled exception processing {Method} {Path}",
                context.Request.Method,
                context.Request.Path);

            await WriteProblemAsync(
                context,
                StatusCodes.Status500InternalServerError,
                "An unexpected error occurred",
                _environment.IsDevelopment()
                    ? ex.ToString()
                    : "An unexpected error occurred while processing the request.",
                property: null).ConfigureAwait(false);
        }
    }

    private static async Task WriteProblemAsync(
        HttpContext context,
        int statusCode,
        string title,
        string detail,
        string? property)
    {
        // If the response has already begun, headers are locked and rewriting the
        // body would corrupt the stream. Bail out rather than throw a second time.
        if (context.Response.HasStarted)
        {
            return;
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = context.Request.Path
        };

        // Correlates the client-visible response with the server log entry.
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;

        if (!string.IsNullOrWhiteSpace(property))
        {
            problem.Extensions["property"] = property;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        await context.Response.WriteAsJsonAsync(problem).ConfigureAwait(false);
    }
}

/// <summary>Registration helper, so Program.cs reads as a pipeline description.</summary>
public static class ExceptionHandlingMiddlewareExtensions
{
    public static IApplicationBuilder UseExceptionHandling(this IApplicationBuilder app) =>
        app.UseMiddleware<ExceptionHandlingMiddleware>();
}
