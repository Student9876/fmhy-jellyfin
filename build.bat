@echo off
REM Build script for FMHY Free Movies Jellyfin 12.4 plugin (Windows)

set PROJECT_DIR=FmhyPlugin
set DIST_DIR=dist\FmhyPlugin
set ZIP_PATH=dist\FmhyPlugin.zip

echo === FMHY Free Movies Plugin Build Script ===
echo.

if exist dist rmdir /s /q dist

echo Publishing plugin...
dotnet publish "%PROJECT_DIR%\FmhyPlugin.csproj" -c Release -o "%DIST_DIR%"
if errorlevel 1 exit /b %errorlevel%

echo Copying meta.json...
copy /Y "%PROJECT_DIR%\meta.json" "%DIST_DIR%\meta.json" >nul

REM Keep server-provided assemblies and debug symbols out of the distributable.
del /Q "%DIST_DIR%\Jellyfin.*.dll" 2>nul
del /Q "%DIST_DIR%\*.pdb" 2>nul

echo Creating zip package (files at zip root)...
powershell -NoProfile -Command "Compress-Archive -Path '%DIST_DIR%\*' -DestinationPath '%ZIP_PATH%' -Force"

echo.
echo === Build Complete ===
echo Plugin files: %DIST_DIR%
echo Plugin package: %ZIP_PATH%
echo.
echo Install on Termux:
echo   mkdir -p ~/.local/share/jellyfin/plugins/FmhyPlugin
echo   cp %DIST_DIR%/* ~/.local/share/jellyfin/plugins/FmhyPlugin/
echo   chmod -R u+rwX,go+rX ~/.local/share/jellyfin/plugins/FmhyPlugin
echo   restart Jellyfin
