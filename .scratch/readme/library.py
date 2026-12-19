# Makes the library that the README's pictures (docs/images) show: 28 made-up games, with the covers of covers.html.
#
#   python library.py <new folder in %TEMP%> [English | Russian]
#
# ../external-sources/check/seed.ps1 makes the folder, and refuses the launcher's own one; start.ps1 beside it starts the
# launcher there. No game, cover, studio or app id is real, so nothing of a real library is read, sent or shown. The
# covers are drawn by Chrome, without a window.
#
# The pictures are of the window at 1280 by 800, as WebP: two pixels are cut from each side, since the window's own border
# shows what is behind it, then the corners are cut round and a gray border is drawn. The theme follows Windows' own
# setting: the light picture is of a build with RequestedTheme = Light in App.xaml.cs and the title bar's
# PreferredTheme = Light in MainWindow.xaml.cs.
import datetime, pathlib, shutil, sqlite3, struct, subprocess, sys, time, urllib.parse

here, folder = pathlib.Path(__file__).resolve().parent, pathlib.Path(sys.argv[1])
language = sys.argv[2] if len(sys.argv) > 2 else "English"
A, S, R, C, RA, SP, I, AD, SI = 1, 2, 3, 4, 9, 18, 23, 25, 28  # Steam's genres: action, strategy, RPG, casual, racing...
# Name, studio, release, genres, hours played, days since the last launch (None: never played).
games = [
    ("The Last Ferry North", "Northern Pier", (2025, 11, 14), [AD, I], 17.2, 8),
    ("Dune Circuit", "Sandglass Motor Club", (2024, 5, 23), [RA, SP], 41.5, 1),
    ("Foxglove Detective", "Purple Raincoat", (2026, 3, 5), [AD, I], 12.6, 2),
    ("Cloudharbor", "Windmill Office", (2025, 6, 12), [SI, S], 88.1, 3),
    ("Hollow Station", "Airlock Nine", (2023, 10, 27), [A], 9.3, 4),
    ("The Clockmaker's Garden", "Second Hand Studio", (2024, 4, 18), [C, I], 6.4, 5),
    ("Copper Sky Express", "Viaduct Games", (2022, 9, 8), [SI], 53.8, 7),
    ("Magenta Coast", "Cassette Summer", (2021, 7, 15), [RA], 22.0, 8),
    ("Harbor of Salt", "Four Masts", (2024, 8, 29), [AD, R], 34.7, 9),
    ("Winter Signal", "Cold Relay", (2023, 1, 19), [AD, I, SI], 27.9, 11),
    ("Cinderdeep", "Kiln & Crown", (2022, 11, 10), [R, A], 112.4, 13),
    ("Pocket Comet", "Small Orbit", (2025, 2, 6), [A, C, I], 5.1, 14),
    ("Midnight Cartographer", "Contour Line", (2023, 6, 22), [AD, I], 14.8, 17),
    ("Moss & Iron", "Overgrown Works", (2024, 10, 3), [R, AD], 61.2, 19),
    ("Nine Lanterns", "Quiet Lake", (2022, 2, 1), [C, I], 4.2, 22),
    ("Hexgrove", "Six Sides", (2023, 9, 14), [S, I], 73.5, 24),
    ("Deep Blue Cargo", "Ballast", (2025, 3, 27), [SI, I], 19.6, 27),
    ("Kingdom of Kites", "Green Hill Friends", (2021, 5, 20), [C, AD], 3.3, 33),
    ("Starling Court", "Two Crowns", (2026, 1, 22), [S, C], 16.5, 38),
    ("Thornwood Rally", "Gravel Notes", (2020, 10, 15), [RA, SP], 47.0, 44),
    ("Orbit Keepers", "Long Burn", (2022, 6, 30), [S, SI], 95.3, 52),
    ("The Drowned Abbey", "Tidal Archive", (2021, 11, 25), [AD], 11.7, 61),
    ("Rustwater Flats", "Open Crane", (2023, 3, 9), [A, R], 29.4, 75),
    ("Vault of Echoes", "Ninth Arch", (2020, 2, 13), [R], 64.9, 96),
    ("Tidebreaker Isle", "Lighthouse Kids", (2019, 8, 1), [A, C], 8.8, 120),
    ("Red Basalt", "Column Six", (2025, 9, 18), [A], 0, None),
    ("Glasswater", "Plain Shapes", (2024, 1, 11), [C, I], 0, None),
    ("Folded Crown", "Paper Cut Lab", (2026, 5, 7), [S], 0, None),
]
favorites = ["The Last Ferry North", "The Clockmaker's Garden", "Harbor of Salt", "Winter Signal", "Moss & Iron"]  # the star hides no title on these
# The game whose page is shown: its evenings, as days ago and minutes, and what the store would say of it.
evenings = [(1, 142), (3, 95), (5, 128), (9, 160), (10, 205), (12, 118), (14, 92), (16, 75), (19, 130), (23, 190), (24, 165), (27, 88), (30, 240),
            (31, 175), (33, 110), (38, 96), (44, 145), (45, 132), (48, 85), (51, 210), (52, 185), (54, 60), (65, 120), (72, 150), (75, 70), (79, 105)]
about = {
    "english": "The last boat of the winter leaves at dusk, and you are all the crew it has. Take the old ferry up a frozen coast, one harbor at a time: read the weather, keep the engine alive, and decide who gets a cabin and who waits for spring.",
    "russian": "Последний паром этой зимы уходит в сумерках, и вся его команда — это вы. Ведите старое судно вдоль замёрзшего берега, от гавани к гавани: следите за погодой, берегите двигатель и решайте, кому достанется каюта, а кто останется ждать весны.",
}


def draw(name, file, width, height, more=""):
    chrome = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
    subprocess.run([chrome, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1", "--no-first-run", f"--user-data-dir={folder / 'chrome'}",
                    "--virtual-time-budget=4000", f"--window-size={width},{height}", f"--screenshot={file}", f"{(here / 'covers.html').as_uri()}?game={urllib.parse.quote(name)}{more}"],
                   check=True, capture_output=True, timeout=90)


check = here.parent / "external-sources" / "check"
subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(check / "seed.ps1"), str(folder)], check=True)

# The made-up Steam: these games in place of the five public ones that seed.ps1 put there.
steam = folder / "steam"
for manifest in (steam / "steamapps").glob("appmanifest_*.acf"):
    manifest.unlink()
shutil.rmtree(steam / "appcache" / "librarycache")
app_id = lambda at: 99000010 + at * 10  # no app of Steam's has such an id
for at, (name, *_) in enumerate(games):
    (steam / "steamapps" / f"appmanifest_{app_id(at)}.acf").write_text(
        f'"AppState"\n{{\n\t"appid"\t\t"{app_id(at)}"\n\t"name"\t\t"{name}"\n\t"StateFlags"\t\t"4"\n\t"installdir"\t\t"{app_id(at)}"\n}}\n', encoding="utf-8", newline="\n")
    pictures = steam / "appcache" / "librarycache" / str(app_id(at))
    pictures.mkdir(parents=True)
    draw(name, pictures / "cover.png", 600, 900)
    (pictures / "cover.png").rename(pictures / "library_600x900.jpg")  # the launcher goes by what is in a file
    if at == 0:
        draw(name, pictures / "hero.png", 1920, 620, "&hero")
        (pictures / "hero.png").rename(pictures / "library_hero.jpg")

# What Steam knows of them, in the layout of seed.cs's WriteAppCache.
keys = []


def key(name):
    if name not in keys:
        keys.append(name)
    return struct.pack("<i", keys.index(name))


block = lambda name, *values: b"\0" + key(name) + b"".join(values) + b"\x08"
text = lambda name, value: b"\x01" + key(name) + value.encode() + b"\0"
number = lambda name, value: b"\x02" + key(name) + struct.pack("<i", value)
entries = b""
for at, (name, studio, released, genres, *_) in enumerate(games):
    day = int(datetime.datetime(*released, 18, tzinfo=datetime.timezone.utc).timestamp())
    entry = bytes(60) + block("appinfo", block(
        "common", text("type", "Game"), block("genres", *[number(str(i), genre) for i, genre in enumerate(genres)]),
        block("associations", block("0", text("type", "developer"), text("name", studio))), number("steam_release_date", day))) + b"\x08"
    entries += struct.pack("<ii", app_id(at), len(entry)) + entry
entries += struct.pack("<i", 0)
(steam / "appcache" / "appinfo.vdf").write_bytes(
    struct.pack("<iiq", 0x07564429, 1, 16 + len(entries)) + entries + struct.pack("<i", len(keys)) + b"".join(name.encode() + b"\0" for name in keys))

# The library: the games with their hours, in place of seed.cs's four. The launcher takes the covers and the rest at its start.
db, now = sqlite3.connect(folder / "library.db"), time.time()
db.execute("delete from games")
for at, (name, _, _, _, hours, days) in enumerate(games):
    db.execute("insert into games(source, source_key, name, install_folder, favorite, imported_time, imported_last_played) values('Steam', ?, ?, ?, ?, ?, ?)",
               (str(app_id(at)), name, str(steam / "steamapps" / "common" / str(app_id(at))), name in favorites, int(hours * 3600000), None if days is None else int((now - days * 86400) * 1000)))
shown = db.execute("select id from games where name = ?", (games[0][0],)).fetchone()[0]
for days, minutes in evenings:
    start = datetime.datetime.combine(datetime.date.today() - datetime.timedelta(days=days), datetime.time(19, 20)).timestamp()
    db.execute("insert into sessions(game_id, started, last_seen, closed) values(?, ?, ?, 1)", (shown, int(start * 1000), int((start + minutes * 60) * 1000)))
db.executemany("insert into steam_descriptions(game_id, language, text) values(?, ?, ?)", [(shown, *told) for told in about.items()])
db.executemany("insert or replace into settings(key, value) values(?, ?)", [("language", language), ("sort", "LastPlayed")])
db.commit()
print(f"{folder}: {len(games)} made-up games. Start the launcher on it with {check / 'start.ps1'}")
