using System.Runtime.InteropServices;
using Movez.Core.App;
using Movez.Core.Signals;

namespace Movez.App.Signals;

/// <summary>
/// The audio sessions on every active capture endpoint: Core Audio's documented answer to "who is
/// recording", read without capturing anything.
/// </summary>
/// <remarks>
/// Each endpoint's <c>IAudioSessionManager2</c> lists its sessions; one in
/// <c>AudioSessionStateActive</c> is a process recording right now, and
/// <c>IAudioSessionControl2::GetProcessId</c> names it, so Movez's own process can be left out as
/// the Mac leaves it out. The interop is written by hand rather than taken from NAudio, since only
/// these few calls are needed (DECISIONS 110). Only the vtable slots up to the last method called
/// are declared with their real shapes; their order is what matters.
/// </remarks>
internal static class CoreAudioSessions
{
    private const int EDataFlowCapture = 1;
    private const int DeviceStateActive = 1;
    private const int ClsCtxAll = 0x17;
    private const int AudioSessionStateActive = 1;

    private static readonly Guid AudioSessionManager2Id = new("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

    /// <summary>
    /// Every capture session as a process with its input running or not, or null when Core Audio
    /// could not be asked, which sends the decision to its fallback. A PC with no microphone has
    /// no capture endpoints and reads as an empty list.
    /// </summary>
    public static IReadOnlyList<MicrophoneMonitor.AudioProcess>? CaptureSessions()
    {
        IMMDeviceEnumerator? enumerator = null;
        IMMDeviceCollection? devices = null;
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            if (enumerator.EnumAudioEndpoints(EDataFlowCapture, DeviceStateActive, out devices) != 0 || devices is null)
            {
                return null;
            }
            if (devices.GetCount(out var count) != 0)
            {
                return null;
            }
            var sessions = new List<MicrophoneMonitor.AudioProcess>();
            for (uint index = 0; index < count; index++)
            {
                if (devices.Item(index, out var device) != 0 || device is null)
                {
                    continue;
                }
                try
                {
                    AddSessions(device, sessions);
                }
                finally
                {
                    Marshal.ReleaseComObject(device);
                }
            }
            return sessions;
        }
        catch (Exception exception) when (exception is COMException or InvalidCastException)
        {
            MovezLog.SignalsError($"core audio sessions could not be read: {exception.Message}");
            return null;
        }
        finally
        {
            if (devices is not null)
            {
                Marshal.ReleaseComObject(devices);
            }
            if (enumerator is not null)
            {
                Marshal.ReleaseComObject(enumerator);
            }
        }
    }

    private static void AddSessions(IMMDevice device, List<MicrophoneMonitor.AudioProcess> sessions)
    {
        var iid = AudioSessionManager2Id;
        if (device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var activated) != 0 || activated is not IAudioSessionManager2 manager)
        {
            return;
        }
        IAudioSessionEnumerator? list = null;
        try
        {
            if (manager.GetSessionEnumerator(out list) != 0 || list is null || list.GetCount(out var count) != 0)
            {
                return;
            }
            for (var index = 0; index < count; index++)
            {
                if (list.GetSession(index, out var session) != 0 || session is null)
                {
                    continue;
                }
                try
                {
                    // The system-sounds session is Windows' own, never a recording.
                    if (session.IsSystemSoundsSession() == 0)
                    {
                        continue;
                    }
                    if (session.GetState(out var state) == 0 && session.GetProcessId(out var pid) == 0)
                    {
                        sessions.Add(new MicrophoneMonitor.AudioProcess((int)pid, state == AudioSessionStateActive));
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(session);
                }
            }
        }
        finally
        {
            if (list is not null)
            {
                Marshal.ReleaseComObject(list);
            }
            Marshal.ReleaseComObject(manager);
        }
    }

    [ComImport]
    [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig]
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport]
    [Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int Item(uint index, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int context, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport]
    [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        // IAudioSessionManager
        [PreserveSig]
        int GetAudioSessionControl(IntPtr sessionId, int flags, out IntPtr control);

        [PreserveSig]
        int GetSimpleAudioVolume(IntPtr sessionId, int flags, out IntPtr volume);

        // IAudioSessionManager2
        [PreserveSig]
        int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport]
    [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport]
    [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig]
        int GetState(out int state);

        [PreserveSig]
        int GetDisplayName(out IntPtr name);

        [PreserveSig]
        int SetDisplayName(IntPtr name, IntPtr eventContext);

        [PreserveSig]
        int GetIconPath(out IntPtr path);

        [PreserveSig]
        int SetIconPath(IntPtr path, IntPtr eventContext);

        [PreserveSig]
        int GetGroupingParam(out Guid grouping);

        [PreserveSig]
        int SetGroupingParam(ref Guid grouping, IntPtr eventContext);

        [PreserveSig]
        int RegisterAudioSessionNotification(IntPtr client);

        [PreserveSig]
        int UnregisterAudioSessionNotification(IntPtr client);

        // IAudioSessionControl2
        [PreserveSig]
        int GetSessionIdentifier(out IntPtr identifier);

        [PreserveSig]
        int GetSessionInstanceIdentifier(out IntPtr identifier);

        [PreserveSig]
        int GetProcessId(out uint processId);

        /// <summary>S_OK (0) for the system-sounds session, S_FALSE (1) for any other.</summary>
        [PreserveSig]
        int IsSystemSoundsSession();
    }
}
