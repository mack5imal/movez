# Decisions

Where Movez departs from, or resolves an ambiguity in, the product brief, the scheduler research
and the design handoff. Each entry says what was decided and why, so a future change can be made
knowingly rather than by accident.

Sources of truth, in order: `product-brief-v1.md`, `scheduler-research-v1.md`,
`movement-library-v4.json`, `design_handoff_movez_ui/`.

## Build and shape

1. **Xcode project generated from `project.yml` via XcodeGen.** The generated `movez.xcodeproj`
   is committed so the repo opens in Xcode without the tool installed, but `project.yml` is the
   source of truth. Swift language mode 5 with strict concurrency at `targeted`; everything that
   touches state or UI is `@MainActor`.
2. **The library JSON is loaded from the repository root as a bundle resource.** There is no
   second copy to keep in sync, and no movement is hard-coded anywhere in the app.
3. **The app is an `LSUIElement` agent and is unsandboxed.** It reads the frontmost window's
   bounds, the running process list and the microphone's *is-running* property, none of which the
   sandbox permits. It makes no network calls and writes only to its own Application Support
   directory.

## The break

4. *Superseded by 76: there is no end screen and no streak.* **The end-of-break streak chip stays.** A streak is consecutive completed full breaks today;
   a skip resets it, a snooze does not, and a credited absence of five minutes or more counts as
   completed.
5. **The overlay has Next and no Back.** → and Return advance; Escape deliberately does nothing,
   because snoozing should be easier than skipping and neither should happen by reflex.
6. **The sequence strip has as many columns as the routine has blocks** (three to five), not a
   fixed four. Every routine now has five (28).
7. **Other displays show the dim and a small label**, not a second copy of the card.
8. **A deferred break is never shortened.** It waits, at full length. What it loses is patience:
   a break that has waited more than half an hour gets one snooze instead of two.
8a. **A routine is named for what it actually works.** The rotation slot biases selection but
   does not force it, so naming by slot put "Upper back opener · t-spine and chest" over leg
   swings and squats. The name comes from the slot whose regions the stretch and
   strength-or-balance blocks work for the most seconds, ties going to the planned slot. The
   rotation itself and the chaining rules are unchanged, and the last break of a working day
   keeps its time-of-day name. *Superseded by 33: routines have no names.*

## The micro-break

9. **The thirty-second count-in stays**, with Start now · Snooze 5 min · Skip, then a sixty-second
   countdown with Snooze 5 min · Skip. The countdown is now sixty or sixty-five seconds (30).
10. **One snooze total.** A second snooze request is a skip — the intent is the same and the
    pretence helps nobody.
11. **The handoff's "Shoulder rolls" is placeholder copy.** There is no such movement in the
    library; the fixtures use CIR-06 "Arm circles", which produces the same eyebrow the handoff
    draws, and the substitution is recorded in `SnapshotFixtures`.

## Settings

12. **Equipment chips follow the data, not the handoff.** Band · Kettlebell or dumbbell · Roller ·
    Ball, mapping to `band`, `kettlebell_or_dumbbell`, `foam_roller`, `ball`. The handoff drew
    Kettlebell and Dumbbell as separate chips; the library has one key for both.
13. **The custom preset is a stepper**, 15–120 minutes in fives. The micro-break toggle is hidden
    below 40 minutes, because a bout that short is already under the threshold a micro-break
    exists to break up.
14. **Working hours are one window a day** with a per-day switch, and cannot cross midnight. The
    summary collapses consecutive days that share a window.
15. **The settings sheets are drawn inside the window**, not as system sheets, so every pixel is
    in the app's palette and each one can be rendered offscreen for review.

## The menu bar

16. **"Start a session now" off hours means an ad-hoc session**: a fresh sitting interval, ending
    at "End session", midnight, or a four-hour gap. During one, "End session" replaces "Pause for".
17. **"Take a break now" stays available while paused**, in text-3 rather than removed; clicking
    it ends the pause and starts the break.
18. **The pause glyph rides in the menu-bar text, not in the icon.** The handoff's menu bar reads
    "◌ ‖ 42m"; drawing the glyph in both places stutters.
19. **The dropdown expands rows inline.** A window-style `MenuBarExtra` has no submenus.

## Scheduling

20. **Defer, never reset.** A break that comes due during a call, a screen share or a fullscreen
    app waits; the countdown keeps running underneath it.
20a. **Midnight rolls the counters, not the countdown.** A sitting bout that crosses the day
    boundary keeps its start time, its due time and its state; only the day-scoped counters, the
    routine seed and the streak key start over. Fifteen minutes from a break at 23:45 is fifteen
    minutes from a break at 00:01, and the alternative — handing back a fresh fifty-five minutes —
    is the one thing a break reminder must never do. This matters most to anyone working across
    midnight, for whom the old behaviour cost a break every night.
20b. **Time Movez was not running is moved past, not judged.** The state file records when it was
    written, so a relaunch knows whether it was gone for two minutes or two days. A gap shorter
    than the sitting interval shifts the whole bout forward by its length; a gap at least that
    long is standby (23c) and the interval starts again. It is never credited as a break: a
    running app can tell from the idle clock whether the user was at the keyboard, and an app that
    was not running cannot.
20c. **The streak and "Today" stay on the calendar day, and reset at midnight mid-session.**
    `HistoryStore` buckets every break by its own calendar day and the streak counts consecutive
    completed breaks within one of them, so someone working 22:00–04:00 sees `Today: 0 · streak 0`
    at 00:01 having just done three breaks. Considered and declined, not deferred: the scheduling
    underneath is correct — 20a keeps the countdown intact across the boundary — and this is the
    display disagreeing with it, not the app misbehaving. Aligning it would mean changing the
    on-disk history format, the streak calculation and every surface that reads them, which is a
    great deal of machinery for a number that is only ever glanced at.
19a. **The menu says when the user is away.** The dropdown had four modes and none of them was
    "nobody is here", so an absence kept counting the old interval down, reached zero and stayed
    there — a menu claiming a break was overdue to someone who had been gone an hour, and a "0m"
    in the menu bar to match. It now reads "Away 68 min · Your countdown is on hold", with an em
    dash beside an empty ring. Deliberately not "paused": a pause is something the user asks for
    and the menu can name an end for. The quiet minute after a wake (23b) reads the same way, with
    the number frozen at the length of the absence being judged, because that minute is exactly
    when someone is most likely to open the menu.
21. **Nothing is polled while paused or off hours.** The signal monitors stop outright rather than
    sampling into a void; a thirty-second wake-check notices when the pause runs out.
22. **A break counts as done at half the movements or half the time** (research §4.11).
23. *(Superseded by 43.)* **Idle is credited in two tiers**: three to five minutes hands the countdown back with the
    time it had left; five minutes up to a whole sitting interval is a full break. Both are
    reversible while the away toast is up, because Movez cannot tell a walk to the kitchen from a
    long read on paper. Longer than that is standby (23c), and is not credited at all.
23a. **The away toast stays fifteen seconds, chimes, and can be dismissed.** The research (§4.2)
    and the handoff say six seconds. In use the toast nearly always appears the moment a display
    wakes, and six seconds had gone before a hand reached the trackpad. Fifteen seconds is also
    how long "I was sitting" stays valid. A Dismiss link closes the toast and keeps the credit,
    and a single soft A5 note announces it, under the Sounds setting like the other chimes.
23b. **An absence ends only on evidence that the user is back.** The monitors report the input
    age every two seconds whether or not anyone is there, so only an input age lower than the last
    one seen counts as a return. And macOS sends several notifications for one wake, each
    measuring its gap from a poll that has already run, so an absence is measured from when it
    began, and a later, smaller report never shrinks it. Treating every poll as a return credited
    a break every two seconds of every absence — 78,000 records in four days — and letting a later
    notification overwrite the gap put a break prompt in front of someone who had been gone twenty
    hours.
23c. **An absence as long as the sitting interval is standby.** Not a break — a break is
    something the user takes at their desk, and being away from the desk for an hour is not it.
    Standby starts the countdown again from the moment they come back, silently: no toast, no
    chime, nothing written to history, and the day's counters left alone. Crediting these
    absences made the day's "done" figure meaningless: in eight days of real use the record held
    56 credited absences against 5 routines actually done. The threshold follows the preset, so
    it is 55 minutes on 55/5 and 25 on 25/5, and the same rule judges a gap when the app was not
    running (20b). What standby does not do is end the day: only midnight does that (20a), and a
    working day opening while Movez was away, which is what a gap crossing working hours means.
23d. **The menu shows snoozed and skipped, not done.** "Done" counted credited absences beside
    routines, which made it the one number in the menu that could climb on a day with no movement
    in it at all. It stays in the record, where the streak and the history read it. A break turned
    away at the heads-up is now written down too: `hideHeadsUp` is also sent by sleep, idle and a
    pause, so the coordinator could not tell a snooze from a dismissal and the day's snoozes and
    skips were the overlay's alone.
23e. **Movements are drawn at random, weighted, and a three-day memory weighs down what was
    served recently.** Selection used to draw a shortlist and then take whichever movement was
    closest to an ideal length, with ties going to the lowest id. In a library where nearly
    everything runs 45–60 s that meant "the longest one, every time": one circulation movement
    opened 53% of routines, 39 of 124 eligible movements ever appeared in a month, and the closer
    was one of three movements 80% of the time. Length is now only a constraint, held afterwards
    by the repair and trim steps that already enforce the 270–330 s window. A movement served
    yesterday is worth a third of its weight, and is back to full weight on the fourth day. Over a
    simulated month the same two-breaks-a-day pattern now reaches 100 movements, with no movement
    in more than 11% of routines. *The repair and trim steps are gone too: every block is a minute
    (29). The three-day memory stays.*
23f. **The region rotation carries on across days, and there is no wake-up routine.** The
    rotation index was the day's break count, so a user who takes two breaks a day saw the first
    two slots — hips, then upper back — and no others, for ever. It is now a cursor over the
    routines actually done, counted from the completions already in history. The wake-up shape
    went with it: it applied to the first break of every calendar day, which for anyone working
    odd hours is not the start of anything, and it spent half of its blocks on circulation. The
    wind-down shape stays, but only when the working day genuinely closes — always-on working
    hours report an end at midnight, which used to give anyone working late a wind-down routine
    every night. *Superseded by 28: the rotation and the wind-down are both gone.*
23g. **The post-lunch rule is gone, and micro-breaks draw from more buckets.** A return from
    twenty minutes away between 11:00 and 14:00 used to mark the next micro-break as post-lunch,
    however many hours later it came, and that micro-break was a single minute drawn from four
    movements. Every micro-break also contained a circulation movement, so twelve movements
    carried all of them, and the balance and strength movements marked micro-eligible were never
    served at all. Each emphasis now leads with its own buckets and follows with a wider set.
    *Superseded by 30: there is no emphasis, and no bucket is drawn first.*
23h. **The microphone means a call only after a minute, and a micro-break on screen is left
    alone.** `kAudioDevicePropertyDeviceIsRunningSomewhere` cannot say which process is listening,
    and a dictation tool holds the mic for a few seconds at a time. Every one of those bursts used
    to defer breaks for the burst plus the two-minute grace: twenty of them in an hour of real use,
    and one landed 28 seconds into a micro-break's count-in, took it off screen, and re-anchored the
    next one inside the quiet zone before the full break — where research §4.10 says to drop it. So
    the user lost the micro-break altogether and the next signal any surface gave them was the full
    break half an hour later. The mic is now held to sixty seconds of continuous use before it
    counts (`SustainedSignal`, in the aggregator, so the scheduler still sees a plain reading), and
    suppression no longer takes down a micro-break that is already up, exactly as it already left a
    running full break alone. A screen share and a fullscreen app still suppress on the first
    reading: they are steady states that mean what they say. Naming the process that holds the mic
    (macOS 14.2 can) would be more precise and is the next step if a minute proves too blunt.
23i. **A micro-break is written to history only if it ran for half its length.** The coordinator
    used to record its movements whenever the panel came down, and the panel comes down for a
    snooze, a skip, a closed lid and an idle stretch as well as for a minute of movement — so a
    micro-break nobody did was recorded as done, and under 23e those movements then weighed
    themselves down for three days. The scheduler, which is the only thing that knows what just
    happened, now says so with `recordMicroDone`, on the same half rule the full break uses
    (research §4.11). A count-in that never reached the movement records nothing at all.
23j. **The micro-break's count-in chimes.** It is the quietest of the five notes, and it is there
    because the panel takes no focus and opens on whichever display the pointer is on: in silence
    its thirty seconds ran out unnoticed, which reads to the user as a micro-break that fired
    without a count-in, or as one that never fired at all.
24. **Settings apply live.** The scheduler re-plans from the bout that is already running, so
    changing a preset never costs the user the time they have already sat. *Refined by 72: the
    countdown moves by the change, not from the bout start.*

## Known compromises

25. **Screen-capture detection is a heuristic.** macOS exposes no public API for "my screen is
    being recorded", so Movez watches for the tools people actually use, conservatively: a false
    positive quietly postpones a break, which is better than interrupting a live share. Tools that
    idle in the menu bar all day (Loom, CleanShot X, Kap) are listed but disabled.
26. **Focus is read through a Focus Filter, not the system.** There is no supported way to read
    the current Focus, so Movez ships a `SetFocusFilterIntent` the user adds to their own Focus.
27. **Launch at login needs a permanent home, not a signed build.** `SMAppService` records the
    bundle's path, so an app registered out of `build/DerivedData` stops launching the moment
    `make clean` removes it — install it to `/Applications` before turning the toggle on.
    Registration itself needs no Developer ID: measured on macOS 15.6, an ad-hoc signature with no
    team identifier registers, with and without the `get-task-allow` a Debug build carries, and
    the login item survives a rebuild that changes the code hash. The refusal is still shown under
    the toggle rather than letting it spring back silently, for the systems where macOS says no.

## The October 2026 rules

Several weeks of real history showed the rules above interacting in ways nobody chose: strength was
26% of the library and 4% of what full breaks served, eye and breathing movements were 7% of the
library and about 20% of what was served, "four blocks by default" came out as five 75% of the
time, and "Hip reset" was the name about twice as often as a fair share. The entries below replace
those rules with a much smaller set. The working list, the reasoning and the simulation behind them
are in `docs/rule-changes-2026-10.md` and `scripts/simulate_selection.py`.

28. **Every full break has the same shape: circulation, then balance, flexibility and strength in
    a random order, then a closer.** This departs from the library's chaining rules (one each of
    FLX, CIR and STR plus one of BAL/HWF/EYE/BRE, a region rotation, time-of-day shapes) and from
    the brief's "STR or BAL, balance served daily". Sharing one slot between strength and balance,
    with balance claiming it first every day, is what kept strength to 4%; now each takes a fifth
    of every break. Circulation stays first as the warm-up after sitting. The region rotation and
    the wind-down shape are gone: the rotation only weighted the draw, about half of routines
    ended up working its slot, and keeping it in a simulation moved each region's share by about
    two points. The closer is one draw over every hand, eye and breathing movement together, so
    each is as likely as any other rather than each bucket taking a third whatever its size.
29. **Every movement runs a minute, thirty seconds a side, after a five-second lead-in.** Length
    is no longer a selection rule. The library's `block_seconds` runs from 20 to 90 s, and fitting
    it into five minutes took a repair pass that swapped short movements for longer ones and so
    quietly drew against the eye and hand movements. Each movement, the first included, now
    appears on a hollow disc counting down from −0:05 so it can be read before its minute starts;
    Next still goes to the next movement. A break is 5:25, and `breakSeconds` follows it, so the
    half-time rule (22) is now 162 s. The transition chime still plays as a movement appears.
30. *(Lengths amended by 39.)* **A micro-break is drawn straight from the micro-eligible pool, and runs its own length.** A
    per-side movement fills the minute alone, thirty seconds a side; otherwise two one-sided
    movements run thirty seconds each, with a five-second lead-in before the second, for 65 s. No
    bucket is drawn first and there is no emphasis rotation: giving the eight eye and breathing
    movements the odds of sixteen stretches is what made them the most-served movements in the
    app. The panel shows each movement in turn — it used to show only the first, for the whole
    minute, while history recorded both — and ends the micro-break itself, as the overlay ends a
    full break. The scheduler's `microSeconds` is 65, the longest a micro-break runs: its backstop,
    and what the half rule (23i) measures. Only the movements the user got halfway through are
    written to history.
31. **A micro-break chimes at its transitions and closes on the completion chime.** The transition
    chime plays as the second movement appears and at a per-side movement's halfway point, as in
    a full break. A micro-break that runs to its end closes on the chime a full break ends on;
    skipping, snoozing and a count-in that never started stay quiet.
32. **Nothing is served twice in a day, in either kind of break.** The library lets walk lap
    (CIR-01), distance gaze (EYE-01) and diaphragmatic breathing (BRE-01) recur freely; they were
    among the most-served movements because of it, and at any realistic number of breaks a day the
    pools never run short without them. Micro-breaks used to avoid only the last micro-break and
    the next full break, so a movement from the morning's break could come back in the afternoon.
33. **Routines have no names.** They are drawn at random, so a name could only describe whichever
    region the draw landed on. The heads-up reads "Movement break in a minute", the overlay's
    eyebrow "MOVEMENT BREAK", the completion screen "Break done" (*removed by 76*), and history
    records "Movement break" (the field keeps its name so older history still decodes). The menu no longer has a
    line under the countdown.
34. **Focus is a body region, not a kind of movement.** "More balance" is gone: balance is in every
    break. "More hands and eyes" stays, as the wrist/forearm and eye regions. A stored
    `moreBalance` reads as no focus.

## October 2026 changes

35. **The app version is set once and the build number counts itself.** `MARKETING_VERSION` in
    `project.yml` feeds `Info.plist`, and `make version V=x.y.z` is the one way to change it. A
    build phase stamps `CFBundleVersion` with the commit count before signing, so every commit has a
    higher build number without anyone remembering to bump it. Versions stay below 1.0 — a minor
    bump for a release with features, a patch bump for one with only fixes — and this build is
    0.5.0: in daily use and roughly whole for its first scope. The library carries its own version
    (41), and the Settings footer reads all three from what is installed.
36. **The break screen always shows the instructions.** "I know this one" collapsed a movement's
    instruction for good, and nobody needs it: the instruction is the reason the break has a
    screen. The per-movement memory of collapsed instructions went with it — removing only the link
    would have hidden those instructions permanently — and the stored field stays in the history
    file, unread, so the file still decodes.
37. **The break's time left is worked out from the plan.** It used to be the wall clock since the
    break began, while each movement started on whichever one-second tick noticed the last one
    end, so the two counters drifted apart by up to a second a movement and the break could run
    out with the movement still on four seconds. Now each movement starts at the previous one's
    planned end, and the header is the current movement's remainder plus the planned movements
    after it, rounded the same way. Pressing Next takes the skipped time off the header.
38. **A full break can be paused so a movement can be read.** Pause, or Space, stops both
    countdowns and every chime; the disc says PAUSED and the header says how long the pause may
    last, and nothing covers the movement or its instruction. Snooze, Skip and Done still work and
    Next does not, so a stray Return cannot move on from a movement being read. Five minutes in one
    pause ends the break — as done if it already counts, otherwise as snoozed even with no snoozes
    left, because a break left paused is coming back, not being skipped. Paused time does not count
    toward the completion rule (22). A lid closed during a pause still ends the break as an
    interrupted one (20), judged by the wall clock; that is not worth the scheduler knowing about
    pauses it otherwise never sees. The micro-break panel has no pause.
39. **A micro-break's first movement gets a lead-in too.** The count-in names the movement but
    never showed its instructions, and the movement started the moment the count-in ended. Every
    movement in a micro-break now opens with the five-second lead-in a full break has, with the
    transition chime as it appears, so a micro-break runs 65 s with one movement and 70 s with two.
    `microSeconds` is 70, amending 30.
40. **Rings fill as a movement runs and drain as a start approaches, everywhere.** The full break's
    ring always filled; the micro-break panel's drained, which looked like it was running
    backwards next to it. A movement's ring now fills in both, per side for a per-side movement,
    and only count-ins and lead-ins drain.
41. **The library says what a movement cannot be done without, and settings say what the user
    lacks.** Movement library 4.1 adds `requires` — floor, wall, stairs — to every movement, set
    by hand from the instructions and only where there is no alternative: the couch stretch needs
    the floor but a wall *or* a chair will do, and a fingertip on the wall for balance is not a
    wall requirement. The existing `settings` field could not be used, because it mixes "can be
    done at" with "needs" (`["Stand","Wall"]` is optional support, `["Floor","Wall"]` needs both).
    Three switches under Movements — a wall, floor space, stairs nearby — default on, and a
    movement needing something switched off is never served in either kind of break. The builder
    never relaxes that rule, since no shortage of options makes stairs appear; with all three off,
    no equipment and the default difficulty cap, the strength slot still has ten movements to draw
    from, three of them new. The loader now checks the
    counts the JSON declares for itself, so a library revision needs no code change.
42. **Twelve core movements, and a More core focus.** The library had five core movements, all on
    the floor and all competing with thirty-three others for the one strength slot, so they almost
    never came up. Nine floor movements (crunch, sit-up, lying leg raise, scissor kicks, bicycle
    crunch, reverse crunch, hollow body hold, alternating heel taps, V-up) and three that need no
    floor (standing oblique crunch, desk plank, seated knee tucks) join the strength bucket as
    STR-39 to STR-50, so core work reaches someone who will not get down on the floor at the
    office. They share the strength slot rather than getting one of their own; "More core" weights
    the core region up for anyone who wants more of it.
43. **An absence resets or pauses the countdowns, and is never a break.** This replaces the two
    credit tiers (23). Any absence past "Count me away after" either starts both countdowns again
    or pauses them — the user's choice under "When I'm away", reset by default — so the hidden
    five-minute line between a micro-break credit and a full one is gone. It adds nothing to the
    day's count and neither builds nor breaks the streak; it is written to history as an away entry
    (`awayReset` or `awayPaused`) that counts for nothing, and "I was sitting" takes the entry back
    out with the rest. Records written as `credited` before keep counting, so days already recorded
    keep their numbers. The toast says what happened — "Away 7 min · break timer reset", or
    "paused" — and Dismiss lets it stand (amending 23a). Standby (23c) is unchanged in either
    behaviour, silent and restarting, but it is now logged as a reset too; a launch gap is still not
    (20b), because nothing was observed. Pausing moves the bout forward with the due times, as the
    launch shift does, so a later settings change cannot make the countdown jump. An older build
    that reads a history file with an away entry in it cannot decode it and starts fresh; that only
    matters on a downgrade.
44. **The away toast sits in the top-right corner**, twelve points under the menu bar like the
    panels and twenty in from the edge, rather than bottom-right as the handoff draws it. The
    panels sit top-centre, so the two never meet.

## Library v4.2

45. **Near-duplicates are grouped into families, and a family counts as one movement.** The
    builders only ever stopped the same id repeating, so a single-leg calf raise hold (balance) and
    a single-leg calf raise (strength) ran back to back in one break, and a standing, a
    half-kneeling and a crescent-lunge hip-flexor stretch all came up in one day. Movement library
    4.2 declares 28 families covering 73 movements; the test for membership is whether the two,
    done back to back, would feel like the same exercise twice. Neither builder serves two members
    of a family in one break or one day, the micro-break's last-micro and next-full-break rules
    compare families too, and recency is summed across a family, so yesterday's FLX-01 weights
    down FLX-02 today. A movement outside every family is a family of one, which keeps the old
    per-movement rules exactly. Avoiding a body region within a break was considered and rejected:
    regions such as Hip and Full cover too many unrelated movements, and it would not have touched
    the hip-flexor case, which spanned several breaks. Because a family can now use up a bucket on
    a long day — strength with no floor or wall shares its standing movements' families with
    circulation and balance — a position that runs out takes a movement already served today
    rather than leaving the break one short.
46. **A movement is split into sides only when its instructions do one side and then the other.**
    Thumb CARs and forearm pronation/supination are done with both hands at once for the whole
    minute. Nine movements whose instructions alternate rep by rep (Cossack squat, standing
    thoracic rotation, reverse lunge and its overhead-reach and paused variants, bird dog, dead
    bug, marching hold, chair-to-single-leg stand) and child's pose with side reach, which runs
    centre then each side, lose their sides, so the break no longer chimes halfway or says "THEN
    RIGHT" over instructions that say to alternate. Shoulder CARs and the median nerve glide stay
    per side: both arms at once lets the low back arch, and the nerve glide's head tilt can only
    go one way.
47. **Fifteen movements fill the library's gaps, with the first for the arms.** Six stretches
    (seated spinal twist, cross-body shoulder, overhead triceps, biceps wall stretch, upper-trap,
    seated butterfly), eight strength movements (isometric biceps curl under the desk, isometric
    triceps press-down on it, 4-way neck isometrics, doorframe row, seated shoulder-blade squeeze,
    standing side leg raise, arch doming, lateral lunge) and toe yoga, as FLX-39–44, STR-51–58 and
    BAL-30, with a new Arm region. Most can be done in a chair, so twelve are micro-eligible. The
    doorframe row is tagged as needing a wall, the closest switch settings offer to a door frame.
    Rejected: chair dips, since most desk chairs roll; a pec-minor wall stretch, which the doorway
    pec stretch already covers at its high elbow position; and a held side-lunge stretch, which is
    the Cossack squat held still. The lateral lunge joins the Cossack squat's family instead.

## Minor changes, October 2026

48. **"Sitting for" counts the current sitting bout, not the time since the last break.** The
    deferred badge on the heads-up measured from the last completed break, which was the same thing
    while an absence counted as a break. Since 43 an absence no longer moves the last break, so a
    morning after a night away read "Sitting for 17 h" although standby had restarted everything.
    It now measures from the bout start, which a completed break, a reset absence and standby all
    move to their end and a paused absence shifts forward by its length, so it counts desk time only.
49. **The whole break shows on every display.** The handoff put the card only on the display with
    the cursor and gave the others the dim with "MOVEMENT BREAK · 4:12 left", which left someone
    facing the other screen with nothing to follow. Every display now gets the full card. All of
    them run off the one break, so the timer, the buttons, the side toggle and a collapsed
    instruction stay in step whichever screen is used, and each chime plays once. The display with
    the cursor still holds keyboard focus, and the arrow, Return and Space keys work from anywhere.
50. **The JSON is the library.** Each library had a Markdown version, a JSON version and a script
    meant to turn the first into the second. Nobody edits the Markdown by hand, the JSON had been
    edited alongside it since v4.1, and the movement library's converter no longer ran. The
    Markdown files and both converters are gone, and changes are made to the JSON directly. What
    only the Markdown held moved into the JSON first: the movement library's version history into
    its `notes`, and the strength library's design rules and its overlap table with the movement
    library as `design_notes` and `overlap_with_movement_library`. `source` is dropped and
    `generated` becomes `updated`, the date of the last edit.
51. **The Focus filter's "Pause breaks" is off by default** (amending 26). macOS performs a Focus
    filter with its default values whenever no Focus is on: once after every boot, for every app
    that has a filter, and each time a Focus ends. With the default on, a reboot paused Movez with
    no Focus running, and a Focus that ended could never resume the breaks it had paused. Off by
    default, both now leave breaks running, and a pause the user set is still never undone by a
    Focus. Attaching Movez to a Focus means switching "Pause breaks" on in that Focus's filter.
52. **The app is called Movez.** Every name a person reads (the Settings window title, "Quit Movez",
    the version line, the start-up and error messages, the Focus filter's name, and the bundle's
    display name) and the documentation's prose now say Movez. Everything that is a name on disk
    or on the web stays lowercase: the repository, `movez.app`, the executable, the bundle
    identifier `com.kylemack.movez`, the Xcode project and source folders, and the data folder in
    Application Support, so builds, links, Launch at Login and saved state are untouched.
53. **Nothing runs until the health and safety notice is accepted.** On launch Movez reads
    `HEALTH_AND_SAFETY.md`, bundled from the repository root like the movement library, so the
    app and the repository can never show two different texts. If its version has not been
    accepted, the notice opens in a window of its own, and the coordinator is not built: nothing
    is scheduled, polled or written. "I understand and agree" stays unavailable until the end of
    the notice has scrolled into view, and Quit, or closing the window, quits. Accepting records
    the version and the time. The "Notice version" line in the file is what asks again: raising
    it re-asks everyone, and an edit that keeps it does not. Settings → General → "Health, safety
    and terms" shows when it was accepted and reopens it read-only. While it waits, the menu says
    so and offers "Show notice" and Quit. A notice that is missing or has no version is fatal at
    launch, like a missing library.

## Strength mode, November 2026

Movez gained a second mode, Strength, beside the existing break mix, which is now called
Movement. Strength breaks are for keeping office workers strong through long desk days:
maintenance, not muscle building, and never gym-heavy. The brief and the scheduler research say
nothing about strength work, so the rules below rest on three pieces of research done for this
change. Where a finding came from training knowledge rather than a study, or a number was derived
rather than measured, the entry says it is judgment. The studies are cited by author as the
research cited them: Spiering et al. (J Strength Cond Res 2021) on the maintenance dose, the
ACSM position stands (2009 and March 2026), Nuzzo et al.'s overview of minimal-dose training and
exercise snacks (Sports Med 2024), Ralston et al. (Sports Med Open 2018) on frequency, Robinson,
Refalo, Zourdos et al. (2024) on proximity to failure, Pelland et al. (Sports Med 2026) on
counting sets, Bickel, Cross and Bamman (MSSE 2011) on older adults, de França et al. (2015) and
Gentil et al. (2013) on arm isolation, and Martuscello et al. (J Strength Cond Res 2013) on the
core. Movement mode's library, routine rules, timings and chimes are unchanged; a golden record
of its picks, taken before any of this was built, is replayed by a test to prove it.

54. **A mode is a row in a table.** Two more modes are planned, a "100s" rep mode and a physical
    therapy mode, so the mode is not a flag but an enum backed by one `ModeDefinition` per mode
    in `Sources/movez/Modes/`: its name, the word in its eyebrows, its badge and menu-bar glyphs
    and its settings group, with its library and break builders wired beside it in
    `ModeBuilderTable`. The Settings mode control, the
    dropdown's mode row, every badge, the menu-bar icon and the coordinator's one build path all
    read the definition rather than branching on Movement or Strength, and a test that adds a
    fake third mode in the test target shows each of them serving it with no production change.
    Any code that must tell the modes apart lives in `Modes/`, which a test enforces by grepping
    the rest of `Sources/`. The mode is persisted under its own key, absent meaning Movement, so
    an existing install upgrades to exactly what it had.
55. **The mode is shown by a badge and the menu-bar glyph, never by color.** The first plan
    recolored the whole app orange in Strength mode. That was dropped before it was built:
    orange is too close to `warn`, which already means "waiting" and "paused"; four modes would
    need four accents; and the menu bar is monochrome anyway. Instead every surface that names a
    break or the app's state (heads-up, overlay, micro-break panel, dropdown, Settings) carries
    the mode badge, the mode's glyph beside its name, as in "STRENGTH BREAK" with a dumbbell, in
    fixed places, and seafoam stays the only accent in every mode. The menu-bar icon became the
    design's 18 pt circle with the mode's glyph inside, Movement's wave included, so the two
    modes differ by glyph alone and Movement's icon changed too. Movement's panels gained its
    badge, and the micro-break eyebrow now reads `MOVEMENT MICRO-BREAK` without the body area.
    Glyphs for 100s and PT are drawn already, so those modes add a row and not a theme.
56. **Strength has its own settings, and the first switch opens them.** Equipment (a pair of
    dumbbells, one kettlebell), "Solid wall nearby", strength breaks a day, the difficulty cap,
    focus and excluded moves are all separate keys from Movement's, so changing one mode's setup
    never touches the other's; working hours, break timing and away handling stay shared. The
    first switch to Strength, from Settings or the dropdown, leaves the mode on Movement and opens
    Settings at a strength setup, because a strength break built for equipment the user does not
    own is worse than none. "Switch to Strength" confirms it, and may be pressed with nothing
    ticked, which means bodyweight only. The cap starts at Beginner. Every later switch is
    instant. A switch never changes what is on screen: a heads-up, break or micro-break finishes
    in the mode it started in, and the next one uses the new mode, also after a relaunch.
57. **Strength days alternate an A day and a B day, with core once a day.** An A day works
    squat/lunge and push, a B day hinge and pull. The next strength day is the other letter from
    the last day that had a completed strength break, whatever mode the days between were in, and
    the first ever is A. The first plan had a leg move and a rotating upper-body move in every
    break, which the research showed would give the legs about twice the weekly volume of chest
    or back (Pelland's counting, below); pairing non-competing patterns and resting each pattern
    a day is the usual coaching answer, so it is judgment rather than a trial result (the ACSM
    2009 recovery window of 24–48 h is the evidence it leans on). The day's first strength break
    replaces its third set with one core set, since the core needs only a few direct sets a week
    once loaded moves are in the pool (Martuscello 2013).
58. **A strength break is a warm-up, three sets X · Y · X and a cool-down, with no end screen.**
    The research found the draft of five moves in every break to be 10–90 times the evidenced
    maintenance dose of about one hard set per exercise a week (Spiering 2021), and exercise-snack
    trials used one set of a few exercises (Nuzzo 2024). So a break is a 30 s warm-up (one
    bodyweight, difficulty-1, two-sided move from the first set's pattern, off the floor, with no
    rep target), three working sets of the day's two patterns, the pattern done twice using the
    same move both times, then a 30 s cool-down (one END stretch for a region the sets worked,
    15 s a side for a per-side move). The next break leads with whichever pattern has had fewer
    sets today, a tie going to the one that led less recently. Between sets is 45 s of rest that
    shows what comes next and whose last 5 s are the next set's lead-in. A set's timer is the reps
    × 3 s plus 5 s of grace, with 3 s more on a per-side set to switch and (3 + hold) s a rep for
    a dose with a hold; when it runs out the rest starts with a chime, and Done (the disc or
    Space) ends a set early. The rest of 45 s, shorter than the 2–3 min strength coaching uses
    between sets of one muscle, works because the sets alternate patterns; that is coaching
    practice, not a finding. A break runs about 4½–5½ min and closes itself after the cool-down:
    the design dropped the end screen because there is nothing to review. A break has at most
    one per-side, one floor and one grip working move, never a wall move with the wall off, and
    only moves that are bodyweight or use what the user owns. When the pool runs short, the draw
    lets rules go one at a time and then takes back every rule it can, so a break is never empty
    and never relaxed further than it has to be. A rule made of parts is kept part by part once
    it is let go: the break limits as before, and the warm-up shape in the order difficulty 1,
    then two-sided, then off the floor, since a warm-up is started cold and has 30 s, and the
    floor matters least of the three; let go as one block, a floor, per-side, difficulty-2 hinge
    was as likely as a floor one that kept the rest (*amended in the November 2026 review,
    LIB-12*).
59. **The first three strength breaks of a day are strength, and the rest are end-range.**
    "Strength breaks a day" is 1, 2, 3 or 4, default 3. The first that many full breaks completed
    in Strength mode are strength breaks; a skipped or snoozed one does not count, so the next is a
    strength break again with the same shape. Every later full break that day is an end-range
    break: four END stretches of 60 s (30 s a side) after a 5 s lead-in each, 260 s in all,
    recency-weighted, never repeating a move that day and avoiding the regions the day's strength
    breaks worked where it can. The research suggested 2 a day; the owner chose 3, which puts the
    bigger muscles slightly above the derived maintenance target (entry 69) and was accepted
    because the loads are light and real weeks miss breaks. One a day still meets the floor for
    every body part, which is why 1 is allowed. Switching from Movement mid-day counts only that
    day's strength breaks.
60. **Doses are 10–15 reps, 16–20 alternating and 8–10 a side, at a weight you could lift 3–5
    more times.** In the working buckets (SQT, HNG, PSH, PUL, COR, ACC) the strength library's
    two-sided rep doses are 10–15, alternating doses 16–20 in total and per-side doses 8–10 a
    side, so five 20-rep doses became 15 and two became 10 a side. Six slow multi-part moves keep
    their doses, because a rep of each is several movements and the count is already the right
    effort: PUL-01 ("5 of each"), HNG-17 (6 reps), COR-11 (8 each direction), COR-14 (5/side),
    COR-15 (6/side) and COR-16 (3/side). COR-05, the bird dog, keeps 12 alternating as a named
    exception too: each rep holds 2 s at full reach, so 12 is already the effort of 16–20, and
    COR-17, the plank pull-through, went from 12 to 16 alternating to sit in the range (*amended
    in the November 2026 review, TST-24*). Doses in seconds and every END dose are unchanged. The
    load guidance asks for a weight that leaves 3–5 reps in reserve, about RPE 7: stopping short
    of failure costs little strength (Robinson et al. 2024), people training unsupervised rarely
    go near maximal loads (Nuzzo 2024), and a break must not leave anyone winded or sweaty in
    work clothes. The guidance appears in Strength settings and the first-switch setup only, never
    during a set, and no copy asks for "max reps" or "as many as you can". The rep range itself is
    judgment: the research's evidence is for about 12 reps per snack.
61. **The kettlebell is the heavy bell, and moves it is too heavy for are dumbbell-only.** The
    equipment is one kettlebell of about 20–23 kg (45–50 lb) and one pair of dumbbells, with chair,
    desk and floor always there and a wall only when the setting says so. A fixed heavy bell
    suits squats, hinges, rows and the heavy-tier moves, so SQT-04, SQT-06, SQT-08, SQT-10,
    SQT-12, SQT-15, HNG-14, HNG-18, PUL-10, PUL-18 and every heavy-tier move keep it. Eight moves
    that listed either but cannot be done well with one heavy bell (PSH-12, PSH-15, HNG-13,
    COR-02, COR-11, COR-14, COR-16, COR-17) became dumbbell-only, in their equipment and
    instructions, and
    the kettlebell is only ever offered for a move that lists it. A kettlebell-weight setting was
    decided against: a goblet move that feels too heavy can be done with a dumbbell held
    goblet-style, which the copy says.
62. **Five curls join PUL, and "Arm" means biceps and triceps.** The library had triceps work and
    nothing for the biceps. PUL gained a dumbbell curl, a hammer curl, an under-desk isometric curl
    (bodyweight), a seated concentration curl (one arm at a time, per side) and a reverse curl
    (grip), each in the library's style with a dose in range, which makes 145 movements and 23 in
    PUL; the Arm region is documented as biceps and triceps. They sit in PUL rather than ACC
    because push and pull already give the arms enough indirect work to maintain them (de França
    2015 and Gentil 2013 found isolation added nothing measurable), so arm work is something a
    pull set may draw, not a guaranteed slot. ACC is not drawn by any strength break.
63. **Focus weights every draw of a strength break ×3.** The strength focus is None, More legs and glutes,
    More back and shoulders, More core or More arms. Within a pattern every draw is weighted by
    recency, and a move in a focused region (legs and glutes: quads, glutes, hamstrings and
    adductors; back and shoulders: thoracic and shoulder; core: lumbar and core; arms: arm and
    wrist and forearm) weighs three times as much. Focus never changes which patterns a day
    works, so it tilts a week without unbalancing it. Three is judgment, kept as one constant.
    The warm-up and the cool-down are draws of the break too, so More legs and glutes, More back
    and shoulders and More core also tilt which warm-up opens a break and which END stretch closes
    it. *Title corrected in the November 2026 review: it said "a working set's draw" (LIB-13).*
64. **A move served in either mode is not served again that day in either mode.** A strength move
    whose `v4_overlap.kind` is `same` (28 of them) is the same exercise as its movement-library id,
    and that id counts together with its family (entry 45), so a glute bridge (STR-01) in a
    Movement break in the morning keeps the strength glute bridge (HNG-01) out of the afternoon,
    and the reverse. A
    `similar` overlap is different enough to share a day. When no strength move was served,
    Movement's picks are exactly what they were.
65. **Difficulty 3 unlocks per strength bucket.** Movement unlocks difficulty 3 per movement. In
    Strength a bucket's difficulty-3 moves become eligible once difficulty-2 moves from that
    bucket have been completed 5 times in all, using the same threshold. Counting by bucket fits a
    library where a bucket is one movement pattern and its harder moves are progressions of the
    easier ones, so the practice that earns the unlock is the pattern's, not one move's. The
    threshold is judgment, shared with Movement so there is one figure to tune.
66. **A rep meter paces every rep at 3 s, from one constant.** During a rep-based set a meter rises
    for 1.5 s and falls for 1.5 s once a rep, beside "Rep n of N", and stops at N for the 5 s of
    grace. A per-side set counts N, shows "Switch sides" for 3 s, then counts N again; a dose with
    a hold rises, holds full for the hold, then falls; alternating reps each count toward the
    total. It is silent, freezes when paused, and steps once a rep instead of moving with Reduce
    Motion on. Timed holds, doses in seconds and the six slow moves of entry 60 show no meter and
    use the library's `block_seconds` as the set length. The 3 s pace is the one figure the set
    timer and the meter share, `StrengthBreak.repPaceSeconds`; a pace per movement was considered
    and deferred, since one even pace is enough to keep reps controlled. The meter takes a rep
    count and a pace rather than a strength break, so the 100s mode can reuse it. The rep target
    is a target only: reps and weights are not logged.
67. **Strength micro-breaks are END stretches, never on the floor.** After the 30 s count-in a
    strength micro-break is either one per-side END move for 60 s (30 s a side) or two two-sided
    END moves of 30 s, each after a 5 s lead-in; the design's "always two moves of 25 s" was
    turned down to keep that shape. A micro-break is taken at the desk in work clothes, so there
    is no floor move, which overrides an earlier answer that allowed one, and the second move
    keeps the first one's posture, standing or seated, so nobody is up and down inside a minute.
    A micro-break shares no region with the previous one, avoids the next full break's regions
    when it can, and repeats no move that day while the pool allows.
68. **Away works the same in both modes.** For a while Strength mode was to ignore absences and
    keep its countdown running. That was reversed: an absence past "Count me away after" resets
    or pauses both countdowns according to the shared "When I'm away" setting, is logged as an
    away entry that counts for nothing, and shows the same toast with "I was sitting", exactly as
    entry 43 has it for Movement. The scheduler has no strength branch at all.
69. **The simulation proves the rules and reports weekly hard sets per body part.**
    `scripts/simulate_strength.py` mirrors the Swift draws exactly, checks every break against
    `scripts/strength-rules.json` and writes `docs/strength-simulation.md`: at least 5,000
    strength, end-range and micro-breaks for every combination of dumbbells, kettlebell and wall
    at caps 2 and 3, plus the app defaults, with zero violations and no eligible move never
    served; a Swift test runs the real builders over 200 seeds against the same rule list, and
    another rebuilds, from the explicit contexts the script writes to
    `Tests/movezTests/Fixtures/strength-simulation-picks.json`, four days of every configuration
    and requires the same plan, moves and relaxations, so the mirror is checked rather than
    claimed (*amended by 80*). Weekly sets count a direct set as 1
    and a helper set as ½, the fractional counting that fit best in Pelland 2026: squat/lunge
    gives quads 1 and glutes ½, hinge hamstrings 1 and glutes 1, push chest 1 and triceps ½, pull
    back 1 and biceps ½, core 1. At the default (3 strength breaks a day, every break taken,
    5 days) the targets are 8–12 sets a week for quads, chest, back and hamstrings, 12–18 for
    glutes, 4–7 for biceps and triceps and 4–6 of direct core. These are judgment: no trial tests
    maintenance volume per muscle or a desk strength break, and the research's derived target of
    4–8 per muscle (higher for people over about 50, per Bickel 2011) sits a little below them for
    the reasons in entry 59. The ½ helper mapping and the claim that loaded moves cover most core
    work are training knowledge, not findings. Re-run the script after any change to a strength
    builder or the strength library.
70. **Biceps and Triceps are their own categories, trained in an arm break.** Counted directly,
    the curls in PUL and the overhead extension in PSH took sets that back and chest need: the
    default week has only 8 pull sets, so a curl drawn there left back short. BIC (six moves) and
    TRI (six) became their own buckets, with new ids for the moved moves (PUL-19–23 to BIC-01–05,
    PSH-18, PSH-06 and PSH-09 to TRI-01–03) and four new arm moves; with two new loaded lunges
    (entry 71) the library has 151 movements.
    An arm break is a warm-up, three sets and a cool-down like any strength break: two sets of one
    arm move and a third of a different one from the same bucket (A · A · B, no core set),
    triceps on an A day and biceps on a B day, so the arm lands on the day whose pattern already
    uses it as a helper. Its warm-up is the usual warm-up of the day's push (A) or pull (B), and
    since no END move stretches the arm, its cool-down only has to stretch the shoulder, chest,
    arm or wrist and forearm. The arm break is the fourth strength break of a day, or the third
    with More arms (where a fourth is then an ordinary push-pull break), and only when the day
    has more strength breaks than its position, so 1 or 2 a day never get one. The pattern breaks
    step over it: its sets count toward neither pattern and it leads with neither, so a day's
    pattern breaks are exactly the ones it would have had without it. History records it as an
    ordinary `strengthA`/`strengthB` break, so when the planner replays earlier days for the last
    lead it puts the arm break at today's position, whatever that day's setting was; only a
    change of focus or kit since can misplace it, which moves at most one tie. A kit with a
    kettlebell but no dumbbells has no vigorous arm move (the arm buckets have no kettlebell
    moves, entry 71), so its arm break stays an ordinary push-pull break. This supersedes, for
    arms only, entry 62's "arm work is not a guaranteed slot" and entry 63's "focus never
    changes which patterns a day works": More arms moves the arm break earlier. A biceps or
    triceps set counts 1 toward its muscle in the simulation's weekly sets; at 4 a day an arm
    break adds 9 direct sets a week to one arm and 6 to the other, and with More arms at 3 a day
    it takes the third break from the patterns. Arm targets are not set yet, so those tables are
    reported, not checked.
71. **With kit selected, a working set must be vigorous.** Every strength move has a `vigorous`
    flag: whether it is hard enough to be a working set beside a loaded move. Every equipment
    move is (the loader refuses a file where one is not). Of the bodyweight moves, the push-up,
    tempo, decline and pike push-ups (PSH-04, 05, 07, 08), the single-leg glute bridge and the
    single-leg chair-edge hip thrust (HNG-02, HNG-06), all eleven bodyweight core moves and the
    chair dip (TRI-03) are; every other one is not. No squat or lunge is, because each now has a
    weighted counterpart (SQT-17 and SQT-18 were added for the curtsy and forward lunges), and
    the single-leg RDL is not, because its loaded version is difficulty 3 and the kickstand RDL
    is its difficulty-2 step. Core is all vigorous because that is simpler than leaving core out
    of the rule, and the loaded core moves are there for anyone who wants them. With any kit
    selected, a working set (core and arm sets included) draws only vigorous moves, so the light
    bodyweight moves are warm-ups only; bodyweight-only users have no such rule. The rule is a
    rung in the working ladder after "served today", so repeating a vigorous move beats serving a
    light one, and it goes before the exclusions and the difficulty cap. At caps 2 and 3 it never
    has to let go: every pattern a kit can reach has a vigorous move, and a kettlebell alone at
    cap 2, with the push-up as its only vigorous push, repeats the push-up instead. At the default
    Beginner cap it does: no squat or lunge of difficulty 1 is vigorous, and for a kettlebell
    alone no push is either, so with any kit those sets are light bodyweight moves. The cap wins
    there by design, since a Beginner asked for difficulty 1, so the light moves are not warm-ups
    only at cap 1, and the simulation's `dbl` configuration and a builder test show it (*amended
    in the November 2026 review, LIB-2*).

## The November 2026 review

Entries from fixing the findings in `docs/code-review-2026-11.md`.

72. **A settings change moves the countdown by the change, not from the bout start.** A longer
    or shorter sitting interval moves the next break by the difference, and every other setting
    leaves the due time alone. The micro-break keeps its own cycle: it is re-planned only when the
    sitting interval or a micro-break setting changed, from its due time less the old interval,
    and from now when micro-breaks are turned on. For a bout nobody has touched this is the same
    as entry 24. The difference is after a skip, a resumed pause or a finished micro-break, which
    restart a countdown without moving the bout: re-planning from the bout start brought back the
    break the user had just skipped, cut a pause's hour off the countdown, and served a second
    micro-break minutes after the first (SCH-1).
73. **A break the lid closed on is settled into history, and standby still credits one that
    counted.** Back after the break was due to end, the break is judged by the completion rule as
    before, and the verdict now reaches history as a done or skipped record written from the
    session kept at the interruption. The scheduler judges it by the user's return, not by when
    the quiet minute confirmed it. Away for a whole sitting interval, the break is still not
    resumed, but one that had already met the completion rule is credited as done; one that had
    not is let go with no skip recorded, because the user left rather than turned it down (SCH-3).
74. **Working hours follow the Mac's current time zone.** "9 to 6" means local time wherever the
    Mac is. The scheduler, the history's calendar days, the strength planner and the transition
    log all use the auto-updating calendar, so a Mac that flies from London to New York with Movez
    running starts judging hours, midnight and the day's counters in New York time at once, rather
    than on the next launch or settings change (SCH-9).
75. **A full break holds the display awake.** While the overlay is up it holds an idle
    display-sleep assertion, released the moment the break leaves the screen. The user is meant to
    step back from the keyboard, so without it the display slept a minute or two into a break on a
    laptop on battery, which the scheduler takes for a closed lid. Panels hold nothing: a heads-up
    or a micro-break that the display sleeps through is no loss. A closed lid or a lock by hand
    still interrupts a break (UI-2).
76. **A movement break has no end screen, and there is no streak.** When the last block ends, or
    Done is pressed, the break leaves the screen with the completion chime, as a strength break
    already did (58). The "Break done" card was only ever on screen for the 0.3 s fade, its Back to
    work button could not close it, and its numbers were captured as the break began. The streak
    was shown nowhere else, so it is gone with the card: the chip, its text styles, the end dim,
    the coordinator's published count and the history's calculation. This supersedes entry 4 and
    the end-screen part of 33 (UI-7).
77. **The microphone signal asks which processes are recording, not whether the default input
    device is running.** Reading `kAudioDevicePropertyDeviceIsRunningSomewhere` on the default
    input missed a call on any other microphone (Zoom on a USB headset while the default is the
    built-in mic, or AirPods connecting mid-call), and it read music through a headset as a call,
    because that property is device-wide and says nothing about direction. On macOS 14.2 and later
    the signal is now any process other than Movez with `kAudioProcessPropertyIsRunningInput` set,
    from `kAudioHardwarePropertyProcessObjectList`: per direction, on every device. Before 14.2 it
    falls back to every device that has input streams and is running, which no longer misses a
    non-default mic but still cannot tell direction on a duplex device. This is the next step 23h
    named. The minute's sustain stays, since a dictation burst is still a process recording
    (SIG-2).
78. **A Movement break's seed comes from the day's recorded breaks, as a strength break's does.**
    The full break is built from a seed of the day and an index, and the index was the breaks
    this run of the app had put on screen. A relaunch set it back to 0, so a break skipped before
    any block was done, which leaves no completion in history, was built again from exactly the
    same context and came back as the five movements the user had just turned down, against
    entry 32. The index is now the breaks recorded today, absences aside, the count Strength mode
    already used, so a relaunch carries on where it was. Two things follow. A break snoozed or
    skipped at the heads-up writes a record, so the break offered after it is a fresh draw rather
    than the one announced, as in Strength mode. And a break put on screen but not done still
    counts as served only until the app quits; storing its movements in history was left out,
    since a new seed already makes the same break again unlikely, though not impossible (LIB-8).
79. **A bodyweight strength break's heads-up does not ask for weights.** The design's heads-up
    reads "About 5 minutes, three sets. Have your weights nearby." for every strength break, but
    a setup confirmed with nothing ticked is bodyweight only (56), and that user read the request
    before every break. A break with no loaded set now reads "About 5 minutes, three sets.", and
    one with any loaded set keeps the design's sentence (LIB-6).
80. **The strength simulation is checked against the app, not only against the rules.**
    `simulate_strength.py` reimplements the planner, the builders, the generator and the
    ladders, and its report and weekly targets are only as good as that copy, but the Swift
    "cross-check" judged the Swift builders by the rule list alone and never compared a draw.
    The script now also writes a picks fixture: four days of each configuration it simulates,
    the strength breaks a day running 1 to 4, with every break's explicit context (seed, moves
    served today, recency, last micro-break, next full break, regions avoided) and the plan,
    moves and relaxations it drew. `StrengthSimulationPicksTests` rebuilds each one with the
    Swift code and requires the same. The fixture is the script's output, regenerated with the
    report; `make simulate` writes both, and `make simulate-check` fails when either committed
    file is stale, which takes about a minute and a half and so is not part of `make test`
    (TST-1).
81. **A strength move is served once per set, in the app and in both simulations.** The app writes
    one completion per part, so the move of X · Y · X done twice, or an arm break's arm move,
    counts twice towards tomorrow's recency and the difficulty-3 unlock. That is kept: a move done
    for two sets was done twice. The simulations now count it the same way, and they keep the
    day as the coordinator does in three more respects: a break skipped from the overlay was put
    on screen, so its moves count as served today though none was done; the last micro-break is
    remembered across midnight; and the regions a day worked include the warm-up's. The report's
    served-today relaxations rose accordingly, with no violation (TST-2, TST-28).
82. **A one-move arm bucket repeats its move for the third set before the cap is let go.** An arm
    break is two sets of one arm move and a third of a different one (70). For a Beginner with no
    kit the triceps bucket has one difficulty-1 move, the desk press-down isometric (TRI-05), so
    every A-day arm break let the difficulty cap go and served a difficulty-2 move. The simulation
    never showed it, because it ran the app's defaults only through the week tables, which its
    relaxation and never-served sections did not read. The third set's ladder now has an
    `armAlternate` rung straight after "served today", before the vigorous rule, the exclusions and
    the cap: when nothing else is left the arm move is served a third time, and the break records
    it. With kit that means a third set of the loaded move rather than a light bodyweight one, as
    71's "repeating a vigorous move beats serving a light one" already says for every other set. The rule list's `s6-arm-alternate` became where-possible to match. The app's defaults, and
    those defaults with dumbbells, now get the full cycle-and-skip run, so their relaxations and
    never-served moves are reported with every other configuration's (TST-3).
83. **A line height tighter than the font's own is not drawn, so none is asked for.** SwiftUI can
    add space between lines but not take it away, and Manrope's line box is about 1.37 times its
    size. The handoff's tighter values for the set name (1.05), the dose and rep counter (1.1),
    the panel title and dose (1.15), the kicker, dose modifier and compact side pill (1.2), and the
    up-next line and menu rows (1.3) were silently set at 1.37. Those styles now say 1, the font's
    natural line, which is what they were already drawn at, and a test holds every style to 1 or
    to at least the natural ratio. The difference only shows when one of them wraps to a second
    line, which a two-line set name or up-next line can (UI-14).
84. **The dropdown offers a row only where the scheduler acts on it.** "Make due in" moves the due
    time of a countdown that is running, so it is shown only while plainly sitting: not during a
    snooze, a waiting or deferred break, a call, the quiet minute after one, a heads-up, a
    micro-break or an absence, where its steps did nothing. "Take a break now" during a
    micro-break replaces the micro-break with the full break, which the scheduler now accepts
    (the micro panel is taken down first, and recorded if it ran half its length); it is hidden
    only while a full break is on screen. A Focus pause has no end the clock knows, so the menu
    bar shows "‖" with no minutes and the dropdown offers no "Extend pause", and the scheduler
    ignores an extension of a pause with no end. A snooze counts down to its own end, and a break
    that is due and waiting reads "Break due", or "Break waiting for your call" (or screen share,
    or fullscreen app), instead of "Next break in 0 min" (UI-4, UI-5, UI-6). "Pause for" is
    hidden while a full break is on screen as well: the scheduler does not pause a running break,
    and the overlay has its own Pause and its other buttons are the way out (87).
85. **The debug time scale is scratch.** It stays in every build, because the product brief
    specifies the Debug section, but nothing it does outlives it. The scale is held in memory
    only, so every launch starts at 1× (a scale an earlier build saved is dropped). While it is
    above 1× the coordinator writes to a copy of the history and an in-memory state store, so
    nothing stamped in scaled time reaches the real record. Back at 1× the clock snaps to wall
    time instead of keeping its lead, the real stores and the scheduler state from before the
    scale went up come back, whatever is on screen is taken down, and the countdown starts again
    from now (a pause or off hours is kept, since it ends at a time the real clock still keeps).
    The tick timer is restarted whenever the scale changes. A state file whose save time is in
    the future is taken for clock skew at launch and the session starts fresh, where before its
    gap measured as zero and its due times stood hours away (UI-10).
86. **A Focus request is held until the scheduler takes it** (amending 26 and 51). macOS's
    request was acted on once, as an event, and lost three ways: a Focus that turned on during a
    full break (which refuses a pause) left breaks running for the whole Focus; one performed
    before the coordinator existed (the notice not yet accepted, the login item still starting)
    went nowhere; and a Focus pause restored after the Focus ended while Movez was not running
    lasted until Resume was pressed. The request is now kept, offered again on every tick until
    a full break is no longer in the way, applied when a coordinator starts after it, and at
    launch macOS is asked for the filter's current value. Held is not stubborn: once taken, the
    request is settled, so "Resume now" during a Focus stands until the Focus changes again, and
    a pause set by hand still outranks the Focus (APP-1).
87. **The way out of a break is the overlay's own buttons.** The overlay stops below the menu bar,
    so the menu bar and the Movez icon stay visible during a break, but the icon's dropdown opens
    under the overlay, which sits at the shielding level above every pop-up window, and cannot be
    used until the break ends (checked by hand). The menu is not needed to leave a break: Skip
    works from three seconds in, Snooze while one is left, and Done once the break counts, so a
    break never traps the user. Raising the menu above the overlay, or lowering the overlay while
    it is open, was judged not worth the window-level work (UI-19).
88. **A movement held on one side and then the other has sides, and nothing in the movement
    library estimates a length** (library v4.3, amending 29). Four movements asked the user to
    switch partway through a minute that ran unsplit, with no chime and no "THEN RIGHT": CIR-05
    ankle pumps and circles, FLX-33 child's pose with side reach, and BAL-04 and BAL-26, the two
    tandem stances. Each is now `per_side`, thirty seconds a side, ending "Switch sides."; the
    ankle pumps drop to fifteen pumps and five circles each way to fit the half-minute, and the
    child's pose loses its separate center hold, since each side starts by settling into the pose.
    Movements that alternate rep by rep (FLX-09, STR-43 and the rest) and those that reverse
    direction (CIR-06, FLX-24) stay unsplit, as v4.2 decided. `block_seconds`, which still read
    20 to 90 s although every movement has run a minute since 29, is gone from the movement
    library, with the design rules' `block_seconds_range` and the micro-break's
    `max_block_seconds`. Its last use was the tie-break between equal bodyweight substitutes,
    which now goes to the lower id; that orders the candidate pool and moves which movement a
    seed lands on, never the odds. The golden picks fixture was re-recorded for this change,
    the one deliberate change to Movement mode it records. The strength library keeps its
    `block_seconds`: a timed strength dose runs for it.
89. **Movement mode weighs recency harder: one serving yesterday leaves a sixth of the weight,
    not a third.** `Recency.movementPenalty` is 5 where both modes used 2. Asked for to space
    repeats out: a simulation of the owner's days (about 2.3 full breaks and five micro-break
    movements a day), whose current setting reproduced their real history to within a point, put
    a full-break movement also served the day before at 5% rather than 8%, and one served in the
    last two days at 12% rather than 18%. A penalty of 10 or more was turned down because small
    pools such as circulation's nineteen begin to read as a fixed rotation. Recency only spaces
    repeats; it does not change how often each movement comes round over weeks, which is set by
    the pool sizes of the break's five positions. Strength mode keeps 2
    (`Recency.strengthModePenalty`), so its picks and `scripts/simulate_strength.py` are
    unchanged. The golden picks fixture was re-recorded for it.

## Windows port, December 2026

90. **The Windows app is C# on .NET 10 with WPF (Windows only).** It lives in `windows/` as
    `Movez.sln`: `Movez.Core` (plain `net10.0`) holds everything that decides what or when, and
    `Movez.App` (`net10.0-windows`, WPF) is the shell that produces `Movez.exe`. The deciding
    reason is that all of it builds from the Mac: with `EnableWindowsTargeting` the .NET 10 SDK
    compiles the WPF projects and publishes self-contained single-file exes for x64 and Arm64 PCs,
    with the GUI subsystem, version and icon resources set correctly, so a Windows machine is only
    needed to run them. The core tests run on the Mac, next to the Swift reference and its
    fixtures, which is where parity is checked; only the WPF tests wait for Windows CI. C# also
    makes the faithful port straightforward: `unchecked` unsigned 64-bit arithmetic wraps like
    Swift's `&*` and `&+`, and stable sorts and invariant-culture formatting are in the standard
    library. WPF was picked over WinUI 3 because WinUI needs Windows to build its XAML and to
    package, and over Tauri because a Rust core would not share the C# test runner the Mac can
    use. WPF cannot draw variable fonts, so the build cuts five static Manrope weights (400 to
    800) from the Mac's `Manrope[wght].ttf` with fontTools into `obj/`, never committing them; both
    libraries and the health and safety notice are embedded from the repo root, never copied.
    Builds, tests and publishing go through `windows/scripts/` (`windows/CLAUDE.md` lists them),
    and ReadyToRun is off because it cannot target Windows from a Mac.

91. **The Mac records two more reference fixtures, and Windows replays them.**
    `Tests/movezTests/Fixtures/scheduler-timelines.json` holds 63 scheduler scenarios driven
    through `SchedulerHarness` (the core cycle, micro-breaks, idle away and return in both away
    behaviours at the threshold and a tick past it, sleep, wake, lock and unreported sleep, calls,
    screen sharing and fullscreen, pause, working hours, midnight, settings changes, a mode switch
    and the defer-never-reset cases): each scenario's events at the millisecond they were sent,
    every effect returned, every transition logged and the final snapshot.
    `Tests/movezTests/Fixtures/screen-states.json` holds, for every `SnapshotSurface`, its logical
    size and the exact value its renderer draws from. Both are written by `ReferenceDump`, which
    turns any Swift value into canonical JSON by reflection, and each file opens with a `format`
    object stating the encoding so the C# side can implement the same encoder. Like the golden
    picks, they are recorded only by the Mac: `TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1` with
    `-only-testing:movezTests/WindowsReferenceTimelines` or `WindowsReferenceScreenStates` writes
    them (and fails, so a recording never passes for a check); every other run compares a fresh
    recording with the committed file and fails on any difference, so neither can drift from the
    Mac app unnoticed. A deliberate behaviour or UI change re-records the one it moves, in the
    same change, and says so here. The tests now run with `TZ=UTC`, set in the scheme by
    `project.yml`: the screen states hold wall-clock dates and times built with `Calendar.current`,
    which would otherwise differ from one Mac's time zone to the next, and the Windows tests
    replay both files in UTC. Two values are deliberately not written out: the shared libraries
    and the health and safety notice are `"<shared:TypeName>"`, since both apps load the same
    repo file, and closures and framework objects are `"<opaque:TypeName>"`.

92. **The Windows loader decodes the libraries by Swift's rules and words only its decoding
    errors its own way (Windows only).** `windows/src/Movez.Core/Library/` decodes both libraries
    by hand over `System.Text.Json`, property by property in the order Swift's synthesized
    `Codable` initializers decode them, with Swift's strictness: a missing required key, a null, a
    wrong type or an unknown enum raw value is refused, unknown keys are ignored, and movements
    stay in file order. Validation runs the same checks in the same order and its messages are
    byte-identical to the Mac's, formatted in the invariant culture. The one difference is the
    text after "could not be decoded:", which on the Mac is Swift's own description of a
    `DecodingError`; the Windows text names the same case and coding path in plain words, because
    copying the Swift standard library's debug formatting would tie the port to it for a message
    only a broken install ever shows. Day keys use an explicit `GregorianCalendar` and the
    invariant culture in local time, so a Thai or German Windows install seeds every break exactly
    as the Mac does, and dates are `DateTimeOffset` with a `TimeZoneInfo` where Swift passes a
    `Calendar`, whose only other setting, the Gregorian calendar, is fixed.

93. **The Windows scheduler keeps the Mac's calendar and saved state, through its own mechanics
    (Windows only).** `windows/src/Movez.Core/Scheduler/` ports the scheduler as a class that owns
    its snapshot, a record struct read and written by reference, so a snapshot read out of it is a
    copy as it is on the Mac. Swift's `Calendar` becomes `SchedulerCalendar`: Gregorian, in a time
    zone, and by default `AutoupdatingCurrent`, which reads the machine's zone each time it is asked,
    so working hours follow a PC that changes time zone (74). .NET caches the local zone for the
    life of the process, so `SchedulerCalendar.CurrentTimeZoneChanged()` clears that cache, and the
    app calls it when Windows reports a time or zone change (`WM_TIMECHANGE`); until then the old
    zone would stand until a relaunch. .NET cannot change a process's local
    zone, so tests stand in for `NSTimeZone.default` with a zone override scoped to the calling
    flow. Wall-clock times the clocks skip or repeat resolve as Foundation resolves them: the first
    moment after the jump, and the first of the two. The snapshot is saved as `state.json` in
    `%APPDATA%\Movez` with the keys, enum shapes and whole-second ISO 8601 dates Swift's
    synthesized `Codable` writes, through a temp file swapped in with `File.Replace`; NTFS
    permissions already keep `%APPDATA%` to its user, so the Mac's 0600 mode is applied only where
    the file system has Unix modes. The transition reasons are byte-identical to the Mac's, which
    `windows/scripts/check-reason-strings.py` checks.

94. **Windows leaves out the Focus filter, and Do Not Disturb with it (Windows only).** The Mac
    pauses through a Focus filter the user adds to their own Focus (26, 86). Windows offers no
    supported way for an app to read Focus assist or Do Not Disturb, so the port has no Focus
    setting, no Settings row for it, and nothing that reads either; the screen-state replay lists
    the Mac's Focus row as an expected difference. `FocusFilterTests` and `FocusFilterStateTests`
    are mapped "n/a" for this reason. The scheduler itself is ported whole, so it still carries the
    Mac's `focusFilter` event and its two transition reasons ("focus filter", "focus filter
    cleared"): the shared `scheduler-timelines.json` replays three such events and the reasons
    must stay byte-identical to the Mac's, so dropping them would loosen a fixture. Nothing on
    Windows sends that event, so the event, its handler and those two reasons in `Scheduler/` are
    the only places the words appear in `windows/src` outside comments. The owner exempted exactly
    these (`SchedulerEvent.FocusFilter` and the "focus filter" and "focus filter cleared" reasons in
    `Scheduler.cs` and `Scheduler.Pause.cs`) from the port's check that no Focus code is left in
    `windows/src`: "left out" means no setting, no Settings row and no reader, not that the
    scheduler forgets an event the shared fixture replays. Any other match is still a failure.

95. **Windows keeps its state, history and settings as atomic JSON in `%APPDATA%\Movez` (Windows
    only).** `MovezPaths` is the one place that resolves the folder: `%APPDATA%\Movez` by default,
    capitalised as Windows folders are where the Mac's is `movez`, or the folder a
    `--data-dir <folder>` argument names. `state.json` and `history.json` keep the keys, shapes and
    whole-second ISO 8601 dates Swift's synthesised `Codable` writes. The Mac's `UserDefaults` suite
    becomes `settings.json`, one JSON object under the Mac's own keys, read through an
    `ISettingsBackend` that tests replace with an in-memory one, as the Mac tests pass
    `ScratchDefaults`; an unreadable settings file is moved aside like an unreadable history, and
    the defaults stand. Every file goes through one write path: a hidden temp file flushed to disk,
    then `File.Replace`, so a kill between the two leaves the previous file whole. The core tests
    install a guard before the first test runs that makes resolving the real `%APPDATA%` throw. The
    menu's "cannot save" sentence names AppData where the Mac's names Application Support. The real
    chime player waits for the app; `IChimes` keeps the Mac's chime names and its Sounds gate.

96. **Windows polls the signals on a timer it is handed, ticking on the thread that started it
    (Windows only).** The Mac's aggregator owns a `DispatchSourceTimer` on the main queue. The
    Windows core cannot name WPF, so `SignalAggregator` takes an `IRepeatingTimers`; the default
    posts each tick back to the synchronization context that started the timer, which on the UI
    thread is the dispatcher, so a poll runs where the Mac's does. A tick already queued when the
    timer is stopped is dropped, as a cancelled `DispatchSourceTimer` never fires again, so a paused
    or off-hours movez reads no source at all. The cadence, the 0.25 s floor at the debug time
    scale, the real-time tick-gap rule, the minute's microphone sustain and the debug holds are the
    Mac's unchanged. `FullscreenReading.BundleId` keeps its Swift name and holds whatever
    identifies the app in the exceptions list on Windows; the readers themselves come later.

97. **The Windows coordinator is the Mac's, with no window system in it (Windows only).**
    `AppCoordinator` lives in `Movez.Core` with its two partials (effects, intents), builds each
    break through `ModeBuilderTable` and `routineContext(at:breakIndex:)` exactly as Swift does, and
    hands every effect on through `IEffectSink`s, so the core tests replay whole working days on the
    Mac: the simulated Monday serves the same 45 movements at the same times as the Mac's
    `CoordinatorSimulatedDayTests`. Its tick and wake-check timers come from the `IRepeatingTimers`
    the aggregator already takes (96); view state is published through `INotifyPropertyChanged`
    instead of `@Published`. The Focus filter's intents are left out with the Focus filter (94).
    The platform hands in its signal readers through `AttachSignals` and its power and session
    events through `PowerEvent`, which notes a real wake as the Mac's `PowerMonitor` callback does.
    `plannedBreak(modeId:at:)` is `PlannedBreakFor`, because C# will not let a method share its
    return type's name. Tests that need a view model the port has not reached yet are kept under
    their Swift names and skipped until the UI phase that ports the view model.

98. **The Windows overlay and panel view models take time intervals the way Swift does.** The
    view models are plain classes in `Movez.Core/UI/` (`OverlayViewModel`,
    `StrengthOverlayViewModel`, `PanelViewModel`, with their state records), so every value the
    overlay and the panels draw is pinned by the core tests before any WPF exists, and
    `ScreenStateReplayTests` rebuilds the 38 overlay, heads-up, micro-break and toast states from
    `Movez.Core/Debug/Fixtures/` and compares them with `screen-states.json` value for value. A
    Swift `Date` is a double of seconds since 2001, so a clock advanced by 19.4 s reads
    19.4000000357… s later, where a `DateTimeOffset`'s ticks give exactly 19.4; the rep meter's
    fill then differed in the ninth digit. `SwiftDate.Interval` takes an interval as Swift does,
    by subtracting the two dates' seconds since 2001 as doubles, and the strength session timeline
    and the view models measure elapsed time through it. Swift's `handleKey(_:)` takes macOS key
    codes, so key handling is left to the Windows overlay window, which presses the disc for the
    same keys.

99. **The Windows menu, Settings, debug and notice view models are the Mac's, and the screen-state
    replay covers all 66 surfaces (Windows only).** `MenuBarViewModel`, `SettingsViewModel`,
    `DebugViewModel` and `NoticeViewModel` live in `Movez.Core/UI/` with their state records and
    keep Swift's fields, in Swift's order, so `ScreenStateReplayTests` compares every menu,
    mode-sheet, Settings, debug, notice and gallery state with `screen-states.json` as well as the
    overlays and panels (98). The Mac rebuilds these models on `objectWillChange` at the next turn
    of the run loop; here they follow the coordinator's `PropertyChanged` through a `dispatch`
    hook that the app points at its dispatcher and the tests leave inline. The replay leaves out
    one named value, the Focus filter row (94), and nothing else; the Mac's Settings has no such
    row (its Focus filter is set up in the system's Focus settings), so the entry removes nothing
    today and the test prints that count. The Settings row labelled "Focus" is the movement focus
    (34), which both apps have and the replay compares. The palette and `Contrast` moved into the
    core with the screen-reader words (`TimerDisc`, `SequenceStrip`, `RepMeter`,
    `ModeSegmentedControl`), so the accessibility tests run on any machine. The notice date reads
    "26 Oct 2026" in the invariant culture whatever the PC's, where the Mac follows the user's
    locale; the menu's shortcut labels keep the Mac's glyphs until the Windows menu draws its own.

100. **Windows redraws the Mac's SF Symbols as vectors and draws the design system itself (Windows
    only).** SF Symbols exist only on Apple platforms, and the Mac uses seven of them in six places
    under `Sources/movez/UI`: `chevron.up.chevron.down` (the select field, 9 pt semibold),
    `chevron.right` (the dropdown's "more" row, 9 pt semibold, and the closed debug disclosure,
    8 pt semibold), `chevron.down` (the open debug disclosure, 8 pt semibold), `plus` and `minus`
    (the custom-length stepper, 10 pt bold), `magnifyingglass` (the library search, 11 pt
    semibold) and `xmark` (removing a fullscreen exception, 10 pt bold). `Movez.App/DesignSystem/
    Symbols.cs` draws each as a round-capped stroke at SF Symbols' proportions for its point size,
    thickened with its weight, so it reads the same at the sizes used; no symbol font is shipped.
    The rest of `UI/DesignSystem/` is ported the same way: the tokens, type scale, mode glyphs,
    badge words, disc, strip and rep-meter rules live in `Movez.Core` under their Swift names (a
    test reads `Tokens.swift` and finds every token there with its value), and the WPF controls
    only paint them. WPF has no letter spacing and cannot draw the variable font, so `MovezText`
    lays text out itself from five static Manrope faces cut at build time, tracking each character
    from its kerned position, in Ideal formatting with grayscale antialiasing and layout rounding,
    since macOS has no subpixel antialiasing. `Movez.exe --snapshot` renders a surface offscreen at
    192 DPI, twice its point size as the Mac's snapshots are, and skips with a line any surface
    whose view is not built yet; `Movez.exe --font-check` proves from the published exe that every
    style resolves to Manrope at its weight with no faked bold. Swift's static
    `ModeBadge.text(for:label:inCapitals:)` is `ModeBadge.TextFor` and `RepMeterLook.fillHeight(for:)`
    is `FillHeightFor`, because C# cannot give a member and a method one name.

101. **Windows snapshots are painted the way the Mac's are stored, and text is calibrated against
    them by SSIM (Windows only).** S5 compares every Windows snapshot with its Mac twin by an
    exactly defined SSIM (BT.601 luma, 11×11 Gaussian window, σ 1.5, mean over the valid map) and
    a bar of 0.95 that is never lowered; `windows/tools/Movez.Compare` does it with a PNG decoder
    and SSIM of its own in `Movez.Core/Imaging`, held to scikit-image within 1e-4 by
    `windows/scripts/ssim_reference.py`'s committed pairs. The first measurement of the gallery
    scored 0.911, and three causes accounted for nearly all of it. The Mac's snapshots are stored
    in Apple's Generic RGB (the `NSBitmapImageRep` is `.calibratedRGB`, gamma 1.8), so every token
    lands as a different byte than its sRGB value and translucent colours blend in that space; a
    Windows snapshot therefore paints its tokens converted to Generic RGB (`TokenBrushes.Painting`),
    which reproduces the Mac's bytes and blends, and writes the PNG untagged. Core Text rounds a
    line's ascent and descent to whole points (a 12 pt line is 17 pt tall, baseline at 13), which
    `MovezFonts.LineBox` and `LineAscent` now do for the app as well as for snapshots, since it is
    layout. And a WPF element outside a window reports 96 DPI, so the snapshot root is given 192
    DPI with `SetRootDpi`; otherwise layout rounding snaps to whole points. Core Text's smoothed
    glyphs are heavier and softer than DirectWrite's, so a snapshot outlines text by 0.8 px and
    blurs it by 3 px (`TextTuning.Snapshot`); the app on screen does not, because a blur chosen for
    2x would smear text on a 1x display. With these the gallery scores 0.986. Each step and score
    is in `windows/parity/calibration.md`. The Windows CI job now waits for the Mac snapshots job,
    so its compare step can run in the same workflow run.

102. **The overlay's keys are Windows virtual-key codes, mapped to the same actions as the Mac's
    (Windows only).** Swift's `OverlayKeyMap` reads macOS key codes (Space 49, → 124, Return 36,
    keypad Enter 76). The port keeps its two functions, `Routine` and `Timeline`, and what each key
    does, but names the keys by their Windows codes (`VK_SPACE`, `VK_RIGHT`, `VK_RETURN`); Windows
    reports Return and the keypad's Enter as the same `VK_RETURN`, so one constant covers both.
    `StrengthOverlayViewModel.HandleKey` is ported with it, so the overlay window can hand its keys
    straight to the view model as the Mac's does. The overlay's views are rebuilt from the state on
    every change rather than animated; the 160 ms body crossfade and the card's 240 ms fade on close
    are applied by the overlay window, which is ported later, and the snapshots draw no animation
    on either platform.

103. **Shrinking text follows what the Mac's snapshots show SwiftUI's `minimumScaleFactor` doing.**
    A line-limited text that needs more lines is set at its minimum scale, not the largest that
    fits: the overlay's long movement name is drawn at half size on the Mac though about 0.6 would
    fit, and Windows does the same. A text offered less height than it needs (the strength
    instruction, which gives way to the rest of the card) takes the largest scale, in hundredths,
    that fits, and at the minimum it keeps the lines that fit and ends with an ellipsis. Windows'
    tracked text may also break a line after a hyphen inside a word, as Core Text does
    ("rear-foot- / elevated"). The strength card's column offers its body only the height the
    header, strip and buttons leave, as SwiftUI's stack does. One screen,
    `overlay-strength-relaxed`, still breaks its shrunk instruction at different words on the two
    platforms and is listed under Known defects in `windows/TEST-CHECKLIST.md`.

104. **A Windows snapshot casts its shadows upwards, as the Mac's offscreen snapshots do (Windows
    only).** The Mac's `SnapshotRenderer` caches each view into a bitmap whose context is flipped
    relative to the screen, and SwiftUI's shadow offset is not flipped with it, so in every Mac
    snapshot a panel's 24 pt shadow lies above the panel, shows through its translucent fill
    darkest at the top, and the panel disc's shadow sits above the disc. Measured on
    `micro-strength-long-text`, the desktop just above the panel is 157 on the Mac and 229 on
    Windows, and just below it 216 against 145. While a snapshot is being painted (Generic RGB),
    `TokenBrushes.Shadow` therefore points the drop shadow up; in the app on screen it falls down,
    as the Mac's does on screen. The panel surfaces are what made it visible: their light desktop
    shows a shadow that the overlay's dim hides. The scores are in `windows/parity/calibration.md`.

105. **The tray icon is drawn white on a dark taskbar and dark on a light one (Windows only).** The
    Mac's menu-bar icon is a template image, which the menu bar recolours for its own appearance.
    A Windows notification-area icon is a plain bitmap that the shell shows as drawn, so the app
    picks the ink itself: it reads `SystemUsesLightTheme` under
    `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` (1 is a light taskbar;
    0 or a missing value is dark, Windows' default) and draws the same circle, arc and glyph, with
    the same alphas, in white on a dark taskbar or in the template's black on a light one.
    `MenuBarIconImage` draws it from the vectors at 16, 20, 24 and 32 px (100%, 125%, 150% and
    200% scaling) rather than scaling one bitmap, so the strokes stay sharp at every scale, and
    hands each over as a `System.Drawing.Icon` for the tray. The flyout itself is the Mac's
    dropdown, row for row; its snapshots keep the Mac's light menu bar as their framing so they
    can be compared with the Mac's.

106. **The settings and notice windows draw the Mac's legacy scroller, and their sheets stay inside
    the window (Windows only).** The Mac renders these scroll views with the always-visible legacy
    scroller (15 pt light track, 8 pt grey knob), and the snapshots are compared against those, so
    `Movez.App/Settings/ScrollArea` draws that scroller instead of WPF's themed `ScrollBar`; it
    scrolls by the wheel, a track click or a knob drag. The working-hours, library, exceptions and
    Strength sheets are drawn over the dimmed window, as on the Mac, rather than as separate
    windows. The inspector in the debug section is set in Consolas, the monospaced face every
    Windows install has, where the Mac uses SF Mono. Fullscreen exceptions name an app by its
    process name, which is what a Windows fullscreen reading can see, where the Mac uses bundle ids;
    the sheet lists running processes that have a window. The notice's acceptance date now reads
    "Oct 26, 2026", the form the Mac's snapshots show, rather than 99's "26 Oct 2026"; it stays in
    English whatever the PC's culture. Three measurements from the Mac's snapshots also changed the
    shared design system: a wrapped paragraph sets each later line's baseline on the next whole
    point down, as Core Text does, so `MovezText` draws each line at that shift (a 13 pt / 1.45
    line moves 0.5 to 0.9 pt); a select field is 30 pt tall, its menu label being a 16 pt control,
    and in snapshots that label is AppKit's own (black at 85 % in the system face), as the Mac's
    offscreen render draws it; and a row of chips too wide for its space shares the width out as
    SwiftUI's HStack does, breaking a chip's label a character at a time ("SQ / T").

107. **The Windows build number is the commit count, as the Mac's is.** `Directory.Build.props`
    stamps `git rev-list --count HEAD` into the fourth part of every assembly's version, so the
    settings footer reads "Movez 0.6.0 (N)" with the same N the Mac's `CFBundleVersion` gets from
    `project.yml`. Windows CI checks out the whole history so the count is real there too; a build
    without git falls back to 1, which `testTheAppVersionIsPreReleaseSemverAndTheBuildNumberIsStamped`
    refuses. The version is read from the Movez assembly rather than the entry assembly, so the
    footer test reads the same values under a test host.

108. **Idle on Windows is `GetLastInputInfo` against `GetTickCount64` (Windows only).** It needs no
    rights, as `CGEventSource` needs no Accessibility permission on the Mac. `GetLastInputInfo`
    reports the last input as a 32-bit `GetTickCount` value, which wraps every 49.7 days, so
    `IdleMonitor.IdleSeconds` subtracts in 32-bit modular arithmetic: a PC up for seven weeks does
    not suddenly read as idle for weeks, or as negative idle, at the wrap. A failed read is no idle,
    as on the Mac, since being wrong that way only keeps the countdown running.

109. **Sleep, wake, lock and unlock come from a message-only window (Windows only).** A message-only
    window receives no broadcasts, so it registers for each message it needs:
    `RegisterSuspendResumeNotification` (`PBT_APMSUSPEND` is `.sleep`, `PBT_APMRESUMEAUTOMATIC` is
    `.wake`), `RegisterPowerSettingNotification` for `GUID_CONSOLE_DISPLAY_STATE` (the display going
    off is `.sleep` and coming back on is `.wake`, the Mac's screens sleeping and waking; Modern
    Standby turns the display off rather than suspending) and `WTSRegisterSessionNotification` (lock
    is `.lock`, unlock is `.unlock`). `PBT_APMRESUMESUSPEND` is ignored because it follows the
    automatic resume whenever the user wakes the PC and would report the same wake twice. A display
    that comes on is a wake only after it was off, because registering makes Windows send the
    current state at once and coming back from dimmed is only a nudge of the mouse. The gap a wake or
    an unlock reports is measured from the last poll, as `PowerMonitor.swift` measures it.

110. **The microphone is the privacy consent store OR'd with Core Audio's capture sessions (Windows
    only).** Windows keeps, per user, when each app last started and stopped using the microphone
    under `HKCU\Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone`:
    packaged apps as subkeys of their own, desktop apps under `NonPackaged` keyed by their exe path.
    An entry with `LastUsedTimeStart > 0` and `LastUsedTimeStop == 0` is a recording that has not
    ended. **This layout is undocumented**: it is what Settings' "currently in use" is drawn from, but
    Microsoft could change it, it has been reported to miss some Teams calls, a browser call is
    recorded against the browser's exe rather than the site, and an app killed mid-call may leave its
    stop at zero until it next uses the microphone. So the reader is narrow (a missing or oddly typed
    value is not in use) and Core Audio is OR'd in: a session in `AudioSessionStateActive` on any
    active capture endpoint is a process recording, which is the Mac's per-process answer, so the
    Mac's decision (`MicrophoneMonitor.isInUse(processes:ownPID:devices:)`, Movez's own process left
    out) is kept and fed with sessions. The COM interop is a handful of hand-written interfaces rather
    than NAudio. Windows has no device-wide "running somewhere" property that can be read without
    capturing, so the device fallback is empty there. The reader takes its registry path as a
    parameter: the CI tests point it at `HKCU\Software\Movez.Tests\ConsentStore\microphone` through a
    writer that refuses any other path, and never write the real store. A real Teams, Zoom and Meet
    call on Windows 10 and 11 is still to be checked by hand.

111. **Screen capture uses a Windows signatures file of process image names (Windows only).**
    `windows/src/Movez.Core/Resources/capture-signatures.windows.json` keeps the Mac file's schema and
    its conservative note. Windows has no bundle ids, so `bundleIds` holds the app's own process
    (`Zoom.exe`) and the reader matches both lists against one set of running image names, without
    regard to case. Zoom is gated on its `CptHost.exe` share host and OBS Studio (`obs64.exe`) counts
    while it runs; Teams and Snipping Tool are listed but disabled, because both record inside
    processes that run all day and no share-only process has been confirmed on a real PC. The Mac's
    matching rules, clipped names included, are ported unchanged, and the port's tests run the Mac's
    own assertions against the Mac's file as well as the Windows file's.

112. **Fullscreen is the shell's notification state first, then the foreground window's bounds
    (Windows only).** `SHQueryUserNotificationState` returning `QUNS_BUSY`,
    `QUNS_RUNNING_D3D_FULL_SCREEN` or `QUNS_PRESENTATION_MODE` is the shell's own test for holding back
    its notifications, and counts as fullscreen. When it says no, the Mac's bounds rule is applied to
    the foreground window against its monitor (the desktop's own windows left out), for a borderless
    window the shell does not count. The app a reading names, and the exceptions list matches, is the
    foreground window's process name, compared without case; Movez never counts against itself.

113. **The overlay asks for the foreground, and a keyboard hook holds every key whether or not it
    gets it (Windows only).** Windows never promises a background app the foreground, so the
    overlay's focus path is a sequence: a dummy keystroke of an unassigned key through `SendInput`
    (so the app sent the last input event, the trick Chromium and Signal use), then
    `SetForegroundWindow`, `Activate()` and `Keyboard.Focus` on the window of the display the
    pointer is on, confirmed by the window's `Activated` event rather than by
    `GetForegroundWindow` straight after the call, and tried once more if no answer comes. The
    outcome is logged either way. What keeps a break from typing into the app underneath is a
    `WH_KEYBOARD_LL` hook installed before the windows appear and removed when the break ends: it
    swallows every key event unless an overlay window is the foreground window, in which case the
    window swallows it itself, and it still acts on →, Return and Space, so the break's keys work
    the same whichever way they arrive. The Windows keys and the Ctrl and Shift modifiers always
    pass, down and up, and so does Esc while Ctrl and Shift are held, so Task Manager
    (Ctrl+Shift+Esc) and the Start menu stay reachable; modifiers alone type nothing, so this leaks
    no text. Ctrl+Alt+Del and Win+L are the operating system's and no hook sees them. The hook is
    removed on every exit path: the break ending, the controller being disposed, the dispatcher
    shutting down, an unhandled exception and process exit. `AttachThreadInput`, the other
    well-known way to the foreground, is banned: it ties the app's input queue to the foreground
    app's and is known to hang both, and the hook makes it unnecessary. The display is held awake
    with `SetThreadExecutionState(ES_CONTINUOUS | ES_DISPLAY_REQUIRED)` on the UI thread for the
    break and released with `ES_CONTINUOUS` whenever it ends; a configured screen saver can still
    start. `Movez.exe --overlay-hygiene` is the evidence: it types 20 keys at a window in a second
    process behind the overlay and fails if one arrives.

114. **The Windows overlay covers the whole of every display, taskbar included (Windows only).**
    One borderless topmost tool window per display, each pinned in physical pixels to its display's
    bounds (a window takes the DPI of the display it is on, so one window per display is also what
    keeps a mixed-DPI desk sharp), and rebuilt when `WM_DISPLAYCHANGE` or `DisplaySettingsChanged`
    says the displays changed. The Mac's dim stops below the menu bar so the movez icon and its
    countdown stay in view (DECISIONS 87); the taskbar is not left uncovered on Windows, because a
    click on it would bring another app over the break, and the tray flyout cannot be used during a
    break on the Mac either. The way out of a break is still the overlay's own buttons. Alt+F4 does
    not close an overlay window, and the blur behind the Mac's dim is not drawn: the window is a
    transparent layered window under the same dim colour.

115. **The floating panels are non-activating tool windows (Windows only).** The heads-up, the
    micro-break and the toast share a `NonActivatingWindow`: `ShowActivated = false`, topmost,
    `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`, and `MA_NOACTIVATE` in answer to `WM_MOUSEACTIVATE`, so
    showing a panel and clicking its buttons both leave the app the user is typing into in front.
    They are placed as the Mac places them, on the display the pointer is on: the heads-up and the
    micro-break top-centre of the working area and the toast top-right, 12 and 20 device-independent
    pixels in, multiplied by that display's scale and rounded half away from zero as the Mac's
    `.rounded()` does (`PanelPlacement`). The window carries the Mac's 44-pixel shadow margin around
    the shell. `Movez.exe --panel-hygiene` is the evidence: with a window in a second process in
    front, it shows each panel (and a toast over a break) and fails if the foreground moves, if a
    panel is activated, if a panel is out of place, or if a click on its button does not arrive.

116. **The menu-bar item is a notification-area icon with a flyout (Windows only).** The icon is a
    thin `Shell_NotifyIcon` wrapper (`TrayIcon`), not H.NotifyIcon.Wpf: the flyout is placed from
    `Shell_NotifyIconGetRect`, which needs the icon's identity, and with our own wrapper that
    identity is ours (window plus id, never a GUID, which Windows ties to the path of an unsigned
    exe). It costs no package, and the window that owns it is hidden and top-level so it hears
    `TaskbarCreated` and adds the icon again when Explorer restarts. The picture is phase 19's
    `MenuBarIconImage`, redrawn whenever the dropdown's state changes, in the taskbar theme's ink;
    the countdown the Mac shows beside its icon is the tooltip ("Movez · 32m"), since a tray icon
    has no text. A click, a right click, or Enter on the focused icon all open the same flyout,
    because the Mac's item has one menu and no context menu. The flyout (`TrayFlyout`) is a
    borderless topmost window holding the Mac's dropdown content, placed in physical pixels by
    `FlyoutPlacement`: against the icon on the taskbar's side, centred on it, clamped into the
    working area 8 device-independent pixels in, and in the taskbar's corner when the icon's
    rectangle is unknown (the overflow area). It takes focus, so it closes on Esc and when the user
    clicks elsewhere, as the Mac's dropdown does. While the notice waits it shows the Mac's
    `NoticePendingMenu`. The settings and notice windows use the standard Windows frame (title bar
    and close button) rather than the Mac's hidden title bar; each is one window, kept and hidden on
    close, and the notice's close button still means Quit before acceptance.

117. **Launch at login is a per-user `Run` value (Windows only).** Turning it on writes
    `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Movez` = the running exe's path in quotes;
    turning it off deletes the value. It needs no installer and no elevation, which suits a portable
    unsigned exe. It counts as on only when the value names this exe, so a value left behind by a
    copy that was moved shows as off and turning it on rewrites it. A refused write reaches the
    Settings row as the Mac's refused `SMAppService` call does. The key is injected, and the tests
    write only under `HKCU\Software\Movez.Tests`.

118. **One Movez per data folder (Windows only).** The data folder is DECISIONS 95's
    (`%APPDATA%\Movez`, or `--data-dir`), and the settings live there too, as `settings.json`
    beside the state and the history. Before anything else the app claims a named mutex in the
    session's `Local\` namespace whose name carries a hash of that folder (`Local\Movez.default`
    for the real one). A second launch finds it held, sets a named event that asks the running app
    to open its flyout, and exits before it has made a tray icon or opened a file; macOS gives the
    Mac app this for free. Before it sets the event, the second launch grants foreground permission
    to any process (`AllowSetForegroundWindow`), so the running app's flyout can take the
    foreground and close when the user clicks away. Keying the name by folder lets the smoke run, and a developer's scratch
    copy, run beside the real app without either mistaking the other for itself. The signal is a
    kernel event, so nothing listens on the network.

119. **Chimes play from memory through `SoundPlayer` (Windows only).** The Mac's five WAVs are
    embedded from `Sources/movez/Resources/Chimes` and preloaded at launch, as the Mac preloads its
    `AVAudioPlayer`s. `SoundPlayer` plays one sound per process at a time, so a chime cuts off the
    one before it; the chimes are short and never meant to overlap. The Sounds setting gates them in
    `GatedChimePlayer`, as on the Mac, and a machine with no sound device just stays quiet.

120. **The smoke run is a real session on a fast clock, in two processes (Windows only).**
    `Movez.exe --smoke --data-dir <dir>` launches the real shell, accepts the notice, fires a full
    break through the debug injector and lets the overlay run it to the end on a clock 30 times
    faster than the wall; `--smoke-relaunch` launches again in the same folder, checks the history
    record and the resumed state, and waits for an ordinary second launch to hand over. The clock is
    the smoke run's own, not the Settings time scale, because that scale sends everything to scratch
    stores (DECISIONS 85) and what was written is the point here; the relaunch carries on from the
    moment the first half saved, so its state is not taken for one saved in the future. The signal
    readers stay off, because a CI runner nobody types at would read as away. The CI step starts
    each process, since app code never starts one.

121. **The drawn controls name themselves and take the keyboard in Settings, the notice and the
    flyout (Windows only).** SwiftUI's buttons, toggles and menus are announced by VoiceOver and
    reached with full keyboard access for free; the port draws its own, so each says what it is to
    UI Automation (a button that can be invoked, a switch with its state, text a reader can read),
    named by the same label the Mac gives it or by its own words. Tab, the arrow keys, Space and
    Enter reach and press them only inside Settings, the notice and the tray flyout. The overlay
    keeps its keys to itself and the panels never take focus, so a focusable button there would be
    a way for a key press to land somewhere the Mac never lets it.

122. **The panel hygiene check allows a second press (Windows only).** `--panel-hygiene` clicks
    the first button of each panel and requires the click to arrive without moving the foreground.
    On the CI runner about one run in two lost a single click on a different panel each time while
    every other arrived, so a panel whose first press is lost is pressed once more, and the report
    line says how many presses it took. The foreground and activation checks are unchanged and
    apply to both presses.
