param([string]$OutputDir = "$PSScriptRoot\obj\pack-proof")
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$source = "$PSScriptRoot\backups\pack-sources-060"
$boxes = @(
    (152,67,173,348), (153,68,184,345), (152,68,173,349), (154,67,171,346),
    (149,63,180,361), (145,50,190,379), (151,62,177,356), (80,40,924,1861)
)
$hashes = Get-Content "$source\SHA256.txt"
$dest = (New-Item -ItemType Directory -Force "$OutputDir\packs").FullName
for($i=0;$i -lt 8;$i++){
    $name = 'pack_{0:D2}.png' -f ($i+1)
    $path = Join-Path $source $name
    if ("$((Get-FileHash $path).Hash)  $name" -ne $hashes[$i]) {throw "Recheck crop for $name"}
    $x,$y,$w,$h = $boxes[$i]
    $b = [Drawing.Bitmap]::new($path)
    $result = [Drawing.Bitmap]::new($w,$h)
    $g = [Drawing.Graphics]::FromImage($result)
    try {
        # Native pixels only. Opaque backing for the transparent hanging hole and margins of 08.
        $g.Clear([Drawing.Color]::White)
        $g.DrawImage($b, [Drawing.Rectangle]::new(0,0,$w,$h), $x, $y, $w, $h, [Drawing.GraphicsUnit]::Pixel)
        $result.Save("$dest\$name",[Drawing.Imaging.ImageFormat]::Png)
    } finally { $g.Dispose(); $result.Dispose(); $b.Dispose() }
}
Copy-Item "$dest\pack_01.png" "$OutputDir\booster_pack.png" -Force

