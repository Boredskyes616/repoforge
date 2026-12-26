@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo.
echo  RepoForge - Native WinForms build
echo  =================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET 8 SDK is required.
  echo Install it from https://dotnet.microsoft.com/download/dotnet/8.0
  exit /b 1
)

echo [1/3] Checking .NET SDK...
dotnet --version
if errorlevel 1 exit /b 1

echo.
echo [2/3] Cleaning previous publish output...
if exist "artifacts\RepoForge" rmdir /s /q "artifacts\RepoForge"
if exist "artifacts\RepoForge" (
  echo ERROR: Could not clean artifacts\RepoForge. Close any running RepoForge instance and retry.
  exit /b 1
)

echo.
echo [3/3] Publishing native desktop application...
dotnet publish "RepoForge\RepoForge.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -o "artifacts\RepoForge"
if errorlevel 1 (
  echo.
  echo ERROR: Native WinForms publish failed.
  exit /b 1
)

if not exist "artifacts\RepoForge\RepoForge.exe" (
  echo.
  echo ERROR: Publish reported success, but RepoForge.exe was not created.
  exit /b 1
)

echo.
echo BUILD SUCCEEDED.
echo Executable: "%CD%\artifacts\RepoForge\RepoForge.exe"
echo Launching RepoForge...
echo.
start "" "%CD%\artifacts\RepoForge\RepoForge.exe"
exit /b 0
