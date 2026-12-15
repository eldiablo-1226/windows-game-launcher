# Makes a data folder an agent may start GameLauncher on: a made-up Steam of public games and four games added by hand,
# so that no real Steam library, app id or game name is read, sent anywhere or shown (.scratch/external-sources/
# design.md, "Agent runs of the app").
#
#   seed.ps1 <folder>
#
# Refuses, in this order:
#   - GameLauncher's own data folder (%LOCALAPPDATA%\GameLauncher) and anything inside it, compared as text before any
#     call to the file system, as Library.ChooseDataFolder does (N20); with it a path that is not a full path on a
#     drive, and one with a short name (~), which may be that folder by another name;
#   - a folder outside $env:TEMP or C:\Temp\gl-*, and one inside the repository;
#   - a folder that exists, and one reached through a junction or a link.
# Then makes <folder>\steam: steamapps\libraryfolders.vdf and the manifests of apps 620 (Portal 2), 220 (Half-Life 2),
# 570 (Dota 2), 730 (Counter-Strike 2) and 440 (Team Fortress 2), in the format of the benchmark's made-up Steam;
# their covers and heroes by make-covers.ps1; then, by seed.cs, the five's genres, developer and release dates in
# appcache\appinfo.vdf, as the Steam store shows them, and the library. It writes seeded.txt last.
# Works in Windows PowerShell 5.1 and in PowerShell 7. Deletes nothing, ever: a folder left half made is refused by
# start.ps1 and by this script, and is deleted by hand.

$ErrorActionPreference = 'Stop'

function Refuse([string]$why) {
    [Console]::Error.WriteLine("seed.ps1 refused: $why")
    exit 1
}

if ($args.Count -ne 1) { Refuse 'name the folder to make: seed.ps1 <folder>' }
$asked = [string]$args[0]

# --- As text, before anything touches the disk.

if ($asked -notmatch '^[A-Za-z]:[\\/]') { Refuse "not a full path on a drive: $asked" }
if ($asked.Contains('~')) { Refuse "a short name (~) may hide GameLauncher's own folder: $asked" }
try { $folder = [IO.Path]::GetFullPath($asked).TrimEnd('\') } catch { Refuse "not a path: $asked" }

$own = @(
    [IO.Path]::Combine([Environment]::GetFolderPath('LocalApplicationData'), 'GameLauncher'),
    [IO.Path]::Combine([string]$env:LOCALAPPDATA, 'GameLauncher')
)
foreach ($forbidden in $own) {
    if ($forbidden -notmatch '^[A-Za-z]:\\') { continue } # an empty LOCALAPPDATA names nothing
    if (($folder + '\').StartsWith($forbidden.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        Refuse "this is GameLauncher's own data folder or inside it, which agents never use: $folder"
    }
}

function Test-Inside([string]$path, [string]$root) {
    return ($path + '\').StartsWith($root.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -and
        $path.Length -gt $root.TrimEnd('\').Length
}
$temp = [string]$env:TEMP
if ($temp -notmatch '^[A-Za-z]:\\' -or $temp.Contains('~')) { Refuse "TEMP is not a plain full path: $temp" }
$temp = [IO.Path]::GetFullPath($temp)
if (-not (Test-Inside $folder $temp) -and $folder -notmatch '^C:\\Temp\\gl-[^\\]+$') {
    Refuse "not inside $temp or C:\Temp\gl-*: $folder"
}
$repository = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..', '..', '..'))
if ((Test-Inside $folder $repository) -or $folder -ieq $repository) { Refuse "inside the repository: $folder" }

# --- Now the disk.

if (Test-Path -LiteralPath $folder) { Refuse "it exists; seed.ps1 makes a new folder: $folder" }
for ($above = [IO.Path]::GetDirectoryName($folder); $above; $above = [IO.Path]::GetDirectoryName($above)) {
    if ((Test-Path -LiteralPath $above) -and
        ((Get-Item -LiteralPath $above -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Refuse "it would be reached through a junction or a link, $above"
    }
}

# The made-up Steam: its list of library folders, with itself as the only one, and one manifest per app, installed.
$steam = [IO.Path]::Combine($folder, 'steam')
$apps = [IO.Path]::Combine($steam, 'steamapps')
[IO.Directory]::CreateDirectory($apps) | Out-Null
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText([IO.Path]::Combine($apps, 'libraryfolders.vdf'),
    "`"libraryfolders`"`n{`n`t`"0`"`n`t{`n`t`t`"path`"`t`t`"$($steam.Replace('\', '\\'))`"`n`t}`n}`n", $utf8)
$games = [ordered]@{
    '620' = 'Portal 2'
    '220' = 'Half-Life 2'
    '570' = 'Dota 2'
    '730' = 'Counter-Strike 2'
    '440' = 'Team Fortress 2'
}
foreach ($id in $games.Keys) {
    [IO.File]::WriteAllText([IO.Path]::Combine($apps, "appmanifest_$id.acf"),
        "`"AppState`"`n{`n`t`"appid`"`t`t`"$id`"`n`t`"name`"`t`t`"$($games[$id])`"`n`t`"StateFlags`"`t`t`"4`"`n`t`"installdir`"`t`t`"$($games[$id])`"`n}`n", $utf8)
}

& powershell.exe -NoProfile -ExecutionPolicy Bypass -File ([IO.Path]::Combine($PSScriptRoot, 'make-covers.ps1')) $steam @($games.Keys)
if ($LASTEXITCODE -ne 0) { Refuse "make-covers.ps1 failed ($LASTEXITCODE); $folder is left half made" }

Push-Location $PSScriptRoot
try {
    & dotnet run seed.cs -- $folder
    if ($LASTEXITCODE -ne 0) { Refuse "seed.cs failed ($LASTEXITCODE); $folder is left half made" }
}
finally {
    Pop-Location
}
Write-Output "seed.ps1: $folder is seeded. Start the launcher on it with start.ps1 $folder"
