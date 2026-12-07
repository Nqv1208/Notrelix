using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Notrelix.API.ErrorHandling;
using Notrelix.Domain.Governance;
using DomainBusinessRuleException = Notrelix.Domain.Common.Exceptions.BusinessRuleException;

namespace Notrelix.API.Tests.ProblemDetails;

/// <summary>
/// A share link's expiry refused at creation (required, in the past, beyond 90 days) answers 422 with the
/// stable rule code; the workspace switch being off stays a plain business rule (400).
/// </summary>
public class ShareLinkExpiryProblemDetailsTests
{
    private readonly GlobalExceptionHandler _handler = new(
        Mock.Of<ILogger<GlobalExceptionHandler>>(),
        Microsoft.Extensions.Options.Options.Create(new IdempotencyOptions()));

    private async Task<(int Status, JsonElement Body)> MapAsync(Exception exception)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Path = "/api/v1/resources/documents.page/x/share-links";

        await _handler.TryHandleAsync(context, exception, default);

        context.Response.Body.Position = 0;
        return (context.Response.StatusCode, await JsonSerializer.DeserializeAsync<JsonElement>(context.Response.Body));
    }

    [Theory]
    [InlineData(GovernanceRuleCodes.Governance_ShareLink_ExpiryRequired)]
    [InlineData(GovernanceRuleCodes.Governance_ShareLink_ExpiryInPast)]
    [InlineData(GovernanceRuleCodes.Governance_ShareLink_ExpiryTooFar)]
    public async Task AnExpiryRefusal_Answers422_WithItsRuleCode(string ruleCode)
    {
        var (status, body) = await MapAsync(new DomainBusinessRuleException(ruleCode, "expiry"));

        status.Should().Be(StatusCodes.Status422UnprocessableEntity);
        body.GetProperty("errorCode").GetString().Should().Be("business_rule.violation");
        body.GetProperty("ruleCode").GetString().Should().Be(ruleCode);
    }

    [Fact]
    public async Task TheWorkspaceSwitchBeingOff_StaysABusinessRule400()
    {
        var (status, body) = await MapAsync(new DomainBusinessRuleException("ShareLinksTurnedOff", "off"));

        status.Should().Be(StatusCodes.Status400BadRequest);
        body.GetProperty("ruleCode").GetString().Should().Be("ShareLinksTurnedOff");
    }
}
