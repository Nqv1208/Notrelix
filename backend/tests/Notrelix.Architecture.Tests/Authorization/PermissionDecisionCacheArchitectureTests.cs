namespace Notrelix.Architecture.Tests;

/// <summary>
/// An access decision is made from facts read at the source on every request: no cache sits between a
/// change (revoke, member removal, policy, Team) and the next decision, so a change is effective at once.
/// The projection table <c>ResourcePermissionInheritanceCacheEntry</c> is declared but nothing reads or writes
/// it; a cache on the decision path would first need the version-keyed invalidation of GOV-017 and its tests.
/// </summary>
public class PermissionDecisionCacheArchitectureTests
{
    private static string Src()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "backend.slnx")))
            dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir ?? throw new DirectoryNotFoundException("backend.slnx not found"), "src");
    }

    private static IEnumerable<string> Files(params string[] parts)
    {
        var sep = Path.DirectorySeparatorChar;
        return Directory.GetFiles(Path.Combine([Src(), .. parts]), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}Migrations{sep}"));
    }

    private static readonly string[] CacheTypes =
        ["IMemoryCache", "IDistributedCache", "HybridCache", "IRedisCacheService", "MemoryCache"];

    [Fact]
    public void TheDecisionPath_UsesNoCache()
    {
        var decisionPath = Files("Notrelix.Infrastructure", "Data", "Authz")
            .Concat(Files("Notrelix.Application", "Features", "Governance", "Authorization"))
            .Concat(Files("Notrelix.Application", "Common", "Behaviors").Where(f => Path.GetFileName(f).StartsWith("AccessControl")))
            .Concat(Files("Notrelix.Application", "Common", "Security"));

        var offenders = decisionPath
            .Where(f => CacheTypes.Any(t => File.ReadAllText(f).Contains(t)))
            .Select(Path.GetFileName)
            .ToList();

        offenders.Should().BeEmpty("access facts are read at the source on every request (GOV-017: no stale decision)");
    }

    [Fact]
    public void TheInheritanceProjectionTable_IsNeitherReadNorWritten()
    {
        var users = Files("Notrelix.Application")
            .Concat(Files("Notrelix.Infrastructure"))
            .Concat(Files("Notrelix.API"))
            .Where(f => File.ReadAllText(f).Contains(".PermissionCache"))
            .Select(Path.GetFileName)
            .ToList();

        users.Should().BeEmpty(
            "nothing may read the projection until it has version-keyed invalidation and a test that a revoke is effective at once");
    }
}
