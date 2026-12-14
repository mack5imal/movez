using Movez.Core.Library;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.UI.DesignSystem;
using Movez.Core.UI.Overlay;
using Movez.Core.UI.Panels;

namespace Movez.Core.Debug.Fixtures;

/// <summary>
/// The frozen data every snapshot renders from: the break the design handoff shows, so a snapshot
/// can be held next to <c>screenshots/2a-full-break-overlay.png</c> and compared. The handoff's
/// routine name is gone: routines no longer have one.
/// </summary>
/// <remarks>
/// The port of <c>SnapshotFixtures.swift</c>, <c>StrengthSnapshotFixtures.swift</c> and
/// <c>StrengthPanelFixtures.swift</c>, one static member per Swift fixture. Each must build exactly
/// the state the Mac's does: <c>ScreenStateReplayTests</c> compares them with
/// <c>screen-states.json</c>. The menu, settings and notice fixtures are ported with their view
/// models.
/// </remarks>
public static partial class SnapshotFixtures
{
    public const string Eyebrow = OverlayState.MovementBreakEyebrow;

    public const string MovementName = "March in place";

    public const string MovementInstruction =
        "Lift each knee to hip height, swinging the opposite arm. Land softly through the whole "
        + "foot. Keep a pace you could hold a conversation at.";

    public const string SideMovementName = "Standing hip flexor stretch";

    public const string SideInstruction =
        "Right foot forward into a half-lunge, back knee soft. Tuck the tailbone and squeeze the "
        + "back glute until the front of the left hip opens.";

    /// <summary>
    /// Circulation first, then balance, flexibility and strength in whatever order the break drew,
    /// then the closer.
    /// </summary>
    public static readonly IReadOnlyList<string> StripNames =
        ["March in place", "Single-leg stand", "Hip flexor /side", "Wall sit", "Box breathing"];

    public static ValueList<StripItem> Strip(int currentIndex, int? sideIndex = null) =>
        new(StripNames.Select((name, index) =>
        {
            var state = index < currentIndex
                ? StripItemState.Done
                : (index == currentIndex ? StripItemState.Current : StripItemState.Upcoming);
            return new StripItem(index + 1, name, state, state == StripItemState.Current ? sideIndex : null);
        }));

    public const string BreakRemaining = "4:12 LEFT";
    public const string BlockNumerals = "0:42";
    public const int SkipsToday = 1;

    // The overlay states the snapshots render, built by hand so the PNGs can be held next to
    // `screenshots/2a-full-break-overlay.png` and compared line for line.

    public static OverlayState OverlayRunning() => new()
    {
        Eyebrow = Eyebrow,
        HeaderTrailing = BreakRemaining,
        DiscNumerals = BlockNumerals,
        DiscLabel = "NEXT →",
        DiscProgress = 0.3,
        MovementName = MovementName,
        Instruction = MovementInstruction,
        Strip = Strip(0),
        SnoozeAvailable = true,
        SkipEnabled = true,
        SkipsToday = SkipsToday,
    };

    /// <summary>
    /// Paused a few seconds into a movement: the countdowns stand still and the header says how long
    /// the pause may last.
    /// </summary>
    public static OverlayState OverlayPaused() => OverlayRunning() with
    {
        HeaderTrailing = "PAUSED · ENDS IN 4:48",
        DiscLabel = "PAUSED",
        IsPaused = true,
    };

    /// <summary>The first movement's lead-in: on screen to read, its minute not yet started.</summary>
    public static OverlayState OverlayLeadIn() => OverlayRunning() with
    {
        HeaderTrailing = "5:22 LEFT",
        DiscNumerals = OverlayState.UntilStart(3),
        DiscLabel = "GET READY",
        DiscProgress = 0.6,
        DiscMode = new TimerDiscMode.LeadIn(),
        SkipEnabled = true,
    };

    public static OverlayState OverlaySide() => OverlayRunning() with
    {
        HeaderTrailing = "3:20 LEFT",
        DiscNumerals = "0:19",
        DiscLabel = "THEN RIGHT",
        DiscProgress = 0.62,
        DiscMode = new TimerDiscMode.HalfShare(0),
        MovementName = SideMovementName,
        Instruction = SideInstruction,
        IsSideBlock = true,
        Side = BreakSide.Left,
        Strip = Strip(2, 0),
    };

    /// <summary>
    /// Among the longest names in the library, under one of its longest instructions: the
    /// combination that used to cut the name off with an ellipsis instead of shrinking it.
    /// </summary>
    public static readonly IReadOnlyList<string> LongStripNames =
    [
        "Reverse lunge with overhead reach",
        "Half-kneeling hip flexor stretch",
        "Single-leg stand with arm reaches",
        "Towel or cushion single-leg stand",
    ];

    public static OverlayState OverlayLongName() => OverlayRunning() with
    {
        MovementName = LongStripNames[0],
        Instruction =
            "Step one foot back into a lunge, lowering the rear knee toward the floor while the front "
            + "knee stays over the ankle. At the bottom, reach both arms straight overhead and squeeze "
            + "the rear glute. Drive through the front heel to return. Alternate sides.",
        Strip = new ValueList<StripItem>(LongStripNames.Select((name, index) =>
            new StripItem(index + 1, name, index == 0 ? StripItemState.Current : StripItemState.Upcoming))),
    };

    // The panel states the snapshots render.
    //
    // Copy note: the design handoff's micro-break panels say "Shoulder rolls", which is placeholder
    // copy; there is no such movement in `movement-library-v4.json`. The fixture uses the real
    // shoulder micro-break the builder would actually serve, CIR-06 "Arm circles". Since the mode
    // badge the eyebrow reads "MOVEMENT MICRO-BREAK" on every state, as `design/HANDOFF.md`
    // §micro-panel draws it.

    /// <summary>A fixed instant, so every panel PNG is byte-identical between runs: 2026-01-01 00:00 UTC.</summary>
    public static readonly DateTimeOffset PanelInstant = DateTimeOffset.FromUnixTimeSeconds(1_767_225_600);

    public const double DeferredSittingSeconds = 5_700;
    public const double MicroCountInRemaining = 21;

    // Seconds into the running micro-break each micro snapshot is taken at: the first movement's
    // lead-in at −0:03, the first movement with 0:14 left, the second movement's lead-in at −0:03,
    // the second movement with 0:18 left, and a per-side movement on its right side with 0:22 left.
    public const double MicroFirstLeadInElapsed = 2;
    public const double MicroFirstElapsed = 21;
    public const double MicroLeadInElapsed = 37;
    public const double MicroSecondElapsed = 52;
    public const double MicroSideElapsed = 43;

    /// <summary>Sixty percent of the toast's time left, which is where the handoff draws its hairline.</summary>
    public const double ToastRemaining = 9;

    public static PanelViewModel HeadsUp(bool deferred = false)
    {
        var clock = new ManualClock(PanelInstant);
        var model = new PanelViewModel(PanelPhase.HeadsUp, clock, clock.Now, 60)
        {
            BlockCount = 5,
            BreakMinutes = 5,
            SkipsToday = SkipsToday,
            // The deferred variant has spent its one snooze, so the button is gone rather than dead.
            SnoozesLeft = deferred ? 0 : 2,
        };
        if (deferred)
        {
            model.Deferred = new PanelViewModel.DeferredInfo(DeferredSittingSeconds, SuppressionReason.Microphone);
        }
        return model;
    }

    public static PanelViewModel MicroCountIn()
    {
        var clock = new ManualClock(PanelInstant);
        return new PanelViewModel(PanelPhase.MicroCountIn, clock, clock.Now.AddSeconds(MicroCountInRemaining - 30), 30)
        {
            Micro = new MicroPanelBreak(MicroBreak()),
        };
    }

    public static PanelViewModel MicroRunning(double? elapsed = null, MicroPanelBreak? micro = null)
    {
        var seconds = elapsed ?? MicroFirstElapsed;
        var shown = micro ?? new MicroPanelBreak(MicroBreak());
        var clock = new ManualClock(PanelInstant);
        return new PanelViewModel(PanelPhase.MicroRunning, clock, clock.Now.AddSeconds(-seconds), shown.TotalSeconds)
        {
            Micro = shown,
        };
    }

    public static PanelViewModel AwayToast()
    {
        var clock = new ManualClock(PanelInstant);
        return new PanelViewModel(
            PanelPhase.Toast,
            clock,
            clock.Now.AddSeconds(ToastRemaining - ToastInfo.DefaultSecondsOnScreen),
            ToastInfo.DefaultSecondsOnScreen)
        {
            Toast = new ToastInfo(AwayBehaviour.Reset, 7 * 60, ToastNextBreak, ToastReversal.WasSitting),
        };
    }

    /// <summary>14:02 on the fixture's day, the time the handoff's toast shows, in the machine's zone.</summary>
    public static DateTimeOffset ToastNextBreak => MenuDate(1, 1, 14, 2);

    /// <summary>Two one-sided halves: Arm circles, then Distance gaze.</summary>
    public static MicroBreak MicroBreak() => new(
        Guid.NewGuid(),
        new ValueList<RoutineBlock>([new RoutineBlock(ArmCircles, 30), new RoutineBlock(LibraryMovement("EYE-01"), 30)]));

    /// <summary>One per-side movement for the whole minute.</summary>
    public static MicroBreak MicroSideBreak() => new(
        Guid.NewGuid(),
        new ValueList<RoutineBlock>([new RoutineBlock(LibraryMovement("HWF-01"), 60)]));

    private static readonly Lazy<MovementLibrary?> BundledLibrary = new(() =>
    {
        try
        {
            return LibraryLoader.LoadBundled();
        }
        catch (LibraryException)
        {
            return null;
        }
    });

    /// <summary>
    /// A movement from the bundled library, falling back to Arm circles for a snapshot run whose
    /// library cannot be read.
    /// </summary>
    public static Movement LibraryMovement(string id) => BundledLibrary.Value?.Movement(id) ?? ArmCircles;

    /// <summary>
    /// CIR-06 from the bundled library. The literal is the fallback for a snapshot run whose library
    /// cannot be read, so a missing resource produces a wrong-looking PNG rather than a crash in the
    /// middle of a snapshot run.
    /// </summary>
    public static Movement ArmCircles => BundledLibrary.Value?.Movement("CIR-06") ?? new Movement
    {
        Id = "CIR-06",
        Name = "Arm circles",
        Bucket = Bucket.Cir,
        BucketName = "Blood flow & circulation",
        Regions = new ValueList<Region>([Region.Shoulder]),
        Dose = "30 s each way",
        PerSide = false,
        Difficulty = 1,
        Settings = new ValueList<MovementSetting>([MovementSetting.Stand]),
        Requires = new ValueList<Requirement>([]),
        Family = null,
        EquipmentOptional = new ValueList<Equipment>([]),
        MicroEligible = true,
        Counteracts = "shoulder stiffness, upper-body circulation",
        Instructions =
            "Arms straight out to the sides, make small circles forward and gradually enlarge "
            + "them until they're as big as your shoulders allow. Reverse direction and repeat. "
            + "Keep the ribs down and the neck relaxed.",
    };

    /// <summary>
    /// A wall-clock time in 2026 in the machine's current zone, as Swift's <c>Calendar.current</c>
    /// builds it from components.
    /// </summary>
    public static DateTimeOffset MenuDate(int month, int day, int hour, int minute = 0)
    {
        var zone = SchedulerCalendar.AutoupdatingCurrent.TimeZone;
        var wall = new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
    }
}
