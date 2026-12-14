using System.Globalization;

namespace Movez.Core.Signals;

/// <summary>Debug values held in front of the real system sources.</summary>
/// <remarks>
/// The port of <c>Sources/movez/Signals/SignalOverrides.swift</c>. An injected signal has to behave
/// like the real one or it proves nothing: "mic on" must stay on until "mic off", through every
/// poll in between, so suppression, the deferral and the grace period all run exactly as they would
/// during an actual call. A one-shot event would be undone by the very next sample.
/// </remarks>
public sealed class SignalOverrides
{
    public double? IdleSeconds { get; set; }

    public bool? MicInUse { get; set; }

    public bool? Captured { get; set; }

    public bool? Fullscreen { get; set; }

    public bool IsActive => IdleSeconds is not null || MicInUse is not null || Captured is not null || Fullscreen is not null;

    public void Clear()
    {
        IdleSeconds = null;
        MicInUse = null;
        Captured = null;
        Fullscreen = null;
    }

    /// <summary>"mic=on capture=off": what the inspector prints, or "none".</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (IdleSeconds is { } idle)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"idle={(int)idle} s"));
            }
            if (MicInUse is { } micInUse)
            {
                parts.Add($"mic={OnOff(micInUse)}");
            }
            if (Captured is { } captured)
            {
                parts.Add($"capture={OnOff(captured)}");
            }
            if (Fullscreen is { } fullscreen)
            {
                parts.Add($"fullscreen={OnOff(fullscreen)}");
            }
            return parts.Count == 0 ? "none" : string.Join(" ", parts);
        }
    }

    private static string OnOff(bool on) => on ? "on" : "off";
}

/// <summary>The real idle source, with the override in front of it.</summary>
public sealed class OverridingIdleSource(IIdleSource baseSource, SignalOverrides overrides) : IIdleSource
{
    public double IdleSeconds() => overrides.IdleSeconds ?? baseSource.IdleSeconds();
}

/// <summary>The real microphone source, with the override in front of it.</summary>
public sealed class OverridingMicSource(IMicSource baseSource, SignalOverrides overrides) : IMicSource
{
    public bool IsInUse() => overrides.MicInUse ?? baseSource.IsInUse();
}

/// <summary>The real capture source, with the override in front of it.</summary>
public sealed class OverridingCaptureSource(ICaptureSource baseSource, SignalOverrides overrides) : ICaptureSource
{
    public bool IsCaptured() => overrides.Captured ?? baseSource.IsCaptured();
}

/// <summary>
/// The real fullscreen source, with the override in front of it. A held reading keeps the real
/// frontmost app, so the inspector still says what is in front.
/// </summary>
public sealed class OverridingFullscreenSource(IFullscreenSource baseSource, SignalOverrides overrides) : IFullscreenSource
{
    public FullscreenReading Reading(IReadOnlySet<string> exceptions)
    {
        if (overrides.Fullscreen is not { } fullscreen)
        {
            return baseSource.Reading(exceptions);
        }
        return new FullscreenReading(fullscreen, baseSource.Reading(exceptions).BundleId);
    }
}
