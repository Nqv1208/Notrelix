using Notrelix.Application.Features.Governance.Authorization;
using Notrelix.Domain.Governance.Permissions;

namespace Notrelix.Application.Tests.Features.Governance;

/// <summary>
/// The Roles screen shows what each built-in role holds and seeds a new custom role from it, so the
/// catalog must carry the same cells the engine decides with.
/// </summary>
public sealed class PermissionCatalogBaselineTests
{
    private static readonly string[] Roles = ["Owner", "Admin", "Member", "Guest"];

    [Fact]
    public void EveryEntry_CarriesTheWorkspaceRoleBaseline()
    {
        foreach (var entry in PermissionCatalog.Entries)
        {
            var action = Enum.Parse<PermissionAction>(entry.Action);
            string[] cells = [entry.Baseline.Owner, entry.Baseline.Admin, entry.Baseline.Member, entry.Baseline.Guest];

            for (var i = 0; i < Roles.Length; i++)
            {
                var expected = WorkspaceRoleBaseline.Decide(Roles[i], action) switch
                {
                    BaselineDecision.Allow => "allow",
                    BaselineDecision.LevelBased => "level",
                    _ => "deny",
                };
                Assert.True(expected == cells[i], $"{entry.Action} for {Roles[i]}: expected {expected}, got {cells[i]}");
            }
        }
    }

    [Fact]
    public void Baseline_UsesOnlyTheThreeWireValues()
    {
        var values = PermissionCatalog.Entries
            .SelectMany(e => new[] { e.Baseline.Owner, e.Baseline.Admin, e.Baseline.Member, e.Baseline.Guest })
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(["allow", "deny", "level"], values);
    }

    [Fact]
    public void ReadAudit_IsHeldByOwnerAndAdminOnly()
    {
        Assert.True(PermissionCatalog.TryGet(nameof(PermissionAction.ReadAudit), out var entry));

        Assert.Equal(new PermissionBaseline("allow", "allow", "deny", "deny"), entry.Baseline);
    }
}
