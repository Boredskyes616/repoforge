using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoForge;

internal static class AndroidExportService
{
    private const int CompileSdk = 35;
    private const string AndroidGradlePlugin = "8.7.3";
    private const string RequiredGradleVersion = "8.9";

    public static async Task ExportAsync(
        string source,
        string output,
        string applicationName,
        string applicationVersion,
        string publisher,
        string requestedPackageId,
        Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run,
        Action<string> log,
        CancellationToken token)
    {
        var sdk = FindAndroidSdk();
        var gradle = FindGradle();
        ValidateAndroidSdk(sdk);
        var java = FindJava();
        await ValidateJavaAsync(java, source, token);
        log("Android SDK: " + sdk);
        log("Java: " + java);
        log("Gradle: " + gradle);
        log("Android build configuration: compile/target SDK 35, Android Gradle Plugin " + AndroidGradlePlugin);
        log("Checking the installed Gradle version...");

        var safeName = SafeName(applicationName);
        var packageSuffix = Regex.Replace(safeName.ToLowerInvariant(), "[^a-z0-9_]", "_");
        if (packageSuffix.Length == 0 || !char.IsLetter(packageSuffix[0]))
            packageSuffix = "app_" + packageSuffix;
        var packageId = string.IsNullOrWhiteSpace(requestedPackageId)
            ? "com.repoforge." + packageSuffix
            : requestedPackageId.Trim();
        if (!Regex.IsMatch(packageId, @"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$"))
            throw new InvalidOperationException("Android package ID must use reverse-domain notation, for example com.example.myapp.");

        var version = ParseVersion(applicationVersion);
        var versionCode = checked(version.Major * 1_000_000 + version.Minor * 1_000 + Math.Max(0, version.Build));
        if (versionCode <= 0 || versionCode > 2_100_000_000)
            throw new InvalidOperationException("The Android versionCode derived from the version is outside the supported range.");

        var workspace = Path.Combine(Path.GetTempPath(), "RepoForge", "Android-" + Guid.NewGuid().ToString("N"));
        var project = Path.Combine(workspace, "android");
        Directory.CreateDirectory(workspace);
        try
        {
        var stagedSource = Path.Combine(workspace, "source");
        CopySourceForBuild(source, stagedSource);
        var webRoot = await BuildWebAssetsAsync(stagedSource, run, log, token);
        Directory.CreateDirectory(project);
        var app = Path.Combine(project, "app");
        var javaPackagePath = Path.Combine(app, "src", "main", "java", packageId.Replace('.', Path.DirectorySeparatorChar));
        var assets = Path.Combine(app, "src", "main", "assets");
        Directory.CreateDirectory(javaPackagePath);
        Directory.CreateDirectory(Path.Combine(app, "src", "main", "res", "values"));
        Directory.CreateDirectory(assets);
        CopyWebAssets(webRoot, assets);

        await File.WriteAllTextAsync(Path.Combine(project, "settings.gradle"), SettingsGradle, token);
        await File.WriteAllTextAsync(Path.Combine(project, "build.gradle"), RootGradle, token);
        await File.WriteAllTextAsync(Path.Combine(project, "gradle.properties"), GradleProperties, token);
        await File.WriteAllTextAsync(Path.Combine(project, "local.properties"),
            "sdk.dir=" + sdk.Replace("\\", "/", StringComparison.Ordinal) + Environment.NewLine, token);

        var appGradle = AppGradle
            .Replace("__PACKAGE_ID__", packageId, StringComparison.Ordinal)
            .Replace("__VERSION_CODE__", versionCode.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("__VERSION_NAME__", EscapeGroovy(applicationVersion), StringComparison.Ordinal);
        await File.WriteAllTextAsync(Path.Combine(app, "build.gradle"), appGradle, token);
        await File.WriteAllTextAsync(Path.Combine(app, "proguard-rules.pro"), string.Empty, token);

        var safeAppName = EscapeXml(applicationName);
        var safePublisher = EscapeXml(string.IsNullOrWhiteSpace(publisher) ? applicationName : publisher);
        await File.WriteAllTextAsync(Path.Combine(app, "src", "main", "AndroidManifest.xml"),
            Manifest.Replace("__PACKAGE_ID__", packageId, StringComparison.Ordinal), token);
        await File.WriteAllTextAsync(Path.Combine(app, "src", "main", "res", "values", "strings.xml"),
            Strings.Replace("__APP_NAME__", safeAppName, StringComparison.Ordinal)
                .Replace("__PUBLISHER__", safePublisher, StringComparison.Ordinal), token);
        await File.WriteAllTextAsync(Path.Combine(javaPackagePath, "MainActivity.java"),
            MainActivity.Replace("__PACKAGE_DECLARATION__", packageId, StringComparison.Ordinal), token);

        token.ThrowIfCancellationRequested();
        log("Building Android WebView application...");
        await ValidateGradleAsync(gradle, project, log, token);
        await run(gradle, ["--no-daemon", "--stacktrace", "assembleDebug"], project, token);

        var apk = Path.Combine(app, "build", "outputs", "apk", "debug", "app-debug.apk");
        if (!File.Exists(apk))
            throw new InvalidOperationException("Gradle completed, but the expected APK was not found: " + apk);

        Directory.CreateDirectory(output);
        var outputApk = Path.Combine(output, safeName + ".apk");
        File.Copy(apk, outputApk, true);
        log("Android APK created: " + outputApk);
        log("Package ID: " + packageId + " | versionName: " + applicationVersion + " | versionCode: " + versionCode);
        if (!string.IsNullOrWhiteSpace(publisher))
            log("Publisher/company is stored as app metadata. It does not set a Google Play developer identity.");
        log("APK is debug-signed for testing. Configure a release keystore before publishing to Google Play.");
        }
        finally
        {
            try
            {
                if (Directory.Exists(workspace))
                    Directory.Delete(workspace, recursive: true);
            }
            catch (Exception cleanupError)
            {
                log("Android temporary project cleanup warning: " + cleanupError.Message);
            }
        }
    }

    private static async Task<string> BuildWebAssetsAsync(
        string source,
        Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run,
        Action<string> log,
        CancellationToken token)
    {
        var root = source;
        if (!File.Exists(Path.Combine(root, "index.html")) && !File.Exists(Path.Combine(root, "package.json")))
        {
            var candidates = Directory.GetDirectories(root)
                .Where(path => !new[] { ".git", "node_modules", "dist", "build", "bin", "obj" }
                    .Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
                .Where(path => File.Exists(Path.Combine(path, "index.html")) || File.Exists(Path.Combine(path, "package.json")))
                .ToArray();
            if (candidates.Length == 1)
                root = candidates[0];
            else
                throw new InvalidOperationException("Android export requires a web project containing package.json or index.html. Select the web application folder.");
        }

        if (!File.Exists(Path.Combine(root, "package.json")))
        {
            if (!File.Exists(Path.Combine(root, "index.html")))
                throw new InvalidOperationException("The selected static website has no index.html entry point.");
            log("Using static website assets directly.");
            return root;
        }

        log("Installing frontend dependencies...");
        using var package = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, "package.json"), token));
        var json = package.RootElement;
        var scripts = json.TryGetProperty("scripts", out var scriptNode) ? scriptNode : default;
        var hasBuild = scripts.ValueKind == JsonValueKind.Object && scripts.TryGetProperty("build", out _);
        var manager = json.TryGetProperty("packageManager", out var managerNode) ? managerNode.GetString() ?? "" : "";

        if (manager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "pnpm-lock.yaml")))
            await run("corepack", ["pnpm", "install", "--frozen-lockfile"], root, token);
        else if (manager.StartsWith("yarn", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "yarn.lock")))
            await run("corepack", ["yarn", "install", "--immutable"], root, token);
        else if (manager.StartsWith("bun", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "bun.lock")) || File.Exists(Path.Combine(root, "bun.lockb")))
            await run("bun", ["install", "--frozen-lockfile"], root, token);
        else
            await run("npm", ["install", "--no-audit", "--no-fund"], root, token);

        if (hasBuild)
        {
            log("Running frontend production build...");
            if (manager.StartsWith("pnpm", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "pnpm-lock.yaml")))
                await run("corepack", ["pnpm", "run", "build"], root, token);
            else if (manager.StartsWith("yarn", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "yarn.lock")))
                await run("corepack", ["yarn", "build"], root, token);
            else if (manager.StartsWith("bun", StringComparison.OrdinalIgnoreCase) || File.Exists(Path.Combine(root, "bun.lock")) || File.Exists(Path.Combine(root, "bun.lockb")))
                await run("bun", ["run", "build"], root, token);
            else
                await run("npm", ["run", "build"], root, token);
        }

        var output = new[] { "dist", "build", "out", "www", "public" }
            .Select(name => Path.Combine(root, name))
            .FirstOrDefault(path => Directory.Exists(path) && File.Exists(Path.Combine(path, "index.html")));

        if (output is null && File.Exists(Path.Combine(root, "index.html")))
            output = root;

        if (output is null)
            throw new InvalidOperationException("The frontend build did not produce index.html in dist, build, out, www or the project root. Server-side Node.js projects cannot be packaged as an offline Android WebView APK.");

        log("Android WebView content: " + Path.GetRelativePath(root, output));
        return output;
    }

    private static string FindAndroidSdk()
    {
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT"),
            Environment.GetEnvironmentVariable("ANDROID_HOME"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "Local", "Android", "Sdk"),
            @"C:\Android"
        };
        return candidates.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path)
            && Directory.Exists(path)
            && Directory.Exists(Path.Combine(path, "platforms"))) 
            ?? throw new InvalidOperationException("Android SDK was not found. Set ANDROID_SDK_ROOT or ANDROID_HOME to your SDK folder (for example C:\\Android).");
    }

    private static void ValidateAndroidSdk(string sdk)
    {
        var platform = Path.Combine(sdk, "platforms", "android-" + CompileSdk, "android.jar");
        if (!File.Exists(platform))
            throw new InvalidOperationException("Android SDK Platform 35 is missing. Install Android 15 / API 35 in your Android SDK.");

        var buildTools = Path.Combine(sdk, "build-tools");
        var versions = Directory.Exists(buildTools)
            ? Directory.GetDirectories(buildTools).Select(Path.GetFileName).Where(name => name is not null)
                .Select(name => Version.TryParse(name, out var version) ? version : null)
                .Where(version => version is not null && version.Major >= 35)
                .ToArray()
            : Array.Empty<Version?>();
        if (versions.Length == 0)
            throw new InvalidOperationException("Android Build Tools 35 or newer are missing. Install Build Tools 35+ in your Android SDK.");
    }

    private static string FindJava()
    {
        var javaHome = Environment.GetEnvironmentVariable("JAVA_HOME");
        var configured = string.IsNullOrWhiteSpace(javaHome) ? null : Path.Combine(javaHome, "bin", "java.exe");
        if (configured is not null && File.Exists(configured))
            return configured;

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var folder in path.Split(Path.PathSeparator))
        {
            var candidate = Path.Combine(folder.Trim('"'), "java.exe");
            if (File.Exists(candidate))
                return candidate;
        }

        throw new InvalidOperationException("Java was not found. Install JDK 17 and set JAVA_HOME (for example C:\\Android\\jdk17\\jdk-17.0.21.1+2).");
    }

    private static async Task ValidateJavaAsync(
        string java,
        string workingDirectory,
        CancellationToken token)
    {
        // Capture the actual runtime version: Gradle's Android plugin requires JDK 17+.
        var start = new ProcessStartInfo(java)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        start.ArgumentList.Add("-version");
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Java.");
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        var details = (await stdout) + Environment.NewLine + (await stderr);
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Java could not run: " + details.Trim());

        var match = Regex.Match(details, @"version\s+""?(\d+)(?:\.(\d+))?", RegexOptions.IgnoreCase);
        if (!match.Success)
            throw new InvalidOperationException("Could not determine the installed Java version. Install JDK 17 or newer.");
        var major = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (major == 1 && match.Groups[2].Success)
            major = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (major < 17)
            throw new InvalidOperationException($"JDK 17 or newer is required for Android export. Detected Java {major}.");
    }

    private static async Task ValidateGradleAsync(
        string gradle,
        string workingDirectory,
        Action<string> log,
        CancellationToken token)
    {
        var isBatch = OperatingSystem.IsWindows() && Path.GetExtension(gradle).Equals(".bat", StringComparison.OrdinalIgnoreCase);
        var start = new ProcessStartInfo(isBatch ? (Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe") : gradle)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (isBatch)
        {
            start.ArgumentList.Add("/d");
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("\"" + gradle + "\" --version");
        }
        else
        {
            start.ArgumentList.Add("--version");
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Gradle.");
        var stdout = process.StandardOutput.ReadToEndAsync(token);
        var stderr = process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        var details = (await stdout) + Environment.NewLine + (await stderr);
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Gradle version check failed: " + details.Trim());

        var match = Regex.Match(details, @"Gradle\s+(\d+)\.(\d+)", RegexOptions.IgnoreCase);
        if (!match.Success)
            throw new InvalidOperationException("Could not determine the installed Gradle version.");
        var major = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var minor = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        if (major != 8 || minor < 9)
            throw new InvalidOperationException($"Gradle {RequiredGradleVersion} or newer in the 8.x series is required. Detected Gradle {major}.{minor}.");
        log("Using Gradle " + major + "." + minor + ".");
    }

    private static string FindGradle()
    {
        var home = Environment.GetEnvironmentVariable("GRADLE_HOME");
        if (!string.IsNullOrWhiteSpace(home))
        {
            var candidate = Path.Combine(home, "bin", OperatingSystem.IsWindows() ? "gradle.bat" : "gradle");
            if (File.Exists(candidate)) return candidate;
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var folder in path.Split(Path.PathSeparator))
        {
            var candidate = Path.Combine(folder.Trim('"'), OperatingSystem.IsWindows() ? "gradle.bat" : "gradle");
            if (File.Exists(candidate)) return candidate;
        }

        throw new InvalidOperationException("Gradle was not found. Set GRADLE_HOME to your Gradle 8.9 installation (for example C:\\Android\\gradle-8.9).");
    }

    private static Version ParseVersion(string value)
    {
        var numeric = value.Split('-', '+')[0];
        if (!Version.TryParse(numeric, out var parsed))
            throw new InvalidOperationException("Android app version must contain numeric major.minor.patch values, such as 1.0.0.");
        return new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build), 0);
    }

    private static string SafeName(string value)
    {
        var safe = Regex.Replace(value.Trim(), @"[^A-Za-z0-9_-]+", "-").Trim('-', '_');
        return string.IsNullOrWhiteSpace(safe) ? "AndroidApp" : safe;
    }

    private static string EscapeGroovy(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("'", "\\'", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal).Replace("\n", "", StringComparison.Ordinal);

    private static string EscapeXml(string value) => System.Security.SecurityElement.Escape(value) ?? "";

    private static void CopySourceForBuild(string source, string destination)
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", "node_modules", ".venv", "venv", "__pycache__", "bin", "obj", ".idea", ".vs"
        };
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            File.Copy(file, Path.Combine(destination, info.Name), overwrite: true);
        }

        foreach (var folder in Directory.GetDirectories(source))
        {
            var info = new DirectoryInfo(folder);
            if (excluded.Contains(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            CopySourceForBuild(folder, Path.Combine(destination, info.Name));
        }
    }

    private static void CopyWebAssets(string source, string destination)
    {
        var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", "node_modules", ".idea", ".vs", "__tests__", "coverage"
        };
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
        {
            var info = new FileInfo(file);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            if (Path.GetExtension(file).Equals(".map", StringComparison.OrdinalIgnoreCase))
                continue;
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        }

        foreach (var folder in Directory.GetDirectories(source))
        {
            var info = new DirectoryInfo(folder);
            if (excluded.Contains(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            CopyWebAssets(folder, Path.Combine(destination, info.Name));
        }
    }

    private const string SettingsGradle = """
        pluginManagement {
            repositories {
                google()
                mavenCentral()
                gradlePluginPortal()
            }
        }
        dependencyResolutionManagement {
            repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
            repositories {
                google()
                mavenCentral()
            }
        }
        rootProject.name = 'RepoForgeAndroid'
        include ':app'
        """;

    private const string RootGradle = """
        plugins {
            id 'com.android.application' version '8.7.3' apply false
        }
        """;

    private const string GradleProperties = """
        org.gradle.jvmargs=-Xmx2048m -Dfile.encoding=UTF-8
        org.gradle.parallel=false
        android.useAndroidX=true
        android.nonTransitiveRClass=true
        """;

    private const string AppGradle = """
        plugins {
            id 'com.android.application'
        }

        android {
            namespace '__PACKAGE_ID__'
            compileSdk 35

            defaultConfig {
                applicationId '__PACKAGE_ID__'
                minSdk 23
                targetSdk 35
                versionCode __VERSION_CODE__
                versionName '__VERSION_NAME__'
                resConfigs 'en'
            }

            compileOptions {
                sourceCompatibility JavaVersion.VERSION_17
                targetCompatibility JavaVersion.VERSION_17
            }

            buildTypes {
                debug {
                    minifyEnabled true
                    shrinkResources true
                    proguardFiles getDefaultProguardFile('proguard-android-optimize.txt'), 'proguard-rules.pro'
                }
            }
        }

        dependencies {
            implementation 'androidx.webkit:webkit:1.12.1'
        }
        """;

    private const string Manifest = """
        <manifest xmlns:android="http://schemas.android.com/apk/res/android">
            <uses-permission android:name="android.permission.INTERNET" />
            <application
                android:allowBackup="false"
                android:label="@string/app_name"
                android:supportsRtl="true"
                android:theme="@android:style/Theme.Material.Light.NoActionBar">
                <meta-data android:name="com.repoforge.publisher" android:value="@string/app_publisher" />
                <activity
                    android:name=".MainActivity"
                    android:configChanges="keyboard|keyboardHidden|orientation|screenSize"
                    android:exported="true">
                    <intent-filter>
                        <action android:name="android.intent.action.MAIN" />
                        <category android:name="android.intent.category.LAUNCHER" />
                    </intent-filter>
                </activity>
            </application>
        </manifest>
        """;

    private const string Strings = """
        <resources>
            <string name="app_name">__APP_NAME__</string>
            <string name="app_publisher">__PUBLISHER__</string>
        </resources>
        """;

    private const string MainActivity = """
        package __PACKAGE_DECLARATION__;

        import android.app.Activity;
        import android.content.Intent;
        import android.net.Uri;
        import android.os.Bundle;
        import android.webkit.WebResourceRequest;
        import android.webkit.WebResourceResponse;
        import android.webkit.WebSettings;
        import android.webkit.WebView;
        import android.webkit.WebViewClient;
        import androidx.webkit.WebViewAssetLoader;
        import java.io.IOException;

        public final class MainActivity extends Activity {
            private WebView webView;
            private WebViewAssetLoader assetLoader;

            @Override
            protected void onCreate(Bundle savedInstanceState) {
                super.onCreate(savedInstanceState);
                webView = new WebView(this);
                assetLoader = new WebViewAssetLoader.Builder()
                    .addPathHandler("/", new WebViewAssetLoader.AssetsPathHandler(this))
                    .build();
                webView.setWebViewClient(new WebViewClient() {
                    @Override
                    public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                        Uri uri = request.getUrl();
                        WebResourceResponse local = assetLoader.shouldInterceptRequest(uri);
                        if (local != null) return local;
                        if ("appassets.androidplatform.net".equalsIgnoreCase(uri.getHost())
                                && uri.getPath() != null && !uri.getPath().contains(".")) {
                            try {
                                return new WebResourceResponse("text/html", "UTF-8", MainActivity.this.getAssets().open("index.html"));
                            } catch (IOException ignored) {
                                return null;
                            }
                        }
                        return null;
                    }

                    @Override
                    public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest request) {
                        Uri uri = request.getUrl();
                        if ("appassets.androidplatform.net".equalsIgnoreCase(uri.getHost())) return false;
                        String scheme = uri.getScheme();
                        if ("https".equalsIgnoreCase(scheme) || "http".equalsIgnoreCase(scheme)) {
                            MainActivity.this.startActivity(new Intent(Intent.ACTION_VIEW, uri));
                            return true;
                        }
                        return false;
                    }
                });
                WebSettings settings = webView.getSettings();
                settings.setJavaScriptEnabled(true);
                settings.setDomStorageEnabled(true);
                settings.setAllowFileAccess(false);
                settings.setAllowContentAccess(false);
                setContentView(webView);
                webView.loadUrl("https://appassets.androidplatform.net/index.html");
            }

            @Override
            public void onBackPressed() {
                if (webView != null && webView.canGoBack()) {
                    webView.goBack();
                    return;
                }
                super.onBackPressed();
            }

            @Override
            protected void onDestroy() {
                if (webView != null) {
                    webView.loadUrl("about:blank");
                    webView.destroy();
                    webView = null;
                }
                super.onDestroy();
            }
        }
        """;
}
