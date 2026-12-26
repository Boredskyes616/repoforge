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

echo [1/2] Checking .NET SDK...
dotnet --version
if errorlevel 1 exit /b 1

echo.
echo [2/2] Publishing native desktop application...
dotnet publish "RepoForge\RepoForge.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -o "artifacts\RepoForge"
if errorlevel 1 (
  echo.
  echo ERROR: Native WinForms publish failed.
  exit /b 1
)

echo.
echo BUILD SUCCEEDED.
echo Executable: "%CD%\artifacts\RepoForge\RepoForge.exe"
echo.
exit /b 0
