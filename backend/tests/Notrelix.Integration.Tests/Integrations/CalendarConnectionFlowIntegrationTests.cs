using Notrelix.Application.Common.Auditing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json;
using MassTransit;
using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Idempotency;
using Notrelix.Application.EventMappers.Integrations;
using Notrelix.Application.Events.Integrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using FluentValidation;
using Notrelix.Application.Common.Behaviors;
using Notrelix.Application.Common.Data;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.DisconnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Processing;
using Notrelix.Domain.Integrations.Sync;
using Notrelix.Application.Features.Integrations.Public.Secrets;
using Notrelix.Domain.Integrations;
using Notrelix.Domain.Integrations.Calendar;
using Notrelix.Domain.Integrations.Connections;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Interceptors;
using Notrelix.Infrastructure.Data.Messaging;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Events;
using Notrelix.Infrastructure.Messaging;
using Notrelix.Infrastructure.Messaging.Consumers.Integrations;
using Notrelix.Infrastructure.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Integrations;

/// <summary>
/// TAC-AI-FLOW-05/06 — the Calendar connect/disconnect flows over real
/// PostgreSQL: the connect sequence persists the Connection + SecretVersion
/// + CalendarIntegration round-trip and advances the connection's secret
/// pointer on reuse; the disconnect follows CAL-CONN-001 (one-of-many keeps
/// the generic connection, the last binding revokes it) and a connect that
/// fails after staging shares one transaction fate — rollback commits no row
/// of any kind (atomicity instead of compensation, frozen).
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class CalendarConnectionFlowIntegrationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public CalendarConnectionFlowIntegrationTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private sealed record Stack(Guid AccountId, Guid WorkspaceId, Guid OwnerId);

    private async Task<Stack> SeedWorkspaceAsync()
    {
        var ownerId = Guid.NewGuid();
        var owner = Domain.Identity.Users.User.Create($"cal-{Guid.NewGuid():N}@example.com", "Cal Owner", "hashed", Now, true);
        owner.ConfirmEmail(owner.Id, Now);
        var accountId = Guid.NewGuid();
        var account = Domain.Accounts.Accounts.Account.Create("Cal Account", $"cal-{Guid.NewGuid():N}", Domain.Accounts.Accounts.AccountType.Team, ownerId, Now);
        var workspace = Workspace.Create(accountId, ownerId, "Cal WS", $"cal-{Guid.NewGuid():N}", Now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Users.Add(owner);
        seed.Accounts.Add(account);
        seed.AccountMembers.Add(Domain.Accounts.Members.AccountMember.Create(accountId, ownerId, Domain.Accounts.Members.AccountRole.Owner, ownerId, Now));
        seed.Workspaces.Add(workspace);
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(accountId, workspace.Id, ownerId, WorkspaceRole.Owner, ownerId, Now));
        await seed.SaveChangesAsync();

        await SyncAccessGrantsAsync(accountId, workspace.Id, (ownerId, WorkspaceRole.Owner));

        return new Stack(accountId, workspace.Id, ownerId);
    }

    private ServiceProvider CreateProvider(
        Stack stack,
        RecordingSecretStore? customSecretStore = null,
        Guid? actingUserId = null,
        string actorEmail = "cal-owner@example.com",
        string actorName = "Cal Owner",
        bool productionSecretStore = false)
    {
        var actor = actingUserId ?? stack.OwnerId;
        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(stack.AccountId, stack.WorkspaceId, actor);

        var requestContext = new FakeCurrentRequestContext();
        requestContext.AsUser(actor, actorEmail, actorName);
        // The request-context fake carries its own tenant; mirror the outer
        // workspace scope so RequireAccountId/RequireWorkspaceId resolve.
        requestContext.Tenant.SetWorkspace(stack.AccountId, stack.WorkspaceId, actor);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IDateTimeProvider>(_ => new FixedClock(Now));
        services.AddSingleton<ICurrentTenantContext>(tenant);
        services.AddSingleton<ICurrentRequestContext>(requestContext);
        services.AddSingleton<ICurrentUser>(_ => new FakeCurrentUser
        {
            UserId = actor,
            Email = actorEmail,
            Name = actorName,
        });
        var credential = new Mock<Notrelix.Application.Common.Context.ICurrentCredentialContext>();
        credential.SetupGet(c => c.Kind).Returns(Notrelix.Application.Common.Context.CredentialKind.UserSession);
        services.AddSingleton(credential.Object);

        // Real handler; the physical secret store uses an in-memory fake to
        // observe store/revoke behavior deterministically.
        if (productionSecretStore)
        {
            // The real DataProtection-backed physical store is exercised so
            // the atomicity proof covers the production staging behavior,
            // not a stand-in.
            var dataProtection = Microsoft.AspNetCore.DataProtection
                .DataProtectionProvider.Create("Notrelix.Integration.Tests.CalendarSecrets");
            services.AddSingleton<Notrelix.Application.Common.Security.ISecretEncryptor>(
                new Notrelix.Infrastructure.Security.Encryption.SecretEncryptor(dataProtection));
            services.AddScoped<IIntegrationSecretStore>(sp =>
                new Notrelix.Infrastructure.Security.Secrets.DataProtectionIntegrationSecretStore(
                    sp.GetRequiredService<ApplicationDbContext>(),
                    sp.GetRequiredService<Notrelix.Application.Common.Security.ISecretEncryptor>(),
                    sp.GetRequiredService<IDateTimeProvider>()));
        }
        else
        {
            var secretStore = customSecretStore ?? new RecordingSecretStore();
            services.AddSingleton<RecordingSecretStore>(_ => secretStore);
            services.AddSingleton<IIntegrationSecretStore>(sp => sp.GetRequiredService<RecordingSecretStore>());
        }

        // Production parity: ONE scoped ApplicationDbContext shared by the
        // IIntegrationDbContext seam, the DataSession commit, and the secret
        // store's staging — so blob + aggregates share one transaction fate.
        services.AddScoped<ApplicationDbContext>(_ => _db.CreateOwnerContext(tenant));
        services.AddScoped<IIntegrationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.WorkManagement.Abstractions.IWorkManagementDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Documents.Abstractions.IDocumentDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Collaboration.Abstractions.ICollaborationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Governance.Abstractions.IGovernanceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Automation.Abstractions.IAutomationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Workspaces.Abstractions.IWorkspaceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<Notrelix.Application.Features.Accounts.Abstractions.IAccountDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        // The audit row is covered by the Application unit tests; this suite proves the connection flow itself.
        services.AddScoped<Notrelix.Application.Common.Auditing.IAuditService>(_ => new Mock<Notrelix.Application.Common.Auditing.IAuditService>().Object);
        services.AddScoped<ConnectCalendarCommandHandler>();
        services.AddScoped<DisconnectCalendarCommandHandler>();

        // Canonical pipeline (outermost → innermost) so the full-pipeline
        // authorization tests exercise the real ISender path.
        services.AddSingleton(new MediatRServiceConfiguration());
        services.AddSingleton<IRequestDescriptorRegistry>(
            RequestDescriptorRegistry.Create(typeof(ConnectCalendarCommand).Assembly));
        services.AddScoped<ISender>(sp => sp.GetRequiredService<IMediator>());
        services.AddScoped<IMediator, Mediator>();
        services.AddScoped<IRequestHandler<ConnectCalendarCommand, Result<Guid>>>(sp =>
            sp.GetRequiredService<ConnectCalendarCommandHandler>());
        services.AddScoped<IRequestHandler<DisconnectCalendarCommand, Result>>(sp =>
            sp.GetRequiredService<DisconnectCalendarCommandHandler>());
        services.AddSingleton<PipelineMetrics>();
        services.AddSingleton<IAccessPolicyEvaluator, AccessPolicyEngine>();
        services.AddScoped<IExecutionContextAccessor>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());
        services.AddScoped<IExecutionContextReader>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());
        services.AddScoped<Notrelix.Application.Common.Context.ExecutionContext>();
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionMappingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RequestContractBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExecutionContextBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(DataSessionBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AccessControlBehavior<,>));
        services.TryAddScoped<IDeniedAttemptRecorder>(_ => new Mock<IDeniedAttemptRecorder>().Object);
        services.AddScoped<IResourceLocator, ResourceLocator>();
        services.AddOptions<IdempotencyOptions>().Configure(_ => { });
        services.AddSingleton<IIdempotencyRequestFingerprint, JsonIdempotencyRequestFingerprint>();
        services.AddSingleton<IIdempotencyReplayPolicy, DefaultIdempotencyReplayPolicy>();
        services.AddScoped<IdempotencyPartitionFactory>();
        services.AddScoped<IIdempotencyStore>(sp =>
            new Notrelix.Infrastructure.Operations.Idempotency.EfIdempotencyStore(
                sp.GetRequiredService<ApplicationDbContext>(),
                sp.GetRequiredService<System.TimeProvider>(),
                sp.GetRequiredService<IOptions<IdempotencyOptions>>()));
        services.AddScoped<IdempotencyExecutionContext>();
        services.AddScoped<Notrelix.Application.Common.Idempotency.IIdempotencyExecutionContext>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());
        services.AddScoped<Notrelix.Application.Common.Idempotency.IIdempotencyExecutionContextWriter>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());
        services.AddSingleton<System.TimeProvider>(_ => System.TimeProvider.System);
        services.AddScoped<Notrelix.Application.Common.Tenancy.ITenantBootstrapStore, TenantBootstrapStore>();
        services.AddScoped<IRlsSessionContext, RlsSessionContext>();
        services.AddScoped<IAccessFactsProvider>(sp =>
            new Notrelix.Infrastructure.Data.Authz.PostgresAccessFactsProvider(
                sp.GetRequiredService<ApplicationDbContext>(),
                System.TimeProvider.System,
                new Notrelix.Infrastructure.Data.Authz.PostgresPageAuthorizationFacts(sp.GetRequiredService<ApplicationDbContext>()),
                new FakeBillingSubscriptionFacts()));
        services.AddScoped<IRequestDataSession, EfRequestDataSession>();
        services.AddSingleton<IOptions<RlsOptions>>(Options.Create(new RlsOptions
        {
            Enabled = true,
            SetSessionContext = true,
        }));
        services.AddValidatorsFromAssemblyContaining<ConnectCalendarCommandValidator>();

        return services.BuildServiceProvider();
    }

    private static ConnectCalendarCommand NewConnectCommand(
        Stack stack, Guid connectionId, string calendarId = "primary", string direction = "Both") =>
        new(stack.WorkspaceId, connectionId, calendarId, direction);

    /// <summary>An Active Google connection of the workspace that the OAuth flow would have left: a secret version and its reference.</summary>
    private async Task<Guid> SeedConnectionAsync(Stack stack, IntegrationProvider provider = IntegrationProvider.Google)
    {
        var connection = IntegrationConnection.Create(stack.AccountId, stack.WorkspaceId, provider, stack.OwnerId, Now);
        connection.AddScope("https://www.googleapis.com/auth/calendar.events", stack.OwnerId, Now);
        var reference = SecretRef.Create(Guid.NewGuid().ToString());
        connection.RotateSecret("1", reference, stack.OwnerId, Now);
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.IntegrationConnections.Add(connection);
        seed.IntegrationSecretVersions.Add(IntegrationSecretVersion.Create(connection.Id, "1", reference, Now));
        await seed.SaveChangesAsync();
        return connection.Id;
    }

    private async Task<Guid> ConnectAsync(Stack stack, Guid connectionId, string calendarId = "primary", string direction = "Both")
    {
        await using var provider = CreateProvider(stack);
        await using var scope = provider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<ConnectCalendarCommandHandler>()
            .Handle(NewConnectCommand(stack, connectionId, calendarId, direction), CancellationToken.None);
        result.Succeeded.Should().BeTrue();
        await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SaveChangesAsync(CancellationToken.None);
        return result.Data;
    }

    [Fact]
    public async Task ConnectCalendar_BindsTheConnection_WithoutStoringOrReadingAToken()
    {
        var stack = await SeedWorkspaceAsync();
        var connectionId = await SeedConnectionAsync(stack);

        var bindingId = await ConnectAsync(stack, connectionId, "team@example.com", "Pull");

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var calendar = await verify.CalendarIntegrations.IgnoreQueryFilters().SingleAsync(ci => ci.Id == bindingId);
        calendar.WorkspaceId.Should().Be(stack.WorkspaceId);
        calendar.ConnectionId.Should().Be(connectionId, "the binding points at the OAuth connection, which holds the secret reference");
        calendar.ExternalCalendarId.Should().Be("team@example.com");
        calendar.SyncDirection.Should().Be(CalendarSyncDirection.Pull);
        calendar.IsActive.Should().BeTrue();
        calendar.WebhookPath.Should().NotBeNullOrWhiteSpace();

        (await verify.IntegrationSecretVersions.IgnoreQueryFilters().CountAsync(sv => sv.ConnectionId == connectionId))
            .Should().Be(1, "binding a calendar creates no secret version");
        (await verify.IntegrationSecretBlobs.IgnoreQueryFilters().AnyAsync()).Should().BeFalse("binding stores no secret blob");
    }

    [Fact]
    public async Task ConnectCalendar_Reconnect_ReplacesTheStaleBinding_OnTheNewConnection()
    {
        var stack = await SeedWorkspaceAsync();
        var first = await SeedConnectionAsync(stack);
        var bindingId = await ConnectAsync(stack, first);

        // Disconnecting the only binding revokes its connection (CAL-CONN-001); a new connection then takes the workspace's binding.
        await using (var provider = CreateProvider(stack))
        await using (var scope = provider.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<DisconnectCalendarCommandHandler>()
                .Handle(new DisconnectCalendarCommand(bindingId), CancellationToken.None)).Succeeded.Should().BeTrue();
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().SaveChangesAsync(CancellationToken.None);
        }

        var second = await SeedConnectionAsync(stack);
        var replacement = await ConnectAsync(stack, second);

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var connections = await verify.IntegrationConnections.IgnoreQueryFilters()
            .Where(c => c.WorkspaceId == stack.WorkspaceId).ToListAsync();
        connections.Should().HaveCount(2, "the revoked connection is retained as history");
        connections.Count(c => c.Status == IntegrationConnectionStatus.Revoked).Should().Be(1);

        var calendar = await verify.CalendarIntegrations.IgnoreQueryFilters()
            .SingleAsync(ci => ci.WorkspaceId == stack.WorkspaceId && ci.DeletedAt == null);
        calendar.Id.Should().Be(replacement);
        calendar.ConnectionId.Should().Be(second);
        calendar.IsActive.Should().BeTrue();
    }

    /// <summary>Repeating the bind for the same connection returns the same binding and applies the calendar and direction asked for.</summary>
    [Fact]
    public async Task ConnectCalendar_RepeatedForTheSameConnection_ReturnsTheSameBinding_AndAppliesTheChange()
    {
        var stack = await SeedWorkspaceAsync();
        var connectionId = await SeedConnectionAsync(stack);
        var first = await ConnectAsync(stack, connectionId, "primary", "Both");

        // A read position the old calendar left must not carry over to the new one.
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.IntegrationSyncCursors.Add(IntegrationSyncCursor.Create(
                connectionId, CalendarSyncUseCase.CursorKind(first), SyncCursorValue.Create("{\"s\":\"token\"}"), Now));
            await seed.SaveChangesAsync();
        }

        var again = await ConnectAsync(stack, connectionId, "other@example.com", "Pull");
        again.Should().Be(first);

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var calendar = await verify.CalendarIntegrations.IgnoreQueryFilters().SingleAsync(ci => ci.WorkspaceId == stack.WorkspaceId);
        calendar.ExternalCalendarId.Should().Be("other@example.com");
        calendar.SyncDirection.Should().Be(CalendarSyncDirection.Pull);
        (await verify.IntegrationSecretVersions.IgnoreQueryFilters().CountAsync(sv => sv.ConnectionId == connectionId)).Should().Be(1);
        (await verify.IntegrationSyncCursors.IgnoreQueryFilters().AnyAsync(c => c.ConnectionId == connectionId))
            .Should().BeFalse("choosing another calendar resets the read position");
    }

    [Fact]
    public async Task ConnectCalendar_SecondActiveBindingForTheProvider_IsRefused()
    {
        var stack = await SeedWorkspaceAsync();
        await ConnectAsync(stack, await SeedConnectionAsync(stack));
        var other = await SeedConnectionAsync(stack);

        await using var provider = CreateProvider(stack);
        await using var scope = provider.CreateAsyncScope();
        var act = () => scope.ServiceProvider.GetRequiredService<ConnectCalendarCommandHandler>()
            .Handle(NewConnectCommand(stack, other), CancellationToken.None);

        (await act.Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>())
            .Which.RuleCode.Should().Be(IntegrationRuleCodes.Integrations_Calendar_AlreadyBound);
    }

    [Fact]
    public async Task DisconnectCalendar_SingleBinding_RetentionDecisionFollowsCalConn001()
    {
        var stack = await SeedWorkspaceAsync();

        // The single-binding case: the binding lifecycle authority
        // deactivates first, and CAL-CONN-001 then decides the generic
        // connection's fate — with no remaining active binding, the
        // connection is revoked (the one-of-many retention case is proven by
        // the LastBinding test with a hand-seeded second binding).
        await ConnectAsync(stack, await SeedConnectionAsync(stack));

        Guid connectionId;
        Guid calendarId;
        await using (var read = _db.CreateOwnerContext(SystemTenant()))
        {
            var calendar = await read.CalendarIntegrations.IgnoreQueryFilters()
                .SingleAsync(ci => ci.WorkspaceId == stack.WorkspaceId);
            calendarId = calendar.Id;
            connectionId = calendar.ConnectionId;
        }

        await using (var provider = CreateProvider(stack))
        await using (var scope = provider.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<DisconnectCalendarCommandHandler>()
                .Handle(new DisconnectCalendarCommand(calendarId), CancellationToken.None)).Succeeded.Should().BeTrue();
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SaveChangesAsync(CancellationToken.None);
        }

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.CalendarIntegrations.IgnoreQueryFilters().SingleAsync(ci => ci.Id == calendarId))
            .IsActive.Should().BeFalse("the binding lifecycle authority deactivates first");

        var connection = await verify.IntegrationConnections.IgnoreQueryFilters()
            .SingleAsync(c => c.Id == connectionId);
        connection.Status.Should().Be(IntegrationConnectionStatus.Revoked,
            "CAL-CONN-001: with no remaining active binding the generic connection is revoked");
    }

    [Fact]
    public async Task DisconnectCalendar_LastBinding_RevokesConnection_WhenNoActiveBindingsRemain()
    {
        var stack = await SeedWorkspaceAsync();

        // Two calendar integrations sharing one connection: connect Google,
        // then hand-add an Outlook binding on the same connection (simulating
        // a second capability bound to the same provider relationship).
        await ConnectAsync(stack, await SeedConnectionAsync(stack));

        Guid connectionId;
        Guid firstCalendarId;
        await using (var read = _db.CreateOwnerContext(SystemTenant()))
        {
            var first = await read.CalendarIntegrations.IgnoreQueryFilters()
                .SingleAsync(ci => ci.WorkspaceId == stack.WorkspaceId);
            firstCalendarId = first.Id;
            connectionId = first.ConnectionId;
            read.CalendarIntegrations.Add(CalendarIntegration.Create(
                stack.AccountId, stack.WorkspaceId, connectionId, "outlook-test-webhook-path",
                CalendarProvider.Outlook, CalendarSyncDirection.Push, stack.OwnerId, Now));
            await read.SaveChangesAsync();
        }

        // Disconnect the FIRST binding: one-of-many → connection retained.
        await using (var provider = CreateProvider(stack))
        await using (var scope = provider.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<DisconnectCalendarCommandHandler>()
                .Handle(new DisconnectCalendarCommand(firstCalendarId), CancellationToken.None)).Succeeded.Should().BeTrue();
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SaveChangesAsync(CancellationToken.None);
        }

        await using (var midVerify = _db.CreateOwnerContext(SystemTenant()))
        {
            (await midVerify.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == connectionId))
                .Status.Should().Be(IntegrationConnectionStatus.Active,
                "an active binding still references the connection — it must be retained");
        }

        // Disconnect the LAST binding → connection revoked.
        await using (var provider = CreateProvider(stack))
        await using (var scope = provider.CreateAsyncScope())
        {
            await using var read = _db.CreateOwnerContext(SystemTenant());
            var last = await read.CalendarIntegrations.IgnoreQueryFilters()
                .SingleAsync(ci => ci.ConnectionId == connectionId && ci.IsActive && ci.DeletedAt == null);
            (await scope.ServiceProvider.GetRequiredService<DisconnectCalendarCommandHandler>()
                .Handle(new DisconnectCalendarCommand(last.Id), CancellationToken.None)).Succeeded.Should().BeTrue();
            await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>()
                .SaveChangesAsync(CancellationToken.None);
        }

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.IntegrationConnections.IgnoreQueryFilters().SingleAsync(c => c.Id == connectionId))
            .Status.Should().Be(IntegrationConnectionStatus.Revoked,
            "the last binding revokes the generic connection per CAL-CONN-001");
    }

    [Fact]
    public async Task RevokedConnection_OutboxEvent_ConsumerRevokesAllSecretReferences()
    {
        var accountId = Guid.NewGuid();
        var workspaceId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var connection = IntegrationConnection.Create(
            accountId,
            workspaceId,
            IntegrationProvider.Google,
            actorId,
            Now);
        var secretReference = Guid.NewGuid().ToString();
        connection.RotateSecret("1", SecretRef.Create(secretReference), actorId, Now);

        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            seed.IntegrationConnections.Add(connection);
            seed.IntegrationSecretVersions.Add(
                IntegrationSecretVersion.Create(
                    connection.Id,
                    "1",
                    SecretRef.Create(secretReference),
                    Now));
            await seed.SaveChangesAsync();
        }

        var tenant = new FakeCurrentTenantContext();
        tenant.SetWorkspace(accountId, workspaceId, actorId);
        await using (var revokeContext = _db.CreateOwnerContext(
                         tenant,
                         CreateConnectionOutboxInterceptor()))
        {
            var persisted = await revokeContext.IntegrationConnections
                .SingleAsync(x => x.Id == connection.Id);
            persisted.Disconnect(actorId, Now);
            await revokeContext.SaveChangesAsync();
        }

        await using var probe = _db.CreateOwnerContext(SystemTenant());
        var outbox = await probe.Set<MessagingOutboxMessage>()
            .IgnoreQueryFilters()
            .SingleAsync(x => x.MessageName == "integrations.integration-connection-revoked"
                              && x.WorkspaceId == workspaceId);
        var message = JsonSerializer.Deserialize<IntegrationConnectionRevokedIntegrationEvent>(
            outbox.PayloadJson.RootElement.GetRawText(),
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        message.Should().NotBeNull();
        message!.ConnectionId.Should().Be(connection.Id);

        var cleanupStore = new RecordingSecretStore();
        var consumerTenant = new FakeCurrentTenantContext();
        consumerTenant.SetWorkspace(accountId, workspaceId, actorId);
        await using var consumerDb = _db.CreateOwnerContext(consumerTenant);
        var consumer = new IntegrationConnectionRevokedConsumer(
            consumerDb,
            cleanupStore,
            new Mock<IIntegrationProviderGrantRevoker>().Object,
            Notrelix.Testing.Application.Fakes.FakeDateTimeProvider.WithFixedTime(DateTimeOffset.UtcNow),
            NullLogger<IntegrationConnectionRevokedConsumer>.Instance);
        var consumeContext = new Mock<ConsumeContext<IntegrationConnectionRevokedIntegrationEvent>>();
        consumeContext.SetupGet(x => x.Message).Returns(message);
        consumeContext.SetupGet(x => x.CancellationToken).Returns(CancellationToken.None);

        await consumer.Consume(consumeContext.Object);

        cleanupStore.Revoked.Should().ContainSingle().Which.Should().Be(secretReference);
    }

    private static DomainEventInterceptor CreateConnectionOutboxInterceptor()
    {
        return new DomainEventInterceptor(
            new FixedClock(Now),
            new EventTypeRegistry(),
            ClassificationPolicy.CreateBuilder().Build(),
            DeliveryPolicy.CreateBuilder().Build(),
            new CompositeIntegrationEventMapper(
                new ServiceCollection()
                    .AddScoped<IIntegrationEventMapper, IntegrationConnectionEventMapper>()
                    .BuildServiceProvider()),
            new IntegrationEventCollector());
    }

    // ── M8 full-pipeline authorization matrix (Fix 1) ────────────────────────
    // Both commands now route through ISender → ExecutionContextBehavior →
    // ResourceLocator (integrations.calendar-integration is locatable) →
    // AccessPolicyEngine (ManageIntegrations ladder) → handler.

    private static (Guid AccountId, Guid WorkspaceId, Guid OwnerId) OwnerTriple(Stack stack) =>
        (stack.AccountId, stack.WorkspaceId, stack.OwnerId);

    private async Task<ServiceProvider> CreatePipelineProvider(Stack stack, RecordingSecretStore? secretStore = null)
    {
        var provider = CreateProvider(stack, secretStore);
        return provider;
    }

    [Theory]
    [InlineData(WorkspaceRole.Owner, true)]
    [InlineData(WorkspaceRole.Admin, true)]
    [InlineData(WorkspaceRole.Member, false)]
    [InlineData(WorkspaceRole.Guest, false)]
    public async Task ConnectCalendar_FullPipeline_RoleLadder(WorkspaceRole role, bool allowed)
    {
        var stack = await SeedWorkspaceAsync();

        // A real Identity user with the role in the workspace; the pipeline
        // runs AS that user (locator/tenant/facts evaluate their membership).
        var actor = Guid.NewGuid();
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            var user = Domain.Identity.Users.User.Create($"cal-{role}-{Guid.NewGuid():N}@example.com", $"Cal {role}", "hashed", Now, true);
            user.ConfirmEmail(user.Id, Now);
            seed.Users.Add(user);
            seed.WorkspaceMembers.Add(WorkspaceMember.Create(
                stack.AccountId, stack.WorkspaceId, user.Id, role, stack.OwnerId, Now));
            await seed.SaveChangesAsync();
            actor = user.Id;
        }

        await SyncAccessGrantsAsync(stack.AccountId, stack.WorkspaceId, (actor, role));

        var connectionId = await SeedConnectionAsync(stack);
        await using var provider = CreateProvider(stack, actingUserId: actor, actorEmail: "cal-actor@example.com", actorName: "Cal Actor");
        await using var scope = provider.CreateAsyncScope();

        if (allowed)
        {
            var response = await SenderWithKey(scope)
                .Send(NewConnectCommand(stack, connectionId), CancellationToken.None);
            response.Succeeded.Should().BeTrue($"a {role} holds ManageIntegrations by default");
        }
        else
        {
            var act = () => SenderWithKey(scope)
                .Send(NewConnectCommand(stack, connectionId), CancellationToken.None);
            await act.Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ForbiddenException>(
                $"a {role} does not hold ManageIntegrations by default — the canonical pipeline fails closed");
        }
    }

    [Fact]
    public async Task DisconnectCalendar_FullPipeline_Owner_IsAllowed()
    {
        var (stack, calendarId) = await SeedConnectedCalendarAsync();

        // Owner through the full pipeline: locator resolves the integration
        // resource, engine evaluates the resource-scoped ManageIntegrations.
        await using (var ownerProvider = CreateProvider(stack))
        await using (var scope = ownerProvider.CreateAsyncScope())
        {
            var response = await SenderWithKey(scope)
                .Send(new DisconnectCalendarCommand(calendarId), CancellationToken.None);
            response.Succeeded.Should().BeTrue(
                "the workspace owner passes the resource-scoped ManageIntegrations ladder");
        }
    }

    /// <summary>
    /// Disconnect addresses a different surface than Connect: the integration
    /// RESOURCE, not the workspace. The resource-scoped ManageIntegrations
    /// ladder is proven here through the full pipeline as its own role matrix.
    /// </summary>
    [Theory]
    [InlineData(WorkspaceRole.Owner, true)]
    [InlineData(WorkspaceRole.Admin, true)]
    [InlineData(WorkspaceRole.Member, false)]
    [InlineData(WorkspaceRole.Guest, false)]
    public async Task DisconnectCalendar_FullPipeline_RoleLadder(WorkspaceRole role, bool allowed)
    {
        var (stack, calendarId) = await SeedConnectedCalendarAsync();

        var actor = Guid.NewGuid();
        await using (var seed = _db.CreateOwnerContext(SystemTenant()))
        {
            var user = Domain.Identity.Users.User.Create($"cal-disc-{role}-{Guid.NewGuid():N}@example.com", $"Cal Disc {role}", "hashed", Now, true);
            user.ConfirmEmail(user.Id, Now);
            seed.Users.Add(user);
            seed.WorkspaceMembers.Add(WorkspaceMember.Create(
                stack.AccountId, stack.WorkspaceId, user.Id, role, stack.OwnerId, Now));
            await seed.SaveChangesAsync();
            actor = user.Id;
        }

        await SyncAccessGrantsAsync(stack.AccountId, stack.WorkspaceId, (actor, role));

        await using var provider = CreateProvider(stack, actingUserId: actor, actorEmail: "cal-disc-actor@example.com", actorName: "Cal Disc Actor");
        await using var scope = provider.CreateAsyncScope();

        if (allowed)
        {
            var response = await SenderWithKey(scope)
                .Send(new DisconnectCalendarCommand(calendarId), CancellationToken.None);
            response.Succeeded.Should().BeTrue($"a {role} holds ManageIntegrations on the integration resource by default");
        }
        else
        {
            var act = () => SenderWithKey(scope)
                .Send(new DisconnectCalendarCommand(calendarId), CancellationToken.None);
            await act.Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ForbiddenException>(
                $"a {role} does not hold ManageIntegrations on the integration resource by default — the canonical pipeline fails closed");
        }
    }

    /// <summary>
    /// Seeds a workspace with an active connected calendar binding and returns
    /// the stack plus the integration id to disconnect.
    /// </summary>
    /// <summary>The bind, sync and unlink commands are idempotent: the transport binds a key before dispatch, so the test does too.</summary>
    private static ISender SenderWithKey(AsyncServiceScope scope)
    {
        scope.ServiceProvider.GetRequiredService<IdempotencyExecutionContext>()
            .Set($"calendar-test-key-{Guid.NewGuid():N}", IdempotencyExecutionSource.Http);
        return scope.ServiceProvider.GetRequiredService<ISender>();
    }

    private async Task<(Stack stack, Guid calendarId)> SeedConnectedCalendarAsync()
    {
        var stack = await SeedWorkspaceAsync();
        await ConnectAsync(stack, await SeedConnectionAsync(stack));

        Guid calendarId;
        await using (var read = _db.CreateOwnerContext(SystemTenant()))
        {
            calendarId = (await read.CalendarIntegrations.IgnoreQueryFilters()
                .SingleAsync(ci => ci.WorkspaceId == stack.WorkspaceId)).Id;
        }

        return (stack, calendarId);
    }

    private async Task SeedWorkspaceMemberAsync(Guid accountId, Guid workspaceId, Guid userId, WorkspaceRole role)
    {
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(
            accountId, workspaceId, userId, role, Guid.NewGuid(), DateTimeOffset.UtcNow));
        await seed.SaveChangesAsync();
    }

    private async Task SyncAccessGrantsAsync(Guid accountId, Guid workspaceId, params (Guid UserId, WorkspaceRole Role)[] members)
    {
        await using var seed = _db.CreateOwnerContext(SystemTenant());
        var projection = new Notrelix.Infrastructure.Data.Authz.AccessGrantProjectionService(seed);
        foreach (var (userId, role) in members)
        {
            await projection.SyncWorkspaceMemberGrantAsync(accountId, workspaceId, userId, role, DateTimeOffset.UtcNow, CancellationToken.None);
        }
        await seed.SaveChangesAsync();
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }

    private sealed class FixedClock(DateTimeOffset now) : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => now;
    }

    /// <summary>
    /// Deterministic in-memory secret store recording store/revoke behavior —
    /// the production DataProtection store is exercised by the provider-level
    /// evidence; this test observes the flow's use of the port.
    /// </summary>
    private sealed class RecordingSecretStore : IIntegrationSecretStore
    {
        private readonly List<string> _stored = [];
        private readonly List<string> _revoked = [];

        public IReadOnlyList<string> Stored => _stored;
        public IReadOnlyList<string> Revoked => _revoked;

        public Task<string> StoreAsync(string secret, CancellationToken cancellationToken)
        {
            var reference = Guid.CreateVersion7().ToString();
            _stored.Add(reference);
            return Task.FromResult(reference);
        }

        public Task<string?> ReadAsync(string secretReference, CancellationToken cancellationToken)
            => Task.FromResult<string?>(null);

        public Task<ProviderCleanupResult> RevokeAsync(string secretReference, CancellationToken cancellationToken)
        {
            _revoked.Add(secretReference);
            return Task.FromResult(new ProviderCleanupResult(ProviderCleanupOutcome.Success));
        }
    }
}
