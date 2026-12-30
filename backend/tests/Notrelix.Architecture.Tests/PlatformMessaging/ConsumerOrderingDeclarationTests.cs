using System.Reflection;
using Notrelix.Infrastructure.Messaging;

namespace Notrelix.Architecture.Tests.PlatformMessaging;

/// <summary>
/// PF-08 / NRX-009 / NRX-010 (BE-PLT ordering and poison rules): every production
/// message consumer carries one explicit ordering declaration, so a new consumer
/// cannot silently skip the ordering decision.
///
/// Production delivery runs on MassTransit plus the ordered-delivery and dedup filters.
/// A consumer states either "ordering not applicable" with a reason, or "ordered delivery":
/// then its registry entry sets OrderingRequired and every event it consumes is on an ordered
/// stream (OrderedStream), because the filter cannot order what carries no stream position.
/// </summary>
public class ConsumerOrderingDeclarationTests
{
    private const int MinimumReasonLength = 40;

    private static readonly Assembly InfrastructureAssembly = typeof(ConsumerRegistry).Assembly;

    private static bool IsConsumerInterface(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition().FullName == "MassTransit.IConsumer`1";

    internal static IReadOnlyList<Type> FindConsumers(IEnumerable<Type> types) =>
        types
            .Where(t => t is { IsClass: true, IsAbstract: false })
            .Where(t => t.GetInterfaces().Any(IsConsumerInterface))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();

    internal static IReadOnlyList<string> FindViolations(IEnumerable<Type> consumers)
    {
        var violations = new List<string>();
        foreach (var consumer in consumers)
        {
            var notApplicable = consumer.GetCustomAttribute<OrderingNotApplicableAttribute>(inherit: false);
            var ordered = consumer.GetCustomAttribute<OrderedDeliveryAttribute>(inherit: false);
            if (notApplicable is null && ordered is null)
            {
                violations.Add($"{consumer.FullName}: missing an ordering declaration ([OrderingNotApplicable(reason)] or [OrderedDelivery(reason)]).");
            }
            else if (notApplicable is not null && ordered is not null)
            {
                violations.Add($"{consumer.FullName}: carries both ordering declarations; a consumer is either order-insensitive or ordered.");
            }
            else
            {
                var reason = (notApplicable?.Reason ?? ordered!.Reason);
                if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < MinimumReasonLength)
                {
                    violations.Add($"{consumer.FullName}: the ordering declaration needs a real justification (>= {MinimumReasonLength} characters).");
                }
            }
        }

        return violations;
    }

    [Fact]
    public void EveryProductionConsumer_DeclaresOrderingExplicitly()
    {
        var consumers = FindConsumers(InfrastructureAssembly.GetTypes());

        // NRX-016: the rule must have inspected real consumers, never pass on an empty set.
        consumers.Count.Should().BeGreaterThan(40);

        FindViolations(consumers).Should().BeEmpty(
            "every production consumer must state whether delivery order matters, so new consumers cannot skip the PF-08 decision");
    }

    [Fact]
    public void Rule_FailsForAConsumerWithoutADeclaration()
    {
        var violations = FindViolations(FindConsumers([typeof(UndeclaredConsumer)]));

        violations.Should().ContainSingle().Which.Should().Contain(nameof(UndeclaredConsumer));
    }

    [Fact]
    public void Rule_FailsForABlankOrTrivialJustification()
    {
        var violations = FindViolations(FindConsumers([typeof(TrivialReasonConsumer)]));

        violations.Should().ContainSingle().Which.Should().Contain("justification");
    }

    [Fact]
    public void Rule_AcceptsADeclaredConsumer()
    {
        FindViolations(FindConsumers([typeof(DeclaredConsumer), typeof(OrderedConsumer)])).Should().BeEmpty();
    }

    [Fact]
    public void Rule_FailsForAConsumerWithBothDeclarations()
    {
        var violations = FindViolations(FindConsumers([typeof(BothDeclaredConsumer)]));

        violations.Should().ContainSingle().Which.Should().Contain("both");
    }

    [Fact]
    public void DeclarationAttribute_IsOnlyUsedOnConsumers()
    {
        var consumers = FindConsumers(InfrastructureAssembly.GetTypes()).ToHashSet();

        var strays = InfrastructureAssembly.GetTypes()
            .Where(t => t.GetCustomAttribute<OrderingNotApplicableAttribute>(inherit: false) is not null
                        || t.GetCustomAttribute<OrderedDeliveryAttribute>(inherit: false) is not null)
            .Where(t => !consumers.Contains(t))
            .Select(t => t.FullName)
            .ToList();

        strays.Should().BeEmpty("the ordering declaration describes a consumer, not arbitrary types");
    }

    [Fact]
    public void ConsumerRegistry_ClaimsOrderingExactlyForTheOrderedConsumers()
    {
        var definitions = ConsumerRegistrySetup.GetConsumerDefinitions();

        definitions.Count.Should().BeGreaterThan(40);

        // OrderingRequired is what OrderedDeliveryConsumeFilter reads: it must be set for a consumer that declared ordered
        // delivery (else the declaration is not enforced) and for no other (else an order-insensitive consumer is slowed down).
        var orderedConsumers = FindConsumers(InfrastructureAssembly.GetTypes())
            .Where(t => t.GetCustomAttribute<OrderedDeliveryAttribute>(inherit: false) is not null)
            .Select(t => t.Name)
            .ToList();
        orderedConsumers.Should().NotBeEmpty("the first ordered consumer is declared");

        definitions.Where(d => d.OrderingRequired).Select(d => d.ConsumerName)
            .Should().BeEquivalentTo(orderedConsumers,
                "the registry requires ordering for exactly the consumers that declared ordered delivery");
    }

    [Fact]
    public void OrderedConsumers_RegistryEndpointIsTheEndpointMassTransitCreates()
    {
        // The filter finds an ordered consumer by the receive endpoint name in the input address, so the registry entry must
        // carry exactly the name the consumer's definition gives its endpoint.
        var formatter = new MassTransit.KebabCaseEndpointNameFormatter("notrelix", false);
        var mismatches = new List<string>();
        foreach (var consumer in FindConsumers(InfrastructureAssembly.GetTypes())
                     .Where(t => t.GetCustomAttribute<OrderedDeliveryAttribute>(inherit: false) is not null))
        {
            var definitionType = InfrastructureAssembly.GetTypes().SingleOrDefault(t =>
                t is { IsAbstract: false } && typeof(MassTransit.IConsumerDefinition).IsAssignableFrom(t)
                && t.BaseType is { IsGenericType: true } b && b.GetGenericArguments()[0] == consumer);
            var expected = definitionType is null
                ? "(an ordered consumer needs a ConsumerDefinition naming its endpoint)"
                : ((MassTransit.IConsumerDefinition)Activator.CreateInstance(definitionType)!).GetEndpointName(formatter);
            var registered = ConsumerRegistrySetup.GetConsumerDefinitions().Single(d => d.ConsumerName == consumer.Name).EndpointName;
            if (registered != expected)
                mismatches.Add($"{consumer.Name}: registry '{registered}' but endpoint '{expected}'");
        }

        mismatches.Should().BeEmpty();
    }

    [Fact]
    public void OrderedConsumers_ConsumeOnlyEventsOnAnOrderedStream()
    {
        var offenders = FindConsumers(InfrastructureAssembly.GetTypes())
            .Where(t => t.GetCustomAttribute<OrderedDeliveryAttribute>(inherit: false) is not null)
            .SelectMany(t => t.GetInterfaces().Where(IsConsumerInterface).Select(i => (Consumer: t, Message: i.GetGenericArguments()[0])))
            .Where(x => x.Message.GetCustomAttribute<OrderedStreamAttribute>(inherit: false) is null)
            .Select(x => $"{x.Consumer.Name} consumes {x.Message.Name}")
            .ToList();

        offenders.Should().BeEmpty("an event with no stream position cannot be ordered, so the consumer would fail on every message");
    }

    private sealed class UndeclaredConsumer : MassTransit.IConsumer<UndeclaredMessage>
    {
        public Task Consume(MassTransit.ConsumeContext<UndeclaredMessage> context) => Task.CompletedTask;
    }

    [OrderingNotApplicable("x")]
    private sealed class TrivialReasonConsumer : MassTransit.IConsumer<UndeclaredMessage>
    {
        public Task Consume(MassTransit.ConsumeContext<UndeclaredMessage> context) => Task.CompletedTask;
    }

    [OrderedDelivery("Synthetic consumer whose last applied message wins, for the rule test.")]
    private sealed class OrderedConsumer : MassTransit.IConsumer<UndeclaredMessage>
    {
        public Task Consume(MassTransit.ConsumeContext<UndeclaredMessage> context) => Task.CompletedTask;
    }

    [OrderingNotApplicable("Synthetic consumer with an independent, order-insensitive effect for the rule test.")]
    [OrderedDelivery("Synthetic consumer that wrongly claims both declarations at once.")]
    private sealed class BothDeclaredConsumer : MassTransit.IConsumer<UndeclaredMessage>
    {
        public Task Consume(MassTransit.ConsumeContext<UndeclaredMessage> context) => Task.CompletedTask;
    }

    [OrderingNotApplicable("Synthetic consumer with an independent, order-insensitive effect for the rule test.")]
    private sealed class DeclaredConsumer : MassTransit.IConsumer<UndeclaredMessage>
    {
        public Task Consume(MassTransit.ConsumeContext<UndeclaredMessage> context) => Task.CompletedTask;
    }

    public sealed record UndeclaredMessage;
}
