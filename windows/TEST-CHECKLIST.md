## Known defects

Windows-only checks that stayed red in CI after two fix-and-rerun iterations. Each entry names the
check, the run, the failing output and what was tried. Remove an entry when the check goes green.

The port's final CI run, https://github.com/mack5imal/movez/actions/runs/49445819372, passed every
step but two:

- download-mac-snapshots and compare — https://github.com/mack5imal/movez/actions/runs/49445819372 —
  GitHub gave the `mac-snapshots` job no macOS runner ("The job was not acquired by Runner of type
  hosted even after multiple attempts"), so the `windows` job had no Mac snapshots to download and
  nothing to compare against. This is runner capacity, not the app. Its Windows renders, compared on
  the Mac against the Mac snapshots of the run before it (49443977561; `Sources/` unchanged), give
  `compare: 62/66 pass, 0 missing`, failing only the four screens below.

The four screens are: `overlay-strength-relaxed` SSIM 0.9264, `notice` 0.9428, `notice-end` 0.9407
and `notice-read` 0.9434, against a bar of 0.95. They are the same four, with the same scores, as in
run https://github.com/mack5imal/movez/actions/runs/49442142110, whose own `compare` step ran.

- compare: overlay-strength-relaxed — https://github.com/mack5imal/movez/actions/runs/49315449896 — `overlay-strength-relaxed: fail 2880x1800 SSIM 0.9205 (bar 0.95), mean |RGB| 5.47` / heatmap `build/windows-ci/latest/compare/heatmaps/overlay-strength-relaxed.png` (the `compare` artifact) / the instruction under the per-side rep set overflows the card and is shrunk on both platforms, but the Mac's sets five lines at about 0.84 scale and Windows' six at 0.82, so the whole body sits 7 pt higher — tried: (1) offering the instruction only the height left in the card and shrinking it (run 49313360468: 0.8901 → 0.9299); (2) choosing the largest scale in hundredths that fits instead of the minimum (run 49315449896: 0.9205). The two text engines break this paragraph at different words at the shrunk size; the other 19 overlay screens, including the other shrunk instructions (cool-down 0.960, long dose 0.962), pass.
- compare: notice — https://github.com/mack5imal/movez/actions/runs/49387921612 — `notice: fail (ssim 0.9422, mean |rgb| 5.18, 1440x1520)` / `compare: 62/66 pass, 0 missing` / heatmap `build/windows-ci/latest/compare/heatmaps/notice.png` (the `compare` artifact) — tried: (1) setting each wrapped line's baseline on the next whole point down, as Core Text does, after a flat one-spacing gap had overshot the overlays (run 49378176268: 0.8859 → run 49387921612: 0.9422); (2) dimming the disabled agree button's label inside its faded capsule (run 49391262306: 0.9428, no gain). Per-line cross-correlation now finds every line at the Mac's height and every 160 px run of words within 1 px of the Mac's; what is left is glyph rasterisation over the densest text of the 66 screens (about 60 lines of 13 pt body), plus the scroller's knob, which the Mac sizes from its lazy stack's estimated height (98 pt here against 117 pt from the real one).
- compare: notice-end — https://github.com/mack5imal/movez/actions/runs/49387921612 — `notice-end: fail (ssim 0.9407, mean |rgb| 5.41, 1440x1520)` / `compare: 62/66 pass, 0 missing` / heatmap `build/windows-ci/latest/compare/heatmaps/notice-end.png` (the `compare` artifact) — tried: the same two fixes as `notice` (run 49378176268: 0.8803 → run 49387921612: 0.9407; run 49391262306: 0.9407, no gain). What is left is the same glyph rasterisation and scroller knob.
- compare: notice-read — https://github.com/mack5imal/movez/actions/runs/49387921612 — `notice-read: fail (ssim 0.9434, mean |rgb| 5.31, 1440x1520)` / `compare: 62/66 pass, 0 missing` / heatmap `build/windows-ci/latest/compare/heatmaps/notice-read.png` (the `compare` artifact) — tried: the same two fixes as `notice` (run 49378176268: 0.8829 → run 49387921612: 0.9434; run 49391262306: 0.9434, no gain). What is left is the same glyph rasterisation and scroller knob.

# Movez for Windows: test checklist

Movez for Windows is a port of the Mac app, in progress and unsigned. Windows CI on GitHub's
`windows-2025` runner proves a great deal (the build, 947 core tests on both x64 and Arm64, the
WPF tests, every screen compared with the Mac's, the overlay and panel focus checks, a full break
end to end), but the runner has one 1024 × 768 screen at 96 DPI, no microphone, no second monitor,
no meeting app and no person at the keyboard. This list is what only a person on a real PC can
check. Each item says what CI could not prove and what you should see.

Read [HEALTH_AND_SAFETY.md](../HEALTH_AND_SAFETY.md) first. Movez suggests physical movements; the
app shows that notice on first launch and will not start until you accept it.

## Running the exe

1. **Get the exe.** Either build it on a Mac (`bash windows/scripts/publish.sh` writes
   `windows/dist/win-x64/Movez.exe` and `windows/dist/win-arm64/Movez.exe`), or download the
   `movez-win-x64` / `movez-win-arm64` artifact from the latest Windows CI run. Pick the one that
   matches the PC (Settings → System → About → System type). It is one self-contained file; nothing
   else needs installing.
2. **Copy it somewhere permanent**, such as `C:\Users\<you>\Apps\Movez\Movez.exe`. Launch at login
   records the exe's path, so an exe left in Downloads stops launching when Downloads is cleaned.
3. **Get past SmartScreen.** The exe is not signed, so the first launch shows "Windows protected
   your PC". Click **More info**, then **Run anyway**. Windows remembers the choice for that file.
4. **Accept the notice.** The Health, safety and terms window opens first; scroll to the end and
   agree. Movez then sits in the notification area (the tray, by the clock). If its icon is hidden,
   open the **^** overflow and drag it onto the taskbar.
5. **Where data lives**: `%APPDATA%\Movez` (paste that into File Explorer's address bar). It holds
   `settings.json`, `state.json` and `history.json`. Nothing else is written, apart from the one
   launch-at-login registry value below, and nothing is sent anywhere.
6. **Quit**: click the tray icon, then **Quit Movez** at the bottom of the flyout.
7. **Uninstall**: quit Movez, then delete the exe, delete the `%APPDATA%\Movez` folder, and, if you
   turned on launch at login, delete the `Movez` value under
   `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` (run `regedit`, or turn the
   toggle off in Settings before quitting).

## The debug panel: forcing each case fast

Most checks below would otherwise mean waiting half an hour for a break. Open the flyout, choose
**Settings…**, and at the bottom click **Debug · time scale, signal injectors, state inspector**.

- **Fire full break now** brings the full break up at once; **Fire micro now** the micro-break.
- **Time scale 60×** makes a minute pass in a second. It also switches Movez to scratch history and
  state, so nothing you do at 60× touches your real record; set it back to **1×** to return.
- **Signals** inject what a reader would report: **Mic on / Mic off**, **Capture on / Capture off**,
  **Fullscreen on / off**, **Idle 4 min / Idle 7 min**, **Sleep**, **Wake +2 min**, **Lock**,
  **Unlock +15 s**. An injected signal is held until you inject its opposite.
- The state inspector shows the scheduler's state and the last transitions with their reasons,
  which is the quickest way to see *why* Movez did something.
- Real signals win once you stop injecting, so for the must-pass call check below, use a real call
  and leave the injectors alone.

## Checks

Mark each one pass or fail and note what you saw. The four marked **[must-pass]** decide whether
the port is usable at all.

1. **[must-pass] A real Teams or Zoom call defers a break.** CI has no microphone and no meeting
   app; it proved the decision on fake consent-store records. Join a real call (a test call is
   fine) with the microphone on, set the time scale to 60× or wait for a break to fall due during
   the call. You should see no heads-up and no overlay while the call runs; the flyout should say
   the break is waiting for your call, and the heads-up that follows the call should read
   "… break waited for your call".
2. **Screen sharing defers a break.** Share your screen in Teams or Zoom with the microphone muted.
   As in 1, no break should appear while the share is live. CI only checked a renamed fake recorder.
3. **A fullscreen video or presentation defers a break.** Play a video fullscreen or start a
   PowerPoint slide show; the break should wait until you leave fullscreen. CI checked the decision,
   not a real fullscreen app.
4. **[must-pass] Two monitors are each covered and typing doesn't leak.** CI has one screen. With
   two monitors connected, **Fire full break now**. Each monitor should be dimmed edge to edge with
   the break card on one of them. Open Notepad first, click into it, then fire the break and type:
   no character should appear in Notepad while the overlay is up, and Alt+Tab should not bring
   Notepad over the overlay.
5. **The overlay follows a monitor change.** With the overlay up, unplug or switch off the second
   monitor, then plug it back in. The overlay should re-cover whatever monitors are present, never
   leave a monitor uncovered or a dimmed window stranded off-screen.
6. **Typing comes back after the break.** Let a forced break finish (or skip it). Typing in Notepad
   should work at once; no key should stay swallowed.
7. **[must-pass] Text is crisp at 125% and 150% scaling.** CI renders at 96 DPI only. Set
   Settings → System → Display → Scale to 125%, then 150% (on a laptop with an external monitor, try
   a different scale on each). Fire a break, open the flyout and Settings. Text should be sharp,
   not blurred or bitmap-stretched, and nothing should be cut off or overlap.
8. **[must-pass] SmartScreen steps work as written.** On a PC that has never run Movez, follow
   *Running the exe* 1–4 exactly. You should see "Windows protected your PC", **More info** should
   reveal **Run anyway**, and the app should start. If Windows offers no **Run anyway** (some managed
   PCs block unsigned apps), write down the exact wording.
9. **The tray icon reads on a light and a dark taskbar.** Switch Settings → Personalization →
   Colors between light and dark. The icon should stay visible and change its ink to suit.
10. **The flyout opens next to the icon** whether the taskbar is at the bottom, top, left or right
    (Windows 10), and closes when you click elsewhere or press Esc.
11. **The flyout works from the keyboard.** Open it, then use Tab and the arrow keys: each row
    should show a focus outline in turn, and Space or Enter should act on it.
12. **Settings works from the keyboard.** In Settings, Tab should move through every switch,
    segment, button and drop-down; Space flips a switch; Space or Enter opens a drop-down, whose
    arrow keys then choose.
13. **Narrator reads the controls.** Turn on Narrator (Ctrl+Win+Enter) and move through Settings
    and the flyout. Buttons should be read by their labels, switches with on/off, and text as text.
    CI only checks the names in code.
14. **The heads-up panel never steals focus.** Type in Notepad and **Fire full break now**: the
    heads-up should appear at the top of the screen while your typing still goes to Notepad. Click
    **Snooze** on the panel: Notepad should keep the focus.
15. **The micro-break panel behaves the same.** **Fire micro now** while typing: the panel appears,
    your typing is not interrupted, and its buttons work with one click.
16. **The away toast.** Inject **Idle 7 min**, then move the mouse. A toast "Away 7 min · break
    timer reset" should appear at the top right with "I was sitting"; clicking it should undo the
    reset.
17. **Chimes play.** With Sounds on, a heads-up, the start of each movement and the end of a break
    each chime. Turn Sounds off in Settings: they should stop. CI has no sound device.
18. **The screen stays awake during a break.** Set the display to turn off after 1 minute (Power &
    battery → Screen and sleep), fire a break and leave it. The screen should stay on until the
    break ends, then follow the normal timeout again.
19. **Sleep and wake.** Put the PC to sleep for ten minutes mid-countdown and wake it. The sleep
    should count as time away, not as sitting: the flyout's countdown starts again from the full
    interval. CI only replays sleep and wake as events.
20. **Lock and unlock.** Lock the PC (Win+L) for a minute and unlock it; Movez should behave as it
    does on the Mac (a short lock keeps the countdown, a long one counts as away).
21. **Launch at login.** Turn the toggle on in Settings, sign out and back in: Movez should start on
    its own, once. Turn it off and sign out again: it should not.
22. **Only one Movez runs.** With Movez running, start the exe again. No second tray icon should
    appear; the running copy should open its flyout instead.
23. **A relaunch resumes.** Quit mid-countdown and start Movez again within a few minutes. The
    countdown should carry on from about where it was, not start over.
24. **Working hours.** In Settings, set working hours that end a few minutes from now. When they
    end, the flyout should read "Off hours" and no break should come until the next working day.
25. **Strength mode.** Switch to Strength in the flyout's mode row, accept its setup and fire a
    full break. The overlay should show the rep meter and dose; nothing should overlap at your
    display's scale.
26. **The data stays put.** After a day of use, open `%APPDATA%\Movez` and check only the three
    JSON files are there, and that `history.json` lists the breaks you took.
27. **Uninstall leaves nothing behind.** Follow *Running the exe* 7. Afterwards there should be no
    `%APPDATA%\Movez` folder, no `Movez` value under the `Run` key, and no Movez in Task Manager's
    Startup apps.

If anything here fails, note the check number, what you saw, the Windows version (Win+R →
`winver`), the display scales and, if you can, a photo of the screen.
