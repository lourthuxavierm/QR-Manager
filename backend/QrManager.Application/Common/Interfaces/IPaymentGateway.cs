using QrManager.Application.Common.Exceptions;

namespace QrManager.Application.Common.Interfaces;

/// <summary>What the gateway says about one payment. Holds no card, phone or email details.</summary>
/// <param name="RefundedAmount">Total refunded so far, not the last refund.</param>
/// <param name="ErrorCode">The gateway's code for a failed payment.</param>
public sealed record GatewayPayment(string PaymentRef, string? OrderRef, decimal Amount, string Currency, bool IsAuthorized, bool IsCaptured, decimal RefundedAmount, string? ErrorCode = null);

public enum GatewayEventKind
{
    /// <summary>Not used here. Answer it, so the gateway stops sending it.</summary>
    Other,
    /// <summary>Money was collected or refunded: <see cref="GatewayEvent.Payment"/> is the state to record.</summary>
    PaymentChanged,
    /// <summary>One attempt failed. The customer can try the same order again.</summary>
    PaymentFailed,
}

/// <param name="EventRef">The same for every delivery of one event.</param>
public sealed record GatewayEvent(string EventRef, string Type, GatewayEventKind Kind, GatewayPayment? Payment);

/// <summary>An online payment provider. Amounts are in currency units; the implementation converts them.</summary>
public interface IPaymentGateway
{
    /// <summary>Stored with each payment and used in the webhook address, e.g. RAZORPAY.</summary>
    string Name { get; }
    /// <summary>False until the owner has set the keys. Payments are then confirmed by hand only.</summary>
    bool IsConfigured { get; }
    /// <summary>The key the browser needs to open the payment window. Not a secret.</summary>
    string PublicKey { get; }
    bool Supports(string currency);

    /// <summary>Creates an order for an exact amount and returns its reference.</summary>
    Task<string> CreateOrderAsync(decimal amount, string currency, string receipt, string invoiceNumber, CancellationToken ct = default);

    /// <summary>The payments made on an order, or null when the gateway doesn't know the order (for example after the keys changed).</summary>
    Task<IReadOnlyList<GatewayPayment>?> ListPaymentsAsync(string orderRef, CancellationToken ct = default);

    /// <summary>Checks the signature the browser received. It proves the payment belongs to the order, not that it was collected.</summary>
    bool VerifyCheckout(string orderRef, string paymentRef, string signature);

    /// <summary>Verifies the signature over the raw body, then reads the event. Null when the signature is wrong.</summary>
    GatewayEvent? ReadEvent(byte[] body, Func<string, string?> header);
}

/// <summary>The gateway can't be reached or refused a call. The details are in the server log.</summary>
public sealed class PaymentGatewayException() : AppException("Online payment isn't available right now. Try again in a few minutes.");
