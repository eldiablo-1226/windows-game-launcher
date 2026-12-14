# 05 — The shell: title bar with search, and the labelled rail

Status: done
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
  - the search box with `MaxWidth=532`, centred on the window; localized Back and pane-button tooltips;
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

- [x] By hand at 1600 × 1000: the title bar drags everywhere except the search, Back and the pane button; the search
  takes clicks and typing. (AC 1)
  *(Real mouse drags moved the window from the bar's empty parts and not from the search; Windows' hit test says
  caption there and client over the search, Back and the menu button; a click and typing filtered the grid. See
  Comments.)*
- [x] Ctrl+F puts focus in the search from the grid, the settings and the game page, in wide and narrow windows.
  (AC 2) *(All six, read through UI Automation; in a narrow window it unfolds the search first.)*
- [x] The rail matches AC 3. The selected item shows the accent pill and the filled tile (AC 4), in light, dark and
  high contrast. *(Screenshots in all three; the rail is 108 epx with no wide pane at 2560 epx.)*
- [x] Back: enabled on the game page, and it returns to the grid with focus on the game's tile. In a wide window it
  is hidden off the game page; in Minimal mode it is visible and disabled. Alt+Left and the mouse's back button
  work. (AC 5 as amended) *(Each case seen through UI Automation, the focus back on the tile after all three ways
  back.)*
- [x] A narrow window shows the hamburger and the search icon button. (AC 6) *(Screenshot at 600 × 1000 epx.)*
- [x] Settings:
  - searching while Settings shows, with Hidden as the last view, selects Hidden without an exception;
  - the empty library's "Open settings" link opens Settings;
  - the Settings item keeps its look and name through a resize and a Minimal round trip.
  *(All three seen; no crash log written. The link was checked on an emptied copy of the test library.)*
- [ ] Tab goes title bar → rail → content. Every rail item has a UIA name. Narrator reads the rail.
  *(Tab order and the names were read through UI Automation, the source Narrator reads; nobody listened to Narrator.
  See Comments.)*
- [x] Step M's measure, five runs, medians compared: the GPU pass rule (design step 4) holds against ticket 02's
  baseline on the default GPU (RX 9070 XT). `first-frame-ms` ≤ 1000, and no UI-thread frame over 33 ms. The medians
  go in Comments. *(At 160 Hz, `main` at `cc04f96`: scroll 0.205 ms per frame against a limit of 0.251, hover 0.170
  against 0.203; first frame 381–391 ms; no frame over 33 ms in any pass of any run. See Comments.)*
- [x] `dotnet test` passes; every new string is in EN and RU. *(272 passed.)*

## Notes

- GPU runs: on the default GPU, the AMD Radeon RX 9070 XT, alone. The author declined to set "Power saving"
  (2026-12-13), so there are no integrated-GPU runs and no `.omc\igpu-build\` copy; run the ordinary publish folder.
  The `gpu-share-*` keys stay in the output as information. A run counts only with the display on: first check that
  one `--benchmark` run's frame intervals are about 6.25 ms (160 Hz), not 31 ms. See ticket 02's Comments.
- Ground rules: every run of the app by an agent uses `--data-folder` with a temporary folder, or the benchmark
  switches. `%LOCALAPPDATA%\GameLauncher` is never touched. Core does not change in this ticket.
- The connected cover flight and focus-on-return code (`ShowGame`, `GoBack`, `BackToGrid`) must keep working
  unchanged.
- The raised, rounded content layer is `NavigationView`'s default: check it, do not add it.

## Comments

### 2026-12-13 — implemented on branch `store-ux/05-shell`

The window has the Store's frame: a 48 epx title bar of the app's own with the search centred on the window, and a
108 epx rail with labels under icons. Checked on the Release build; Core is unchanged; 272 tests, green. The GPU
check waits for ticket 02's integrated-GPU baseline.

**Spike outcomes** (both throwaway, reverted; also in `design.md`'s Changelog)

- **D2: A fails, B built.** The `TitleBar` control, with the `AutoSuggestBox` (`MaxWidth=800`) as its content, set as
  the window's title bar, in Russian at 1600 × 1000 epx:
  - the box came out 96 epx wide, its desired width, centred in the control's content column: its middle 32 epx
    left of the window's;
  - the caption buttons stayed 46 × 32 epx;
  - Back and the toggle have fixed English tooltips in the template (`generic.xaml:23426-23427`), though their UIA
    names were localized ("Назад", "Переключить способ навигации");
  - Back's visibility and enabled state can be set (`IsBackButtonVisible`, `IsBackButtonEnabled`).
- **D4: A passes every criterion.** Content-only items in a 108 epx `NavigationView`, with an own footer
  `SettingsNavItem`:
  - the label sits under the icon; the selected item shows the accent pill and the selected fill;
  - the Settings item matches the others, and keeps its look and its name "Settings" through a resize to 600 epx,
    the pane opened in Minimal mode, and back;
  - at 2560 epx the rail stays 108 epx; under 641 epx it folds behind the title bar's hamburger;
  - Down moves Library → Favorites → Recent; every item has its UIA name.
- **Found on the way.** A content-only item selected in markup (`IsSelected="True"`) stops the app at start with
  `COMException 0x80040111`, "ClassFactory cannot supply requested class", naming `LimitedAccessFeatures`, raised from
  native code with no managed frame. An icon on the item, or a string as its content, avoids it. Selecting the item
  from code once the window has loaded works; that is what the app does.

**What exists now**

- **Title bar** (`MainWindow.xaml`, `TitleBarArea`): a 48 epx row holding Back, the menu button and the name on the
  left (`TitleStart`), the search, and the narrow window's search button.
  - Back and the menu button use the system's own title-bar button styles (`TitleBarBackButtonStyle`,
    `TitleBarPaneToggleButtonStyle`). Names and tooltips are localized: "Back", "Navigation"; «Назад», «Навигация».
  - The caption buttons are 48 epx high (`PreferredHeightOption = Tall`).
  - `UpdateTitleBar` gives the search equal side margins: the wider of the bar's start and the caption buttons, plus
    16 epx. So it is centred on the window, at most 800 epx wide, and clear of both sides.
  - The same method gives Windows the passthrough regions (`InputNonClientPointerSource`): Back, the menu button, the
    search and the search button, whichever are shown. It runs when any of them, the bar or its start changes size,
    and when the scale changes (`XamlRoot.Changed`).
- **Back** (`UpdateBack`): enabled while a game's page shows. In a wide window it is there only then; in Minimal mode
  always. Its click is `GoBack`. Alt+Left and the mouse's back button are as they were. `Navigation_BackRequested`
  and the pane's own Back are gone.
- **Narrow window** (Minimal mode, under 641 epx): the menu button opens the rail over the content. The search folds
  behind a magnifier button. The button or Ctrl+F unfolds it, hiding the name to give it room, until the keyboard
  leaves it (`ShowSearch`).
  - The design's `AdaptiveTrigger` on the window's root did not apply: at 600 epx the box stayed. The fold follows
    the rail's `DisplayMode` instead, at the same 641 epx.
- **Rail:** `OpenPaneLength` and `CompactPaneLength` 108, `ExpandedModeThresholdWidth` 100000,
  `IsSettingsVisible=False`, the pane's own Back and toggle off.
  - Library, Favorites, Recent, Steam and Manual are at the top; Hidden and `SettingsNavItem` are at the foot.
    There is no header and no separator.
  - Each item is an icon (20 epx) over a caption label. The panel is moved 8 epx left, by the icon column the
    control keeps for an item without an icon.
  - Labels: Library, Favorites, Recent, Steam, Manual, Hidden, Settings; Библиотека, Избранное, Недавние, Steam,
    Вручную, Скрытые, Параметры. The UIA names are the full ones (Manual is "Added manually").
- **Callers:**
  - The view title comes from `ViewTitle_<tag>` in the resources; the full names stay there.
  - One `settings` local, `ReferenceEquals(e.SelectedItemContainer, SettingsNavItem)`, replaces the five
    `IsSettingsSelected` reads.
  - `SettingsNavItem` replaces `Navigation.SettingsItem` in both places.
  - The search from Settings looks in `MenuItems` and `FooterMenuItems`.
  - The 72 and 40 px clearances and `PageMargin` are gone.
  - The `*NavItem.Content` and `SourcesHeader.Content` keys gave way to `*NavItem` names and `*NavLabel.Text`.
- **Search:** out of the pane, in the title bar; Ctrl+F (`FocusSearch`) no longer opens the pane. The connected
  flight and focus-on-return code (`ShowGame`, `GoBack`, `BackToGrid`) is unchanged but for `UpdateBack`.
- **The raised, rounded content layer** is `NavigationView`'s default, seen in the wide screenshots.

**How it was checked**

- The data: a copy of the 5,000-game test library in a temporary folder, its Steam folder pointed at the copy's
  made-up Steam. The app was started with `--data-folder` on that copy, in English unless said.
- The build: Release, window 2400 × 1500 px at 150 % (1600 × 1000 epx); narrow is 900 × 1500 px (600 × 1000 epx).
- A PowerShell script sent real mouse and keyboard input, read UI Automation, asked Windows' hit test (`WM_NCHITTEST`
  at the point) and took screenshots (`PrintWindow`, kept outside the repository).
- Only page opening was used on games (Space on a tile); nothing was launched.

| Done | Seen |
|---|---|
| Hit test along the bar, wide | caption (2) left of the search and right of it; client (1) over the search; with a page open, client over Back |
| Real drags, wide | from the empty bar left of the search and right of it: the window moved with the pointer (197, 100 and −153, 80 px); from the search: did not move |
| Click on the search, type "Ae" | focus in the box, its text "Ae", "Games: 1"; cleared: 5,000; Enter: focus on the first tile |
| Ctrl+F from the grid, Settings and a game's page, wide | focus in "Search games" each time |
| Ctrl+F from the grid, Settings (opened through the hamburger) and a game's page, narrow | the box unfolds (398 px wide, centred, the name hidden) with the focus in it each time; Tab out folds it back to the button |
| Hit test, narrow | client over Back (disabled), the menu button, the search button and the unfolded box; caption where the folded box was |
| Search box geometry | wide: 800 epx wide (600–1800 px of 2400), its middle on the window's; caption buttons 48 × 48 epx |
| Back, wide | absent off the page; on a page, shown and enabled. Back's click, Alt+Left and the mouse's back button each returned to the grid, with the focus on the game's tile, and Back gone |
| Back, narrow | shown and disabled off the page, enabled on it; its click returned to the grid |
| Tab, wide, from the search | the selected rail item (Library), the foot's item (Hidden), then the content (Add game). With a page open: Back, the search, the rail. Shift+Tab goes back the same way |
| Rail UIA names, English and Russian | Library, Favorites, Recent, Steam, Added manually, Hidden, Settings; Библиотека, Избранное, Недавние, Steam, Добавленные вручную, Скрытые, Параметры. Every item 100 × 64 epx, Settings too |
| Tooltips (hovered) | Back, Navigation, Search; Назад, Навигация, Поиск. Back has none while disabled |
| Hidden, then Settings, then a letter typed in the search | Hidden selected, its title shown, no exception and no crash log |
| An emptied copy of the library (no games, a Steam folder that does not exist), the link "Choose the Steam folder in Settings" clicked | Settings selected and shown, focus on "Choose the Steam folder" |
| Settings item through 600 epx, the pane opened, Settings chosen there, back to 1600 epx | named "Settings", selected, with the pill and fill the others get |
| Screenshots, dark, light (app mode switched and put back) and high contrast (turned on and off) | accent pill and filled tile on the selected item in all three; in high contrast a cyan fill with a dark pill, the label on the system's backplate |

Screenshots:
- 1600 × 1000: `C:\Users\el-diablo\AppData\Local\Temp\claude\s\516710597540\scratchpad\shots\en-library-1600x1000.png`
  and `ru-library-1600x1000.png`.
- Narrow: `en-narrow-600x1000.png`, `ru-narrow-600x1000.png` and `c3-narrow-search.png`.
- Themes: `light-library.png`, `hc-settings.png`.

**Benchmark, for information** (not the GPU check)

Five rounds of `--benchmark`. The builds were this branch's published Release build and the one in
`.omc\baseline-build\` (main at `4077f9c`), alternating, their order swapped each round. All runs were on the default
GPU (RX 9070 XT, 100 % share). Every run got a frame every 31.0 ms, the 32 Hz clock of ticket 02's runs with the
monitor off: as there, a cost under some 25 ms per frame would not show.

Median, with the worst in brackets:

| | first frame, ms | longest frame, ms | frames over 33 ms | hover: longest, ms | hover: over 33 ms | GPU ms per frame (scroll / hover) |
|---|---|---|---|---|---|---|
| before | 381 (393) | 31.9 (32.3) | 0 (0) | 36.6 (46.8) | 1 (1) | 0.690 / 0.769 |
| after | 393 (735) | 31.7 (31.8) | 0 (0) | 46.1 (46.6) | 1 (2) | 0.688 / 0.776 |

- The 735 ms is the first run of the freshly copied build; the other four are 388–398.
- The hover pass's one or two frames of 46 ms are in both builds: a frame that missed one tick of that clock.
- The looking pass: 46.9 ms longest, median 12 frames over 33 ms after; 46.8 ms and 11 before. Ticket 02 saw the
  same there.
- Memory after the scroll: 380 MB after, 379 MB before.
- The published build's version string still says `4077f9c`: it was published before the commit.

**Left over**

- The GPU box: step M's measure on the integrated GPU against ticket 02's integrated baseline, which does not exist
  yet. Status stays `ready-for-agent`.
- Narrator was not listened to; it would speak aloud on this machine. A person can check it in a minute: with
  Narrator on (Ctrl+Win+Enter), Tab to the rail and press Down. Expect each item read by its name ("Library", …,
  "Added manually") as a list item, and "selected" on the current one.
- A change of display scale was not tried: there is one display, and the system scale was left alone. The regions
  are recomputed on `XamlRoot.Changed`, as the minimum size already was.
- Not tried: resizing to narrow while typing in the box (the code keeps it unfolded until the keyboard leaves it),
  and a window that starts narrow (the app starts at the system's default size).

### 2026-12-13 — the rail is 72 epx, on branch `store-ux/05-rail-width`

The author found the rail too wide, in a wide window and in the narrow window's pane. The 108 was a misread. The
Store's UIA dump (`.omc/research/microsoft-store/01-home.uia.txt`) gives physical pixels at 150 %: its caption buttons
are 69 × 48, the standard 46 epx × 1.5. So its rail items, 108 × 93 there, are 72 × 62 epx, and its rail is 72 epx
wide. The 108 was those physical pixels read as epx.

The search box's `MaxWidth="800"` came from the same misread: the Store's search is 798 physical px, about 532 epx.
It is unchanged here; the author has not asked for it.

**What changed** (`MainWindow.xaml`)

- `OpenPaneLength` and `CompactPaneLength` are 72: the rail, and the pane the menu button opens in a narrow window.
- An item is 62 epx high and its fill 64 × 58 epx, as the Store's. The item's panel (`RailItem`) has a padding of 10
  above and 8 below (was 12 and 12) and 6 between icon and label (was 4). The icon stays 20 epx. The −8 margin for
  the control's icon column stays.
- The labels (`RailLabel`) are 10.5 epx, about the Store's size as measured in its capture; a caption is 12. At 12,
  «Библиотека» is 64.7 epx wide, more than the 64 epx fill; at 10.5 it is 57.3 epx. No label is trimmed, and none
  was shortened.
- `NavigationViewItemContentPresenterMargin` is `0,0,-14,0` in the rail's resources. In the open pane of a narrow
  window, the control gives an item's content a margin of 4 and 8 epx and keeps 14 epx on the right for a chevron.
  At 108 that put the content 9 epx left of the item's centre; at 72 it would have left the label 38 epx. Now the
  content has the item's whole width and is centred on it, in the rail and in the open pane alike.

**How it was checked**

- The data: the copy of the 5,000-game test library in a temporary folder, with `--data-folder`.
- The build: Release, window 2400 × 1500 px at 150 % (1600 × 1000 epx); narrow 900 × 1500 px (600 × 1000 epx).
- A PowerShell script read UI Automation and took screenshots (`PrintWindow`).

| Done | Seen |
|---|---|
| Items, wide, EN and RU | each fill 96 × 87 px (64 × 58 epx), one every 93 px (62 epx): the Store's 108 × 93 items. Before: 150 × 96 px, one every 102 px |
| Labels, wide (their ink in the screenshots) | EN 44–64 px wide, RU 44–86 px; «Библиотека» 86 px in the 96 px fill, 5 px from its left edge and 6 from its right. Each centred on its item within 1 epx, no ellipsis |
| Narrow, pane open, EN and RU | the pane 72 epx wide; the same items and labels, centred within 1 epx |
| Where the content starts | the rail's edge at x = 120 px, the content layer from 121: the same pixels as in the Store's capture. The view's title is 24 epx after the rail (157 px; 211 before) |
| Title bar's left part | unchanged: the name at 35 px in a wide window; Back at 17, the menu button at 83, the name at 167 in a narrow one, as with the 108 rail |
| Selected item, dark and light (app mode switched and put back) | pill and fill inside the rail, on Library and on Settings |
| Side by side with `01-home.png` | the same rail width, item height, fill and icon size; the labels about the Store's size, where the Store puts them within 1 epx |
| `dotnet test GameLauncher.slnx -p:Platform=x64` | 272 passed |

Screenshots, in `C:\Users\el-diablo\AppData\Local\Temp\claude\s\516710597540\scratchpad\shots\`:
- 1600 × 1000: `rail72-en-library-1600x1000.png`, `rail72-ru-library-1600x1000.png`; beside the Store's,
  `rail72-compare-store-en-ru.png`.
- Narrow with the pane open: `rail72-en-narrow-pane-open.png`, `rail72-ru-narrow-pane-open.png`; together,
  `rail72-compare-narrow-en-ru.png`.
- Themes: `rail72-dark-library-selected.png`, `rail72-light-library-selected.png`, the same with Settings selected,
  and `rail72-themes-selected.png`.
- The 108 rail, for comparison: `before108-library-1600x1000.png`, `before108-narrow-pane-open.png`.

**Still unlike the Store** (not asked, not changed)

- The first item starts about 5 epx lower than the Store's, as it did with the 108 rail: space the control keeps above
  its items.
- The Store draws its unselected icons and labels grey, and shows the selected item's icon alone, filled in the accent
  colour, without its label.

### 2026-12-13 — the search box is 532 epx wide, as the Store's
The author asked for the Store's width: `MaxWidth="532"` (the Store's 798 physical px at 150 %), centred on the window as before. Checked on a screenshot at 1600 × 1000 epx.

### 2026-12-13 — the GPU check at 160 Hz, and the "←" in the narrow title bar, on branch `store-ux/02-baseline`

The GPU box is ticked: the GPU pass rule holds on the default GPU, the RX 9070 XT, which alone decides since the
author declined integrated-GPU runs (2026-12-13). The "←" of an earlier screenshot was a style used before this
ticket's commit; the build on `main` shows the magnifier. Only the Narrator box is left, for the author: Status
`ready-for-human`.

**The GPU check**

- The builds: `main` at `cc04f96` (this ticket with the 72 epx rail and the 532 epx search), published with
  `dotnet publish GameLauncher.slnx -c Release -p:Platform=x64` and run from the ordinary publish folder; against
  `.omc\baseline-build\` (`4077f9c`, ticket 02's baseline build).
- The runs: five of each switch per build, alternating, in the same series as ticket 02's baseline and with its
  conditions: monitor on, every run's frame median 6.2–6.3 ms (160 Hz), 100.0 % of the GPU time on the RX 9070 XT
  (see ticket 02's Comments). All ended `ok` with 0.

Median (spread, max − min), ms of GPU time per frame:

| Pass | baseline | limit: median + spread + 20 % | after | verdict |
|---|---|---|---|---|
| Scroll | 0.202 (0.009) | 0.251 | 0.205 (0.007) | pass |
| Hover | 0.163 (0.007) | 0.203 | 0.170 (0.012) | pass |
| Looking (not judged) | 0.228 (0.012) | 0.286 | 0.223 (0.020) | — |

- Under 4.2 ms: yes; the highest run was 0.208 in the scroll and 0.176 in the hover pass.
- `first-frame-ms`: 384 (381–391) against the baseline's 370 (365–376), under 1,000: 14 ms later, more than either
  build's spread (11 and 10): the new title bar and rail cost about that much at start. `--benchmark-steam`: 346 (344–351) against
  337 (330–341), 9 ms later. Well within the budget.
- No UI-thread frame over 33 ms in any of the after build's runs, in any pass. Longest frames, the worst run: scroll
  19.3 ms, looking 29.4, hover 19.7; `--benchmark-steam` 18.9.
- For information:
  - frames in 8 s: scroll 1,276, looking 1,132, hover 1,264, Steam scroll 1,278; the baseline 1,277, 1,144, 1,264,
    1,278;
  - covers asked for: 954 in the scroll against 848 (9 to 8), likely one more column of tiles beside the narrower
    rail;
  - memory at the end 317 MB against 306;
  - the long look of ticket 02 did not come up in the after build: one look took 26.8 ms (26.4–27.8) at the longest.

**The "←" at the right of the narrow title bar**

- Seen in `c3-narrow.png` and `c3-narrow-pane.png` (scratchpad `shots\`, 03:54), in place of the search's
  magnifier, with the pane open and closed. `en-narrow-600x1000.png`, 03:55, has the magnifier.
- Cause: the session's own transcript shows that at that moment `SearchButton` had
  `Style="{StaticResource TitleBarBackButtonStyle}"` with `Content="&#xE721;"`. That style's template draws a fixed
  `AnimatedIcon`, the back arrow (`generic.xaml`, `TitleBarBackButtonStyle`), and ignores the content. At 03:54:50,
  after those screenshots, the button got `SubtleButtonStyle`, `Width="40"` and a `FontIcon` with `&#xE721;`, which
  is what `4c4a504` committed.
- Checked on `main` at `cc04f96`, at 900 × 1500 px (600 × 1000 epx), through UI Automation (no pointer moves), the
  title bar's right part captured after each step (`arrow.ps1`):
  - started wide, made narrow: pane closed, opened, closed again;
  - a game's page opened and left in the wide window, then narrow: pane closed, open, closed;
  - a page opened and left in the narrow window, then the pane opened;
  - wide again, then narrow.

  The magnifier in every narrow state, at 610, 4 (60 × 66 px), and no "←" anywhere but Back on the left. Not a bug
  on `main`; nothing changed.
- Crops: `C:\Users\el-diablo\AppData\Local\Temp\claude\s\516710597540\scratchpad\arrow\sheet-main.png`. The whole
  narrow window with the pane open on this code: `shots\rail72-search532-narrow-pane-open.png`.
- Found on the way, not changed (not asked): a window made narrow while the keyboard focus is on a rail item unfolds
  the search. Read through UI Automation: narrow, the pane opened and closed with the menu button (focus on the
  menu button); wide, where the menu button goes and the focus moves to Library; narrow again, where the rail folds
  away and the focus lands in "Search games", so the box unfolds and the name hides, as it does whenever the search
  holds the focus. A click on a rail item leaves the focus there, so a mouse user who picks a view and then narrows
  the window may meet it too (not tried with the mouse). For a later ticket, if wanted.

### 2026-12-14 — closed at the author's request

The author asked to close every store-ux ticket. The boxes still unticked here were not checked, and this ticket is
closed without them: Narrator, the keyboard at 100 % scale with Windows' animation effects off, and the frame boxes
that the light verification rule (ticket 10's Comments) replaced.
