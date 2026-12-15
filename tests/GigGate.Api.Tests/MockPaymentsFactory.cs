using GigGate.MockPayments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace GigGate.Api.Tests;

/// <summary>Hosts the real mock payment provider in memory, configured to misbehave on purpose.</summary>
public sealed class MockPaymentsFactory : WebApplicationFactory<MockAssemblyMarker>
{
    private readonly Func<HttpMessageHandler> _apiHandler;

    /// <param name="apiHandler">How the provider reaches the API's webhook endpoint (in memory, no network).</param>
    public MockPaymentsFactory(Func<HttpMessageHandler> apiHandler, int duplicates, bool outOfOrder)
    {
        _apiHandler = apiHandler;
        Environment.SetEnvironmentVariable("Webhook__Secret", Seed.WebhookSecretValue);
        Environment.SetEnvironmentVariable("Webhook__Url", "http://api.test/api/v1/webhooks/payments");
        Environment.SetEnvironmentVariable("Mock__DefaultDelayMs", "0");
        Environment.SetEnvironmentVariable("Mock__DefaultDuplicates", duplicates.ToString());
        Environment.SetEnvironmentVariable("Mock__DefaultOutOfOrder", outOfOrder ? "true" : "false");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services =>
            services.AddHttpClient("webhook").ConfigurePrimaryHttpMessageHandler(_apiHandler));
}
