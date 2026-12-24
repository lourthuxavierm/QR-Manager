using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QrManager.Application.Common.Interfaces;
using QrManager.Infrastructure.BackgroundServices;
using QrManager.Infrastructure.Data;
using QrManager.Infrastructure.Data.Repositories;
using QrManager.Infrastructure.Services;

namespace QrManager.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddQrManagerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection)) throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection.");

        services.AddDbContext<QrManagerDbContext>(options => options
            .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "public"))
            .AddInterceptors(new TenantConnectionInterceptor())
            // Migrations carry SQL, not a model snapshot (ADR-0003); SchemaMappingTests compares the model with the database instead.
            .ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning)));
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IScanStore, ScanStore>();
        services.AddScoped<IDatabaseMaintenance, DatabaseMaintenance>();
        services.AddScoped<IWebhookStore, WebhookStore>();
        services.AddScoped<IRetentionStore, RetentionStore>();

        services.AddSingleton<ITokenService, JwtTokenService>();
        services.AddSingleton<IQrMatrixEncoder, QrCoderMatrixEncoder>();
        return services.AddQrManagerCoreServices(configuration);
    }

    /// <summary>Services that need neither the database nor a package.</summary>
    public static IServiceCollection AddQrManagerCoreServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IPasswordHasher, PasswordHasherAdapter>();
        services.AddSingleton<ISecretProtector, AesSecretProtector>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<ScanQueue>();
        services.AddSingleton<IScanQueue>(provider => provider.GetRequiredService<ScanQueue>());
        services.AddHostedService<ScanWriter>();
        services.AddSingleton<IWebhookSender>(_ => new WebhookSender(WebhookSender.CreateHandler()));
        if (configuration.GetValue("BackgroundJobs:Enabled", true)) services.AddHostedService<WebhookWorker>();
        if (configuration.GetValue("BackgroundJobs:Enabled", true)) services.AddHostedService<MaintenanceWorker>();
        return services;
    }
}
