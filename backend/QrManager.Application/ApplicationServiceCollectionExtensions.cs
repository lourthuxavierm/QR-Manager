using Microsoft.Extensions.DependencyInjection;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.Organizations;
using QrManager.Application.Services.Platform;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;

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
        services.AddScoped<IPlanActivator, PlanActivator>();
        services.AddScoped<IOnlinePaymentService, OnlinePaymentService>();
        services.AddScoped<IDailyTask, OnlinePaymentTask>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddScoped<IPlatformService, PlatformService>();
        services.AddScoped<IApiUsageService, ApiUsageService>();
        services.AddScoped<IReminderSettingsService, ReminderSettingsService>();
        services.AddScoped<IDailyTask, ReminderTask>();
        services.AddScoped<IDailyTask, ApiUsageRetentionTask>();
        services.AddSingleton<ShortLinkHosts>();
        services.AddSingleton<IDomainDirectory, DomainDirectory>();
        services.AddScoped<IShortLinks, ShortLinks>();
        services.AddScoped<IDomainService, DomainService>();
        services.AddScoped<IBrandingService, BrandingService>();
        services.AddScoped<IDailyTask, DomainCheckTask>();
        return services;
    }
}
