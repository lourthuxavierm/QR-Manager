namespace QrManager.Application.Common.Models;

/// <summary>Section <c>App</c>.</summary>
public sealed class AppOptions
{
    /// <summary>Start of the short links printed in dynamic codes: https://qr.antonysoft.com/r in Production. Changing it breaks printed codes.</summary>
    public string ShortLinkBaseUrl { get; set; } = "http://localhost:5280/r";

    /// <summary>Origin of the web app, used in emailed links.</summary>
    public string WebBaseUrl { get; set; } = "http://localhost:3000";

    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>GST percent added to subscription invoices. Leave 0 until the company is GST-registered.</summary>
    public decimal InvoiceTaxRatePercent { get; set; }

    /// <summary>Shown on unpaid invoices: how to pay while no payment gateway is connected.</summary>
    public string PaymentInstructions { get; set; } = "Contact us to complete the payment.";

    /// <summary>Days to keep individual scan events; 0 keeps them. Daily totals are always kept. 366 covers the longest report period.</summary>
    public int ScanRetentionDays { get; set; } = 366;

    /// <summary>Days to keep the API usage log; 0 keeps it.</summary>
    public int ApiUsageRetentionDays { get; set; } = 90;

    /// <summary>Days to keep security events (sign-ins with addresses); 0 keeps them.</summary>
    public int SecurityEventRetentionDays { get; set; } = 366;

    /// <summary>Platform administrators must use two-step verification. Can be switched off in Development only.</summary>
    public bool RequireAdminTwoStep { get; set; } = true;

    /// <summary>A public https address. Outside Development anything else would be printed in codes that no phone can open.</summary>
    public bool HasPublicShortLink => Uri.TryCreate(ShortLinkBaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && uri.HostNameType == UriHostNameType.Dns && uri.Host.Contains('.') && !uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);

    public string ShortLink(string code) => $"{ShortLinkBaseUrl.TrimEnd('/')}/{code}";
}
