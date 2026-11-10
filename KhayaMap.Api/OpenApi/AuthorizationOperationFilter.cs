using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace KhayaMap.Api.OpenApi;

// Use endpoint authorization metadata so the document follows controller/action policies.
public sealed class AuthorizationOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any()) return;
        var authorization = metadata.OfType<IAuthorizeData>().ToArray();
        if (authorization.Length == 0) return;

        operation.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = OpenApiConfiguration.BearerScheme }
            }] = Array.Empty<string>()
        });
        operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Sign-in required, or the bearer token expired or was revoked." });
        operation.Responses.TryAdd("403", new OpenApiResponse { Description = "The signed-in account lacks the required role or permission." });

        var policies = authorization.Select(x => x.Policy).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct().ToArray();
        if (policies.Length > 0)
            operation.Description = (operation.Description + "\n\nRequired policies: " + string.Join(", ", policies) + ".").Trim();
    }
}
