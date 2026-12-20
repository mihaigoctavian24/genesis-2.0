using System.Collections.Concurrent;
using System.Diagnostics;
using OpenTelemetry;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>Exports finished activities into a thread-safe queue that tests can read while the server is running.</summary>
public sealed class ConcurrentActivityExporter(ConcurrentQueue<Activity> sink) : BaseExporter<Activity>
{
    public override ExportResult Export(in Batch<Activity> batch)
    {
        foreach (var activity in batch)
        {
            sink.Enqueue(activity);
        }

        return ExportResult.Success;
    }
}
