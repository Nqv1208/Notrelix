using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Notrelix.Application.Common.Auditing;
using Notrelix.Domain.Governance.Permissions;
using Notrelix.Infrastructure.Auditing;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Identity.Services;

namespace Notrelix.Infrastructure.Tests.Auditing;

/// <summary>
/// The recorder against a database that refuses every connection (nothing listens on the port): the write always fails,
/// which exercises the failure path without a database.
/// </summary>
public sealed class DeniedAttemptRecorderTests
{
    private const string Action = nameof(PermissionAction.ManageApiTokens);

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<Exception> Errors { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NoScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error && exception is not null)
            {
                Errors.Add(exception);
            }
        }

        private sealed class NoScope : IDisposable
        {
            public static readonly NoScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private static IServiceProvider UnreachableDatabase()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2")
            .Options;

        // A request reaches the recorder only after it has read its workspace through these same options, so the EF
        // model is already built. In a test process nothing has read anything yet, and building it here keeps that
        // one-time cost out of the bounded write under test.
        using (var db = new ApplicationDbContext(options, new CurrentTenantContext()))
        {
            _ = db.Model;
        }

        var services = new ServiceCollection();
        services.AddSingleton(options);
        services.AddSingleton<IOptions<RlsOptions>>(Microsoft.Extensions.Options.Options.Create(new RlsOptions { SetSessionContext = true }));
        return services.BuildServiceProvider();
    }

    private static DeniedAttempt Attempt(Guid workspace, Guid actor) =>
        new(Guid.NewGuid(), workspace, actor, Action, null, "Forbidden");

    [Fact]
    public async Task AFailedWrite_GivesItsCountsBack_AndTheRepeatInTheWindowStaysSuppressed()
    {
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
        var limiter = new DeniedAttemptRateLimiter(() => now, perWorkspaceCap: 1, globalCap: 100);
        var logger = new CapturingLogger<DeniedAttemptRecorder>();
        var recorder = new DeniedAttemptRecorder(UnreachableDatabase(), limiter, logger);
        var workspace = Guid.NewGuid();
        var actor = Guid.NewGuid();
        limiter.TryAcquire(workspace, actor, Action).Write.Should().BeTrue();
        limiter.TryAcquire(workspace, actor, Action);
        limiter.TryAcquire(workspace, actor, Action);
        limiter.TryAcquire(workspace, Guid.NewGuid(), Action);
        now = now.AddMinutes(6);

        await recorder.RecordAsync(Attempt(workspace, actor), CancellationToken.None);

        logger.Errors.Should().ContainSingle("the write failed and was logged");
        limiter.OverflowPending(workspace).Should().Be(1, "the failed row's overflow is restored");
        limiter.TryAcquire(workspace, actor, Action).Write.Should().BeFalse("the failed write still opened the window");
        now = now.AddMinutes(5);
        var next = limiter.TryAcquire(workspace, actor, Action);
        next.Write.Should().BeTrue();
        next.SuppressedSince.Should().Be(3);
        next.OverflowSince.Should().Be(1);
        limiter.TrackedKeys.Should().Be(limiter.RecountedKeys);
    }

    [Fact]
    public async Task ACancelledRequestToken_DoesNotCancelTheWrite()
    {
        var limiter = new DeniedAttemptRateLimiter(() => DateTimeOffset.UtcNow, 10, 100);
        var logger = new CapturingLogger<DeniedAttemptRecorder>();
        var recorder = new DeniedAttemptRecorder(UnreachableDatabase(), limiter, logger);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await recorder.RecordAsync(Attempt(Guid.NewGuid(), Guid.NewGuid()), cancelled.Token);

        logger.Errors.Should().ContainSingle();
        logger.Errors[0].Should().NotBeAssignableTo<OperationCanceledException>(
            "the write reached the database layer instead of stopping at the request's token");
    }
}
