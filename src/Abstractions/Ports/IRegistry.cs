namespace KeepWarm.Abstractions.Ports;

/// <summary>
/// Shares one synchronization boundary across the live schedule ports.
/// </summary>
public interface IRegistry : IScheduleRegistry, IWorkerDispatch, IHistoryBuffer, IPortalRegistry
{
}
