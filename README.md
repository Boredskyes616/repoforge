# RepoForge

RepoForge is a Windows desktop build workstation for cloning Git repositories, detecting their technology, running supported build pipelines and collecting release artifacts.

## Requirements
- Windows 10/11 x64
- .NET 8 SDK to build the RepoForge desktop application
- Build tools for the source repository being built (detected and checked when needed)
- Git for Windows (available on PATH)
- Optional: Inno Setup 6 to generate an installer

## Build RepoForge

- Run `build-winforms.bat` to publish the **native C# WinForms desktop application**. The portable application is written to `artifacts\\RepoForge\\`.
- Run `build.bat` to build the **web application**. It requires Node.js and npm; outputs are written to `dist\\` and `dist-server\\`.

The desktop build targets `RepoForge\\RepoForge.csproj`. The older WinForms implementation under `legacy\\winforms\\` is retained for reference and is not the current desktop application.

## Features
- GitHub HTTPS/SSH repository URL and branch selection
- Git clone with existing Git credential manager / SSH authentication
- SDK discovery, explicit dotnet.exe path and SDK selection
- Automatic technology detection for .NET, Node.js, Python, PHP, Java (Maven/Gradle), Go, Rust, Docker and static websites
- Project / solution auto-detection with manual override
- Language-specific build commands and artifact collection
- Frontend build output detection for common dist/build/out folders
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
- **Node.js:** npm, pnpm, Yarn or Bun installation; runs the `build` script when present and collects conventional frontend output folders.
- **Python:** installs declared requirements into the output package when present, attempts a wheel build from `pyproject.toml`, and includes source files.
- **PHP:** installs production Composer dependencies when a lockfile exists and packages the application.
- **Java:** Maven or Gradle build; collects generated JAR files.
- **Go:** compiles a Windows executable.
- **Rust:** runs a release Cargo build and collects release artifacts.
- **Docker:** builds the Dockerfile and exports the image as a `.tar` file.
- **Static websites:** copies the web root when an `index.html` is found and no higher-priority manifest exists.
- **Basic monorepos:** when the repository root has no build manifest, detects buildable projects in its immediate child directories and builds each into a separate output subfolder.

Non-.NET builds do not require a .NET SDK. They do require the relevant runtime/build tools to be installed and available on PATH. RepoForge does not silently install toolchains or invent missing project configuration. Node/Python/PHP server projects are packaged as deployable source/application artifacts; they are not represented as standalone Windows executables. Deeply nested monorepos, multi-service dependency orchestration and projects requiring custom infrastructure may need a root build script or Dockerfile.

All work happens in the temporary clone. RepoForge does not commit generated project files or build output back to the source repository.
