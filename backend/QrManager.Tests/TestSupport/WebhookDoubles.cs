using QrManager.Application.Common.Interfaces;

namespace QrManager.Tests.TestSupport;

public sealed record ReceivedWebhook(string Url, string Body, IReadOnlyDictionary<string, string> Headers);

/// <summary>A customer's server that answers whatever the test sets.</summary>
public sealed class FakeWebhookReceiver : IWebhookSender
{
    public List<ReceivedWebhook> Received { get; } = [];
    public Func<WebhookResponse> Answer { get; set; } = () => new(200, "ok", null);

    public Task<WebhookResponse> SendAsync(string url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        Received.Add(new ReceivedWebhook(url, body, headers));
        return Task.FromResult(Answer());
    }
}

public sealed class FakeRequestContext : IRequestContext
{
    public string? IpAddress { get; set; } = "8.8.4.4";
    public string? UserAgent { get; set; } = "Chrome on Windows";
    public string? RequestId { get; set; } = "request-1";
}
