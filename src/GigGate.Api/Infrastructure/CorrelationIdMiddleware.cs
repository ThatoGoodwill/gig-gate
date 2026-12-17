namespace GigGate.Api.Infrastructure;

/// <summary>
/// Gives every request a correlation id: the caller's own (if it looks safe) or a new one.
/// It is echoed in the response header, attached to every log line, and put into every problem+json body,
/// so a user can quote one value and support can find the whole story.
/// </summary>
public sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> log)
{
    public const string HeaderName = "X-Correlation-Id";
    public const string ItemKey = "correlationId";

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers[HeaderName].FirstOrDefault();
        if (!IsSafe(id)) id = Guid.NewGuid().ToString("N");

        context.Items[ItemKey] = id;
        context.Response.Headers[HeaderName] = id;

        using (log.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id! }))
        {
            await next(context);
        }
    }

    // Anything the caller sends ends up in logs and responses, so only plain, short values are accepted.
    private static bool IsSafe(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
