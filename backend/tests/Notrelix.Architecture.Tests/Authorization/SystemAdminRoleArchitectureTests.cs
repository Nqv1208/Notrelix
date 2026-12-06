namespace Notrelix.Architecture.Tests;

/// <summary>
/// The platform-operator role <c>SystemAdmin</c> opens the outbox diagnostics under <c>/admin/outbox</c>
/// and nothing else. No production token path grants it: a tenant person, an API token and the operator
/// console token carry no role claim of that name, so no tenant user reaches those routes.
/// </summary>
public class SystemAdminRoleArchitectureTests
{
    private static IEnumerable<string> SourceFiles()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "backend.slnx")))
            dir = Path.GetDirectoryName(dir);
        var src = Path.Combine(dir ?? throw new DirectoryNotFoundException("backend.slnx not found"), "src");
        var sep = Path.DirectorySeparatorChar;
        return Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}Migrations{sep}"));
    }

    [Fact]
    public void TheSystemAdminRole_IsNamedOnlyByItsPolicy_AndGrantedByNoIssuer()
    {
        var namingFiles = SourceFiles()
            .Where(f => File.ReadAllText(f).Contains("\"SystemAdmin\""))
            .Select(Path.GetFileName)
            .Order()
            .ToList();

        namingFiles.Should().Equal(["AuthRegistration.cs", "EndpointMappingExtensions.cs"],
            "the role is declared as an authorization policy and required by the admin endpoint group; a file that mints a SystemAdmin claim would hand the platform plane to a token path");
    }

    [Fact]
    public void NoTokenIssuer_WritesARoleClaim()
    {
        var issuers = SourceFiles()
            .Where(f => Path.GetFileName(f) is "JwtService.cs" or "OperatorTokenIssuer.cs" or "ApiTokenAuthenticationHandler.cs")
            .ToList();

        issuers.Should().HaveCount(3);
        foreach (var file in issuers)
        {
            File.ReadAllText(file).Should().NotMatchRegex(@"ClaimTypes\.Role|new\s+Claim\(\s*""role""",
                $"{Path.GetFileName(file)} must not grant any role claim");
        }
    }
}
