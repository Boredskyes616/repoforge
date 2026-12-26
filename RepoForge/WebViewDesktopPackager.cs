using System.Text.Json;

namespace RepoForge;

internal static class WebViewDesktopPackager
{
    public static async Task PackageAsync(
        string webRoot,
        string output,
        string appName,
        string runtime,
        string applicationVersion,
        string publisher,
        Func<string, IReadOnlyList<string>, string, CancellationToken, Task> run,
        Action<string> log,
        CancellationToken token)
    {
        var index = Path.Combine(webRoot, "index.html");
        if (!File.Exists(index))
            throw new InvalidOperationException("The web build completed, but no index.html was found. RepoForge cannot create a WebView2 desktop application without a browser entry point.");

        var host = Path.Combine(Path.GetTempPath(), "RepoForge", "WebViewHost-" + Guid.NewGuid().ToString("N"));
        var assets = Path.Combine(host, "wwwroot");
        Directory.CreateDirectory(assets);
        CopyDirectory(webRoot, assets);

        var safeName = SafeName(appName);
        var project = Path.Combine(host, safeName + ".csproj");
        var numericVersion = applicationVersion.Split('-', '+')[0];
        var parsedVersion = Version.Parse(numericVersion);
        var assemblyVersion = $"{parsedVersion.Major}.{parsedVersion.Minor}.{Math.Max(0, parsedVersion.Build)}.{Math.Max(0, parsedVersion.Revision)}";
        var projectContent = ProjectFile
            .Replace("__APP_NAME__", safeName, StringComparison.Ordinal)
            .Replace("__PRODUCT_NAME__", System.Security.SecurityElement.Escape(appName) ?? safeName, StringComparison.Ordinal)
            .Replace("__APP_VERSION__", System.Security.SecurityElement.Escape(applicationVersion) ?? "1.0.0", StringComparison.Ordinal)
            .Replace("__ASSEMBLY_VERSION__", assemblyVersion, StringComparison.Ordinal)
            .Replace("__PUBLISHER__", System.Security.SecurityElement.Escape(publisher) ?? string.Empty, StringComparison.Ordinal);
        await File.WriteAllTextAsync(project, projectContent, token);
        await File.WriteAllTextAsync(Path.Combine(host, "Program.cs"), ProgramFile, token);
        await File.WriteAllTextAsync(Path.Combine(host, "MainForm.cs"), MainFormFile.Replace("__WINDOW_TITLE__", JsonSerializer.Serialize(appName)), token);

        try
        {
            log("Packaging web application as a Windows desktop app using Microsoft WebView2...");
            log("WebView2 runtime is required on the target Windows machine.");
            await run("dotnet", [
                "publish", project, "-c", "Release", "-r", runtime,
                "--self-contained", "true", "-o", output,
                "-p:PublishSingleFile=true",
                "-p:EnableCompressionInSingleFile=true",
                "-p:IncludeNativeLibrariesForSelfExtract=true",
                "-p:SatelliteResourceLanguages=en",
                "-p:DebugType=None", "-p:DebugSymbols=false",
                "-p:PublishTrimmed=false"
            ], host, token);
            var executable = Path.Combine(output, safeName + ".exe");
            if (!File.Exists(executable))
                throw new InvalidOperationException("WebView2 packaging completed, but the expected Windows executable was not produced: " + executable);

            log("Windows desktop application created: " + executable);
        }
        finally
        {
            if (Directory.Exists(host))
            {
                Exception? cleanupError = null;
                for (var attempt = 1; attempt <= 5; attempt++)
                {
                    try
                    {
                        ClearReadOnlyAttributes(host);
                        Directory.Delete(host, true);
                        cleanupError = null;
                        break;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        cleanupError = ex;
                        await Task.Delay(attempt * 200);
                    }
                }

                if (cleanupError is not null)
                    log("Temporary WebView2 host cleanup warning: " + cleanupError.Message);
            }
        }
    }

    private const string ProjectFile = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>WinExe</OutputType>
            <TargetFramework>net8.0-windows</TargetFramework>
            <UseWindowsForms>true</UseWindowsForms>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <AssemblyName>__APP_NAME__</AssemblyName>
            <RootNamespace>GeneratedWebViewHost</RootNamespace>
            <Product>__PRODUCT_NAME__</Product>
            <Version>__APP_VERSION__</Version>
            <AssemblyVersion>__ASSEMBLY_VERSION__</AssemblyVersion>
            <FileVersion>__ASSEMBLY_VERSION__</FileVersion>
            <Company>__PUBLISHER__</Company>
            <NeutralLanguage>en-US</NeutralLanguage>
            <SatelliteResourceLanguages>en</SatelliteResourceLanguages>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.Web.WebView2" Version="1.0.2903.40" />
            <Content Include="wwwroot\**\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
          </ItemGroup>
        </Project>
        """;

    private const string ProgramFile = """
        namespace GeneratedWebViewHost;

        internal static class Program
        {
            [STAThread]
            private static void Main()
            {
                ApplicationConfiguration.Initialize();
                Application.Run(new MainForm());
            }
        }
        """;

    private const string MainFormFile = """
        using Microsoft.Web.WebView2.Core;
        using Microsoft.Web.WebView2.WinForms;

        namespace GeneratedWebViewHost;

        internal sealed class MainForm : Form
        {
            private readonly WebView2 _web = new() { Dock = DockStyle.Fill };

            public MainForm()
            {
                Text = __WINDOW_TITLE__;
                Width = 1280;
                Height = 820;
                MinimumSize = new Size(760, 520);
                StartPosition = FormStartPosition.CenterScreen;
                Controls.Add(_web);
                Shown += InitializeBrowserAsync;
            }

            private async void InitializeBrowserAsync(object? sender, EventArgs e)
            {
                try
                {
                    await _web.EnsureCoreWebView2Async();
                    _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                    _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
                    _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                        "app.local",
                        Path.Combine(AppContext.BaseDirectory, "wwwroot"),
                        CoreWebView2HostResourceAccessKind.Allow);
                    _web.CoreWebView2.Navigate("https://app.local/index.html");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this,
                        "This application requires the Microsoft Edge WebView2 Runtime.\n\n" +
                        "Install the Evergreen WebView2 Runtime from:\nhttps://developer.microsoft.com/microsoft-edge/webview2/\n\n" +
                        "Details: " + ex.Message,
                        Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Close();
                }
            }
        }
        """;

    private static readonly HashSet<string> ExcludedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", "node_modules", ".venv", "venv", "__pycache__", "bin", "obj", ".idea", ".vs"
    };

    private static void CopyDirectory(string source, string destination)
    {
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

        foreach (var directory in Directory.GetDirectories(source))
        {
            var info = new DirectoryInfo(directory);
            if (ExcludedDirectories.Contains(info.Name) || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                continue;
            CopyDirectory(directory, Path.Combine(destination, info.Name));
        }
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

        foreach (var folder in Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories).Prepend(directory))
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

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(c =>
            invalid.Contains(c) || !(char.IsLetterOrDigit(c) || c is '-' or '_') ? '-' : c).ToArray()).Trim('-', '.');
        return string.IsNullOrWhiteSpace(safe) ? "DesktopApp" : safe;
    }
}
