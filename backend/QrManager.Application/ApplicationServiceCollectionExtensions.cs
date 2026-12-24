using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Application.Services.Webhooks;

namespace QrManager.Application;

public static class ApplicationServiceCollectionExtensions
{
    public static IServiceCollection AddQrManagerApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ITenantScope, TenantScope>();
        services.AddScoped<IAccessService, AccessService>();
        services.AddScoped<IAuditLogService, AuditLogService>();
        services.AddScoped<IEntitlementService, EntitlementService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IMemberService, MemberService>();
        services.AddScoped<IDestinationPolicy, DestinationPolicy>();
        services.AddScoped<IQrCodeWriter, QrCodeWriter>();
        services.AddScoped<IQrCodeService, QrCodeService>();
        services.AddScoped<ITemplateService, TemplateService>();
        services.AddScoped<IRedirectService, RedirectService>();
        services.AddScoped<ICampaignService, CampaignService>();
        services.AddScoped<IBulkService, BulkService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddScoped<IPlatformService, PlatformService>();

        services.TryAddScoped<IRequestContext, NoRequestContext>(); // the API registers its own first
        services.AddScoped<ISecurityEventService, SecurityEventService>();
        services.AddScoped<IWebhookOutbox, WebhookOutbox>();
        services.AddScoped<IWebhookService, WebhookService>();
        services.AddScoped<IWebhookDeliveryService, WebhookDeliveryService>();
        services.AddScoped<IDailyTask, ScanSummaryTask>();
        services.AddScoped<IDailyTask, WebhookRetentionTask>();
        services.AddScoped<IDailyTask, SecurityEventRetentionTask>();
        return services;
    }
}
