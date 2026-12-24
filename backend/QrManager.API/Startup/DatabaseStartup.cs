using Microsoft.EntityFrameworkCore;
using QrManager.Application.Common.Interfaces;
using QrManager.Infrastructure.Data;

namespace QrManager.API.Startup;

public static class DatabaseStartup
{
    /// <summary>Applies migrations when <c>Database:AutoMigrate</c> is on. Refused in Production: apply them by hand after a backup.</summary>
    public static async Task MigrateIfConfiguredAsync(WebApplication app)
    {
        if (!app.Configuration.GetValue("Database:AutoMigrate", false)) return;
        if (app.Environment.IsProduction()) throw new InvalidOperationException("Database__AutoMigrate must be off in Production.");
        await using var scope = app.Services.CreateAsyncScope();
        using var platform = scope.ServiceProvider.GetRequiredService<ITenantScope>().EnterPlatform();
        await scope.ServiceProvider.GetRequiredService<QrManagerDbContext>().Database.MigrateAsync();
    }
}
