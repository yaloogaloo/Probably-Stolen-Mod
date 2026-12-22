param([string]$Unity='D:\Unity\Hub\Editor\2021.3.45f2\Editor\Unity.exe')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$project=Join-Path $root 'obj/FoilUnity'
$log=Join-Path $root 'logs/foil-build.log'
New-Item "$project/Assets/Editor","$project/Assets/Foil","$project/Packages","$project/ProjectSettings","$root/logs","$root/Bundles" -ItemType Directory -Force|Out-Null
'{"dependencies":{"com.unity.modules.assetbundle":"1.0.0","com.unity.modules.imageconversion":"1.0.0","com.unity.modules.ui":"1.0.0"}}'|Set-Content "$project/Packages/manifest.json" -Encoding ASCII
'm_EditorVersion: 2021.3.45f2'|Set-Content "$project/ProjectSettings/ProjectVersion.txt" -Encoding ASCII
Copy-Item "$PSScriptRoot/img/*.png","$PSScriptRoot/PtcgFoilUI.shader" "$project/Assets/Foil/"
Copy-Item "$root/FoilTilt.cs" "$project/Assets/Editor/FoilTilt.cs"
Copy-Item "$PSScriptRoot/BuildFoil.cs.txt" "$project/Assets/Editor/BuildFoil.cs"
$process=Start-Process -FilePath $Unity -ArgumentList ('-batchmode -quit -projectPath "' + $project + '" -buildTarget Win64 -executeMethod BuildFoil.Build -logFile "'+$log+'"') -Wait -PassThru -WindowStyle Hidden
if($process.ExitCode -or !(Select-String 'Shader error = 0' $log) -or (Select-String 'Shader error in' $log)){throw "Foil build failed: $log"}
Copy-Item "$project/Out/ptcg_foil.bundle" "$root/Bundles/"
Select-String 'Rank=|Shader error =|bundle material=' $log
