namespace KeepWarm.Tests;

internal sealed class StubTransport(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    : HttpMessageHandler, IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(this, false);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken) => send(request, cancellationToken);
}
