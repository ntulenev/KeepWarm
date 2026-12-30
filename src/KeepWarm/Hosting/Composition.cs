using KeepWarm.Abstractions.Application;
using KeepWarm.Abstractions.Ports;
using KeepWarm.InMemory;
using KeepWarm.Logic;
using KeepWarm.Models;
using KeepWarm.Outbound;
using KeepWarm.Persistence;
using KeepWarm.Routing;
using KeepWarm.Security;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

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
        _ = builder.Host.UseDefaultServiceProvider(options =>
        {
            options.ValidateScopes = true;
            options.ValidateOnBuild = true;
        });
        _ = builder.Logging.ClearProviders().AddJsonConsole()
            .AddFilter((category, level) => category?.StartsWith("KeepWarm.Hosting.",
                StringComparison.Ordinal) == true && level >= LogLevel.Information);
        _ = builder.WebHost.ConfigureKestrel(server =>
            server.Limits.MaxRequestBodySize = MAX_REQUEST_BYTES);
        var services = builder.Services;
        _ = services.AddOptions<AccessOptions>().BindConfiguration("Access")
            .Validate(x => x.Valid(), "Configure Access.Admins and valid hashes.")
            .ValidateOnStart();
        _ = services.AddSingleton<IAccess, Access>();
        _ = services.AddMemoryCache();
        _ = services.AddHttpContextAccessor();
        _ = services.AddMcpServer().WithHttpTransport(o => o.Stateless = true)
            .WithTools<AgentTools>()
            .WithTools<MaintenanceTools>();
        _ = services.AddOptions<Database>().BindConfiguration("Database")
            .Validate(x => !string.IsNullOrWhiteSpace(x.ConnectionString),
                "Configure Database.ConnectionString.").ValidateOnStart();
        _ = services.AddOptions<Limits>().BindConfiguration("Limits")
            .Validate(x => x.Jobs > 0 && x.Workers > 0 && x.ResponseBytes > 0
                && x.History > 0 && x.StaggerSeconds >= 0, "Invalid limits.").ValidateOnStart();
        _ = services.AddOptions<NetworkOptions>().BindConfiguration("Network")
            .Validate(x => x.Origins.All(o => o.Valid()), "Invalid origin.")
            .ValidateOnStart();
        _ = services.AddOptions<WebhookOptions>().BindConfiguration("Webhook")
            .Validate(x => x.Valid(), "Configure valid HTTPS webhook addresses.").ValidateOnStart();
        _ = services.AddOptions<HeartbeatOptions>().BindConfiguration("Heartbeat")
            .Validate(x => x.Valid(), "Invalid heartbeat endpoint or interval.").ValidateOnStart();
        _ = services.AddSingleton(TimeProvider.System);
        _ = services.AddSingleton<IDatabasePool, DatabasePool>();
        _ = services.AddSingleton<IStorage, Postgres>();
        _ = services.AddSingleton<IPortalBackend, PortalStore>();
        _ = services.AddSingleton<IPortalStore>(sp => sp.GetRequiredService<IPortalBackend>());
        _ = services.AddSingleton<INotificationOutbox>(sp => sp.GetRequiredService<IPortalBackend>());
        _ = services.AddOptions<MessagingOptions>().BindConfiguration("Messaging")
            .Validate(x => x.Valid(), "Check Telegram and SMTP channel configuration.").ValidateOnStart();
        _ = services.AddSingleton<IReceipts>(sp => sp.GetRequiredService<IPortalBackend>());
        _ = services.AddSingleton<IChannelSender, WebhookSender>();
        _ = services.AddSingleton<IChannelSender, TelegramSender>();
        _ = services.AddSingleton<IChannelSender, SmtpSender>();
        _ = services.AddSingleton<IDelivery, Delivery>();
        _ = services.AddSingleton<IChannelDiagnostics>(sp => sp.GetRequiredService<IDelivery>());
        _ = services.AddSingleton(sp =>
            Options.Create(new AlertDelivery { Configured = sp.GetRequiredService<IDelivery>().Configured }));
        _ = services.AddSingleton<IPortalSettings, PortalSettings>();
        _ = services.AddSingleton<IPublicDashboard, PublicDashboard>();
        _ = services.AddSingleton<IRegistry, Registry>();
        _ = services.AddSingleton<IRegistryView>(sp => sp.GetRequiredService<IRegistry>());
        _ = services.AddSingleton<IScheduleRegistry>(sp => sp.GetRequiredService<IRegistry>());
        _ = services.AddSingleton<IWorkerDispatch>(sp => sp.GetRequiredService<IRegistry>());
        _ = services.AddSingleton<IHistoryBuffer>(sp => sp.GetRequiredService<IRegistry>());
        _ = services.AddSingleton<IPortalRegistry>(sp => sp.GetRequiredService<IRegistry>());
        _ = services.AddSingleton<ISchedules, Schedules>();
        _ = services.AddSingleton<IScheduler, Scheduler>();
        _ = services.AddSingleton<INetworkPolicy, NetworkPolicy>();
        _ = services.AddSingleton<IPolicy>(sp => sp.GetRequiredService<INetworkPolicy>());
        _ = services.AddSingleton<IConnector>(sp => sp.GetRequiredService<INetworkPolicy>());
        _ = services.AddScoped<IExecutor, Executor>();
        _ = services.AddHttpClient(Executor.CLIENT, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(sp =>
                new SocketsHttpHandler
                {
                    UseCookies = false,
                    UseProxy = false,
                    AllowAutoRedirect = false,
                    PooledConnectionLifetime = TimeSpan.Zero,
                    MaxResponseDrainSize = 0,
                    PlaintextStreamFilter = CertificateCapture.ObserveAsync,
                    ConnectCallback = sp.GetRequiredService<IConnector>().OpenAsync
                });
        _ = services.AddSingleton<IMonitoringStore, MonitoringStore>();
        _ = services.AddSingleton<IMonitoring, Monitoring>();
        _ = services.AddSingleton<IMonitoringReader>(sp => sp.GetRequiredService<IMonitoring>());
        _ = services.AddSingleton<IArchive, Archive>();
        _ = services.AddSingleton<IHistoryBackend, History>();
        _ = services.AddSingleton<IHistory>(sp => sp.GetRequiredService<IHistoryBackend>());
        _ = services.AddSingleton<IHistoryReader>(sp => sp.GetRequiredService<IHistoryBackend>());
        _ = services.AddSingleton<IMetricPipeline>(sp => sp.GetRequiredService<IHistoryBackend>());
        _ = services.AddHostedService<MetricWriter>();
        _ = services.AddHostedService<HistoryCleanup>();
        _ = services.AddHostedService<Worker>();
        _ = services.AddHostedService<MonitoringWorker>();
        _ = services.AddHostedService<Notifier>();
        _ = services.AddHostedService<Digests>();
        _ = services.AddSingleton<IMissedAlertsStore, MissedAlertsStore>();
        _ = services.AddHostedService<MissedAlerts>();
        _ = services.AddSingleton<ICertificateAlertsStore, CertificateAlertsStore>();
        _ = services.AddHostedService<CertificateAlerts>();
        _ = services.AddHostedService<Watchdog>();
        _ = services.AddDataProtection().UseEphemeralDataProtectionProvider();
        _ = services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-CSRF";
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
        });
        _ = services.AddRateLimiter(options =>
        {
            options.OnRejected = (context, _) => new ValueTask(Errors.Problem(
                context.HttpContext, StatusCodes.Status429TooManyRequests,
                "rate_limited", "Too many sign-in attempts. Try again later.")
                .ExecuteAsync(context.HttpContext));
            _ = options.AddFixedWindowLimiter("login", limit =>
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
        _ = app.Use(async (http, next) =>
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
            try
            { await next(http); }
            catch (ConfirmationException error)
            {
                await Results.Problem(statusCode: StatusCodes.Status409Conflict,
                    title: "Confirmation required.", extensions: new Dictionary<string, object?>
                    {
                        ["code"] = "confirmation_required",
                        ["correlationId"] = http.TraceIdentifier,
                        ["confirmation"] = Transport.View.Confirmation(error)
                    }).ExecuteAsync(http);
            }
            catch (InvalidFieldException error)
            {
                await Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    [error.Field] = [error.Message]
                }, title: error.Message, extensions: new Dictionary<string, object?>
                {
                    ["code"] = "invalid_field",
                    ["correlationId"] = http.TraceIdentifier
                }).ExecuteAsync(http);
            }
            catch (RejectedException error)
            {
                var status = error.Code.Value switch
                {
                    "revision_required" => StatusCodes.Status428PreconditionRequired,
                    "stale" => StatusCodes.Status412PreconditionFailed,
                    "missing" => StatusCodes.Status404NotFound,
                    _ => StatusCodes.Status409Conflict
                };
                await Errors.Problem(http, status, error.Code.Value,
                    "Job or run unavailable. Check its state and revision.")
                    .ExecuteAsync(http);
            }
            catch (Exception) when (!http.Response.HasStarted)
            {
                await Errors.Problem(http, StatusCodes.Status500InternalServerError,
                    "server_error", "Request failed.").ExecuteAsync(http);
            }
        });
        _ = app.UseStatusCodePages(async context =>
        {
            var http = context.HttpContext;
            if (http.Request.Path.StartsWithSegments("/api"))
            {
                await Errors.Problem(http, http.Response.StatusCode, "invalid_request",
                                "Check the route, request fields and JSON types.").ExecuteAsync(http);
            }
        });
        _ = app.UseDefaultFiles();
        _ = app.UseStaticFiles();
        _ = app.UseRouting();
        _ = app.UseRateLimiter();
        _ = app.UseMiddleware<SessionGate>();
        Sessions.Map(app);
        Jobs.Map(app);
        DashboardRoutes.Map(app);
        _ = app.MapMcp("/mcp");
    }

    private const int MAX_REQUEST_BYTES = 512 * 1024;
}
