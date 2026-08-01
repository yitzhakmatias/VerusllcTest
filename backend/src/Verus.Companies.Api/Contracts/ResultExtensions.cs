using Microsoft.AspNetCore.Mvc;
using Verus.Companies.Application.Common;

namespace Verus.Companies.Api.Contracts;

/// <summary>
/// The single translation point between application results and HTTP.
///
/// Centralising it here is what keeps controllers free of status-code branching and
/// guarantees the specification's rules — 400 for invalid input, 404 for a missing
/// resource, 200/201 for success — are applied identically on every endpoint.
/// </summary>
public static class ResultExtensions
{
    /// <summary>Maps a failed result onto the matching problem response.</summary>
    public static ActionResult ToProblem(this Result result, ControllerBase controller)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess)
        {
            throw new InvalidOperationException("ToProblem was called on a successful result.");
        }

        var statusCode = result.PrimaryErrorType switch
        {
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest
        };

        var title = result.PrimaryErrorType switch
        {
            ErrorType.NotFound => "Resource not found",
            ErrorType.Conflict => "Conflict",
            ErrorType.Unauthorized => "Authentication failed",
            _ => "Validation failed"
        };

        // Several field errors are reported as a ValidationProblemDetails so the
        // client can highlight each offending input rather than showing one blob.
        if (result.Errors.Count > 1 || result.Errors.Any(static e => e.Property is not null))
        {
            var problem = new ValidationProblemDetails
            {
                Status = statusCode,
                Title = title,
                Detail = string.Join(" ", result.Errors.Select(static e => e.Message)),
                Instance = controller.HttpContext.Request.Path
            };

            foreach (var group in result.Errors.GroupBy(static e => e.Property ?? "request"))
            {
                problem.Errors[group.Key] = group.Select(static e => e.Message).ToArray();
            }

            return controller.StatusCode(statusCode, problem);
        }

        var single = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = result.Errors.Count > 0 ? result.Errors[0].Message : title,
            Instance = controller.HttpContext.Request.Path
        };

        return controller.StatusCode(statusCode, single);
    }
}
