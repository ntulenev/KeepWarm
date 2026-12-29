namespace KeepWarm.Tests;

internal sealed class ChannelFixture : HttpMessageHandler, IHttpClientFactory
{
    internal List<(Uri Endpoint, string Payload)> Requests { get; } = [];

    public HttpClient CreateClient(string name) => new(this, false);

    protected async override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        Requests.Add((request.RequestUri!, await request.Content!.ReadAsStringAsync(cancellationToken)));
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
    }
}
