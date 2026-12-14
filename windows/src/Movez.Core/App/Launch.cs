using System.Text.Json;
using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Notice;
using Movez.Core.Scheduler;

namespace Movez.Core.App;

/// <summary>
/// How Movez tells the user it cannot start. Behind an interface because the only honest response
/// to a missing notice or library is a message and a quit, and neither is something a test can
/// survive.
/// </summary>
public interface IFatalPresenter
{
    void PresentFatal(Exception failure);
}

/// <summary>The one the tests assert against.</summary>
public sealed class RecordingFatalPresenter : IFatalPresenter
{
    private readonly List<Exception> errors = [];

    public IReadOnlyList<Exception> Errors => errors;

    public void PresentFatal(Exception failure) => errors.Add(failure);
}

/// <summary>The stores a launch opened, and what went wrong if they could not be.</summary>
public sealed record LaunchStores(HistoryStore History, ISnapshotStore? SnapshotStore, string? Problem = null)
{
    /// <summary>Where the settings are saved; null when the data folder could not be opened.</summary>
    public string? SettingsPath { get; init; }
}

/// <summary>The decisions made once, at launch, before anything else exists.</summary>
public static class Launch
{
    /// <summary>
    /// The sentence the menu shows when the data folder cannot be opened. The Mac names its
    /// Application Support folder; Windows names the folder its users know, AppData.
    /// </summary>
    public const string StoreProblem = "Movez can't save to its folder in AppData, so nothing will be kept after quitting.";

    /// <summary>
    /// Opens the history and state files in Movez's folder inside <paramref name="baseDirectory"/>
    /// (or in <paramref name="dataDirOverride"/> itself, from <c>--data-dir</c>). A folder that
    /// cannot be made, such as a plain file named <c>Movez</c> in the way, leaves the app running
    /// from memory, and says so, rather than running a whole session that is lost at quit (APP-3).
    /// </summary>
    public static LaunchStores OpenStores(string? baseDirectory = null, string? dataDirOverride = null)
    {
        try
        {
            var directory = dataDirOverride is { Length: > 0 }
                ? MovezPaths.DataDirectory(dataDirOverride)
                : MovezPaths.ApplicationSupportDirectory(baseDirectory);
            var history = new FileHistoryStore(Path.Combine(directory, MovezPaths.HistoryFileName));
            return new LaunchStores(
                new HistoryStore(history),
                new FileSnapshotStore(Path.Combine(directory, MovezPaths.StateFileName)))
            {
                SettingsPath = Path.Combine(directory, MovezPaths.SettingsFileName),
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or PersistenceException)
        {
            MovezLog.StoreError($"the data folder could not be opened, running from memory: {error.Message}");
            return new LaunchStores(new HistoryStore(), null, StoreProblem);
        }
    }

    /// <summary>
    /// The movement library is the app's content: without it there is nothing to serve, so a
    /// failure here is fatal and loud rather than an app that quietly offers no movements.
    /// </summary>
    public static MovementLibrary? LoadLibrary(IFatalPresenter presenter, Func<MovementLibrary>? load = null)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        try
        {
            return (load ?? LibraryLoader.LoadBundled)();
        }
        catch (Exception error) when (error is LibraryException or DecodingException or IOException or JsonException)
        {
            presenter.PresentFatal(error);
            return null;
        }
    }

    /// <summary>
    /// The strength library is Strength mode's content, checked against the movement library its
    /// overlaps name. A file that will not load is as loud as a missing movement library: a mode
    /// that quietly served nothing would be worse than an app that says it cannot start.
    /// </summary>
    public static StrengthLibrary? LoadStrengthLibrary(MovementLibrary movementLibrary, IFatalPresenter presenter)
    {
        ArgumentNullException.ThrowIfNull(presenter);
        try
        {
            return StrengthLibraryLoader.LoadBundled(movementLibrary);
        }
        catch (Exception error) when (error is LibraryException or DecodingException or IOException or JsonException)
        {
            presenter.PresentFatal(error);
            return null;
        }
    }

    /// <summary>
    /// The health and safety notice has to be accepted before anything runs, so a notice that will
    /// not load is as fatal as a missing library: there would be nothing to accept.
    /// </summary>
    public static HealthNotice? LoadNotice(IFatalPresenter presenter, Func<HealthNotice>? load = null)
    {
        try
        {
            return (load ?? HealthNotice.LoadBundled)();
        }
        catch (Exception error) when (error is HealthNoticeException or IOException or JsonException)
        {
            presenter.PresentFatal(error);
            return null;
        }
    }
}
