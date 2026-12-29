namespace KeepWarm.Routing;

/// <summary>
/// Consistent problem responses without exception or request data.
/// </summary>
internal static class Errors
{
    /// <summary>
    /// Builds a safe error response.
    /// </summary>
    /// <param name="context">
    /// Current request.
    /// </param>
    /// <param name="status">
    /// HTTP status code.
    /// </param>
    /// <param name="code">
    /// Stable machine identifier.
    /// </param>
    /// <param name="message">
    /// Safe display message.
    /// </param>
    /// <returns>
    /// Problem Details response.
    /// </returns>
    internal static IResult Problem(HttpContext context, int status, string code,
        string message) => Results.Problem(statusCode: status, title: message,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = code,
                ["correlationId"] = context.TraceIdentifier
            });
}
