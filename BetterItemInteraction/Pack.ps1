$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csproj = Join-Path $root 'BetterItemInteraction.csproj'
$manifestText = Get-Content -Raw -LiteralPath (Join-Path $root 'manifest.xml')
if ($manifestText -notmatch '<ModVersion>([^<]+)</ModVersion>') { throw 'manifest.xml missing ModVersion' }
$version = $Matches[1]
$gameDir = if ($env:PROBABLY_STOLEN_DIR) { $env:PROBABLY_STOLEN_DIR } else { 'F:\SteamLibrary\steamapps\common\Probably Stolen' }

dotnet build $csproj -c Release -p:GameDir="$gameDir"
if ($LASTEXITCODE -ne 0) { throw 'BetterItemInteraction build failed.' }

$dll = Join-Path $root 'bin\Release\netstandard2.1\BetterItemInteraction.dll'
if (!(Test-Path -LiteralPath $dll)) { throw "Missing build output: $dll" }

$stage = Join-Path $root "releases\BetterItemInteraction-$version"
$zip = Join-Path $root "releases\BetterItemInteraction-$version.zip"
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -LiteralPath $dll -Destination $stage -Force
Copy-Item -LiteralPath (Join-Path $root 'manifest.xml') -Destination $stage -Force
Copy-Item -LiteralPath (Join-Path $root 'README.zh-CN.md') -Destination $stage -Force
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
Write-Host "Packed $stage"
Write-Host "Packed $zip"
