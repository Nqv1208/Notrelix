using Notrelix.Application.Features.Documents.Collab.Commands.AppendCollabUpdate;
using Notrelix.Application.Features.Documents.Collab.Commands.ProjectCollabDocument;
using Notrelix.Application.Features.Documents.Collab.Commands.AuthorizeCollabSession;
using Notrelix.Application.Features.Documents.Collab.Commands.EnableLiveEditing;
using Notrelix.Application.Features.Documents.Collab.Commands.IssueCollabTicket;
using Notrelix.Application.Features.Documents.Collab.Commands.StoreCollabSnapshot;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabSnapshot;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabState;
using Notrelix.Application.Features.Documents.Collab.Queries.GetCollabUpdates;
using Notrelix.Application.Features.Documents.Collab.Queries.ResolveCollabAccess;
using Notrelix.Application.Features.Documents.Blocks.Commands.BatchUpdateBlocks;
using Notrelix.Application.Features.Documents.Blocks.Commands.CreateBlock;
using Notrelix.Application.Features.Documents.Blocks.Commands.DeleteBlock;
using Notrelix.Application.Features.Documents.Blocks.Commands.ReorderBlocks;
using Notrelix.Application.Features.Documents.Blocks.Commands.UpdateBlock;
using Notrelix.Application.Features.Documents.Blocks.Queries.GetPageBlocks;
using Notrelix.Application.Features.Documents.Pages.Commands.ArchivePage;
using Notrelix.Application.Features.Documents.Pages.Commands.DeletePage;
using Notrelix.Application.Features.Documents.Pages.Commands.MovePage;
using Notrelix.Application.Features.Documents.Pages.Commands.MovePageToSpace;
using Notrelix.Application.Features.Documents.Pages.Commands.PublishPage;
using Notrelix.Application.Features.Documents.Pages.Commands.RestorePage;
using Notrelix.Application.Features.Documents.Pages.Commands.SetPageDeadline;
using Notrelix.Application.Features.Documents.Pages.Queries.AuthorizePageRealtimeSubscription;
using Notrelix.Application.Features.Documents.Pages.Queries.GetPage;
using Notrelix.Application.Features.Documents.Pages.Queries.GetPageBacklinks;
using Notrelix.Application.Features.Documents.Pages.Queries.GetPageBreadcrumb;
using Notrelix.Application.Features.Documents.Versions.Commands.CreatePageVersion;
using Notrelix.Application.Features.Documents.Versions.Commands.RestorePageVersion;
using Notrelix.Application.Features.Documents.Versions.Queries.GetPageVersion;
using Notrelix.Application.Features.Documents.Versions.Queries.ListPageVersions;
using Notrelix.Application.Features.Documents.Pages.Commands.UpdatePage;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>
/// Every source that gives access to a Board or Page grants a level, and the
/// engine enforces the action threshold of that level (GOV-027 table: Viewer
/// reads, Commenter also comments, Editor does every other Board/Page action,
/// Manager also manages permissions and archives Pages) whatever the source:
/// explicit User/Team grant, board membership, Space role, Workspace default.
/// A Workspace Guest is capped at Viewer whatever the source. The reported
/// effective level equals what the engine enforces.
/// </summary>
public sealed class ResourceLevelEnforcementMatrixTests
{
    private const string Board = "work-management.board";
    private const string Page = "documents.page";

    private static readonly AccessPolicyEngine Engine = new();

    private static readonly ExecutionContextSnapshot Context = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null,
        ApplicationPrincipalKind.Authenticated, ApplicationScopeKind.Resource, "test");

    private static readonly RequestDescriptor Descriptor = new(
        typeof(Probe), ApplicationRequestKind.Query, ApplicationPrincipalKind.Authenticated,
        ApplicationScopeKind.Resource, ApplicationDataAccessKind.Read,
        new AccessRequirements(true, false, false, false), false, false);

    /// <summary>Representative Board actions and the level each requires.</summary>
    private static readonly (PermissionAction Action, int Required)[] BoardActions =
    [
        (PermissionAction.ViewBoard, 1),
        (PermissionAction.CreateComment, 2),
        (PermissionAction.UpdateItem, 3),
        (PermissionAction.CreateItem, 3),
        (PermissionAction.CreateField, 3),
        // Managing the Board needs Manager (Editors only edit content).
        (PermissionAction.ManageBoard, 4),
        (PermissionAction.ManageBoardPermission, 4),
    ];

    private static readonly (PermissionAction Action, int Required)[] PageActions =
    [
        (PermissionAction.ViewPage, 1),
        (PermissionAction.CreateComment, 2),
        (PermissionAction.UpdatePage, 3),
        (PermissionAction.ManageBoard, 3),
        (PermissionAction.ManagePagePermission, 4),
        // Trash and restore are Editor level; deleting for good needs Manager.
        (PermissionAction.ArchivePage, 3),
        (PermissionAction.DeletePage, 4),
    ];

    public static TheoryData<string, string, int> BoardSources() => new()
    {
        // source, workspace role, expected level (1 Viewer .. 4 Manager)
        { "explicit Viewer on a Private board", "Member", 1 },
        { "explicit Commenter on a Private board", "Member", 2 },
        { "explicit Editor on a Private board", "Member", 3 },
        { "explicit Manager on a Private board", "Member", 4 },
        { "board Observer", "Member", 1 },
        { "board Guest role", "Member", 1 },
        { "board Member", "Member", 3 },
        { "board Admin", "Member", 4 },
        { "board Owner", "Member", 4 },
        { "Space Viewer", "Member", 1 },
        { "Space Member", "Member", 3 },
        { "Space Admin", "Member", 4 },
        { "open Space default", "Member", 3 },
        { "workspace Admin in a Space", "Admin", 4 },
        { "workspace default, unplaced", "Member", 3 },
        { "workspace Admin, unplaced", "Admin", 3 },
        { "explicit Viewer in a Space where the caller is Space Member", "Member", 3 },
        { "workspace Owner", "Owner", 5 },
        { "guest with explicit Manager", "Guest", 1 },
        { "guest board Admin", "Guest", 1 },
        { "guest Space Admin", "Guest", 1 },
        { "guest with explicit Commenter", "Guest", 1 },
    };

    [Theory]
    [MemberData(nameof(BoardSources))]
    public void BoardActions_AreAllowedExactlyFromTheSourceLevel(string source, string role, int level)
    {
        var facts = BoardFacts(source, role);

        foreach (var (action, required) in BoardActions)
        {
            var decision = Engine.Evaluate(Descriptor, Context, facts, new Probe(action, Board));
            decision.Kind.Should().Be(level >= required ? AccessDecisionKind.Allowed : AccessDecisionKind.Forbidden,
                $"{source} ({LevelName(level)}) → {action}");
        }

        AccessPolicyEngine.EvaluateEffectiveBoardAccess(facts).Level.Should().Be(LevelName(level),
            $"the reported level of {source} must be the enforced level");
    }

    public static TheoryData<string, string, int> PageSources() => new()
    {
        { "explicit Viewer on a Private page", "Member", 1 },
        { "explicit Commenter on a Private page", "Member", 2 },
        { "explicit Editor on a Private page", "Member", 3 },
        { "explicit Manager on a Private page", "Member", 4 },
        { "Space Viewer", "Member", 1 },
        { "Space Member", "Member", 3 },
        { "workspace default, unplaced", "Member", 3 },
        { "guest with explicit Manager", "Guest", 1 },
    };

    [Theory]
    [MemberData(nameof(PageSources))]
    public void PageActions_AreAllowedExactlyFromTheSourceLevel(string source, string role, int level)
    {
        var facts = PageFacts(source, role);

        foreach (var (action, required) in PageActions)
        {
            var decision = Engine.Evaluate(Descriptor, Context, facts, new Probe(action, Page));
            decision.Kind.Should().Be(level >= required ? AccessDecisionKind.Allowed : AccessDecisionKind.Forbidden,
                $"{source} ({LevelName(level)}) → {action}");
        }
    }

    [Fact]
    public void EveryPageRequest_IsAllowedExactlyFromTheLevelOfItsAction()
    {
        var page = Guid.NewGuid();
        var block = Guid.NewGuid();
        var version = Guid.NewGuid();
        var requests = new (IRequirePermission Request, PermissionAction Action)[]
        {
            (new GetPageQuery(page), PermissionAction.ViewPage),
            (new GetPageBlocksQuery(page), PermissionAction.ViewPage),
            (new GetPageBacklinksQuery(page), PermissionAction.ViewPage),
            (new AuthorizePageRealtimeSubscriptionQuery(page), PermissionAction.ViewPage),
            (new GetPageBreadcrumbQuery(page), PermissionAction.ViewPage),
            (new GetPageVersionQuery(page, version), PermissionAction.ViewPage),
            (new ListPageVersionsQuery(page), PermissionAction.ViewPage),
            (new CreateBlockCommand(page, null, "paragraph", null, null, null, null), PermissionAction.UpdatePage),
            (new UpdateBlockCommand(page, block, null, null, null, 1), PermissionAction.UpdatePage),
            (new DeleteBlockCommand(page, block, 1), PermissionAction.UpdatePage),
            (new ReorderBlocksCommand(page, []), PermissionAction.UpdatePage),
            (new BatchUpdateBlocksCommand(page, []), PermissionAction.UpdatePage),
            (new CreatePageVersionCommand(page, "Named"), PermissionAction.UpdatePage),
            (new RestorePageVersionCommand(page, version, []), PermissionAction.UpdatePage),
            (new UpdatePageCommand(page, "Renamed", 1), PermissionAction.UpdatePage),
            (new MovePageCommand(page, null, 1), PermissionAction.UpdatePage),
            (new MovePageToSpaceCommand(page, null, 1), PermissionAction.UpdatePage),
            (new ArchivePageCommand(page), PermissionAction.ArchivePage),
            (new RestorePageCommand(page), PermissionAction.ArchivePage),
            (new DeletePageCommand(page), PermissionAction.DeletePage),
            (new SetPageDeadlineCommand(page, null), PermissionAction.ManageBoard),
            (new PublishPageCommand(page), PermissionAction.ManageBoard),
            (new IssueCollabTicketCommand(page), PermissionAction.ViewPage),
            (new EnableLiveEditingCommand(page), PermissionAction.UpdatePage),
            // The collab server's calls run as the ticket's person; each gate is the one that person would meet on the page.
            (new AuthorizeCollabSessionCommand(page, 1, 1, "edit"), PermissionAction.ViewPage),
            (new ResolveCollabAccessQuery(page), PermissionAction.ViewPage),
            (new GetCollabStateQuery(page), PermissionAction.ViewPage),
            (new GetCollabSnapshotQuery(page, 1), PermissionAction.ViewPage),
            (new GetCollabUpdatesQuery(page, 1, 0), PermissionAction.ViewPage),
            (new AppendCollabUpdateCommand(page, 1, [1], [Guid.NewGuid()]), PermissionAction.UpdatePage),
            // Compaction changes no content, and the last person to leave may be a viewer, so storing is a view-level gate.
            (new StoreCollabSnapshotCommand(page, 1, 0, [1]), PermissionAction.ViewPage),
            (new ProjectCollabDocumentCommand(page, 1, 1, []), PermissionAction.UpdatePage),
        };

        // The level each action needs on a page: Viewer reads, Editor edits and trashes, Manager deletes for good.
        var required = new Dictionary<PermissionAction, int>
        {
            [PermissionAction.ViewPage] = 1,
            [PermissionAction.UpdatePage] = 3,
            [PermissionAction.ArchivePage] = 3,
            [PermissionAction.ManageBoard] = 3,
            [PermissionAction.DeletePage] = 4,
        };
        var levels = new (int Level, AccessFacts Facts)[]
        {
            (1, PageFacts("explicit Viewer on a Private page", "Member")),
            (3, PageFacts("explicit Editor on a Private page", "Member")),
            (4, PageFacts("explicit Manager on a Private page", "Member")),
        };

        foreach (var (request, action) in requests)
        {
            request.Action.Should().Be(action, $"{request.GetType().Name} is gated by {action}");
            foreach (var (level, facts) in levels)
            {
                var decision = Engine.Evaluate(Descriptor, Context, facts, request);
                decision.Kind.Should().Be(level >= required[action] ? AccessDecisionKind.Allowed : AccessDecisionKind.Forbidden,
                    $"{request.GetType().Name} ({LevelName(level)}) → {action}");
            }
        }

        // Every page-scoped Documents request is in the matrix, so a new one cannot skip the check unnoticed.
        var pageScoped = typeof(UpdatePageCommand).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract
                && t.Namespace?.StartsWith("Notrelix.Application.Features.Documents", StringComparison.Ordinal) == true
                && typeof(IResourceScopedRequest).IsAssignableFrom(t)
                && typeof(IRequirePermission).IsAssignableFrom(t))
            .ToHashSet();
        pageScoped.Should().BeEquivalentTo(requests.Select(r => r.Request.GetType()).ToHashSet(),
            "every page request of Documents is covered by the matrix");
    }

    [Fact]
    public void Rename_IsGatedAsEditing_SoAnEditorCanRenameAndAViewerCannot()
    {
        // A page rename is the UpdatePage command (the same right as editing its content), not a board action.
        var rename = new UpdatePageCommand(Guid.NewGuid(), "Renamed plan", 1);
        rename.Action.Should().Be(PermissionAction.UpdatePage);

        Engine.Evaluate(Descriptor, Context, PageFacts("explicit Editor on a Private page", "Member"), new Probe(rename.Action, Page)).Kind
            .Should().Be(AccessDecisionKind.Allowed, "an Editor renames the page");
        Engine.Evaluate(Descriptor, Context, PageFacts("explicit Viewer on a Private page", "Member"), new Probe(rename.Action, Page)).Kind
            .Should().Be(AccessDecisionKind.Forbidden, "a Viewer cannot rename the page");
    }

    [Fact]
    public void Guest_WithAManagerGrant_CannotGrantOrManagePermissions()
    {
        var facts = BoardFacts("guest with explicit Manager", "Guest");

        Engine.Evaluate(Descriptor, Context, facts, new GrantProbe(Board, RequestedRank: 3)).Kind
            .Should().Be(AccessDecisionKind.Forbidden, "granting is a ManageBoardPermission action, denied to a Guest (GOV-030)");
    }

    [Fact]
    public void VisibilityIsUnchanged_NoAccessIsStillNotFound()
    {
        Engine.Evaluate(Descriptor, Context, Facts("Member", audience: "Private"), new Probe(PermissionAction.ViewBoard, Board)).Kind
            .Should().Be(AccessDecisionKind.NotFound);
        Engine.Evaluate(Descriptor, Context, Facts("Guest"), new Probe(PermissionAction.UpdateItem, Board)).Kind
            .Should().Be(AccessDecisionKind.NotFound, "a Guest without explicit access cannot see an unplaced board");
        Engine.Evaluate(Descriptor, Context, Facts("Member", spaceId: Guid.NewGuid()), new Probe(PermissionAction.ManageBoard, Board)).Kind
            .Should().Be(AccessDecisionKind.NotFound, "no Space access, no entry");
    }

    private static AccessFacts BoardFacts(string source, string role) => source switch
    {
        "explicit Viewer on a Private board" => Facts(role, audience: "Private", explicitRank: 1),
        "explicit Commenter on a Private board" => Facts(role, audience: "Private", explicitRank: 2),
        "explicit Editor on a Private board" => Facts(role, audience: "Private", explicitRank: 3),
        "explicit Manager on a Private board" => Facts(role, audience: "Private", explicitRank: 4),
        "board Observer" => Facts(role, audience: "Private", boardRole: "Observer"),
        "board Guest role" => Facts(role, audience: "Private", boardRole: "Guest"),
        "board Member" => Facts(role, audience: "Private", boardRole: "Member"),
        "board Admin" => Facts(role, audience: "Private", boardRole: "Admin"),
        "board Owner" => Facts(role, audience: "Private", boardRole: "Owner"),
        "Space Viewer" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Viewer"),
        "Space Member" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Member"),
        "Space Admin" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Admin"),
        "open Space default" => Facts(role, spaceId: Guid.NewGuid(), spaceIsOpen: true),
        "workspace Admin in a Space" => Facts(role, spaceId: Guid.NewGuid()),
        "workspace default, unplaced" => Facts(role),
        "workspace Admin, unplaced" => Facts(role),
        "explicit Viewer in a Space where the caller is Space Member" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Member", explicitRank: 1),
        "workspace Owner" => Facts(role, audience: "Private"),
        "guest with explicit Manager" => Facts(role, explicitRank: 4),
        "guest board Admin" => Facts(role, audience: "Private", boardRole: "Admin"),
        "guest Space Admin" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Admin"),
        "guest with explicit Commenter" => Facts(role, explicitRank: 2),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    private static AccessFacts PageFacts(string source, string role) => source switch
    {
        "explicit Viewer on a Private page" => Facts(role, audience: "Private", explicitRank: 1),
        "explicit Commenter on a Private page" => Facts(role, audience: "Private", explicitRank: 2),
        "explicit Editor on a Private page" => Facts(role, audience: "Private", explicitRank: 3),
        "explicit Manager on a Private page" => Facts(role, audience: "Private", explicitRank: 4),
        "Space Viewer" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Viewer"),
        "Space Member" => Facts(role, spaceId: Guid.NewGuid(), spaceRole: "Member"),
        "workspace default, unplaced" => Facts(role),
        "guest with explicit Manager" => Facts(role, explicitRank: 4),
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    private static string LevelName(int level) => level switch
    {
        >= 4 => "Manager",
        3 => "Editor",
        2 => "Commenter",
        _ => "Viewer",
    };

    private static AccessFacts Facts(
        string role,
        string audience = "Workspace",
        Guid? spaceId = null,
        string? spaceRole = null,
        bool spaceIsOpen = false,
        string? boardRole = null,
        int? explicitRank = null) => new(
        UserExists: true,
        EmailVerified: true,
        AccountExists: true,
        AccountMemberRole: "Member",
        WorkspaceExists: true,
        WorkspaceMemberRole: role,
        ResourceExists: true,
        ResourceAudience: audience,
        ResourceMemberRole: boardRole,
        HasExplicitResourcePermission: explicitRank is not null,
        PermissionRules: [],
        SubscriptionRequirementSatisfied: true,
        FeatureEnabled: true,
        ActiveResourcePermissionRank: explicitRank,
        TargetPermissionRank: null)
        {
            ResourceSpaceId = spaceId,
            SpaceExists = spaceId is not null,
            SpaceRole = spaceRole,
            SpaceIsOpen = spaceIsOpen,
        };

    private sealed record Probe(PermissionAction Action, string Kind) : IRequirePermission
    {
        public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create(Kind), Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
    }

    private sealed record GrantProbe(string Kind, int RequestedRank) : IRequirePermission, IRequireGrantPermission
    {
        public PermissionAction Action => PermissionAction.ManageBoardPermission;
        public ResourceRef? Resource => ResourceRef.Create(ResourceKind.Create(Kind), Guid.Parse("00000000-0000-0000-0000-0000000000b1"));
        public int RequestedPermissionRank => RequestedRank;
    }
}
