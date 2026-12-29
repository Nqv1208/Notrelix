using Microsoft.Extensions.Diagnostics.HealthChecks;
using Notrelix.Infrastructure.Observability;
using Notrelix.Infrastructure.Options;

namespace Notrelix.API.Endpoints.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/health")
            .WithTags("Health")
            .WithOpenApi();

        group.MapInternalGet("/", GetHealth)
            .WithName("GetHealth")
            .WithSummary("Full health check with service status");

        group.MapPublicGet("/live", Live)
            .WithName("LivenessProbe")
            .WithSummary("Liveness probe");

        group.MapPublicGet("/startup", Startup)
            .WithName("StartupProbe")
            .WithSummary("Startup probe, 503 until option validation and the database role guard have passed, then 200");

        group.MapInternalGet("/ready", Ready)
            .WithName("ReadinessProbe")
            .WithSummary("Readiness probe — checks the dependencies of the roles this process runs (database, Redis, and for the worker the outbox and broker)");

        return app;
    }

    private static async Task<IResult> GetHealth([FromServices] HealthCheckService healthCheck, HttpContext context)
    {
        var report = await healthCheck.CheckHealthAsync();
        return Results.Json(new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                duration = e.Value.Duration
            })
        }, statusCode: StatusFor(report.Status));
    }

    // Degraded still serves traffic, so it stays 200 with the status in the body.
    private static int StatusFor(HealthStatus status) =>
        status == HealthStatus.Unhealthy ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK;

    private static IResult Live()
    {
        return Results.Ok(new { status = "alive", timestamp = DateTime.UtcNow });
    }

    // Public like liveness, and for the same reason: it names no dependency, only whether this process has finished starting.
    private static IResult Startup([FromServices] StartupProgress progress) =>
        progress.IsStarted
            ? Results.Json(new { status = "started", timestamp = DateTime.UtcNow })
            : Results.Json(new { status = "starting", timestamp = DateTime.UtcNow }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static async Task<IResult> Ready(
        [FromServices] HealthCheckService healthCheck,
        [FromServices] RuntimeRoles roles)
    {
        // Only the checks of the roles this process runs: an api process is not ready because the worker's outbox is behind.
        // A ready check with no role tag is shared by every role; a role-tagged check runs only when its role is active.
        var activeRoleTags = RuntimeHealthTags.ForRoles(roles).ToHashSet(StringComparer.Ordinal);
        var allRoleTags = RuntimeHealthTags.ForRoles(RuntimeRoles.All).ToHashSet(StringComparer.Ordinal);
        try
        {
            var report = await healthCheck.CheckHealthAsync(
                pred => pred.Tags.Contains(RuntimeHealthTags.Ready)
                    && (!pred.Tags.Any(allRoleTags.Contains) || pred.Tags.Any(activeRoleTags.Contains)));
            return Results.Json(
                new { status = report.Status.ToString(), timestamp = DateTime.UtcNow },
                statusCode: StatusFor(report.Status));
        }
        catch
        {
            return Results.Json(
                new { status = "not ready", timestamp = DateTime.UtcNow },
                statusCode: 503);
        }
    }
}
