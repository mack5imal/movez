using System.Windows;
using System.Windows.Media;
using Movez.App.Debug;
using Movez.App.DesignSystem;
using Movez.App.Settings;
using Movez.Core.Debug.Fixtures;
using Movez.Core.UI.Settings;

namespace Movez.App.Tests.Settings;

/// <summary>
/// The Strength setup sheet's copy, which lives with the WPF view as it lives with the SwiftUI one.
/// The rest of Swift's <c>StrengthSettingsWindowTests</c> is ported in
/// <c>Movez.Core.Tests.UI.Settings.StrengthSettingsWindowTests</c>.
/// </summary>
public sealed class StrengthSettingsWindowTests
{
    [Fact]
    public void testTheSheetCarriesNoAtLeastOneGate() => Wpf.Run(() =>
    {
        // The design's "Choose at least one." note goes with the disabled button the spec
        // overruled (SPEC reconciliation 12), so the sheet has neither.
        string[] copy = [StrengthSetupSheet.Intro, StrengthSettingsSection.BreaksSub];
        Assert.All(copy, text => Assert.DoesNotContain("Choose at least one", text, StringComparison.Ordinal));
        var viewModel = SnapshotFixtures.StrengthSetupViewModel();
        Assert.NotNull(viewModel);
        var sheet = StrengthSetupSheet.Build(viewModel);
        Assert.True(
            Texts(sheet).All(text => !text.Contains("Choose at least one", StringComparison.Ordinal)),
            "nor does the sheet draw it anywhere else");
        Assert.True(SettingsViewModel.StrengthSetupCanConfirm);
        Assert.True(Buttons(sheet).Single(button => Name(button) == "Switch to Strength").IsEnabled);
    });

    [Fact]
    public void testEverySettingsSurfaceRendersAtItsMacSize() => Wpf.Run(() =>
    {
        foreach (var surface in SnapshotSurfaceExtensions.AllCases.Where(surface =>
                     surface.Family() is SnapshotFamily.Settings or SnapshotFamily.Notice))
        {
            var bitmap = SnapshotRenderer.Render(surface);
            Assert.NotNull(bitmap);
            var size = surface.Size();
            Assert.Equal((int)(size.Width * SnapshotRenderer.Scale), bitmap.PixelWidth);
            Assert.Equal((int)(size.Height * SnapshotRenderer.Scale), bitmap.PixelHeight);
        }
    });

    private static IEnumerable<string> Texts(DependencyObject root) =>
        Descendants(root).OfType<MovezText>().Select(text => text.Content);

    private static IEnumerable<MovezButton> Buttons(DependencyObject root) => Descendants(root).OfType<MovezButton>();

    private static string Name(DependencyObject element) => System.Windows.Automation.AutomationProperties.GetName(element);

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        var children = root is Visual ? VisualTreeHelper.GetChildrenCount(root) : 0;
        if (children == 0)
        {
            foreach (var logical in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                foreach (var descendant in Descendants(logical))
                {
                    yield return descendant;
                }
            }
            yield break;
        }
        for (var index = 0; index < children; index++)
        {
            foreach (var descendant in Descendants(VisualTreeHelper.GetChild(root, index)))
            {
                yield return descendant;
            }
        }
    }
}
