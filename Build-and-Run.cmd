@echo off
setlocal
cd /d "%~dp0"
if not exist Lagoon.csproj (
  echo Extract the entire source ZIP before running this file.
  goto fail
)
where dotnet >nul 2>nul
if errorlevel 1 goto sdk
 dotnet --list-sdks | findstr /B /L "10." >nul
if errorlevel 1 goto sdk
 echo Testing Lagoon...
 dotnet test tests\Lagoon.Tests -c Release
if errorlevel 1 goto fail
 echo Publishing Lagoon...
 dotnet publish Lagoon.csproj -c Release -r win-x64 --self-contained true -o publish\Lagoon
if errorlevel 1 goto fail
 echo Publishing separate game launcher...
 dotnet publish launcher\LagoonLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish\launcher
if errorlevel 1 goto fail
copy /Y "publish\launcher\LagoonLauncher.exe" "publish\Lagoon\LagoonLauncher.exe" >nul
if errorlevel 1 goto fail
if not exist "publish\Lagoon\Lagoon.exe" goto fail
 echo Build complete: publish\Lagoon\Lagoon.exe
 echo Close any existing Lagoon instance before launching this build.
choice /C YN /M "Launch Lagoon now"
if errorlevel 2 exit /b 0
start "" "%CD%\publish\Lagoon\Lagoon.exe"
exit /b 0
:sdk
 echo .NET 10 SDK is required. Install it from Microsoft:
 echo https://dotnet.microsoft.com/download/dotnet/10.0
 echo Then reopen this file.
:fail
 echo Stopped. No new application was launched.
 pause
 exit /b 1
