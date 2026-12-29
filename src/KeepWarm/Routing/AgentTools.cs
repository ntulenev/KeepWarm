using KeepWarm.Abstractions.Application;
using KeepWarm.Models;
using KeepWarm.Transport;
using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using ModelContextProtocol.Server;

namespace KeepWarm.Routing;

/// <summary>
/// Token-only tools sharing the same scheduler, authorizations and history as REST.
/// </summary>
[McpServerToolType]
internal sealed class AgentTools
{
    /// <summary>
    /// Resolves the current bearer principal and schedule operations.
    /// </summary>
    /// <param name="http">
    /// Current transport context.
    /// </param>
    /// <param name="service">
    /// Application boundary.
    /// </param>
    public AgentTools(IHttpContextAccessor http, ISchedules service)
    {
        _http = http;
        _service = service;
    }

    /// <summary>
    /// Reads job summaries or one editable job.
    /// </summary>
    /// <param name="jobId">
    /// Optional job to edit.
    /// </param>
    /// <returns>
    /// Dashboard or editable definition.
    /// </returns>
    [McpServerTool(Name = "jobs", ReadOnly = true)]
    [Description("Inspect schedules. Supply jobId only to retrieve editable settings.")]
    public object Jobs(Guid? jobId = null)
    {
        var state = _service.Read();
        if (jobId == null) return View.Dashboard(state);
        var job = state.Jobs.FirstOrDefault(j => j.Job.Id.Value == jobId);
        return job == null ? new { code = "missing" } : View.Edit(job);
    }

    /// <summary>
    /// Reads recent redacted events for one job or the whole service.
    /// </summary>
    /// <param name="jobId">
    /// Optional schedule filter.
    /// </param>
    /// <param name="runId">
    /// Specific run.
    /// </param>
    /// <returns>
    /// Recent retained outcomes.
    /// </returns>
    [McpServerTool(Name = "history", ReadOnly = true)]
    [Description("Inspect recent attempts and skipped slots. Filter by jobId or runId.")]
    public object History(Guid? jobId = null, Guid? runId = null)
    {
        const int pageSize = 100;
        var state = _service.Read();
        return state.Jobs.Select(j => j.Active).OfType<Run>()
            .Concat(state.Runs.Reverse())
            .Where(r => jobId == null || r.JobId.Value == jobId)
            .Where(r => runId == null || r.Id.Value == runId)
            .Take(pageSize).Select(r => View.Event(r,
                !state.Jobs.Any(j => j.Job.Id == r.JobId))).ToArray();
    }

    /// <summary>
    /// Validates and executes one command for an agent.
    /// </summary>
    /// <param name="action">
    /// Command name.
    /// </param>
    /// <param name="id">
    /// Target job, except on creation.
    /// </param>
    /// <param name="revision">
    /// Current version, except on creation.
    /// </param>
    /// <param name="draft">
    /// Complete definition for create or edit.
    /// </param>
    /// <param name="key">
    /// Unique client key for run.
    /// </param>
    /// <param name="confirmation">
    /// Challenge token after explicit operator approval.
    /// </param>
    /// <param name="typedName">
    /// Job name for outbound DELETE.
    /// </param>
    /// <param name="token">
    /// Client cancellation.
    /// </param>
    /// <returns>
    /// Safe confirmation challenge, receipt or error.
    /// </returns>
    [McpServerTool(Name = "command")]
    [Description("create/edit with draft, pause, resume, run with unique key, or remove. "
        + "Supply id and revision for existing jobs. On confirmation_required ask the "
        + "operator before repeating the same arguments with confirmation and typedName.")]
    public async Task<object> CommandAsync(string action, Guid? id = null,
        long? revision = null, Draft? draft = null, string? key = null,
        string? confirmation = null, string? typedName = null, CancellationToken token = default)
    {
        try
        {
            var change = Commands.Create(_http.HttpContext!, action, id, revision, draft,
                key, confirmation, typedName);
            var receipt = await _service.ExecuteAsync(change, token);
            return receipt.View is { } view ? View.Job(view) :
                new { accepted = true, runId = receipt.Run?.Value };
        }
        catch (ConfirmationException error)
        {
            return new { code = "confirmation_required", confirmation = View.Confirmation(error) };
        }
        catch (InvalidFieldException error)
        {
            return new { code = "invalid_field", error.Field, error.Message };
        }
        catch (RejectedException error) { return new { error.Code }; }
    }

    private readonly IHttpContextAccessor _http;
    private readonly ISchedules _service;
}
