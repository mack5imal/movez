using System.Text.RegularExpressions;
using Movez.Core.History;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Routine;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.UI;

/// <summary>
/// Two things that are easy to promise and easy to let slip: that Movez never talks to the network,
/// and that it never raises its voice.
/// </summary>
/// <remarks>
/// The Mac scans its Swift sources; this scans the Windows app's C# sources, everything under
/// <c>windows/src</c> but the build output.
/// </remarks>
public sealed partial class SecurityAndCopyTests
{
    private static IEnumerable<(string Path, string Text)> Sources() =>
        Directory.EnumerateFiles(Path.Combine(RoutineTestSupport.RepoRoot, "windows", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .Order(StringComparer.Ordinal)
            .Select(path => (path, File.ReadAllText(path)));

    private static string[] Lines(string text) => text.Split('\n');

    // Security

    /// <summary>
    /// Movez has no account, no sync and nothing to send, and nothing stops a desktop app reaching
    /// the network, so this scan of the source is the check. Any of these appearing in app code
    /// would mean that had changed. The Mac's list names its frameworks; these are .NET's and
    /// Windows' ways to the network, to a browser view, or to another process.
    /// </summary>
    [Fact]
    public void testTheAppCodeCannotReachTheNetworkOrRunAProcess()
    {
        var banned = new List<string>
        {
            @"\bHttpClient\b", @"\bWebClient\b", @"\bWebRequest\b", @"System\.Net\.Http", @"System\.Net\.Sockets",
            @"\bTcpClient\b", @"\bUdpClient\b", @"\bSocket\(", @"\bWebView", @"\bWebBrowser\b",
            @"Process\.Start\(", @"\bProcessStartInfo\b", @"new Process\(", @"\bShellExecute", @"\bCreateProcess",
            // A file read fetches a remote URI as happily as a local one.
            @"new Uri\(""https?:",
        };
        var hits = new List<string>();

        foreach (var (path, text) in Sources())
        {
            var lines = Lines(text);
            for (var index = 0; index < lines.Length; index++)
            {
                var code = lines[index].Split("//")[0];
                foreach (var needle in banned.Where(needle => Regex.IsMatch(code, needle)))
                {
                    hits.Add($"{Path.GetFileName(path)}:{index + 1} {needle}");
                }
            }
        }

        Assert.True(hits.Count == 0, string.Join(", ", hits));
    }

    /// <summary>
    /// The app runs without elevation and keeps to its own user's part of the registry: the one
    /// value it writes is the launch-at-login entry under <c>HKCU\...\Run</c>, and everything it
    /// reads is under the current user too. Another hive in app code, or a write anywhere else,
    /// would mean that had changed. The Mac has no registry; this is the port's own check.
    /// </summary>
    [Fact]
    public void testTheRegistryIsOnlyWrittenUnderTheCurrentUser()
    {
        var otherHives = new Regex(@"Registry\.(LocalMachine|Users|ClassesRoot|CurrentConfig|PerformanceData)|RegistryHive\.|HKEY_(LOCAL_MACHINE|USERS|CLASSES_ROOT|CURRENT_CONFIG)");
        var writes = new Regex(@"\.CreateSubKey\(|\.DeleteValue\(|\.DeleteSubKey|RegistryValueKind\.|RegSetValue|RegCreateKey");
        var hits = new List<string>();

        foreach (var (path, text) in Sources())
        {
            var lines = Lines(text);
            for (var index = 0; index < lines.Length; index++)
            {
                var code = lines[index].Split("//")[0];
                if (otherHives.IsMatch(code))
                {
                    hits.Add($"{Path.GetFileName(path)}:{index + 1} names another hive");
                }
                if (writes.IsMatch(code) && Path.GetFileName(path) != "RegistryLaunchAtLogin.cs")
                {
                    hits.Add($"{Path.GetFileName(path)}:{index + 1} writes the registry");
                }
            }
        }

        Assert.True(hits.Count == 0, string.Join(", ", hits));
    }

    /// <summary>
    /// The state and history files record when someone is at their desk. Where the file system has
    /// Unix modes they are written owner-only; on Windows, NTFS already keeps <c>%APPDATA%</c> to its
    /// user (DECISIONS 95), so there is no mode to check there.
    /// </summary>
    [Fact]
    public void testTheStateAndHistoryFilesAreOwnerOnly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        var directory = Path.Combine(Path.GetTempPath(), $"movez.tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var state = new FileSnapshotStore(Path.Combine(directory, "state.json"));
            state.Save(new SchedulerSnapshot(SchedulerHarness.MondayMorning));
            var history = new FileHistoryStore(Path.Combine(directory, "history.json"));
            history.Save(new HistoryData());

            foreach (var path in new[] { state.Path, history.Path })
            {
                Assert.True(
                    File.GetUnixFileMode(path) == (UnixFileMode.UserRead | UnixFileMode.UserWrite),
                    $"{Path.GetFileName(path)} records when someone is at their desk");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // Copy

    /// <summary>One string literal, and where it came from.</summary>
    private sealed record UserString(string File, int Line, string Text)
    {
        public string Location => $"{File}:{Line} {Text}";
    }

    /// <summary>Every string the user can read, with interpolations removed: the literal's actual words.</summary>
    private static List<UserString> UserStrings()
    {
        var found = new List<UserString>();
        foreach (var (path, text) in Sources())
        {
            var lines = Lines(text);
            for (var index = 0; index < lines.Length; index++)
            {
                if (lines[index].Trim().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }
                found.AddRange(Literals(lines[index]).Select(literal => new UserString(Path.GetFileName(path), index + 1, literal)));
            }
        }
        return found;
    }

    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")]
    private static partial Regex Literal();

    /// <summary>A C# interpolation hole, <c>{value}</c> or <c>{value:format}</c>: code, not copy.</summary>
    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Interpolation();

    private static IEnumerable<string> Literals(string line) =>
        Literal().Matches(line).Select(match => Interpolation().Replace(match.Groups[1].Value, ""));

    // The two unfinished-note markers, spelt in halves so this file does not carry them itself.
    private const string UnfinishedTo = "TO" + "DO";
    private const string UnfinishedFix = "FIX" + "ME";

    [Fact]
    public void testNoStringRaisesItsVoice()
    {
        var shouting = UserStrings().Where(candidate => candidate.Text.Contains('!', StringComparison.Ordinal)).ToList();
        Assert.True(shouting.Count == 0, $"Movez is calm: {string.Join(", ", shouting.Select(candidate => candidate.Location))}");
    }

    [Fact]
    public void testNoPlaceholderCopySurvived()
    {
        var banned = new List<string> { "Lorem", UnfinishedTo, UnfinishedFix, "Shoulder rolls", "placeholder", "coming soon" };
        var hits = UserStrings()
            .Where(candidate => banned.Any(word => candidate.Text.Contains(word, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        Assert.True(hits.Count == 0, string.Join(", ", hits.Select(candidate => candidate.Location)));
    }

    [Fact]
    public void testNoSourceFileCarriesAnUnfinishedNote()
    {
        var hits = new List<string>();
        foreach (var (path, text) in Sources())
        {
            var lines = Lines(text);
            for (var index = 0; index < lines.Length; index++)
            {
                if (lines[index].Contains(UnfinishedTo, StringComparison.Ordinal) || lines[index].Contains(UnfinishedFix, StringComparison.Ordinal))
                {
                    hits.Add($"{Path.GetFileName(path)}:{index + 1}");
                }
            }
        }
        Assert.True(hits.Count == 0, string.Join(", ", hits));
    }

    /// <summary>Sentence case, not Title Case. Proper nouns and sentence starts are the only capitals.</summary>
    [Fact]
    public void testUserCopyIsSentenceCase()
    {
        var properNouns = new HashSet<string>(StringComparer.Ordinal)
        {
            "Focus", "Application", "Support", "Manrope", "Calf", "Ankle", "Foot", "Shin",
            "L-spine", "Core", "Wrist", "Forearm", "Next", "Known", "Diff", "Movez",
            "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun", "Beginner", "Moderate", "Advanced",
            "Band", "Kettlebell", "Roller", "Ball", "Debug", "Rest", "Idle", "Sleep", "Wake",
            "Lock", "Unlock", "Mic", "Capture", "Fullscreen", "Fire", "Simulate", "Cancel",
            "Apply", "Done", "Skip", "Snooze", "Start", "Resume", "Extend", "Quit", "Settings",
            "Away", "Sitting", "Paused", "Off", "Movement", "Breaks", "Count", "Working", "Equipment",
            "Excluded", "Wait", "Sounds", "Launch", "Search", "Add", "Browse", "Edit", "Time",
            "Signals", "Scheduler", "Preset", "Difficulty", "Micro", "Hip", "Hips", "One", "Two",
            "Three", "Four", "Five", "Six", "Arm", "Half", "Standing", "Wall", "Box", "March", "Stand",
            "I'm", "Strength",
            // Windows names its AppData folder where the Mac names Application Support, and the
            // decoders repeat Swift's DecodingError text, whose type names (Int, String) are names.
            "AppData", "Int", "String",
        };
        var violations = new List<string>();
        var separators = new[] { '.', '?', '·', '—', '\n' };

        foreach (var candidate in UserStrings())
        {
            if (!candidate.Text.Any(char.IsLower))
            {
                continue;
            }
            foreach (var sentence in candidate.Text.Split(separators))
            {
                var words = sentence.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(word => word.Trim(word.Where(character => !char.IsLetter(character)).Distinct().ToArray()))
                    .Where(word => word.Length >= 3)
                    .ToList();
                if (words.Count < 2)
                {
                    continue;
                }
                var capitalised = words.Skip(1).Where(word =>
                    char.IsUpper(word[0])
                    // An all-caps word is an acronym (PNG, CIR), not Title Case.
                    && word.Any(char.IsLower)
                    && !properNouns.Contains(word)).ToList();
                if (capitalised.Count > 0)
                {
                    violations.Add(candidate.Location);
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(" | ", violations));
    }
}
