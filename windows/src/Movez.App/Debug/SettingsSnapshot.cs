using System.Windows;
using Movez.App.DesignSystem;
using Movez.App.Notice;
using Movez.App.Settings;
using Movez.Core.Debug.Fixtures;
using Movez.Core.Library;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Notice;
using Movez.Core.UI.Settings;

namespace Movez.App.Debug;

/// <summary>
/// The settings window, the sheets that open over it, its Strength states, the debug tools and
/// the health and safety notice, drawn from the core's frozen fixtures. The port of the settings
/// and notice tables of Swift's <c>SnapshotRenderer</c>.
/// </summary>
public static class SettingsSnapshot
{
    /// <summary>The fixture a settings surface is drawn from, or null for a surface of another family.</summary>
    public static SettingsViewModel? ViewModel(SnapshotSurface surface) => surface switch
    {
        SnapshotSurface.Settings => SnapshotFixtures.SettingsViewModel(),
        SnapshotSurface.SettingsHours => SnapshotFixtures.SettingsViewModel(SettingsViewModel.Sheet.WorkingHours),
        SnapshotSurface.SettingsLibrary => SnapshotFixtures.SettingsViewModel(SettingsViewModel.Sheet.Library, search: "hip"),
        SnapshotSurface.SettingsExceptions => SnapshotFixtures.SettingsViewModel(SettingsViewModel.Sheet.Exceptions),
        SnapshotSurface.SettingsCustom => SnapshotFixtures.SettingsViewModel(preset: PresetId.Custom),
        SnapshotSurface.SettingsStrength => SnapshotFixtures.StrengthSettingsViewModel(),
        SnapshotSurface.SettingsStrengthLibrary => SnapshotFixtures.StrengthSettingsViewModel(SettingsViewModel.Sheet.ModeLibrary),
        SnapshotSurface.SettingsStrengthSetup => SnapshotFixtures.StrengthSetupViewModel(),
        SnapshotSurface.Debug => SnapshotFixtures.DebugSettingsViewModel(),
        _ => null,
    };

    /// <summary>The settings surface's view, or null when it is not one or its fixture would not load.</summary>
    public static FrameworkElement? For(SnapshotSurface surface) =>
        ViewModel(surface) is { } viewModel
            ? new SettingsScreen(viewModel, surface.Size().Height, new NoRunningApplications())
            : null;

    /// <summary>
    /// The notice waiting to be accepted, scrolled to its end, and reopened from Settings. A notice
    /// that will not load is drawn as the line saying so, as the Mac's renderer draws it.
    /// </summary>
    public static FrameworkElement? Notice(SnapshotSurface surface)
    {
        var viewModel = surface switch
        {
            SnapshotSurface.Notice => SnapshotFixtures.NoticeViewModel(NoticeViewModel.NoticeMode.Accept),
            SnapshotSurface.NoticeEnd => SnapshotFixtures.NoticeViewModel(NoticeViewModel.NoticeMode.Accept, reachedEnd: true),
            SnapshotSurface.NoticeRead => SnapshotFixtures.NoticeViewModel(NoticeViewModel.NoticeMode.Read),
            _ => null,
        };
        if (viewModel is null)
        {
            return surface.Family() == SnapshotFamily.Notice
                ? new MovezText("The bundled notice did not load.", MovezType.PanelTitle)
                : null;
        }
        return new NoticeScreen(viewModel);
    }
}
