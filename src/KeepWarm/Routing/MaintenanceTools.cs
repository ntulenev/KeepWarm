using System.ComponentModel;

using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Transport;

using ModelContextProtocol.Server;

namespace KeepWarm.Routing;

/// <summary>
/// Exposes maintenance to authenticated agents without publication controls.
/// </summary>
/// <param name="http">
/// Authenticated request context.
/// </param>
/// <param name="schedules">
/// Live calendar snapshots.
/// </param>
/// <param name="settings">
/// Serialized portal commands.
/// </param>
[McpServerToolType]
internal sealed class MaintenanceTools(IHttpContextAccessor http, ISchedules schedules,
    IPortalSettings settings)
{
    /// <summary>
    /// Lists saved maintenance windows and future starts.
    /// </summary>
    /// <param name="portal">
    /// Optional portal name.
    /// </param>
    [McpServerTool(Name = "maintenance", ReadOnly = true)]
    [Description("Inspect maintenance rules, revisions and the next five starts per portal.")]
    public object Read(string? portal = null)
    {
        try
        {
            return MaintenanceView.Overview(schedules.Read(), PortalName.Filter(portal));
        }
        catch (InvalidFieldException error)
        {
            return new { code = "invalid_field", error.Field, error.Message };
        }
    }

    /// <summary>
    /// Validates or updates a recurring maintenance rule.
    /// </summary>
    /// <param name="action">
    /// Use preview, save or skip.
    /// </param>
    /// <param name="draft">
    /// Rule for preview or save, including revision for updates.
    /// </param>
    /// <param name="skip">
    /// Portal, revision and next UTC start for skip.
    /// </param>
    /// <param name="token">
    /// Client cancellation.
    /// </param>
    [McpServerTool(Name = "maintenance_command")]
    [Description("Requires manage. Preview or save a private rule with draft, or skip the next start with skip.")]
    public async Task<object> CommandAsync(string action, SeriesChange? draft = null,
        SeriesSkip? skip = null, CancellationToken token = default)
    {
        var user = http.HttpContext!.User;
        if (!user.IsInRole("manage") || draft?.Announce == true)
        {
            return new { code = "forbidden" };
        }

        try
        {
            var actor = new AuditActor(user.FindFirst("actor")!.Value);
            if (draft != null && skip == null && action is "preview" or "save")
            {
                var rule = draft.Parse();
                if (action == "preview")
                {
                    return MaintenanceView.Describe(rule, schedules.Read().Now);
                }

                await settings.SaveSeriesAsync(rule, actor, token);
            }
            else if (skip != null && draft == null && action == "skip")
            {
                await settings.SkipNextAsync(skip.Target(), new(skip.Revision), skip.Start, actor, token);
            }
            else
            {
                throw new InvalidFieldException("action", "Use preview or save with draft, or skip with skip.");
            }

            return new { accepted = true };
        }
        catch (InvalidFieldException error)
        {
            return new { code = "invalid_field", error.Field, error.Message };
        }
        catch (RejectedException error) { return new { code = error.Code.Value }; }
    }
}
