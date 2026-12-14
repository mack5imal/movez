using System.Globalization;

namespace Movez.Core.Strength;

/// <summary>
/// How a library dose reads on screen: the design's dose display rule (<c>design/HANDOFF.md
/// §strength-set</c>, "Dose display rule").
/// </summary>
/// <remarks>
/// The library's text stays the only source; this only rewrites its shorthand. <c>/side</c> is
/// written for people who already know the notation, so it is spelt out, and the modifiers after
/// the first comma move to a quieter line of their own so the rep target reads first.
/// </remarks>
public sealed record DoseText
{
    /// <summary>The rep target, time or hold: "12 reps", "10 each side".</summary>
    public string Line { get; }

    /// <summary>What qualifies it, on a line of its own: "Alternating · 2 s hold". Null when there is none.</summary>
    public string? Modifier { get; }

    public DoseText(string line, string? modifier)
    {
        Line = line;
        Modifier = modifier;
    }

    public DoseText(string dose)
    {
        // Split before rewriting, because the rewrite of "each direction/side" adds a comma of its
        // own that must not be mistaken for the library's.
        var trimmed = TrimWhitespaces(dose);
        string head;
        string? tail;
        var comma = trimmed.IndexOf(',', StringComparison.Ordinal);
        if (comma >= 0)
        {
            head = trimmed[..comma];
            tail = trimmed[(comma + 1)..];
        }
        else
        {
            head = trimmed;
            tail = null;
        }

        Line = SpellOutSides(TrimWhitespaces(head));

        // Swift's split(separator:) drops empty pieces before they are trimmed.
        var parts = (tail ?? "")
            .Split(',')
            .Where(part => part.Length > 0)
            .Select(part => SpellOutSides(TrimWhitespaces(part)))
            .Where(part => part.Length > 0)
            .ToList();
        if (parts.Count == 0)
        {
            Modifier = null;
        }
        else
        {
            var joined = string.Join(" · ", parts);
            Modifier = joined[..1].ToUpper(CultureInfo.InvariantCulture) + joined[1..];
        }
    }

    /// <summary>"10/side" → "10 each side"; "2 each direction/side" → "2 each direction, each side".</summary>
    private static string SpellOutSides(string text) =>
        text
            .Replace("each direction/side", "each direction, each side", StringComparison.Ordinal)
            .Replace("/side", " each side", StringComparison.Ordinal);

    /// <summary>Swift's <c>.whitespaces</c>: spaces and tabs, but not line breaks.</summary>
    private static string TrimWhitespaces(string text) =>
        text.Trim(' ', '\t');
}
