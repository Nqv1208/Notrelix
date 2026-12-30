using Notrelix.Application.Features.Billing.Operations;

namespace Notrelix.Application.Tests.Features.Billing;

public sealed class BillingOperationTraceTests
{
    private const string Id = "0f8fad5b-d9cb-469f-a165-70867728950e";

    [Theory]
    [InlineData("""{"request":{"id":"req_1","idempotency_key":"notrelix-billing-operation-ID"}}""")]
    [InlineData("""{"request":{"idempotency_key":"notrelix-billing-operation-ID-12"}}""")]
    [InlineData("""{"request":null,"data":{"object":{"metadata":{"notrelix_operation_id":"ID"}}}}""")]
    public void TheOperation_IsReadFromTheKeyOrTheMetadata(string providerEvent) =>
        BillingOperationTrace.OperationIdOf(providerEvent.Replace("ID\"", Id + "\"").Replace("ID-12", Id + "-12"))
            .Should().Be(Guid.Parse(Id));

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"request":{"idempotency_key":"someone-elses-key"}}""")]
    [InlineData("""{"request":{"idempotency_key":"notrelix-billing-operation-short"}}""")]
    [InlineData("""{"data":{"object":{"metadata":{"notrelix_operation_id":"not an id"}}}}""")]
    [InlineData("""{"data":"text"}""")]
    public void AnythingElse_NamesNoOperation(string providerEvent) =>
        BillingOperationTrace.OperationIdOf(providerEvent).Should().BeNull();
}
