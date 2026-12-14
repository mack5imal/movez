using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Windows;

namespace Movez.App.Tests;

/// <summary>
/// Runs WPF test bodies on one long-lived STA thread that owns the test host's Application.
/// </summary>
/// <remarks>
/// xUnit runs tests on pool threads, where WPF visuals cannot be made. Every body is queued to the
/// same thread, so the Application (which registers the pack scheme the embedded fonts are read
/// through) and every element share one dispatcher, as they do in the app.
/// </remarks>
internal static class Wpf
{
    private static readonly BlockingCollection<Action> Work = [];
    private static readonly Lazy<Thread> Worker = new(Start);

    public static void Run(Action body)
    {
        ArgumentNullException.ThrowIfNull(body);
        _ = Worker.Value;
        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try
            {
                body();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        failure?.Throw();
    }

    private static Thread Start()
    {
        var thread = new Thread(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var item in Work.GetConsumingEnumerable())
            {
                item();
            }
        })
        {
            IsBackground = true,
            Name = "wpf-tests",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }
}
