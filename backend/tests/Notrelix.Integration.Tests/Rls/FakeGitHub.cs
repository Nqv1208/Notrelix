using System.Net;
using System.Text;
using System.Text.Json;

namespace Notrelix.Integration.Tests.Rls;

/// <summary>A local stand-in for GitHub's OAuth and REST endpoints; no test reaches the provider.</summary>
internal sealed class FakeGitHub : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Task _loop;

    public FakeGitHub()
    {
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        BaseUrl = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(BaseUrl + "/");
        _listener.Start();
        _loop = Task.Run(ServeAsync);
    }

    public string BaseUrl { get; }

    /// <summary>What the last registered webhook was given.</summary>
    public string? HookUrl { get; private set; }
    public string? HookSecret { get; private set; }

    /// <summary>What the issue list answers.</summary>
    public string ListedIssues { get; set; } = "[]";

    /// <summary>Every issue write received, as "number body".</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> IssueWrites { get; } = new();

    public IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["Integrations:GitHub:ClientId"] = "test-client",
        ["Integrations:GitHub:ClientSecret"] = "test-client-secret-not-a-secret",
        ["Integrations:GitHub:TokenEndpoint"] = BaseUrl + "/token",
        ["Integrations:GitHub:ApiEndpoint"] = BaseUrl,
    };

    private async Task ServeAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }

            var path = context.Request.Url!.AbsolutePath;
            using var reader = new StreamReader(context.Request.InputStream);
            var body = await reader.ReadToEndAsync();
            var (status, answer) = Answer(context.Request.HttpMethod, path, body);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(answer);
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    private (int, string) Answer(string method, string path, string body)
    {
        if (path == "/token") return (200, """{"access_token":"fake-token","scope":"repo"}""");
        if (path == "/user") return (200, """{"id":4242,"login":"octo"}""");
        if (path == "/repos/octo/app") return (200, """{"full_name":"octo/app","permissions":{"push":true}}""");
        if (path == "/repos/octo/app/hooks" && method == "POST")
        {
            using var document = JsonDocument.Parse(body);
            var config = document.RootElement.GetProperty("config");
            HookUrl = config.GetProperty("url").GetString();
            HookSecret = config.GetProperty("secret").GetString();
            return (201, """{"id":7}""");
        }

        if (path.StartsWith("/repos/octo/app/issues/", StringComparison.Ordinal) && method == "PATCH")
        {
            IssueWrites.Enqueue($"{path[(path.LastIndexOf('/') + 1)..]} {body}");
            return (200, $$"""{"updated_at":"{{DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ}}"}""");
        }

        if (path == "/repos/octo/app/issues" && method == "GET")
            return (200, ListedIssues);

        return (404, "{}");
    }

    public async ValueTask DisposeAsync()
    {
        _listener.Stop();
        await _loop;
        _listener.Close();
    }
}
