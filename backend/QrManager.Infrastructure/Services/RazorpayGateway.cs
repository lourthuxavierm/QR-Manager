using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

/// <summary>Section <c>Razorpay</c>. Online payment is off unless all three secrets are set.</summary>
public sealed class RazorpayOptions
{
    public string KeyId { get; set; } = "";
    public string KeySecret { get; set; } = "";
    public string WebhookSecret { get; set; } = "";
    public string ApiBaseUrl { get; set; } = "https://api.razorpay.com/v1/";

    public bool IsComplete => !string.IsNullOrWhiteSpace(KeyId) && !string.IsNullOrWhiteSpace(KeySecret) && !string.IsNullOrWhiteSpace(WebhookSecret);
}

/// <summary>
/// Razorpay Orders API, Standard Checkout signatures and webhooks. Only the fields named here are read: the events also
/// hold phone numbers, email addresses and card details, which are never stored or logged.
/// </summary>
public sealed partial class RazorpayGateway(HttpClient http, IOptions<RazorpayOptions> options, ILogger<RazorpayGateway> logger) : IPaymentGateway
{
    private readonly RazorpayOptions _options = options.Value;

    public string Name => "RAZORPAY";
    public bool IsConfigured => _options.IsComplete;
    public string PublicKey => _options.KeyId.Trim();
    public bool Supports(string currency) => currency == "INR";

    public static void Configure(IServiceProvider services, HttpClient client)
    {
        var address = new Uri(services.GetRequiredService<IOptions<RazorpayOptions>>().Value.ApiBaseUrl.TrimEnd('/') + "/");
        if (address.Scheme != Uri.UriSchemeHttps && !address.IsLoopback) throw new InvalidOperationException("Razorpay:ApiBaseUrl must be an https address.");
        client.BaseAddress = address;
        client.Timeout = TimeSpan.FromSeconds(10);
        client.MaxResponseContentBufferSize = 1024 * 1024;
    }

    public async Task<string> CreateOrderAsync(decimal amount, string currency, string receipt, string invoiceNumber, CancellationToken ct = default)
    {
        var minor = amount * 100;
        if (!Supports(currency) || minor < 100 || minor != decimal.Truncate(minor)) throw new ArgumentException("This amount can't be paid online.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "orders")
        {
            // A string, so the request has a Content-Length instead of being sent in chunks.
            Content = new StringContent(JsonSerializer.Serialize(new { amount = decimal.ToInt64(minor), currency, receipt, notes = new { invoice = invoiceNumber } }), Encoding.UTF8, "application/json"),
        };
        using var answer = await SendAsync(request, false, ct);
        var order = answer!.RootElement;
        if (Reference(order, "id") is not { } id || Number(order, "amount") != decimal.ToInt64(minor) || Text(order, "currency") != currency)
        {
            logger.LogError("Razorpay answered a new order with other values than requested.");
            throw new PaymentGatewayException();
        }
        return id;
    }

    public async Task<IReadOnlyList<GatewayPayment>?> ListPaymentsAsync(string orderRef, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"orders/{Uri.EscapeDataString(orderRef)}/payments");
        using var answer = await SendAsync(request, true, ct);
        if (answer is null) return null;
        if (Child(answer.RootElement, "items") is not { ValueKind: JsonValueKind.Array } items)
        {
            logger.LogError("Razorpay answered a list of payments without items.");
            throw new PaymentGatewayException();
        }
        // The question names the order; an answer about another one is not used.
        return [.. items.EnumerateArray().Select(ReadPayment).OfType<GatewayPayment>().Where(p => p.OrderRef is null || p.OrderRef == orderRef)];
    }

    /// <summary>HMAC-SHA256 of "order_id|payment_id" with the key secret. The order comes from our database, not from the browser.</summary>
    public bool VerifyCheckout(string orderRef, string paymentRef, string signature) =>
        IsConfigured && IsReference(paymentRef) && Matches(_options.KeySecret, Encoding.UTF8.GetBytes($"{orderRef}|{paymentRef}"), signature);

    public GatewayEvent? ReadEvent(byte[] body, Func<string, string?> header)
    {
        if (!IsConfigured || !Matches(_options.WebhookSecret, body, header("X-Razorpay-Signature"))) return null;
        // The signature does not cover this header, so a replay can carry another id. Recording a payment twice is prevented by its own reference.
        var eventRef = header("X-Razorpay-Event-Id") is { } sent && IsReference(sent) ? sent : $"sha256_{Convert.ToHexStringLower(SHA256.HashData(body))}";
        try
        {
            using var document = JsonDocument.Parse(body);
            var type = Text(document.RootElement, "event") is { Length: > 0 and <= 60 } name && EventName().IsMatch(name) ? name : "unknown";
            var kind = type switch
            {
                "payment.captured" or "order.paid" or "refund.processed" => GatewayEventKind.PaymentChanged,
                "payment.failed" => GatewayEventKind.PaymentFailed,
                _ => GatewayEventKind.Other,
            };
            if (kind == GatewayEventKind.Other) return new(eventRef, type, kind, null);
            var payment = Child(Child(Child(document.RootElement, "payload"), "payment"), "entity") is { } entity ? ReadPayment(entity) : null;
            if (payment is null) logger.LogError("Razorpay event {Type} {Event} has no readable payment.", type, eventRef);
            return new(eventRef, type, kind, payment);
        }
        catch (JsonException)
        {
            // Correctly signed, so sending it again would not help.
            logger.LogError("Razorpay event {Event} is not valid JSON.", eventRef);
            return new(eventRef, "unknown", GatewayEventKind.Other, null);
        }
    }

    private static GatewayPayment? ReadPayment(JsonElement p)
    {
        if (Reference(p, "id") is not { } id || Number(p, "amount") is not (> 0 and var amount) || Text(p, "currency") is not { Length: 3 } currency || !currency.All(char.IsAsciiLetterUpper)) return null;
        var status = Text(p, "status");
        var error = Text(p, "error_code");
        return new GatewayPayment(id, Reference(p, "order_id"), amount / 100m, currency, status == "authorized",
            // A refund that never was a collection keeps captured = false. A failed payment is never money, whatever the flag says.
            Child(p, "captured") is { ValueKind: JsonValueKind.True } && status is "captured" or "refunded",
            Math.Max(0, Number(p, "amount_refunded") ?? 0) / 100m, error is not null && ErrorName().IsMatch(error) ? error : null);
    }

    /// <summary>Null when <paramref name="mayBeUnknown"/> and Razorpay doesn't know the record.</summary>
    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, bool mayBeUnknown, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{PublicKey}:{_options.KeySecret.Trim()}")));
        try
        {
            using var response = await http.SendAsync(request, ct);
            // Razorpay answers 400 for an id it does not know.
            if (mayBeUnknown && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound) return null;
            if (response.IsSuccessStatusCode) return JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct));
            // The body can repeat customer data, so only the status is logged.
            logger.LogError("Razorpay refused {Method} with status {Status}.", request.Method, (int)response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogError(ex, "Razorpay can't be reached or gave an unreadable answer.");
        }
        throw new PaymentGatewayException();
    }

    private static bool Matches(string secret, byte[] message, string? signature)
    {
        if (signature is not { Length: 64 } || !signature.All(char.IsAsciiHexDigit)) return false;
        return CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret.Trim()), message), Convert.FromHexString(signature));
    }

    private static JsonElement? Child(JsonElement? parent, string name) => parent is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var value) ? value : null;
    private static string? Text(JsonElement parent, string name) => Child(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    private static long? Number(JsonElement parent, string name) => Child(parent, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;
    private static string? Reference(JsonElement parent, string name) => Text(parent, name) is { } text && IsReference(text) ? text : null;
    private static bool IsReference(string text) => ReferenceFormat().IsMatch(text);

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,80}\z")]
    private static partial Regex ReferenceFormat();
    [GeneratedRegex(@"^[a-z0-9_.]+\z")]
    private static partial Regex EventName();
    [GeneratedRegex(@"^[A-Z_]{1,60}\z")]
    private static partial Regex ErrorName();
}
