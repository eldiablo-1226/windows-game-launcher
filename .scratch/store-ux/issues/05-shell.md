# 05 — The shell: title bar with search, and the labelled rail

Status: ready-for-agent
Blocked by: 01, 02
Spec: `.scratch/store-ux/spec.md` — acceptance criteria 1–6 (1 and 5 as amended), 21, 23, 24
Design: `.scratch/store-ux/design.md` — D2, D4 (with their spike pass criteria); step 3; spikes S

## What to build

The window's frame becomes the Store's: a 48 px title bar with the search centred in it, and an always-compact
rail with labels under icons.

- **Spikes first, throwaway, about an hour each:**
  - D2: does the Windows App SDK `TitleBar` control meet all of its pass criteria? If not, build design D2-B: a
    custom title area with passthrough regions.
  - D4: content-only `NavigationView` items at 108 px, with an own footer Settings item.

  Record both outcomes in Comments and in `design.md`'s Changelog.
- **Title bar:**
  - 48 px high, with the app's name and no icon (amendment 1);
  - the search box with `MaxWidth=800`, centred on the window; localized Back and pane-button tooltips;
  - Back is hidden in a wide window outside the game page, and visible but disabled in Minimal mode (amendment 2);
  - Back is enabled where `Navigation.IsBackEnabled = shown` is today, and its click goes where
    `Navigation_BackRequested` goes;
  - Alt+Left and the mouse's back button keep going back.
- **Rail:**
  - Library, Favorites, Recent, Steam and Manual at the top;
  - Hidden, then the own `SettingsNavItem`, at the bottom, with `IsSettingsVisible=False`;
  - no "Sources" header and no separator;
  - short EN and RU labels.
- **Every caller that changes with the rail**, listed in design step 3. Do not skip any; they keep compiling when
  they are wrong:
  - the `item.Content` casts;
  - the five `e.IsSettingsSelected` reads (`MainWindow.xaml.cs:43-45`, `:53-54`), replaced by one `settings`
    local;
  - `Navigation.SettingsItem` at `MainWindow.xaml.cs:67` and `:310`;
  - the `MenuItems`-only search at `MainWindow.xaml.cs:69-70`;
  - the 72 and 40 px clearances;
  - the `*NavItem.Content` x:Uid keys, which move to the label TextBlocks.
- **Search:**
  - it leaves the pane, and Ctrl+F follows it;
  - in a narrow window it folds into an icon button, and Ctrl+F opens it first.

## Acceptance criteria

- [ ] By hand at 1600 × 1000: the title bar drags everywhere except the search, Back and the pane button; the search
  takes clicks and typing. (AC 1)
- [ ] Ctrl+F puts focus in the search from the grid, the settings and the game page, in wide and narrow windows.
  (AC 2)
- [ ] The rail matches AC 3. The selected item shows the accent pill and the filled tile (AC 4), in light, dark and
  high contrast.
- [ ] Back: enabled on the game page, and it returns to the grid with focus on the game's tile. In a wide window it
  is hidden off the game page; in Minimal mode it is visible and disabled. Alt+Left and the mouse's back button
  work. (AC 5 as amended)
- [ ] A narrow window shows the hamburger and the search icon button. (AC 6)
- [ ] Settings:
  - searching while Settings shows, with Hidden as the last view, selects Hidden without an exception;
  - the empty library's "Open settings" link opens Settings;
  - the Settings item keeps its look and name through a resize and a Minimal round trip.
- [ ] Tab goes title bar → rail → content. Every rail item has a UIA name. Narrator reads the rail.
- [ ] Step M's measure, five runs, medians compared: the GPU pass rule (design step 4) holds against ticket 02's
  baseline on the integrated GPU. `first-frame-ms` ≤ 1000, and no UI-thread frame over 33 ms. The medians go in
  Comments.
- [ ] `dotnet test` passes; every new string is in EN and RU.

## Notes

- Integrated-GPU runs: the integrated-GPU build is always the copy in `.omc\igpu-build\` of the main checkout,
  `C:\Users\el-diablo\Documents\Projects\GameLauncher\.omc\igpu-build\` (gitignored; the first path
  `git worktree list` prints). Publish, replace that folder's content with the whole publish folder, and run
  `.omc\igpu-build\GameLauncher.exe`. The author sets "Power saving" for that exe path once, in Windows Settings →
  System → Display → Graphics; the setting is per exe path, so no other build has it. A run counts only when
  `gpu-share-AMD-Radeon(TM)-Graphics` is at least 90 for the passes compared; otherwise ask the author to check the
  setting. Runs from the ordinary publish folder use the default GPU (RX 9070 XT). See ticket 02's Comments.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched. Core does not change in this ticket.
- The connected cover flight and focus-on-return code (`ShowGame`, `GoBack`, `BackToGrid`) must keep working
  unchanged.
- The raised, rounded content layer is `NavigationView`'s default: check it, do not add it.

## Comments
