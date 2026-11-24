@echo off
rem Builds RDP Doorbell and runs the tests
setlocal
cd /d "%~dp0"
dotnet build mk.rdp.doorbell.sln -c Release --nologo -v q || exit /b 1
dotnet test tests\mk.rdp.doorbell.tests -c Release --no-build --nologo -v q || exit /b 1
