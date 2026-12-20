# Offline 1:1 YgoFoilUI preview: preview_grid.png + animated GIFs (no game launch).
# Optional: $env:YGO_PREVIEW_CARD = 'D:\path\to\card.jpg'
# Optional: $env:YGO_PYTHON = 'C:\path\to\python.exe'
$ErrorActionPreference = 'Stop'
$unity = 'D:\Unity\Hub\Editor\2021.3.45f2\Editor\Unity.exe'
$project = (Resolve-Path (Join-Path $PSScriptRoot '..\UnityFoilBuilder')).Path
$logs = Join-Path $PSScriptRoot '..\logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$log = Join-Path $logs 'unity-foil-preview.log'
$outGrid = Join-Path $PSScriptRoot '..\Previews\preview_grid.png'
$outGifs = Join-Path $PSScriptRoot '..\Previews\gifs'

if (-not (Test-Path $unity)) { throw "Unity not found: $unity" }

Write-Host "[DeepSpaceYGO] Exporting foil preview grid + GIFs..."
# NOTE: do NOT pass -nographics — offline foil preview needs a real GPU.
& $unity -batchmode -quit -force-d3d11 `
  -projectPath $project `
  -executeMethod DeepSpaceYGO.UnityFoilBuilder.YgoFoilPreviewExporter.ExportPreviewGrid `
  -logFile $log
$ec = $LASTEXITCODE
Write-Host "[DeepSpaceYGO] Unity exit=$ec"
Write-Host "[DeepSpaceYGO] Log: $log"
if (Test-Path $outGrid) {
  $i = Get-Item $outGrid
  Write-Host "[DeepSpaceYGO] Grid: $($i.FullName)  $($i.Length) bytes"
}
if (Test-Path $outGifs) {
  Get-ChildItem $outGifs -Filter *.gif | ForEach-Object {
    Write-Host "[DeepSpaceYGO] GIF: $($_.FullName)  $($_.Length) bytes"
  }
}
exit $ec
