using System.Net;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Common.Requests.Execution;
using Notrelix.Application.Features.Identity.ApiTokens.DTOs;
using Notrelix.Application.Features.Identity.ApiTokens.Queries.ListApiTokens;

namespace Notrelix.API.Tests.Contracts;

/// <summary>
/// Fault injection through the real HTTP pipeline: when the access facts cannot be read, a protected
/// request is denied with a trace id and its handler never runs, never an allow and never data.
/// </summary>
public sealed class AccessFactsOutageFailClosedTests : IClassFixture<NotrelixApiFactory>
{
    private readonly NotrelixApiFactory _factory;

    public AccessFactsOutageFailClosedTests(NotrelixApiFactory factory) => _factory = factory;

    [Fact]
    public async Task A_facts_outage_denies_the_request_with_a_trace_id_and_runs_no_handler()
    {
        var calls = new HandlerCalls();
        var outage = Host(calls, throwingFacts: true);

        using var response = await outage.GetAsync($"/api/v1/workspaces/{Guid.NewGuid()}/api-tokens");

        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        var body = await response.Content.ReadAsStringAsync();
        JsonDocument.Parse(body).RootElement.TryGetProperty("traceId", out var traceId).Should().BeTrue();
        traceId.GetString().Should().NotBeNullOrWhiteSpace();
        body.Should().NotContain("facts store unavailable", "the internal error text is never returned");
        calls.Count.Should().Be(0, "a request whose access facts could not be resolved must not reach its handler");
    }

    [Fact]
    public async Task With_healthy_facts_the_same_request_reaches_its_handler()
    {
        var calls = new HandlerCalls();
        var healthy = Host(calls, throwingFacts: false);

        using var response = await healthy.GetAsync($"/api/v1/workspaces/{Guid.NewGuid()}/api-tokens");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        calls.Count.Should().Be(1);
    }

    private HttpClient Host(HandlerCalls calls, bool throwingFacts)
    {
        var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRequestHandler<ListApiTokensQuery, Result<CursorPage<ApiTokenSummaryDto>>>>();
            services.AddScoped<IRequestHandler<ListApiTokensQuery, Result<CursorPage<ApiTokenSummaryDto>>>>(_ => new SpyHandler(calls));
            if (throwingFacts)
            {
                services.RemoveAll<IAccessFactsProvider>();
                services.AddSingleton<IAccessFactsProvider, ThrowingFacts>();
            }
        })).CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Auth", "true");
        return client;
    }

    private sealed class HandlerCalls
    {
        public int Count;
    }

    private sealed class SpyHandler(HandlerCalls calls)
        : IRequestHandler<ListApiTokensQuery, Result<CursorPage<ApiTokenSummaryDto>>>
    {
        public Task<Result<CursorPage<ApiTokenSummaryDto>>> Handle(ListApiTokensQuery request, CancellationToken ct)
        {
            Interlocked.Increment(ref calls.Count);
            return Task.FromResult(Result<CursorPage<ApiTokenSummaryDto>>.Success(new CursorPage<ApiTokenSummaryDto>([], null)));
        }
    }

    private sealed class ThrowingFacts : IAccessFactsProvider
    {
        public Task<AccessFacts> ResolveAsync(
            RequestDescriptor descriptor, ExecutionContextSnapshot context, object request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("facts store unavailable");
    }
}
