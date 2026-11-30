@echo off
rem Builds the installer and update packages for RDP Doorbell into .\releases
rem
rem   release.cmd 0.0.1
rem   release.cmd 0.0.4-dev.1    (a -dev version goes on the win-dev channel)
rem
rem Output: releases\RdpDoorbell-win.msi (machine-wide), the update packages and the feed file.
rem This only builds locally. To publish a release, push a version tag (see .github\workflows\release.yml).
setlocal
cd /d "%~dp0"
if "%~1"=="" (
  echo usage: release.cmd ^<version^>
  exit /b 1
)
set VERSION=%~1
set CHANNEL=win
echo %VERSION% | find "-dev" >nul && set CHANNEL=win-dev

dotnet tool restore || exit /b 1
if exist publish rmdir /s /q publish
dotnet publish src\mk.rdp.doorbell.desktop -c Release -r win-x64 --self-contained -o publish -p:Version=%VERSION% --nologo -v q || exit /b 1
dotnet vpk pack --packId RdpDoorbell --packVersion %VERSION% --packDir publish --mainExe RdpDoorbell.exe ^
  --packTitle "RDP Doorbell" --packAuthors "Mike Knights" --icon src\mk.rdp.doorbell.desktop\app.ico ^
  --runtime win-x64 --msi --instLocation PerMachine --channel %CHANNEL% --outputDir releases || exit /b 1
rem only the machine-wide MSI is offered: a portable copy or a per-user Setup.exe can't run the service safely
del /q releases\RdpDoorbell-%CHANNEL%-Portable.zip releases\RdpDoorbell-%CHANNEL%-Setup.exe 2>nul
echo.
echo Done: %~dp0releases
