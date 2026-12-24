using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using QrManager.Application.Common.Interfaces;
using QrManager.Infrastructure.Services;

namespace QrManager.Tests;

/// <summary>The adapter against recorded answers. Nothing here calls Razorpay.</summary>
public sealed class RazorpayGatewayTests : HttpMessageHandler
{
    private const string Captured = """
        {"entity":"event","event":"payment.captured","contains":["payment"],"payload":{"payment":{"entity":{"id":"pay_A1","entity":"payment","amount":49900,"currency":"INR","status":"captured",
        "order_id":"order_A1","captured":true,"amount_refunded":0,"refund_status":null,"email":"asha@example.com","contact":"+919999999999","error_code":null}}}}
        """;
    private HttpStatusCode _status = HttpStatusCode.OK;
    private string _answer = "{}";
    private HttpRequestMessage? _request;
    private string? _sent;

    private RazorpayGateway Create(string keyId = "rzp_test_1", string secret = "key-secret", string webhook = "hook-secret") =>
        new(new HttpClient(this, false) { BaseAddress = new Uri("https://gateway.test/v1/") }, Options.Create(new RazorpayOptions { KeyId = keyId, KeySecret = secret, WebhookSecret = webhook }), NullLogger<RazorpayGateway>.Instance);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        (_request, _sent) = (request, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
        return new HttpResponseMessage(_status) { Content = new StringContent(_answer) };
    }

    private static string Hmac(string secret, string text) => Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(text)));
    private static GatewayEvent? Read(string body, string? signature = null, string? id = "evt_1") => new RazorpayGatewayTests().Create().ReadEvent(Encoding.UTF8.GetBytes(body),
        name => name switch { "X-Razorpay-Signature" => signature ?? Hmac("hook-secret", body), "X-Razorpay-Event-Id" => id, _ => null });

    [Theory]
    [InlineData("", "s", "w")]
    [InlineData("k", " ", "w")]
    [InlineData("k", "s", "")]
    public void It_is_off_until_all_three_settings_are_there(string key, string secret, string webhook)
    {
        var gateway = Create(key, secret, webhook);
        Assert.False(gateway.IsConfigured);
        Assert.False(gateway.VerifyCheckout("order_A1", "pay_A1", Hmac(secret, "order_A1|pay_A1")));
        Assert.Null(gateway.ReadEvent(Encoding.UTF8.GetBytes(Captured), _ => Hmac(webhook, Captured)));
    }

    [Fact]
    public async Task An_order_is_sent_in_paise_and_the_answer_must_match()
    {
        _answer = """{"id":"order_A1","amount":58882,"currency":"INR","status":"created"}""";
        Assert.Equal("order_A1", await Create().CreateOrderAsync(588.82m, "INR", "inv1-x", "QRM-1-0001"));
        Assert.Equal("https://gateway.test/v1/orders", _request!.RequestUri!.ToString());
        Assert.Equal(Convert.ToBase64String("rzp_test_1:key-secret"u8), _request.Headers.Authorization!.Parameter);
        Assert.Contains("\"amount\":58882,", _sent);

        await Assert.ThrowsAsync<PaymentGatewayException>(() => Create().CreateOrderAsync(588.83m, "INR", "inv1-x", "QRM-1-0001"));
        await Assert.ThrowsAsync<ArgumentException>(() => Create().CreateOrderAsync(1.005m, "INR", "inv1-x", "QRM-1-0001"));
        (_status, _answer) = (HttpStatusCode.Unauthorized, "{}");
        await Assert.ThrowsAsync<PaymentGatewayException>(() => Create().CreateOrderAsync(588.82m, "INR", "inv1-x", "QRM-1-0001"));
        (_status, _answer) = (HttpStatusCode.OK, "<html>");
        await Assert.ThrowsAsync<PaymentGatewayException>(() => Create().CreateOrderAsync(588.82m, "INR", "inv1-x", "QRM-1-0001"));
    }

    [Fact]
    public async Task Payments_of_an_order_are_read_and_an_unknown_order_is_null()
    {
        _answer = """
            {"entity":"collection","count":3,"items":[{"id":"pay_1","amount":49900,"currency":"INR","status":"failed","captured":true,"order_id":"order_A1","error_code":"BAD_REQUEST_ERROR"},
            {"id":"pay_2","amount":49900,"currency":"INR","status":"captured","captured":true,"order_id":"order_A1","amount_refunded":100},{"id":"pay_3","amount":49900,"currency":"INR","status":"captured","captured":true,"order_id":"order_B"}]}
            """;
        var payments = await Create().ListPaymentsAsync("order_A1");
        Assert.Equal([("pay_1", false, 0m), ("pay_2", true, 1m)], payments!.Select(p => (p.PaymentRef, p.IsCaptured, p.RefundedAmount)));
        _status = HttpStatusCode.BadRequest;
        Assert.Null(await Create().ListPaymentsAsync("order_A1"));
        _status = HttpStatusCode.ServiceUnavailable;
        await Assert.ThrowsAsync<PaymentGatewayException>(() => Create().ListPaymentsAsync("order_A1"));
    }

    [Fact]
    public void The_checkout_signature_covers_order_and_payment()
    {
        var signature = Hmac("key-secret", "order_A1|pay_A1");
        Assert.True(Create().VerifyCheckout("order_A1", "pay_A1", signature));
        Assert.False(Create().VerifyCheckout("order_B1", "pay_A1", signature));
        Assert.False(Create().VerifyCheckout("order_A1", "pay_B1", signature));
        Assert.False(Create().VerifyCheckout("order_A1", "pay_A1", Hmac("hook-secret", "order_A1|pay_A1")));
        foreach (var bad in new[] { "", "zz", signature[..^2], signature[..^1] + "é" }) Assert.False(Create().VerifyCheckout("order_A1", "pay_A1", bad));
    }

    [Fact]
    public void A_webhook_is_verified_over_the_raw_body()
    {
        var read = Read(Captured)!;
        Assert.Equal(("evt_1", GatewayEventKind.PaymentChanged), (read.EventRef, read.Kind));
        Assert.Equal(new GatewayPayment("pay_A1", "order_A1", 499m, "INR", false, true, 0m), read.Payment);
        Assert.Null(Read(Captured + " ", Hmac("hook-secret", Captured)));
        Assert.Null(Read(Captured, Hmac("key-secret", Captured)));
        Assert.Null(Read(Captured, ""));
        // Without a usable event id, the body identifies the event.
        Assert.StartsWith("sha256_", Read(Captured, id: null)!.EventRef);
        Assert.Equal(Read(Captured, id: null)!.EventRef, Read(Captured, id: "bad id\n")!.EventRef);
    }

    [Theory]
    [InlineData("not json", GatewayEventKind.Other)]
    [InlineData("[]", GatewayEventKind.Other)]
    [InlineData("""{"event":"payment.authorized","payload":{}}""", GatewayEventKind.Other)]
    [InlineData("""{"event":"payment.captured","payload":{"payment":null}}""", GatewayEventKind.PaymentChanged)]
    [InlineData("""{"event":"payment.captured","payload":{"payment":{"entity":{"id":"pay_1","amount":"49900","currency":"INR"}}}}""", GatewayEventKind.PaymentChanged)]
    [InlineData("""{"event":"payment.captured","payload":{"payment":{"entity":{"id":"pay_1","amount":-5,"currency":"INR"}}}}""", GatewayEventKind.PaymentChanged)]
    public void Signed_events_without_a_usable_payment_are_answered_and_ignored(string body, GatewayEventKind kind)
    {
        var read = Read(body)!;
        Assert.Equal(kind, read.Kind);
        Assert.Null(read.Payment);
    }

    [Fact]
    public void An_automatic_refund_of_uncollected_money_is_not_a_payment() =>
        Assert.False(Read(Captured.Replace("payment.captured", "refund.processed").Replace("\"status\":\"captured\"", "\"status\":\"refunded\"").Replace("\"captured\":true", "\"captured\":false"))!.Payment!.IsCaptured);
}
