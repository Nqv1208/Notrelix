using System.Reflection;
using Notrelix.Domain.Common;

namespace Notrelix.Architecture.Tests;

public class OwnedEntityMutationVisibilityTests
{
    private static readonly Assembly DomainAssembly = typeof(AggregateRoot).Assembly;

    private static readonly HashSet<string> PublicMutationExceptions =
    [
        // ── Billing ──
        "Notrelix.Domain.Billing.Subscriptions.SubscriptionItem",
        "Notrelix.Domain.Billing.Plans.PlanPrice",
        "Notrelix.Domain.Billing.Plans.PlanLimit",
        // a checkout or portal operation has its own lifecycle (stored per request, settled by the billing worker); no aggregate owns it
        "Notrelix.Domain.Billing.Operations.BillingOperation",

        // ── Operators ── an operator command's ledger row (one per operation id) stores its first answer; no aggregate owns it
        "Notrelix.Domain.Operators.OperatorOperation",

        // ── Integrations ── a delivery log row has its own identity (the delivery id), no aggregate owns it, and the
        // dispatch consumer writes it as the attempts happen
        "Notrelix.Domain.Integrations.Webhooks.OutboundDeliveryLogEntry",

        // ── WorkManagement ── a reminder ledger row has its own lifecycle (one per Item and sender, no aggregate owns it)
        "Notrelix.Domain.WorkManagement.Items.BoardItemReminder",
        // a link row follows its source Item when the Item moves to another board (rehomed by that use case)
        "Notrelix.Domain.WorkManagement.Items.BoardItemLink",
        "Notrelix.Domain.WorkManagement.Items.BoardItemLabel",
        "Notrelix.Domain.WorkManagement.Items.BoardItemMember",

        // ── Governance ── a person's role assignment is its own row per workspace; archiving a role moves its
        // holders in several workspaces, so no single aggregate owns the move
        "Notrelix.Domain.Governance.Roles.MemberRoleAssignment",

        // ── Chat ── a pin has its own identity and lifecycle (one per message, listed per space); no aggregate owns it,
        // and the pin handlers and the delete of its message remove it through Remove, which raises the pin fact
        "Notrelix.Domain.Chat.Messages.Pin",
        // A reaction has its own identity (one per message, person and kind), listed per message; no aggregate owns it.
        "Notrelix.Domain.Chat.Messages.Reaction",

        // ── Analytics ──
        "Notrelix.Domain.Analytics.Dashboards.DashboardWidget",

        // ── Automation ──
        "Notrelix.Domain.Automation.Executions.AutomationExecutionStep",

        // ── Integration ──
        "Notrelix.Domain.Integrations.Sync.IntegrationSyncCursor",
        "Notrelix.Domain.Integrations.Calendar.CalendarEvent",
        "Notrelix.Domain.Integrations.Calendar.CalendarEventLink",

        // ── Governance ──
        "Notrelix.Domain.Governance.Permissions.FieldPermission",
        "Notrelix.Domain.Governance.Policies.WorkspacePolicy",

        // ── WorkManagement ──
        "Notrelix.Domain.WorkManagement.Relations.MirrorValueSnapshot",
        "Notrelix.Domain.WorkManagement.Checklists.ChecklistItem",
        "Notrelix.Domain.WorkManagement.Relations.BoardItemConnection",
        "Notrelix.Domain.WorkManagement.Boards.BoardMember",
        "Notrelix.Domain.WorkManagement.Boards.BoardSubscriber",
        "Notrelix.Domain.WorkManagement.Approvals.ApprovalStep",
        "Notrelix.Domain.WorkManagement.Forms.FormQuestion",
        "Notrelix.Domain.WorkManagement.Fields.FieldOption",
        "Notrelix.Domain.WorkManagement.Forms.FormSubmission",
        "Notrelix.Domain.WorkManagement.Items.BoardItemValue",

        // ── Collaboration ──
        "Notrelix.Domain.Collaboration.ReadStates.ResourceReadState",
        "Notrelix.Domain.Collaboration.Presence.PresenceSession",

        // ── Workspaces ──
        "Notrelix.Domain.Workspaces.Teams.TeamMember",
        // Personal onboarding state keyed by user (one row per user, replaced as a whole); not owned by any aggregate.
        "Notrelix.Domain.Workspaces.Onboarding.OnboardingDraft",

        // ── Accounts ──
        "Notrelix.Domain.Accounts.Regions.AccountRegion",
        "Notrelix.Domain.Accounts.Scim.ScimSyncRun",
        "Notrelix.Domain.Accounts.Scim.ScimUser",
    ];

    [Fact]
    public void OwnedEntity_ShouldNotHavePublicMutationMethods()
    {
        var violations = new List<string>();

        foreach (var type in DomainAssembly.GetTypes())
        {
            if (!IsOwnedEntity(type)) continue;

            var publicMethods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName)
                .Where(m => m.ReturnType == typeof(void))
                .Where(m => !ExcludedMethods.Contains(m.Name))
                .ToList();

            if (publicMethods.Count == 0) continue;

            if (type.FullName is not null && PublicMutationExceptions.Contains(type.FullName))
                continue;

            foreach (var method in publicMethods)
            {
                var paramStr = string.Join(", ", method.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"));
                violations.Add($"{type.FullName}.{method.Name}({paramStr})");
            }
        }

        violations.Should().BeEmpty(
            $"Owned entities ({violations.Count} found) should not expose public mutation methods. " +
            "Use internal or private methods that are invoked through the aggregate root. " +
            "Add genuinely independent owned entities to PublicMutationExceptions.");
    }

    private static bool IsOwnedEntity(Type type)
    {
        if (type is { IsClass: false, IsAbstract: true }) return false;
        if (type.Namespace is null) return false;
        if (!type.Namespace.StartsWith("Notrelix.Domain", StringComparison.Ordinal)) return false;

        if (typeof(AggregateRoot).IsAssignableFrom(type)) return false;
        if (typeof(ValueObject).IsAssignableFrom(type)) return false;

        return typeof(Entity).IsAssignableFrom(type);
    }

    private static readonly HashSet<string> ExcludedMethods =
    [
        "ToString",
        "Equals",
        "GetHashCode",
        "GetType",
    ];
}
