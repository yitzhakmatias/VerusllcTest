using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Verus.Companies.Api.Contracts;
using Verus.Companies.Application.Dtos;
using Verus.Companies.Application.Ports;
using Verus.Companies.Infrastructure.Security;

namespace Verus.Companies.Api.Controllers;

/// <summary>
/// Issues the access token the Angular client attaches to every company request.
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthenticationService _authentication;

    public AuthController(IAuthenticationService authentication)
    {
        _authentication = authentication;
    }

    /// <summary>Exchanges credentials for a bearer token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(AuthenticationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthenticationResponse>> LoginAsync(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _authentication.LoginAsync(request, cancellationToken);

        return result.IsFailure
            ? result.ToProblem(this)
            : Ok(result.Value);
    }

    /// <summary>
    /// Returns the caller's own profile from the validated token. The client uses
    /// this to confirm a stored token is still good before restoring a session.
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public ActionResult<UserProfileResponse> GetCurrentUser()
    {
        // "unique_name" is mapped onto ClaimTypes.Name by the inbound claim mapper.
        var username = User.FindFirstValue(ClaimTypes.Name)
            ?? User.Identity?.Name
            ?? "unknown";

        var displayName = User.FindFirstValue(JwtAccessTokenIssuer.DisplayNameClaimType) ?? username;

        var roles = User.FindAll(ClaimTypes.Role)
            .Select(static c => c.Value)
            .ToList();

        return Ok(new UserProfileResponse
        {
            Username = username,
            DisplayName = displayName,
            Roles = roles
        });
    }
}
