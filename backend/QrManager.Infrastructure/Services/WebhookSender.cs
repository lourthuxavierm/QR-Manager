using System.Net;
using System.Net.Sockets;
using System.Text;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;

namespace QrManager.Infrastructure.Services;

/// <summary>
/// Posts to addresses that customers choose, so it must not become a way into our own network. The address is resolved and
/// checked in the connect step and that exact address is used: a name that changes its answer afterwards gains nothing.
/// </summary>
public sealed class WebhookSender : IWebhookSender, IDisposable
{
    /// <summary>For the whole request, from the name lookup to the end of the answer.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    public const int MaxBodyBytes = 1024;
    private const int HttpsPort = 443;
    private readonly HttpClient _client;

    public WebhookSender(HttpMessageHandler handler) => _client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    /// <param name="isAllowed">Which addresses may be used; the default is public addresses only.</param>
    public static SocketsHttpHandler CreateHandler(Func<IPAddress, bool>? isAllowed = null) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false, // a proxy would connect for us, past the check
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        ActivityHeadersPropagator = null, // no internal trace IDs to customers
        MaxResponseHeadersLength = 16,
        PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(15),
        ConnectCallback = (context, ct) => ConnectAsync(context.DnsEndPoint, isAllowed ?? PublicAddress.IsPublic, ct),
    };

    public async Task<WebhookResponse> SendAsync(string url, string body, IReadOnlyDictionary<string, string> headers, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return new WebhookResponse(null, null, "The link is not an https address.");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        int? status = null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.TryAddWithoutValidation("User-Agent", "QrManager-Webhooks/1.0");
            foreach (var (name, value) in headers) request.Headers.TryAddWithoutValidation(name, value);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            status = (int)response.StatusCode;
            return new WebhookResponse(status, await ReadStartAsync(response, limit.Token), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The status counts even when the rest of the answer is too slow.
            return status is null ? new WebhookResponse(null, null, "No answer within 10 seconds.") : new WebhookResponse(status, null, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return status is null ? new WebhookResponse(null, null, Explain(ex)) : new WebhookResponse(status, null, null);
        }
    }

    public void Dispose() => _client.Dispose();

    private static async ValueTask<Stream> ConnectAsync(DnsEndPoint target, Func<IPAddress, bool> isAllowed, CancellationToken ct)
    {
        if (target.Port != HttpsPort) throw new RefusedAddressException();
        var addresses = IPAddress.TryParse(target.Host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(target.Host, ct);
        // One private address among public ones is no honest setup, so it refuses the whole name.
        if (addresses.Length == 0 || !addresses.All(isAllowed)) throw new RefusedAddressException();
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, HttpsPort, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<string?> ReadStartAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[MaxBodyBytes];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (length == 0) return null;
        // PostgreSQL text can't hold a zero character, and other control characters only confuse the screen.
        return new string([.. Encoding.UTF8.GetString(buffer, 0, length).Where(c => !char.IsControl(c) || c is '\n' or '\t')]);
    }

    private static string Explain(Exception exception)
    {
        for (var e = exception; e is not null; e = e.InnerException!)
        {
            if (e is RefusedAddressException) return "The address is not a public internet address, so we did not connect.";
            if (e is SocketException { SocketErrorCode: SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain }) return "The domain name was not found.";
        }
        return exception is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } ? "The secure connection failed. Check the certificate."
            : exception is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } ? "We could not connect to the server." : "The connection broke before the server answered.";
    }

    private sealed class RefusedAddressException() : IOException("Refused address.");
}
