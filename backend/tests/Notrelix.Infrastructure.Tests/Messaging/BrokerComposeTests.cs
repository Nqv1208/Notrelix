namespace Notrelix.Infrastructure.Tests.Messaging;

/// <summary>
/// RabbitMQ keeps its queues in a folder named after the host name. Without a fixed name every new container starts with
/// an empty folder, and a message that waited in the old one is lost: the outbox already counts it as sent.
/// </summary>
public class BrokerComposeTests
{
    [Theory]
    [InlineData("docker-compose.yml")]
    [InlineData("docker-compose.dev.yml")]
    public void Compose_GivesTheBrokerAHostNameThatOutlivesItsContainer(string file) =>
        BrokerSettings(file).Should().Contain("hostname: ${RABBITMQ_HOSTNAME:-rabbitmq}");

    [Theory]
    [InlineData("docker-compose.staging.yml")]
    [InlineData("docker-compose.prod.yml")]
    public void DeployOverlay_KeepsTheHostNameOfTheBaseFile(string file) =>
        BrokerSettings(file).Should().NotContain(line => line.StartsWith("hostname:"));

    private static List<string> BrokerSettings(string file)
    {
        var current = AppContext.BaseDirectory;
        while (current != null && !File.Exists(Path.Combine(current, "backend.slnx")))
            current = Path.GetDirectoryName(current);
        var root = Path.GetDirectoryName(current ?? throw new DirectoryNotFoundException("backend.slnx"))!;

        var settings = File.ReadLines(Path.Combine(root, file))
            .SkipWhile(line => line != "  rabbitmq:")
            .Skip(1)
            .TakeWhile(line => line.Length == 0 || line.StartsWith("   "))
            .Select(line => line.Trim())
            .ToList();
        settings.Should().NotBeEmpty($"{file} has a rabbitmq service");
        return settings;
    }
}
