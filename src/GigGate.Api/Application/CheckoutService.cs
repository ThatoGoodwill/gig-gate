using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public sealed record CheckoutSession(string ProviderReference, string Status);

/// <summary>Starts payment only for the authenticated customer's active, unexpired reservation.</summary>
public sealed class CheckoutService(GigGateDb db, IHttpClientFactory clients)
{
    public async Task<Result<CheckoutSession>> StartAsync(
        Guid reservationId, Guid customerId, DateTimeOffset now, CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == reservationId && r.CustomerId == customerId, ct);

        if (reservation is null)
            return Result<CheckoutSession>.Fail(FailureKind.NotFound, "Reservation not found.");

        if (reservation.Status != ReservationStatus.Active || reservation.ExpiresAt <= now)
            return Result<CheckoutSession>.Fail(FailureKind.Conflict, "This reservation is no longer active. Create a new reservation.");

        if (await db.Payments.AnyAsync(p => p.ReservationId == reservationId && p.Status == PaymentStatus.Accepted, ct))
            return Result<CheckoutSession>.Fail(FailureKind.Conflict, "This reservation has already been paid.");

        // Reservation id is the provider idempotency key: retries cannot create a second payment.
        var client = clients.CreateClient("payments");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new
            {
                reservationId = reservation.Id,
                amountCents = reservation.AmountCents,
            }),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", reservation.Id.ToString("N"));

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, ct);
        }
        catch (HttpRequestException)
        {
            return Result<CheckoutSession>.Fail(FailureKind.Conflict, "The payment service is temporarily unavailable. Please retry.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return Result<CheckoutSession>.Fail(FailureKind.Conflict, "The payment service could not start checkout.");

            try
            {
                using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                var root = body.RootElement;
                var reference = root.GetProperty("providerReference").GetString();
                var status = root.GetProperty("status").GetString();
                if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(status))
                    return Result<CheckoutSession>.Fail(FailureKind.Conflict, "The payment service returned an invalid response.");

                return Result<CheckoutSession>.Success(new CheckoutSession(reference, status));
            }
            catch (JsonException)
            {
                return Result<CheckoutSession>.Fail(FailureKind.Conflict, "The payment service returned an invalid response.");
            }
        }
    }
}
