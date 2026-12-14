namespace Movez.Core.Signals;

// The four impure readings the scheduler depends on, each behind an interface so the whole
// suppression and idle story can be exercised with fakes. The port of
// Sources/movez/Signals/SignalSources.swift; the Windows readers that implement them come later.

/// <summary>The time since the user last touched the machine.</summary>
public interface IIdleSource
{
    /// <summary>Seconds since the last keyboard, mouse or touchpad event.</summary>
    double IdleSeconds();
}

/// <summary>Whether a microphone is being recorded from.</summary>
public interface IMicSource
{
    /// <summary>True when another process is recording from a microphone: a call, a recording, dictation.</summary>
    bool IsInUse();
}

/// <summary>Whether the screen is being recorded or shared.</summary>
public interface ICaptureSource
{
    /// <summary>True when something that looks like a screen recorder or share is running.</summary>
    bool IsCaptured();
}

/// <summary>The frontmost app, and whether it fills a whole screen.</summary>
/// <remarks>
/// <see cref="BundleId"/> keeps the Swift name. On Windows it holds whatever identifies the app in
/// the fullscreen exceptions list, so the settings and the reading agree on one spelling.
/// </remarks>
public readonly record struct FullscreenReading(bool IsFullscreen, string? BundleId)
{
    public static FullscreenReading None { get; } = new(false, null);
}

/// <summary>Whether the frontmost app fills a screen, with the user's exceptions already applied.</summary>
public interface IFullscreenSource
{
    FullscreenReading Reading(IReadOnlySet<string> exceptions);
}
