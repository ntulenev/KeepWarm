using KeepWarm.Abstractions.Application;
using KeepWarm.Routing;
using KeepWarm.Security;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;

namespace KeepWarm.Hosting;

/// <summary>
/// Configures the host and composes application services.
/// </summary>
internal static class Composition
{
    /// <summary>
    /// Validates lifetimes and binds startup options.
    /// </summary>
    /// <param name="builder">
    /// Host under construction.
    /// </param>
    internal static void Register(WebApplicationBuilder builder)
    {
        builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server =>
            server.Limits.MaxRequestBodySize = MAX_REQUEST_BYTES);
        var services = builder.Services;
        services.AddOptions<AccessOptions>().BindConfiguration("Access")
            .Validate(x => x.Valid(), "Configure Access.Admins and valid hashes.")
            .ValidateOnStart();
        services.AddSingleton<IAccess, Access>();
        services.AddMemoryCache();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        services.AddRateLimiter(options =>
        {
            options.OnRejected = (context, _) => new ValueTask(Errors.Problem(
                context.HttpContext, StatusCodes.Status429TooManyRequests,
                "rate_limited", "Too many sign-in attempts. Try again later.")
                .ExecuteAsync(context.HttpContext));
            options.AddFixedWindowLimiter("login", limit =>
            {
                const int attemptsPerMinute = 10;
                limit.PermitLimit = attemptsPerMinute;
                limit.Window = TimeSpan.FromMinutes(1);
            });
        });
    }

    /// <summary>
    /// Connects the HTTPS pipeline and route groups.
    /// </summary>
    /// <param name="app">
    /// Built application.
    /// </param>
    internal static void Configure(WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            var headers = http.Response.Headers;
            headers.CacheControl = "no-store";
            headers.XContentTypeOptions = "nosniff";
            headers.ContentSecurityPolicy = "default-src 'self'; frame-ancestors 'none'; "
                + "object-src 'none'; base-uri 'none'; form-action 'self'";
            if (!http.Request.IsHttps)
            {
                http.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            try { await next(http); }
            catch (Exception) when (!http.Response.HasStarted)
            {
                await Errors.Problem(http, StatusCodes.Status500InternalServerError,
                    "server_error", "Request failed.").ExecuteAsync(http);
            }
        });
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseMiddleware<SessionGate>();
        Sessions.Map(app);
        app.MapGet("/api/dashboard", () => Results.Ok(new { jobs = Array.Empty<int>() }));
    }

    private const int MAX_REQUEST_BYTES = 512 * 1024;
}
