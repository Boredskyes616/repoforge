@echo off
setlocal EnableExtensions
cd /d "%~dp0"

echo.
echo  RepoForge - Web application build
echo  ================================
echo.

where node >nul 2>nul
if errorlevel 1 (
  echo ERROR: Node.js is not installed or is not available on PATH.
  echo Install the current LTS release from https://nodejs.org/
  exit /b 1
)

where npm >nul 2>nul
if errorlevel 1 (
  echo ERROR: npm is not installed or is not available on PATH.
  exit /b 1
)

echo [1/3] Checking toolchain...
node --version
if errorlevel 1 exit /b 1
npm --version
if errorlevel 1 exit /b 1

echo.
echo [2/3] Installing dependencies...
if exist package-lock.json (
  call npm ci
) else (
  call npm install
)
if errorlevel 1 (
  echo.
  echo ERROR: Dependency installation failed.
  exit /b 1
)

echo.
echo [3/3] Type-checking and building...
call npm run lint
if errorlevel 1 (
  echo.
  echo ERROR: Type checking failed.
  exit /b 1
)
call npm run build
if errorlevel 1 (
  echo.
  echo ERROR: Production build failed.
  exit /b 1
)

echo.
echo BUILD SUCCEEDED.
echo Frontend output: "%CD%\dist"
echo Server output:   "%CD%\dist-server"
echo.
exit /b 0
