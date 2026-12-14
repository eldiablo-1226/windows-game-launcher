# Starts the published GameLauncher on a folder that seed.ps1 made, and on no other: every agent run of the app goes
# through here (.scratch/external-sources/design.md, "Agent runs of the app").
#
#   start.ps1 <folder> [arguments for GameLauncher]
#
# Refuses first, as text and before any call to the file system, GameLauncher's own data folder
# (%LOCALAPPDATA%\GameLauncher) and anything inside it, as Library.ChooseDataFolder does (N20). Then refuses a folder
# that has no library.db and seeded.txt in it. Then starts
# src\GameLauncher.App\bin\x64\Release\net10.0-windows10.0.22621.0\win-x64\publish\GameLauncher.exe
# --data-folder <folder> [arguments], the build of "dotnet publish GameLauncher.slnx -c Release -p:Platform=x64", and
# returns at once, saying the process id. Works in Windows PowerShell 5.1 and in PowerShell 7.
#
# No param block: one would make PowerShell read "--undo-schema-9" as a parameter of this script.

$ErrorActionPreference = 'Stop'

function Refuse([string]$why) {
    [Console]::Error.WriteLine("start.ps1 refused: $why")
    exit 1
}

if ($args.Count -lt 1) { Refuse 'name a data folder: start.ps1 <folder> [arguments]' }
$asked = [string]$args[0]
$arguments = @($args | Select-Object -Skip 1 | ForEach-Object { [string]$_ })

# --- As text, before anything touches the disk.

# A letter, a colon and a separator, as the launcher takes: anything else is relative to where this was started from,
# or a network or device path, which may be the own folder by another name.
if ($asked -notmatch '^[A-Za-z]:[\\/]') { Refuse "not a full path on a drive: $asked" }
# A short name ("GAMELA~1") may be the own folder by another name, and making it a full path would ask the disk.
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
# The launcher takes the first --data-folder it is given, which is this one; another would only confuse a reader.
if ($arguments -contains '--data-folder') { Refuse 'the arguments name another --data-folder' }

# --- Now the disk.

if (-not (Test-Path -LiteralPath (Join-Path $folder 'library.db') -PathType Leaf) -or
    -not (Test-Path -LiteralPath (Join-Path $folder 'seeded.txt') -PathType Leaf)) {
    Refuse "not a folder seed.ps1 made (no library.db and seeded.txt): $folder"
}

$repository = [IO.Path]::GetFullPath([IO.Path]::Combine($PSScriptRoot, '..', '..', '..'))
$exe = [IO.Path]::Combine($repository, 'src', 'GameLauncher.App', 'bin', 'x64', 'Release',
    'net10.0-windows10.0.22621.0', 'win-x64', 'publish', 'GameLauncher.exe')
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) {
    Refuse "no published launcher at $exe; run: dotnet publish GameLauncher.slnx -c Release -p:Platform=x64"
}

# Each argument quoted as Windows splits a command line (CommandLineToArgvW): Windows PowerShell 5.1 has no
# ProcessStartInfo.ArgumentList.
function Quote([string]$argument) {
    if ($argument -ne '' -and $argument -notmatch '[\s"]') { return $argument }
    $argument = $argument -replace '(\\*)"', '$1$1\"'
    $argument = $argument -replace '(\\+)$', '$1$1'
    return '"' + $argument + '"'
}
$line = (@('--data-folder', $folder) + $arguments | ForEach-Object { Quote $_ }) -join ' '
$process = Start-Process -FilePath $exe -ArgumentList $line -PassThru
Write-Output "Started GameLauncher, process $($process.Id): $line"
