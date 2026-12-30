using Notrelix.Application.Common.Caching;

namespace Notrelix.Infrastructure.Tests.Services;

public class DerivedCacheExtensionsTests
{
    [Fact]
    public async Task Hit_AnswersFromTheCache_WithoutTouchingTheSource()
    {
        var cache = new Mock<IRedisCacheService>();
        cache.Setup(c => c.GetAsync<string>("k", It.IsAny<CancellationToken>())).ReturnsAsync("cached");
        var loads = 0;

        var value = await cache.Object.GetOrLoadAsync("k", _ => { loads++; return Task.FromResult<string?>("db"); }, TimeSpan.FromMinutes(1));

        value.Should().Be("cached");
        loads.Should().Be(0);
    }

    [Fact]
    public async Task Miss_LoadsFromTheSource_AndStoresTheCopy()
    {
        var cache = new Mock<IRedisCacheService>();
        cache.Setup(c => c.GetAsync<string>("k", It.IsAny<CancellationToken>())).ReturnsAsync((string?)null);

        var value = await cache.Object.GetOrLoadAsync("k", _ => Task.FromResult<string?>("db"), TimeSpan.FromMinutes(1));

        value.Should().Be("db");
        cache.Verify(c => c.SetAsync("k", "db", TimeSpan.FromMinutes(1), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RedisDown_TheReadStillAnswersFromTheSource_AndAFailedStoreIsIgnored()
    {
        var cache = new Mock<IRedisCacheService>();
        cache.Setup(c => c.GetAsync<string>(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("redis down"));
        cache.Setup(c => c.SetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("redis down"));

        var value = await cache.Object.GetOrLoadAsync("k", _ => Task.FromResult<string?>("db"), TimeSpan.FromMinutes(1));

        value.Should().Be("db");
    }

    [Fact]
    public async Task ACancelledRead_IsNotSwallowed()
    {
        var cache = new Mock<IRedisCacheService>();
        cache.Setup(c => c.GetAsync<string>(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new OperationCanceledException());

        var read = () => cache.Object.GetOrLoadAsync("k", _ => Task.FromResult<string?>("db"), TimeSpan.FromMinutes(1));

        await read.Should().ThrowAsync<OperationCanceledException>();
    }
}
