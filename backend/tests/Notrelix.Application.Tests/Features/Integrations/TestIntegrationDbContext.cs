using Microsoft.EntityFrameworkCore;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.Integrations.Sync;
using Notrelix.Domain.Integrations.Webhooks;
using Notrelix.Domain.Integrations.Webhooks.Events;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>
/// Test-only Integrations context on EF InMemory, for the connection and secret-version rows that the OAuth
/// callback reads and writes, plus the calendar bindings a disconnect deactivates. Only those sets are public; the other interface members are explicit and
/// unmapped. InMemory proves orchestration semantics only, never PostgreSQL or row-level security.
/// </summary>
public sealed class TestIntegrationDbContext(DbContextOptions<TestIntegrationDbContext> options)
    : DbContext(options), IIntegrationDbContext
{
    public DbSet<IntegrationConnection> IntegrationConnections { get; set; } = null!;
    public DbSet<IntegrationSecretVersion> IntegrationSecretVersions { get; set; } = null!;
    public DbSet<IntegrationScope> IntegrationScopes { get; set; } = null!;

    DbSet<IntegrationSyncCursor> IIntegrationDbContext.IntegrationSyncCursors => null!;
    DbSet<WebhookSubscription> IIntegrationDbContext.WebhookSubscriptions => null!;
    DbSet<WebhookDelivery> IIntegrationDbContext.WebhookDeliveries => null!;
    public DbSet<OutboundDeliveryLogEntry> OutboundDeliveryLog { get; set; } = null!;
    DbSet<InboundWebhookEvent> IIntegrationDbContext.InboundWebhookEvents => null!;
    public DbSet<CalendarIntegration> CalendarIntegrations { get; set; } = null!;
    DbSet<CalendarEvent> IIntegrationDbContext.CalendarEvents => null!;
    public DbSet<CalendarEventLink> CalendarEventLinks { get; set; } = null!;
    public DbSet<Notrelix.Domain.Integrations.Repositories.RepositoryLink> RepositoryLinks { get; set; } = null!;
    public DbSet<Notrelix.Domain.Integrations.Repositories.RepositoryIssueLink> RepositoryIssueLinks { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Sets the handler never touches are not modelled; their entity graphs need providers this context lacks.
        modelBuilder.Ignore<IntegrationSyncCursor>();
        modelBuilder.Ignore<WebhookSubscription>();
        modelBuilder.Ignore<WebhookDelivery>();
        modelBuilder.Ignore<InboundWebhookEvent>();
        modelBuilder.Ignore<CalendarEvent>();

        modelBuilder.Entity<IntegrationConnection>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Ignore(x => x.DomainEvents);
            entity.HasMany(x => x.Scopes).WithOne().HasForeignKey(x => x.ConnectionId);
            entity.Property(x => x.CurrentSecretRef).HasConversion(
                secret => secret == null ? null : secret.Value,
                value => value == null ? null : SecretRef.Create(value));
        });

        modelBuilder.Entity<CalendarIntegration>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Ignore(x => x.DomainEvents);
            entity.Ignore(x => x.EventLinks);
        });

        modelBuilder.Entity<IntegrationScope>(entity =>
        {
            entity.HasKey(x => x.Id);
            // As in the application context: a scope added to a loaded connection is a new row, though its id is set.
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<IntegrationSecretVersion>(entity =>
        {
            entity.HasKey(x => x.Id);
            entity.Ignore(x => x.DomainEvents);
            entity.Property(x => x.SecretReference).HasConversion(
                secret => secret.Value,
                value => SecretRef.Create(value));
        });
    }
}
