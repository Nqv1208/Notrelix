
namespace Notrelix.Architecture.Tests.Integrations;

/// <summary>
/// Credential rules of the Integrations code: a signature is verified only with a constant-time comparison, and a secret,
/// token or signature never reaches a log line, an exception message or an application error. The guard reads the sources,
/// so a later edit that compares a MAC with == or interpolates a secret into a message fails here before it ships.
/// </summary>
public class IntegrationCredentialArchitectureTests : ArchitectureTestBase
{
    /// <summary>Signs only (never compares), so it needs no constant-time comparison.</summary>
    private static readonly IReadOnlySet<string> SignerOnlyFiles = new HashSet<string>(StringComparer.Ordinal)
    {
        "WebhookSignature.cs",
    };

    private static readonly Regex ComparisonOfAMac = new(
        @"\b(expected|provided|signature\w*|mac)\b\s*(==|!=)|\.SequenceEqual\(|string\.Equals\(\s*(expected|provided|signature)|(expected|provided|signature\w*)\.Equals\(",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StringLiteral = new("\\$?@?\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.Compiled);

    // An identifier that holds a credential. The opaque reference to a stored secret is not a credential.
    private static readonly Regex CredentialIdentifier = new(
        @"\b(?!secretRef\b|secretReference\b|secretVersion\w*\b|secretStore\b|secretsStore\b|secrets\b)\w*(secret|token|signature|password|credential)\w*(?<!Dto)(?<!Exception)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CancellationTokens = new(@"\b\w*cancellationToken\w*\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // A statement that reports something to a human or a log.
    private static readonly Regex Reporting = new(
        @"(_logger|logger)\s*\.\s*Log\w*\(|\bnew\s+\w*Exception\s*\(|\bbase\s*\(\s*\$?""|\bnew\s+ApplicationError\s*\(|\bProblem\s*\(",
        RegexOptions.Compiled);

    [Fact]
    public void AnIntegrationsSignatureVerification_UsesAConstantTimeComparison()
    {
        var violations = new List<string>();
        foreach (var file in IntegrationSources())
        {
            var name = Path.GetFileName(file);
            var source = RemoveComments(File.ReadAllText(file));
            if (!source.Contains("HMACSHA256", StringComparison.Ordinal) || SignerOnlyFiles.Contains(name)) continue;

            if (!source.Contains("CryptographicOperations.FixedTimeEquals", StringComparison.Ordinal))
                violations.Add($"{name}: computes an HMAC but never calls CryptographicOperations.FixedTimeEquals");
            if (ComparisonOfAMac.IsMatch(source))
                violations.Add($"{name}: compares a signature with ==, Equals or SequenceEqual");
        }

        violations.Should().BeEmpty("a MAC compared with a short-circuiting operator leaks how much of it matched");
    }

    [Fact]
    public void TheCalendarWebhookVerifier_IsGuardedByTheConstantTimeRule()
    {
        // The scan above skips a file with no HMAC, so pin that the verifier is among the files it reads.
        IntegrationSources().Select(Path.GetFileName)
            .Should().Contain("CalendarWebhookVerifier.cs").And.Contain("N8nSignatureService.cs");
    }

    [Fact]
    public void ACredential_NeverReaches_ALogLineAnExceptionOrAnApplicationError()
    {
        var violations = new List<string>();
        foreach (var file in IntegrationSources())
        {
            var source = WithoutLiteralText(RemoveComments(File.ReadAllText(file)));
            foreach (Match report in Reporting.Matches(source))
            {
                var arguments = CancellationTokens.Replace(Arguments(source, report.Index + report.Length), "");
                var hit = CredentialIdentifier.Match(arguments);
                if (hit.Success)
                    violations.Add($"{Path.GetFileName(file)}: '{hit.Value}' is reported in: {Squash(report.Value + arguments)}");
            }
        }

        violations.Should().BeEmpty("a credential must never appear in a log, an exception message or a problem detail");
    }

    [Fact]
    public void TheCredentialScan_RecognisesALeak()
    {
        // The rule would pass for ever if its patterns never matched: prove they match the leaks they exist for.
        var leaky = WithoutLiteralText("_logger.LogWarning(\"sent {S}\", signingSecret);");
        Reporting.IsMatch(leaky).Should().BeTrue();
        CredentialIdentifier.IsMatch(leaky).Should().BeTrue();
        CredentialIdentifier.IsMatch("_logger.LogInformation(\"x\", secretReference);").Should().BeFalse();
        CredentialIdentifier.IsMatch(WithoutLiteralText("new Exception($\"bad {apiToken}\")")).Should().BeTrue("an interpolated hole is code");
        ComparisonOfAMac.IsMatch("return expected == provided;").Should().BeTrue();
        ComparisonOfAMac.IsMatch("return CryptographicOperations.FixedTimeEquals(a, b);").Should().BeFalse();
    }

    /// <summary>The text from just after an opening parenthesis up to its closing one.</summary>
    private static string Arguments(string source, int start)
    {
        var depth = 1;
        var end = start;
        while (end < source.Length && depth > 0)
        {
            depth += source[end] switch { '(' => 1, ')' => -1, _ => 0 };
            end++;
        }

        return source[start..Math.Min(end, source.Length)];
    }

    /// <summary>Drops the words of a string literal but keeps the code in its {holes}, where an interpolated secret would hide.</summary>
    private static string WithoutLiteralText(string source) => StringLiteral.Replace(source, literal =>
        "\"" + string.Concat(Regex.Matches(literal.Value, @"\{([^{}]*)\}").Select(hole => " " + hole.Groups[1].Value + " ")) + "\"");

    private static string Squash(string statement) => Regex.Replace(statement, @"\s+", " ");

    private static IEnumerable<string> IntegrationSources()
    {
        var roots = new[]
        {
            Path.Combine(GetApplicationPath(), "Features", "Integrations"),
            Path.Combine(GetApplicationPath(), "Common", "Integrations"),
            Path.Combine(GetInfrastructurePath(), "Integrations"),
            Path.Combine(GetInfrastructurePath(), "Messaging", "Consumers", "Integrations"),
            Path.Combine(GetInfrastructurePath(), "Security", "Secrets"),
        };

        return roots.Where(Directory.Exists)
            .SelectMany(root => Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
    }
}
