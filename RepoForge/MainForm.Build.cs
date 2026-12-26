using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RepoForge.Ui;

namespace RepoForge;

// Build pipeline: SDK detection, cloning, publishing, installer, process handling and cleanup.
public sealed partial class MainForm
{
    private static bool TryParseRepositoryInput(string input, out string gitUrl, out string? branch, out string? subdirectory)
    {
        gitUrl = input;
        branch = null;
        subdirectory = null;

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeSsh))
            return false;

        if (!uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            return true;

        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2) return false;

        var owner = segments[0];
        var repository = segments[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase)
            ? segments[1][..^4]
            : segments[1];

        gitUrl = $"https://github.com/{owner}/{repository}.git";

        if (segments.Length >= 4 && (segments[2].Equals("tree", StringComparison.OrdinalIgnoreCase)
            || segments[2].Equals("blob", StringComparison.OrdinalIgnoreCase)))
        {
            branch = Uri.UnescapeDataString(segments[3]);
            if (segments.Length > 4)
                subdirectory = string.Join(Path.DirectorySeparatorChar, segments.Skip(4).Select(Uri.UnescapeDataString));
        }
        else if (segments.Length > 2 && segments[2].Equals("wiki", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }

    private async Task DetectSdksAsync()
    {
        try
        {
            var exe = ResolveDotnetPath();
            var result = await RunCaptureAsync(exe, ["--list-sdks"], Environment.CurrentDirectory);
            if (result.ExitCode != 0) throw new InvalidOperationException(result.Stderr.Trim());
            _sdks.Clear();
            foreach (var line in result.Stdout.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
            {
                var open = line.IndexOf('[');
                var close = line.IndexOf(']');
                if (open < 0 || close <= open) continue;
                var version = line[..open].Trim();
                var path = line[(open + 1)..close].Trim();
                if (Version.TryParse(version.Split('-')[0], out var parsed))
                    _sdks.Add(new SdkInfo(version, path, parsed));
            }
            _sdks.Sort((a, b) => b.Parsed.CompareTo(a.Parsed));
            _sdk.Items.Clear();
            foreach (var item in _sdks) _sdk.Items.Add(item.Version);
            if (_sdk.Items.Count > 0) _sdk.SelectedIndex = 0;
            _sdk.Invalidate();
            Log($"Found {_sdks.Count} installed SDK(s) using {exe}");
            foreach (var item in _sdks) Log($"  {item.Version}  [{item.Path}]");
            if (_sdks.Count == 0) LogError("No .NET SDKs found. Install an SDK or select its dotnet.exe.");
            _resolvedDotnet = exe;
        }
        catch (Exception ex) { LogError("SDK detection failed: " + ex.Message); }
    }

    private string ResolveDotnetPath()
    {
        var value = _dotnetPath.Text.Trim().Trim('"');
        if (File.Exists(value) && Path.GetFileName(value).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
            return Path.GetFullPath(value);
        if (Directory.Exists(value) && File.Exists(Path.Combine(value, "dotnet.exe")))
            return Path.Combine(Path.GetFullPath(value), "dotnet.exe");
        return "dotnet";
    }

    private void BrowseDotnet()
    {
        using var dialog = new OpenFileDialog { Title = "Select dotnet.exe", Filter = "dotnet.exe|dotnet.exe|Executable files|*.exe", CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _dotnetPath.Text = dialog.FileName;
            _ = DetectSdksAsync();
        }
    }

    private void BrowseSource()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose an existing local project folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        var current = _repository.Text.Trim().Trim('"');
        if (Directory.Exists(current)) dialog.SelectedPath = Path.GetFullPath(current);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _repository.Text = dialog.SelectedPath;
            _branch.Clear();
        }
    }

    private void BrowseOutput()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose where RepoForge should place the published application" };
        if (Directory.Exists(_output.Text)) dialog.SelectedPath = _output.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) _output.Text = dialog.SelectedPath;
    }

    private async Task BuildAsync()
    {
        var repository = _repository.Text.Trim().Trim('"');
        var isLocalFolder = Directory.Exists(repository);
        var githubSubdirectory = (RepositoryUrl: (string?)null, Branch: (string?)null, Subdirectory: (string?)null);
        if (!isLocalFolder)
        {
            if (!TryParseRepositoryInput(repository, out var gitUrl, out var urlBranch, out var subdirectory))
            {
                MessageBox.Show(this,
                    "Enter a Git repository URL, a GitHub folder URL (…/tree/branch/folder), or an existing local folder path.",
                    "Repository required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            githubSubdirectory = (gitUrl, urlBranch, subdirectory);
        }
        if (string.IsNullOrWhiteSpace(_output.Text))
        {
            MessageBox.Show(this, "Choose an output folder.", "Output required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetBuilding(true);
        _technology.Text = "Detecting…";
        _activitySection.Expanded = true;
        _host.ScrollControlIntoView(_activitySection);
        _buildCts = new CancellationTokenSource();
        var token = _buildCts.Token;
        var workspace = Path.Combine(Path.GetTempPath(), "RepoForge", Guid.NewGuid().ToString("N"));
        var source = isLocalFolder ? Path.GetFullPath(repository) : Path.Combine(workspace, "source");
        try
        {
            Directory.CreateDirectory(workspace);
            Log("");
            Log("========== REPOFORGE BUILD STARTED ==========");
            Log("Temporary workspace: " + workspace);

            if (isLocalFolder)
            {
                Log("Using local project folder: " + source);
                Log("The local source folder will not be modified or deleted.");
            }
            else
            {
                var cloneUrl = githubSubdirectory.RepositoryUrl!;
                var selectedBranch = !string.IsNullOrWhiteSpace(_branch.Text)
                    ? _branch.Text.Trim()
                    : githubSubdirectory.Branch;
                var gitArgs = new List<string> { "clone", "--depth", "1" };
                if (!string.IsNullOrWhiteSpace(selectedBranch))
                {
                    gitArgs.Add("--branch");
                    gitArgs.Add(selectedBranch);
                }
                gitArgs.Add(cloneUrl);
                gitArgs.Add(source);
                await RunCheckedAsync("git", gitArgs, workspace, token);

                if (!string.IsNullOrWhiteSpace(githubSubdirectory.Subdirectory))
                {
                    source = Path.GetFullPath(Path.Combine(source, githubSubdirectory.Subdirectory));
                    var cloneRoot = Path.GetFullPath(Path.Combine(workspace, "source"));
                    if (!source.StartsWith(cloneRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        || !Directory.Exists(source))
                        throw new DirectoryNotFoundException("The selected GitHub subfolder was not found in the cloned repository: " + githubSubdirectory.Subdirectory);
                    Log("Selected GitHub subfolder: " + githubSubdirectory.Subdirectory);
                }
            }

            var plan = RepositoryBuildEngine.Detect(source);
            _technology.Text = plan.Name.Trim();
            Log($"Detected build type: {plan.Name}");
            Log(plan.Description);

            var output = Path.GetFullPath(_output.Text.Trim().Trim('"'));
            if (_cleanOutput.Checked && Directory.Exists(output))
            {
                Log("Cleaning previous output folder...");
                Directory.Delete(output, true);
            }
            Directory.CreateDirectory(output);

            if (plan.Kind == BuildKind.DotNet)
            {
                if (_sdk.SelectedIndex < 0 || _sdks.Count == 0)
                    throw new InvalidOperationException("This repository requires .NET, but no .NET SDK was detected. Install an SDK, refresh the SDK list, and retry.");

                var target = ResolveProject(source);
                var sdk = _sdks[_sdk.SelectedIndex];
                var globalJson = JsonSerializer.Serialize(new
                {
                    sdk = new { version = sdk.Version, rollForward = "disable", allowPrerelease = sdk.Version.Contains('-') }
                }, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(Path.Combine(workspace, "global.json"), globalJson, token);
                Log($"Pinned SDK {sdk.Version} for this isolated clone.");

                var args = new List<string> { "publish", target, "-c", _configuration.SelectedItem?.ToString() ?? "Release",
                    "-r", _runtime.SelectedItem?.ToString() ?? "win-x64", "-o", output };
                args.AddRange(["--self-contained", _deployment.SelectedIndex == 0 ? "true" : "false"]);
                args.Add("-p:PublishSingleFile=" + _singleFile.Checked.ToString().ToLowerInvariant());
                args.Add("-p:EnableCompressionInSingleFile=" + (_singleFile.Checked && _compression.Checked).ToString().ToLowerInvariant());
                args.Add("-p:IncludeNativeLibrariesForSelfExtract=" + (_singleFile.Checked && _nativeBundle.Checked).ToString().ToLowerInvariant());
                args.Add("-p:PublishTrimmed=" + _trim.Checked.ToString().ToLowerInvariant());
                args.Add("-p:PublishReadyToRun=" + _readyToRun.Checked.ToString().ToLowerInvariant());
                args.Add("-p:DebugType=None");
                args.Add("-p:DebugSymbols=false");

                var dotnet = ResolveDotnetPath();
                Log("Publishing " + target);
                Log("Runtime: " + _runtime.SelectedItem + " | " + _deployment.SelectedItem);
                await RunCheckedAsync(dotnet, args, workspace, token);
                if (_makeInstaller.Checked) await TryCreateInstallerAsync(output, workspace, token);
            }
            else
            {
                Log($"Running {plan.Name} build pipeline...");
                await RepositoryBuildEngine.BuildAsync(
                    plan,
                    source,
                    output,
                    async (executable, arguments, workingDirectory, cancellationToken) =>
                        await RunCheckedAsync(
                            executable.Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                                ? ResolveDotnetPath()
                                : executable,
                            arguments,
                            workingDirectory,
                            cancellationToken),
                    Log,
                    token,
                    _runtime.SelectedItem?.ToString() ?? "win-x64");
                if (_makeInstaller.Checked)
                    Log("Installer generation is currently available for .NET Windows executable builds only; skipped for this artifact type.");
            }

            Log("BUILD SUCCEEDED");
            Log("Build artifacts: " + output);
            _status.Text = "Build completed successfully.";
            _activity.SetState(ActivityState.Succeeded);
            MessageBox.Show(this, "Build completed successfully.\n\nBuild artifacts:\n" + output, "RepoForge", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("Build cancelled by user.");
            _status.Text = "Build cancelled.";
            _activity.SetState(ActivityState.Cancelled);
        }
        catch (Exception ex)
        {
            LogError(ex.ToString());
            _status.Text = "Build failed — inspect the log for details.";
            _activity.SetState(ActivityState.Failed);
            MessageBox.Show(this, ex.Message, "Build failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            await CleanupWorkspaceAsync(workspace);
            _buildCts.Dispose();
            _buildCts = null;
            SetBuilding(false);
        }
    }

    private async Task CleanupWorkspaceAsync(string workspace)
    {
        if (!Directory.Exists(workspace)) return;

        Exception? lastError = null;
        const int maxAttempts = 20;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                // Git checkouts and generated build files can contain read-only
                // attributes. Clear them before recursive deletion.
                ClearReadOnlyAttributes(workspace);
                Directory.Delete(workspace, recursive: true);

                Log("Temporary workspace and cloned repository permanently deleted.");
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                await Task.Delay(Math.Min(250 * attempt, 2000));
            }
        }

        LogError(
            "CLEANUP WARNING: Windows is still preventing deletion of the temporary workspace after "
            + maxAttempts + " attempts: " + workspace
            + ". The cloned repository may remain until the locking process releases it. Last error: "
            + lastError?.Message);
    }

    private static void ClearReadOnlyAttributes(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            try
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        foreach (var folder in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories)
                     .Prepend(directory))
        {
            try
            {
                var attributes = File.GetAttributes(folder);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(folder, attributes & ~FileAttributes.ReadOnly);
            }
            catch (DirectoryNotFoundException) { }
        }
    }

    private string ResolveProject(string source)
    {
        var manual = _project.Text.Trim().Trim('"');
        if (!string.IsNullOrWhiteSpace(manual))
        {
            var candidate = Path.IsPathRooted(manual) ? manual : Path.Combine(source, manual);
            candidate = Path.GetFullPath(candidate);
            if (!candidate.StartsWith(Path.GetFullPath(source) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The project path must be inside the cloned repository. Enter a repository-relative path.");
            if (!File.Exists(candidate)) throw new FileNotFoundException("The selected project or solution was not found in the cloned repository.", candidate);
            return candidate;
        }

        Log("Searching for solution and project files (skipping dependency and generated folders)...");
        var solutions = RepositoryBuildEngine.FindProjectFiles(source, "*.sln", "*.slnx");
        if (solutions.Length == 1) return solutions[0];
        if (solutions.Length > 1) throw new InvalidOperationException("Multiple solutions were found. Enter the desired solution path relative to the repository root.");
        var projects = RepositoryBuildEngine.FindProjectFiles(source, "*.csproj", "*.fsproj", "*.vbproj");
        if (projects.Length == 1) return projects[0];
        if (projects.Length == 0) throw new InvalidOperationException("No .sln, .slnx, .csproj, .fsproj or .vbproj file was found.");
        throw new InvalidOperationException("Multiple projects were found and no solution identifies the entry point. Enter the desired project path relative to the repository root.");
    }

    private async Task TryCreateInstallerAsync(string output, string workspace, CancellationToken token)
    {
        var compiler = FindInnoCompiler();
        if (compiler is null)
        {
            LogError("Installer option requested, but Inno Setup 6 (ISCC.exe) was not found. Install Inno Setup and retry.");
            return;
        }

        var executable = Directory.GetFiles(output, "*.exe", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(x => !Path.GetFileName(x).EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase));
        if (executable is null)
        {
            LogError("Installer not generated: no top-level application EXE was found in the publish folder.");
            return;
        }

        var appName = Path.GetFileNameWithoutExtension(executable);
        var script = Path.Combine(workspace, "RepoForgeInstaller.iss");
        var safeOutput = output.Replace("\\", "\\\\");
        var safeExe = Path.GetFileName(executable);
        var iss = $$"""
            [Setup]
            AppId={D3C1F04D-8A27-4B75-9B90-5F2A4B17C901}
            AppName={{appName}}
            AppVersion=1.0.0
            DefaultDirName={autopf}\{{appName}}
            DefaultGroupName={{appName}}
            OutputDir="{{safeOutput}}"
            OutputBaseFilename={{appName}}-Setup
            Compression=lzma2
            SolidCompression=yes
            WizardStyle=modern

            [Files]
            Source: "{{output}}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

            [Icons]
            Name: "{group}\{{appName}}"; Filename: "{app}\{{safeExe}}"
            """;
        await File.WriteAllTextAsync(script, iss, token);
        await RunCheckedAsync(compiler, [script], workspace, token);
        Log("Inno Setup installer created in " + output);
    }

    private static string? FindInnoCompiler()
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("INNO_SETUP_COMPILER"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Inno Setup 6", "ISCC.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Inno Setup 6", "ISCC.exe")
        };
        return candidates.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && File.Exists(x));
    }

    private async Task RunCheckedAsync(string executable, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken token)
    {
        var scriptCommands = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "npm", "npm.cmd", "corepack", "corepack.cmd", "pnpm", "pnpm.cmd",
            "yarn", "yarn.cmd", "bun", "bun.exe", "composer", "composer.bat",
            "mvn", "mvn.cmd", "gradle", "gradle.bat"
        };
        var isWindowsScript = OperatingSystem.IsWindows() && scriptCommands.Contains(executable);
        var start = new ProcessStartInfo(isWindowsScript ? (Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe") : executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (isWindowsScript)
        {
            var commandLine = string.Join(" ", new[] { executable }.Concat(arguments).Select(QuoteWindowsArgument));
            start.ArgumentList.Add("/d");
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add(commandLine);
        }
        else
        {
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
        }
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";
        Log("> " + executable + " " + string.Join(" ", arguments.Select(QuoteForLog)));

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        _activeProcess = process;
        try
        {
            if (!process.Start()) throw new InvalidOperationException("Could not start process: " + executable);
            var stdout = PumpAsync(process.StandardOutput, false, token);
            var stderr = PumpAsync(process.StandardError, true, token);
            using var registration = token.Register(() => { try { if (!process.HasExited) process.Kill(true); } catch { } });
            try { await process.WaitForExitAsync(token); }
            catch (OperationCanceledException) { try { if (!process.HasExited) process.Kill(true); } catch { } throw; }
            await Task.WhenAll(stdout, stderr);
            if (process.ExitCode != 0)
            {
                var detail = executable.Equals("npm", StringComparison.OrdinalIgnoreCase)
                    ? " Ensure Node.js and npm are installed and available on PATH."
                    : string.Empty;
                throw new InvalidOperationException($"{Path.GetFileName(executable)} exited with code {process.ExitCode}. See the build log above.{detail}");
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 2)
        {
            var guidance = executable.Equals("npm", StringComparison.OrdinalIgnoreCase)
                ? " Install Node.js (which includes npm), then restart RepoForge so it receives the updated PATH."
                : string.Empty;
            throw new InvalidOperationException($"Required build tool '{executable}' was not found. Check that it is installed and available on PATH.{guidance}", ex);
        }
        finally
        {
            if (ReferenceEquals(_activeProcess, process)) _activeProcess = null;
        }
    }

    private static string QuoteForLog(string value) => value.Contains(' ') ? "\"" + value + "\"" : value;

    private static string QuoteWindowsArgument(string value)
    {
        if (value.Length == 0) return "\"\"";
        if (!value.Any(char.IsWhiteSpace) && !value.Contains('"')) return value;
        return "\"" + value + "\"";
    }

    private async Task PumpAsync(StreamReader reader, bool isError, CancellationToken token)
    {
        // ReadLineAsync returns null at end of stream. (StreamReader.EndOfStream would block the UI thread.)
        while (!token.IsCancellationRequested && await reader.ReadLineAsync(token) is { } line)
        {
            if (isError) LogError(line); else Log(line);
        }
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunCaptureAsync(string executable, IReadOnlyList<string> arguments, string workingDirectory)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    private void SetBuilding(bool building)
    {
        _build.Enabled = !building;
        _cancel.Enabled = building;
        _build.Text = building ? "Building…" : "Build project";
        if (building) _activity.SetState(ActivityState.Building);
        if (_technology.Text == "Detecting…" && !building) _technology.Text = "Detected when the build starts";
        if (!building && _status.Text.StartsWith("Cloning", StringComparison.OrdinalIgnoreCase)) _status.Text = "Ready.";
    }

    private void Log(string message) => AppendLog(message, false);
    private void LogError(string message) => AppendLog(message, true);

    private void AppendLog(string message, bool error)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => AppendLog(message, error)); return; }
        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = error ? Theme.Danger : Theme.Text;
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {(error ? "ERROR: " : "")}{message}{Environment.NewLine}");
        _log.ScrollToCaret();
        if (!error && message.Length > 0) _status.Text = message.Length > 105 ? message[..105] + "…" : message;
    }

    private sealed record SdkInfo(string Version, string Path, Version Parsed);
}
