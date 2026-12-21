using System.Diagnostics;

namespace Genesis.Api.Modules.Audit.Application;

/// <summary>The correlation id of the current operation: the W3C trace id of the current activity, as a uuid.</summary>
internal static class CorrelationIds
{
    /// <summary>The trace id of <see cref="Activity.Current"/>, or null outside a trace.</summary>
    public static Guid? Current()
    {
        var activity = Activity.Current;
        if (activity is null || activity.TraceId == default)
        {
            return null;
        }

        return Guid.ParseExact(activity.TraceId.ToHexString(), "N");
    }
}
