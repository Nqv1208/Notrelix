using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Identity.Public.DeliveryAddresses;
using Notrelix.Domain.Collaboration.Preferences;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Infrastructure.BackgroundJobs;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Infrastructure.Identity.Users;
using Notrelix.Infrastructure.Notifications.NotificationEmail;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Workspaces.OrgTree;

namespace Notrelix.Integration.Tests.Collaboration;

/// <summary>
/// UC-COL-D13 against PostgreSQL: a mention on a Doc becomes ONE queued email to the member's address, naming the Doc and linking to it, and a
/// repeated pass adds nothing; a Guest (no address) and a member who turned mention email off get none; every row ends settled. The pass runs
/// under the worker scope through the real runner. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class NotificationEmailIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 40, 0, TimeSpan.Zero);

    private readonly OrgTreeTestHost _host;

    public NotificationEmailIntegrationTests(PostgresTestContainer db) => _host = new OrgTreeTestHost(db) { Now = Now };

    private ServiceProvider ProviderFor(OrgStack stack) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddSingleton<IOptions<NotificationEmailOptions>>(Options.Create(new NotificationEmailOptions()));
            services.AddSingleton<IOptions<FrontendOptions>>(Options.Create(new FrontendOptions { AppBaseUrl = new Uri("https://app.test/") }));
            services.AddScoped<IMemberDeliveryAddresses, MemberDeliveryAddresses>();
            services.AddScoped<NotificationQuietHoursGate>();
            services.AddScoped<NotificationEmailComposer>();
            services.AddScoped<NotificationEmailRunner>();
        });

    private static async Task RunAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<NotificationEmailRunner>().RunOnceAsync(CancellationToken.None);
    }

    private Task MentionAsync(OrgStack stack, Guid pageId, params Guid[] people) =>
        _host.WithSystemContextAsync(seed =>
        {
            foreach (var person in people)
            {
                var item = NotificationItemRecord.Create(
                    stack.AccountId, stack.WorkspaceId, "collaboration", NotificationTypes.MentionProducedType, NotificationSeverity.Info,
                    "You were mentioned", Now.AddMinutes(-1), actorUserId: stack.OwnerId, resourceType: "documents.page", resourceId: pageId,
                    body: "Please review the reconciliation step before Friday.");
                seed.NotificationItems.Add(item);
                seed.NotificationRecipients.Add(NotificationRecipientRecord.Create(stack.AccountId, item.Id, stack.WorkspaceId, person, Now.AddMinutes(-1)));
            }

            return Task.CompletedTask;
        });

    [Fact]
    public async Task AMentionOnADocIsOneEmailToTheMember_GuestsAndPeopleWhoTurnedItOffGetNone_UCCOLD13()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var ana = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Ana");
        var bao = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Bao");
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        var pageId = await _host.SeedPageAsync(stack, "Invoice intake");
        await _host.WithSystemContextAsync(seed =>
        {
            seed.NotificationPreferenceSets.Add(NotificationPreferenceSet.Create(
                bao, [new NotificationPreferenceChange(NotificationTypes.Mention, NotificationChannels.Email, false)], Now)!);
            return Task.CompletedTask;
        });
        await MentionAsync(stack, pageId, ana, bao, guest);

        using var provider = ProviderFor(stack);
        await RunAsync(provider);
        await RunAsync(provider);

        var anaEmail = await _host.ReadAsync(c => c.Users.Where(u => u.Id == ana).Select(u => u.NormalizedEmail).SingleAsync());
        var mails = await _host.ReadAsync(c => c.EmailOutboxMessages.AsNoTracking().Where(m => m.WorkspaceId == stack.WorkspaceId).ToListAsync());
        var mail = mails.Should().ContainSingle("Bao turned mention email off, the Guest has no address and the second pass adds nothing").Subject;
        mail.RecipientEmail.Should().Be(anaEmail);
        mail.SourceContext.Should().Be(NotificationEmailComposer.SourceContext);
        mail.TemplateName.Should().Be(NotificationEmailComposer.TemplateKey);
        mail.Subject.Should().EndWith("mentioned you · Invoice intake");
        mail.BodyText.Should().Contain("Please review the reconciliation step before Friday.");
        mail.BodyText.Should().Contain($"https://app.test/workspaces/{stack.WorkspaceId}/docs/{pageId}");

        var pending = await _host.ReadAsync(c => c.NotificationRecipients.CountAsync(r => r.WorkspaceId == stack.WorkspaceId && r.EmailHandledAt == null));
        pending.Should().Be(0, "every row is settled, with or without an email");
    }

    [Fact]
    public async Task ThePendingIndexIsPartialOnUnsettledRows_UCCOLD13()
    {
        var definition = await _host.ReadAsync(c => c.Database
            .SqlQueryRaw<string>("SELECT indexdef AS \"Value\" FROM pg_indexes WHERE indexname = 'ix_notifications_recipients_email_pending'")
            .SingleAsync());
        definition.Should().Contain("WHERE (email_handled_at IS NULL)");
    }
}
