namespace QrManager.Application.Common.Models;

/// <summary>Section <c>App</c>.</summary>
public sealed class AppOptions
{
    /// <summary>Public origin of the short links printed in dynamic codes, e.g. https://qr.antonysoft.com. Changing it breaks printed codes.</summary>
    public string ShortLinkBaseUrl { get; set; } = "http://localhost:5280/r";

    /// <summary>Origin of the web app, used in emailed links.</summary>
    public string WebBaseUrl { get; set; } = "http://localhost:3000";

    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>GST percent added to subscription invoices. Leave 0 until the company is GST-registered.</summary>
    public decimal InvoiceTaxRatePercent { get; set; }

    /// <summary>Shown on unpaid invoices: how to pay while no payment gateway is connected.</summary>
    public string PaymentInstructions { get; set; } = "Contact us to complete the payment.";

    /// <summary>Days to keep individual scan events; 0 keeps them. Daily totals are always kept.</summary>
    public int ScanRetentionDays { get; set; }

    public string ShortLink(string code) => $"{ShortLinkBaseUrl.TrimEnd('/')}/{code}";
}
