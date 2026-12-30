using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace KeepWarm.Outbound;

/// <summary>
/// Collects the leaf expiry after the standard TLS handshake on this run.
/// </summary>
internal sealed class CertificateCapture
{
    /// <summary>
    /// Attaches this run to the request without adding network headers.
    /// </summary>
    /// <param name="request">
    /// Request for this attempt.
    /// </param>
    internal void Attach(HttpRequestMessage request) => request.Options.Set(_key, this);

    /// <summary>
    /// Reads the validated peer certificate and returns the stream unchanged.
    /// </summary>
    /// <param name="context">
    /// Connection established by the scheduler handler.
    /// </param>
    /// <param name="token">
    /// Connection cancellation.
    /// </param>
    internal static ValueTask<Stream> ObserveAsync(SocketsHttpPlaintextStreamFilterContext context,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (context.InitialRequestMessage.Options.TryGetValue(_key, out var capture) &&
            context.PlaintextStream is SslStream { RemoteCertificate: X509Certificate2 certificate })
        {
            capture.Expires = certificate.NotAfter.ToUniversalTime();
        }
        return ValueTask.FromResult(context.PlaintextStream);
    }

    /// <summary>
    /// Last observed expiry for this run, absent on HTTP or failed handshakes.
    /// </summary>
    internal DateTimeOffset? Expires { get; private set; }

    private static readonly HttpRequestOptionsKey<CertificateCapture> _key = new(nameof(CertificateCapture));
}
