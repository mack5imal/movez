using Movez.App.Settings;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Settings;
using Movez.Core.UI.MenuBar;
using Movez.Core.UI.Settings;

namespace Movez.App.Tests.Settings;

/// <summary>
/// The window half of Swift's <c>SettingsWindowLifecycleTests</c>: the close button hides the one
/// kept window and tells the view model, which is what drops a half-done setup (UI-25), and a
/// request from the flyout opens it at the setup it names. The view model's half is ported in
/// <c>Movez.Core.Tests.UI.Settings.SettingsWindowLifecycleTests</c>.
/// </summary>
public sealed class SettingsWindowControllerTests
{
    private static SettingsViewModel MakeViewModel()
    {
        var library = LibraryLoader.LoadBundled();
        return new SettingsViewModel(
            new SettingsStore(new InMemorySettingsBackend()),
            library,
            StrengthLibraryLoader.LoadBundled(library),
            new FakeLaunchAtLogin());
    }

    [Fact]
    public void testTheCloseButtonHidesTheWindowAndDeclinesAnOpenSetup() => Wpf.Run(() =>
    {
        using var viewModel = MakeViewModel();
        using var controller = new SettingsWindowController(viewModel);
        controller.Show();
        Assert.True(controller.IsOpen);
        var window = controller.Window;
        Assert.NotNull(window);

        viewModel.RequestMode(BreakMode.Strength);
        Assert.Equal(SettingsViewModel.Sheet.ModeSetup, viewModel.OpenSheet);

        // The title bar's close button: the window is kept and hidden, never destroyed.
        window.Close();
        Assert.False(controller.IsOpen);
        Assert.Null(viewModel.OpenSheet);
        Assert.NotEqual(BreakMode.Strength, viewModel.Settings.Mode);

        controller.Show();
        Assert.Same(window, controller.Window);
        Assert.True(controller.IsOpen);
        controller.Close();
    });

    [Fact]
    public void testARequestFromTheFlyoutOpensTheWindowAtTheSetupItNames() => Wpf.Run(() =>
    {
        using var viewModel = MakeViewModel();
        using var controller = new SettingsWindowController(viewModel);
        Assert.False(controller.IsOpen);

        OpenSettingsRequests.Post(BreakMode.Strength.RawValue());
        Assert.True(controller.IsOpen);
        Assert.Equal(SettingsViewModel.Sheet.ModeSetup, viewModel.OpenSheet);
        controller.Close();
    });
}
