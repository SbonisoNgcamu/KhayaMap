using Microsoft.OpenApi.Models;

namespace KhayaMap.Api.OpenApi;

public static class OpenApiConfiguration
{
    public const string BearerScheme = "Bearer";

    public static IServiceCollection AddKhayaMapOpenApi(this IServiceCollection services)
    {
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "KhayaMap API", Version = "v1",
                Description = "Accommodation discovery, accounts, landlord property management, viewing requests, favourites, moderated reviews and questions, private reports, administrative listing approval, verification, reference management and notifications. " +
                    "Public locations are approximate. Sign in using POST /api/v1/auth/login, copy accessToken from the response, " +
                    "then select Authorize and paste only the token. The API uses opaque ASP.NET Core Identity bearer tokens (not JWTs). " +
                    "Tenant and landlord permissions still apply. Try it out sends real requests to this server."
            });
            options.AddSecurityDefinition(BearerScheme, new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "Paste the accessToken returned by POST /api/v1/auth/login, without the Bearer prefix. " +
                    "Tokens expire after 30 minutes. Authorization is not persisted across page reloads."
            });
            options.OperationFilter<AuthorizationOperationFilter>();
        });
        return services;
    }
}
