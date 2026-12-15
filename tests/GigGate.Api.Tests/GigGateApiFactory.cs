using GigGate.Api.Application;
using GigGate.Api.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace GigGate.Api.Tests;

/// <summary>Runs the real API in-process against the Testcontainers database, with the same pipeline as production.</summary>
public sealed class GigGateApiFactory : WebApplicationFactory<ApiAssemblyMarker>
{
    public const string JwtSecret = "test-only-jwt-secret-at-least-32-bytes-long!";

    private readonly Func<HttpMessageHandler>? _paymentsHandler;

    /// <summary>The API's notion of "now". Equal to real time until a test moves it forward.</summary>
    public AdjustableClock Clock { get; } = new();

    /// <param name="paymentsHandler">When given, the API's calls to the payment provider go through it (for in-memory end-to-end tests).</param>
    public GigGateApiFactory(string connectionString, Func<HttpMessageHandler>? paymentsHandler = null)
    {
        _paymentsHandler = paymentsHandler;

        // Program.cs reads its settings while the host is being built, before any test hook runs,
        // so environment variables are the dependable way to supply them.
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", connectionString);
        Environment.SetEnvironmentVariable("GigGate__WebhookSecret", Seed.WebhookSecretValue);
        Environment.SetEnvironmentVariable("GigGate__QrSecret", Seed.QrSecretValue);
        Environment.SetEnvironmentVariable("Jwt__Secret", JwtSecret);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
        {
            // The expiry sweeper has its own tests; here it would only add timing noise.
            // Remove just that one: the web server itself is also a hosted service and must stay.
            var sweeper = services.SingleOrDefault(d =>
                d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(ExpiryWorker));
            if (sweeper is not null) services.Remove(sweeper);

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            if (_paymentsHandler is not null)
                services.AddHttpClient("payments").ConfigurePrimaryHttpMessageHandler(_paymentsHandler);
        });
}
