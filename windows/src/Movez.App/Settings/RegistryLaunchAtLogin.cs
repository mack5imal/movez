using System.IO;
using System.Security;
using Microsoft.Win32;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// Launch at login on Windows: a <c>Movez</c> value under
/// <c>HKCU\Software\Microsoft\Windows\CurrentVersion\Run</c> holding the quoted path of the running
/// exe (DECISIONS 117). The counterpart of the Mac's <c>SMAppService.mainApp</c>, toggled from the
/// same Settings row.
/// </summary>
/// <remarks>
/// A per-user value needs no elevation and no installer, which suits an unsigned exe that may live
/// anywhere. It is "enabled" only when the value names this exe: a value left by a copy that was
/// moved would start nothing, so the row shows it as off and turning it on rewrites it. The key the
/// value lives under is injected so the tests write under <c>HKCU\Software\Movez.Tests</c> only.
/// </remarks>
public sealed class RegistryLaunchAtLogin : ILaunchAtLoginService
{
    /// <summary>The per-user key Windows starts programs from at sign-in.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>The value's name.</summary>
    public const string ValueName = "Movez";

    private readonly RegistryKey root;

    /// <param name="executablePath">The exe to start; the running one in the app.</param>
    /// <param name="root">The hive; the current user's unless a test says otherwise.</param>
    /// <param name="keyPath">The key under <paramref name="root"/>; the real <c>Run</c> key unless a test says otherwise.</param>
    public RegistryLaunchAtLogin(string executablePath, RegistryKey? root = null, string keyPath = RunKeyPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(executablePath);
        ArgumentException.ThrowIfNullOrEmpty(keyPath);
        ExecutablePath = executablePath;
        this.root = root ?? Registry.CurrentUser;
        KeyPath = keyPath;
    }

    public string ExecutablePath { get; }

    public string KeyPath { get; }

    /// <summary>What the value holds: the exe's path in quotes, so a path with spaces starts the right file.</summary>
    public string Command => Quote(ExecutablePath);

    public bool IsEnabled
    {
        get
        {
            using var key = root.OpenSubKey(KeyPath, writable: false);
            return key?.GetValue(ValueName) is string value && string.Equals(value, Command, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>The running exe's path, which a single-file publish reports as the exe itself.</summary>
    public static string? CurrentExecutable => Environment.ProcessPath;

    public static string Quote(string path) => "\"" + path + "\"";

    public void SetEnabled(bool enabled)
    {
        try
        {
            if (enabled)
            {
                using var key = root.CreateSubKey(KeyPath, writable: true);
                key.SetValue(ValueName, Command, RegistryValueKind.String);
            }
            else
            {
                using var key = root.OpenSubKey(KeyPath, writable: true);
                key?.DeleteValue(ValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception error) when (error is UnauthorizedAccessException or SecurityException or IOException)
        {
            // The refusal reaches the Settings row, as SMAppService's does on the Mac.
            throw new LaunchAtLoginException("Windows refused the startup entry", error);
        }
    }
}
