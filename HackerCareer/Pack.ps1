$ErrorActionPreference = 'Stop'
[xml]$manifest = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'manifest.xml')
$version = $manifest.Manifest.ModVersion
$install = Join-Path $PSScriptRoot 'dist\CyberwareManufacturer\HackerCareer'
$release = Join-Path $PSScriptRoot 'release'
$dll = Join-Path $PSScriptRoot 'bin\Release\netstandard2.1\CyberwareManufacturer.dll'
if (!(Test-Path -LiteralPath $dll)) { throw 'Run dotnet build -c Release first.' }
$items = Join-Path $install 'Textures\Items'
New-Item -ItemType Directory -Path $install, $items, $release -Force | Out-Null
Copy-Item -LiteralPath $dll -Destination $install -Force
foreach ($name in @('manifest.xml', 'Localization', 'README.zh-CN.md')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $install -Recurse -Force
}
foreach ($name in @('arm', 'chip', 'manufacturer', 'unlock_terminal', 'unlock_terminal_legacy',
    'card', 'cooler', 'disk', 'disk_personal', 'disk_business', 'disk_military', 'rack', 'terminal')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Textures\Items\$name.png") -Destination $items -Force
}
Compress-Archive -LiteralPath $install -DestinationPath (Join-Path $release "CyberwareManufacturer-$version.zip") -Force
