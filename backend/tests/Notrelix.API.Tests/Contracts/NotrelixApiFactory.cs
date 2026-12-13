using Notrelix.Application.Features.Workspaces.Invitations.Services;
using MediatR;
using Microsoft.AspNetCore.Authentication;
using Notrelix.Application.Common.Data;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Application.Features.Integrations.Calendar.Commands.ConnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.DisconnectCalendar;
using Notrelix.Application.Features.Integrations.Calendar.Commands.HandleCalendarWebhook;
using Notrelix.Application.Features.Identity.Auth.Commands.ForgotPassword;
using Notrelix.Application.Features.Identity.Auth.Commands.Login;
using Notrelix.Application.Features.Identity.Auth.Commands.Logout;
using Notrelix.Application.Features.Identity.Auth.Queries.GetBootstrap;
using Notrelix.Application.Features.Identity.Auth.Queries.GetCurrentUser;
using Notrelix.Application.Features.Identity.OAuth.Commands.CompleteOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.Commands.StartOAuthLogin;
using Notrelix.Application.Features.Identity.OAuth.DTOs;
using Notrelix.Application.Features.Identity.Profiles.Commands.UpdateAccountPreferences;
using Notrelix.Application.Features.Identity.Profiles.Commands.UpdateProfile;
using Notrelix.Application.Features.Identity.Profiles.DTOs;
using Notrelix.Application.Features.Identity.Profiles.Queries.GetAccountPreferences;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Application.Features.Identity.Security.Queries.GetAccountSecuritySummary;
using Notrelix.Application.Features.Identity.Registration.Commands.Register;
using Notrelix.Application.Features.Identity.Auth.GetBootstrap;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitation;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.InviteMember;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.InviteMembers;
using InvitationByToken = Notrelix.Application.Features.Workspaces.Invitations.Queries.GetInvitationByToken;
using Notrelix.Application.Features.Workspaces.Invitations.Queries.GetUserPendingInvitations;
using Notrelix.Application.Features.Workspaces.Invitations.Queries.GetWorkspaceInvitations;
using Notrelix.Application.Features.Workspaces.Members.Commands.RemoveMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.UpdateMemberRole;
using Notrelix.Application.Features.Workspaces.Members.Queries.GetWorkspaceMembers;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.ArchiveWorkspace;
using Notrelix.Application.Features.Workspaces.WorkspaceHome.Queries.GetWorkspaceDashboard;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.ChangeWorkspaceSlug;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.CreateWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.RestoreWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.UpdateWorkspaceProfile;
using Notrelix.Application.Features.Workspaces.Workspaces.Queries.GetWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.UnarchiveWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.DeleteWorkspace;
using Notrelix.Application.Features.Workspaces.Workspaces.Commands.TransferOwnership;
using Notrelix.Application.Features.Workspaces.Workspaces.Queries.GetAccountWorkspaces;
using Notrelix.Application.Features.Workspaces.Workspaces.Queries.ResolveSlug;
using Notrelix.Application.Features.Workspaces.Settings.Queries.GetWorkspaceSecurityExt;
using Notrelix.Application.Features.Workspaces.Spaces.Queries.GetSpaceMembersExtra;
using Notrelix.Application.Features.Workspaces.Search.Queries.CommandSearch;
using Notrelix.Application.Features.Workspaces.Spaces.Queries.GetSpaceOverview;
using Notrelix.Application.Features.Workspaces.Onboarding.Commands.ClearOnboardingDraft;
using Notrelix.Application.Features.Workspaces.Onboarding.Commands.DismissGettingStarted;
using Notrelix.Application.Features.Workspaces.Onboarding.Commands.SaveOnboardingDraft;
using Notrelix.Application.Features.Workspaces.Onboarding.Queries.CheckWorkspaceSlug;
using Notrelix.Application.Features.Workspaces.Onboarding.Queries.GetGettingStarted;
using Notrelix.Application.Features.Workspaces.Onboarding.Queries.GetOnboardingDraft;
using Notrelix.Application.Features.Workspaces.Teams.Queries.GetWorkspaceTeamsExt;
using Notrelix.Application.Features.Workspaces.Settings.Queries.GetWorkspaceSettings;
using Notrelix.Application.Features.Workspaces.Settings.Commands.UpdateWorkspaceSettings;
using Notrelix.Application.Features.Workspaces.Members.Commands.AddMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.SuspendMember;
using Notrelix.Application.Features.Workspaces.Members.Commands.ActivateMember;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.DeclineInvitation;
using Notrelix.Application.Features.Workspaces.Invitations.Commands.ChangeInvitationRole;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.CreateSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Queries.GetWorkspaceSpaces;
using Notrelix.Application.Features.Workspaces.Spaces.Queries.GetSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.RenameSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.UpdateSpaceDescription;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ChangeSpaceVisibility;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ChangeSpaceType;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.ArchiveSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.UnarchiveSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.DeleteSpace;
using Notrelix.Application.Features.Workspaces.Spaces.Commands.RestoreSpace;
using Notrelix.Application.Features.Workspaces.Teams.Commands.CreateTeam;
using Notrelix.Application.Features.Workspaces.Teams.Queries.GetWorkspaceTeams;
using Notrelix.Application.Features.Workspaces.Teams.Queries.GetTeam;
using Notrelix.Application.Features.Workspaces.Teams.Queries.GetTeamMembers;
using Notrelix.Application.Features.Workspaces.Teams.Commands.RenameTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.UpdateTeamDescription;
using Notrelix.Application.Features.Workspaces.Teams.Commands.AddTeamMember;
using Notrelix.Application.Features.Workspaces.Teams.Commands.RemoveTeamMember;
using Notrelix.Application.Features.Workspaces.Teams.Commands.ChangeTeamMemberRole;
using Notrelix.Application.Features.Workspaces.Teams.Commands.ArchiveTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.UnarchiveTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.DeleteTeam;
using Notrelix.Application.Features.Workspaces.Teams.Commands.RestoreTeam;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.CreateBoardInWorkspace;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UpdateBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.ArchiveBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.UnarchiveBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.AddBoardMember;
using Notrelix.Application.Features.WorkManagement.Boards.Commands.RemoveBoardMember;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoards;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetFullBoard;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoardMembers;
using Notrelix.Application.Features.WorkManagement.Boards.Queries.GetBoardsBySlug;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.CreateBoardField;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.UpdateBoardField;
using Notrelix.Application.Features.WorkManagement.BoardFields.Commands.DeleteBoardField;
using Notrelix.Application.Features.WorkManagement.BoardSchema.Queries.GetBoardSchema;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.CreateBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.UpdateBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.ArchiveBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.UnarchiveBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardGroups.Commands.DuplicateBoardGroup;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.CreateBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.ArchiveBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.DuplicateBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.MoveBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemFieldValue;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemFieldValues;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.AssignBoardItemMember;
using Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UnassignBoardItemMember;
using Notrelix.Application.Features.WorkManagement.BoardItems.Queries.GetBoardItem;
using Notrelix.Application.Features.WorkManagement.BoardItems.Queries.GetBoardItems;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.CreateBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.UpdateBoardViewConfig;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.DeleteBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Commands.SaveBoardView;
using Notrelix.Application.Features.WorkManagement.BoardViews.Queries.GetBoardView;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.CreateLabel;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.UpdateLabel;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.DeleteLabel;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.AddLabelToBoardItem;
using Notrelix.Application.Features.WorkManagement.Labels.Commands.RemoveLabelFromBoardItem;
using Notrelix.Application.Features.WorkManagement.Labels.Queries.GetLabels;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.CreateChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.UpdateChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.DeleteChecklist;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.CreateChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.UpdateChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.DeleteChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Commands.ToggleChecklistItem;
using Notrelix.Application.Features.WorkManagement.Checklists.Queries.GetChecklists;
using Notrelix.Application.Features.WorkManagement.Common.DTOs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Tenancy;
using Notrelix.Application.Features.Workspaces.DTOs;
using Notrelix.Application.Features.Workspaces.Workspaces.Queries.GetUserWorkspaces;
using Notrelix.Domain.Governance.Roles;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Data.Projections.Search;
using Notrelix.Testing.Application.Fakes;
using Notrelix.Testing.Core;
using StackExchange.Redis;

namespace Notrelix.API.Tests.Contracts;

public class NotrelixApiFactory : WebApplicationFactory<Program>
{
    private sealed class TestApplicationDbContext : ApplicationDbContext
    {
        public TestApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            ICurrentTenantContext? tenant)
            : base(options, tenant)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<CustomRole>().Ignore(x => x.Permissions);

            // Workspace.IsDeleted is ignored in the base config and is a
            // read-only computed property (=> DeletedAt.HasValue). It can't be
            // remapped. See handler mock below for the workaround.

            modelBuilder.Entity<SearchDocumentRecord>().Ignore(x => x.SearchVector);
        }

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            base.OnConfiguring(optionsBuilder);
            optionsBuilder.ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning));
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            var testSettings = new Dictionary<string, string?>
            {
                // API contract tests do not validate reverse-proxy configuration.
                // Production/CI runtime can remain strict; test host bypasses it.
                ["ForwardedHeaders:RequireKnownProxyInProduction"] = "false",

                // Keep Redis config present for code paths that still read it.
                // Redis-backed services are replaced below with in-memory/mocks.
                ["ConnectionStrings:Redis"] = "localhost:6379,abortConnect=false",

                // JWT settings used by the API startup/config binding.
                ["JwtSettings:SecretKey"] = "ci-test-secret-key-must-be-at-least-32-characters",
                ["JwtSettings:Issuer"] = "Notrelix.Tests",
                ["JwtSettings:Audience"] = "Notrelix.Tests",
                ["JwtSettings:ExpireMinutes"] = "60",
                ["JwtSettings:RefreshTokenExpireDays"] = "7",

                // RLS config: enabled in Testing env per RlsOptionsValidator.
                ["Rls:Enabled"] = "true",
                ["Rls:SetSessionContext"] = "true",

                // CORS config required by startup validation.
                ["Cors:AllowedOrigins:0"] = "http://localhost:5173",
                ["Cors:AllowedOrigins:1"] = "http://localhost:3000"
            };

            // Suites call the auth endpoints from one loopback address, far past the shipped
            // limits. RateLimitTiersTests proves the shipped limits on its own host.
            foreach (var (key, value) in RateLimitTestSettings.Generous)
                testSettings[key] = value;

            config.AddInMemoryCollection(testSettings);
        });

        builder.UseDefaultServiceProvider((_, options) =>
        {
            options.ValidateOnBuild = false;
            options.ValidateScopes = false;
        });

        builder.ConfigureTestServices(services =>
        {
            // Fully replace EF Core persistence: AddPersistence registers Npgsql
            // via AddDbContext, which conflicts with our InMemory replacement.
            // RemoveAll and re-AddDbContext doesn't clear EF Core's internal
            // service provider (Npgsql vs InMemory conflict). Instead, register
            // options and context directly without AddDbContext.
            services.RemoveAll<DbContextOptions<ApplicationDbContext>>();
            services.RemoveAll<ApplicationDbContext>();

            services.AddSingleton(sp =>
                new DbContextOptionsBuilder<ApplicationDbContext>()
                    .UseInMemoryDatabase("Notrelix-API-Test")
                    .UseLoggerFactory(sp.GetRequiredService<ILoggerFactory>())
                    .Options);

            var testUserId = Guid.Parse(TestAuthHandler.TestUserId);
            var testAccountId = Guid.Parse("A0000000-0000-0000-0000-000000000001");
            var testWorkspaceId = Guid.Parse("A0000000-0000-0000-0000-000000000001");

            services.AddScoped<ICurrentTenantContext>(_ =>
            {
                var tenant = new FakeCurrentTenantContext();
                tenant.SetWorkspace(testAccountId, testWorkspaceId, testUserId);
                return tenant;
            });

            // The In-Memory provider cannot execute relational-only session
            // mechanics (transactions, RLS set_config, raw expected-version
            // SQL). API.Tests prove HTTP binding/error contracts, so swap in a
            // session that runs the handler and persists transactional effects.
            services.RemoveAll<IRequestDataSession>();
            services.AddScoped<IRequestDataSession, InMemoryRequestDataSession>();

            // The co-member display resolvers call owner-defined PostgreSQL functions; the In-Memory provider
            // has no such functions, so resolve straight from the user set (the relationship rule itself is
            // proven by the application-role integration suite).
            services.RemoveAll<IActorLookupService>();
            services.AddScoped<IActorLookupService, InMemoryActorLookupService>();
            services.RemoveAll<Notrelix.Application.Features.Identity.Profiles.Ports.IAvatarStorageKeyReadPort>();
            services.AddScoped<Notrelix.Application.Features.Identity.Profiles.Ports.IAvatarStorageKeyReadPort, InMemoryAvatarStorageKeyReadPort>();

            // Access facts resolve through PostgreSQL-specific SQL; provide
            // owner-level facts so the pure policy engine mirrors the legacy
            // always-allow decision store mock used by these tests.
            services.RemoveAll<IAccessFactsProvider>();
            services.AddSingleton<IAccessFactsProvider>(_ =>
            {
                var mock = new Mock<IAccessFactsProvider>();
                mock.Setup(x => x.ResolveAsync(
                        It.IsAny<RequestDescriptor>(),
                        It.IsAny<ExecutionContextSnapshot>(),
                        It.IsAny<object>(),
                        It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new AccessFacts(
                        UserExists: true,
                        EmailVerified: true,
                        AccountExists: true,
                        AccountMemberRole: "Owner",
                        WorkspaceExists: true,
                        WorkspaceMemberRole: "Owner",
                        ResourceExists: true,
                        ResourceAudience: "Workspace",
                        ResourceMemberRole: "Manager",
                        HasExplicitResourcePermission: true,
                        PermissionRules: Array.Empty<AccessPermissionRule>(),
                        SubscriptionRequirementSatisfied: true,
                        FeatureEnabled: true,
                        ActiveResourcePermissionRank: (int)PermissionLevel.Owner,
                        TargetPermissionRank: null));
                return mock.Object;
            });

            // Mock ITenantBootstrapStore to allow access for all account/workspace operations
            services.RemoveAll<ITenantBootstrapStore>();
            services.AddScoped<ITenantBootstrapStore>(_ =>
            {
                var mock = new Mock<ITenantBootstrapStore>();
                mock.Setup(x => x.VerifyAccountAccessAsync(
                        It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
                mock.Setup(x => x.ResolveWorkspaceAccessAsync(
                        It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new WorkspaceAccessSnapshot(testAccountId, testWorkspaceId, testUserId, true, true));
                return mock.Object;
            });

            services.AddScoped<ApplicationDbContext>(sp =>
            {
                var options = sp.GetRequiredService<DbContextOptions<ApplicationDbContext>>();
                var tenant = sp.GetRequiredService<ICurrentTenantContext>();

                return new TestApplicationDbContext(options, tenant);
            });

            // Replace Redis cache with in-memory distributed cache for testing.
            // Remove all Redis-dependent services to prevent DI resolution failures.
            services.RemoveAll<IConnectionMultiplexer>();
            services.RemoveAll<IDistributedCache>();
            services.RemoveAll<IRedisCacheService>();
            services.AddSingleton<IRedisCacheService>(_ => Mock.Of<IRedisCacheService>());
            services.AddDistributedMemoryCache();

            // Redis-dependent services used by middleware/application services.
            services.RemoveAll<IRateLimitService>();
            services.AddSingleton<IRateLimitService, InMemoryRateLimitService>();

            services.RemoveAll<IOtpService>();
            services.AddSingleton<IOtpService>(_ => Mock.Of<IOtpService>());

            services.RemoveAll<IJwtBlacklistService>();
            services.AddSingleton<IJwtBlacklistService>(_ => Mock.Of<IJwtBlacklistService>());

            // Clear health checks that depend on external infrastructure.
            services.Configure<HealthCheckServiceOptions>(options =>
            {
                options.Registrations.Clear();
            });

            // Remove background dispatchers that use FromSqlRaw (PostgreSQL-specific)
            // since the test host uses In-Memory provider.
            services.RemoveAll<IHostedService>();

            // The role guard is a hosted service and is removed above, so the startup probe would never leave "starting".
            services.RemoveAll<Notrelix.Infrastructure.Observability.StartupProgress>();
            services.AddSingleton(sp =>
            {
                var progress = new Notrelix.Infrastructure.Observability.StartupProgress(sp.GetRequiredService<IHostApplicationLifetime>());
                progress.RoleGuardFinished(Notrelix.Infrastructure.Observability.RoleGuardOutcome.Skipped);
                return progress;
            });

            // Pipeline behavior dependencies.
            services.RemoveAll<IIdempotencyStore>();
            services.AddScoped<IIdempotencyStore>(_ =>
            {
                var mock = new Mock<IIdempotencyStore>();
                mock.Setup(x => x.BeginAsync(It.IsAny<IdempotencyIdentity>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new IdempotencyBeginResult(IdempotencyBeginStatus.Started, null, null));
                return mock.Object;
            });

            // The scoped execution context carries the raw idempotency key.
            // Idempotent endpoints are marked with WithIdempotencyKey(), so the real
            // HttpIdempotencyEndpointFilter binds the Idempotency-Key header here.
            // CreateClient() below injects a unique test key per request; tests that
            // assert the missing/invalid-header contract must set their own headers.
            services.RemoveAll<IIdempotencyExecutionContext>();
            services.RemoveAll<IIdempotencyExecutionContextWriter>();
            services.AddScoped<IIdempotencyExecutionContext, IdempotencyExecutionContext>();
            services.AddScoped<IIdempotencyExecutionContextWriter>(sp =>
                (IIdempotencyExecutionContextWriter)sp.GetRequiredService<IIdempotencyExecutionContext>());

            services.RemoveAll<IRealtimePublisher>();
            services.AddScoped<IRealtimePublisher>(_ => Mock.Of<IRealtimePublisher>());

            // CompositeIntegrationEventMapper has a circular dependency in the
            // current test host. DomainEventInterceptor only needs the abstraction.
            services.RemoveAll<IIntegrationEventMapper>();
            services.AddScoped<IIntegrationEventMapper>(_ => Mock.Of<IIntegrationEventMapper>());

            // GetUserWorkspacesQueryHandler has an untranslatable LINQ query in
            // the current test host because Workspace.IsDeleted is computed from
            // DeletedAt.HasValue and ignored in the EF model.
            MockWorkspaceHandler<GetUserWorkspacesQuery, Result<List<WorkspaceDto>>>(services,
                Result<List<WorkspaceDto>>.Success(new List<WorkspaceDto>()));
            // Remaining workspace and identity handlers are mocked to avoid
            // relational-DB-specific failures (transactions, RLS, FromSqlRaw)
            // that the In-Memory test provider does not support.
            MockWorkspaceHandler<GetWorkspaceQuery, Result<WorkspaceDto>>(services,
                Result<WorkspaceDto>.Success(new WorkspaceDto(
                    Guid.NewGuid(), "Mocked", "mocked", null, false, "Free", null, null, null, false, 0, DateTime.UtcNow, null, 1)));
            MockWorkspaceHandler<GetWorkspaceDashboardQuery, Result<WorkspaceDashboardDto>>(services,
                Result<WorkspaceDashboardDto>.Success(new WorkspaceDashboardDto(Guid.NewGuid(), "Mocked", 1, 0, 0, 0, false)));
            MockWorkspaceHandler<UpdateWorkspaceProfileCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ChangeWorkspaceSlugCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveWorkspaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RestoreWorkspaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetWorkspaceMembersQuery, Result<CursorPage<WorkspaceMemberDto>>>(services,
                Result<CursorPage<WorkspaceMemberDto>>.Success(new CursorPage<WorkspaceMemberDto>([], null)));
            MockWorkspaceHandler<InviteMemberCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<InviteMembersCommand, Result<MemberInvitationBatchResultDto>>(services,
                Result<MemberInvitationBatchResultDto>.Success(new MemberInvitationBatchResultDto([])));
            MockWorkspaceHandler<UpdateMemberRoleCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RemoveMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetWorkspaceInvitationsQuery, Result<CursorPage<WorkspaceInvitationDto>>>(services,
                Result<CursorPage<WorkspaceInvitationDto>>.Success(new CursorPage<WorkspaceInvitationDto>([], null)));
            MockWorkspaceHandler<GetUserPendingInvitationsQuery, Result<List<UserPendingInvitationDto>>>(services,
                Result<List<UserPendingInvitationDto>>.Success(new List<UserPendingInvitationDto>()));
            MockWorkspaceHandler<AcceptInvitationCommand, Result<AcceptInvitationResultDto>>(services,
                Result<AcceptInvitationResultDto>.Success(new AcceptInvitationResultDto("test-slug", Guid.NewGuid())));
            MockWorkspaceHandler<GetBootstrapQuery, Result<BootstrapResult>>(services,
                Result<BootstrapResult>.Success(CreateBootstrapResult()));
            MockWorkspaceHandler<GetCurrentUserQuery, Result<UserDto>>(services,
                Result<UserDto>.Success(CreateUserDto()));
            MockWorkspaceHandler<LogoutCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ForgotPasswordCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<LoginCommand, Result<AuthResult>>(services,
                Result<AuthResult>.Success(CreateAuthResult()));
            MockWorkspaceHandler<UpdateProfileCommand, Result<UserDto>>(services,
                Result<UserDto>.Success(CreateUserDto()));
            MockWorkspaceHandler<GetAccountPreferencesQuery, Result<AccountPreferencesDto>>(services,
                Result<AccountPreferencesDto>.Success(new AccountPreferencesDto("en", "Asia/Tokyo", "dark", 2)));
            MockWorkspaceHandler<UpdateAccountPreferencesCommand, Result<AccountPreferencesDto>>(services,
                Result<AccountPreferencesDto>.Success(new AccountPreferencesDto("en", "Asia/Tokyo", "light", 3)));
            MockWorkspaceHandler<GetAccountSecuritySummaryQuery, Result<AccountSecuritySummaryDto>>(services,
                Result<AccountSecuritySummaryDto>.Success(new AccountSecuritySummaryDto(
                    DateTimeOffset.UnixEpoch, true, null,
                    new Notrelix.Application.Features.Identity.Mfa.DTOs.MfaStatusDto(false, null, false, 0), 1, ["Google"])));
            MockWorkspaceHandler<StartOAuthLoginCommand, Result<OAuthLoginStartResult>>(services,
                Result<OAuthLoginStartResult>.Success(new OAuthLoginStartResult("https://accounts.google.com/o/oauth2/auth?test=true")));
            MockWorkspaceHandler<CompleteOAuthLoginCommand, Result<AuthResult>>(services,
                Result<AuthResult>.Success(CreateAuthResult()));
            MockWorkspaceHandler<Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn.StartSsoSignInCommand,
                Result<Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn.SsoStartResult>>(services,
                Result<Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn.SsoStartResult>.Success(
                    new Notrelix.Application.Features.Identity.Sso.Commands.StartSsoSignIn.SsoStartResult("https://login.acme.example/authorize?test=true")));
            MockWorkspaceHandler<Notrelix.Application.Features.Identity.Sso.Commands.CompleteSsoSignIn.CompleteSsoSignInCommand,
                Result<Notrelix.Application.Features.Identity.Sso.Commands.CompleteSsoSignIn.SsoSignInResult>>(services,
                Result<Notrelix.Application.Features.Identity.Sso.Commands.CompleteSsoSignIn.SsoSignInResult>.Success(
                    new Notrelix.Application.Features.Identity.Sso.Commands.CompleteSsoSignIn.SsoSignInResult(CreateAuthResult(), null)));
            MockWorkspaceHandler<InvitationByToken.GetInvitationByTokenQuery, Result<InvitationByToken.InvitationPreviewDto>>(services,
                Result<InvitationByToken.InvitationPreviewDto>.Success(new InvitationByToken.InvitationPreviewDto(
                    "valid", "Inviter", "Test Workspace", "Member", null, null, null, new DateOnly(2030, 1, 1), "test@test.com", false)));
            MockWorkspaceHandler<Notrelix.Application.Features.Workspaces.Invitations.Commands.DeclineInvitationByToken.DeclineInvitationByTokenCommand, Result>(
                services, Result.Success());
            MockWorkspaceHandler<Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitationWithRegistration.AcceptInvitationWithRegistrationCommand,
                Result<Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitationWithRegistration.AcceptInvitationWithRegistrationDto>>(services,
                Result<Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitationWithRegistration.AcceptInvitationWithRegistrationDto>.Success(
                    new(new Notrelix.Application.Features.Workspaces.Invitations.Commands.AcceptInvitation.AcceptInvitationResultDto("test", Guid.NewGuid()),
                        false, new Notrelix.Application.Features.Identity.Public.InvitedRegistration.InvitedUserRegistration(Guid.NewGuid(), "t@t.com", "T", "a", "r", DateTime.UtcNow.AddHours(1)))));
            MockWorkspaceHandler<Notrelix.Application.Features.Identity.Auth.Queries.IdentifySignIn.IdentifySignInQuery,
                Result<Notrelix.Application.Features.Identity.Auth.Queries.IdentifySignIn.SignInMethodDto>>(services,
                Result<Notrelix.Application.Features.Identity.Auth.Queries.IdentifySignIn.SignInMethodDto>.Success(
                    new Notrelix.Application.Features.Identity.Auth.Queries.IdentifySignIn.SignInMethodDto("password", null)));
            MockWorkspaceHandler<ConnectCalendarCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<DisconnectCalendarCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<HandleCalendarWebhookCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<CreateWorkspaceCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UnarchiveWorkspaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteWorkspaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<TransferOwnershipCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetAccountWorkspacesQuery, Result<List<WorkspaceDto>>>(services,
                Result<List<WorkspaceDto>>.Success(new List<WorkspaceDto>()));
            MockWorkspaceHandler<ResolveSlugQuery, Result<WorkspaceDto>>(services,
                Result<WorkspaceDto>.Success(new WorkspaceDto(
                    Guid.NewGuid(), "Mocked", "mocked", null, false, "Free", null, null, null, false, 0, DateTime.UtcNow, null, 1)));
            MockWorkspaceHandler<GetWorkspaceSettingsQuery, Result<WorkspaceSettingsDto>>(services,
                Result<WorkspaceSettingsDto>.Success(new WorkspaceSettingsDto(false, false, false, "Member", 7, null)));
            MockWorkspaceHandler<GetWorkspaceTeamsExtQuery, Result<WorkspaceTeamsExtDto>>(services,
                Result<WorkspaceTeamsExtDto>.Success(new WorkspaceTeamsExtDto([], [], [])));
            MockWorkspaceHandler<GetSpaceMembersExtraQuery, Result<SpaceMembersExtraDto>>(services,
                Result<SpaceMembersExtraDto>.Success(new SpaceMembersExtraDto(new SpaceMembersExtraSummaryDto(0, 0, 0, 0), [], [], [])));
            MockWorkspaceHandler<GetSpaceOverviewQuery, Result<SpaceOverviewDto>>(services,
                Result<SpaceOverviewDto>.Success(new SpaceOverviewDto(0, [], 0, [], 0, [], [], [], [],
                    new SpaceOverviewAccessDto([], new SpaceOverviewRoleDto(0, []), new SpaceOverviewRoleDto(0, []), []))));
            MockWorkspaceHandler<CommandSearchQuery, Result<CommandSearchDto>>(services,
                Result<CommandSearchDto>.Success(new CommandSearchDto([], [], [], [])));
            MockWorkspaceHandler<CheckWorkspaceSlugQuery, Result<WorkspaceSlugCheckDto>>(services,
                Result<WorkspaceSlugCheckDto>.Success(new WorkspaceSlugCheckDto("free", null)));
            MockWorkspaceHandler<GetOnboardingDraftQuery, Result<OnboardingDraftResponseDto>>(services,
                Result<OnboardingDraftResponseDto>.Success(new OnboardingDraftResponseDto(null)));
            MockWorkspaceHandler<SaveOnboardingDraftCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ClearOnboardingDraftCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetGettingStartedQuery, Result<GettingStartedDto>>(services,
                Result<GettingStartedDto>.Success(new GettingStartedDto(false, [])));
            MockWorkspaceHandler<DismissGettingStartedCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetWorkspaceSecurityExtQuery, Result<WorkspaceSecurityExtDto>>(services,
                Result<WorkspaceSecurityExtDto>.Success(new WorkspaceSecurityExtDto(0, null, null, null)));
            MockWorkspaceHandler<UpdateWorkspaceSettingsCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<AddMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<SuspendMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ActivateMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeclineInvitationCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ChangeInvitationRoleCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<CreateSpaceCommand, Result<Guid>>(services, Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<GetWorkspaceSpacesQuery, Result<CursorPage<SpaceDto>>>(services,
                Result<CursorPage<SpaceDto>>.Success(new CursorPage<SpaceDto>([], null)));
            MockWorkspaceHandler<GetSpaceQuery, Result<SpaceDto>>(services,
                Result<SpaceDto>.Success(new SpaceDto(Guid.NewGuid(), "Mocked", null, "Workspace", "Folder", false, DateTime.UtcNow)));
            MockWorkspaceHandler<RenameSpaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UpdateSpaceDescriptionCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ChangeSpaceVisibilityCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ChangeSpaceTypeCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveSpaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UnarchiveSpaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteSpaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RestoreSpaceCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<CreateTeamCommand, Result<Guid>>(services, Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<GetWorkspaceTeamsQuery, Result<CursorPage<TeamDto>>>(services,
                Result<CursorPage<TeamDto>>.Success(new CursorPage<TeamDto>([], null)));
            MockWorkspaceHandler<GetTeamQuery, Result<TeamDto>>(services,
                Result<TeamDto>.Success(new TeamDto(Guid.NewGuid(), "Mocked", null, "Active", 0, 1, DateTime.UtcNow)));
            MockWorkspaceHandler<GetTeamMembersQuery, IReadOnlyList<TeamMemberDto>>(services, new List<TeamMemberDto>());
            MockWorkspaceHandler<RenameTeamCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UpdateTeamDescriptionCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<AddTeamMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RemoveTeamMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ChangeTeamMemberRoleCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveTeamCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UnarchiveTeamCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteTeamCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RestoreTeamCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RegisterCommand, Result>(services, Result.Success());

            // ── WorkManagement handler mocks ──
            // Boards
            MockWorkspaceHandler<CreateBoardInWorkspaceCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UpdateBoardCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveBoardCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UnarchiveBoardCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<AddBoardMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RemoveBoardMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetBoardQuery, Result<BoardDto>>(services,
                Result<BoardDto>.Success(new BoardDto(
                    Guid.NewGuid(), Guid.NewGuid(), "Test Board", null, "default",
                    "Workspace", false, 0, 0, DateTime.UtcNow, 1)));
            MockWorkspaceHandler<GetBoardsQuery, Result<List<BoardDto>>>(services,
                Result<List<BoardDto>>.Success(new List<BoardDto>()));
            MockWorkspaceHandler<GetFullBoardQuery, Result<FullBoardDto>>(services,
                Result<FullBoardDto>.Success(new FullBoardDto(
                    Guid.NewGuid(), Guid.NewGuid(), "Test Board", null, "default",
                    "Workspace", new List<BoardFieldDto>(), new List<BoardGroupDto>(),
                    new List<BoardMemberDto>(), 1)));
            MockWorkspaceHandler<GetBoardMembersQuery, Result<List<BoardMemberDto>>>(services,
                Result<List<BoardMemberDto>>.Success(new List<BoardMemberDto>()));
            MockWorkspaceHandler<GetBoardsBySlugQuery, Result<List<BoardDto>>>(services,
                Result<List<BoardDto>>.Success(new List<BoardDto>()));
            // Board fields
            MockWorkspaceHandler<CreateBoardFieldCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UpdateBoardFieldCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteBoardFieldCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<GetBoardSchemaQuery, BoardSchemaDto>(services,
                new BoardSchemaDto(Guid.NewGuid(), "Test Board", null,
                    new List<BoardFieldSchemaDto>(), new List<BoardGroupSchemaDto>(), 1));
            // Board groups
            MockWorkspaceHandler<CreateBoardGroupCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UpdateBoardGroupCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveBoardGroupCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UnarchiveBoardGroupCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DuplicateBoardGroupCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            // Board items
            MockWorkspaceHandler<CreateBoardItemCommand, BoardItemSlimDto>(services,
                new BoardItemSlimDto(Guid.NewGuid(), Guid.NewGuid(), "Test Item", "a0",
                    new List<Guid>(), new List<Guid>(), 1));
            MockWorkspaceHandler<GetBoardItemsQuery, List<BoardItemSlimDto>>(services,
                new List<BoardItemSlimDto>());
            MockWorkspaceHandler<GetBoardItemQuery, Result<BoardItemDto>>(services,
                Result<BoardItemDto>.Success(new BoardItemDto(
                    Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
                    "Test Item", new List<BoardItemMemberDto>(), new List<BoardItemLabelDto>(),
                    new List<ChecklistDto>(), 0, 0, "a0", DateTime.UtcNow, null, 1)));
            MockWorkspaceHandler<UpdateBoardItemCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ArchiveBoardItemCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DuplicateBoardItemCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<MoveBoardItemCommand, BoardItemSlimDto>(services,
                new BoardItemSlimDto(Guid.NewGuid(), Guid.NewGuid(), "Test Item", "a0",
                    new List<Guid>(), new List<Guid>(), 1));
            MockWorkspaceHandler<UpdateBoardItemFieldValueCommand, BoardItemSlimDto>(services,
                new BoardItemSlimDto(Guid.NewGuid(), Guid.NewGuid(), "Test Item", "a0",
                    new List<Guid>(), new List<Guid>(), 1));
            MockWorkspaceHandler<UpdateBoardItemFieldValuesCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<AssignBoardItemMemberCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UnassignBoardItemMemberCommand, Result>(services, Result.Success());
            // Board views
            MockWorkspaceHandler<GetBoardViewQuery, Result<object>>(services,
                Result<object>.Success(new { type = "Table", config = "{}" }));
            MockWorkspaceHandler<CreateBoardViewCommand, BoardViewDto>(services,
                new BoardViewDto(Guid.NewGuid(), Guid.NewGuid(), "Test View", "Table", "{}", true));
            MockWorkspaceHandler<SaveBoardViewCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<UpdateBoardViewConfigCommand, BoardViewDto>(services,
                new BoardViewDto(Guid.NewGuid(), Guid.NewGuid(), "Test View", "Table", "{}", true));
            MockWorkspaceHandler<DeleteBoardViewCommand, Result>(services, Result.Success());
            // Labels
            MockWorkspaceHandler<CreateLabelCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<GetLabelsQuery, Result<List<BoardItemLabelDto>>>(services,
                Result<List<BoardItemLabelDto>>.Success(new List<BoardItemLabelDto>()));
            MockWorkspaceHandler<UpdateLabelCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteLabelCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<AddLabelToBoardItemCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<RemoveLabelFromBoardItemCommand, Result>(services, Result.Success());
            // Checklists
            MockWorkspaceHandler<GetChecklistsQuery, Result<List<ChecklistDto>>>(services,
                Result<List<ChecklistDto>>.Success(new List<ChecklistDto>()));
            MockWorkspaceHandler<CreateChecklistCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UpdateChecklistCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteChecklistCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<CreateChecklistItemCommand, Result<Guid>>(services,
                Result<Guid>.Success(Guid.NewGuid()));
            MockWorkspaceHandler<UpdateChecklistItemCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<DeleteChecklistItemCommand, Result>(services, Result.Success());
            MockWorkspaceHandler<ToggleChecklistItemCommand, Result>(services, Result.Success());

            services.AddAuthentication(defaultScheme: "Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });

            // Production registers the composite NotrelixAuth policy scheme as
            // the default authenticate/challenge scheme. The test host runs
            // after that registration, so a plain AddAuthentication override
            // does not win. PostConfigure runs after every Configure action
            // regardless of registration order, guaranteeing the test scheme.
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            });
        });
    }

    /// <summary>
    /// Creates a client that automatically sends an Idempotency-Key header.
    /// Idempotent endpoints are marked with WithIdempotencyKey() and reject
    /// requests without the header; contract tests unrelated to idempotency use
    /// this default. Tests asserting the idempotency header contract itself must
    /// build a client from <see cref="WebApplicationFactory{TEntryPoint}.Server"/>
    /// and control the header explicitly.
    /// </summary>
    public new HttpClient CreateClient()
    {
        var client = base.CreateClient();
        client.DefaultRequestHeaders.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return client;
    }

    public HttpClient CreateAuthenticatedClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Auth", "true");
        return client;
    }

    private static void MockWorkspaceHandler<TRequest, TResponse>(IServiceCollection services, TResponse result)
        where TRequest : IRequest<TResponse>
        where TResponse : class?
    {
        services.RemoveAll<IRequestHandler<TRequest, TResponse>>();
        services.AddScoped<IRequestHandler<TRequest, TResponse>>(_ =>
        {
            var handler = new Mock<IRequestHandler<TRequest, TResponse>>();
            handler.Setup(h => h.Handle(It.IsAny<TRequest>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(result);
            return handler.Object;
        });
    }

    private static UserDto CreateUserDto() => new()
    {
        Id = Guid.NewGuid(),
        Email = "test@test.com",
        Name = "Test User"
    };

    private static AuthResult CreateAuthResult() => new()
    {
        AccessToken = "test-token",
        RefreshToken = "test-refresh-token",
        ExpiresAt = DateTime.UtcNow.AddHours(1),
        User = CreateUserDto()
    };

    private static BootstrapResult CreateBootstrapResult() => new()
    {
        User = CreateUserDto(),
        Workspaces = new List<WorkspaceInfo>(),
        PersonalWorkspace = new PersonalWorkspaceStatus { Status = "none" }
    };
}

internal sealed class InMemoryActorLookupService : IActorLookupService
{
    private readonly Notrelix.Infrastructure.Data.ApplicationDbContext _context;

    public InMemoryActorLookupService(Notrelix.Infrastructure.Data.ApplicationDbContext context) => _context = context;

    public async Task<ActorSnapshot?> FindAsync(Guid userId, CancellationToken ct) =>
        (await FindManyAsync([userId], ct)).FirstOrDefault();

    public async Task<IReadOnlyList<ActorSnapshot>> FindManyAsync(IReadOnlyList<Guid> userIds, CancellationToken ct) =>
        await _context.Users
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new ActorSnapshot(u.Id, u.Name, u.Avatar))
            .ToListAsync(ct);
}

internal sealed class InMemoryAvatarStorageKeyReadPort : Notrelix.Application.Features.Identity.Profiles.Ports.IAvatarStorageKeyReadPort
{
    private readonly Notrelix.Infrastructure.Data.ApplicationDbContext _context;

    public InMemoryAvatarStorageKeyReadPort(Notrelix.Infrastructure.Data.ApplicationDbContext context) => _context = context;

    public Task<string?> FindAsync(Guid ownerId, CancellationToken cancellationToken) =>
        _context.Users.Where(u => u.Id == ownerId).Select(u => u.AvatarStorageKey).FirstOrDefaultAsync(cancellationToken);
}
