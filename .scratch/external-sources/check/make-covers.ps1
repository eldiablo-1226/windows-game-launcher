# Makes a made-up Steam's library pictures, so that a start asks Valve's CDN nothing for its games.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File make-covers.ps1 <steam folder> <app id>...
#
# Windows PowerShell 5.1, with System.Drawing. For each app id, in <steam folder>\appcache\librarycache\<id>\, the paths
# the launcher reads Steam's own pictures from (Steam.cs WithCover, Library.cs InSteamsCache): a 600x900
# library_600x900.jpg (the cover) and a 1920x620 library_hero.jpg (the hero), each a plain colour with the id drawn on
# it. Writes nothing else. seed.ps1 runs it.

$ErrorActionPreference = 'Stop'
if ($args.Count -lt 2) {
    [Console]::Error.WriteLine('make-covers.ps1 <steam folder> <app id>...')
    exit 2
}
$steam = [string]$args[0]
$ids = @($args | Select-Object -Skip 1 | ForEach-Object { [string]$_ })
foreach ($id in $ids) {
    if ($id -notmatch '^[0-9]{1,10}$') {
        [Console]::Error.WriteLine("make-covers.ps1: not an app id: $id")
        exit 2
    }
}

Add-Type -AssemblyName System.Drawing

# One colour per id, from a few that keep white text legible.
$colours = @('#7A3B2E', '#2E5E7A', '#3B7A2E', '#6A2E7A', '#7A6A2E', '#2E7A6A', '#7A2E4F', '#44507A')

function Write-Picture([string]$file, [int]$width, [int]$height, [string]$id) {
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $font = New-Object System.Drawing.Font 'Segoe UI', ([single]($height / 6)), ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    try {
        $graphics.Clear([System.Drawing.ColorTranslator]::FromHtml($colours[[long]$id % $colours.Count]))
        $graphics.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
        $format.Alignment = [System.Drawing.StringAlignment]::Center
        $format.LineAlignment = [System.Drawing.StringAlignment]::Center
        $graphics.DrawString($id, $font, [System.Drawing.Brushes]::White,
            (New-Object System.Drawing.RectangleF 0, 0, $width, $height), $format)
        $bitmap.Save($file, [System.Drawing.Imaging.ImageFormat]::Jpeg)
    }
    finally {
        $format.Dispose()
        $font.Dispose()
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}

foreach ($id in $ids) {
    $folder = [IO.Path]::Combine($steam, 'appcache', 'librarycache', $id)
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    Write-Picture ([IO.Path]::Combine($folder, 'library_600x900.jpg')) 600 900 $id
    Write-Picture ([IO.Path]::Combine($folder, 'library_hero.jpg')) 1920 620 $id
}
Write-Output "make-covers.ps1: a cover and a hero for $($ids.Count) app(s) in $steam\appcache\librarycache"
