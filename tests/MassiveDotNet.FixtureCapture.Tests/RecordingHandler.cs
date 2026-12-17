using System.Net.Http.Headers;

namespace MassiveDotNet.FixtureCapture.Tests;

/// <summary>A request snapshot that remains usable after the original request is disposed.</summary>
internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, AuthenticationHeaderValue? Authorization, byte[]? Content);

/// <summary>Captures requests before returning a scripted response.</summary>
internal sealed class RecordingHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    private readonly List<RecordedRequest> _requests = [];

    internal IReadOnlyList<RecordedRequest> Requests => _requests;

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        byte[]? content = request.Content is { } body ? await body.ReadAsByteArrayAsync(cancellationToken) : null;
        _requests.Add(new(request.Method, request.RequestUri!, request.Headers.Authorization, content));
        return await respond(request, cancellationToken);
    }
}
