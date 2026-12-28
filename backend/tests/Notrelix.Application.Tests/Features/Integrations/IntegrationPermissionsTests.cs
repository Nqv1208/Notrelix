using Notrelix.Application.Features.Integrations.Connections;
using Notrelix.Domain.Integrations.Connections;

namespace Notrelix.Application.Tests.Features.Integrations;

/// <summary>UC-INT-C05: which feature stays off for which grant.</summary>
public class IntegrationPermissionsTests
{
    private const string Google = "https://www.googleapis.com/auth/";

    [Fact]
    public void AGoogleGrantFromBeforeTheCalendarList_LacksOnlyTheList() =>
        IntegrationPermissions.Missing(IntegrationProvider.Google, [Google + "calendar.events", "openid", "email"])
            .Should().Equal(IntegrationPermissions.ListCalendars);

    [Theory]
    [InlineData("calendar.events", "calendar.calendarlist.readonly")]
    [InlineData("calendar", null)]
    [InlineData("calendar.readonly", null)]
    public void AGrantThatCoversBothFeatures_LacksNothing(string first, string? second) =>
        IntegrationPermissions.Missing(
                IntegrationProvider.Google, second is null ? [Google + first] : [Google + first, Google + second])
            .Should().BeEmpty();

    [Fact]
    public void AMemberWhoApprovedNothing_LacksEverythingTheProviderOffers()
    {
        IntegrationPermissions.Missing(IntegrationProvider.Google, ["openid"])
            .Should().Equal(IntegrationPermissions.ListCalendars, IntegrationPermissions.ReadEvents);
        IntegrationPermissions.Missing(IntegrationProvider.Slack, ["channels:read"]).Should().Equal(IntegrationPermissions.SendMessages);
        IntegrationPermissions.Missing(IntegrationProvider.Webhook, []).Should().BeEmpty("a webhook has no grant");
    }
}
