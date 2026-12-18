param([string]$OutputPath = (Join-Path $PSScriptRoot 'workshop_cover.png'))

<# Image generation prompt for workshop_cover_art.png:
Design a finished square 1024 by 1024 Steam Workshop cover image for a Probably Stolen cyberpunk pixel-art mod. High quality handcrafted 32-bit pixel art, crisp step edges and selective dithering, no photographic/3D look. Layout: near-black blue-green industrial background with subtle quiet geometry and a restrained retro terminal bezel. Top 23% completely quiet and very dark for big centered heading and subtitle. Centerpiece occupying about 58% width: a single heavy futuristic stash chest, front three-quarter view, squat rectangular, beveled armored frame, flared upper corners, dark front compartment/panel with a visible latch and intensely bright jade cyan edge lighting, centered and silhouette-clear, faint grounded shadow. This is a game inventory item made into cover art, not a tiny sprite scaled up. Near the lower third show exactly three discrete terminal nodes connected to the chest by tidy teal right-angle circuit paths, positioned left, center, right, with their labels to be composited later. Keep the bottom 12% clean and dark for a short caption. Teal and mint contrast, charcoal and muted slate, minimal and punchy at 128 pixels. No characters, no other crates, no magenta. Draw absolutely no text, numbers, characters, watermarks, or fake lettering anywhere. The requested Chinese and English copy will be added in production as a separate editable typesetting layer.
#>

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$ffmpeg = (Get-Command ffmpeg -CommandType Application).Source
$composite = Join-Path ([IO.Path]::GetTempPath()) ("shared-chest-cover-" + [guid]::NewGuid() + ".png")

$art = [Drawing.Image]::FromFile((Join-Path $PSScriptRoot 'workshop_cover_art.png'))
$cover = [Drawing.Bitmap]::new(1024, 1024, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
$graphics = [Drawing.Graphics]::FromImage($cover)
$graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$layout = [Drawing.StringFormat]::new()
$layout.Alignment = [Drawing.StringAlignment]::Center
$layout.LineAlignment = [Drawing.StringAlignment]::Center

function Write-CoverText($Value, $Typeface, $Size, $Color, $CenterX, $CenterY, $Width) {
    $font = [Drawing.Font]::new($Typeface, $Size, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
    $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($Color))
    try {
        $box = [Drawing.RectangleF]::new($CenterX - $Width / 2, $CenterY - $Size, $Width, $Size * 2)
        $graphics.DrawString($Value, $font, $brush, $box, $layout)
    } finally {
        $brush.Dispose()
        $font.Dispose()
    }
}

try {
    $graphics.DrawImage($art, 0, 0, 1024, 1024)
    Write-CoverText '共享储物箱' 'Microsoft YaHei' 112 '#E8FFF7' 512 122 940
    Write-CoverText 'Shared Storage Chest' 'Bahnschrift' 47 '#78E9D5' 512 215 940
    Write-CoverText '存档 A' 'Microsoft YaHei' 44 '#C9FFF0' 185 808 190
    Write-CoverText '存档 B' 'Microsoft YaHei' 44 '#C9FFF0' 512 808 190
    Write-CoverText '存档 C' 'Microsoft YaHei' 44 '#C9FFF0' 839 808 190
    Write-CoverText '跨存档共享物品' 'Microsoft YaHei' 51 '#D3FFF3' 512 941 940
    $cover.Save($composite, [Drawing.Imaging.ImageFormat]::Png)
    & $ffmpeg -hide_banner -loglevel error -y -i $composite -vf 'split[a][b];[a]palettegen=max_colors=256:reserve_transparent=0[p];[b][p]paletteuse=dither=none' -compression_level 9 -frames:v 1 $OutputPath
    if ($LASTEXITCODE -ne 0) { throw "Could not export the indexed PNG." }
} finally {
    $layout.Dispose()
    $graphics.Dispose()
    $cover.Dispose()
    $art.Dispose()
    if (Test-Path -LiteralPath $composite) { Remove-Item -LiteralPath $composite }
}
