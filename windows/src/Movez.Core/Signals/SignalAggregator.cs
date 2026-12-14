using Movez.Core.Scheduler;
using Movez.Core.Settings;

namespace Movez.Core.Signals;

/// <summary>Polls the system signals and hands them to the coordinator.</summary>
/// <remarks>
/// The port of <c>Sources/movez/Signals/SignalAggregator.swift</c>. It runs only while the
/// scheduler can act on what it would learn: nothing is polled while the user has paused movez or
/// is outside working hours. That is the whole of the app's idle CPU story. Like the Mac's, it is
/// used from the UI thread only.
/// </remarks>
public sealed class SignalAggregator
{
    /// <summary>How often the real app samples the signals.</summary>
    public const double PollSeconds = 2;

    public const double MinimumPollSeconds = 0.25;

    /// <summary>
    /// A gap between polls longer than this is the machine having slept or the process having been
    /// held back, not a poll that ran a little late. The scheduler reads it too.
    /// </summary>
    public const double TickGapThresholdSeconds = 10;

    /// <summary>A synthesized wake this close to a real one is a duplicate.</summary>
    public const double WakeCoalesceSeconds = 5;

    /// <summary>How long the microphone has to be in use before it is treated as a call; see <see cref="Sustained"/>.</summary>
    public const double MicSustainSeconds = 60;

    private readonly IIdleSource idle;
    private readonly IMicSource mic;
    private readonly ICaptureSource capture;
    private readonly IFullscreenSource fullscreen;
    private readonly IClock clock;
    private readonly SettingsStore settings;

    /// <summary>The debug panel's holds, so a held mic can skip the sustain; see <see cref="Sustained"/>.</summary>
    private readonly SignalOverrides? overrides;
    private readonly Action<SchedulerEvent> dispatch;
    private readonly IRepeatingTimers timers;

    private IDisposable? timer;
    private SustainedSignal micSustain;

    public SignalAggregator(
        IIdleSource idle,
        IMicSource mic,
        ICaptureSource capture,
        IFullscreenSource fullscreen,
        IClock clock,
        SettingsStore settings,
        Action<SchedulerEvent> dispatch,
        SignalOverrides? overrides = null,
        IRepeatingTimers? timers = null)
    {
        this.idle = idle;
        this.mic = mic;
        this.capture = capture;
        this.fullscreen = fullscreen;
        this.clock = clock;
        this.settings = settings;
        this.overrides = overrides;
        this.dispatch = dispatch;
        this.timers = timers ?? SynchronizationContextTimers.Shared;
    }

    public int PollCount { get; private set; }

    public DateTimeOffset? LastPollAt { get; private set; }

    public DateTimeOffset? LastWakeAt { get; private set; }

    public SignalSnapshot LastSnapshot { get; private set; } = SignalSnapshot.Quiet;

    // Lifecycle

    /// <summary>How often the sources are sampled, which the debug time scale speeds up.</summary>
    public double PollInterval => Math.Max(MinimumPollSeconds, PollSeconds / Math.Max(1, settings.DebugTimeScale));

    public void Start()
    {
        if (timer is not null)
        {
            return;
        }
        LastPollAt = clock.Now;
        var interval = TimeSpan.FromSeconds(PollInterval);
        IDisposable? started = null;
        // A tick already queued when the timer was stopped must not poll: the Mac's timer is
        // cancelled on the thread it fires on, so a stopped aggregator never samples again.
        started = timers.Start(interval, () =>
        {
            if (ReferenceEquals(timer, started))
            {
                Poll();
            }
        });
        timer = started;
    }

    public void Stop()
    {
        timer?.Dispose();
        timer = null;
        LastPollAt = null;
    }

    public bool IsRunning => timer is not null;

    /// <summary>Called by the coordinator when the scheduler's polling requirement changes.</summary>
    public void SetPolling(bool enabled)
    {
        if (enabled)
        {
            Start();
        }
        else
        {
            Stop();
        }
    }

    /// <summary>
    /// Picks up a new <see cref="PollInterval"/>. The debug time scale changing is the only thing
    /// that moves it, and a 60x session polled every two seconds would miss most of what it is
    /// meant to see.
    /// </summary>
    public void RestartIfRunning()
    {
        if (!IsRunning)
        {
            return;
        }
        Stop();
        Start();
    }

    // Polling

    /// <summary>One sample. Exposed so tests can drive it on a manual clock.</summary>
    public void Poll()
    {
        var now = clock.Now;
        DetectTickGap(now);
        LastPollAt = now;
        PollCount += 1;

        var snapshot = Sustained(Read(now), now);
        LastSnapshot = snapshot;

        // Signals first: a call this poll can see must suppress before this poll's input raises a
        // heads-up (and chimes into the call), or its idle age turns a quiet listener into an
        // absence.
        dispatch(new SchedulerEvent.Signals(snapshot));
        dispatch(new SchedulerEvent.Input(snapshot.IdleSeconds));
        dispatch(new SchedulerEvent.Idle(snapshot.IdleSeconds));
    }

    /// <summary>Reads every source, then lets the settings veto each signal.</summary>
    /// <remarks>
    /// Each source is asked only when the setting that would act on it is on, in the Mac's order,
    /// because a fullscreen reading is the expensive one and need not happen with its toggle off.
    /// The exceptions list is applied inside that reading, so nothing else needs the frontmost app.
    /// </remarks>
    public SignalSnapshot Read(DateTimeOffset now)
    {
        _ = now;
        return new SignalSnapshot
        {
            IdleSeconds = Math.Max(0, (int)idle.IdleSeconds()),
            MicrophoneActive = settings.SuppressMic && mic.IsInUse(),
            ScreenCaptureActive = settings.SuppressCapture && capture.IsCaptured(),
            FullscreenActive = settings.SuppressFullscreen
                && fullscreen.Reading(new HashSet<string>(settings.FullscreenExceptions, StringComparer.Ordinal)).IsFullscreen,
        };
    }

    /// <summary>Holds the microphone to a minute of continuous use before it means a call.</summary>
    /// <remarks>
    /// A mic reading says that something is recording, not what it is, and a dictation tool holds
    /// the mic for a few seconds at a time. Each of those bursts used to defer every break for the
    /// burst plus a two-minute grace, and one of them landed on a micro-break and took it off
    /// screen. A call outlasts a minute; a dictated sentence does not.
    ///
    /// Only the mic is held this way. A screen share and a fullscreen app are steady states that
    /// mean what they say from the first reading.
    ///
    /// A debug "Mic on" skips the minute. It stands in for a call already under way, and the
    /// panel's own event suppresses at once; held to the sustain, the next poll reported the mic
    /// off, ended the suppression into a grace, and the sustained reading a minute later was
    /// dropped by that grace, a sequence no real call produces.
    /// </remarks>
    public SignalSnapshot Sustained(SignalSnapshot snapshot, DateTimeOffset now)
    {
        var sustained = micSustain.IsSustained(snapshot.MicrophoneActive, now, MicSustainSeconds);
        return snapshot with
        {
            MicrophoneActive = sustained || (snapshot.MicrophoneActive && overrides?.MicInUse == true),
        };
    }

    /// <summary>
    /// A long gap between polls means the process was suspended: the machine slept without the
    /// notification arriving, or arriving late.
    /// </summary>
    /// <remarks>
    /// The gap is judged in real seconds. The clock runs at the debug time scale but the timer is
    /// floored at <see cref="MinimumPollSeconds"/>, so at 60x two ordinary polls are fifteen scaled
    /// seconds apart; measured on the clock, every one of them was a synthesised wake, the quiet
    /// minute restarted on each, and no break ever fired. The scheduler still gets the scaled gap,
    /// since that is the stretch its countdowns lost.
    /// </remarks>
    private void DetectTickGap(DateTimeOffset now)
    {
        if (LastPollAt is not { } last)
        {
            return;
        }
        var gap = (now - last).TotalSeconds;
        var scale = Math.Max(1, settings.DebugTimeScale);
        if (!(gap / scale > TickGapThresholdSeconds))
        {
            return;
        }
        if (LastWakeAt is { } lastWake && (now - lastWake).TotalSeconds / scale < WakeCoalesceSeconds)
        {
            return;
        }
        LastWakeAt = now;
        dispatch(new SchedulerEvent.GapDetected((int)gap));
    }

    /// <summary>Records that a real wake notification arrived, so the next poll does not synthesize one.</summary>
    public void NoteRealWake(DateTimeOffset date)
    {
        LastWakeAt = date;
    }
}

/// <summary>A signal that has to hold before it is believed.</summary>
/// <remarks>
/// It keeps the moment the reading first came up and reports nothing until the threshold has
/// passed, so a burst shorter than that is never seen by anything downstream. Any false reading
/// puts it back to the start: a signal that flickers off has stopped, whatever comes next.
/// </remarks>
public struct SustainedSignal
{
    public DateTimeOffset? Since { get; private set; }

    public bool IsSustained(bool raw, DateTimeOffset now, double threshold)
    {
        if (!raw)
        {
            Since = null;
            return false;
        }
        var start = Since ?? now;
        Since = start;
        return (now - start).TotalSeconds >= threshold;
    }
}
