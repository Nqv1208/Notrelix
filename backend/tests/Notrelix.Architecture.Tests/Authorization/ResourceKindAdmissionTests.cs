using Notrelix.Domain.SharedKernel;

namespace Notrelix.Architecture.Tests;

/// <summary>
/// Admission checklist for a protected resource kind. A kind used by an Application
/// request is admitted on purpose: it is canonical (<c>context.resource</c>), its owning
/// context is known, and it is named in this inventory. A new kind literal fails here
/// until its owner adds it, which is the review moment for its actions, default policy
/// and Guest behaviour (the actions themselves are gated by PermissionActionInventoryTests
/// and WorkspaceRoleBaselineTests).
/// </summary>
public class ResourceKindAdmissionTests
{
    private static readonly string[] OwningContexts =
    [
        "accounts", "analytics", "automation", "billing", "chat", "collaboration", "documents",
        "governance", "integrations", "work-management", "workspaces",
    ];

    private static readonly string[] AdmittedKinds =
    [
        "accounts.account", "analytics.dashboard", "analytics.placement", "automation.rule",
        "billing.capability", "billing.plan", "chat.call", "chat.channel", "chat.channel-group",
        "chat.message", "chat.retention", "chat.space", "collaboration.attachment",
        "collaboration.comment", "documents.page", "documents.page-template", "governance.custom-role",
        "integrations.calendar-integration", "integrations.connection", "work-management.approval-request",
        "work-management.board", "work-management.board-field", "work-management.board-group",
        "work-management.board-item", "work-management.board-relation", "work-management.board-template",
        "work-management.board-view", "work-management.checklist", "work-management.checklist-item",
        "work-management.form", "work-management.form-submission", "work-management.label",
        "work-management.saved-filter", "workspaces.member", "workspaces.space", "workspaces.team",
        "workspaces.workspace", "workspaces.workspace-invitation", "workspaces.workspace-member",
    ];

    private static HashSet<string> KindsUsedByApplication()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "backend.slnx")))
            dir = Path.GetDirectoryName(dir);
        var root = Path.Combine(dir ?? throw new DirectoryNotFoundException("backend.slnx not found"), "src", "Notrelix.Application");

        var sep = Path.DirectorySeparatorChar;
        return Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "ResourceKind\\.(?:Create|TryCreate)\\(\"([^\"]+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
    }

    [Fact]
    public void EveryKindUsedByTheApplication_IsAdmittedInTheInventory()
    {
        var undeclared = KindsUsedByApplication().Except(AdmittedKinds).Order().ToList();

        undeclared.Should().BeEmpty(
            "a new resource kind needs its owning context, actions, default policy and guest behaviour decided, then a line in AdmittedKinds");
    }

    [Fact]
    public void AdmittedInventory_HasNoStaleKind()
    {
        AdmittedKinds.Except(KindsUsedByApplication()).Order().Should().BeEmpty(
            "remove a kind from the inventory when nothing uses it any more");
    }

    [Fact]
    public void EveryAdmittedKind_IsCanonicalAndOwnedByAKnownContext()
    {
        AdmittedKinds.Should().OnlyHaveUniqueItems();
        foreach (var kind in AdmittedKinds)
        {
            ResourceKind.TryCreate(kind, out _).Should().BeTrue($"'{kind}' must be a canonical context.resource kind");
            OwningContexts.Should().Contain(kind.Split('.')[0], $"'{kind}' must belong to a known owning context");
        }
    }
}
