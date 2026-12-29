using KeepWarm.Abstractions.Application;
using KeepWarm.Routing;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Caching.Memory;

namespace KeepWarm.Security;

/// <summary>
/// Supplies request-scoped services to the access boundary.
/// </summary>
internal sealed class SessionGate
{
    /// <summary>
    /// Captures the following middleware.
    /// </summary>
    /// <param name="next">
    /// Remaining pipeline.
    /// </param>
    public SessionGate(RequestDelegate next)
    {
        _next = next;
    }

    /// <summary>
    /// Applies access policy before endpoint invocation.
    /// </summary>
    /// <param name="http">
    /// Incoming request.
    /// </param>
    /// <param name="access">
    /// Credential checker.
    /// </param>
    /// <param name="cache">
    /// Session store.
    /// </param>
    /// <param name="csrf">
    /// Antiforgery validator.
    /// </param>
    /// <returns>
    /// Completion of the guarded pipeline.
    /// </returns>
    public Task InvokeAsync(HttpContext http, IAccess access, IMemoryCache cache,
        IAntiforgery csrf) => Sessions.GuardAsync(http, _next, access, cache, csrf);

    private readonly RequestDelegate _next;
}
