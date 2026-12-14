# Known defects

Windows-only checks that stayed red after two fix-and-rerun CI iterations in their phase. Each
entry names the check, the run, the failing output and what was tried; the phase passed that
criterion by the entry. Remove an entry when the check goes green.

- compare: overlay-strength-relaxed — https://github.com/mack5imal/movez/actions/runs/49315449896 — `overlay-strength-relaxed: fail 2880x1800 SSIM 0.9205 (bar 0.95), mean |RGB| 5.47` / heatmap `build/windows-ci/latest/compare/heatmaps/overlay-strength-relaxed.png` (the `compare` artifact) / the instruction under the per-side rep set overflows the card and is shrunk on both platforms, but the Mac's sets five lines at about 0.84 scale and Windows' six at 0.82, so the whole body sits 7 pt higher — tried: (1) offering the instruction only the height left in the card and shrinking it (run 49313360468: 0.8901 → 0.9299); (2) choosing the largest scale in hundredths that fits instead of the minimum (run 49315449896: 0.9205). The two text engines break this paragraph at different words at the shrunk size; the other 19 overlay screens, including the other shrunk instructions (cool-down 0.960, long dose 0.962), pass.
