using Movez.Core.App;

namespace Movez.Core.Notice;

/// <summary>Why the notice could not be loaded: Swift's <c>HealthNoticeError</c>.</summary>
public enum HealthNoticeError
{
    ResourceMissing,
    VersionMissing,
}

public sealed class HealthNoticeException : Exception
{
    public HealthNoticeException()
        : this(HealthNoticeError.ResourceMissing)
    {
    }

    public HealthNoticeException(HealthNoticeError error)
        : base(Describe(error))
    {
        Error = error;
    }

    public HealthNoticeException(string message)
        : base(message)
    {
    }

    public HealthNoticeException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public HealthNoticeError Error { get; }

    private static string Describe(HealthNoticeError error) => error switch
    {
        HealthNoticeError.ResourceMissing => "The health and safety notice is missing from the app bundle.",
        HealthNoticeError.VersionMissing => "The health and safety notice has no version line.",
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null),
    };
}

/// <summary>
/// The health, safety and terms notice, read from the same <c>HEALTH_AND_SAFETY.md</c> the
/// repository publishes, so the app and the README can never show two different texts.
/// </summary>
/// <remarks>
/// Platform-neutral, like the library: the parser and the acceptance rule are tested without any
/// UI. The parser knows exactly the Markdown the notice uses (headings, paragraphs, bullets, a
/// rule, italic notes and inline bold) and nothing more.
/// </remarks>
public sealed record HealthNotice(string Title, string Version, string Effective, IReadOnlyList<HealthNotice.Block> Blocks)
{
    public const string ResourceName = "HEALTH_AND_SAFETY";
    public const string ResourceExtension = "md";

    /// <summary>One block of the notice, as Swift's <c>HealthNotice.Block</c> enum.</summary>
    public abstract record Block
    {
        public sealed record Heading(string Text) : Block;

        public sealed record Paragraph(string Text) : Block;

        public sealed record Bullet(string Text) : Block;

        public sealed record Rule : Block;

        public sealed record Note(string Text) : Block;
    }

    /// <summary>A run of a block's text with the inline style it is shown in.</summary>
    public sealed record StyledRun(string Text, bool Bold, bool Italic);

    /// <summary>Swift compares the blocks element by element, so this does too.</summary>
    public bool Equals(HealthNotice? other) =>
        other is not null && Title == other.Title && Version == other.Version && Effective == other.Effective
        && Blocks.SequenceEqual(other.Blocks);

    public override int GetHashCode() => HashCode.Combine(Title, Version, Effective, Blocks.Count);

    /// <summary>
    /// The embedded notice. Missing or unversioned, the app cannot ask anyone to accept it, so both
    /// are fatal at launch, like a missing library.
    /// </summary>
    public static HealthNotice LoadBundled()
    {
        string text;
        try
        {
            text = MovezResources.ReadText(MovezResources.HealthAndSafety);
        }
        catch (FileNotFoundException)
        {
            throw new HealthNoticeException(HealthNoticeError.ResourceMissing);
        }
        return Parse(text);
    }

    public static HealthNotice Parse(string markdown)
    {
        var title = "";
        string? version = null;
        var effective = "";
        var blocks = new List<Block>();
        var pending = new List<string>();
        var pendingIsBullet = false;

        void Flush()
        {
            if (pending.Count == 0)
            {
                return;
            }
            var text = string.Join(" ", pending);
            blocks.Add(pendingIsBullet ? new Block.Bullet(text) : new Block.Paragraph(text));
            pending = [];
            pendingIsBullet = false;
        }

        foreach (var rawLine in markdown.Split(["\r\n", "\n", "\r"], StringSplitOptions.None))
        {
            var line = rawLine.Trim(' ', '\t');
            if (line.Length == 0)
            {
                Flush();
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                Flush();
                blocks.Add(new Block.Heading(line[3..]));
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                Flush();
                title = line[2..];
            }
            else if (line == "---")
            {
                Flush();
                blocks.Add(new Block.Rule());
            }
            else if (VersionLine(line) is { } parsed)
            {
                Flush();
                version = parsed.Version;
                effective = parsed.Effective;
            }
            else if (IsMockButtonRow(line))
            {
                // The README shows the buttons as text; the app has real ones.
                Flush();
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                Flush();
                pending = [line[2..]];
                pendingIsBullet = true;
            }
            else if (line.StartsWith('*') && line.EndsWith('*') && !line.StartsWith("**", StringComparison.Ordinal) && pending.Count == 0)
            {
                blocks.Add(new Block.Note(line[1..^1]));
            }
            else
            {
                // A continuation of the paragraph or bullet above: wrapped lines join with a space.
                pending.Add(line);
            }
        }
        Flush();

        if (version is null)
        {
            throw new HealthNoticeException(HealthNoticeError.VersionMissing);
        }
        return new HealthNotice(title, version, effective, blocks);
    }

    /// <summary>"*Notice version 1.0 · Effective October 19, 2026*"</summary>
    private static (string Version, string Effective)? VersionLine(string line)
    {
        var text = line.Trim('*');
        const string prefix = "Notice version ";
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var parts = text[prefix.Length..].Split('·');
        var version = parts[0].Trim(' ', '\t');
        if (version.Length == 0)
        {
            return null;
        }
        var effective = parts.Length > 1 ? parts[1].Trim(' ', '\t') : "";
        return (version, effective);
    }

    /// <summary>"[ Quit ]    [ I understand and agree ]"</summary>
    private static bool IsMockButtonRow(string line) =>
        line.StartsWith("[ ", StringComparison.Ordinal) && line.EndsWith(" ]", StringComparison.Ordinal);

    /// <summary>
    /// A block's text with its inline bold (<c>**</c>) and italics (<c>*</c>) applied, for
    /// display, as runs. Adjacent text of the same style is one run, as Foundation's
    /// <c>AttributedString</c> merges it. An unmatched marker is left as text.
    /// </summary>
    public static IReadOnlyList<StyledRun> Styled(string text)
    {
        var runs = new List<StyledRun>();
        var bold = false;
        var italic = false;
        var buffer = new System.Text.StringBuilder();

        void Emit()
        {
            if (buffer.Length == 0)
            {
                return;
            }
            if (runs.Count > 0 && runs[^1].Bold == bold && runs[^1].Italic == italic)
            {
                runs[^1] = runs[^1] with { Text = runs[^1].Text + buffer };
            }
            else
            {
                runs.Add(new StyledRun(buffer.ToString(), bold, italic));
            }
            buffer.Clear();
        }

        var index = 0;
        while (index < text.Length)
        {
            if (text.AsSpan(index).StartsWith("**") && (bold || text.IndexOf("**", index + 2, StringComparison.Ordinal) >= 0))
            {
                Emit();
                bold = !bold;
                index += 2;
            }
            else if (text[index] == '*' && (italic || text.IndexOf('*', index + 1) >= 0))
            {
                Emit();
                italic = !italic;
                index += 1;
            }
            else
            {
                buffer.Append(text[index]);
                index += 1;
            }
        }
        Emit();
        return runs;
    }
}

/// <summary>
/// Whether the user has accepted the current notice. Kept apart from the window so the launch gate
/// is a plain rule a test can read.
/// </summary>
public static class NoticeAcceptance
{
    public static bool IsNeeded(string? acceptedVersion, HealthNotice notice) => acceptedVersion != notice.Version;
}
