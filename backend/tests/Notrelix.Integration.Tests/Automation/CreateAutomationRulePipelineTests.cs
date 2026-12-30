using Notrelix.Application.Common.Auditing;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Behaviors;
using Notrelix.Application.Common.Data;
using Notrelix.Application.Common.Diagnostics;
using Notrelix.Application.Common.Idempotency;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Accounts.Abstractions;
using Notrelix.Application.Features.Automation.Abstractions;
using Notrelix.Application.Features.Automation.Executions.Commands.RerunAutomationStep;
using Notrelix.Application.Features.Automation.Executions.Queries.GetAutomationExecutions;
using Notrelix.Application.Features.Automation.Rules.Commands.CreateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.DeleteAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.RestoreAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleRunner;
using Notrelix.Application.Features.Automation.Rules.Queries.CheckAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.UpdateAutomationRule;
using Notrelix.Application.Features.Automation.Rules.Commands.SetAutomationRuleEnabled;
using Notrelix.Application.Features.Automation.Rules.Queries.GetWorkspaceAutomations;
using Notrelix.Application.Features.Automation.Rules.Services;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Billing.Public.Capacity;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Documents.Abstractions;
using Notrelix.Application.Features.Documents.Public.PageAuthorization;
using Notrelix.Application.Features.Governance.Abstractions;
using Notrelix.Application.Features.Integrations.Abstractions;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.Workspaces.Abstractions;
using Notrelix.Domain.Accounts.Accounts;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Automation;
using Notrelix.Domain.Automation.Executions;
using Notrelix.Domain.Automation.Rules;
using Notrelix.Domain.Identity.Users;
using Notrelix.Domain.Workspaces.Members;
using Notrelix.Domain.Workspaces.Workspaces;
using Notrelix.Infrastructure;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Authz;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Infrastructure.Operations.Idempotency;
using Notrelix.Infrastructure.Services;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Automation;

/// <summary>
/// TAC-AI-FLOW-01 — the canonical-pipeline proof for rule creation: the
/// create command is write + idempotent, so the same Idempotency-Key with the
/// same request produces exactly one AutomationRule and replays the first
/// semantic result — the create never runs twice under one operation key.
/// </summary>
[Collection("Database")]
[Trait("Category", "Integration")]
public sealed class CreateAutomationRulePipelineTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public CreateAutomationRulePipelineTests(PostgresTestContainer db)
    {
        _db = db;
    }

    public async Task InitializeAsync()
    {
        _reset = new DatabaseReset(_db.OwnerConnectionString);
        await _reset.ResetAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task SameIdempotencyKey_SameRequest_CreatesExactlyOneRule_AndReplays()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        var command = new CreateAutomationRuleCommand(
            workspaceId,
            "Idempotent Rule",
            "ItemCreated",
            "Webhook",
            """{"webhookPath":"notrelix-idem"}""");

        Guid firstRuleId;
        using (var firstScope = provider.CreateScope())
        {
            BindKey(firstScope, "automation-create-key-1");
            var first = await firstScope.ServiceProvider.GetRequiredService<ISender>()
                .Send(command);
            first.Succeeded.Should().BeTrue("the first send creates the rule");
            firstRuleId = first.Data;
        }

        using (var secondScope = provider.CreateScope())
        {
            BindKey(secondScope, "automation-create-key-1");
            var second = await secondScope.ServiceProvider.GetRequiredService<ISender>()
                .Send(command);
            second.Succeeded.Should().BeTrue("a replay replays the first semantic result");
            second.Data.Should().Be(firstRuleId, "the replay carries the original rule id, not a new one");
        }

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters()
                .CountAsync(r => r.WorkspaceId == workspaceId && r.Name == "Idempotent Rule"))
            .Should().Be(1, "the same operation key must never create a second rule");
    }

    [Fact]
    public async Task DifferentIdempotencyKeys_SameRequest_CreateTwoRules()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        var command = new CreateAutomationRuleCommand(
            workspaceId,
            "Two Key Rule",
            "ItemCreated",
            "Webhook",
            """{"webhookPath":"notrelix-two-keys"}""");

        using (var firstScope = provider.CreateScope())
        {
            BindKey(firstScope, "automation-create-key-a");
            (await firstScope.ServiceProvider.GetRequiredService<ISender>().Send(command))
                .Succeeded.Should().BeTrue();
        }

        using (var secondScope = provider.CreateScope())
        {
            BindKey(secondScope, "automation-create-key-b");
            (await secondScope.ServiceProvider.GetRequiredService<ISender>().Send(command))
                .Succeeded.Should().BeTrue(
                    "two distinct operations are two legitimate rule creations, not duplicates");
        }

        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters()
                .CountAsync(r => r.WorkspaceId == workspaceId && r.Name == "Two Key Rule"))
            .Should().Be(2);
    }

    [Fact]
    public async Task Admin_CanCreateWebhookRule_ThroughBothRequiredPermissions_AndEnableIt()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        var admin = await SeedMemberAsync(accountId, workspaceId, WorkspaceRole.Admin);
        using var provider = CreateProvider(accountId, admin);

        Guid ruleId;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "automation-admin-create");
            var created = await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Admin hook", "ItemCreated", "Webhook", """{"webhookPath":"admin/hook"}"""));
            created.Succeeded.Should().BeTrue("ManageWorkspaceSettings and ManageIntegrations are both allowed for an Admin");
            ruleId = created.Data;
        }

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "automation-admin-enable");
            var enabled = await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new SetAutomationRuleEnabledCommand(ruleId, true, ExpectedVersion: 1));
            enabled.Succeeded.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Switch_QuotesTheRuleVersion_ARetryReplaysTheFirstResult_AndANoOpKeepsTheVersion()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);

        Guid ruleId;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "switch-create");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Switch rule", "ItemCreated", "Webhook", """{"webhookPath":"switch/hook"}"""))).Data;
        }

        async Task<Result> SwitchAsync(string key, bool on, long version)
        {
            using var scope = provider.CreateScope();
            BindKey(scope, key);
            return await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new SetAutomationRuleEnabledCommand(ruleId, on, ExpectedVersion: version));
        }

        async Task<(AutomationRuleStatus Status, long Version)> ReadAsync()
        {
            await using var verify = _db.CreateOwnerContext(SystemTenant());
            var rule = await verify.AutomationRules.IgnoreQueryFilters().AsNoTracking().SingleAsync(r => r.Id == ruleId);
            return (rule.Status, rule.Version);
        }

        // A switch quoting a version the rule is not at changes nothing.
        var stale = () => SwitchAsync("switch-stale", true, version: 7);
        await stale.Should().ThrowAsync<PreconditionFailedException>();
        (await ReadAsync()).Status.Should().Be(AutomationRuleStatus.Draft);

        // The current version switches it on; the same key again replays the first result.
        (await SwitchAsync("switch-on", true, version: 1)).Succeeded.Should().BeTrue();
        var enabled = await ReadAsync();
        enabled.Status.Should().Be(AutomationRuleStatus.Active);
        (await SwitchAsync("switch-on", true, version: 1)).Succeeded.Should().BeTrue("a retry under the same key replays");

        // Switching to the state it already has is a no-op: no version bump.
        (await SwitchAsync("switch-on-again", true, version: 1)).Succeeded.Should().BeTrue();
        (await ReadAsync()).Version.Should().Be(enabled.Version);

        (await SwitchAsync("switch-off", false, version: 1)).Succeeded.Should().BeTrue();
        var disabled = await ReadAsync();
        disabled.Status.Should().Be(AutomationRuleStatus.Disabled);
        (await SwitchAsync("switch-off-again", false, version: 1)).Succeeded.Should().BeTrue();
        (await ReadAsync()).Version.Should().Be(disabled.Version, "disabling a disabled rule is a no-op");
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Guest)]
    public async Task MemberAndGuest_CannotCreateEnableListOrReadExecutions(WorkspaceRole role)
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        Guid ruleId;
        using (var ownerProvider = CreateProvider(accountId, ownerId))
        using (var scope = ownerProvider.CreateScope())
        {
            BindKey(scope, "automation-owner-create");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Owner hook", "ItemCreated", "Webhook", """{"webhookPath":"owner/hook"}"""))).Data;
        }

        var user = await SeedMemberAsync(accountId, workspaceId, role);
        using var provider = CreateProvider(accountId, user);

        async Task DeniedAsync<T>(Func<ISender, Task<T>> send, string key)
        {
            using var scope = provider.CreateScope();
            BindKey(scope, key);
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await FluentActions.Awaiting(() => send(sender)).Should().ThrowAsync<Exception>();
        }

        await DeniedAsync(s => s.Send(new CreateAutomationRuleCommand(
            workspaceId, "Denied", "ItemCreated", "Webhook", """{"webhookPath":"denied/hook"}""")), "denied-create");
        await DeniedAsync(s => s.Send(new SetAutomationRuleEnabledCommand(ruleId, true, ExpectedVersion: 1)), "denied-enable");
        await DeniedAsync(s => s.Send(new GetWorkspaceAutomationsQuery(workspaceId)), "denied-list");
        await DeniedAsync(s => s.Send(new GetAutomationExecutionsQuery(ruleId)), "denied-executions");
        await DeniedAsync(s => s.Send(new SetAutomationRuleRunnerCommand(ruleId, user, 1)), "denied-runner");
        await DeniedAsync(s => s.Send(new CheckAutomationRuleQuery(ruleId)), "denied-check");
    }

    [Fact]
    public async Task EditThroughThePipeline_AStaleVersionIsRefused_AndAnEditIsOneNewVersion()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        Guid ruleId;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "edit-create");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Hook", "ItemCreated", "Webhook", """{"webhookPath":"edit/hook"}"""))).Data;
        }

        UpdateAutomationRuleCommand Edit(string name, long expected) => new(
            ruleId, name, "ItemCreated", null, [new RuleActionInput("Webhook", """{"webhookPath":"edit/hook"}""")], expected);

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "edit-key-first");
            (await scope.ServiceProvider.GetRequiredService<ISender>().Send(Edit("Hook v2", 1))).Succeeded.Should().BeTrue();
        }

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "edit-stale");
            await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<ISender>().Send(Edit("Lost update", 1)))
                .Should().ThrowAsync<PreconditionFailedException>();
        }

        using (var scope = provider.CreateScope())
        {
            var rules = (await scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new GetWorkspaceAutomationsQuery(workspaceId))).Data!;
            rules.Should().ContainSingle().Which.Should().Match<AutomationRuleDto>(r => r.Name == "Hook v2" && r.Version == 2);
        }
    }

    [Fact]
    public async Task AnotherWorkspacesOwner_CannotCreateEditDeleteRestoreOrListRules_AndNothingChanges()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        var (otherAccount, otherOwner, otherWorkspace) = await SeedWorkspaceStackAsync();
        Guid ruleId;
        using (var ownerProvider = CreateProvider(accountId, ownerId))
        using (var scope = ownerProvider.CreateScope())
        {
            BindKey(scope, "tenant-create");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Private hook", "ItemCreated", "Webhook", """{"webhookPath":"mine/hook"}"""))).Data;
        }

        using var stranger = CreateProvider(otherAccount, otherOwner);
        async Task DeniedAsync<T>(Func<ISender, Task<T>> send, string key)
        {
            using var scope = stranger.CreateScope();
            BindKey(scope, key);
            // The refusal comes from the access check, never from a missing handler.
            (await FluentActions.Awaiting(() => send(scope.ServiceProvider.GetRequiredService<ISender>())).Should().ThrowAsync<Exception>())
                .Which.Should().NotBeOfType<InvalidOperationException>();
        }

        await DeniedAsync(s => s.Send(new CreateAutomationRuleCommand(
            workspaceId, "Planted", "ItemCreated", "Webhook", """{"webhookPath":"planted/hook"}""")), "tenant-denied-create");
        await DeniedAsync(s => s.Send(new UpdateAutomationRuleCommand(
            ruleId, "Hijacked", "ItemCreated", null, [new RuleActionInput("Webhook", """{"webhookPath":"mine/hook"}""")], 1)), "tenant-denied-edit");
        await DeniedAsync(s => s.Send(new DeleteAutomationRuleCommand(ruleId)), "tenant-denied-delete");
        await DeniedAsync(s => s.Send(new SetAutomationRuleRunnerCommand(ruleId, otherOwner, 1)), "tenant-denied-runner");
        await DeniedAsync(s => s.Send(new CheckAutomationRuleQuery(ruleId)), "tenant-denied-check");
        await DeniedAsync(s => s.Send(new RestoreAutomationRuleCommand(ruleId)), "tenant-denied-restore");
        await DeniedAsync(s => s.Send(new GetWorkspaceAutomationsQuery(workspaceId)), "tenant-denied-list");
        await DeniedAsync(s => s.Send(new GetWorkspaceAutomationsQuery(workspaceId, Deleted: true)), "tenant-denied-deleted");

        using var owner = CreateProvider(accountId, ownerId);
        using var verify = owner.CreateScope();
        var rules = (await verify.ServiceProvider.GetRequiredService<ISender>().Send(new GetWorkspaceAutomationsQuery(workspaceId))).Data!;
        rules.Should().ContainSingle().Which.Should().Match<AutomationRuleDto>(r => r.Name == "Private hook" && r.Version == 1);
    }

    [Fact]
    public async Task Owner_CanCheckARuleAndNameItsCurrentRunner_ThroughThePipeline_WithoutANewVersion()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        Guid ruleId;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "check-create");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Hook", "ItemCreated", "Webhook", """{"webhookPath":"check/hook"}"""))).Data;
        }

        using (var scope = provider.CreateScope())
        {
            var check = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CheckAutomationRuleQuery(ruleId))).Data!;
            check.Items.Should().BeEmpty("a healthy rule has nothing that would refuse the enable");
        }

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "runner-same");
            (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new SetAutomationRuleRunnerCommand(ruleId, ownerId, 1))).Succeeded.Should().BeTrue();
        }

        using (var scope = provider.CreateScope())
        {
            var rules = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetWorkspaceAutomationsQuery(workspaceId))).Data!;
            rules.Should().ContainSingle().Which.Should().Match<AutomationRuleDto>(r => r.Version == 1 && r.ExecutorUserId == ownerId && r.InvalidCode == null);
        }
    }

    [Fact]
    public async Task Owner_CanListRulesAndExecutions()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        Guid ruleId;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "automation-owner-list");
            ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CreateAutomationRuleCommand(
                workspaceId, "Listed", "ItemCreated", "Webhook", """{"webhookPath":"listed/hook"}"""))).Data;
        }

        using (var scope = provider.CreateScope())
        {
            var rules = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetWorkspaceAutomationsQuery(workspaceId));
            rules.Succeeded.Should().BeTrue();
            rules.Data.Should().ContainSingle(r => r.Id == ruleId);
        }

        using (var scope = provider.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new GetAutomationExecutionsQuery(ruleId)))
                .Succeeded.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData("../../rest/api")]
    [InlineData("a/%2e%2e/b")]
    [InlineData("hook?x=1")]
    [InlineData("hook#f")]
    [InlineData("a\\b")]
    public async Task Create_WebhookRuleWithUnsafePath_IsRejected_AndNothingIsPersisted(string path)
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        using var provider = CreateProvider(accountId, ownerId);
        using var scope = provider.CreateScope();
        BindKey(scope, "automation-traversal-" + Guid.NewGuid().ToString("N"));
        var configuration = System.Text.Json.JsonSerializer.Serialize(new { webhookPath = path });

        Func<Task> act = async () =>
        {
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(
                new CreateAutomationRuleCommand(workspaceId, "Traversal", "ItemCreated", "Webhook", configuration));
            if (result.Succeeded) return;
            throw new InvalidOperationException("rejected");
        };

        await act.Should().ThrowAsync<Exception>();
        await using var verify = _db.CreateOwnerContext(SystemTenant());
        (await verify.AutomationRules.IgnoreQueryFilters().CountAsync(r => r.WorkspaceId == workspaceId && r.Name == "Traversal"))
            .Should().Be(0);
    }

    /// <summary>A workspace rule, turned on, with one run that failed at its only step.</summary>
    private async Task<(Guid AccountId, Guid OwnerId, Guid WorkspaceId, Guid RuleId, Guid FailedRunId)> SeedFailedRunAsync()
    {
        var (accountId, ownerId, workspaceId) = await SeedWorkspaceStackAsync();
        Guid ruleId;
        using (var provider = CreateProvider(accountId, ownerId))
        {
            using (var scope = provider.CreateScope())
            {
                BindKey(scope, "rerun-create-" + Guid.NewGuid().ToString("N"));
                ruleId = (await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CreateAutomationRuleCommand(
                    workspaceId, "Rerun hook", "ItemCreated", "Webhook", """{"webhookPath":"rerun/hook"}"""))).Data;
            }

            using (var scope = provider.CreateScope())
            {
                BindKey(scope, "rerun-enable-" + Guid.NewGuid().ToString("N"));
                (await scope.ServiceProvider.GetRequiredService<ISender>()
                    .Send(new SetAutomationRuleEnabledCommand(ruleId, true, ExpectedVersion: 1))).Succeeded.Should().BeTrue();
            }
        }

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        var rule = await seed.AutomationRules.IgnoreQueryFilters().SingleAsync(r => r.Id == ruleId);
        var now = DateTimeOffset.UtcNow;
        var run = AutomationExecution.Create(
            accountId, workspaceId, ruleId, Guid.CreateVersion7(), now, null, 0, rule.ConfigurationVersion,
            AutomationRuleSnapshot.From(rule).Serialize());
        run.Start(now);
        run.Fail(AutomationFailureClass.TargetRejected, "n8n refused", now);
        seed.AutomationExecutions.Add(run);
        await seed.SaveChangesAsync();
        return (accountId, ownerId, workspaceId, ruleId, run.Id);
    }

    private async Task<int> RerunCountAsync(Guid ruleId)
    {
        await using var verify = _db.CreateOwnerContext(SystemTenant());
        return await verify.AutomationExecutions.IgnoreQueryFilters()
            .CountAsync(e => e.RuleId == ruleId && e.RerunOfExecutionId != null);
    }

    [Theory]
    [InlineData(WorkspaceRole.Member)]
    [InlineData(WorkspaceRole.Guest)]
    public async Task MemberAndGuest_CannotRerunAStep_AndNoRerunIsCreated(WorkspaceRole role)
    {
        var (accountId, _, workspaceId, ruleId, failedRunId) = await SeedFailedRunAsync();
        var user = await SeedMemberAsync(accountId, workspaceId, role);
        using var provider = CreateProvider(accountId, user);

        using var scope = provider.CreateScope();
        BindKey(scope, "rerun-denied-" + role);
        await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new RerunAutomationStepCommand(ruleId, failedRunId, 0)))
            .Should().ThrowAsync<Notrelix.Application.Common.Exceptions.ForbiddenException>();

        (await RerunCountAsync(ruleId)).Should().Be(0);
    }

    [Fact]
    public async Task AnotherWorkspacesOwner_CannotRerunAStep_AndNoRerunIsCreated()
    {
        var (_, _, _, ruleId, failedRunId) = await SeedFailedRunAsync();
        var (otherAccount, otherOwner, _) = await SeedWorkspaceStackAsync();
        using var stranger = CreateProvider(otherAccount, otherOwner);

        using var scope = stranger.CreateScope();
        BindKey(scope, "rerun-tenant-denied");
        (await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<ISender>()
                .Send(new RerunAutomationStepCommand(ruleId, failedRunId, 0)))
            .Should().ThrowAsync<Exception>()).Which.Should().NotBeOfType<InvalidOperationException>();

        (await RerunCountAsync(ruleId)).Should().Be(0);
    }

    [Fact]
    public async Task Owner_RerunsTheFailedStep_TheSameKeyReplaysTheFirstRerun_AndANewKeyWhileItRunsIsRefused()
    {
        var (accountId, ownerId, _, ruleId, failedRunId) = await SeedFailedRunAsync();
        using var provider = CreateProvider(accountId, ownerId);
        var command = new RerunAutomationStepCommand(ruleId, failedRunId, 0);

        Guid first;
        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "rerun-key-1");
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(command);
            result.Succeeded.Should().BeTrue();
            first = result.Data;
        }

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "rerun-key-1");
            (await scope.ServiceProvider.GetRequiredService<ISender>().Send(command)).Data
                .Should().Be(first, "the same request id returns the first result");
        }

        using (var scope = provider.CreateScope())
        {
            BindKey(scope, "rerun-key-2");
            (await FluentActions.Awaiting(() => scope.ServiceProvider.GetRequiredService<ISender>().Send(command))
                    .Should().ThrowAsync<Notrelix.Domain.Common.Exceptions.BusinessRuleException>())
                .Which.RuleCode.Should().Be(AutomationRuleCodes.Automation_Rerun_InProgress);
        }

        (await RerunCountAsync(ruleId)).Should().Be(1);
        await using var verify = _db.CreateOwnerContext(SystemTenant());
        var original = await verify.AutomationExecutions.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == failedRunId);
        original.Status.Should().Be(AutomationExecutionStatus.Failed, "the original is never changed");
    }

    private async Task<Guid> SeedMemberAsync(Guid accountId, Guid workspaceId, WorkspaceRole role)
    {
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"auto-{Guid.NewGuid():N}@example.com", "Auto Member", "hashed", now, true);
        user.ConfirmEmail(user.Id, now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Users.Add(user);
        seed.AccountMembers.Add(AccountMember.Create(accountId, user.Id, AccountRole.Member, user.Id, now));
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(accountId, workspaceId, user.Id, role, user.Id, now));
        await seed.SaveChangesAsync();

        await using var grant = _db.CreateOwnerContext(SystemTenant());
        var projection = new AccessGrantProjectionService(grant);
        await projection.SyncWorkspaceMemberGrantAsync(accountId, workspaceId, user.Id, role, now, CancellationToken.None);
        await grant.SaveChangesAsync();
        return user.Id;
    }

    private static void BindKey(IServiceScope scope, string key) =>
        scope.ServiceProvider.GetRequiredService<IIdempotencyExecutionContextWriter>()
            .Set(key, IdempotencyExecutionSource.Internal);

    private ServiceProvider CreateProvider(Guid accountId, Guid userId)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetAccount(accountId, userId);

        var requestContextMock = new Mock<ICurrentRequestContext>();
        requestContextMock.Setup(r => r.UserId).Returns(userId);
        requestContextMock.Setup(r => r.RequireAccountId()).Returns(accountId);

        var credentialMock = new Mock<ICurrentCredentialContext>();
        credentialMock.Setup(c => c.Kind).Returns(CredentialKind.UserSession);

        var clockMock = new Mock<IDateTimeProvider>();
        clockMock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);

        var billingMock = new Mock<IBillingCapabilityFacts>();
        billingMock
            .Setup(b => b.GetCapabilityAsync(
                It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BillingCapabilityFact(IsAvailable: true, Limit: 100, Used: 0, Remaining: 100));

        var capacityMock = new Mock<IBillingCapacityActions>();
        capacityMock
            .Setup(c => c.ConsumeAsync(It.IsAny<ConsumeCapacityRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ConsumeCapacityResult(AlreadyConsumed: false, Remaining: 99));

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();

        services.AddSingleton(new MediatRServiceConfiguration());
        services.AddScoped<IMediator, Mediator>();
        services.AddScoped<ISender>(sp => sp.GetRequiredService<IMediator>());

        services.AddSingleton(requestContextMock.Object);
        services.AddSingleton<ICurrentTenantContext>(tenant);
        services.AddSingleton(credentialMock.Object);
        services.AddSingleton(clockMock.Object);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(billingMock.Object);
        services.AddSingleton(capacityMock.Object);
        // AUT-020: Webhook rules never reach the Work port; the real MoveItem authority is proved in
        // AutomationMoveItemExecutorCompositionIntegrationTests.
        services.AddSingleton(new Mock<Notrelix.Application.Features.Automation.Ports.WorkManagement.IWorkActionPort>().Object);
        services.AddScoped<Notrelix.Application.Features.Automation.Rules.Services.AutomationExecutorAuthority>();

        services.AddSingleton<IRequestDescriptorRegistry>(
            RequestDescriptorRegistry.Create(typeof(CreateAutomationRuleCommand).Assembly));

        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExceptionMappingBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(RequestContractBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ExecutionContextBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(DataSessionBehavior<,>));
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AccessControlBehavior<,>));
        services.TryAddScoped<IDeniedAttemptRecorder>(_ => new Mock<IDeniedAttemptRecorder>().Object);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(IdempotencyBehavior<,>));

        services.AddScoped<ApplicationDbContext>(sp =>
            _db.CreateOwnerContext(sp.GetRequiredService<ICurrentTenantContext>()));
        services.AddScoped<IWorkspaceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAccountDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IGovernanceDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IWorkManagementDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IDocumentDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<ICollaborationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IAutomationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());
        services.AddScoped<IIntegrationDbContext>(sp => sp.GetRequiredService<ApplicationDbContext>());

        services.AddSingleton<IOptions<RlsOptions>>(Options.Create(new RlsOptions
        {
            Enabled = true,
            SetSessionContext = true,
        }));
        services.AddScoped<IRlsSessionContext, RlsSessionContext>();
        services.AddScoped<IRequestDataSession, EfRequestDataSession>();

        services.AddSingleton<PipelineMetrics>();
        services.AddSingleton<IAccessPolicyEvaluator, AccessPolicyEngine>();
        services.AddScoped<IPageAuthorizationFacts, PostgresPageAuthorizationFacts>();
        services.AddScoped<IAccessFactsProvider>(sp =>
            new PostgresAccessFactsProvider(
                sp.GetRequiredService<ApplicationDbContext>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IPageAuthorizationFacts>(),
                new FakeBillingSubscriptionFacts()));
        services.AddGovernanceInfrastructure(new ConfigurationBuilder().Build());

        services.AddScoped<IResourceLocator, ResourceLocator>();
        services.AddScoped<global::Notrelix.Application.Common.Tenancy.ITenantBootstrapStore, TenantBootstrapStore>();

        services.AddScoped<Notrelix.Application.Common.Context.ExecutionContext>();
        services.AddScoped<IExecutionContextAccessor>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());
        services.AddScoped<IExecutionContextReader>(sp =>
            sp.GetRequiredService<Notrelix.Application.Common.Context.ExecutionContext>());

        services.AddSingleton(new Mock<IClientMetadata>().Object);
        services.AddOptions<IdempotencyOptions>().Configure(_ => { });
        services.AddSingleton<IIdempotencyRequestFingerprint, JsonIdempotencyRequestFingerprint>();
        services.AddSingleton<IIdempotencyReplayPolicy, DefaultIdempotencyReplayPolicy>();
        services.AddScoped<IdempotencyPartitionFactory>();
        services.AddScoped<IIdempotencyStore>(sp =>
            new EfIdempotencyStore(
                sp.GetRequiredService<ApplicationDbContext>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<IOptions<IdempotencyOptions>>()));
        services.AddScoped<IdempotencyExecutionContext>();
        services.AddScoped<IIdempotencyExecutionContext>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());
        services.AddScoped<IIdempotencyExecutionContextWriter>(sp =>
            sp.GetRequiredService<IdempotencyExecutionContext>());

        services.AddScoped<
            IRequestHandler<CreateAutomationRuleCommand, Result<Guid>>,
            CreateAutomationRuleCommandHandler>();
        var currentUser = new Mock<ICurrentUser>();
        currentUser.Setup(u => u.UserId).Returns(userId);
        services.AddSingleton(currentUser.Object);
        services.AddScoped<
            IRequestHandler<SetAutomationRuleEnabledCommand, Result>,
            SetAutomationRuleEnabledCommandHandler>();
        services.AddScoped<
            IRequestHandler<UpdateAutomationRuleCommand, Result>,
            UpdateAutomationRuleCommandHandler>();
        services.AddScoped<
            IRequestHandler<DeleteAutomationRuleCommand, Result>,
            DeleteAutomationRuleCommandHandler>();
        services.AddScoped<
            IRequestHandler<RestoreAutomationRuleCommand, Result>,
            RestoreAutomationRuleCommandHandler>();
        services.AddScoped<
            IRequestHandler<SetAutomationRuleRunnerCommand, Result>,
            SetAutomationRuleRunnerCommandHandler>();
        services.AddScoped<
            IRequestHandler<CheckAutomationRuleQuery, Result<AutomationRuleCheckDto>>,
            CheckAutomationRuleQueryHandler>();
        services.AddScoped<
            IRequestHandler<GetWorkspaceAutomationsQuery, Result<IReadOnlyList<AutomationRuleDto>>>,
            GetWorkspaceAutomationsQueryHandler>();
        services.AddScoped<
            IRequestHandler<GetAutomationExecutionsQuery, Result<IReadOnlyList<AutomationExecutionDto>>>,
            GetAutomationExecutionsQueryHandler>();
        services.AddSingleton(new Mock<Notrelix.Application.Common.Messaging.IIntegrationEventCollector>().Object);
        services.AddScoped<
            IRequestHandler<RerunAutomationStepCommand, Result<Guid>>,
            RerunAutomationStepCommandHandler>();

        return services.BuildServiceProvider();
    }

    private async Task<(Guid AccountId, Guid OwnerId, Guid WorkspaceId)> SeedWorkspaceStackAsync()
    {
        var now = DateTimeOffset.UtcNow;
        var owner = User.Create($"auto-{Guid.NewGuid():N}@example.com", "Auto Owner", "hashed", now, true);
        owner.ConfirmEmail(owner.Id, now);
        var account = Account.Create("Auto Account", $"auto-{Guid.NewGuid():N}", AccountType.Team, owner.Id, now);
        var workspace = Workspace.Create(account.Id, owner.Id, "Auto WS", $"auto-ws-{Guid.NewGuid():N}", now);

        await using var seed = _db.CreateOwnerContext(SystemTenant());
        seed.Users.Add(owner);
        seed.Accounts.Add(account);
        seed.AccountMembers.Add(AccountMember.Create(account.Id, owner.Id, AccountRole.Owner, owner.Id, now));
        seed.Workspaces.Add(workspace);
        seed.WorkspaceMembers.Add(WorkspaceMember.Create(account.Id, workspace.Id, owner.Id, WorkspaceRole.Owner, owner.Id, now));
        await seed.SaveChangesAsync();

        await using var grant = _db.CreateOwnerContext(SystemTenant());
        var projection = new AccessGrantProjectionService(grant);
        await projection.SyncWorkspaceMemberGrantAsync(account.Id, workspace.Id, owner.Id, WorkspaceRole.Owner, now, CancellationToken.None);
        await grant.SaveChangesAsync();

        return (account.Id, owner.Id, workspace.Id);
    }

    private static FakeCurrentTenantContext SystemTenant()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        return tenant;
    }
}
