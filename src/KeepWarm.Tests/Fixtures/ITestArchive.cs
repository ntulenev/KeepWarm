using System.Collections.Immutable;

using KeepWarm.Abstractions.Ports;
using KeepWarm.Models;

namespace KeepWarm.Tests;

internal interface ITestArchive : IArchive, IPortalStore, INotificationOutbox
{
    ImmutableArray<Run> Retained { get; set; }
    ImmutableArray<UptimeBucket> Buckets { get; set; }
    bool Offline { get; set; }
    List<RunId> Writes { get; }
}
