using System.Text;
using GigGate.Api.Application;
using GigGate.MockPayments;

namespace GigGate.Api.Tests;

/// <summary>
/// The mock provider and the API each have their own signing code, as a real provider and its consumer would.
/// These tests fail if the two ever drift apart.
/// </summary>
public sealed class MockProviderCompatibilityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("""{"id":"evt_1","type":"payment.succeeded"}""");

    [Fact]
    public void The_api_accepts_a_signature_produced_by_the_mock_provider()
    {
        var header = MockSigner.Header(Seed.WebhookSecretValue, Now, Body);

        Assert.True(WebhookSignature.Verify(Seed.WebhookSecretValue, header, Body, Now));
    }

    [Fact]
    public void The_api_rejects_the_mock_providers_signature_made_with_a_different_secret()
    {
        var header = MockSigner.Header("some-other-secret", Now, Body);

        Assert.False(WebhookSignature.Verify(Seed.WebhookSecretValue, header, Body, Now));
    }

    [Fact]
    public void A_captured_signature_cannot_be_replayed_after_the_tolerance_window()
    {
        var header = MockSigner.Header(Seed.WebhookSecretValue, Now, Body);

        Assert.False(WebhookSignature.Verify(Seed.WebhookSecretValue, header, Body, Now.AddMinutes(6)));
    }

    [Fact]
    public void The_mock_plans_duplicate_safe_event_ids_and_a_stale_failure_when_out_of_order()
    {
        var request = new CreatePaymentRequest(Guid.NewGuid(), 15000);

        var normal = WebhookDispatcher.Plan("pay_x", request, outOfOrder: false);
        var misordered = WebhookDispatcher.Plan("pay_x", request, outOfOrder: true);
        var declined = WebhookDispatcher.Plan("pay_x", request with { Outcome = "decline" }, outOfOrder: false);

        Assert.Equal(new[] { "payment.succeeded" }, normal.Select(e => e.Type).ToArray());
        Assert.Equal(new[] { "payment.succeeded", "payment.failed" }, misordered.Select(e => e.Type).ToArray());
        Assert.Equal(new[] { "payment.failed" }, declined.Select(e => e.Type).ToArray());
        Assert.Equal(WebhookDispatcher.Plan("pay_x", request, false)[0].Id, normal[0].Id); // stable id => dedupable
    }
}
