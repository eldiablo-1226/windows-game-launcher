# 08 — Covers for manually added games

Status: done
Blocked by: 01
Spec: `.scratch/launcher-v1/spec.md` — user stories 4, 23, 24

## What to build

A manually added game looks at home in the grid.

- Core: a manual game's cover is the image the player chose, copied into the data folder; when none was
  chosen, the executable's icon is extracted and stored; when that fails too, the game has no cover and the
  interface shows the placeholder.
- App: a cover picker in the Add game dialog. The grid shows covers with the technique from the prototype —
  one bitmap per realized tile, decoded at display size, with phased loading (text first, cover next). The
  snippet is in the spec.

## Acceptance criteria

- [x] Test: a game added with an image has a cover file inside the data folder, and it survives deleting the original image.
- [x] Test: a game added without an image gets a cover taken from its executable's icon.
- [x] Test: a game whose executable has no icon has no cover and still queries normally.
- [x] By hand: chosen covers and icon covers render in the grid, and scrolling stays smooth. *(Seen on the published build; the scrolling was measured in a scripted scroll, not felt by hand — see Comments.)*

## Notes

- Ground rules: behaviour tests go through the Core library interface only; every user-visible string goes into both the English and Russian resources.

## Comments

### 2026-12-11 — implemented on branch `feat/08-manual-covers`

**What exists now**

- Core's public surface: `Game` grew `Cover` (the cover file inside the data folder, or null) and `CoverIsIcon`;
  `AddManualGame(executablePath, name, coverImage = null)` takes the picture the player chose.
- A manual game's cover is made once, when the game is added, and is one of three:
  - the chosen picture, copied as it is to `<data folder>\covers\<game id><extension>`;
  - with no picture, or one that cannot be used: the largest picture of the executable's icon, stored as an icon
    file with that one picture in it, `covers\<game id>.ico`;
  - with no icon either: nothing, and the interface shows the placeholder.
  Whatever goes wrong with the picture or the icon costs that cover and nothing else: the game is added, and one
  line in the log names the file and the reason.
- Schema version 4 adds `cover` (the file's name alone; the folder is the data folder's) and `cover_is_icon` to
  `games`.
- `src/GameLauncher.Core/Pictures.cs`, no new dependency:
  - A picture is accepted only after Windows has decoded all of it, through the Windows Imaging Component — the
    decoders WinUI shows pictures with, so what is accepted can be shown, in any format Windows knows. The calls are
    generated COM interop, which is why Core now has `AllowUnsafeBlocks`. Limits before any decoding: 64 MB a file,
    16,384 pixels a side.
  - The icon is read out of the executable's resources by hand (`System.Reflection.PortableExecutable` for the
    headers): the first icon of the file, which is the one Explorer shows, and of its pictures the largest, at equal
    size the one with more colours. Nothing of the executable is loaded or run. The icon is then decoded like any
    picture before it is kept.
- App, Add game dialog: under the name, a preview in the shape of a tile (cropped as the tile will crop it), "Choose
  image" (the system file picker; `.png .jpg .jpeg .bmp .webp`), "Remove", and the hint "Without an image, the
  game's icon is used." A file that turns out not to be a picture is dropped as the choice and a warning bar says
  "This file cannot be shown as a cover."
- App, grid: every tile is a card with one of three on it.
  - A picture fills the card and is cropped around its middle (`UniformToFill`, centred), with the card's rounded
    corners.
  - An icon sits in the middle of the card's own surface at its own size, 96 units at most, scaled down only: a
    256-pixel icon is sharp, a 32-pixel one stays small rather than being blown up.
  - A game with neither keeps the placeholder, its name. That is every Steam game until ticket 09.
  One `BitmapImage` per realized tile, made by `x:Bind` functions in `LibraryViewModel`, decoded at the tile's size
  in layout units, in `x:Phase="1"` (text first, cover next).
- The card has a one-unit stroke now (`CardStrokeColorDefaultBrush`), on all three kinds of tile and on the
  dialog's preview: in the light theme the card's fill alone barely stands out from the page.
- Six new strings, in `Strings/en-US` and `Strings/ru-RU`.
- `dotnet build`, `dotnet test` (58 tests: the 44 from before and 14 for covers) and `dotnet publish -c Release`, all
  with `-p:Platform=x64`, pass with no warnings.

**Tests behind the acceptance criteria** (`tests/GameLauncher.Tests/CoverTests.cs`, through the Core interface, real
SQLite in a temporary folder; the pictures and the executables are made by the tests: PNG files written byte by byte,
and a copy of the test assembly given an icon with the Windows resource-update functions)

- with an image — `A_game_added_with_an_image_has_a_cover_file_inside_the_data_folder_and_it_survives_deleting_the_original_image`
  (also after a reopen)
- without an image — `A_game_added_without_an_image_gets_a_cover_taken_from_its_executables_icon` (an icon of 32, 256
  and 48 pixels: the cover is the 256 one) and `An_icon_that_announces_more_pictures_than_it_holds_still_gives_the_cover`
- no icon — `A_game_whose_executable_has_no_icon_has_no_cover_and_still_queries_normally` (three cases: an executable
  without an icon, a file that is no executable, a file that is not there; also checks the log)
- beyond the criteria:
  - `A_picture_that_cannot_be_shown_does_not_keep_the_game_from_being_added` (six cases: text under a picture's name,
    cut off in its header, cut off after its header, empty, not there, wider than any cover; the game gets its icon
    and the log says why)
  - `A_picture_is_told_by_its_content_whatever_its_file_is_called`
  - `An_executable_that_is_already_in_the_library_keeps_the_cover_it_has`
  - the migration test in `LibraryTests.cs` now also checks that a game from an older library has no cover.
- Each rule was seen failing once: nine deliberate breaks of `Pictures.cs` and `Library.cs` (pixels not decoded, no
  size limit, first picture instead of the largest, a strict icon list, the picture not checked, the original used
  instead of a copy, the icon never looked for, a failed cover stopping the add, the cover not saved with the game)
  each made the cover tests that should notice fail, and nothing else.

**Checked by hand on the published build** (state read through UI Automation, tiles looked at in screenshots; display
at 150 %, Windows in English and dark)

- Most of it on a *check build*: the same sources, copied outside the repository and published with the data folder
  taken from an environment variable, no Steam, and launching switched off. Its library: 821 generated games — 452
  with a picture cover (generated 600×900 JPEGs plus one each of landscape, square, very tall, transparent PNG, 4K
  JPEG and BMP), 75 with an icon cover (real executables of Windows and of installed programs), 294 with none.
- Grid, dark: picture covers fill the tile with rounded corners; pictures drawn with marked edges show that a wide
  one loses the same amount left and right and a tall one the same top and bottom; a transparent picture shows the
  card behind it; icons are centred and sharp; small icons stay small; placeholders show the name.
- Grid, light (the check build forced to the light theme): the three kinds of tile read, and with the stroke the
  placeholder and icon cards have an edge.
- The dialog, driven through its buttons and the real file pickers: the executable picker offers `*.exe`, the picture
  picker the five picture types; a wide picture from a folder named `odd #1 %20 folder` is previewed, cropped as the
  tile crops it, and Remove becomes enabled; Remove clears it; a text file named `.png` brings up the warning bar and
  is not kept; choosing again closes the bar; Add puts the tile with its cover at the end of the grid at once (the
  picture was a PNG named `.jpg`). A game added without a picture gets its icon; one whose executable has no icon
  gets the placeholder and a line in the log; the same executable a second time gives "This game is already in the
  library."
- Scrolling, measured inside the check build: the whole grid of 821 games (22,204 px) end to end, a new position every
  frame, at 2,000, 4,000 (twice) and 8,000 px/s. Interface-thread frames: median 6.2 ms, longest 14.2 ms, none over
  33 ms in any run. Bitmaps made: 112 before the scroll and 415 during it, 527 in all, which is one per tile with a
  cover. Private memory after the scroll 213–223 MB. (The prototype on 5,000 covers: longest frame 13 ms.)
- Adding itself: 4 ms a game on average with a picture, 17 ms for the 4K one.
- The icon reader against 1,733 real executables (System32 and Program Files, read only): 525 covers, 367 of them
  from a 256-pixel picture; never a cover where Windows shows none; nothing thrown past the library; slowest file
  32 ms once the disk cache was warm (1.5 s for one file on the first, cold run).
- The real published build, on the agent's test library, with no click on any tile: the window was up after 0.3 s
  with the 16 tiles as before; the library was migrated to version 4 and `library.v3.db` appeared; a game added
  through the dialog with a picture and one without show a picture cover and an icon cover, also after a restart;
  no crash marker. Both languages of the new strings are in the published `GameLauncher.pri`.

**Left for a human to check**

- Add one of your own games with a cover picture you actually use, and one without: how the cover and the icon look
  next to each other, and whether the icon tile reads as "a game without a cover" rather than as something broken.
- Scroll a library with covers by hand: wheel, touchpad, dragging the scroll bar. The numbers above are from a
  scripted scroll.
- Start the published `GameLauncher.exe` normally: the real library is migrated to version 4 on that first start
  (the old one is kept as `library.v3.db`).
- The light theme as Windows sets it, and switching the theme while the window is open; a display scale other than
  150 %. The light theme was only forced inside the check build.
- Russian strings on screen: the Cover section of the dialog and the warning bar.
- Formats beyond the ones tried (PNG, JPEG, BMP on screen; WebP in a test only): a real WebP cover, and a picture of
  some tens of megabytes.

**Decided here — veto freely**

- An icon cover is a second kind of cover, not a small portrait: `Game.CoverIsIcon` tells the interface, which then
  does not stretch or crop it. The icon is shown at 96 units at most.
- The chosen picture is kept as chosen, at its full size, and decoded at tile size whenever its tile comes into view
  (marked `ponytail:` in `Library.cs`). Storing a copy scaled to the tile would make big pictures cheaper to show;
  the measurements gave no reason to.
- Covers are files named by the game's id in one `covers` folder; the database holds the name.
- The picture is decoded at the tile's height (`DecodePixelHeight`), not its width as in the spec's snippet: the
  tile is filled over its height, so a wide picture decoded by width would come out too small and be blown up.
- A picture is refused over 64 MB or 16,384 pixels a side. The picker offers PNG, JPEG, BMP and WebP; Core accepts
  whatever Windows can decode and goes by the content, not by the file's name.
- A picture that was cut off after its header: BMP and WebP are refused; JPEG, PNG and GIF are accepted, because
  Windows' own decoders show such a file as far as it goes, and the cover then looks the way any viewer shows it.
- A picture that is refused is replaced by the icon without a message on screen (the log has the reason). The
  dialog's preview catches the common case, a file that is no picture, before Add; what it cannot catch is a picture
  over the limits, or a file that disappears between choosing and adding.
- No preview of the icon in the dialog: the preview shows a neutral symbol and the hint says the icon will be used.
- When the largest picture of an icon cannot be decoded, the game has no cover; the next size down is not tried. Met
  once in 1,733 files: the stub `calc.exe` in System32 has a greyscale 256-pixel PNG that Windows' icon decoder
  refuses.
- System programs that keep their icon in a separate `.mun` file (Task Manager and about 15 others) get no cover:
  the mechanism is Windows' own and games do not use it.
- Adding the same executable again changes nothing, the cover included, and no file is written.
- The card stroke on every tile, as above.
- The cover is made outside the library's lock, so a large picture does not hold up the session writes of running
  games.

**Not done, for later tickets**

- Changing or removing a cover later is ticket 12 (edit and remove). Two things it must mind: cover files are named
  by game id, and WinUI caches bitmaps by address, so a new picture should get a new file name; and removing a game
  should delete its cover file. Nothing deletes cover files today.
- Steam covers are ticket 09. `cover` and `cover_is_icon` are there for it, and the tile needs no change: a Steam
  cover is a picture cover.
- A cover file that has gone missing from the data folder shows an empty card, not the name placeholder: the tile
  does not listen for a picture that fails to load.
- The agent's test library now holds two more manual games, "Cover from a picture (test)" and "Cover from an icon
  (test)". Their executables are in a temporary folder and neither is meant to be launched.
