using System.Text.Json;
using Notrelix.API.RateLimiting;
using Notrelix.Application.Features.Accounts.Scim;
using Notrelix.Application.Features.Accounts.Scim.Commands;

namespace Notrelix.API.Endpoints.Accounts;

/// <summary>
/// SCIM 2.0 (RFC 7643, 7644) for a company directory. It has its own credential, the directory's bearer token: no
/// session, API token or cookie is read here, and the token is looked up by no other route.
/// </summary>
public static class MapScimEndpoints
{
    private const string ContentType = "application/scim+json";
    private const int MaxBodyBytes = 64 * 1024;

    public static IEndpointRouteBuilder MapScim(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/scim/v2").ExcludeFromDescription();

        group.MapPublicGet("/ServiceProviderConfig", (HttpContext http, ISender sender) => DiscoveryAsync(http, sender, ServiceProviderConfig()))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicGet("/ResourceTypes", (HttpContext http, ISender sender) => DiscoveryAsync(http, sender, ListOf(ResourceType(http))))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicGet("/Schemas", (HttpContext http, ISender sender) => DiscoveryAsync(http, sender, ListOf(UserSchema())))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));

        group.MapPublicGet("/Users", (HttpContext http, ISender sender, string? filter, int? startIndex, int? count) =>
                SendAsync(http, sender, ScimOperation.List, filter: filter, startIndex: startIndex, count: count))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicGet("/Users/{id:guid}", (HttpContext http, ISender sender, Guid id) => SendAsync(http, sender, ScimOperation.Get, id))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicPost("/Users", (HttpContext http, ISender sender) => SendAsync(http, sender, ScimOperation.Create))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicPut("/Users/{id:guid}", (HttpContext http, ISender sender, Guid id) => SendAsync(http, sender, ScimOperation.Replace, id))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicPatch("/Users/{id:guid}", (HttpContext http, ISender sender, Guid id) => SendAsync(http, sender, ScimOperation.Patch, id))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        group.MapPublicDelete("/Users/{id:guid}", (HttpContext http, ISender sender, Guid id) => SendAsync(http, sender, ScimOperation.Delete, id))
            .WithMetadata(new RateLimitPolicyAttribute("ScimByIp"));
        return app;
    }

    private static string BaseUrl(HttpRequest http) => $"{http.Scheme}://{http.Host}{http.PathBase}/scim/v2";

    private static string? Token(HttpRequest http)
    {
        var header = http.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
    }

    private static async Task<IResult> SendAsync(
        HttpContext http, ISender sender, ScimOperation operation, Guid? id = null, string? filter = null, int? startIndex = null, int? count = null)
    {
        JsonElement? body = null;
        if (operation is ScimOperation.Create or ScimOperation.Replace or ScimOperation.Patch)
        {
            // Counted while reading: a chunked request declares no length.
            var buffer = new byte[MaxBodyBytes + 1];
            var length = await http.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, http.RequestAborted);
            if (length > MaxBodyBytes)
                return Write(new ScimResponse(413, ScimError.Body(413, "The request is too large.")));
            try
            {
                using var document = JsonDocument.Parse(buffer.AsMemory(0, length));
                body = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return Write(new ScimResponse(400, ScimError.Body(400, "The body is not JSON.", "invalidSyntax")));
            }
        }

        var result = await sender.Send(
            new ScimRequestCommand(operation, Token(http.Request), BaseUrl(http.Request), id, body, filter, startIndex, count),
            http.RequestAborted);
        return Write(result.Data ?? new ScimResponse(500, ScimError.Body(500, "The request could not be completed.")));
    }

    private static async Task<IResult> DiscoveryAsync(HttpContext http, ISender sender, object document)
    {
        var result = await sender.Send(
            new ScimRequestCommand(ScimOperation.Authenticate, Token(http.Request), BaseUrl(http.Request)), http.RequestAborted);
        return Write(result.Data is { Status: 200 } ? new ScimResponse(200, document) : result.Data!);
    }

    private static IResult Write(ScimResponse response) => response.Body is null
        ? Results.StatusCode(response.Status)
        : Results.Json(response.Body, contentType: ContentType, statusCode: response.Status);

    private static object ListOf(object resource) => new Dictionary<string, object>
    {
        ["schemas"] = new[] { "urn:ietf:params:scim:api:messages:2.0:ListResponse" },
        ["totalResults"] = 1,
        ["startIndex"] = 1,
        ["itemsPerPage"] = 1,
        ["Resources"] = new[] { resource },
    };

    private static object ServiceProviderConfig() => new
    {
        schemas = new[] { "urn:ietf:params:scim:schemas:core:2.0:ServiceProviderConfig" },
        patch = new { supported = true },
        bulk = new { supported = false, maxOperations = 0, maxPayloadSize = 0 },
        filter = new { supported = true, maxResults = 200 },
        changePassword = new { supported = false },
        sort = new { supported = false },
        etag = new { supported = false },
        authenticationSchemes = new[] { new { type = "oauthbearertoken", name = "Bearer token", description = "The directory token" } },
    };

    private static object ResourceType(HttpContext http) => new
    {
        schemas = new[] { "urn:ietf:params:scim:schemas:core:2.0:ResourceType" },
        id = "User",
        name = "User",
        endpoint = "/Users",
        schema = ScimUserInput.UserSchema,
        meta = new { resourceType = "ResourceType", location = $"{BaseUrl(http.Request)}/ResourceTypes/User" },
    };

    private static object UserSchema() => new
    {
        schemas = new[] { "urn:ietf:params:scim:schemas:core:2.0:Schema" },
        id = ScimUserInput.UserSchema,
        name = "User",
        attributes = new object[]
        {
            Attribute("userName", "string", required: true, mutability: "immutable", uniqueness: "server"),
            Attribute("displayName", "string"),
            new
            {
                name = "name", type = "complex", multiValued = false, required = false, mutability = "readWrite",
                subAttributes = new[] { Attribute("givenName", "string"), Attribute("familyName", "string") },
            },
            Attribute("active", "boolean"),
        },
    };

    private static object Attribute(string name, string type, bool required = false, string mutability = "readWrite", string uniqueness = "none") =>
        new { name, type, multiValued = false, required, caseExact = false, mutability, returned = "default", uniqueness };
}
