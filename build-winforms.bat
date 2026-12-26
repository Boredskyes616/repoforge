@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo.
echo  RepoForge - Legacy WinForms build
echo  =================================
echo.

where dotnet >nul 2>nul
if errorlevel 1 (
  echo ERROR: .NET 8 SDK is required.
  echo Install it from https://dotnet.microsoft.com/download/dotnet/8.0
  exit /b 1
)

dotnet --version
if errorlevel 1 exit /b 1

dotnet publish "legacy\winforms\RepoForge\RepoForge.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -o "artifacts\RepoForge-WinForms"
if errorlevel 1 (
  echo.
  echo ERROR: WinForms publish failed.
  exit /b 1
)

echo.
echo BUILD SUCCEEDED.
echo Executable: "%CD%\artifacts\RepoForge-WinForms\RepoForge.exe"
echo.
exit /b 0
