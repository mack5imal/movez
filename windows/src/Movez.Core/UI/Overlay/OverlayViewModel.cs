using System.ComponentModel;
using Movez.Core.Audio;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Strength;
using Movez.Core.UI.DesignSystem;

namespace Movez.Core.UI.Overlay;

using Routine = Movez.Core.Routine.Routine;

/// <summary>
/// Drives the overlay: one tick a second, block by block, with the rules about what the user may
/// do at each moment.
/// </summary>
/// <remarks>
/// Every block opens with a five-second lead-in, the first included, so the movement can be read
/// before its clock starts. The transition chime plays as a movement appears, at the start of its
/// lead-in; the first one appears with the overlay and needs no chime.
///
/// It owns nothing except the break in front of it. Ending, snoozing and skipping are reported
/// through the callbacks; recording what was done is the coordinator's job.
/// </remarks>
public sealed class OverlayViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// How long one pause may last before the break ends on its own. A pause is for reading a
    /// movement, not for parking the break; after five minutes it has been abandoned.
    /// </summary>
    public const double PauseLimitSeconds = 300;

    private readonly IClock clock;
    private readonly IChimes? chimes;

    /// <summary>The scheduler's own rules, so the overlay and the state machine agree about what counts.</summary>
    private readonly SchedulerConfig config;
    private readonly bool reduceMotion;

    /// <summary>
    /// The mode the break was built in, kept with the session rather than read from the settings,
    /// so a switch while the break is on screen does not change its header.
    /// </summary>
    private readonly BreakMode mode;

    private OverlayState state = new();

    /// <summary>When the current block appeared, which is when its lead-in began.</summary>
    private DateTimeOffset blockStartedAt;
    private bool halfwayChimed;

    /// <summary>When the current pause began, if the break is paused.</summary>
    private DateTimeOffset? pausedAt;

    /// <summary>Every finished pause added together. The break's own time is the wall clock less this.</summary>
    private double pausedTotal;
    private bool pauseExpiredHandled;

    /// <summary>When Next last acted, wall-clock time, for the press guard.</summary>
    private DateTimeOffset? lastNextAt;

    /// <summary>The strip only changes when the block or the side does, not on every tick.</summary>
    private ValueList<StripItem> cachedStrip = new([]);

    public OverlayViewModel(
        Routine routine,
        DateTimeOffset startedAt,
        IClock clock,
        SchedulerConfig? config = null,
        IChimes? chimes = null,
        int snoozesLeft = 2,
        int skipsToday = 0,
        bool reduceMotion = false,
        BreakMode mode = BreakModeExtensions.Fallback,
        int resumingAt = 0,
        int completedBlocks = 0)
    {
        Routine = routine;
        this.mode = mode;
        StartedAt = startedAt;
        this.clock = clock;
        this.config = config ?? new SchedulerConfig();
        this.chimes = chimes;
        SnoozesLeft = snoozesLeft;
        SkipsToday = skipsToday;
        this.reduceMotion = reduceMotion;
        blockStartedAt = startedAt;
        // A break the lid closed on comes back on the block the user was on, with what they had
        // done, and that block starts again with a fresh lead-in. Replaying the plan from the
        // backdated start instead walked through every block whose time had passed, chiming and
        // recording each, and put someone who had pressed Next back onto blocks they had done.
        if ((resumingAt > 0 || completedBlocks > 0) && routine.Blocks.Count > 0)
        {
            BlockIndex = Math.Min(Math.Max(0, resumingAt), routine.Blocks.Count - 1);
            CompletedBlocks = Math.Min(Math.Max(0, completedBlocks), routine.Blocks.Count);
            blockStartedAt = clock.Now;
        }
        Side = Block?.PerSide == true ? BreakSide.Left : BreakSide.None;
        RebuildStrip();
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What the view draws. Swift's <c>@Published private(set) var state</c>.</summary>
    public OverlayState State
    {
        get => state;
        private set
        {
            state = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(State)));
        }
    }

    public Routine Routine { get; }

    public DateTimeOffset StartedAt { get; }

    public int BlockIndex { get; private set; }

    public int CompletedBlocks { get; private set; }

    public BreakSide Side { get; private set; } = BreakSide.None;

    public OverlayPhase Phase { get; private set; } = OverlayPhase.Running;

    public int SnoozesLeft { get; set; }

    public int SkipsToday { get; set; }

    /// <summary>
    /// Callbacks into the app. Set by the window controller; inert for snapshots and unit tests
    /// that only care about the state.
    /// </summary>
    public Action<RoutineBlock, int>? OnBlockCompleted { get; set; }

    public Action? OnSnooze { get; set; }

    public Action? OnSkip { get; set; }

    /// <summary>A pause ran its five minutes and the break did not yet count.</summary>
    public Action? OnPauseExpired { get; set; }

    /// <summary>Blocks completed, blocks planned, and seconds the break ran.</summary>
    public Action<int, int, int>? OnFinished { get; set; }

    // Derived values

    public RoutineBlock? Block => BlockIndex >= 0 && BlockIndex < Routine.Blocks.Count ? Routine.Blocks[BlockIndex] : null;

    public int TotalBlocks => Routine.Blocks.Count;

    public bool IsLastBlock => BlockIndex >= TotalBlocks - 1;

    /// <summary>Animations are the first thing to go when the user has asked the system for less motion.</summary>
    public bool AnimationsEnabled => !reduceMotion;

    /// <summary>
    /// The break's own time. Every countdown on screen reads this one value, so a pause stops them
    /// all at once: while paused it stands still, and afterwards it runs behind the wall clock by
    /// however long the pauses lasted.
    /// </summary>
    private DateTimeOffset Now => (pausedAt ?? clock.Now).Adding(-pausedTotal);

    public bool IsPaused => pausedAt is not null;

    /// <summary>Whole seconds before the current pause ends the break, rounded up.</summary>
    public int PauseRemaining
    {
        get
        {
            if (pausedAt is not { } paused)
            {
                return 0;
            }
            return Math.Max(0, (int)Math.Ceiling(PauseLimitSeconds - clock.Now.Since(paused)));
        }
    }

    /// <summary>When the movement itself starts, after its lead-in.</summary>
    public DateTimeOffset MovementStartsAt => blockStartedAt.Adding(Routine.LeadInSeconds);

    /// <summary>When the block on screen is planned to end.</summary>
    public DateTimeOffset BlockEndsAt => MovementStartsAt.Adding(Block?.Seconds ?? 0);

    public bool IsLeadIn => Now < MovementStartsAt;

    /// <summary>
    /// Whole seconds of lead-in left, rounded up like the panels' count-ins, so it reads 0:05 the
    /// moment the movement appears.
    /// </summary>
    public int LeadInRemaining => Math.Max(0, (int)Math.Ceiling(MovementStartsAt.Since(Now)));

    /// <summary>Seconds of the movement itself that have run; zero throughout the lead-in.</summary>
    public int BlockElapsed => Math.Max(0, (int)Now.Since(MovementStartsAt));

    public int BlockRemaining => Math.Max(0, (Block?.Seconds ?? 0) - BlockElapsed);

    /// <summary>
    /// What is left of the break: the rest of the block on screen, then every block after it as
    /// planned, lead-ins included.
    /// </summary>
    /// <remarks>
    /// It is worked out from the plan rather than from when the break started. Measured from the
    /// start, it drifted from the movement's own countdown by up to a second a block (each block
    /// began on whichever tick noticed the last one end) and pressing Next never moved it at all.
    /// Rounded up the way the disc is, so the two always differ by exactly the blocks still to come.
    /// </remarks>
    public int BreakRemaining
    {
        get
        {
            if (Phase != OverlayPhase.Running || Block is null)
            {
                return 0;
            }
            var current = Math.Ceiling(Math.Max(0, BlockEndsAt.Since(Now)));
            var later = Routine.Blocks.Skip(BlockIndex + 1).Aggregate(0, (total, block) => total + Routine.LeadInSeconds + block.Seconds);
            return (int)current + later;
        }
    }

    /// <summary>
    /// Done replaces Snooze once the break has actually been done: half the blocks, or half the
    /// planned time.
    /// </summary>
    /// <remarks>
    /// It asks the scheduler's own rule rather than restating it. The two used to disagree (the
    /// overlay offered Done at half the routine, the scheduler counted half the configured break)
    /// so on a short routine the user could press Done and be recorded as having skipped.
    /// </remarks>
    public bool DoneAvailable => Scheduler.Scheduler.MeetsCompletionRule(CompletedBlocks, TotalBlocks, ElapsedSeconds, config);

    /// <summary>Whole seconds the break has been running.</summary>
    public int ElapsedSeconds => Math.Max(0, (int)Now.Since(StartedAt));

    /// <summary>
    /// Skip stays inert for the scheduler's skip delay, so nobody dismisses the break by reflex.
    /// The delay is the scheduler's own, so the button never lights up before a tap would count.
    /// </summary>
    public bool SkipEnabled => Now.Since(StartedAt) >= config.SkipDelaySeconds;

    // The tick

    /// <summary>One second of the break. The overlay's whole clock is this method.</summary>
    /// <remarks>
    /// A block that has run out hands over at its planned end, not at the tick that noticed: the
    /// next one is already that much under way. A tick late enough to cover several blocks (the
    /// debug time scale) walks through each of them.
    /// </remarks>
    public void Tick()
    {
        if (Phase != OverlayPhase.Running)
        {
            return;
        }
        // Paused, nothing moves and nothing chimes; the only thing that can happen is the limit.
        if (pausedAt is { } paused)
        {
            if (clock.Now.Since(paused) >= PauseLimitSeconds)
            {
                PauseExpired();
            }
            else
            {
                Refresh();
            }
            return;
        }
        while (Block is not null && Now >= BlockEndsAt)
        {
            Advance(true, BlockEndsAt);
            if (Phase != OverlayPhase.Running)
            {
                return;
            }
        }
        if (Block is not { } block || IsLeadIn)
        {
            Refresh();
            return;
        }

        if (block.PerSide && !halfwayChimed && BlockElapsed >= block.Seconds / 2)
        {
            halfwayChimed = true;
            Side = BreakSide.Right;
            RebuildStrip();
            chimes?.Play(Chime.Transition);
        }
        Refresh();
    }

    // Actions

    /// <summary>
    /// The disc, → and Return all land here, in a lead-in as much as in a movement. There is
    /// deliberately no way back.
    /// </summary>
    /// <remarks>
    /// Paused, it does nothing: the pause is there so the movement can be read, and a stray Return
    /// should not move on from it. A second press within the strength timeline's guard is the same
    /// intention as the first (a double click, Return pressed twice), and is ignored rather than
    /// passing a block the user never saw.
    /// </remarks>
    public void Next()
    {
        if (Phase != OverlayPhase.Running || IsPaused)
        {
            return;
        }
        if (lastNextAt is { } last && clock.Now.Since(last) < StrengthSessionTimeline.PressGuardSeconds)
        {
            return;
        }
        lastNextAt = clock.Now;
        Advance(true, Now);
    }

    public void Snooze()
    {
        if (Phase != OverlayPhase.Running || SnoozesLeft <= 0 || DoneAvailable)
        {
            return;
        }
        OnSnooze?.Invoke();
    }

    public void Skip()
    {
        if (Phase != OverlayPhase.Running || !SkipEnabled)
        {
            return;
        }
        OnSkip?.Invoke();
    }

    public void Done()
    {
        if (Phase != OverlayPhase.Running || !DoneAvailable)
        {
            return;
        }
        Finish();
    }

    /// <summary>The Pause button and Space. Snooze, Skip and Done still work while paused.</summary>
    public void TogglePause()
    {
        if (Phase != OverlayPhase.Running)
        {
            return;
        }
        if (pausedAt is { } paused)
        {
            pausedTotal += clock.Now.Since(paused);
            pausedAt = null;
        }
        else
        {
            pausedAt = clock.Now;
        }
        Refresh();
    }

    /// <summary>
    /// Five minutes paused. A break that already counts ends as done, as Done would have ended it;
    /// any other ends as snoozed, whether or not a snooze is left, because it is coming back rather
    /// than being skipped.
    /// </summary>
    private void PauseExpired()
    {
        if (pauseExpiredHandled)
        {
            return;
        }
        pauseExpiredHandled = true;
        TogglePause();
        if (DoneAvailable)
        {
            Finish();
        }
        else
        {
            OnPauseExpired?.Invoke();
        }
    }

    /// <summary>Swift's <c>choose(side:)</c>.</summary>
    public void Choose(BreakSide side)
    {
        if (Block?.PerSide != true)
        {
            return;
        }
        Side = side;
        RebuildStrip();
        Refresh();
    }

    // Progression

    private void Advance(bool recordCompletion, DateTimeOffset nextStartsAt)
    {
        if (recordCompletion && Block is { } block)
        {
            CompletedBlocks += 1;
            OnBlockCompleted?.Invoke(block, BlockIndex);
        }

        if (IsLastBlock)
        {
            Finish();
            return;
        }

        BlockIndex += 1;
        blockStartedAt = nextStartsAt;
        halfwayChimed = false;
        Side = Block?.PerSide == true ? BreakSide.Left : BreakSide.None;
        RebuildStrip();
        chimes?.Play(Chime.Transition);
        Refresh();
    }

    private void Finish()
    {
        Phase = OverlayPhase.Complete;
        RebuildStrip();
        chimes?.Play(Chime.Completion);
        OnFinished?.Invoke(CompletedBlocks, TotalBlocks, ElapsedSeconds);
        Refresh();
    }

    // State

    /// <summary>Rebuilds the plain value the view draws from.</summary>
    /// <remarks>
    /// A finished break keeps the last state it drew, with every block in the strip ticked off: the
    /// overlay fades out on it, and there is no end screen to change to (DECISIONS 76).
    /// </remarks>
    public void Refresh()
    {
        if (Phase != OverlayPhase.Running)
        {
            State = State with { Strip = cachedStrip };
            return;
        }
        var next = new OverlayState
        {
            Mode = mode.Definition(),
            Strip = cachedStrip,
            SkipsToday = SkipsToday,
            Eyebrow = OverlayState.MovementBreakEyebrow,
            HeaderTrailing = IsPaused
                ? $"PAUSED · ENDS IN {OverlayState.Clock(PauseRemaining)}"
                : $"{OverlayState.Clock(BreakRemaining)} LEFT",
        };
        if (IsLeadIn)
        {
            next.DiscNumerals = OverlayState.UntilStart(LeadInRemaining);
            next.DiscProgress = MovementStartsAt.Since(Now) / Routine.LeadInSeconds;
            next.DiscMode = new TimerDiscMode.LeadIn();
            next.DiscLabel = "GET READY";
        }
        else
        {
            next.DiscNumerals = OverlayState.Clock(BlockRemaining);
            next.DiscProgress = DiscProgress;
            next.DiscMode = Block?.PerSide == true ? new TimerDiscMode.HalfShare(Side.Index()) : new TimerDiscMode.Full();
            next.DiscLabel = Block?.PerSide == true && Side == BreakSide.Left ? "THEN RIGHT" : "NEXT →";
        }
        if (IsPaused)
        {
            next.DiscLabel = "PAUSED";
        }
        next.IsPaused = IsPaused;
        next.MovementName = Block?.Movement.Name ?? "";
        next.Instruction = Block?.Movement.Instructions ?? "";
        next.IsSideBlock = Block?.PerSide == true;
        next.Side = Side;
        next.SnoozeAvailable = SnoozesLeft > 0 && !DoneAvailable;
        next.DoneAvailable = DoneAvailable;
        next.SkipEnabled = SkipEnabled;
        State = next;
    }

    /// <summary>
    /// The fraction of the current block that has run. A per-side block's ring shows only the half
    /// it is in.
    /// </summary>
    private double DiscProgress
    {
        get
        {
            if (Block is not { } block || block.Seconds <= 0)
            {
                return 0;
            }
            var elapsed = (double)BlockElapsed / block.Seconds;
            if (!block.PerSide)
            {
                return Math.Min(1, elapsed);
            }
            var halfElapsed = Side == BreakSide.Left ? elapsed * 2 : (elapsed - 0.5) * 2;
            return Math.Max(0, Math.Min(1, halfElapsed));
        }
    }

    private void RebuildStrip()
    {
        cachedStrip = new ValueList<StripItem>(Routine.Blocks.Select((block, index) =>
        {
            var itemState = Phase == OverlayPhase.Complete
                ? StripItemState.Done
                : (index < BlockIndex ? StripItemState.Done : (index == BlockIndex ? StripItemState.Current : StripItemState.Upcoming));
            return new StripItem(
                index + 1,
                StripName(block),
                itemState,
                itemState == StripItemState.Current && block.PerSide ? Side.Index() : null);
        }));
    }

    /// <summary>The strip abbreviates per-side movements the way the handoff does: "Hip flexor /side".</summary>
    public static string StripName(RoutineBlock block) => StripName(block.Movement.Name, block.PerSide);

    /// <summary>The same abbreviation for any move, so a strength break's strip reads like a movement break's.</summary>
    public static string StripName(string name, bool perSide)
    {
        if (!perSide)
        {
            return name;
        }
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shortName = words.Length > 2 ? string.Join(' ', words.Skip(1).Take(2)) : name;
        if (shortName.Length == 0)
        {
            return " /side";
        }
        // Swift's `prefix(1)` is the first Character, a whole grapheme cluster.
        var first = System.Globalization.StringInfo.GetNextTextElementLength(shortName);
        return $"{shortName[..first].ToUpperInvariant()}{shortName[first..]} /side";
    }
}
