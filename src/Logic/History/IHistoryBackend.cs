using KeepWarm.Abstractions.Application;

namespace KeepWarm.Logic;

/// <summary>
/// Shares one metric buffer across reporting and background operations.
/// </summary>
public interface IHistoryBackend : IHistory, IMetricPipeline
{
}
