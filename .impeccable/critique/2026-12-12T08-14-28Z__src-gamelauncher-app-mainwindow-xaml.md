---
target: "current UI: library window, settings, add-game dialog"
total_score: 27
max_score: 40
na_heuristics: 
p0_count: 0
p1_count: 2
target_identity: "file:C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
target_fingerprint: "sha256:b15afabe9ae910fd3d816dd67ac13a9f9497dbb490aad35f67f6298a78e030cc"
target_path: "C:\\Users\\el-diablo\\Documents\\Projects\\GameLauncher\\src\\GameLauncher.App\\MainWindow.xaml"
timestamp: 2026-12-12T08-14-28Z
slug: src-gamelauncher-app-mainwindow-xaml
---
# Critique: GameLauncher library window (MainWindow.xaml, Settings, GameDialog)

Method: dual-agent (A: design review of source + live screenshots on a 5,000-game test library · B: deterministic detector). Native WinUI 3 app; no browser overlay.

## Heuristic scores

| # | Heuristic | Score | Key issue |
|---|-----------|-------|-----------|
| 1 | Visibility of System Status | 3 | Launch, refresh and counts are visible; a cover tile gave no feedback under the pointer or when pressed |
| 2 | Match System / Real World | 3 | Plain, honest copy; "Remove" uses the trash glyph though it does not delete files |
| 3 | User Control and Freedom | 2 | Hide has no undo; the launch-failure bar offers no next step |
| 4 | Consistency and Standards | 3 | Card radius 6 is off the Windows scale (4/8); left edges of title, covers and command bar are ragged (24/29/37 epx) |
| 5 | Error Prevention | 3 | A not-installed tile can still be double-clicked into an error |
| 6 | Recognition Rather Than Recall | 3 | Add-game dialog shows every field at once; advanced fields are not tucked away |
| 7 | Flexibility and Efficiency | 2 | No Delete / F2 / F5 / Ctrl+N; in a narrow window the search collapses to an icon |
| 8 | Aesthetic and Minimalist Design | 3 | Clean and native; tile caption sits closer to the next row (13 epx) than to its own cover (10 epx) |
| 9 | Error Recovery | 3 | Errors are explained in place, but the launch-failure bar has no remedy action |
| 10 | Help and Documentation | 2 | Empty states teach; field errors are not linked to their fields (no DescribedBy); language change has no "Restart now" |
| **Total** | | **27/40** | **Acceptable (top of band)** |

## Design specificity verdict

LLM assessment: a clean WinUI Gallery assembly. Faithful to Windows (Mica, NavigationView, native acrylic menus, smoke behind dialogs, ControlElevationBorder on controls), honest copy, a lean tile. What is missing is the product's own moment: the cover grid is the whole product and it was inert under the pointer; nothing marks the grid as a game library rather than a file list.

Deterministic scan: 0 findings in project XAML/C#. 6 hits, all false positives, in build output `bin/**/Microsoft.UI.Xaml/Assets/map.html` (overused-font: arial). Detector ran in regex-only mode (parser modules missing); its CSS-oriented rules mostly do not apply to XAML.

## What works

- Native fidelity: real Mica, real acrylic menus (MenuFlyoutSystemBackdrop), native smoke, system accent and theme, high contrast handled.
- Copy: short, specific, in the user's terms ("Not played yet", "Takes effect after GameLauncher is restarted").
- Performance honesty: x:Phase covers, virtualized grid, 5,000 games scroll with 0 frames over 33 ms.

## Priority issues

- [P1] Cover tiles had no hover or press response. Why: the cover is the only target in the grid; without response the grid feels like a picture. Fix: lift 2 epx + scale 1.015 with a two-layer shadow and a brighter top edge on hover, 0.98 on press, by the Windows control curve and durations. Command: /impeccable animate.
- [P1] Search: in a narrow window it folds into the pane as an icon; Ctrl+F's tooltip appeared over the grid whenever the pointer rested on an empty spot. Fix: KeyboardAcceleratorPlacementTarget = SearchBox now; consider search in a TitleBar control. Command: /impeccable adapt.
- [P2] No undo for Hide; launch-failure bar has no action; not-installed tile double-clicks into an error; Remove uses the trash glyph. Command: /impeccable harden.
- [P2] Rows do not group: caption 10 epx from its cover, 13 epx from the next row; dialog shows all fields at once (put Advanced in an Expander); ExecutableBox path clips. Command: /impeccable layout.
- [P3] Ragged left edges (title 24 / covers 29 / command icons 37 epx); radius 6 off-scale. Command: /impeccable polish.

## Persona red flags

- Alex (power user): no Delete, F2, F5 or Ctrl+N on the grid; a staggered entrance that replays on every view or sort change would cost time (at 30 ms x 30 tiles, ~0.9 s): keep it short and capped; searching must not animate.
- Sam (accessibility): custom motion must follow Windows "Animation effects"; Hide gives no spoken confirmation; field errors lack DescribedBy.
- The author (830 rows of games): no jump to a letter; the window does not open on the last played game.

## Minor observations

- Closed InfoBars still take StackPanel Spacing=4 (32 epx gap above the grid).
- Library and Settings swap with a hard cut.
- Steam path casing differs between "Detected" and "Chosen by you".
- Settings mixes affordances (buttons, link-button, combo) without a pattern.
- Menu acrylic tint is correct and native.

## Questions to consider

- Should the window open on the last played game?
- Is a density switch (smaller covers) worth it for 800+ games?
- Which effects of the brief would an inbox Windows app actually ship, and which belong only to a game page the product does not have yet?
