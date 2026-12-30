using FluentAssertions;
using Notrelix.Domain.Analytics.Reports;

namespace Notrelix.Domain.Tests.Analytics;

public class ReportCacheKeyTests
{
    private static readonly Guid Account = Guid.NewGuid();
    private static readonly Guid Workspace = Guid.NewGuid();

    private static ReportCacheKey Key(
        Guid? account = null, Guid? workspace = null, string metric = "work-item-count", int version = 1,
        string? filters = "board=a", string period = "8w", string audience = "user-1") =>
        ReportCacheKey.Create(account ?? Account, workspace ?? Workspace, metric, version, filters, period, audience);

    [Fact]
    public void The_same_inputs_give_the_same_store_key()
    {
        Key().ToStoreKey().Should().Be(Key().ToStoreKey());
    }

    [Fact]
    public void Another_audience_tenant_or_metric_version_gives_another_key()
    {
        var baseKey = Key().ToStoreKey();
        Key(audience: "user-2").ToStoreKey().Should().NotBe(baseKey, "two members with different visible boards never share figures");
        Key(workspace: Guid.NewGuid()).ToStoreKey().Should().NotBe(baseKey);
        Key(account: Guid.NewGuid()).ToStoreKey().Should().NotBe(baseKey);
        Key(version: 2).ToStoreKey().Should().NotBe(baseKey);
    }

    [Fact]
    public void Parts_cannot_collide_by_concatenation()
    {
        Key(filters: "a|b", period: "c").ToStoreKey().Should().NotBe(Key(filters: "a", period: "b|c").ToStoreKey());
    }

    [Fact]
    public void A_key_without_a_tenant_is_refused()
    {
        var noAccount = () => Key(account: Guid.Empty);
        var noWorkspace = () => Key(workspace: Guid.Empty);
        noAccount.Should().Throw<ArgumentException>();
        noWorkspace.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("", "8w", "u")]
    [InlineData("m", " ", "u")]
    [InlineData("m", "8w", "")]
    public void A_key_without_metric_period_or_audience_is_refused(string metric, string period, string audience)
    {
        var build = () => Key(metric: metric, period: period, audience: audience);
        build.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_metric_version_below_one_is_refused()
    {
        var build = () => Key(version: 0);
        build.Should().Throw<ArgumentOutOfRangeException>();
    }
}
