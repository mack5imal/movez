using System.Diagnostics;

namespace Movez.Core.App;

/// <summary>
/// The app's one logger, as on the Mac: used where something went wrong that the user cannot see
/// and must not be crashed by, a state or history file that will not parse most of all. It writes
/// to the trace listeners, which the app points at its log file.
/// </summary>
public static class MovezLog
{
    /// <summary>A problem reading or writing one of the data files.</summary>
    public static void StoreError(string message) => Trace.TraceError($"store: {message}");

    /// <summary>A scheduler transition, so an overnight sleep bug can be read back days later.</summary>
    public static void SchedulerNotice(string message) => Trace.TraceInformation($"scheduler: {message}");

    /// <summary>A signal reader that could not read, or a file of its that would not load.</summary>
    public static void SignalsError(string message) => Trace.TraceError($"signals: {message}");
}
