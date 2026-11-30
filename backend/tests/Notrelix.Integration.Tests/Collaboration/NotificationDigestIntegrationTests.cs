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
/// UC-COL-D14 against PostgreSQL: the unread notifications of yesterday's window become ONE digest email for the member who turned the digest
/// on, counting only what is still unread and leaving chat to the chat digest; a repeated pass adds nothing; a member with the digest off
/// (the default) and a Guest get none. Needs Docker locally.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class NotificationDigestIntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 3, 40, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Yesterday = new(2026, 11, 29, 9, 0, 0, TimeSpan.Zero);

    private readonly OrgTreeTestHost _host;

    public NotificationDigestIntegrationTests(PostgresTestContainer db) => _host = new OrgTreeTestHost(db) { Now = Now };

    private ServiceProvider ProviderFor(OrgStack stack) =>
        _host.CreateProvider(stack.AccountId, stack.OwnerId, services =>
        {
            services.AddSingleton<IOptions<NotificationDigestOptions>>(Options.Create(new NotificationDigestOptions { MaxItems = 2, BatchSize = 1 }));
            services.AddSingleton<IOptions<FrontendOptions>>(Options.Create(new FrontendOptions { AppBaseUrl = new Uri("https://app.test/") }));
            services.AddScoped<IMemberDeliveryAddresses, MemberDeliveryAddresses>();
            services.AddScoped<NotificationQuietHoursGate>();
            services.AddScoped<NotificationDigestComposer>();
            services.AddScoped<NotificationDigestRunner>();
        });

    private static async Task RunAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<NotificationDigestRunner>().RunOnceAsync(CancellationToken.None);
    }

    private Task NotifyAsync(OrgStack stack, Guid person, string type, Guid? pageId = null, string source = "collaboration", bool read = false) =>
        _host.WithSystemContextAsync(seed =>
        {
            var item = NotificationItemRecord.Create(
                stack.AccountId, stack.WorkspaceId, source, type, NotificationSeverity.Info, "Notification", Yesterday,
                actorUserId: stack.OwnerId, resourceType: pageId is null ? null : "documents.page", resourceId: pageId);
            var row = NotificationRecipientRecord.Create(stack.AccountId, item.Id, stack.WorkspaceId, person, Yesterday);
            if (read)
                row.MarkAsRead(Yesterday.AddHours(1));
            seed.NotificationItems.Add(item);
            seed.NotificationRecipients.Add(row);
            return Task.CompletedTask;
        });

    private Task DigestOnAsync(params Guid[] people) =>
        _host.WithSystemContextAsync(seed =>
        {
            foreach (var person in people)
            {
                seed.NotificationPreferenceSets.Add(NotificationPreferenceSet.Create(
                    person, [new NotificationPreferenceChange(NotificationTypes.Digest, NotificationChannels.Email, true)], Yesterday)!);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public async Task YesterdaysUnreadAreOneDigest_ARepeatedPassAddsNothing_OffAndGuestsGetNone_UCCOLD14()
    {
        var stack = await _host.SeedWorkspaceAsync();
        var ana = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Ana");
        var bao = await _host.AddMemberAsync(stack, WorkspaceRole.Member, "Bao");
        var guest = await _host.AddMemberAsync(stack, WorkspaceRole.Guest, "Guest");
        var pageId = await _host.SeedPageAsync(stack, "Invoice intake");
        await DigestOnAsync(ana, guest);
        foreach (var person in new[] { ana, bao, guest })
        {
            await NotifyAsync(stack, person, NotificationTypes.MentionProducedType, pageId);
            await NotifyAsync(stack, person, NotificationTypes.ItemOverdueProducedType);
            await NotifyAsync(stack, person, NotificationTypes.ItemAssignedProducedType);
            await NotifyAsync(stack, person, NotificationTypes.ItemAssignedProducedType, read: true);
            await NotifyAsync(stack, person, NotificationTypes.ChatMentionProducedType, source: "chat");
        }

        using var provider = ProviderFor(stack);
        await RunAsync(provider);
        await RunAsync(provider);

        var anaEmail = await _host.ReadAsync(c => c.Users.Where(u => u.Id == ana).Select(u => u.NormalizedEmail).SingleAsync());
        var mails = await _host.ReadAsync(c => c.EmailOutboxMessages.AsNoTracking().Where(m => m.WorkspaceId == stack.WorkspaceId).ToListAsync());
        var mail = mails.Should().ContainSingle("Bao left the digest off, the Guest has no address and the second pass adds nothing").Subject;
        mail.RecipientEmail.Should().Be(anaEmail);
        mail.TemplateName.Should().Be(NotificationDigestComposer.TemplateKey);
        mail.Subject.Should().Be("Daily digest · 3 notifications you have not read", "the read one and the chat one are not counted");
        mail.BodyText.Should().Contain("and 1 more", "the cap of this run is 2 lines");
        mail.BodyText.Should().Contain($"https://app.test/workspaces/{stack.WorkspaceId}/inbox");
        mail.DeduplicationKey.Should().EndWith(":202611290000");
    }
}
