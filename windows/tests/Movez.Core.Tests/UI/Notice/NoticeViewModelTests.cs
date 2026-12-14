using Movez.Core.Notice;
using Movez.Core.Settings;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Settings;
using Movez.Core.UI.Notice;
using Movez.Core.UI.Settings;

namespace Movez.Core.Tests.UI.Notice;

/// <summary>
/// The notice window's rules: nobody accepts a notice they never scrolled through, an acceptance
/// is recorded once with its version and time, and the copy reopened from Settings is read-only.
/// </summary>
public sealed class NoticeViewModelTests
{
    private readonly DateTimeOffset acceptedAt = DateTimeOffset.FromUnixTimeSeconds(1_793_000_000);

    private NoticeViewModel MakeViewModel(
        NoticeViewModel.NoticeMode mode,
        SettingsStore? settings = null,
        Action? onAgree = null,
        Action? onQuit = null,
        Action? onClose = null)
    {
        var at = acceptedAt;
        return new NoticeViewModel(
            HealthNotice.LoadBundled(),
            mode,
            settings ?? new SettingsStore(ScratchSettings.Make()),
            now: () => at,
            onAgree: onAgree ?? (() => { }),
            onQuit: onQuit ?? (() => { }),
            onClose: onClose ?? (() => { }));
    }

    [Fact]
    public void testAgreeWaitsForTheEndOfTheNotice()
    {
        var settings = new SettingsStore(ScratchSettings.Make());
        var agreed = 0;
        var viewModel = MakeViewModel(NoticeViewModel.NoticeMode.Accept, settings, onAgree: () => agreed += 1);

        Assert.False(viewModel.CanAgree);
        Assert.Equal("Scroll to the end to continue.", viewModel.Hint);
        viewModel.Agree();
        Assert.True(agreed == 0, "pressing early does nothing");
        Assert.Null(settings.AcceptedNoticeVersion);

        viewModel.EndReached();
        Assert.True(viewModel.CanAgree);
        Assert.Null(viewModel.Hint);
    }

    [Fact]
    public void testAgreeRecordsTheVersionAndTimeOnce()
    {
        var settings = new SettingsStore(ScratchSettings.Make());
        var agreed = 0;
        var viewModel = MakeViewModel(NoticeViewModel.NoticeMode.Accept, settings, onAgree: () => agreed += 1);
        viewModel.EndReached();

        viewModel.Agree();
        viewModel.Agree();

        Assert.True(agreed == 1, "a second press must not start a second coordinator");
        Assert.Equal("1.0", settings.AcceptedNoticeVersion);
        Assert.Equal(acceptedAt, settings.AcceptedNoticeAt);
        Assert.False(viewModel.CanAgree);
    }

    [Fact]
    public void testQuitIsAlwaysThere()
    {
        var quit = false;
        var viewModel = MakeViewModel(NoticeViewModel.NoticeMode.Accept, onQuit: () => quit = true);
        viewModel.Quit();
        Assert.True(quit);
    }

    [Fact]
    public void testReadModeCannotAgreeAndSaysWhenItWasAccepted()
    {
        var settings = new SettingsStore(ScratchSettings.Make());
        settings.AcceptNotice("1.0", acceptedAt);
        var closed = false;
        var viewModel = MakeViewModel(NoticeViewModel.NoticeMode.Read, settings, onClose: () => closed = true);

        viewModel.EndReached();
        Assert.False(viewModel.CanAgree);
        Assert.Null(viewModel.Hint);
        Assert.Equal(
            $"You accepted version 1.0 on {NoticeViewModel.DateText(acceptedAt)}.",
            viewModel.AcceptedLine);
        viewModel.Close();
        Assert.True(closed);
    }

    [Fact]
    public void testTheVersionLineReadsLikeTheFile()
    {
        Assert.Equal(
            "Notice version 1.0 · Effective October 19, 2026",
            MakeViewModel(NoticeViewModel.NoticeMode.Accept).VersionLine);
    }

    // Settings

    [Fact]
    public void testSettingsShowsTheAcceptanceAndOpensTheNotice()
    {
        var settings = new SettingsStore(ScratchSettings.Make());
        var opened = false;
        var viewModel = new SettingsViewModel(
            settings,
            RoutineTestSupport.Library,
            launchAtLogin: new FakeLaunchAtLogin(),
            openNotice: () => opened = true);
        Assert.Null(viewModel.NoticeDetail);

        settings.AcceptNotice("1.0", acceptedAt);
        Assert.Equal($"Accepted {NoticeViewModel.DateText(acceptedAt)} · version 1.0", viewModel.NoticeDetail);

        viewModel.OpenNotice();
        Assert.True(opened);
    }
}
