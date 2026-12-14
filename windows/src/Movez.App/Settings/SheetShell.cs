using System.Windows;
using System.Windows.Controls;
using Movez.App.DesignSystem;
using Movez.Core.UI.DesignSystem;

namespace Movez.App.Settings;

/// <summary>
/// The card every settings sheet sits in: its title over a rule, the content, on the solid panel
/// fill with a hairline border, rounded and shadowed like the menu. The port of Swift's
/// <c>SheetShell</c>.
/// </summary>
/// <remarks>
/// A sheet given a height lays its parts out top to bottom and gives whatever is left to the one
/// part that grows (the library's list, the exceptions' body), as the <c>.frame(maxHeight:
/// .infinity)</c> or the spacer inside that part does on the Mac.
/// </remarks>
public sealed class SheetShell : Border
{
    public SheetShell(string title, double width, double? height, IReadOnlyList<UIElement> content, UIElement? grows = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        Width = width;
        if (height is { } fixedHeight)
        {
            Height = fixedHeight;
        }
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Effect = TokenBrushes.Shadow(Tokens.Shadow.Menu);

        var body = new Grid();
        var parts = new List<UIElement>
        {
            Layout.Pad(new MovezText(title, MovezType.SettingsTitle), Layout.Insets(16, 20, 14, 20)),
            MovezDivider.Make(Tokens.RuleSettings),
        };
        parts.AddRange(content);
        foreach (var part in parts)
        {
            var growing = height is not null && ReferenceEquals(part, grows);
            body.RowDefinitions.Add(new RowDefinition
            {
                Height = growing ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
            });
            if (part is FrameworkElement element)
            {
                element.HorizontalAlignment = HorizontalAlignment.Stretch;
                if (growing)
                {
                    element.VerticalAlignment = VerticalAlignment.Stretch;
                }
            }
            Grid.SetRow(part, body.RowDefinitions.Count - 1);
            body.Children.Add(part);
        }
        if (height is not null && grows is null)
        {
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        }
        Child = Card.Make(body, Tokens.PanelSolid, Tokens.Radius.Settings, new Thickness(0));
    }
}

/// <summary>
/// Cancel on the left of Apply, the way every sheet in the app ends: the port of Swift's
/// <c>SheetActions</c>, right-aligned and 12 pt apart.
/// </summary>
public static class SheetActions
{
    public static FrameworkElement Make(Action confirm, string confirmTitle = "Done", Action? cancel = null)
    {
        var buttons = new List<UIElement>();
        if (cancel is not null)
        {
            buttons.Add(new MovezButton("Cancel", ButtonKind.Secondary, action: cancel));
        }
        buttons.Add(new MovezButton(confirmTitle, ButtonKind.Primary, action: confirm));
        var row = Row.Make(12, [.. buttons]);
        row.HorizontalAlignment = HorizontalAlignment.Right;
        var padded = Layout.Pad(row, Layout.Insets(14, 20, 16, 20));
        padded.HorizontalAlignment = HorizontalAlignment.Stretch;
        return padded;
    }
}
