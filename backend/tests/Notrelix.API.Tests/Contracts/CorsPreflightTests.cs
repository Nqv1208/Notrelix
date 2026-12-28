using System.Net;

namespace Notrelix.API.Tests.Contracts;

/// <summary>
/// What a browser on an allowed origin may send. A header that is missing here makes the browser drop the whole request before it
/// is sent, so every header the web client names must be allowed. The native client header must not be: it switches off the cookie
/// transport, and a page of another origin must never be able to add it.
/// </summary>
public class CorsPreflightTests(NotrelixApiFactory factory) : IClassFixture<NotrelixApiFactory>
{
    private const string AllowedOrigin = "http://localhost:5173";

    private async Task<HttpResponseMessage> PreflightAsync(string origin, string header)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/accounts/current");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", header);
        return await client.SendAsync(request);
    }

    private static string AllowedHeaders(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Access-Control-Allow-Headers", out var values) ? string.Join(",", values).ToLowerInvariant() : "";

    [Theory]
    [InlineData("x-account-id")]
    [InlineData("x-csrf-token")]
    [InlineData("x-correlation-id")]
    [InlineData("idempotency-key")]
    public async Task AHeaderTheWebClientSends_IsAllowed_FromAnAllowedOrigin(string header)
    {
        using var response = await PreflightAsync(AllowedOrigin, header);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(AllowedOrigin);
        AllowedHeaders(response).Split(',').Should().Contain(header);
    }

    [Fact]
    public async Task TheNativeClientHeader_IsNeverAllowed()
    {
        using var response = await PreflightAsync(AllowedOrigin, "x-notrelix-client");

        AllowedHeaders(response).Should().NotContain("x-notrelix-client");
    }

    [Fact]
    public async Task AnotherOrigin_IsNotAllowed()
    {
        using var response = await PreflightAsync("https://elsewhere.example", "x-account-id");

        response.Headers.Contains("Access-Control-Allow-Origin").Should().BeFalse();
    }
}
