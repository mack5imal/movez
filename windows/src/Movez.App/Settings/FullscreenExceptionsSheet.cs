using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Settings;

namespace Movez.App.Settings;

/// <summary>
/// The apps whose fullscreen mode movez should ignore. The port of Swift's
/// <c>FullscreenExceptionsSheet</c>.
/// </summary>
/// <remarks>
/// The fullscreen signal is the bluntest of the three: a maximised editor looks exactly like a
/// presentation. The exceptions list is how the user sharpens it.
/// </remarks>
public static class FullscreenExceptionsSheet
{
    public const double Width = 480;
    public const double Height = 420;

    public static FrameworkElement Build(SettingsViewModel viewModel, IRunningApplications applications)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        ArgumentNullException.ThrowIfNull(applications);
        var note = new MovezText("Breaks still arrive while these apps are fullscreen.", MovezType.Version, Tokens.Text3);
        var list = ExceptionList(viewModel, applications);
        var add = AddRow(viewModel, applications);

        // The note and the list stack 10 pt apart from the top; a spacer pushes the add row to the
        // bottom of the sheet's body.
        var body = new DockPanel { LastChildFill = true, HorizontalAlignment = HorizontalAlignment.Stretch };
        DockPanel.SetDock(add, Dock.Bottom);
        add.Margin = new Thickness(0, 10, 0, 0);
        body.Children.Add(add);
        var top = StackView.V(10, StackAlignment.Start, note, list);
        top.HorizontalAlignment = HorizontalAlignment.Stretch;
        top.VerticalAlignment = VerticalAlignment.Top;
        body.Children.Add(top);
        var padded = Layout.Pad(body, Layout.Insets(14, 20, 8, 20));

        return new SheetShell("Fullscreen exceptions", Width, Height,
        [
            padded,
            MovezDivider.Make(Tokens.RuleSettings),
            SheetActions.Make(() => viewModel.OpenSheet = null),
        ], grows: padded);
    }

    private static FrameworkElement ExceptionList(SettingsViewModel viewModel, IRunningApplications applications)
    {
        var exceptions = viewModel.Settings.FullscreenExceptions;
        if (exceptions.Count == 0)
        {
            return new MovezText("No exceptions yet.", MovezType.SettingsRow, Tokens.Text3) { Margin = new Thickness(0, 8, 0, 8) };
        }
        var rows = new List<UIElement>();
        foreach (var id in exceptions)
        {
            rows.Add(new ExceptionRow(id, applications.Name(id), () => viewModel.RemoveException(id)));
            rows.Add(MovezDivider.Make(Tokens.RuleSettings));
        }
        var stack = StackView.V(0, StackAlignment.Start, [.. rows]);
        stack.HorizontalAlignment = HorizontalAlignment.Stretch;
        return stack;
    }

    private static SpacedRow AddRow(SettingsViewModel viewModel, IRunningApplications applications)
    {
        var candidates = new List<(string Value, string Label)> { ("", "Choose…") };
        candidates.AddRange(applications.Candidates(viewModel.Settings.FullscreenExceptions));
        var select = new SelectField(candidates, "", id => viewModel.AddException(id), minWidth: 200, accessibilityName: "Add running app");
        return new SpacedRow(12, new MovezText("Add running app", MovezType.SettingsRow), select, minimumGap: 12);
    }
}

/// <summary>One exception: the app's name and id, and the way back out. The port of Swift's <c>ExceptionRow</c>.</summary>
public sealed class ExceptionRow : Border
{
    public ExceptionRow(string id, string name, Action remove)
    {
        var text = StackView.V(1, StackAlignment.Start,
            new MovezText(name, MovezType.SettingsRow),
            new MovezText(id, MovezType.Version, Tokens.Text3));
        var mark = new SymbolView(Symbol.XMark, 10, MovezFontWeight.Bold, Tokens.Text3)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new PressableCapsule(remove) { Width = 20, Height = 20, Background = Brushes.Transparent, Child = mark };
        AutomationProperties.SetName(button, $"Remove {id}");
        Child = new SpacedRow(10, text, button, minimumGap: 12);
        Padding = new Thickness(0, 8, 0, 8);
        HorizontalAlignment = HorizontalAlignment.Stretch;
    }
}

/// <summary>
/// The apps a fullscreen exception can name. The Mac lists running apps by bundle id; Windows names
/// an app by its process name, which is what the fullscreen reader sees.
/// </summary>
public interface IRunningApplications
{
    /// <summary>Running apps with a window, not already excepted, by name.</summary>
    IReadOnlyList<(string Value, string Label)> Candidates(IReadOnlyList<string> excepted);

    /// <summary>The app's own name, or its id when it is not running.</summary>
    string Name(string id);
}

/// <summary>The processes on this PC that have a main window.</summary>
public sealed class RunningApplications : IRunningApplications
{
    public IReadOnlyList<(string Value, string Label)> Candidates(IReadOnlyList<string> excepted)
    {
        ArgumentNullException.ThrowIfNull(excepted);
        var seen = new HashSet<string>(excepted, StringComparer.OrdinalIgnoreCase);
        var candidates = new List<(string Value, string Label)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.MainWindowHandle == IntPtr.Zero || !seen.Add(process.ProcessName))
                {
                    continue;
                }
                candidates.Add((process.ProcessName, Describe(process) ?? process.ProcessName));
            }
        }
        return candidates.OrderBy(candidate => candidate.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public string Name(string id)
    {
        foreach (var process in Process.GetProcessesByName(id))
        {
            using (process)
            {
                if (Describe(process) is { } name)
                {
                    return name;
                }
            }
        }
        return id;
    }

    private static string? Describe(Process process)
    {
        try
        {
            var description = process.MainModule?.FileVersionInfo.FileDescription;
            return string.IsNullOrWhiteSpace(description) ? null : description;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Another user's or an elevated process cannot be opened; its process name stands in.
            return null;
        }
    }
}

/// <summary>No running apps and every id its own name: what a snapshot draws, so it never depends on the PC.</summary>
public sealed class NoRunningApplications : IRunningApplications
{
    public IReadOnlyList<(string Value, string Label)> Candidates(IReadOnlyList<string> excepted) => [];

    public string Name(string id) => id;
}
