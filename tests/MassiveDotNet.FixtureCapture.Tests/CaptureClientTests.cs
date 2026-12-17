using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Xunit;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>Exercises the capture transport without contacting the live service.</summary>
public sealed class CaptureClientTests
{
    private const string Key = "fixture-test-token";
    private const string Target = "/v3/reference/tickers/types?asset_class=stocks&locale=us";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Sends one authenticated GET and returns the original bytes even when a cursor is present.</summary>
    [Fact]
    public async Task SendsOneBearerGetAndDoesNotFollowCursor()
    {
        const string json = """{"next_url":"https://example.invalid/elsewhere","results":[{}]}""";
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));
        using CaptureClient client = new(handler);

        byte[] body = await client.FetchAsync(Target, Key, Ct);

        RecordedRequest request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal("https://api.massive.com/v3/reference/tickers/types?asset_class=stocks&locale=us", request.Uri.AbsoluteUri);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", Key), request.Authorization);
        Assert.Null(request.Content);
        Assert.Equal(Encoding.UTF8.GetBytes(json), body);
    }

    /// <summary>Rejects a target that could turn the fixed host into URI user information.</summary>
    [Fact]
    public async Task RejectsTargetsThatCouldChangeTheRequestAuthority()
    {
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using CaptureClient client = new(handler);

        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(
            () => client.FetchAsync("@example.invalid/elsewhere", Key, Ct)), null, "Request failed.");
        Assert.Empty(handler.Requests);
    }

    /// <summary>Uses a handler that avoids redirect, cookie and background body handling.</summary>
    [Fact]
    public void ProductionHandlerDisablesRedirectsAndCookies()
    {
        using SocketsHttpHandler handler = CaptureClient.CreateProductionHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Equal(0, handler.MaxResponseDrainSize);
    }

    /// <summary>Disposes the handler supplied to the capture transport.</summary>
    [Fact]
    public void DisposesTheOwnedHandler()
    {
        using SocketsHttpHandler handler = CaptureClient.CreateProductionHandler();
        using (CaptureClient client = new(handler))
        {
        }

        Assert.Throws<ObjectDisposedException>(() =>
        {
            handler.UseCookies = true;
        });
    }

    /// <summary>Reports a numeric status or fixed transport failure without disclosing server text.</summary>
    [Fact]
    public async Task FailedStatusAndTransportDoNotExposeServerText()
    {
        Queue<Func<HttpResponseMessage>> responses = new([
            () => FailedResponse(HttpStatusCode.Found, new Uri("https://example.invalid/elsewhere")),
            () => FailedResponse(HttpStatusCode.Forbidden),
            () => FailedResponse(HttpStatusCode.TooManyRequests),
            () => throw new HttpRequestException(Key),
        ]);
        RecordingHandler handler = new((_, _) => Task.FromResult(responses.Dequeue()()));
        using CaptureClient client = new(handler);

        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), 302, "HTTP 302.");
        Assert.Single(handler.Requests);
        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), 403, "HTTP 403.");
        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), 429, "HTTP 429.");
        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), null, "Request failed.");
        Assert.Equal(4, handler.Requests.Count);
    }

    /// <summary>Reads a refusal status without opening content even when it advertises an oversized body.</summary>
    [Fact]
    public async Task ReportsNonOkStatusWithoutReadingAnOversizedBody()
    {
        using UnreadableContent body = new();
        body.Headers.ContentLength = 8388609;
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = body,
        }));
        using CaptureClient client = new(handler);

        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), 403, "HTTP 403.");
        Assert.Equal(0, body.Accesses);
    }

    /// <summary>Accepts exactly 8 MiB and rejects the next byte when no content length is supplied.</summary>
    [Fact]
    public async Task RefusesResponsesPastTheBufferLimit()
    {
        byte[] expected = new byte[8388608];
        expected[0] = 0x5a;
        expected[^1] = 0x2e;
        Queue<byte[]> bodies = new([expected, new byte[8388609]]);
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new UnseekableMemoryStream(bodies.Dequeue())),
        }));
        using CaptureClient client = new(handler);

        Assert.Equal(expected, await client.FetchAsync(Target, Key, Ct));
        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), null, "Request failed.");
        Assert.Equal(2, handler.Requests.Count);
    }

    /// <summary>Rejects deadlines outside the capture timeout range.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(90_001)]
    public void RejectsOutOfRangeFetchTimeouts(int timeoutMilliseconds)
    {
        using SocketsHttpHandler handler = CaptureClient.CreateProductionHandler();

        Assert.Throws<ArgumentOutOfRangeException>(nameof(timeoutMilliseconds), () =>
        {
            using CaptureClient client = new(handler, timeoutMilliseconds);
        });
    }

    /// <summary>Accepts the upper bound of the capture timeout range.</summary>
    [Fact]
    public void AcceptsMaximumFetchTimeout()
    {
        using CaptureClient client = new(CaptureClient.CreateProductionHandler(), 90_000);
    }

    /// <summary>Distinguishes an overall fetch timeout from caller cancellation after headers arrive.</summary>
    [Fact]
    public async Task FetchTimeoutAndCallerCancellationCoverTheResponseBody()
    {
        using WaitingReadStream timeoutBody = new();
        using WaitingReadStream cancelledBody = new();
        Queue<WaitingReadStream> bodies = new([timeoutBody, cancelledBody]);
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(bodies.Dequeue()),
        }));
        using CaptureClient client = new(handler, 1_000);

        // Keep the test bounded if a regression leaves the body read pending after headers.
        using CancellationTokenSource watchdog = new(10_000);
        Task<byte[]> timedOut = client.FetchAsync(Target, Key, Ct);
        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => timedOut.WaitAsync(watchdog.Token)),
            null, "Request failed.");
        Assert.True(timeoutBody.ReadStarted.Task.IsCompletedSuccessfully);

        using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Task<byte[]> cancelled = client.FetchAsync(Target, Key, caller.Token);
        await cancelledBody.ReadStarted.Task.WaitAsync(watchdog.Token);
        await caller.CancelAsync();
        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cancelled.WaitAsync(watchdog.Token));
        Assert.Equal(caller.Token, exception.CancellationToken);
    }

    /// <summary>Discards details from an I/O failure opening a successful response body.</summary>
    [Fact]
    public async Task BodyIoFailureDoesNotExposeServerText()
    {
        using UnreadableContent body = new();
        RecordingHandler handler = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = body,
        }));
        using CaptureClient client = new(handler);

        AssertFailure(await Assert.ThrowsAsync<CaptureRequestException>(() => client.FetchAsync(Target, Key, Ct)), null, "Request failed.");
        Assert.Equal(1, body.Accesses);
    }

    private static HttpResponseMessage FailedResponse(HttpStatusCode status, Uri? location = null)
    {
        HttpResponseMessage response = new(status) { ReasonPhrase = Key, Content = new StringContent(Key) };
        response.Headers.Location = location;
        return response;
    }

    private static void AssertFailure(CaptureRequestException exception, int? status, string message)
    {
        Assert.Equal(status, exception.StatusCode);
        Assert.Equal(message, exception.Message);
        Assert.Null(exception.InnerException);
    }

    private sealed class UnreadableContent : HttpContent
    {
        internal int Accesses { get; private set; }

        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken) => throw Fail();

        protected override Task<Stream> CreateContentReadStreamAsync() => throw Fail();

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw Fail();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        private IOException Fail()
        {
            Accesses++;
            return new IOException(Key);
        }
    }

    private sealed class UnseekableMemoryStream(byte[] bytes) : MemoryStream(bytes)
    {
        /// <inheritdoc />
        public override bool CanSeek => false;
    }

    private sealed class WaitingReadStream : MemoryStream
    {
        private readonly TaskCompletionSource<int> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource ReadStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadStarted.TrySetResult();
            return new(_end.Task.WaitAsync(cancellationToken));
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _end.TrySetResult(0);
            }

            base.Dispose(disposing);
        }
    }
}
