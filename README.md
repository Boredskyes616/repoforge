# RepoForge

RepoForge is a Windows desktop build workstation for cloning Git repositories and publishing .NET applications into tidy Windows release folders.

## Requirements
- Windows 10/11 x64
- .NET 8 SDK to build RepoForge itself
- Git for Windows (available on PATH)
- Optional: Inno Setup 6 to generate an installer

## Build RepoForge
Run `build.bat`. The portable application is written to `artifacts\RepoForge\`.

## Features
- GitHub HTTPS/SSH repository URL and branch selection
- Git clone with existing Git credential manager / SSH authentication
- SDK discovery, explicit dotnet.exe path and SDK selection
- Project / solution auto-detection with manual override
- Release publishing for win-x64, win-x86 and win-arm64
- Framework-dependent or self-contained deployment
- Single-file bundling and compression where supported
- Optional trimming and ReadyToRun
- Output directory selection, live logs, cancellation and error reporting
- Optional Inno Setup installer generation

RepoForge builds locally. Treat repository build scripts and project files as executable code; only build repositories you trust.

## SDK selection
The selected SDK is used through a temporary working copy containing a generated `global.json` that pins the selected SDK version. The original cloned repository is not modified. This makes the SDK selection effective rather than merely cosmetic.

## Packaging notes
Single-file publishing can bundle most managed dependencies. Native libraries, content assets, plugins and files configured to remain external may still be emitted separately. Self-contained builds include the .NET runtime and are larger; framework-dependent builds are smaller but require the target runtime to be installed.
