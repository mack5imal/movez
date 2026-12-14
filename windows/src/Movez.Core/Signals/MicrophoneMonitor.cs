namespace Movez.Core.Signals;

/// <summary>
/// Whether anything other than Movez is recording from a microphone. The port of
/// <c>Sources/movez/Signals/MicrophoneMonitor.swift</c>.
/// </summary>
/// <remarks>
/// Windows has no one property that answers this, so two readings are OR'd (DECISIONS 110). The
/// privacy consent store records, per app, a recording that has started and not stopped (see
/// <see cref="ConsentStore"/>); it is undocumented and has been seen to miss some Teams calls.
/// Core Audio's capture sessions are documented: a session in the active state on a capture
/// endpoint is a process recording, which is the Mac's per-process answer, so the Mac's decision
/// is kept as it is and fed with sessions in place of CoreAudio's process list. Both are reads of
/// state, never captures, so they see no audio and prompt for nothing.
/// <para>
/// The platform reads are handed in, so the decision runs on the Mac and the Windows app supplies
/// the registry and Core Audio adapters.
/// </para>
/// </remarks>
public sealed class MicrophoneMonitor : IMicSource
{
    /// <summary>One process doing audio input or output: on Windows, one capture-endpoint session.</summary>
    public readonly record struct AudioProcess(int Pid, bool IsRunningInput);

    /// <summary>One audio device.</summary>
    public readonly record struct AudioDevice(bool HasInputStreams, bool IsRunningSomewhere);

    private readonly int ownPID;
    private readonly Func<IReadOnlyList<AudioProcess>?> audioProcesses;
    private readonly Func<IReadOnlyList<AudioDevice>> inputDevices;
    private readonly Func<IRegistryNode?> consentStore;

    /// <param name="ownPID">Movez's own process, whose input never counts.</param>
    /// <param name="audioProcesses">The capture sessions, or null when they could not be read.</param>
    /// <param name="inputDevices">The fallback asked only when there is no session list.</param>
    /// <param name="consentStore">Opens the consent store's <c>microphone</c> key, or null when it is absent.</param>
    public MicrophoneMonitor(
        int ownPID,
        Func<IReadOnlyList<AudioProcess>?> audioProcesses,
        Func<IReadOnlyList<AudioDevice>> inputDevices,
        Func<IRegistryNode?> consentStore)
    {
        ArgumentNullException.ThrowIfNull(audioProcesses);
        ArgumentNullException.ThrowIfNull(inputDevices);
        ArgumentNullException.ThrowIfNull(consentStore);
        this.ownPID = ownPID;
        this.audioProcesses = audioProcesses;
        this.inputDevices = inputDevices;
        this.consentStore = consentStore;
    }

    /// <summary>The consent store first, since it is a handful of registry reads; Core Audio only when it says no.</summary>
    public bool IsInUse() => ConsentStoreInUse() || IsInUse(audioProcesses(), ownPID, inputDevices);

    /// <summary>What the consent store alone says.</summary>
    public bool ConsentStoreInUse()
    {
        using var root = consentStore();
        return ConsentStore.IsInUse(root);
    }

    /// <summary>
    /// The decision on its own, so it can be tested with made-up lists. <paramref name="processes"/>
    /// is null when the list could not be read; only then are the devices asked, which is why they
    /// are passed in lazily.
    /// </summary>
    public static bool IsInUse(IReadOnlyList<AudioProcess>? processes, int ownPID, Func<IReadOnlyList<AudioDevice>> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        if (processes is not null)
        {
            return processes.Any(process => process.Pid != ownPID && process.IsRunningInput);
        }
        return devices().Any(device => device.HasInputStreams && device.IsRunningSomewhere);
    }
}
