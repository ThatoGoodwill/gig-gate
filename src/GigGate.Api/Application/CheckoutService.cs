using System.Net.Http.Json;
using System.Text.Json;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Application;

public sealed record CheckoutSession(string ProviderReference, string Status);

public sealed record PaymentProgress(string Status);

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

    /// <summary>
    /// Reads provider status for the reservation owner.
    /// Provider success is only confirmed after the signed webhook
    /// has committed the payment and issued the reservation's tickets.
    /// </summary>
    public async Task<Result<PaymentProgress>> GetStatusAsync(
        Guid reservationId,
        string providerReference,
        Guid customerId,
        CancellationToken ct = default)
    {
        var reservation = await db.Reservations.AsNoTracking()
            .SingleOrDefaultAsync(
                r => r.Id == reservationId && r.CustomerId == customerId, ct);

        if (reservation is null)
            return Result<PaymentProgress>.Fail(
                FailureKind.NotFound, "Reservation not found.");

        if (string.IsNullOrWhiteSpace(providerReference) ||
            providerReference.Length > 200)
            return Result<PaymentProgress>.Fail(
                FailureKind.Validation, "Invalid payment reference.");

        var client = clients.CreateClient("payments");

        HttpResponseMessage response;
        try
        {
            response = await client.GetAsync(
                $"/payments/{Uri.EscapeDataString(providerReference)}", ct);
        }
        catch (HttpRequestException)
        {
            return Result<PaymentProgress>.Fail(
                FailureKind.Conflict,
                "Payment status is temporarily unavailable.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Result<PaymentProgress>.Fail(
                FailureKind.Conflict,
                "Payment status request timed out.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
                return Result<PaymentProgress>.Fail(
                    FailureKind.Conflict,
                    "Payment status could not be retrieved.");

            try
            {
                using var document = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(ct),
                    cancellationToken: ct);

                var root = document.RootElement;

                var reference =
                    root.GetProperty("providerReference").GetString();

                var providerReservationId =
                    root.GetProperty("reservationId").GetGuid();

                var amount =
                    root.GetProperty("amountCents").GetInt64();

                var providerStatus =
                    root.GetProperty("status").GetString();

                // Never trust a provider record that does not match
                // this customer's reservation and expected amount.
                if (reference != providerReference ||
                    providerReservationId != reservation.Id ||
                    amount != reservation.AmountCents)
                {
                    return Result<PaymentProgress>.Fail(
                        FailureKind.Conflict,
                        "Payment details could not be verified.");
                }

                if (providerStatus == "pending")
                    return Result<PaymentProgress>.Success(
                        new PaymentProgress("pending"));

                if (providerStatus == "failed")
                    return Result<PaymentProgress>.Success(
                        new PaymentProgress("failed"));

                if (providerStatus != "succeeded")
                    return Result<PaymentProgress>.Fail(
                        FailureKind.Conflict,
                        "Unknown payment status.");

                // The provider's response alone is NOT proof of payment.
                var accepted = await db.Payments.AnyAsync(
                    p => p.ReservationId == reservationId &&
                         p.ProviderReference == providerReference &&
                         p.Status == PaymentStatus.Accepted, ct);

                if (accepted)
                {
                    var issuedCount = await db.Tickets.CountAsync(
                        t => t.ReservationId == reservationId &&
                             t.Status != TicketStatus.Refunded, ct);

                    if (issuedCount >= reservation.Quantity)
                        return Result<PaymentProgress>.Success(
                            new PaymentProgress("confirmed"));
                }

                var refunded = await db.Payments.AnyAsync(
                    p => p.ReservationId == reservationId &&
                         p.ProviderReference == providerReference &&
                         p.Status == PaymentStatus.Refunded, ct);

                if (refunded)
                    return Result<PaymentProgress>.Success(
                        new PaymentProgress("refunded"));

                // Wait for the verified webhook to finish processing.
                return Result<PaymentProgress>.Success(
                    new PaymentProgress("pending"));
            }
            catch (JsonException)
            {
                return Result<PaymentProgress>.Fail(
                    FailureKind.Conflict,
                    "Invalid payment provider response.");
            }
            catch (KeyNotFoundException)
            {
                return Result<PaymentProgress>.Fail(
                    FailureKind.Conflict,
                    "Incomplete payment provider response.");
            }
            catch (InvalidOperationException)
            {
                return Result<PaymentProgress>.Fail(
                    FailureKind.Conflict,
                    "Invalid payment provider response.");
            }
            catch (FormatException)
            {
                return Result<PaymentProgress>.Fail(
                    FailureKind.Conflict,
                    "Invalid payment provider response.");
            }
        }
    }

}
