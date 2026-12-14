using System.Collections.Concurrent;
using System.Net;

namespace QuickApp.IntegrationTests.Fixtures;

public sealed record RecordedHttpCall(
    HttpMethod Method,
    Uri? RequestUri,
    string? CorrelationId,
    HttpStatusCode StatusCode);

public sealed class RecordingDelegatingHandler : DelegatingHandler
{
    public ConcurrentQueue<RecordedHttpCall> RecordedCalls { get; } = new();

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var correlationId = request.Headers.TryGetValues("X-Correlation-ID", out var values)
            ? values.FirstOrDefault()
            : null;

        var response = await base.SendAsync(request, cancellationToken);

        RecordedCalls.Enqueue(new RecordedHttpCall(
            request.Method,
            request.RequestUri,
            correlationId,
            response.StatusCode));

        return response;
    }
}
