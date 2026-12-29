using System.Text;

namespace KeepWarm.Models;

/// <summary>
/// Immutable outgoing method and optional text.
/// </summary>
public sealed record Payload
{
    /// <summary>
    /// Checks supported verbs, body presence, encoding and length.
    /// </summary>
    /// <param name="method">
    /// HTTP method.
    /// </param>
    /// <param name="body">
    /// Optional text.
    /// </param>
    /// <param name="contentType">
    /// Validated media type.
    /// </param>
    public Payload(string? method, string? body, string? contentType)
    {
        if (method is not ("GET" or "POST" or "PUT" or "DELETE"))
        {
            throw new InvalidFieldException("method", "Use GET, POST, PUT or DELETE.");
        }

        if (body != null && method is not ("POST" or "PUT"))
        {
            throw new InvalidFieldException("body", "Only POST and PUT accept a body.");
        }

        if (body?.Contains(char.MinValue) == true)
        {
            throw new InvalidFieldException("body", "Remove embedded NUL characters.");
        }

        if (body != null && Encoding.UTF8.GetByteCount(body) > MAX_BYTES)
        {
            throw new InvalidFieldException("body", "Maximum size is 64 KiB.");
        }

        if (body != null ? contentType is not ("application/json" or "text/plain")
            : contentType != null)
        {
            throw new InvalidFieldException("contentType", "Select JSON or plain text for a body.");
        }

        Method = method;
        Body = body;
        ContentType = contentType;
    }

    /// <summary>
    /// Uppercase HTTP verb.
    /// </summary>
    public string Method { get; }
    /// <summary>
    /// Exact text for execution only.
    /// </summary>
    public string? Body { get; }
    /// <summary>
    /// Optional media type.
    /// </summary>
    public string? ContentType { get; }

    private const int MAX_BYTES = 64 * 1024;
}
