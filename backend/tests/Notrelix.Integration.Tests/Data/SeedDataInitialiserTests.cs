using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Billing.Entitlements.Services;
using Notrelix.Application.Features.Billing.Plans;
using Notrelix.Application.Features.Billing.Public.Facts;
using Notrelix.Application.Features.Operators.Audit;
using Notrelix.Domain.Billing.Entitlements;
using Notrelix.Domain.Billing.Plans;
using Notrelix.Domain.Operators;
using Notrelix.Infrastructure.Billing;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Rls;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Domain.Accounts.Members;
using Notrelix.Domain.Workspaces.Spaces;
using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Integration.Tests.Data;

[Collection("Database")]
public class SeedDataInitialiserTests : IAsyncLifetime
{
    private readonly PostgresTestContainer _db;
    private DatabaseReset _reset = null!;

    public SeedDataInitialiserTests(PostgresTestContainer db)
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
    public void Seed_profile_mapping_uses_exact_top_level_targets()
    {
        SeedTargets.ForProfile(SeedProfile.Small).Should().Be(
            new SeedTargets(10, 5, 20, 80, 120, 400, 40, 60, 100, 500, 400, 30));
        SeedTargets.ForProfile(SeedProfile.Medium).Should().Be(
            new SeedTargets(50, 10, 50, 200, 400, 2_000, 100, 150, 500, 2_500, 4_000, 250));
        SeedTargets.ForProfile(SeedProfile.Large).Should().Be(
            new SeedTargets(200, 20, 200, 800, 1_600, 12_000, 400, 600, 2_000, 10_000, 24_000, 1_000));
    }

    [Fact]
    public async Task Small_profile_creates_required_records_across_major_tables()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var initialiser = CreateInitialiser(context);

        await initialiser.SeedAsync();

        (await context.Users.CountAsync()).Should().Be(10);
        (await context.UserProfiles.CountAsync()).Should().Be(10);
        (await context.Sessions.CountAsync()).Should().Be(10);
        (await context.Workspaces.CountAsync()).Should().Be(5);
        (await context.WorkspaceMembers.CountAsync()).Should().BeGreaterThan(5);
        (await context.Pages.CountAsync()).Should().Be(100);
        (await context.Blocks.CountAsync()).Should().Be(500);
        (await context.Boards.CountAsync()).Should().Be(20);
        (await context.BoardGroups.CountAsync()).Should().Be(80);
        (await context.BoardFields.CountAsync()).Should().Be(120);
        (await context.BoardViews.CountAsync()).Should().Be(40);
        (await context.Labels.CountAsync()).Should().Be(60);
        (await context.BoardItems.CountAsync()).Should().Be(400);
        (await context.Comments.CountAsync()).Should().Be(400);
    }

    [Fact]
    public async Task Small_profile_makes_every_workspace_member_an_account_member()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        await CreateInitialiser(context).SeedAsync();

        // Joining a workspace goes through the Account, so a seeded Owner or Member without an Account membership
        // would fail every Account-scoped read (the Recently deleted list answered Forbidden for the Owner of Workspace 3).
        var accountMembers = await context.AccountMembers.Where(m => m.Status == AccountMemberStatus.Active)
            .Select(m => new { m.AccountId, m.UserId }).ToListAsync();
        var workspaceMembers = await context.WorkspaceMembers.IgnoreQueryFilters()
            .Select(m => new { m.AccountId, m.UserId }).Distinct().ToListAsync();
        workspaceMembers.Should().NotBeEmpty();
        workspaceMembers.Should().OnlyContain(m => accountMembers.Contains(m));
    }

    [Fact]
    public async Task Small_profile_places_every_board_in_a_department_space()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        await CreateInitialiser(context).SeedAsync();

        var departments = await context.Spaces.Where(space => space.SpaceType == SpaceType.Department).ToListAsync();
        departments.Select(space => space.Name).Distinct().Should().BeEquivalentTo(
            ["IT", "Accounting", "Marketing", "Sales", "HR", "Customer Support"]);
        departments.Should().HaveCount(6 * 5);

        var departmentIds = departments.Select(space => space.Id).ToHashSet();
        var boards = await context.Boards.ToListAsync();
        boards.Should().OnlyContain(board => board.SpaceId != null && departmentIds.Contains(board.SpaceId.Value));
        boards.Should().OnlyContain(board =>
            departments.Single(space => space.Id == board.SpaceId).WorkspaceId == board.WorkspaceId);
    }

    [Theory]
    [InlineData(SeedProfile.Small, 5)]
    [InlineData(SeedProfile.Large, 20)]
    public async Task Seeded_account_stays_on_pro_and_may_create_one_more_workspace(SeedProfile profile, int workspaces)
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        await PlanCatalogSeed.EnsureAsync(context);

        await CreateInitialiser(context, profile: profile).SeedAsync();

        var account = await context.Accounts.SingleAsync();
        var clock = new SystemClock();
        var plans = new BillingPlanResolver(context, clock, new BillingPlanCatalogReader(context));
        var facts = new BillingCapabilityFactsProvider(context, new BillingUsageReader(context), new BillingLimitResolver(context, clock, plans));

        (await plans.ResolveAsync(account.Id, CancellationToken.None)).Name.Should().Be("Pro");
        var fact = await facts.GetCapabilityAsync(account.Id, Guid.Empty, BillingCapabilityCode.WorkspaceCount, 1, CancellationToken.None);
        fact.Should().Be(new BillingCapabilityFact(IsAvailable: true, Limit: null, Used: workspaces, Remaining: null));

        // An override that an operator grants later decides, not the seeded one.
        context.Entitlements.Add(Entitlement.Create(
            account.Id, FeatureCode.Create(BillingCapabilityCode.WorkspaceCount), workspaces, EntitlementSource.Manual, clock.UtcNow));
        await context.SaveChangesAsync();
        fact = await facts.GetCapabilityAsync(account.Id, Guid.Empty, BillingCapabilityCode.WorkspaceCount, 1, CancellationToken.None);
        fact.Should().Be(new BillingCapabilityFact(IsAvailable: false, Limit: workspaces, Used: workspaces, Remaining: 0));
    }

    [Fact]
    public async Task Workspace_override_is_in_the_operator_audit_trail_as_the_console_writes_it()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        context.OperatorAccounts.Add(OperatorAccount.Create("operator@notrelix.test", "Operator", "hash", DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();

        await CreateInitialiser(context).SeedAsync();
        await CreateInitialiser(context).SeedAsync();
        await CreateInitialiser(context).RepairDevelopmentSeedAsync();

        var granted = await context.Entitlements.SingleAsync();
        granted.Source.Should().Be(EntitlementSource.Manual);
        var entry = (await new OperatorAuditReader(context).ListAsync(granted.AccountId, 10, CancellationToken.None))
            .Should().ContainSingle().Subject;
        entry.Should().BeEquivalentTo(new
        {
            OperatorEmail = "operator@notrelix.test",
            Action = "entitlement.grant",
            TargetKind = "entitlement",
            TargetId = granted.Id,
            Reason = "Seed data: the seeded workspaces fill the Pro plan.",
            BeforeJson = (string?)null,
        });
        System.Text.Json.Nodes.JsonNode.DeepEquals(
            System.Text.Json.Nodes.JsonNode.Parse(entry.AfterJson!),
            System.Text.Json.Nodes.JsonNode.Parse("""{"feature":"WORKSPACE_COUNT","limit":null,"unlimited":true,"expiresAt":null}"""))
            .Should().BeTrue(entry.AfterJson);
    }

    [Fact]
    public async Task Repair_gives_an_older_seed_the_workspace_override_and_leaves_a_revoked_one_alone()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        await CreateInitialiser(context).SeedAsync();
        await context.Entitlements.ExecuteDeleteAsync();
        context.ChangeTracker.Clear();

        await CreateInitialiser(context).RepairDevelopmentSeedAsync();

        var granted = await context.Entitlements.SingleAsync();
        granted.IsUnlimited.Should().BeTrue();
        (await context.OperatorAudit.CountAsync()).Should().Be(0, "no operator account exists that could be named");

        granted.Revoke(Guid.NewGuid(), DateTimeOffset.UtcNow);
        await context.SaveChangesAsync();
        await CreateInitialiser(context).SeedAsync();
        await CreateInitialiser(context).RepairDevelopmentSeedAsync();

        (await context.Entitlements.SingleAsync()).Status.Should().Be(EntitlementStatus.Revoked);
    }

    [Fact]
    public async Task Seed_without_reset_is_idempotent_when_sentinel_exists()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        var initialiser = CreateInitialiser(context);

        await initialiser.SeedAsync();
        var countsAfterFirstSeed = await SnapshotCountsAsync(context);

        await initialiser.SeedAsync();
        var countsAfterSecondSeed = await SnapshotCountsAsync(context);

        countsAfterSecondSeed.Should().BeEquivalentTo(countsAfterFirstSeed);
    }

    [Fact]
    public async Task Seed_is_idempotent_and_does_not_backfill_when_sentinel_exists()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        await CreateInitialiser(context).SeedAsync();

        var fields = await context.BoardFields.ToListAsync();
        context.BoardItemValues.RemoveRange(await context.BoardItemValues.ToListAsync());
        context.FieldOptions.RemoveRange(await context.FieldOptions.ToListAsync());
        context.BoardFields.RemoveRange(fields);
        await context.SaveChangesAsync();
        (await context.BoardFields.CountAsync()).Should().Be(0);

        await CreateInitialiser(context).SeedAsync();

        (await context.BoardFields.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task Default_accounts_can_access_seed_workspaces_after_seed()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        await CreateInitialiser(context).SeedAsync();

        var defaultEmails = new List<string>
        {
            "admin@notrelix.com",
            "demo@notrelix.com",
            "member@notrelix.com"
        };

        var users = await context.Users
            .Where(user => defaultEmails.Contains(user.Email.Value))
            .Select(user => new { user.Id, user.Email.Value, user.PasswordHash })
            .ToListAsync();

        users.Should().HaveCount(3);
        users.Should().OnlyContain(user => user.PasswordHash == "hashed-Notrelix@123");

        var workspaceCount = await context.Workspaces.CountAsync();
        foreach (var user in users)
        {
            var membershipCount = await context.WorkspaceMembers
                .CountAsync(member => member.UserId == user.Id);

            // A workspace the account owns is also one of its memberships: the creator is its Owner member.
            membershipCount.Should().Be(workspaceCount);
        }
    }

    [Fact]
    public async Task Seed_with_reset_replaces_seed_owned_data_without_duplicates()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);

        await CreateInitialiser(context).SeedAsync();
        await CreateInitialiser(context, resetBeforeSeed: true).SeedAsync();

        (await context.Users.CountAsync(user => user.Email.Value == "admin@notrelix.com")).Should().Be(1);
        (await context.Users.CountAsync()).Should().Be(10);
        (await context.Workspaces.CountAsync()).Should().Be(5);
        (await context.Boards.CountAsync()).Should().Be(20);
        (await context.BoardItems.CountAsync()).Should().Be(400);
        (await context.Pages.CountAsync()).Should().Be(100);
        (await context.BoardFields.CountAsync()).Should().Be(120);
    }

    [Fact]
    public async Task Seeded_group_and_item_positions_are_valid()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        await CreateInitialiser(context).SeedAsync();

        var boardId = await context.Boards
            .OrderBy(board => board.Title)
            .Select(board => board.Id)
            .FirstAsync();

        var groups = await context.BoardGroups
            .Where(g => g.BoardId == boardId)
            .ToListAsync();

        groups.Should().OnlyContain(g => g.Position != null);
        groups = groups.OrderBy(g => g.Position.Value).ToList();
        groups.Select(g => g.Position.Value).Should().BeInAscendingOrder();

        var groupIds = groups.Select(g => g.Id).ToList();
        var items = await context.BoardItems
            .Where(item => groupIds.Contains(item.GroupId))
            .ToListAsync();

        items.Should().OnlyContain(item => item.Position != null);
        items = items.OrderBy(item => item.Position.Value).ToList();
        items.Select(item => item.Position.Value).Should().BeInAscendingOrder();

        var blocks = await context.Blocks
            .Take(20)
            .ToListAsync();

        blocks.Should().OnlyContain(block => block.Position != null);
        blocks = blocks.OrderBy(b => b.Position.Value).ToList();
        blocks.Select(b => b.Position.Value).Should().BeInAscendingOrder();
    }

    [Fact]
    public async Task Seeded_entities_with_json_value_objects_exist()
    {
        var tenant = new FakeCurrentTenantContext();
        tenant.SetSystem();
        await using var context = _db.CreateOwnerContext(tenant);
        await CreateInitialiser(context).SeedAsync();

        (await context.Blocks.CountAsync()).Should().Be(500);
        (await context.BoardFields.CountAsync()).Should().Be(120);
        (await context.BoardViews.CountAsync()).Should().Be(40);
    }

    private static ApplicationDbContextInitialiser CreateInitialiser(
        ApplicationDbContext context,
        bool resetBeforeSeed = false,
        SeedProfile profile = SeedProfile.Small)
    {
        return new ApplicationDbContextInitialiser(
            NullLogger<ApplicationDbContextInitialiser>.Instance,
            context,
            new DeterministicPasswordHasher(),
            Options.Create(new SeedDataOptions
            {
                Enabled = true,
                Profile = profile,
                ResetBeforeSeed = resetBeforeSeed
            }),
            new RlsPolicyApplier(context, NullLogger<RlsPolicyApplier>.Instance),
            new FakeCurrentTenantContext(),
            Options.Create(new RlsOptions()));
    }

    private static async Task<SeedCountSnapshot> SnapshotCountsAsync(ApplicationDbContext context)
    {
        return new SeedCountSnapshot(
            await context.Users.CountAsync(),
            await context.Workspaces.CountAsync(),
            await context.Boards.CountAsync(),
            await context.BoardItems.CountAsync(),
            await context.Pages.CountAsync(),
            await context.BoardFields.CountAsync());
    }

    private sealed record SeedCountSnapshot(
        int Users,
        int Workspaces,
        int Boards,
        int BoardItems,
        int Pages,
        int BoardFields);

    private sealed class SystemClock : IDateTimeProvider
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    }

    private sealed class DeterministicPasswordHasher : IPasswordHasher
    {
        public string HashPassword(string password) => "hashed-" + password;
        public bool VerifyPassword(string password, string hashedPassword) => hashedPassword == HashPassword(password);
    }
}
