using System.IO;
using System.Security;
using Microsoft.Win32;
using Movez.Core.Signals;

namespace Movez.App.Signals;

/// <summary>A registry key opened read-only, as the consent-store parser walks it.</summary>
internal sealed class RegistryNode : IRegistryNode
{
    private readonly RegistryKey key;

    private RegistryNode(RegistryKey key)
    {
        this.key = key;
    }

    /// <summary>A key under HKEY_CURRENT_USER, read-only, or null when it is absent or cannot be opened.</summary>
    public static RegistryNode? OpenCurrentUser(string path) => Open(() => Registry.CurrentUser.OpenSubKey(path, writable: false));

    public IReadOnlyList<string> SubKeyNames()
    {
        try
        {
            return key.GetSubKeyNames();
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return [];
        }
    }

    public IRegistryNode? OpenSubKey(string name) => Open(() => key.OpenSubKey(name, writable: false));

    public object? GetValue(string name)
    {
        try
        {
            return key.GetValue(name);
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    public void Dispose() => key.Dispose();

    /// <summary>A key deleted between being listed and being opened, or one the user may not read, reads as absent.</summary>
    private static RegistryNode? Open(Func<RegistryKey?> open)
    {
        try
        {
            return open() is { } opened ? new RegistryNode(opened) : null;
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            return null;
        }
    }

    private static bool IsReadFailure(Exception exception) =>
        exception is SecurityException or IOException or UnauthorizedAccessException or ObjectDisposedException;
}
