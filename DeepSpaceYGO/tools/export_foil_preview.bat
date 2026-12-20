@echo off
setlocal
REM Offline 1:1 YgoFoilUI preview: preview_grid.png + animated GIFs (no game launch).
REM Optional: set YGO_PREVIEW_CARD=D:\path\to\card.jpg
REM Optional: set YGO_PYTHON=C:\path\to\python.exe

set "UNITY=D:\Unity\Hub\Editor\2021.3.45f2\Editor\Unity.exe"
set "PROJECT=%~dp0..\UnityFoilBuilder"
set "LOG=%~dp0..\logs\unity-foil-preview.log"

if not exist "%UNITY%" (
  echo [ERROR] Unity not found: %UNITY%
  exit /b 1
)

if not exist "%~dp0..\logs" mkdir "%~dp0..\logs"

echo [DeepSpaceYGO] Exporting foil preview grid + GIFs...
REM NOTE: do NOT pass -nographics — offline foil preview needs a real GPU.
"%UNITY%" -batchmode -quit -force-d3d11 ^
  -projectPath "%PROJECT%" ^
  -executeMethod DeepSpaceYGO.UnityFoilBuilder.YgoFoilPreviewExporter.ExportPreviewGrid ^
  -logFile "%LOG%"

set "EC=%ERRORLEVEL%"
echo [DeepSpaceYGO] Unity exit=%EC%
echo [DeepSpaceYGO] Log: %LOG%
echo [DeepSpaceYGO] Grid: %~dp0..\Previews\preview_grid.png
echo [DeepSpaceYGO] GIFs: %~dp0..\Previews\gifs\
exit /b %EC%