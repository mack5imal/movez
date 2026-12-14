namespace Movez.Core.Scheduler;

/// <summary>The state entries and the user actions. Kept apart from the tick loop so both stay readable.</summary>
public sealed partial class Scheduler
{
    // MARK: - State entries

    internal List<SchedulerEffect> EnterPendingFull(DateTimeOffset now)
    {
        TransitionTo(new SchedulerState.PendingFull(now), reason: "full break due", at: now);
        return [Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> EnterHeadsUp(DateTimeOffset now, string reason)
    {
        var deferral = snapshot.DeferredFullDueAt;
        if (deferral is { } deferredAt && Seconds(now, deferredAt) > config.DeferredBadgeSeconds)
        {
            // A break that has been waiting for half an hour has earned less patience.
            snapshot.SnoozeAllowanceThisBreak = config.DeferredSnoozeAllowance;
        }
        TransitionTo(new SchedulerState.HeadsUp(now, deferral), reason: reason, at: now);
        var info = HeadsUpInfoAt(now, deferral);
        return [new SchedulerEffect.ShowHeadsUp(info), new SchedulerEffect.Chime(Chime.HeadsUp), Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> EnterFullBreak(DateTimeOffset now, bool deferred, string reason)
    {
        snapshot.DeferredFullDueAt = null;
        snapshot.DeferredReason = null;
        snapshot.InterruptedBreak = null;
        ClearAwayMarkers();
        TransitionTo(new SchedulerState.FullBreak(now), reason: reason, at: now);
        var plan = new BreakPlan(now, config.BreakSeconds, Deferred: deferred);
        return [HideHeadsUp, new SchedulerEffect.StartFullBreak(plan), Persist, MenuRefresh];
    }

    internal HeadsUpInfo HeadsUpInfoAt(DateTimeOffset now, DateTimeOffset? deferredSince)
    {
        var sittingSince = snapshot.BoutStartedAt;
        int? deferredFor = deferredSince is { } since ? Math.Max(0, (int)Seconds(now, since)) : null;
        var longWait = (deferredFor ?? 0) > config.DeferredBadgeSeconds;
        return new HeadsUpInfo
        {
            DueAt = snapshot.NextFullDueAt ?? now,
            StartsAt = now.AddSeconds(config.HeadsUpSeconds),
            SittingSince = sittingSince,
            SittingSeconds = Math.Max(0, (int)Seconds(now, sittingSince)),
            SnoozesLeft = SnoozesLeft,
            MaxSnoozes = snapshot.SnoozeAllowanceThisBreak ?? config.MaxSnoozesPerBreak,
            SkipsToday = snapshot.SkipsToday,
            Deferred = deferredSince is not null,
            DeferredSince = deferredSince,
            DeferredForSeconds = deferredFor,
            DeferredReason = snapshot.DeferredReason,
            ShowDeferredBadge = longWait,
        };
    }

    // MARK: - Break actions

    internal List<SchedulerEffect> TakeBreakNow(DateTimeOffset now)
    {
        List<SchedulerEffect> prelude;
        switch (snapshot.State)
        {
            case SchedulerState.Sitting or SchedulerState.PendingFull or SchedulerState.HeadsUp or SchedulerState.Snoozed
                or SchedulerState.Away or SchedulerState.Suppressed or SchedulerState.PostBreakGrace:
                prelude = [];
                break;
            case SchedulerState.Paused:
                // Taking a break by hand ends the pause rather than sitting behind it.
                prelude = EndPauseBookkeeping(now);
                break;
            case SchedulerState.OffHours:
                prelude = BeginAdHocSession(now);
                break;
            case SchedulerState.MicroCountIn or SchedulerState.MicroRunning:
                // The full break the user asked for replaces the micro-break, which is taken down
                // (and recorded, if it ran long enough) the way any other interruption takes it down.
                prelude = DismissSurfaces(now);
                break;
            default:
                return [];
        }
        return [.. prelude, .. EnterFullBreak(now, deferred: false, reason: "take a break now")];
    }

    internal List<SchedulerEffect> StartBreakNow(DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.HeadsUp headsUp)
        {
            return [];
        }
        return EnterFullBreak(now, deferred: headsUp.DeferredSince is not null, reason: "start now");
    }

    internal List<SchedulerEffect> MakeDue(int seconds, DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.Sitting)
        {
            return [];
        }
        snapshot.NextFullDueAt = now.AddSeconds(seconds);
        if (snapshot.NextMicroDueAt is { } micro && snapshot.NextFullDueAt is { } full
            && Seconds(full, micro) < config.MicroMinGapBeforeFullSeconds)
        {
            snapshot.NextMicroDueAt = null;
        }
        return [Persist, MenuRefresh];
    }

    /// <summary>
    /// A snooze is a deferral, never a skip: it costs one of the two allowances and comes back
    /// through the heads-up rather than straight to the overlay.
    /// </summary>
    /// <remarks>
    /// A break left paused past its limit is snoozed <paramref name="beyondAllowance"/>: it is coming
    /// back, not being skipped, and running out of snoozes does not change that.
    /// </remarks>
    internal List<SchedulerEffect> Snooze(DateTimeOffset now, bool beyondAllowance = false)
    {
        if (SnoozesLeft <= 0 && !beyondAllowance)
        {
            return [];
        }
        List<SchedulerEffect> dismissal;
        switch (snapshot.State)
        {
            case SchedulerState.HeadsUp when !beyondAllowance:
                dismissal = [HideHeadsUp, new SchedulerEffect.RecordHeadsUpOutcome(HeadsUpOutcome.Snoozed)];
                break;
            case SchedulerState.FullBreak:
                dismissal = [new SchedulerEffect.EndFullBreak(new BreakOutcome.Snoozed())];
                break;
            default:
                return [];
        }

        snapshot.SnoozesUsedThisBreak += 1;
        snapshot.SnoozedToday += 1;
        var until = now.AddSeconds(config.SnoozeSeconds);
        TransitionTo(new SchedulerState.Snoozed(until), reason: Text($"snoozed {config.SnoozeSeconds / 60} min"), at: now);
        return [.. dismissal, Persist, MenuRefresh];
    }

    /// <summary>
    /// Skipping starts a fresh interval from now but leaves the sitting bout running — the body has
    /// still been in the chair the whole time.
    /// </summary>
    internal List<SchedulerEffect> Skip(DateTimeOffset now)
    {
        List<SchedulerEffect> dismissal;
        switch (snapshot.State)
        {
            case SchedulerState.HeadsUp headsUp:
                if (Seconds(now, headsUp.StartedAt) < config.SkipDelaySeconds)
                {
                    return [];
                }
                dismissal = [HideHeadsUp, new SchedulerEffect.RecordHeadsUpOutcome(HeadsUpOutcome.Skipped)];
                break;
            case SchedulerState.FullBreak fullBreak:
                if (Seconds(now, fullBreak.StartedAt) < config.SkipDelaySeconds)
                {
                    return [];
                }
                dismissal = [new SchedulerEffect.EndFullBreak(new BreakOutcome.Skipped(0))];
                break;
            default:
                return [];
        }

        snapshot.SkipsToday += 1;
        RescheduleAfterSkip(now);
        TransitionTo(new SchedulerState.Sitting(), reason: "skipped", at: now);
        return [.. dismissal, Persist, MenuRefresh];
    }

    /// <summary>A break that ends counts as done by the completion rule; one that ends short of it is a skip.</summary>
    internal List<SchedulerEffect> FinishBreak(int completed, int total, int elapsed, DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.FullBreak fullBreak)
        {
            return [];
        }
        var counts = MeetsCompletionRule(completed, total, elapsed, config);

        if (counts)
        {
            snapshot.DoneToday += 1;
            snapshot.LastCompletedBreakAt = now;
            RecordBout(fullBreak.StartedAt);
            StartFreshInterval(now);
            TransitionTo(new SchedulerState.Sitting(), reason: "break completed", at: now);
            var outcome = new BreakOutcome.Completed(completed, total, elapsed);
            return [new SchedulerEffect.Chime(Chime.Completion), new SchedulerEffect.EndFullBreak(outcome), Persist, MenuRefresh];
        }

        snapshot.SkipsToday += 1;
        RescheduleAfterSkip(now);
        TransitionTo(new SchedulerState.Sitting(), reason: "break ended below the completion threshold", at: now);
        return [new SchedulerEffect.EndFullBreak(new BreakOutcome.Skipped(completed)), Persist, MenuRefresh];
    }

    internal void RescheduleAfterSkip(DateTimeOffset now)
    {
        snapshot.NextFullDueAt = now.AddSeconds(config.SitSeconds);
        snapshot.NextMicroDueAt = MicroDue(now);
        snapshot.SnoozesUsedThisBreak = 0;
        snapshot.SnoozeAllowanceThisBreak = null;
        snapshot.MicroAnchorAt = null;
        snapshot.MicroSnoozeUsed = false;
        snapshot.DeferredFullDueAt = null;
    }

    // MARK: - Micro-break actions

    internal List<SchedulerEffect> EnterMicroCountIn(DateTimeOffset now)
    {
        snapshot.MicroAnchorAt ??= now;
        snapshot.NextMicroDueAt = null;
        TransitionTo(new SchedulerState.MicroCountIn(now), reason: "micro-break due", at: now);
        var info = new MicroInfo(now.AddSeconds(config.MicroCountInSeconds), config.MicroCountInSeconds, config.MicroSeconds);
        return [new SchedulerEffect.ShowMicroCountIn(info), new SchedulerEffect.Chime(Chime.MicroCountIn), Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> EnterMicroRunning(DateTimeOffset now)
    {
        TransitionTo(new SchedulerState.MicroRunning(now), reason: "micro-break started", at: now);
        return [new SchedulerEffect.ShowMicroRunning(), Persist];
    }

    internal List<SchedulerEffect> StartMicroNow(DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.MicroCountIn)
        {
            return [];
        }
        return EnterMicroRunning(now);
    }

    /// <summary>
    /// The micro-break ran its course. One that got as far as running ends on the completion chime a
    /// full break ends on; skips and snoozes go through their own paths and stay quiet.
    /// </summary>
    internal List<SchedulerEffect> EndMicro(DateTimeOffset now)
    {
        bool ranToTheEnd;
        switch (snapshot.State)
        {
            case SchedulerState.MicroCountIn:
                ranToTheEnd = false;
                break;
            case SchedulerState.MicroRunning:
                ranToTheEnd = true;
                break;
            default:
                return [];
        }
        var record = MicroRecord(now);
        CloseMicroCycle(now, reason: "micro-break finished");
        List<SchedulerEffect> chime = ranToTheEnd ? [new SchedulerEffect.Chime(Chime.Completion)] : [];
        return [.. record, .. chime, HideMicro, Persist, MenuRefresh];
    }

    /// <summary>
    /// How long the movement itself has been on screen. A count-in is not the micro-break: nothing
    /// has been asked of the user yet.
    /// </summary>
    internal int MicroRanSeconds(DateTimeOffset now)
    {
        if (snapshot.State is not SchedulerState.MicroRunning running)
        {
            return 0;
        }
        return Math.Max(0, (int)Seconds(now, running.StartedAt));
    }

    /// <summary>A micro-break is written to history at half its length, the rule the full break already uses (research §4.11).</summary>
    /// <remarks>
    /// It has to be a rule rather than "the panel went away", because the panel goes away for a
    /// snooze, a skip, a closed lid and an idle stretch alike. Recording all four wrote movements
    /// nobody did into history, where they then weighed themselves down for three days (23e).
    /// </remarks>
    internal List<SchedulerEffect> MicroRecord(DateTimeOffset now)
    {
        var ran = MicroRanSeconds(now);
        if (ran * 2 < config.MicroSeconds)
        {
            return [];
        }
        return [new SchedulerEffect.RecordMicroDone(ran)];
    }

    /// <summary>One snooze puts the micro-break back in five minutes; a second is a skip.</summary>
    internal List<SchedulerEffect> SnoozeMicro(DateTimeOffset now)
    {
        if (snapshot.State is not (SchedulerState.MicroCountIn or SchedulerState.MicroRunning))
        {
            return [];
        }
        if (snapshot.MicroSnoozeUsed)
        {
            return SkipMicro(now);
        }

        var record = MicroRecord(now);
        snapshot.MicroSnoozeUsed = true;
        snapshot.NextMicroDueAt = now.AddSeconds(config.SnoozeSeconds);
        TransitionTo(new SchedulerState.Sitting(), reason: "micro-break snoozed", at: now);
        return [.. record, HideMicro, Persist, MenuRefresh];
    }

    internal List<SchedulerEffect> SkipMicro(DateTimeOffset now)
    {
        if (snapshot.State is not (SchedulerState.MicroCountIn or SchedulerState.MicroRunning))
        {
            return [];
        }
        var record = MicroRecord(now);
        CloseMicroCycle(now, reason: "micro-break skipped");
        return [.. record, HideMicro, Persist, MenuRefresh];
    }

    /// <summary>
    /// Ends the micro cycle and re-anchors the next one to the cycle's original start, so a snooze
    /// never pushes the whole cadence later. An anchor so old that its next micro-break is already
    /// due is planned from now instead: a micro-break is never due in the past.
    /// </summary>
    private void CloseMicroCycle(DateTimeOffset now, string reason)
    {
        var anchor = snapshot.MicroAnchorAt ?? now;
        snapshot.MicroAnchorAt = null;
        snapshot.MicroSnoozeUsed = false;
        snapshot.MicroEmphasisIndex += 1;
        var next = MicroDue(anchor);
        snapshot.NextMicroDueAt = next is not { } due || due > now ? next : MicroDue(now);
        TransitionTo(new SchedulerState.Sitting(), reason: reason, at: now);
    }
}
