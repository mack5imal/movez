using Movez.Core.App;
using Movez.Core.Notice;
using Movez.Core.Settings;
using Movez.Core.Tests.Settings;

namespace Movez.Core.Tests.Notice;

/// <summary>
/// The notice the app asks people to accept is the repository's own HEALTH_AND_SAFETY.md, parsed
/// into blocks. These hold the parser to that file and the acceptance rule to its version.
/// </summary>
public class HealthNoticeTests
{
    private static HealthNotice Bundled() => HealthNotice.LoadBundled();

    private static string Text(HealthNotice.Block block) => block switch
    {
        HealthNotice.Block.Heading heading => heading.Text,
        HealthNotice.Block.Paragraph paragraph => paragraph.Text,
        HealthNotice.Block.Bullet bullet => bullet.Text,
        HealthNotice.Block.Note note => note.Text,
        HealthNotice.Block.Rule => "---",
        _ => throw new ArgumentOutOfRangeException(nameof(block)),
    };

    // The bundled notice

    [Fact]
    public void testTheNoticeIsBundled()
    {
        var size = MovezResources.ReadBytes(MovezResources.HealthAndSafety).Length;
        Assert.True(size > 5_000, "Missing HEALTH_AND_SAFETY.md in the app bundle");
    }

    [Fact]
    public void testTheBundledNoticeParses()
    {
        var notice = Bundled();
        Assert.Equal("Movez — Health, Safety and Terms of Use", notice.Title);
        Assert.Equal("1.0", notice.Version);
        Assert.Equal("Effective October 19, 2026", notice.Effective);

        var headings = notice.Blocks.OfType<HealthNotice.Block.Heading>().Select(heading => heading.Text).ToList();
        Assert.True(headings.Count == 12, "sections 0 to 11");
        Assert.Equal("0. Movez is unfinished, pre-release software", headings[0]);
        Assert.Equal("11. General", headings[^1]);
    }

    /// <summary>Nothing from the legal review or the README's mock buttons reaches the screen.</summary>
    [Fact]
    public void testNoDraftOrMockTextIsShown()
    {
        foreach (var block in Bundled().Blocks)
        {
            var text = Text(block);
            Assert.DoesNotContain("[REVIEW]", text, StringComparison.Ordinal);
            Assert.DoesNotContain("DRAFT", text, StringComparison.Ordinal);
            Assert.DoesNotContain("[ ", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void testTheReleaseOfClaimsKeepsItsBold()
    {
        var release = Bundled().Blocks.First(block => Text(block).StartsWith("**Release of claims.**", StringComparison.Ordinal));
        var styled = HealthNotice.Styled(Text(release));
        Assert.False(string.Concat(styled.Select(run => run.Text)).Contains("**", StringComparison.Ordinal), "the asterisks became bold, not text");
        var boldRuns = styled.Where(run => run.Bold).ToList();
        Assert.True(boldRuns.Count == 2, "the heading and the negligence clause");
    }

    // The parser

    [Fact]
    public void testWrappedLinesJoinAndEachKindOfBlockParses()
    {
        var notice = HealthNotice.Parse("""
            # Title

            *Notice version 2.1 · Effective today*

            ## 1. First

            A paragraph that
            wraps onto a second line.

            - a bullet that
              also wraps
            - another

            ---

            [ Quit ]    [ I understand and agree ]

            *A closing note.*
            """);
        Assert.Equal("Title", notice.Title);
        Assert.Equal("2.1", notice.Version);
        Assert.Equal(
            [
                new HealthNotice.Block.Heading("1. First"),
                new HealthNotice.Block.Paragraph("A paragraph that wraps onto a second line."),
                new HealthNotice.Block.Bullet("a bullet that also wraps"),
                new HealthNotice.Block.Bullet("another"),
                new HealthNotice.Block.Rule(),
                new HealthNotice.Block.Note("A closing note."),
            ],
            notice.Blocks);
    }

    [Fact]
    public void testANoticeWithoutAVersionIsRefused()
    {
        var error = Assert.Throws<HealthNoticeException>(() => HealthNotice.Parse("# Title\n\nNo version here."));
        Assert.Equal(HealthNoticeError.VersionMissing, error.Error);
    }

    // Acceptance

    [Fact]
    public void testAcceptanceIsNeededUntilThisVersionIsAccepted()
    {
        var notice = Bundled();
        Assert.True(NoticeAcceptance.IsNeeded(acceptedVersion: null, notice));
        Assert.True(NoticeAcceptance.IsNeeded(acceptedVersion: "0.9", notice), "an older version asks again");
        Assert.False(NoticeAcceptance.IsNeeded(acceptedVersion: notice.Version, notice));
    }

    [Fact]
    public void testAMissingNoticeIsFatalAndSaysSo()
    {
        var presenter = new RecordingFatalPresenter();
        var notice = Launch.LoadNotice(presenter, () => throw new HealthNoticeException(HealthNoticeError.ResourceMissing));
        Assert.Null(notice);
        Assert.Equal(HealthNoticeError.ResourceMissing, Assert.IsType<HealthNoticeException>(presenter.Errors[0]).Error);
    }

    [Fact]
    public void testAcceptanceIsStoredAndReadBack()
    {
        var suite = ScratchSettings.Make();
        var date = DateTimeOffset.FromUnixTimeSeconds(1_793_000_000);
        new SettingsStore(suite).AcceptNotice("1.0", date);

        var reread = new SettingsStore(suite);
        Assert.Equal("1.0", reread.AcceptedNoticeVersion);
        Assert.Equal(date, reread.AcceptedNoticeAt);
    }
}
