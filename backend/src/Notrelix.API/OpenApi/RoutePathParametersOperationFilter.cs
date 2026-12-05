using Microsoft.AspNetCore.Routing.Patterns;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Notrelix.API.OpenApi;

/// <summary>
/// Declares every <c>{placeholder}</c> of the route as a required path parameter. ApiExplorer lists only the
/// placeholders a handler binds, so a group's <c>{workspaceId}</c> that the handler never reads would be
/// missing from the document although the path uses it. A <c>:guid</c> constraint exports as a uuid.
/// </summary>
public sealed class RoutePathParametersOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var template = context.ApiDescription.RelativePath;
        if (string.IsNullOrEmpty(template))
        {
            return;
        }

        foreach (var parameter in RoutePatternFactory.Parse(template).Parameters)
        {
            if (operation.Parameters.Any(p => p.In == ParameterLocation.Path && p.Name == parameter.Name))
            {
                continue;
            }

            var isGuid = parameter.ParameterPolicies.Any(p => p.Content == "guid");
            operation.Parameters.Add(new OpenApiParameter
            {
                Name = parameter.Name,
                In = ParameterLocation.Path,
                Required = true,
                Schema = new OpenApiSchema { Type = "string", Format = isGuid ? "uuid" : null },
            });
        }
    }
}
