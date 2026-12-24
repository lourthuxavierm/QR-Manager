using Scalar.AspNetCore;

namespace QrManager.API.Startup;

/// <summary>OpenAPI at /openapi/v1.json and Scalar at /scalar, in Development only.</summary>
public static class ApiDocs
{
    public static void AddApiDocs(this IServiceCollection services) => services.AddOpenApi();

    public static void MapApiDocs(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) return;
        app.MapOpenApi();
        app.MapScalarApiReference();
    }
}
