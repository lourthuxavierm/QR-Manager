using Microsoft.EntityFrameworkCore;
using QrManager.Domain.Entities;

namespace QrManager.Infrastructure.Data.Configurations;

/// <summary>
/// Entity to table. Column names, enum storage and tenant filters come from <see cref="ModelConventions"/>; constraints,
/// indexes and defaults are in <c>backend/database/schema</c>, which is the source of truth for the schema (ADR-0003).
/// </summary>
public static class TableMappings
{
    public static void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().ToTable("users");
        modelBuilder.Entity<RefreshToken>().ToTable("refresh_tokens");
        modelBuilder.Entity<SignupRequest>().ToTable("signup_requests");
        modelBuilder.Entity<PasswordResetToken>().ToTable("password_reset_tokens");
        modelBuilder.Entity<UserAuthenticator>().ToTable("user_authenticators");
        modelBuilder.Entity<UserRecoveryCode>().ToTable("user_recovery_codes");
        modelBuilder.Entity<UserExternalLogin>().ToTable("user_external_logins");
        modelBuilder.Entity<ExternalSignIn>().ToTable("external_sign_ins");
        modelBuilder.Entity<SignInChallenge>().ToTable("sign_in_challenges");
        modelBuilder.Entity<Organization>().ToTable("organizations");
        modelBuilder.Entity<OrganizationMembership>().ToTable("organization_users");
        modelBuilder.Entity<OrganizationInvitation>().ToTable("organization_invitations");
        modelBuilder.Entity<Branch>().ToTable("branches");
        modelBuilder.Entity<Permission>().ToTable("permissions");
        modelBuilder.Entity<Role>().ToTable("roles");
        modelBuilder.Entity<RolePermission>().ToTable("role_permissions").HasKey(x => new { x.RoleId, x.PermissionId });
        modelBuilder.Entity<UserRole>().ToTable("user_roles");

        modelBuilder.Entity<QrCode>().ToTable("qr_codes");
        modelBuilder.Entity<QrDestination>().ToTable("qr_destinations");
        modelBuilder.Entity<QrDesign>().ToTable("qr_designs");
        modelBuilder.Entity<QrTag>().ToTable("qr_tags");
        modelBuilder.Entity<QrCodeTag>().ToTable("qr_code_tag_mappings").HasKey(x => new { x.OrganizationId, x.QrCodeId, x.TagId });
        modelBuilder.Entity<QrTemplate>().ToTable("qr_templates");
        modelBuilder.Entity<QrSchedule>().ToTable("qr_schedules");
        modelBuilder.Entity<QrPasswordSetting>().ToTable("qr_password_settings");
        modelBuilder.Entity<QrRule>().ToTable("qr_rules");
        modelBuilder.Entity<QrRuleCondition>().ToTable("qr_rule_conditions");
        modelBuilder.Entity<QrRuleDestination>().ToTable("qr_rule_destinations");

        modelBuilder.Entity<Campaign>().ToTable("campaigns");
        modelBuilder.Entity<CampaignQrCode>().ToTable("campaign_qr_codes").HasKey(x => new { x.OrganizationId, x.CampaignId, x.QrCodeId });
        modelBuilder.Entity<BulkJob>().ToTable("bulk_jobs");
        modelBuilder.Entity<BulkJobItem>().ToTable("bulk_job_items");
        modelBuilder.Entity<ScanEvent>().ToTable("qr_scan_events");
        modelBuilder.Entity<ScanDailyAggregate>().ToTable("qr_scan_daily_aggregates");

        modelBuilder.Entity<SubscriptionPlan>().ToTable("subscription_plans");
        modelBuilder.Entity<PlanEntitlement>().ToTable("plan_entitlements");
        modelBuilder.Entity<Subscription>().ToTable("subscriptions");
        modelBuilder.Entity<Invoice>().ToTable("invoices");
        modelBuilder.Entity<InvoiceLine>().ToTable("invoice_line_items");
        modelBuilder.Entity<PaymentTransaction>().ToTable("payment_transactions");
        modelBuilder.Entity<PaymentGatewayEvent>().ToTable("payment_gateway_events");
        modelBuilder.Entity<ApiKey>().ToTable("api_keys");
        modelBuilder.Entity<ApiKeyScope>().ToTable("api_key_scopes").HasKey(x => new { x.ApiKeyId, x.ScopeCode });
        modelBuilder.Entity<ApiUsageLog>().ToTable("api_usage_logs");
        modelBuilder.Entity<ReminderSettings>().ToTable("reminder_settings");

        modelBuilder.Entity<AuditLog>().ToTable("audit_logs");
        modelBuilder.Entity<SecurityEvent>().ToTable("security_events");
        modelBuilder.Entity<WebhookEndpoint>().ToTable("webhook_endpoints");
        modelBuilder.Entity<WebhookDelivery>().ToTable("webhook_deliveries");
        modelBuilder.Entity<AbuseReport>().ToTable("abuse_reports");
        modelBuilder.Entity<BlockedDomain>().ToTable("blocked_domains");

        modelBuilder.Entity<CustomDomain>().ToTable("domain_verifications");
        modelBuilder.Entity<OrganizationBranding>().ToTable("organization_branding");
    }
}
