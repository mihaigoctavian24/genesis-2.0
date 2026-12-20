using Serilog.Core;
using Serilog.Events;

namespace Genesis.Api.Tests.Infrastructure;

/// <summary>Keeps every log event in memory so tests can inspect what the host logged.</summary>
public sealed class CapturingLogSink : ILogEventSink
{
    private readonly List<LogEvent> _events = [];

    public IReadOnlyList<LogEvent> Events
    {
        get
        {
            lock (_events)
            {
                return [.. _events];
            }
        }
    }

    public void Emit(LogEvent logEvent)
    {
        lock (_events)
        {
            _events.Add(logEvent);
        }
    }
}
