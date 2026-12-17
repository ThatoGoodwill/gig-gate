using System.Net;
using System.Net.Mail;
using GigGate.Api.Domain;
using GigGate.Api.Infrastructure;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;

namespace GigGate.Api.Application;

public enum TicketEmailOutcome
{
    Sent,
    NotFound,
    InvalidEmail,
    TicketNotSendable,
    NotConfigured,
    Failed
}

public sealed class CustomerTicketEmailService(
    GigGateDb db,
    TicketImageRenderer renderer,
    IConfiguration configuration,
    ILogger<CustomerTicketEmailService> logger)
{
    public async Task<TicketEmailOutcome> SendAsync(
        Guid customerId,
        Guid ticketId,
        string? recipientEmail,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(recipientEmail) ||
            recipientEmail.Length > 254 ||
            !MailAddress.TryCreate(recipientEmail.Trim(), out var address) ||
            !string.Equals(
                address.Address,
                recipientEmail.Trim(),
                StringComparison.OrdinalIgnoreCase))
        {
            return TicketEmailOutcome.InvalidEmail;
        }

        var ticket = await (
            from t in db.Tickets.AsNoTracking()
            join e in db.Events.AsNoTracking() on t.EventId equals e.Id
            join tier in db.TicketTiers.AsNoTracking() on t.TierId equals tier.Id
            join reservation in db.Reservations.AsNoTracking()
                on t.ReservationId equals reservation.Id
            where t.Id == ticketId && t.OwnerId == customerId
            select new
            {
                t.Id,
                t.EventId,
                t.Status,
                e.Name,
                e.Venue,
                e.CoverImageUrl,
                TierName = tier.Name,
                PriceCents = tier.PriceCents,
                OrderAmountCents = reservation.AmountCents
            }).SingleOrDefaultAsync(ct);

        if (ticket is null)
            return TicketEmailOutcome.NotFound;

        if (ticket.Status != TicketStatus.Issued)
            return TicketEmailOutcome.TicketNotSendable;

        var enabled = configuration.GetValue<bool>("Email:Enabled");
        var host = configuration["Email:Host"];
        var port = configuration.GetValue<int>("Email:Port");
        var username = configuration["Email:Username"];
        var password = configuration["Email:Password"];
        var from = configuration["Email:From"];

        if (!enabled ||
            string.IsNullOrWhiteSpace(host) ||
            port <= 0 ||
            string.IsNullOrWhiteSpace(username) ||
            string.IsNullOrWhiteSpace(password) ||
            !MailAddress.TryCreate(from, out var senderAddress))
        {
            return TicketEmailOutcome.NotConfigured;
        }

        try
        {
            var ticketPng = renderer.Render(new TicketImageData(
                ticket.Id,
                ticket.EventId,
                ticket.Name,
                ticket.Venue,
                ticket.TierName,
                ticket.PriceCents,
                ticket.OrderAmountCents,
                ticket.Status,
                ticket.CoverImageUrl));

            var safeEvent = WebUtility.HtmlEncode(ticket.Name);
            var reference =
                $"GG-{ticket.Id.ToString("N")[..12].ToUpperInvariant()}";

            var message = new MimeMessage();
            message.From.Add(
                new MailboxAddress("GigGate Tickets", senderAddress.Address));
            message.To.Add(
                new MailboxAddress(string.Empty, address.Address));
            message.Subject = $"Your GigGate ticket – {ticket.Name}";

            var body = new BodyBuilder
            {
                TextBody = $"""
                    Your GigGate ticket for {ticket.Name} is attached as a PNG image.

                    Ticket reference: {reference}

                    Present the signed QR code on the ticket image to authorised
                    door staff at the event.

                    This ticket is for one admission. Do not share its QR code publicly.
                    """,

                HtmlBody = $"""
                    <!doctype html>
                    <html>
                    <body style="margin:0;padding:28px;background:#081426;color:#eaf2ff;font-family:Arial,sans-serif">
                      <div style="max-width:540px;margin:auto;padding:26px;background:#101f35;border:1px solid #315781;border-radius:16px">
                        <h1 style="margin-top:0;color:#ffffff">Your GigGate ticket</h1>
                        <h2 style="color:#75baff">{safeEvent}</h2>
                        <p>Your complete ticket is attached to this email as a PNG image.</p>
                        <p><strong>Ticket reference:</strong> {reference}</p>
                        <p>Present the signed QR code on the attached ticket to authorised door staff.</p>
                        <p style="color:#a9c5e8;font-size:13px">
                          This ticket is for one admission. Do not share its QR code publicly.
                        </p>
                      </div>
                    </body>
                    </html>
                    """
            };

            var filename =
                $"GigGate-ticket-{ticket.Id.ToString("N")[..12].ToUpperInvariant()}.png";

            body.Attachments.Add(
                filename,
                ticketPng,
                ContentType.Parse("image/png"));

            message.Body = body.ToMessageBody();

            using var client = new MailKit.Net.Smtp.SmtpClient();

            await client.ConnectAsync(
                host,
                port,
                SecureSocketOptions.StartTls,
                ct);

            await client.AuthenticateAsync(username, password, ct);
            await client.SendAsync(new MailKit.SendRequest(message), ct);
            await client.DisconnectAsync(true, ct);

            return TicketEmailOutcome.Sent;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "GigGate ticket email delivery failed.");
            return TicketEmailOutcome.Failed;
        }
    }
}
