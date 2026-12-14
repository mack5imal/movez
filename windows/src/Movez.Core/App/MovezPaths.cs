using Movez.Core.Scheduler;

namespace Movez.Core.App;

/// <summary>
/// The one place that decides where Movez keeps its files: <c>%APPDATA%\Movez</c> by default, or
/// the folder a <c>--data-dir</c> argument names. The state, the history and the settings all live
/// there, so a test, or a second copy of the app run by hand, can be pointed at a scratch folder
/// with one argument and never touch the real record.
/// </summary>
public static class MovezPaths
{
    /// <summary>Movez's folder inside the user's roaming application data.</summary>
    public const string FolderName = "Movez";

    /// <summary>The argument that points the app at another data folder.</summary>
    public const string DataDirOption = "--data-dir";

    public const string StateFileName = "state.json";
    public const string HistoryFileName = "history.json";
    public const string SettingsFileName = "settings.json";

    /// <summary>
    /// Called with the real application data folder whenever it is resolved. Nothing sets it in
    /// the app; the core tests set it to throw, so a test that forgets to pass a temporary folder
    /// fails instead of writing into the user's own <c>%APPDATA%</c>.
    /// </summary>
    internal static Action<string>? RealApplicationDataGuard { get; set; }

    /// <summary>
    /// The data folder, created if it is missing: <paramref name="dataDirOverride"/> as given
    /// when there is one, otherwise <c>%APPDATA%\Movez</c>.
    /// </summary>
    public static string DataDirectory(string? dataDirOverride = null) =>
        dataDirOverride is { Length: > 0 } directory
            ? CreateOwnerOnly(Path.GetFullPath(directory))
            : ApplicationSupportDirectory();

    /// <summary>
    /// Movez's folder inside <paramref name="baseDirectory"/>, created if it is missing.
    /// <paramref name="baseDirectory"/> defaults to the user's roaming application data
    /// (<c>%APPDATA%</c>); tests pass a temporary folder so they never create the real one.
    /// </summary>
    public static string ApplicationSupportDirectory(string? baseDirectory = null) =>
        CreateOwnerOnly(Path.Combine(baseDirectory ?? RealApplicationData(), FolderName));

    /// <summary>
    /// The value of <c>--data-dir &lt;folder&gt;</c> or <c>--data-dir=&lt;folder&gt;</c> among
    /// <paramref name="arguments"/>, or null when there is none.
    /// </summary>
    public static string? DataDirArgument(IReadOnlyList<string> arguments)
    {
        for (var index = 0; index < arguments.Count; index++)
        {
            var argument = arguments[index];
            if (argument == DataDirOption)
            {
                return index + 1 < arguments.Count ? arguments[index + 1] : null;
            }
            if (argument.StartsWith(DataDirOption + "=", StringComparison.Ordinal))
            {
                return argument[(DataDirOption.Length + 1)..];
            }
        }
        return null;
    }

    private static string RealApplicationData()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(root))
        {
            throw new PersistenceException("no application data directory");
        }
        RealApplicationDataGuard?.Invoke(root);
        return root;
    }

    /// <summary>
    /// Creates the folder, owner-only where the file system has Unix modes. On Windows the folder
    /// inherits the ACL of the user's profile, which already keeps it to that user.
    /// </summary>
    private static string CreateOwnerOnly(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
        }
        else
        {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return directory;
    }
}
