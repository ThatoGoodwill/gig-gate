using GigGate.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace GigGate.Api.Infrastructure;

public sealed class GigGateDb(DbContextOptions<GigGateDb> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();
    public DbSet<TicketTier> TicketTiers => Set<TicketTier>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();
    public DbSet<Ticket> Tickets => Set<Ticket>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Event>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            // Last line of defence: the database itself refuses an oversold event.
            e.ToTable(t => t.HasCheckConstraint("ck_events_capacity", "\"Sold\" + \"Held\" <= \"Capacity\" AND \"Sold\" >= 0 AND \"Held\" >= 0"));
        });

        b.Entity<TicketTier>(t =>
        {
            t.HasKey(x => x.Id);
            t.HasIndex(x => x.EventId);
            t.ToTable(x => x.HasCheckConstraint("ck_tiers_allocation", "\"Sold\" + \"Held\" <= \"Allocation\" AND \"Sold\" >= 0 AND \"Held\" >= 0"));
        });

        b.Entity<Reservation>(r =>
        {
            r.HasKey(x => x.Id);
            r.HasIndex(x => new { x.Status, x.ExpiresAt }); // expiry worker scan
        });

        b.Entity<WebhookEvent>(w =>
        {
            w.HasKey(x => x.Id);
            w.Property(x => x.Id).HasMaxLength(200);
        });

        b.Entity<Payment>(p =>
        {
            p.HasKey(x => x.Id);
            p.HasIndex(x => x.ProviderReference).IsUnique();
            // FR-036: the database allows at most one accepted payment per reservation.
            p.HasIndex(x => x.ReservationId).IsUnique().HasFilter("\"Status\" = 0");
        });

        b.Entity<Refund>(r => r.HasKey(x => x.Id));

        b.Entity<Ticket>(t =>
        {
            t.HasKey(x => x.Id);
            t.HasIndex(x => x.EventId);
            t.HasIndex(x => x.ReservationId);
        });
    }
}
