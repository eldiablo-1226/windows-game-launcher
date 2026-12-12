# Game page — design

Status: ready-for-agent

How the requirements in `spec.md` are met. Approved by the author on 2026-12-12; the tickets are in `issues/`.

## Layout

The page fills the content area, where the library view and the settings view are, under the same title bar and
beside the same navigation pane. One vertical scroller holds all of it.

```
┌────────────────────────────────────────────────────────────────────────┐
│ ░ cover tint: radial glow centred behind the cover, fading out by the  │
│ ░ bottom of the header; behind everything, moving at half the scroll ░ │
│                                                                        │
│   ┌──────────┐   Game name                         (title, 2 lines max)│
│   │          │   Steam · 12 h 30 min · Last played 3 days ago          │
│   │  cover   │                                                        │
│   │ 200×300  │   [ ▶  Play ]  [☆ Favorite] [Hide] [Remove]             │
│   │          │   Not installed: Play disabled, the reason beside it    │
│   │          │   (launch failure: an InfoBar here)                     │
│   └──────────┘                                                        │
│                                                                        │
│   Details                                    (manual games only)       │
│   ┌──────────────────────────────────────────────────────────────────┐ │
│   │ Name                                       [ Ancient Canyon     ] │ │
│   ├──────────────────────────────────────────────────────────────────┤ │
│   │ Cover                       [preview] [Choose…] [Use the icon]   │ │
│   ├──────────────────────────────────────────────────────────────────┤ │
│   │ Executable                  [ C:\Games\…\game.exe ] [Choose…]    │ │
│   ├──────────────────────────────────────────────────────────────────┤ │
│   │ Launch arguments                           [ -windowed         ] │ │
│   ├──────────────────────────────────────────────────────────────────┤ │
│   │ Working folder              [ (the executable's folder) ] [Choose…]│
│   └──────────────────────────────────────────────────────────────────┘ │
└────────────────────────────────────────────────────────────────────────┘
```

- Paddings and the left edge are the library view's (24 epx), so the cover lines up with where the view title was.
- The cover is 200 × 300 epx with `TileCornerRadius`, `TileStrokeBrush` and the far shadow of a raised tile at
  rest strength: the page's one element that stands above the layer.
- Name: `TitleLargeTextBlockStyle`, wrapping to two lines and then trimmed; heading level 1. The line under it is
  `BodyTextBlockStyle` in the secondary text colour: source, time played, last played, in the same words as the tile.
- Play is an accent button with the Play glyph; the other actions are standard buttons with icons and labels.
  Remove appears for manual games only. Favorite and Hide change label and icon with the state, as the menu does.
- Details: the same card rows the settings page uses (a title on the left, the control on the right, rows in one
  group), heading level 2. Shown for manual games only.
- A game with no cover shows a card of `CardBackgroundFillColorDefaultBrush` with the name, as the tile does; an
  icon cover is shown at its own size in the middle of the card.

## Structure

| Piece | Kind | Holds |
|---|---|---|
| `GamePage.xaml` / `.cs` | new `UserControl` in App, a third view beside `LibraryView` and `SettingsView` | the layout above; the field editing moved from `GameDialog`; double-click and back gestures |
| `CoverTint.cs` | new static class in App | the dominant colour of a cover file, cached |
| `LibraryViewModel` | changed | `Opened` (the game shown, or null), `Open(game)`, `Close()`; keeps `Opened` current after every change, and clears it when the game leaves the library |
| `Motion.cs` | changed | sets the connected animation service's duration and curve from the motion tokens; prepares and starts the cover's flight only with animation effects on |
| `MainWindow.xaml` / `.cs` | changed | item click on the grid, the Back button and gestures, swapping the views, scroll and focus restore; "Edit" leaves the context menu |
| `GameDialog` | changed | adding only: the editing branch goes |
| `App.xaml` | changed | tint tokens beside the elevation tokens |
| `Strings/*/Resources.resw` | changed | the page's strings, English and Russian |
| `PRODUCT.md`, `.scratch/launcher-v1/spec.md` | changed | a single click opens the game page; the page exists |

Core does not change. The page calls what the menu and the dialog call today: `Launch`, `SetFavorite`,
`SetHidden`, `RemoveGame`, `EditGame`.

## Opening and leaving

- The grid gets `IsItemClickEnabled`. `ItemClick` (a click, a tap, or Space on a focused tile) opens the page.
  `PreviewKeyDown` keeps taking Enter to launch, so Enter never reaches the item click. The grid's `DoubleTapped`
  handler goes: the page owns the second click.
- Opening: the tile is put at rest at once (no lifted cover left behind), its game becomes `Selected`, the grid's
  vertical offset is remembered, the grid prepares the connected animation on the cover card of the item
  (`PrepareConnectedAnimation("Cover", game, "CoverCard")`), `Opened` is set, the library view collapses and the
  page shows; the page's cover starts the animation once it is loaded. Focus goes to Play, or to the first action
  when Play is disabled.
- Double-click: the page notes when and where the opening press was. A press on the page within the system's
  double-click time (`GetDoubleClickTime`) and within the system's double-click rectangle (`SM_CXDOUBLECLK` ×
  `SM_CYDOUBLECLK`) of it launches the game, as Play would. Any later press is an ordinary press.
- Leaving: the Back button of the navigation pane (always visible; enabled only while the page shows — the author's decision of 2026-12-12, so that the menu button never slides under the pointer), Alt+Left, the
  mouse's back button, and the page's own end states (hidden, removed). The page prepares the animation on its
  cover; the library view shows, the grid's offset is put back without animation, the item is scrolled into view
  if it is not, and the grid starts the animation on that item; focus goes to its tile.
- Picking another item in the navigation pane, or searching, while the page shows closes it first, without the
  return flight.
- With animation effects off, nothing is prepared or started: the views swap at once.
- The connected animation service takes `MotionPage` (250 ms) and `MotionEase` as its duration and curve; forward
  uses the platform's default configuration (the cover lifts slightly in flight), back uses the direct one.

## Cover tint

- `CoverTint.Of(file)` returns the colour or none, from a cache keyed by the file's path and its last write time.
  On a miss it decodes the file at 32 × 48 pixels with the platform's bitmap decoder, off the interface thread.
- The colour: pixels are counted in 4-bit-per-channel buckets, leaving out those with low saturation or very low or
  very high value; the fullest bucket's pixels are averaged. No bucket left: no tint. A cover that is an icon is
  treated the same way.
- The header's background is a `RadialGradientBrush` from the colour at the token's opacity at its centre to
  transparent at its edge. Tokens: `CoverTintDark` and `CoverTintLight` (opacities), and none in high contrast,
  where the brush is not set at all.
- The page shows untinted first; when the colour arrives the background's opacity goes from 0 to 1 by
  `MotionPage` on the compositor, or at once with animation effects off.
- The tinted background sits in a `ParallaxView` bound to the page's scroller, shifting by half of what the page
  scrolls over the height of the header.

## Editing a manual game in place

- Each field holds the game's saved value. A text field saves when it loses focus or on Enter; a picker saves when
  a file or folder is picked; "Use the icon" saves at once. Saving calls `EditGame` with the saved values of every
  other field and the new value of this one.
- A refusal (`NameMissing`, `WorkingFolderNotFound`, `AlreadyInLibrary`) shows its existing message under the field
  it is about, is raised as a live region, keeps the saved value and leaves the typed text until it is corrected.
  Esc puts back the saved value and clears the message.
- A picture that cannot be read is not saved; the existing "cannot be read" bar of the dialog becomes the page's.
- After a saved change, `Opened` takes the game the library returned, so the header (name, cover, tint) follows.
- The executable is now editable for an existing game in one step: picking a file saves it.

## Accessibility

- The page is a landmark named by the game's name; the name is heading level 1, Details level 2.
- The cover image is named by the game's name; the tint and the parallax background are not in the tree.
- Tab order: Play, the actions, then the Details rows in order. Back is reachable from the pane as elsewhere.
- Every field error is linked to its field (`AutomationProperties.DescribedBy`) and announced.
- High contrast: no tint, no shadow, system colours on every edge.

## Motion and performance

- Only transforms and opacities move: the connected animation, the tint's fade-in.
- The grid is not unloaded while the page shows; it is collapsed, so coming back does not rebuild the library. The
  benchmark switch, which never opens a page, keeps its figures.
- Opening the page decodes one cover at 300 epx and one at 32 × 48 pixels; nothing else is loaded.

## Risks to check while building

- A collapsed grid may lose its scroll offset or its containers; if so, the library view stays in the tree with
  zero opacity and no hit testing while the page shows, instead of collapsing.
- The connected animation's source must be realized: the item is scrolled into view before the return flight
  starts, and the flight is dropped if it still is not.
- The tile's cover is decoded at 225 epx and the page's at 300: the flight shows the tile's snapshot scaled up for
  its 250 ms, then the sharper picture. If the swap is visible, the page's image is shown only once it has loaded.

## Tickets to come

1. Open and leave the page: item click and Space, Enter and double-click launch, Back and its gestures, scroll and
   focus restore; a plain header with cover, name, play information and Play.
2. The cover's flight both ways, through the motion tokens, off with animation effects off.
3. Actions on the page: favorite, hide, remove, not installed, launch failure.
4. Editing a manual game in place; "Edit" leaves the menu and `GameDialog` keeps adding only.
5. Cover tint and parallax.
6. Documents and the check pass: `PRODUCT.md`, the v1 spec, the benchmark before and after, the hand check in
   dark, light and high contrast, with animation effects on and off, at 100 % and 150 %.
