using GigGate.Api.Application;

namespace GigGate.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/v1/auth");

        group.MapPost("/register", async (RegisterRequest req, AuthService auth, HttpContext http, CancellationToken ct) =>
        {
            var result = await auth.RegisterAsync(req, ct);
            return result.Ok ? Results.Created("/api/v1/me/events", result.Value) : ApiResults.Fail(http, result.Kind, result.Message);
        });

        group.MapPost("/login", async (LoginRequest req, AuthService auth, HttpContext http, CancellationToken ct) =>
        {
            var result = await auth.LoginAsync(req, ct);
            return result.Ok ? Results.Ok(result.Value) : ApiResults.Fail(http, result.Kind, result.Message);
        });
    }
}
