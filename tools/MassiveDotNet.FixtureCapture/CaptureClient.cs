using System.Net;
using System.Net.Http.Headers;

namespace MassiveDotNet.FixtureCapture;

/// <summary>Fetches one bounded raw REST response from the Massive API origin.</summary>
internal sealed class CaptureClient : IDisposable
{
    private const string Origin = "https://api.massive.com";
    private const int MaxResponseBytes = 8 * 1024 * 1024;
    // The cap lets the capture deadline expire before HttpClient's default 100-second timer.
    private const int MaxTimeoutMilliseconds = 90_000;

    private readonly HttpClient _client;
    private readonly int _timeoutMilliseconds;

    /// <summary>Takes ownership of the handler and sets a deadline for the full fetch.</summary>
    internal CaptureClient(HttpMessageHandler handler, int timeoutMilliseconds = MaxTimeoutMilliseconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(timeoutMilliseconds);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timeoutMilliseconds, MaxTimeoutMilliseconds);
        _client = new HttpClient(handler, disposeHandler: true);
        _timeoutMilliseconds = timeoutMilliseconds;
    }

    /// <summary>Creates the local capture handler without redirect, cookie or response draining behavior.</summary>
    internal static SocketsHttpHandler CreateProductionHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        MaxResponseDrainSize = 0,
    };

    /// <summary>Sends an escaped manifest target and returns the first successful response body.</summary>
    internal async Task<byte[]> FetchAsync(string target, string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // The leading slash keeps the request authority fixed even if a caller bypasses manifest validation.
        if (!target.StartsWith('/'))
        {
            throw new CaptureRequestException();
        }

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // ResponseHeadersRead ends HttpClient's own timeout at the headers.
        timeout.CancelAfter(_timeoutMilliseconds);
        CancellationToken token = timeout.Token;

        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, Origin + target);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode != HttpStatusCode.OK)
            {
                throw new CaptureRequestException((int)response.StatusCode);
            }

            if (response.Content.Headers.ContentLength > MaxResponseBytes)
            {
                throw new CaptureRequestException();
            }

            using Stream stream = await response.Content.ReadAsStreamAsync(token);
            using MemoryStream body = new();
            byte[] buffer = new byte[8192];
            int read;
            while ((read = await stream.ReadAsync(buffer.AsMemory(), token)) != 0)
            {
                if (read > MaxResponseBytes - body.Length)
                {
                    throw new CaptureRequestException();
                }

                body.Write(buffer, 0, read);
            }

            token.ThrowIfCancellationRequested();
            return body.ToArray();
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or
            OperationCanceledException or TimeoutException or FormatException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new CaptureRequestException();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _client.Dispose();
}

/// <summary>A request failure with a numeric status when the server returned one.</summary>
internal sealed class CaptureRequestException(int? statusCode = null) : Exception(
    statusCode is int code ? FormattableString.Invariant($"HTTP {code}.") : "Request failed.")
{
    /// <summary>The status of a refused request, or null for a transport or body failure.</summary>
    internal int? StatusCode { get; } = statusCode;
}
