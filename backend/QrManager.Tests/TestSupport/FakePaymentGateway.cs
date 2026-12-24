using QrManager.Application.Common.Interfaces;

namespace QrManager.Tests.TestSupport;

/// <summary>A gateway in memory. The signature of a payment is "signed:order|payment"; an event is queued under a name that is the webhook body.</summary>
public sealed class FakePaymentGateway : IPaymentGateway
{
    private readonly Dictionary<string, GatewayEvent> _events = [];
    private int _next;

    public string Name => "RAZORPAY";
    public bool IsConfigured { get; set; }
    public bool IsDown { get; set; }
    public string PublicKey => "rzp_test_key";
    public bool Supports(string currency) => currency == "INR";
    public List<(string OrderRef, decimal Amount, string Receipt)> Orders { get; } = [];
    public List<GatewayPayment> Payments { get; } = [];
    /// <summary>Runs while an order is being created, to act as a second request.</summary>
    public Func<Task>? DuringCreate { get; set; }

    public async Task<string> CreateOrderAsync(decimal amount, string currency, string receipt, string invoiceNumber, CancellationToken ct = default)
    {
        if (IsDown) throw new PaymentGatewayException();
        var id = $"order_{Interlocked.Increment(ref _next)}";
        Orders.Add((id, amount, receipt));
        if (DuringCreate is { } act)
        {
            DuringCreate = null;
            await act();
        }
        return id;
    }

    public Task<IReadOnlyList<GatewayPayment>?> ListPaymentsAsync(string orderRef, CancellationToken ct = default) =>
        IsDown ? throw new PaymentGatewayException() : Task.FromResult<IReadOnlyList<GatewayPayment>?>(Orders.Any(o => o.OrderRef == orderRef) ? [.. Payments.Where(p => p.OrderRef == orderRef)] : null);

    public bool VerifyCheckout(string orderRef, string paymentRef, string signature) => signature == Sign(orderRef, paymentRef);
    public static string Sign(string orderRef, string paymentRef) => $"signed:{orderRef}|{paymentRef}";

    public GatewayEvent? ReadEvent(byte[] body, Func<string, string?> header) => _events.GetValueOrDefault(System.Text.Encoding.UTF8.GetString(body));

    /// <summary>The customer pays the order: known to the gateway from now on.</summary>
    public GatewayPayment Pay(string orderRef, decimal? amount = null, string currency = "INR", bool captured = true)
    {
        var payment = new GatewayPayment($"pay_{Interlocked.Increment(ref _next)}", orderRef, amount ?? Orders.Single(o => o.OrderRef == orderRef).Amount, currency, !captured, captured, 0);
        Payments.Add(payment);
        return payment;
    }

    public byte[] Event(string eventRef, GatewayPayment? payment, GatewayEventKind kind = GatewayEventKind.PaymentChanged)
    {
        var name = $"{eventRef}#{Interlocked.Increment(ref _next)}";
        _events[name] = new GatewayEvent(eventRef, "test.event", kind, payment);
        return System.Text.Encoding.UTF8.GetBytes(name);
    }
}
