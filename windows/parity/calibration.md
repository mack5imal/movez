# Text and colour calibration against the Mac's gallery

S5 judges every Windows surface by SSIM against its Mac twin (BT.601 luma, 11×11 Gaussian window,
σ 1.5, K1 0.01, K2 0.03, L 255, mean over the valid map, no downsampling; the bar is
`Ssim.PassBar` in `windows/src/Movez.Core/Imaging/Ssim.cs` and is never changed). This file records
each tuning step taken on the `gallery` surface, which shows every type style and control, with the
score `Movez.Compare` gave it against the Mac's `gallery.png` from the same CI run.

Variants of one CI run were rendered by `windows/scripts/ci/calibrate.ps1` (since removed), each
with its own `MOVEZ_TEXT_TUNING`, and scored on the Mac with `Movez.Compare` against that run's
`mac-snapshots/gallery.png`.

| Step | CI run | What changed | gallery SSIM |
|---|---|---|---|
| 0 | [49289866361](https://github.com/mack5imal/movez/actions/runs/49289866361) | Phase 15's renderer as it was: sRGB tokens, exact line boxes | 0.9110 |
| 1 | (local) | Mac's gallery and phase 15's render re-scored after converting the Windows pixels to Generic RGB offline: the Mac's snapshots are stored in Apple's Generic RGB (gamma 1.8), so every token was a different byte | 0.9428 (offline estimate) |
| 2 | [49297353406](https://github.com/mack5imal/movez/actions/runs/49297353406) | Snapshots paint their tokens in Generic RGB (DECISIONS 101); exact line boxes (`rounded=0`) | 0.9421 |
| 3 | 49297353406 | Core Text line boxes: ascent and descent each rounded to a whole point, baseline at the rounded ascent (`rounded=1`, the default since) | 0.9450 |
| 4 | 49297353406 | `rounded=1`, glyphs 1 px up (`dy=-1`) | 0.9452 |
| 5 | 49297353406 | `rounded=1`, glyphs 0.5 px up (`dy=-0.5`) | 0.9461 |
| 6 | 49297353406 | `rounded=1`, glyphs 0.5 px down (`dy=0.5`) | 0.9401 |
| 7 | 49297353406 | `rounded=1`, text blur radius 1 / 2 / 3 (`blur`; in DIPs at that run's 1x) | 0.9482 / 0.9488 / 0.9464 |
| 8 | 49297353406 | `rounded=1`, glyph outline 0.4 px (`bold=0.4`), blur 0 / 1 / 2 / 3 | 0.9459 / 0.9483 / 0.9486 / 0.9459 |
| 9 | 49297353406 | `rounded=1`, outline 0.8 px, blur 0 / 1 / 2 / 3 | 0.9447 / 0.9472 / 0.9474 / 0.9447 |
| 10 | 49297353406 | `rounded=1`, outline 1.2 px, blur 0 / 1 / 2 / 3 | 0.9423 / 0.9447 / 0.9450 / 0.9426 |
| 11 | [49300380025](https://github.com/mack5imal/movez/actions/runs/49300380025) | The snapshot root told it is at 192 DPI (`VisualTreeHelper.SetRootDpi`): offscreen it reported 96, so layout rounding snapped edges to whole points (a 1.5 pt outline drew 2 pt and made the button rows 1 pt taller) and text was shaped for 1x. `rounded=1`, no outline, no blur | 0.9791 |
| 12 | 49300380025 | glyphs 0.5 px / 1 px up (`dy=-0.5` / `dy=-1`) | 0.9791 / 0.9769 |
| 13 | 49300380025 | `dy=-0.5`, blur 2 / 3 / 4 / 5 / 6 device px | 0.9837 / 0.9837 / 0.9832 / 0.9832 / 0.9771 |
| 14 | 49300380025 | blur 4 with `dy=0` / `dy=-1` | 0.9832 / 0.9820 |
| 15 | 49300380025 | outline 0.4 px, blur 3 / 4 / 5 | 0.9857 / 0.9845 / 0.9845 |
| 16 | 49300380025 | outline 0.8 px, blur 3 / 4 / 5 | **0.9863** / 0.9850 / 0.9850 |
| 17 | 49300380025 | exact line boxes again (`rounded=0`), `dy=-0.5`, blur 4: confirms the rounded model | 0.9538 |

WPF evidently quantises a half-pixel glyph shift and the blur radius (pairs of settings scored
identically), so `dy=0` is kept rather than an offset with no effect.

## Chosen

`TextTuning.Snapshot`: Core Text line boxes, a 0.8 px outline and a 3 px blur on text, painted in
Generic RGB at a root DPI of 192. The app on screen keeps the line boxes and the colours in sRGB but
not the outline or blur (DECISIONS 101). The final CI run's score is below.

| Final | [49302011911](https://github.com/mack5imal/movez/actions/runs/49302011911) | `TextTuning.Snapshot` as chosen, from the workflow's own compare step (`report.json`) | **0.9852** (2800×5800, equal size) |

## Shadows (phase 18, DECISIONS 104)

The panel surfaces sit on a light desktop, which showed that every Mac snapshot draws its shadows
upwards: the desktop just above `micro-strength-long-text`'s panel is 157 on the Mac and 229 on
Windows, just below it 216 against 145, and the panel's translucent fill is darkest at the top on
the Mac. Snapshots now cast shadows up; the app on screen still casts them down.

| Run | What changed | Panel surfaces (min / max) | Gallery | Overlays (min passing / max) |
|---|---|---|---|---|
| [49325994567](https://github.com/mack5imal/movez/actions/runs/49325994567) | Panels built, shadows down | 0.9470 / 0.9847 | 0.9852 | 0.9528 / 0.9814 |
| [49332978008](https://github.com/mack5imal/movez/actions/runs/49332978008) (Windows renders; 49328419066 rendered the same) against 49325994567's Mac snapshots, `Movez.Compare` locally, since no macOS runner picked up either run's Mac job and the Mac sources are unchanged between them | Snapshot shadows up | 0.9520 / 0.9945 | 0.9863 | 0.9584 / 0.9870 |

## Wrapped lines (phase 20, DECISIONS 106)

The notice's dense 13 pt / 1.45 body showed that the Mac sets each wrapped line's baseline on the
next whole point down: per-line cross-correlation found its second line 2 px lower than Windows',
its fifth 1 px, and the paragraph 1 px taller, the pattern `ceil(ascent + k · pitch)` predicts
(0.91, 0.82, 0.73, 0.64, 0.55 pt for k = 1…5). A flat extra gap after the first line, tried first,
helped the notice and panels but lowered the 28 pt overlay instructions, where the rule above
gives 0.65 then 0.3 pt. `MovezText` now draws each line at its own shift.

Notice is notice / notice-end / notice-read; settings is the lowest of the nine Settings and debug
surfaces; panels are the heads-up, micro and toast surfaces; overlays are the passing overlays.

| Run | What changed | Pass | notice | settings (min) | panels (min / max) | overlays (min / max) |
|---|---|---|---|---|---|---|
| [49369761299](https://github.com/mack5imal/movez/actions/runs/49369761299) | Settings, debug and notice views built | 55 | 0.7835 / 0.7738 / 0.7754 | 0.8853 | 0.9520 / 0.9945 | 0.9584 / 0.9870 |
| 49373767181 | 30 pt select field, chip row, inspector pitch 14 pt | 56 | 0.7835 / 0.7738 / 0.7765 | 0.8919 | 0.9520 / 0.9945 | 0.9584 / 0.9870 |
| 49378176268 | one line spacing after a paragraph's first line | 61 | 0.8859 / 0.8803 / 0.8829 | 0.9524 | 0.9480 / 0.9945 | 0.9553 / 0.9829 |
| [49387921612](https://github.com/mack5imal/movez/actions/runs/49387921612) | each line on the next whole point (`ceil`) | 62 | 0.9422 / 0.9407 / 0.9434 | 0.9570 | 0.9722 / 0.9945 | 0.9599 / 0.9881 |
| 49391262306 | the disabled agree button's label dimmed | 62 | 0.9428 / 0.9407 / 0.9434 | 0.9570 | 0.9722 / 0.9945 | 0.9599 / 0.9881 |

No macOS runner took the Mac job of 49373767181, 49378176268 or 49391262306; their Windows renders
were compared locally with `Movez.Compare` against the previous run's Mac snapshots, whose sources
are unchanged between runs.
