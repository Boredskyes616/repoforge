@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>nul || (echo .NET 8 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/8.0 & pause & exit /b 1)
dotnet --version
if errorlevel 1 exit /b 1
dotnet publish "RepoForge\RepoForge.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -o "artifacts\RepoForge"
if errorlevel 1 (echo Build failed. & pause & exit /b 1)
echo.
echo RepoForge built: "%CD%\artifacts\RepoForge\RepoForge.exe"
pause
