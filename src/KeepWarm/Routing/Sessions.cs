using System.Reflection;
using System.Security.Claims;

using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Security;
using KeepWarm.Transport;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Caching.Memory;

namespace KeepWarm.Routing;

/// <summary>
/// Same-origin session bootstrap and access checks for both HTTP surfaces.
/// </summary>
internal static class Sessions
{
    /// <summary>
    /// Registers the sign-in flow and minimal status endpoints.
    /// </summary>
    /// <param name="app">
    /// Configured host.
    /// </param>
    internal static void Map(WebApplication app)
    {
        _ = app.MapGet("/ready", async (ISchedules service, IHistory history, CancellationToken token) =>
        {
            var database = await history.AvailableAsync(token);
            var state = service.Read();
            var health = history.Status;
            var scheduler = SchedulerHealth.Inspect(state).Responsive;
            var cleanup = !health.CleanupFailed && state.Now - health.LastCleanup < _cleanupLimit;
            var writer = health.WriterHealthy;
            var code = database && scheduler && cleanup && writer
                ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
            return Results.Json(new { version = _version, database, scheduler, cleanup, writer },
                statusCode: code);
        });
        _ = app.MapGet("/health", () => Results.Ok(new { version = _version }));
        _ = app.MapGet("/api/session", (HttpContext http, IAntiforgery csrf, IPortalSettings settings,
            ISchedules schedules) =>
            Results.Ok(new
            {
                signedIn = http.User.Identity?.IsAuthenticated == true,
                loginName = http.User.FindFirst(LOGIN_CLAIM)?.Value,
                published = settings.Publication.VisibleIn(schedules.Read()),
                readOnly = http.User.IsInRole("viewer"),
                csrf = csrf.GetAndStoreTokens(http).RequestToken,
                version = _version
            }));
        _ = app.MapPost("/api/session", SignIn).RequireRateLimiting("login");
        _ = app.MapDelete("/api/session", (HttpContext http, IMemoryCache cache) =>
        {
            Revoke(http, cache);
            http.Response.Cookies.Delete(COOKIE, Cookie());
            return Results.NoContent();
        });
    }

    /// <summary>
    /// Authenticates before binding request data and validates browser mutations.
    /// </summary>
    /// <param name="http">
    /// Incoming request.
    /// </param>
    /// <param name="next">
    /// Protected pipeline.
    /// </param>
    /// <param name="access">
    /// Credential checker.
    /// </param>
    /// <param name="cache">
    /// Process-local sessions.
    /// </param>
    /// <param name="csrf">
    /// Framework antiforgery service.
    /// </param>
    /// <returns>
    /// Completion of request processing.
    /// </returns>
    internal static async Task GuardAsync(HttpContext http, RequestDelegate next,
        IAccess access, IMemoryCache cache, IAntiforgery csrf)
    {
        var request = http.Request;
        var mcp = request.Path.StartsWithSegments("/mcp");
        var session = request.Path.Equals("/api/session");
        if (!mcp && !request.Path.StartsWithSegments("/api"))
        {
            await next(http);
            return;
        }

        if (request.Headers.Origin.Count > 0 &&
            !string.Equals(request.Headers.Origin, $"https://{request.Host}",
                StringComparison.OrdinalIgnoreCase))
        {
            await DeniedAsync(http);
            return;
        }

        string? identity = null;
        string? actor = null;
        var claims = new List<Claim>();
        var bearer = !session && request.Headers.ContainsKey("Authorization");
        if (bearer)
        {
            var header = request.Headers.Authorization.ToString();
            const string prefix = "Bearer ";
            if (header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && ApiToken.IsValid(header[prefix.Length..])
                && access.Agent(new(header[prefix.Length..])) is { } agent)
            {
                identity = actor = AuditActor.ForAgent(agent).Value;
                foreach (var grant in new[] { AgentGrant.Run, AgentGrant.Manage })
                {
                    if (access.Allows(agent, grant))
                    {
                        claims.Add(new Claim(ClaimTypes.Role, grant.Value));
                    }
                }
            }
        }
        else if (!mcp && request.Cookies[COOKIE] is { } id &&
            cache.TryGetValue(id, out AdminLogin? user) && user != null)
        {
            identity = "session:" + id;
            actor = AuditActor.ForAdmin(user).Value;
            claims.Add(new Claim(LOGIN_CLAIM, user.Value));
            claims.Add(new Claim(ClaimTypes.Role, access.IsReadOnly(user) ? "viewer" : "admin"));
        }

        if (identity != null)
        {
            http.User = new ClaimsPrincipal(new ClaimsIdentity(
                [.. claims, new Claim("actor", actor!),
                 new Claim(ClaimTypes.NameIdentifier, identity),
                 new Claim(ClaimTypes.Name, identity)], "KeepWarm"));
        }
        else if (!session || HttpMethods.IsDelete(request.Method))
        {
            await Errors.Problem(http, StatusCodes.Status401Unauthorized,
                "unauthorized", "Authentication required.").ExecuteAsync(http);
            return;
        }

        if (!session && !mcp && (bearer || http.User.IsInRole("viewer")) && !Permitted(http))
        {
            await DeniedAsync(http);
            return;
        }
        if (!bearer && !HttpMethods.IsGet(request.Method)
            && !await csrf.IsRequestValidAsync(http))
        {
            await DeniedAsync(http);
            return;
        }
        if (HttpMethods.IsPost(request.Method) && http.User.IsInRole("admin") &&
            http.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: "/api/configuration" } &&
            http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size)
        {
            size.MaxRequestBodySize = MAX_IMPORT_BYTES;
        }

        await next(http);
    }

    private static bool Permitted(HttpContext http)
    {
        var route = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
        var read = HttpMethods.IsGet(http.Request.Method);
        return route switch
        {
            "/api/incidents" or "/api/warming" or "/api/dashboard" or "/api/catalogue" or "/api/portals" or "/api/runs.csv" or
                "/api/runs" or "/api/runs/{id:guid}" or "/api/changes" => read,
            "/api/settings/maintenance" => read,
            "/api/settings/maintenance/series" or "/api/settings/maintenance/preview" or
                "/api/settings/maintenance/skip" => http.User.IsInRole("manage"),
            "/api/jobs" => read || http.User.IsInRole("manage"),
            "/api/jobs/{id:guid}/run" => http.User.IsInRole("run"),
            "/api/jobs/{id:guid}" or "/api/jobs/{id:guid}/resume" or "/api/jobs/{id:guid}/pause"
                => http.User.IsInRole("manage"),
            _ => false
        };
    }

    private static Task DeniedAsync(HttpContext http) =>
        Errors.Problem(http, StatusCodes.Status403Forbidden, "forbidden",
            "Request denied. Refresh and try again.").ExecuteAsync(http);

    private static IResult SignIn(HttpContext http, Login input, IAccess access,
        IMemoryCache cache)
    {
        if (!AdminLogin.IsValid(input.LoginName) || !AdminPassword.IsValid(input.Password))
        {
            return InvalidLogin(http);
        }

        var login = new AdminLogin(input.LoginName);
        if (!access.Verify(login, new(input.Password)))
        {
            return InvalidLogin(http);
        }

        Revoke(http, cache);
        var id = Credentials.Generate();
        _ = cache.Set(id, login, _lifetime);
        var cookie = Cookie();
        cookie.MaxAge = _lifetime;
        http.Response.Cookies.Append(COOKIE, id, cookie);
        return Results.NoContent();
    }

    private static IResult InvalidLogin(HttpContext http) =>
        Errors.Problem(http, StatusCodes.Status401Unauthorized, "invalid_login", "Incorrect login or password.");

    private static void Revoke(HttpContext http, IMemoryCache cache)
    {
        if (http.Request.Cookies[COOKIE] is { } old)
        {
            cache.Remove(old);
        }
    }

    private static CookieOptions Cookie() => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/"
    };

    // Allow a full default catalogue of 100 jobs with JSON-escaped 64 KiB payloads.
    private const int MAX_IMPORT_BYTES = 48 * 1024 * 1024;
    private static readonly TimeSpan _cleanupLimit = TimeSpan.FromMinutes(75);
    private const string LOGIN_CLAIM = "keepwarm:login";
    private const string COOKIE = "__Host-KeepWarm";
    private static readonly TimeSpan _lifetime = TimeSpan.FromHours(8);
    private static readonly string _version = typeof(Program).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion.Split('+')[0];
}
