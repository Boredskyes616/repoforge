@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo.
echo  RepoForge - Portable Windows build
echo  ==================================

where dotnet >nul 2>nul
if errorlevel 1 (
    echo ERROR: .NET 8 SDK is required.
    echo Install it from https://dotnet.microsoft.com/download/dotnet/8.0
    pause
    exit /b 1
)

echo.
echo [1/3] Checking .NET SDK...
dotnet --version
if errorlevel 1 goto :failed

echo.
echo [2/3] Restoring dependencies...
dotnet restore "RepoForge\RepoForge.csproj" -r win-x64
if errorlevel 1 goto :failed

echo.
echo [3/3] Publishing portable x64 application...
if exist "artifacts\RepoForge" rmdir /s /q "artifacts\RepoForge"
dotnet publish "RepoForge\RepoForge.csproj" -c Release -r win-x64 --self-contained true --no-restore ^
    -p:PublishSingleFile=true ^
    -p:EnableCompressionInSingleFile=true ^
    -p:IncludeNativeLibrariesForSelfExtract=false ^
    -p:SatelliteResourceLanguages=en ^
    -p:DebugType=None ^
    -p:DebugSymbols=false ^
    -o "artifacts\RepoForge"
if errorlevel 1 goto :failed

echo.
echo BUILD SUCCEEDED
echo Application: "%CD%\artifacts\RepoForge\RepoForge.exe"
echo.
pause
exit /b 0

:failed
echo.
echo BUILD FAILED. Review the error above.
pause
exit /b 1
