using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Application;
using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Tests;

[Collection("postgres")]
public sealed class CheckoutServiceTests(PostgresFixture pg) : IAsyncLifetime
{
    public Task InitializeAsync() => pg.ResetAsync();
    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Customer_checkout_sends_only_their_active_reservation_to_the_provider_in_cents()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var customerId = Guid.NewGuid();
        Guid reservationId;
        await using (var db = pg.CreateDb())
        {
            var reserved = await new ReservationService(db)
                .ReserveAsync(eventId, tierId, customerId, quantity: 2, Seed.Now);
            Assert.True(reserved.Ok);
            reservationId = reserved.ReservationId!.Value;

            var recorder = new PaymentRequestRecorder();
            var checkout = new CheckoutService(db, new RecordingHttpClientFactory(recorder));
            var result = await checkout.StartAsync(reservationId, customerId, Seed.Now.AddMinutes(1));

            Assert.True(result.Ok);
            Assert.Equal("pay_test_reference", result.Value!.ProviderReference);
            Assert.Equal("pending", result.Value.Status);
            Assert.Equal(reservationId.ToString("N"), recorder.IdempotencyKey);
            Assert.Equal(reservationId, recorder.ReservationId);
            Assert.Equal(Seed.PriceCents * 2, recorder.AmountCents);
        }
    }

    [Fact]
    public async Task Customer_cannot_start_checkout_for_another_users_reservation()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var ownerId = Guid.NewGuid();
        await using var db = pg.CreateDb();
        var reserved = await new ReservationService(db)
            .ReserveAsync(eventId, tierId, ownerId, 1, Seed.Now);
        var recorder = new PaymentRequestRecorder();

        var result = await new CheckoutService(db, new RecordingHttpClientFactory(recorder))
            .StartAsync(reserved.ReservationId!.Value, Guid.NewGuid(), Seed.Now.AddMinutes(1));

        Assert.False(result.Ok);
        Assert.Equal(FailureKind.NotFound, result.Kind);
        Assert.Equal(0, recorder.Calls);
    }

    [Fact]
    public async Task Expired_reservation_cannot_start_checkout()
    {
        var (eventId, tierId) = await Seed.EventAsync(pg, capacity: 10);
        var customerId = Guid.NewGuid();
        await using var db = pg.CreateDb();
        var reserved = await new ReservationService(db)
            .ReserveAsync(eventId, tierId, customerId, 1, Seed.Now);
        var recorder = new PaymentRequestRecorder();

        var result = await new CheckoutService(db, new RecordingHttpClientFactory(recorder))
            .StartAsync(reserved.ReservationId!.Value, customerId, Seed.Now.AddMinutes(11));

        Assert.False(result.Ok);
        Assert.Equal(FailureKind.Conflict, result.Kind);
        Assert.Equal(0, recorder.Calls);
    }
}

internal sealed class PaymentRequestRecorder
{
    public int Calls { get; set; }
    public string? IdempotencyKey { get; set; }
    public Guid ReservationId { get; set; }
    public long AmountCents { get; set; }
}

internal sealed class RecordingHttpClientFactory(PaymentRequestRecorder recorder) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) =>
        new(new RecordingPaymentHandler(recorder)) { BaseAddress = new Uri("http://mock-payments") };
}

internal sealed class RecordingPaymentHandler(PaymentRequestRecorder recorder) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        recorder.Calls++;
        recorder.IdempotencyKey = request.Headers.GetValues("Idempotency-Key").Single();
        using var json = await JsonDocument.ParseAsync(await request.Content!.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        recorder.ReservationId = json.RootElement.GetProperty("reservationId").GetGuid();
        recorder.AmountCents = json.RootElement.GetProperty("amountCents").GetInt64();

        return new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = JsonContent.Create(new { providerReference = "pay_test_reference", status = "pending" }),
        };
    }
}
