using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;
using KeepWarm.Logic;
using KeepWarm.InMemory;
using KeepWarm.Outbound;
using KeepWarm.Persistence;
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
        services.AddHttpContextAccessor();
        services.AddMcpServer().WithHttpTransport(o => o.Stateless = true)
            .WithTools<AgentTools>();
        services.AddOptions<Database>().BindConfiguration("Database")
            .Validate(x => !string.IsNullOrWhiteSpace(x.ConnectionString),
                "Configure Database.ConnectionString.").ValidateOnStart();
        services.AddOptions<Limits>().BindConfiguration("Limits")
            .Validate(x => x.Jobs > 0 && x.Workers > 0 && x.ResponseBytes > 0
                && x.History > 0, "Limits must be positive.").ValidateOnStart();
        services.AddOptions<NetworkOptions>().BindConfiguration("Network")
            .Validate(x => x.Origins.All(o => o.Valid()), "Invalid origin.")
            .ValidateOnStart();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IStorage, Postgres>();
        services.AddSingleton<IRegistry, Registry>();
        services.AddSingleton<ISchedules, Schedules>();
        services.AddSingleton<IPolicy, NetworkPolicy>();
        services.AddSingleton<IConnector, NetworkPolicy>();
        services.AddScoped<IExecutor, Executor>();
        services.AddHttpClient(Executor.CLIENT, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(sp =>
                new SocketsHttpHandler
                {
                    UseCookies = false,
                    UseProxy = false,
                    AllowAutoRedirect = false,
                    PooledConnectionLifetime = TimeSpan.Zero,
                    MaxResponseDrainSize = 0,
                    ConnectCallback = sp.GetRequiredService<IConnector>().OpenAsync
                });
        services.AddHostedService<Worker>();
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
            catch (ConfirmationException error)
            {
                await Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Confirmation required.", extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "confirmation_required",
                        ["correlationId"] = http.TraceIdentifier,
                        ["confirmation"] = KeepWarm.Transport.View.Confirmation(error)
                    }).ExecuteAsync(http);
            }
            catch (InvalidFieldException error)
            {
                await Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [error.Field] = [error.Message]
                }, title: error.Message, extensions: new Dictionary<string, object?>
                {
                    ["code"] = "invalid_field", ["correlationId"] = http.TraceIdentifier
                }).ExecuteAsync(http);
            }
            catch (RejectedException error)
            {
                var status = error.Code switch
                {
                    "revision_required" => StatusCodes.Status428PreconditionRequired,
                    "stale" => StatusCodes.Status412PreconditionFailed,
                    "missing" => StatusCodes.Status404NotFound,
                    _ => StatusCodes.Status409Conflict
                };
                await Errors.Problem(http, status, error.Code,
                    "Job or run unavailable. Check its state and revision.")
                    .ExecuteAsync(http);
            }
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
        Jobs.Map(app);
        app.MapMcp("/mcp");
    }

    private const int MAX_REQUEST_BYTES = 512 * 1024;
}
