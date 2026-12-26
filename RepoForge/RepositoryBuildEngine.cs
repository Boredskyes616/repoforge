using System.Text.Json;

namespace RepoForge;

internal enum BuildKind
{
    DotNet, Node, Python, Php, JavaMaven, JavaGradle, Go, Rust, Docker, StaticSite, Subdirectory, Monorepo, Unsupported
}

internal sealed record BuildPlan(BuildKind Kind, string Name, string Description, string? EntryFile = null, string[]? Components = null);

internal static class RepositoryBuildEngine
{
    private static readonly HashSet<string> ExcludedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "node_modules", ".venv", "venv", "__pycache__", "bin", "obj", ".idea", ".vs", "target", "build", "dist"
    };

    public static BuildPlan Detect(string root)
    {
        var rootPlan = DetectRoot(root);
        if (rootPlan.Kind != BuildKind.Unsupported) return rootPlan;

        var components = Directory.GetDirectories(root)
            .Where(path => !ExcludedDirectories.Contains(Path.GetFileName(path)))
            .Select(path => (Path: path, Plan: DetectRoot(path)))
            .Where(item => item.Plan.Kind != BuildKind.Unsupported)
            .ToArray();

        if (components.Length == 1)
            return new(BuildKind.Subdirectory, components[0].Plan.Name,
                "Detected a buildable project in " + Path.GetRelativePath(root, components[0].Path),
                Path.GetRelativePath(root, components[0].Path));
        if (components.Length > 1)
            return new(BuildKind.Monorepo, "Multi-project repository",
                $"Detected {components.Length} buildable components. Each component will be built separately.",
                Components: components.Select(x => Path.GetRelativePath(root, x.Path)).ToArray());

        return rootPlan;
    }

    internal static string[] FindProjectFiles(string root, params string[] patterns)
    {
        var matches = new List<string>();
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(root));

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            foreach (var pattern in patterns)
                matches.AddRange(Directory.EnumerateFiles(current, pattern, SearchOption.TopDirectoryOnly));

            foreach (var directory in Directory.EnumerateDirectories(current))
            {
                var info = new DirectoryInfo(directory);
                if (ExcludedDirectories.Contains(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                    continue;
                pending.Push(directory);
            }
        }

        return matches.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static BuildPlan DetectRoot(string root)
    {
        var files = Directory.GetFiles(root, "*", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName).Where(x => x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Prefer manifests at the repository root. A nested .NET project must not
        // override a root-level package.json (for example, a TypeScript/Node app).
        var rootDotnet = Directory.GetFiles(root, "*", SearchOption.TopDirectoryOnly)
            .Where(path =>
            {
                var extension = Path.GetExtension(path);
                return extension.Equals(".sln", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".fsproj", StringComparison.OrdinalIgnoreCase)
                    || extension.Equals(".vbproj", StringComparison.OrdinalIgnoreCase);
            })
            .FirstOrDefault();
        if (rootDotnet is not null)
            return new(BuildKind.DotNet, ".NET", "Root-level .NET solution or project", Path.GetRelativePath(root, rootDotnet));

        if (files.Contains("Dockerfile") || files.Contains("dockerfile"))
            return new(BuildKind.Docker, "Docker", "Container image from Dockerfile", "Dockerfile");

        if (files.Contains("package.json"))
        {
            var packagePath = Path.Combine(root, "package.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(packagePath));
            var name = doc.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? "Node application" : "Node application";
            return new(BuildKind.Node, "Node.js", $"Node.js project: {name}", "package.json");
        }

        if (files.Contains("pyproject.toml") || files.Contains("requirements.txt") || files.Contains("Pipfile"))
            return new(BuildKind.Python, "Python", "Python application or package", files.Contains("pyproject.toml") ? "pyproject.toml" : "requirements.txt");

        if (files.Contains("composer.json")) return new(BuildKind.Php, "PHP", "Composer-managed PHP application", "composer.json");
        if (files.Contains("pom.xml")) return new(BuildKind.JavaMaven, "Java / Maven", "Maven project", "pom.xml");
        if (files.Contains("build.gradle") || files.Contains("build.gradle.kts"))
            return new(BuildKind.JavaGradle, "Java / Gradle", "Gradle project", files.Contains("build.gradle.kts") ? "build.gradle.kts" : "build.gradle");
        if (files.Contains("go.mod")) return new(BuildKind.Go, "Go", "Go module", "go.mod");
        if (files.Contains("Cargo.toml")) return new(BuildKind.Rust, "Rust", "Cargo project", "Cargo.toml");
        if (files.Contains("index.html")) return new(BuildKind.StaticSite, "Static website", "Static HTML/CSS/JavaScript website", "index.html");

        // Fall back to nested .NET projects only when no root-level application
        // manifest identified the repository's primary build system.
        var nestedDotnet = FindProjectFiles(root, "*.sln", "*.slnx", "*.csproj", "*.fsproj", "*.vbproj").FirstOrDefault();
        if (nestedDotnet is not null)
            return new(BuildKind.DotNet, ".NET", "Nested .NET solution or project", Path.GetRelativePath(root, nestedDotnet));

        return new(BuildKind.Unsupported, "Unknown", "No supported project manifest or build entry point was detected.");
    }

    public static async Task BuildAsync(BuildPlan plan, string source, string output, Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run,
        Action<string> log, CancellationToken token, string runtime = "win-x64",
        string applicationName = "", string applicationVersion = "1.0.0", string publisher = "")
    {
        switch (plan.Kind)
        {
            case BuildKind.Subdirectory:
                var componentRoot = Path.Combine(source, plan.EntryFile ?? throw new InvalidOperationException("Missing component directory."));
                await BuildAsync(DetectRoot(componentRoot), componentRoot, output, run, log, token, runtime, applicationName, applicationVersion, publisher);
                break;
            case BuildKind.Monorepo:
                foreach (var component in plan.Components ?? [])
                {
                    token.ThrowIfCancellationRequested();
                    var componentRootPath = Path.Combine(source, component);
                    var componentOutput = Path.Combine(output, SafeName(Path.GetFileName(component)));
                    Directory.CreateDirectory(componentOutput);
                    var componentPlan = DetectRoot(componentRootPath);
                    log($"Building component {component}: {componentPlan.Name}");
                    await BuildAsync(componentPlan, componentRootPath, componentOutput, run, log, token, runtime, applicationName, applicationVersion, publisher);
                }
                break;
            case BuildKind.Node:
                await BuildNode(source, output, runtime, run, log, token, applicationName, applicationVersion, publisher);
                break;
            case BuildKind.Python:
                await BuildPython(source, output, run, log, token);
                break;
            case BuildKind.Php:
                await BuildPhp(source, output, run, log, token);
                break;
            case BuildKind.JavaMaven:
                await run("mvn", ["-B", "-DskipTests", "package"], source, token);
                CopyMatching(source, output, "*.jar", ["target"]);
                break;
            case BuildKind.JavaGradle:
                var hasWrapper = File.Exists(Path.Combine(source, "gradlew.bat"));
                await run(hasWrapper ? "cmd.exe" : "gradle", hasWrapper ? ["/c", "gradlew.bat", "--no-daemon", "build", "-x", "test"] : ["--no-daemon", "build", "-x", "test"], source, token);
                CopyMatching(source, output, "*.jar", ["build"]);
                break;
            case BuildKind.Go:
                var goName = SafeName(string.IsNullOrWhiteSpace(applicationName) ? new DirectoryInfo(source).Name : applicationName) + ".exe";
                await run("go", ["build", "-o", Path.Combine(output, goName), "."], source, token);
                break;
            case BuildKind.Rust:
                await run("cargo", ["build", "--release"], source, token);
                var release = Path.Combine(source, "target", "release");
                if (!Directory.Exists(release)) throw new InvalidOperationException("Cargo completed but its release output directory was not found.");
                CopyDirectory(release, output, false);
                var rustExecutables = Directory.GetFiles(output, "*.exe", SearchOption.TopDirectoryOnly);
                if (rustExecutables.Length == 1)
                {
                    var desiredName = SafeName(string.IsNullOrWhiteSpace(applicationName)
                        ? Path.GetFileNameWithoutExtension(rustExecutables[0])
                        : applicationName) + ".exe";
                    var desiredPath = Path.Combine(output, desiredName);
                    if (!string.Equals(rustExecutables[0], desiredPath, StringComparison.OrdinalIgnoreCase))
                        File.Move(rustExecutables[0], desiredPath, overwrite: true);
                }
                break;
            case BuildKind.Docker:
                var image = "repoforge/" + SafeName(new DirectoryInfo(source).Name) + ":latest";
                await run("docker", ["build", "-t", image, "."], source, token);
                await run("docker", ["save", "-o", Path.Combine(output, SafeName(new DirectoryInfo(source).Name) + ".tar"), image], source, token);
                break;
            case BuildKind.StaticSite:
                await WebViewDesktopPackager.PackageAsync(
                    source, output, string.IsNullOrWhiteSpace(applicationName) ? new DirectoryInfo(source).Name : applicationName,
                    runtime, applicationVersion, publisher, run, log, token);
                break;
            default:
                throw new InvalidOperationException("RepoForge could not identify a supported build system. Add a recognized project manifest (for example package.json, pyproject.toml, pom.xml, go.mod, Cargo.toml or Dockerfile), or choose a manual build profile in a future version.");
        }

        if (plan.Kind is BuildKind.Python or BuildKind.Php)
            log("This build profile packages application files; verify the runtime requirements described in the build log.");
    }

    private static async Task BuildNode(string source, string output, string runtime, Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run, Action<string> log, CancellationToken token,
        string applicationName, string applicationVersion, string publisher)
    {
        await run("node", ["--version"], source, token);

        using var package = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(source, "package.json"), token));
        var root = package.RootElement;
        var scripts = root.TryGetProperty("scripts", out var scriptElement) ? scriptElement : default;
        var hasBuild = scripts.ValueKind == JsonValueKind.Object && scripts.TryGetProperty("build", out _);
        var hasLock = File.Exists(Path.Combine(source, "package-lock.json")) || File.Exists(Path.Combine(source, "npm-shrinkwrap.json"));
        var packageManager = root.TryGetProperty("packageManager", out var pm) ? pm.GetString() ?? "" : "";
        if (packageManager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase))
        {
            await run("corepack", ["pnpm", "install", "--frozen-lockfile"], source, token);
            // Build after dependency installation so desktop profiles can be selected.
        }
        else if (packageManager.StartsWith("yarn", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "yarn.lock")))
        {
            await run("corepack", ["yarn", "install", "--immutable"], source, token);
            // Build after dependency installation so desktop profiles can be selected.
        }
        else if (packageManager.StartsWith("bun", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "bun.lockb")) || File.Exists(Path.Combine(source, "bun.lock")))
        {
            await run("bun", ["install", "--frozen-lockfile"], source, token);
            // Build after dependency installation so desktop profiles can be selected.
        }
        else if (File.Exists(Path.Combine(source, "pnpm-lock.yaml")))
        {
            await run("corepack", ["pnpm", "install", "--frozen-lockfile"], source, token);
            // Build after dependency installation so desktop profiles can be selected.
        }
        else
        {
            await run("npm", ["--version"], source, token);
            if (hasLock)
            {
                // npm ci is intentionally strict and fails when a repository's
                // package-lock.json is stale. Since RepoForge builds an isolated
                // clone, npm install can safely reconcile that lockfile there
                // without modifying the user's source repository.
                log("Installing npm dependencies (reconciling the lockfile if needed)...");
            }
            else
            {
                log("No npm lockfile found; resolving dependencies from package.json...");
            }
            await run("npm", ["install", "--no-audit", "--no-fund"], source, token);
            // Build after dependency installation so desktop profiles can be selected.
        }

        // Hybrid Node/.NET desktop applications can declare an explicit
        // build:desktop script that invokes dotnet build <project.csproj>.
        // Prefer publishing that native Windows app over wrapping its web build.
        var desktopProject = ResolveDotNetDesktopProject(source, scripts);
        if (desktopProject is not null)
        {
            var webBuild = scripts.TryGetProperty("build:web", out _) ? "build:web" : hasBuild ? "build" : null;
            if (webBuild is not null)
            {
                log("Hybrid desktop project detected. Building its web assets first...");
                if (packageManager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "pnpm-lock.yaml")))
                    await run("corepack", ["pnpm", "run", webBuild], source, token);
                else if (packageManager.StartsWith("yarn", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "yarn.lock")))
                    await run("corepack", ["yarn", webBuild], source, token);
                else if (packageManager.StartsWith("bun", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "bun.lock")) || File.Exists(Path.Combine(source, "bun.lockb")))
                    await run("bun", ["run", webBuild], source, token);
                else
                    await run("npm", ["run", webBuild], source, token);
            }

            log("Publishing native .NET desktop project: " + Path.GetRelativePath(source, desktopProject));
            await run("dotnet", ["publish", desktopProject, "-c", "Release", "-r", runtime,
                "--self-contained", "true", "-o", output,
                "-p:DebugType=None", "-p:DebugSymbols=false",
                "-p:PublishSingleFile=true", "-p:EnableCompressionInSingleFile=true",
                "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:SatelliteResourceLanguages=en", "-p:PublishTrimmed=false"], source, token);
            var desktopExe = Path.Combine(output, Path.GetFileNameWithoutExtension(desktopProject) + ".exe");
            if (!File.Exists(desktopExe))
                throw new InvalidOperationException("The .NET desktop publish completed but the expected executable was not found: " + desktopExe);
            log("Native Windows desktop application created: " + desktopExe);
            return;
        }

        if (hasBuild)
        {
            if (packageManager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "pnpm-lock.yaml")))
                await run("corepack", ["pnpm", "run", "build"], source, token);
            else if (packageManager.StartsWith("yarn", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "yarn.lock")))
                await run("corepack", ["yarn", "build"], source, token);
            else if (packageManager.StartsWith("bun", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(source, "bun.lock")) || File.Exists(Path.Combine(source, "bun.lockb")))
                await run("bun", ["run", "build"], source, token);
            else if (packageManager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase))
                await run("corepack", ["pnpm", "run", "build"], source, token);
            else
                await run("npm", ["run", "build"], source, token);
        }

        var buildDir = new[] { "dist", "build", "out" }
            .Select(x => Path.Combine(source, x))
            .FirstOrDefault(x => Directory.Exists(x) && File.Exists(Path.Combine(x, "index.html")));

        if (buildDir is null && File.Exists(Path.Combine(source, "index.html")))
            buildDir = source;

        if (buildDir is null)
            throw new InvalidOperationException(
                "This Node.js repository did not produce a browser application with index.html. " +
                "Server-side Node.js projects need a desktop-server packaging profile; RepoForge will not incorrectly package them as a static website.");

        var appName = root.TryGetProperty("name", out var packageName)
            ? packageName.GetString() ?? new DirectoryInfo(source).Name
            : new DirectoryInfo(source).Name;

        log("Frontend assets detected in " + Path.GetRelativePath(source, buildDir) + ".");
        await WebViewDesktopPackager.PackageAsync(buildDir, output,
            string.IsNullOrWhiteSpace(applicationName) ? appName : applicationName,
            runtime, applicationVersion, publisher, run, log, token);
    }

    private static string? ResolveDotNetDesktopProject(string source, JsonElement scripts)
    {
        if (scripts.ValueKind != JsonValueKind.Object
            || !scripts.TryGetProperty("build:desktop", out var desktopScriptElement)
            || desktopScriptElement.ValueKind != JsonValueKind.String)
            return null;

        var desktopScript = desktopScriptElement.GetString() ?? string.Empty;
        if (!desktopScript.Contains("dotnet", StringComparison.OrdinalIgnoreCase)
            || !desktopScript.Contains(".csproj", StringComparison.OrdinalIgnoreCase))
            return null;

        var extensionIndex = desktopScript.IndexOf(".csproj", StringComparison.OrdinalIgnoreCase) + ".csproj".Length;
        var startIndex = desktopScript.LastIndexOf(' ', extensionIndex - 1);
        var projectPath = desktopScript[(startIndex + 1)..extensionIndex].Trim('"', '\'');
        projectPath = projectPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(source, projectPath));
        return File.Exists(fullPath) && fullPath.StartsWith(Path.GetFullPath(source) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? fullPath
            : null;
    }

    private static async Task BuildPython(string source, string output, Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run, Action<string> log, CancellationToken token)
    {
        var candidates = new[] { "main.py", "app.py", "run.py", "gui.py", "__main__.py" };
        var entry = candidates.Select(name => Path.Combine(source, name)).FirstOrDefault(File.Exists);
        if (entry is null)
            throw new InvalidOperationException(
                "Python was detected, but RepoForge could not identify an application entry point. " +
                "Add main.py, app.py, run.py, gui.py or __main__.py at the repository root.");

        await run("python", ["--version"], source, token);
        if (File.Exists(Path.Combine(source, "requirements.txt")))
            await run("python", ["-m", "pip", "install", "-r", "requirements.txt"], source, token);

        log("Installing PyInstaller to create a standalone Windows executable...");
        await run("python", ["-m", "pip", "install", "--upgrade", "pyinstaller"], source, token);

        var appName = SafeName(new DirectoryInfo(source).Name);
        var work = Path.Combine(source, ".repoforge-pyinstaller");
        await run("python", [
            "-m", "PyInstaller", "--noconfirm", "--clean", "--onefile",
            "--name", appName, "--distpath", output, "--workpath", work,
            "--specpath", work, entry
        ], source, token);

        var executable = Path.Combine(output, appName + ".exe");
        if (!File.Exists(executable))
            throw new InvalidOperationException("PyInstaller completed without producing the expected Windows executable: " + executable);
        log("Python Windows executable created: " + executable);
    }

    private static async Task BuildPhp(string source, string output, Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run, Action<string> log, CancellationToken token)
    {
        if (File.Exists(Path.Combine(source, "composer.lock")))
            await run("composer", ["install", "--no-dev", "--prefer-dist", "--no-interaction", "--optimize-autoloader"], source, token);
        CopyDirectory(source, output, false);
    }

    private static void CopyMatching(string source, string output, string pattern, string[] folders)
    {
        var matches = folders.SelectMany(folder => Directory.Exists(Path.Combine(source, folder))
            ? Directory.GetFiles(Path.Combine(source, folder), pattern, SearchOption.AllDirectories) : Array.Empty<string>()).ToArray();
        if (matches.Length == 0) throw new InvalidOperationException("Build completed, but no matching output artifact was found (" + pattern + ").");
        foreach (var file in matches) File.Copy(file, Path.Combine(output, Path.GetFileName(file)), true);
    }

    private static void CopyDirectory(string source, string destination, bool excludeDependencies)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        foreach (var directory in Directory.GetDirectories(source))
        {
            var name = Path.GetFileName(directory);
            if (ExcludedDirectories.Contains(name) || (excludeDependencies && name.Equals("vendor", StringComparison.OrdinalIgnoreCase))) continue;
            CopyDirectory(directory, Path.Combine(destination, name), excludeDependencies);
        }
    }

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.ToLowerInvariant().Select(c => invalid.Contains(c) || !(char.IsLetterOrDigit(c) || c is '-' or '_') ? '-' : c).ToArray()).Trim('-', '.');
        return string.IsNullOrWhiteSpace(safe) ? "application" : safe;
    }
}
