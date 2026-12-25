using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Services.Analytics;
using QrManager.Application.Services.Auth;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.Branding;
using QrManager.Application.Services.Campaigns;
using QrManager.Application.Services.Notifications;
using QrManager.Application.Services.CodeRules;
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
        services.AddScoped<ISessionService, SessionService>();
        services.AddScoped<IAccountProvisioner, AccountProvisioner>();
        services.AddScoped<ISecurityNotices, SecurityNotices>();
        services.AddScoped<ITwoStepService, TwoStepService>();
        services.AddScoped<IExternalSignInService, ExternalSignInService>();
        services.AddScoped<IDailyTask, ExpiredSignInCleanup>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IMemberService, MemberService>();
        services.AddScoped<IDestinationPolicy, DestinationPolicy>();
        services.AddScoped<IQrCodeWriter, QrCodeWriter>();
        services.AddScoped<IQrCodeService, QrCodeService>();
        services.AddScoped<ITemplateService, TemplateService>();
        services.AddScoped<IRedirectService, RedirectService>();
        services.AddScoped<ICodeRuleResolver, CodeRuleResolver>();
        services.AddScoped<ICodeRuleService, CodeRuleService>();
        services.AddSingleton<CodePasswordGuard>();
        services.AddScoped<ICampaignService, CampaignService>();
        services.AddScoped<IBulkService, BulkService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IPlanActivator, PlanActivator>();
        services.AddScoped<IOnlinePaymentService, OnlinePaymentService>();
        services.AddScoped<IDailyTask, OnlinePaymentTask>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddScoped<IPlatformService, PlatformService>();
        services.AddScoped<IApiUsageService, ApiUsageService>();
        services.AddScoped<IReminderSettingsService, ReminderSettingsService>();
        services.AddScoped<IInvoiceMailer, InvoiceMailer>();
        services.AddScoped<IDailyTask, ReminderTask>();
        services.AddScoped<IDailyTask, ApiUsageRetentionTask>();
        services.AddSingleton<ShortLinkHosts>();
        services.AddSingleton<IDomainDirectory, DomainDirectory>();
        services.AddScoped<IShortLinks, ShortLinks>();
        services.AddScoped<IDomainService, DomainService>();
        services.AddScoped<IBrandingService, BrandingService>();
        services.AddScoped<IDailyTask, DomainCheckTask>();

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
