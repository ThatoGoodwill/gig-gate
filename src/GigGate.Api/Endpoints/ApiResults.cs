using System.Security.Claims;
using GigGate.Api.Application;
using GigGate.Api.Infrastructure;

namespace GigGate.Api.Endpoints;

/// <summary>Turns business results into HTTP. All errors are application/problem+json with a correlation id.</summary>
public static class ApiResults
{
    public static IResult Problem(HttpContext http, int status, string title, string? detail = null) =>
        Results.Problem(
            statusCode: status,
            title: title,
            detail: detail,
            extensions: new Dictionary<string, object?>
            {
                ["correlationId"] = http.Items[CorrelationIdMiddleware.ItemKey],
            });

    public static IResult Fail(HttpContext http, FailureKind kind, string? message) => kind switch
    {
        FailureKind.Validation => Problem(http, StatusCodes.Status400BadRequest, "Validation failed", message),
        FailureKind.Unauthorized => Problem(http, StatusCodes.Status401Unauthorized, "Authentication failed", message),
        FailureKind.Forbidden => Problem(http, StatusCodes.Status403Forbidden, "Forbidden", message),
        FailureKind.NotFound => Problem(http, StatusCodes.Status404NotFound, "Not found", message),
        FailureKind.Conflict => Problem(http, StatusCodes.Status409Conflict, "Conflict", message),
        _ => Problem(http, StatusCodes.Status500InternalServerError, "Unexpected error"),
    };

    /// <summary>The signed-in user's id. Endpoints that call this are behind RequireAuthorization, so it is always present.</summary>
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("Authenticated request without a valid 'sub' claim.");
}
