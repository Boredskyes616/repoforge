# RepoForge

RepoForge is a Windows desktop build workstation for cloning Git repositories, detecting their technology, running supported build pipelines and collecting release artifacts.

## Requirements
- Windows 10/11 x64
- .NET 8 SDK to build RepoForge itself
- Build tools for the source repository being built (detected and checked when needed)
- Git for Windows (available on PATH)
- Optional: Inno Setup 6 to generate an installer

## Build RepoForge
Run `build.bat`. The portable application is written to `artifacts\RepoForge\`.

## Features
- GitHub HTTPS/SSH repository URL and branch selection
- Git clone with existing Git credential manager / SSH authentication
- SDK discovery, explicit dotnet.exe path and SDK selection
- Automatic technology detection for .NET, Node.js, Python, PHP, Java (Maven/Gradle), Go, Rust, Docker and static websites
- Automatic Windows desktop packaging for browser frontends and static websites through a generated WebView2 host
- Python desktop executable packaging through PyInstaller
- Native Windows executable output for Go and Rust projects
- Project / solution auto-detection with manual override
- Language-specific build commands and artifact collection
- Frontend build output detection for common dist/build/out folders
- WebView2 desktop application packaging for static HTML and compiled Node.js frontends
- Self-contained WebView2 host publishing for win-x64, win-x86 and win-arm64
- Docker image export to a portable .tar archive
- Source packaging for server-side projects where a standalone executable is not produced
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

## Supported source build pipelines

RepoForge detects the repository from its root-level manifests and chooses a matching pipeline:

- **.NET:** existing solution/project discovery and Windows publishing.
- **Node.js frontend:** npm, pnpm, Yarn or Bun installation; runs the `build` script when present, locates a browser build containing `index.html`, then creates a Windows desktop executable using WebView2.
- **Static websites:** wraps the web root in a generated WebView2 Windows desktop application instead of returning an HTML folder.
- **Python:** installs declared requirements and uses PyInstaller to create a one-file Windows executable when a supported root entry point (`main.py`, `app.py`, `run.py`, `gui.py` or `__main__.py`) is present.
- **Python:** installs declared requirements and packages a supported application entry point with PyInstaller.
- **PHP:** installs production Composer dependencies when a lockfile exists and packages the application.
- **Java:** Maven or Gradle build; collects generated JAR files.
- **Go:** compiles a Windows executable.
- **Rust:** runs a release Cargo build and collects release artifacts.
- **Docker:** builds the Dockerfile and exports the image as a `.tar` file.
- **Basic monorepos:** when the repository root has no build manifest, detects buildable projects in its immediate child directories and builds each into a separate output subfolder.

Non-.NET builds do not require a .NET SDK. They do require the relevant runtime/build tools to be installed and available on PATH. RepoForge does not silently install toolchains or invent missing project configuration. Node.js projects without a browser build, PHP applications, and server-rendered projects that require a local backend are not yet converted automatically into self-contained desktop applications. WebView2 desktop builds require the Microsoft Edge WebView2 Runtime on the target Windows machine. Python packaging requires a recognizable entry point and compatible dependencies. Deeply nested monorepos, multi-service dependency orchestration and projects requiring custom infrastructure may need a root build script or Dockerfile.

All work happens in the temporary clone. RepoForge does not commit generated project files or build output back to the source repository.
