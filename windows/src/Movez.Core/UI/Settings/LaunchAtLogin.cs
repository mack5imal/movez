namespace Movez.Core.UI.Settings;

/// <summary>Registering Movez to start with the user's session.</summary>
/// <remarks>
/// Behind an interface because the real registration writes to the system (the Mac's
/// <c>SMAppService</c>, a <c>Run</c> registry value on Windows): it cannot be exercised in a test,
/// and it can legitimately refuse. What the tests check is that the refusal reaches the user instead
/// of being swallowed. The Windows registration lives in the app; this layer only knows the
/// interface.
/// </remarks>
public interface ILaunchAtLoginService
{
    bool IsEnabled { get; }

    void SetEnabled(bool enabled);
}

/// <summary>The stand-in the tests drive, and the one the snapshots render against.</summary>
public sealed class FakeLaunchAtLogin(bool isEnabled = false) : ILaunchAtLoginService
{
    public bool IsEnabled { get; private set; } = isEnabled;

    public List<bool> Calls { get; } = [];

    /// <summary>Set to make the next <see cref="SetEnabled"/> fail, the way a refused registration does.</summary>
    public Exception? Failure { get; set; }

    public void SetEnabled(bool enabled)
    {
        Calls.Add(enabled);
        if (Failure is { } failure)
        {
            throw failure;
        }
        IsEnabled = enabled;
    }
}

/// <summary>
/// What a settings window built without the app's registration uses: nothing is registered, and a
/// request says so in the row rather than pretending to succeed.
/// </summary>
public sealed class UnavailableLaunchAtLogin : ILaunchAtLoginService
{
    public bool IsEnabled => false;

    public void SetEnabled(bool enabled) => throw new LaunchAtLoginException("Launch at login is not available here");
}

/// <summary>What the settings row says when registration is refused.</summary>
public sealed class LaunchAtLoginException : Exception
{
    public LaunchAtLoginException()
    {
    }

    public LaunchAtLoginException(string reason)
        : base(reason)
    {
    }

    public LaunchAtLoginException(string reason, Exception innerException)
        : base(reason, innerException)
    {
    }

    /// <summary>The Mac's <c>LaunchAtLoginError.unsigned</c>, which tests use as a refusal; renamed because
    /// .NET's analyzers keep type names out of member names.</summary>
    public static LaunchAtLoginException Refused => new("macOS refused the login item");
}
