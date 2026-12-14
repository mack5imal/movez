using Movez.Core.History;
using Movez.Core.Library;
using Movez.Core.Modes;
using Movez.Core.Routine;
using Movez.Core.Scheduler;
using Movez.Core.Settings;

namespace Movez.Core.App;

/// <summary>
/// Turning scheduler effects into app state: attaching breaks, recording history, and shaping what
/// the menu bar shows. The port of <c>AppCoordinator+Effects.swift</c>.
/// </summary>
public sealed partial class AppCoordinator
{
    public void Apply(SchedulerEffect effect)
    {
        if (ApplySurface(effect))
        {
            return;
        }
        ApplySideEffect(effect);
    }

    /// <summary>The effects that put a break surface on screen or take it away.</summary>
    private bool ApplySurface(SchedulerEffect effect)
    {
        switch (effect)
        {
            case SchedulerEffect.ShowHeadsUp showHeadsUp:
                HeadsUpInfo = showHeadsUp.Info;
                break;
            case SchedulerEffect.HideHeadsUp:
                DismissHeadsUp();
                break;
            case SchedulerEffect.StartFullBreak startFullBreak:
                BeginBreak(startFullBreak.Plan);
                break;
            case SchedulerEffect.EndFullBreak endFullBreak:
                FinishBreak(endFullBreak.Outcome);
                break;
            case SchedulerEffect.ShowMicroCountIn:
                BeginMicro();
                break;
            case SchedulerEffect.HideMicro:
                EndMicro();
                break;
            default:
                return false;
        }
        return true;
    }

    /// <summary>Toasts, persistence and polling.</summary>
    private void ApplySideEffect(SchedulerEffect effect)
    {
        switch (effect)
        {
            case SchedulerEffect.RecordAbsence recordAbsence:
                RecordAbsence(recordAbsence.Record);
                break;
            case SchedulerEffect.ShowToast showToast:
                ToastInfo = showToast.Info;
                break;
            case SchedulerEffect.HideToast:
                ReverseAbsenceRecord();
                ToastInfo = null;
                break;
            case SchedulerEffect.RecordHeadsUpOutcome recordHeadsUpOutcome:
                RecordHeadsUpOutcome(recordHeadsUpOutcome.Outcome);
                break;
            case SchedulerEffect.RecordMicroDone recordMicroDone:
                RecordMicro(recordMicroDone.Seconds);
                break;
            case SchedulerEffect.Persist:
                PersistSnapshot();
                break;
            case SchedulerEffect.PollingChanged pollingChanged:
                Aggregator?.SetPolling(pollingChanged.Enabled);
                break;
            default:
                break;
        }
    }

    /// <summary>Writes the snapshot, stamped with the moment it was written.</summary>
    /// <remarks>
    /// The stamp is applied here rather than inside the scheduler so that <c>Scheduler</c> stays a
    /// pure function of (snapshot, event, now) and no in-memory snapshot ever carries one.
    /// </remarks>
    public void PersistSnapshot()
    {
        var snapshot = Scheduler.Snapshot;
        snapshot.SavedAt = Clock.Now;
        // Stamped even when the write fails, so a broken disk is retried at the heartbeat's pace
        // rather than on every tick.
        LastPersistAt = Clock.Now;
        try
        {
            SnapshotStore?.Save(snapshot);
        }
        catch (Exception error) when (error is PersistenceException or IOException or UnauthorizedAccessException)
        {
            MovezLog.StoreError($"state could not be saved: {error.Message}");
        }
    }

    // Breaks

    /// <summary>Fills in what only the coordinator knows before an effect reaches anything.</summary>
    /// <remarks>
    /// A heads-up is the moment the next break is fixed: it is planned here, in the mode in use now,
    /// and the full break that follows serves it however the mode changes in between (S13).
    /// </remarks>
    public SchedulerEffect AttachingBreak(SchedulerEffect effect)
    {
        if (effect is not SchedulerEffect.ShowHeadsUp showHeadsUp)
        {
            return effect;
        }
        var planned = NextBreak(Clock.Now);
        HeadsUpBreak = new AnnouncedBreak(planned, Settings.Mode);
        var info = showHeadsUp.Info with
        {
            BreakKind = planned.Kind,
            BreakMinutes = Math.Max(1, (int)Math.Round(planned.PlannedSeconds / 60.0, MidpointRounding.AwayFromZero)),
        };
        return new SchedulerEffect.ShowHeadsUp(info);
    }

    /// <summary>
    /// The heads-up is gone. Into its full break, its planned break stays for
    /// <see cref="BeginBreak"/>; otherwise it is put aside for the snooze or skip that follows in
    /// the same batch, and the next heads-up plans afresh.
    /// </summary>
    private void DismissHeadsUp()
    {
        HeadsUpInfo = null;
        if (Scheduler.State is SchedulerState.FullBreak)
        {
            return;
        }
        DismissedHeadsUpBreak = HeadsUpBreak ?? DismissedHeadsUpBreak;
        HeadsUpBreak = null;
    }

    private void BeginBreak(BreakPlan plan)
    {
        // A break the lid closed on picks up where it left off, with the movements it had, and
        // without being counted twice among the day's breaks. Only a start the scheduler marks as a
        // resume serves it: a fresh break also clears the scheduler's interruption, and serving the
        // kept session then would run a stale break instead of the announced one.
        var kept = InterruptedSession;
        InterruptedSession = null;
        if (plan.Resumed && kept is not null)
        {
            HeadsUpBreak = null;
            CurrentBreak = new BreakSession(kept.Planned, kept.Mode, plan.StartedAt)
            {
                BlockIndex = kept.BlockIndex,
                CompletedBlocks = kept.CompletedBlocks,
                Deferred = plan.Deferred,
            };
            return;
        }

        // A resume with nothing kept is a break the app was relaunched under: the session died with
        // the process. The break served instead is new, so it starts now; backdated, its opening
        // blocks read as already run and were recorded as done.
        var startedAt = plan.Resumed ? Clock.Now : plan.StartedAt;
        var announced = HeadsUpBreak ?? new AnnouncedBreak(NextBreak(startedAt), Settings.Mode);
        HeadsUpBreak = null;
        RememberBreak(announced.Planned, startedAt);
        CachedPreview = null;
        CurrentBreak = new BreakSession(announced.Planned, announced.Mode, startedAt) { Deferred = plan.Deferred };
    }

    private void FinishBreak(BreakOutcome outcome)
    {
        try
        {
            // A break the lid closed on and the scheduler later settled has no session on screen:
            // the one it ends is the session kept when it was interrupted.
            var settling = CurrentBreak is null && outcome is not BreakOutcome.Interrupted;
            if ((CurrentBreak ?? (settling ? InterruptedSession : null)) is not { } current)
            {
                return;
            }
            if (settling)
            {
                InterruptedSession = null;
            }
            var kind = current.Planned.Kind;

            switch (outcome)
            {
                case BreakOutcome.Completed completed:
                    // The scheduler judges an interruption by time alone and reports no blocks, so
                    // the session's own count is the one written down.
                    History.Record(
                        new BreakRecord(
                            Clock.Now,
                            BreakRecord.MovementBreakName,
                            BreakResult.Done,
                            Math.Max(completed.CompletedBlocks, current.CompletedBlocks),
                            completed.TotalBlocks > 0 ? completed.TotalBlocks : current.TotalBlocks,
                            kind),
                        Scheduler.Snapshot.LongestBoutSeconds);
                    break;
                case BreakOutcome.Skipped skipped:
                    // The scheduler does not track blocks, so the coordinator supplies the real count.
                    History.Record(new BreakRecord(
                        Clock.Now,
                        BreakRecord.MovementBreakName,
                        BreakResult.Skipped,
                        Math.Max(skipped.CompletedBlocks, current.CompletedBlocks),
                        current.TotalBlocks,
                        kind));
                    RecordRunningBout();
                    break;
                case BreakOutcome.Snoozed:
                    History.Record(new BreakRecord(
                        Clock.Now,
                        BreakRecord.MovementBreakName,
                        BreakResult.Snoozed,
                        current.CompletedBlocks,
                        current.TotalBlocks,
                        kind));
                    RecordRunningBout();
                    break;
                case BreakOutcome.Interrupted:
                    // Sleep or a locked screen: nothing is recorded until the machine comes back and
                    // the scheduler decides what the interruption meant. The session is kept so the
                    // break that resumes is this one.
                    InterruptedSession = current;
                    break;
                default:
                    break;
            }
        }
        finally
        {
            CurrentBreak = null;
        }
    }

    /// <summary>
    /// How long the user has been sitting in the bout that is still going, or null when no bout is
    /// running (a break on screen, away, paused or off hours).
    /// </summary>
    public int? RunningBoutSeconds(DateTimeOffset now) => Scheduler.State switch
    {
        SchedulerState.Sitting or SchedulerState.Suppressed or SchedulerState.PendingFull or SchedulerState.HeadsUp
            or SchedulerState.Snoozed or SchedulerState.MicroCountIn or SchedulerState.MicroRunning =>
            Math.Max(0, (int)(now - Scheduler.Snapshot.BoutStartedAt).TotalSeconds),
        _ => null,
    };

    /// <summary>
    /// A skip or a snooze leaves the bout running, and the scheduler measures a bout only when it
    /// ends, so the bout so far is written down here. Without it a day of skips recorded a longest
    /// bout of nothing (APP-5).
    /// </summary>
    private void RecordRunningBout()
    {
        if (RunningBoutSeconds(Clock.Now) is { } running)
        {
            History.RecordLongestBout(running, Clock.Now);
        }
    }

    /// <summary>Writes down a break that was turned away at the heads-up, which never became a session.</summary>
    /// <remarks>
    /// The block count and kind are the break the heads-up announced, so the record reads the same
    /// as one written for a break the user actually saw, and a snoozed or skipped strength break is
    /// one the planner knows did not happen. Nothing was done, so no blocks are claimed.
    /// </remarks>
    private void RecordHeadsUpOutcome(HeadsUpOutcome outcome)
    {
        var planned = (HeadsUpBreak ?? DismissedHeadsUpBreak)?.Planned ?? PreviewNextBreak(Clock.Now);
        HeadsUpBreak = null;
        DismissedHeadsUpBreak = null;
        History.Record(new BreakRecord(
            Clock.Now,
            BreakRecord.MovementBreakName,
            outcome == HeadsUpOutcome.Snoozed ? BreakResult.Snoozed : BreakResult.Skipped,
            0,
            planned.Parts.Count,
            planned.Kind));
        RecordRunningBout();
    }

    /// <summary>
    /// Writes one finished part of a break, a strength set as much as a movement block, so the
    /// planner, recency and the difficulty-3 unlock all read it.
    /// </summary>
    public void RecordPartCompletion(BreakPart part, Guid? breakId) =>
        History.Record(new MovementCompletion(part.MovementId, Clock.Now, part.Seconds, breakId));

    // Micro-breaks

    /// <summary>Built in the mode in use now, and kept as it is until it ends whatever the mode does.</summary>
    private void BeginMicro()
    {
        var next = new HashSet<string>(PreviewNextBreak(Clock.Now).MovementIds, StringComparer.Ordinal);
        CurrentMicro = ActiveModeBuilder.MicroBreak(this, Clock.Now, next);
        CurrentMicroMode = Settings.Mode;
    }

    private void EndMicro()
    {
        if (CurrentMicro is { } micro)
        {
            LastMicroIds = new HashSet<string>(micro.MovementIds, StringComparer.Ordinal);
        }
        CurrentMicro = null;
        CurrentMicroMode = null;
    }

    /// <summary>
    /// Writes the micro-break's movements, on the scheduler's word that it ran (§4.11's half rule).
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="EndMicro"/> because the panel comes down for a snooze, a skip, a
    /// closed lid and an idle stretch as well as for a minute of movement, and only the scheduler
    /// knows which of those just happened. <c>RecordMicroDone</c> arrives ahead of <c>HideMicro</c>,
    /// so <see cref="CurrentMicro"/> is still here to be read. Only the movements the user got
    /// halfway through are written: a two-movement micro-break skipped in its first half did one
    /// of them, not both.
    /// </remarks>
    private void RecordMicro(int ranSeconds)
    {
        if (CurrentMicro is not { } micro)
        {
            return;
        }
        foreach (var part in micro.PartsRun(ranSeconds))
        {
            RecordPartCompletion(part, null);
        }
    }

    // Absences

    /// <summary>
    /// Writes down that an absence reset or paused the countdowns. It goes in the same list as the
    /// breaks, so the record says what happened, but it moves none of the day's numbers. It is the
    /// same record in every mode: an absence is not a break of any kind (S23).
    /// </summary>
    private void RecordAbsence(AbsenceRecord record) =>
        History.Record(
            new BreakRecord(
                Clock.Now,
                $"Away {record.AwaySeconds / 60} min",
                AbsenceResult(record.Behaviour),
                0,
                0),
            Scheduler.Snapshot.LongestBoutSeconds);

    /// <summary>"I was sitting" takes the absence back out of the record as well as out of the scheduler.</summary>
    private void ReverseAbsenceRecord()
    {
        if (ToastInfo is not { } toast)
        {
            return;
        }
        History.RemoveLastBreakRecord(AbsenceResult(toast.Behaviour));
    }

    /// <summary>Swift's <c>BreakResult(_ behaviour:)</c>: the record an absence of each kind leaves.</summary>
    private static BreakResult AbsenceResult(AwayBehaviour behaviour) =>
        behaviour == AwayBehaviour.Reset ? BreakResult.AwayReset : BreakResult.AwayPaused;

    // Break selection

    /// <summary>
    /// The break this full break will run, built by the mode in use now. Deterministic in the day
    /// and the break index, and cached against everything it reads, so what the menu advertises is
    /// what the overlay serves.
    /// </summary>
    public PlannedBreak NextBreak(DateTimeOffset now)
    {
        var key = PreviewKey(now);
        if (CachedPreview is { } cached && cached.Key == key)
        {
            return cached.Planned;
        }
        var planned = PlannedBreakFor(Settings.Mode.RawValue(), now);
        CachedPreview = (key, planned);
        return planned;
    }

    /// <summary>
    /// The coordinator's one build path: a full break from the builder <paramref name="modeId"/>
    /// names, uncached. Swift's <c>plannedBreak(modeId:at:)</c>; renamed because C# will not let a
    /// method share the name of the <see cref="PlannedBreak"/> type it returns.
    /// </summary>
    public PlannedBreak PlannedBreakFor(string modeId, DateTimeOffset now)
    {
        RollDayIfNeeded(now);
        return ModeBuilders.Builder(modeId).FullBreak(this, now);
    }

    /// <summary>
    /// The break on screen, a slept-through break waiting to resume, the break a heads-up announced,
    /// or else the next one to build: whichever the scheduler's next full break serves.
    /// </summary>
    public PlannedBreak PreviewNextBreak(DateTimeOffset now) =>
        CurrentBreak?.Planned ?? InterruptedSession?.Planned ?? HeadsUpBreak?.Planned ?? NextBreak(now);

    /// <summary>Everything the built break depends on. When any of it moves, the preview is rebuilt.</summary>
    public string PreviewKey(DateTimeOffset now)
    {
        var index = BreakIndexToday(now);
        var config = Settings.SchedulerConfig;
        List<string> parts =
        [
            Scheduler.Snapshot.DayKey,
            Invariant(index),
            // The breaks put on screen this run count as served today, so one more of them changes
            // what the next break may draw even before its record is written.
            Invariant(BreaksToday.Count),
            Invariant(History.Data.Completions.Count),
            config.StableHash.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Invariant(Settings.ExcludedMovementIds.Count),
            Settings.Focus.RawValue(),
            Invariant(Settings.DifficultyCap),
            string.Join("+", Settings.Equipment.Select(item => item.RawValue()).OrderBy(raw => raw, StringComparer.Ordinal)),
            string.Join("+", Settings.UnavailableRequirements.Select(item => item.RawValue()).OrderBy(raw => raw, StringComparer.Ordinal)),
            Settings.Mode.RawValue(),
        ];
        parts.AddRange(ActiveModeBuilder.PreviewKeyParts(this, now));
        return string.Join("|", parts);
    }

    public RoutineContext RoutineContext(DateTimeOffset now, int breakIndex)
    {
        RollDayIfNeeded(now);
        return new RoutineContext
        {
            UsedMovementIdsToday = MovementIdsUsedToday(now),
            UsedStrRegionsLastBreak = BreaksToday.Count > 0 && BreaksToday[^1].Routine is { } last
                ? last.StrengthRegions
                : new HashSet<Region>(),
            Equipment = Settings.Equipment,
            Unavailable = Settings.UnavailableRequirements,
            Excluded = Settings.ExcludedMovementIds,
            Focus = Settings.Focus,
            DifficultyCap = Settings.DifficultyCap,
            UnlockedDiff3 = History.UnlockedDiff3(Library),
            Recency = History.RecencyScores(now),
            Seed = SplitMix64.Seed(Scheduler.Snapshot.DayKey, breakIndex),
        };
    }

    /// <summary>
    /// Everything served today, in any kind of break and from either library: what history has
    /// recorded, and the breaks already put on screen, which are remembered even when they were
    /// skipped.
    /// </summary>
    public IReadOnlySet<string> IdsServedToday(DateTimeOffset now)
    {
        RollDayIfNeeded(now);
        var served = new HashSet<string>(History.UsedMovementIds(now), StringComparer.Ordinal);
        foreach (var planned in BreaksToday)
        {
            served.UnionWith(planned.MovementIds);
        }
        return served;
    }

    /// <summary>
    /// The movement-library ids a Movement build must leave alone today: everything served, plus
    /// the counterpart of any strength move served today that is the same exercise (S8). With no
    /// strength move served, that is exactly what was served.
    /// </summary>
    public IReadOnlySet<string> MovementIdsUsedToday(DateTimeOffset now)
    {
        var served = IdsServedToday(now);
        return WithStrengthCounterparts(served);
    }

    /// <summary>
    /// The last micro-break's ids as a Movement micro-break must leave them alone: a strength
    /// micro-break just before a switch counts by its <c>same</c> overlaps and their families, as
    /// everything served today does (S8). After a Movement micro-break it is exactly its ids.
    /// </summary>
    public IReadOnlySet<string> LastMicroMovementIds() => WithStrengthCounterparts(LastMicroIds);

    private IReadOnlySet<string> WithStrengthCounterparts(IReadOnlySet<string> ids)
    {
        if (StrengthLibrary is not { } strengthLibrary || CrossModeUsage is not { } crossModeUsage)
        {
            return ids;
        }
        var strength = ids.Where(id => strengthLibrary.Movement(id) is not null).ToList();
        if (strength.Count == 0)
        {
            return ids;
        }
        var widened = new HashSet<string>(ids, StringComparer.Ordinal);
        widened.UnionWith(crossModeUsage.UsedToday([], strength).MovementIds);
        return widened;
    }

    /// <summary>Which of the day's seeds the next full break is built from.</summary>
    /// <remarks>
    /// The breaks recorded today, absences aside. Every full break that reached the heads-up is
    /// recorded however it ended, so the index moves on with each one. It is read from history
    /// rather than counted in memory, so a relaunch carries on from the same index: counted in
    /// memory it went back to 0, and a break skipped before any block was done, which leaves no
    /// completion behind, was built again exactly as the user had just turned it down
    /// (DECISIONS 78).
    /// </remarks>
    public int BreakIndexToday(DateTimeOffset now)
    {
        RollDayIfNeeded(now);
        return History.Breaks(now).Count(record => !record.Outcome.IsAbsence());
    }

    public void RememberBreak(PlannedBreak planned, DateTimeOffset now)
    {
        RollDayIfNeeded(now);
        BreaksToday.Add(planned);
    }

    public void RollDayIfNeeded(DateTimeOffset now)
    {
        var key = DayKey.Key(now, Settings.SchedulerConfig.Calendar.TimeZone);
        if (key == RoutinesDayKey)
        {
            return;
        }
        RoutinesDayKey = key;
        BreaksToday.Clear();
    }

    // Menu state

    public MenuState MakeMenuState(DateTimeOffset now)
    {
        var state = new MenuState();
        switch (Scheduler.State)
        {
            case SchedulerState.Paused paused:
                state.Mode = MenuMode.Paused;
                state.PausedUntil = paused.Until;
                break;
            case SchedulerState.Away away:
                state.Mode = MenuMode.Away;
                state.AwaySeconds = Math.Max(0, (int)(now - away.Since).TotalSeconds);
                break;
            case SchedulerState.PostBreakGrace { ResumeTo: GraceResume.ReturnFromAbsence absence }:
                // The absence is over and is being judged; the number stops where it stopped rather
                // than climbing through the quiet minute.
                state.Mode = MenuMode.Away;
                state.AwaySeconds = Math.Max(0, (int)(absence.ReturnedAt - absence.Since).TotalSeconds);
                break;
            case SchedulerState.OffHours:
                state.Mode = MenuMode.OffHours;
                break;
            case SchedulerState.FullBreak or SchedulerState.HeadsUp or SchedulerState.MicroCountIn or SchedulerState.MicroRunning:
                state.Mode = MenuMode.Breaking;
                break;
            default:
                state.Mode = MenuMode.Sitting;
                break;
        }

        state.SecondsUntilBreak = Scheduler.Snapshot.SecondsUntilFullBreak(now);
        state.NextBreakAt = Scheduler.Snapshot.NextFullDueAt;
        state.BreakMode = Settings.Mode;
        state.DayProgress = DayProgress;
        return state;
    }

    /// <summary>"1 h 12 m" / "32 m": the phrasing the menu uses.</summary>
    public static string Duration(int seconds)
    {
        var minutes = Math.Max(0, seconds) / 60;
        if (minutes < 60)
        {
            return $"{Invariant(minutes)} m";
        }
        return $"{Invariant(minutes / 60)} h {Invariant(minutes % 60)} m";
    }

    private static string Invariant(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
