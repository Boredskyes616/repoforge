using System.Text;

namespace RepoForge;

internal static class WebViewDesktopPackager
{
    private const string WebView2Version = "1.0.2903.40";

    public static async Task PackageAsync(
        string webRoot,
        string output,
        string appName,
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
        await File.WriteAllTextAsync(project, ProjectFile, token);
        await File.WriteAllTextAsync(Path.Combine(host, "Program.cs"), ProgramFile, token);
        await File.WriteAllTextAsync(Path.Combine(host, "MainForm.cs"), MainFormFile, token);

        try
        {
            log("Packaging web application as a Windows desktop app using Microsoft WebView2...");
            log("WebView2 runtime is required on the target Windows machine.");
            await run("dotnet", [
                "publish", project, "-c", "Release", "-r", "win-x64",
                "--self-contained", "true", "-o", output,
                "-p:PublishSingleFile=true",
                "-p:IncludeAllContentForSelfExtract=true",
                "-p:EnableCompressionInSingleFile=false",
                "-p:DebugType=None", "-p:DebugSymbols=false",
                "-p:PublishTrimmed=false"
            ], host, token);
            log("Windows desktop application created: " + Path.Combine(output, safeName + ".exe"));
        }
        finally
        {
            try { if (Directory.Exists(host)) Directory.Delete(host, true); }
            catch (Exception ex) { log("Temporary WebView2 host cleanup warning: " + ex.Message); }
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
            <ApplicationManifest>app.manifest</ApplicationManifest>
            <AssemblyName>__APP_NAME__</AssemblyName>
            <RootNamespace>GeneratedWebViewHost</RootNamespace>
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
                Text = "__WINDOW_TITLE__";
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

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
        foreach (var directory in Directory.GetDirectories(source))
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
    }

    private static string SafeName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Select(c =>
            invalid.Contains(c) || !(char.IsLetterOrDigit(c) || c is '-' or '_') ? '-' : c).ToArray()).Trim('-', '.');
        return string.IsNullOrWhiteSpace(safe) ? "DesktopApp" : safe;
    }
}
