using System.Diagnostics;
using RepoForge.Ui;

namespace RepoForge;

// Window composition. The build pipeline lives in MainForm.Build.cs.
public sealed partial class MainForm : Form
{
    private readonly TextBox _repository = new() { PlaceholderText = "Git URL, GitHub /tree/branch/folder URL, or local folder path" };
    private readonly ForgeButton _browseSource = new() { Text = "Browse", IconName = "folder-open" };
    private readonly TextBox _branch = new() { PlaceholderText = "Default branch (leave blank)" };
    private readonly TextBox _dotnetPath = new() { PlaceholderText = "Auto-detect from PATH, or select dotnet.exe" };
    private readonly ForgeSelect _sdk = new() { EmptyText = "No SDK detected" };
    private readonly TextBox _project = new() { PlaceholderText = "Auto-detect, or a path relative to the repository root" };
    private readonly TextBox _output = new() { PlaceholderText = "Folder for the finished build" };
    private readonly TextBox _appName = new() { PlaceholderText = "Defaults to the project folder or package name" };
    private readonly TextBox _appVersion = new() { Text = "1.0.0", PlaceholderText = "1.0.0" };
    private readonly TextBox _publisher = new() { PlaceholderText = "Company or publisher name (optional)" };
    private readonly TextBox _packageId = new() { PlaceholderText = "Auto-generated, or com.example.app" };
    private readonly ForgeSelect _platform = new();
    private readonly ForgeSelect _runtime = new();
    private readonly ForgeSelect _deployment = new();
    private readonly ForgeSelect _configuration = new();
    private readonly TextBox _technology = new() { ReadOnly = true, TabStop = false, Text = "Detected when the build starts" };
    private readonly ForgeCheck _singleFile = new() { Text = "Single-file publishing", Hint = "Bundle managed dependencies into one executable", Checked = true };
    private readonly ForgeCheck _compression = new() { Text = "Compression", Hint = "Compress the single-file bundle (slower publish)", Checked = true };
    private readonly ForgeCheck _nativeBundle = new() { Text = "Bundle native libraries", Hint = "Self-extract them at launch" };
    private readonly ForgeCheck _trim = new() { Text = "Trimming", Hint = "Remove unused code (may break reflection or plugins)" };
    private readonly ForgeCheck _readyToRun = new() { Text = "ReadyToRun", Hint = "Precompile for faster startup (may increase size)" };
    private readonly ForgeCheck _cleanOutput = new() { Text = "Clear output folder", Hint = "Delete previous files before publishing", Checked = true };
    private readonly ForgeCheck _makeInstaller = new() { Text = "Installer", Hint = "Generate an Inno Setup installer when available" };
    private readonly ForgeButton _detect = new() { Text = "Refresh", IconName = "refresh-cw", AccessibleName = "Refresh SDKs" };
    private readonly ForgeButton _browseDotnet = new() { Text = "Browse", IconName = "folder-open" };
    private readonly ForgeButton _browseProject = new() { Text = "Auto", IconName = "wand-sparkles" };
    private readonly ForgeButton _browseOutput = new() { Text = "Browse", IconName = "folder-open" };
    private readonly ForgeButton _build = new() { Text = "Build project", IconName = "play", Kind = ButtonKind.Primary };
    private readonly ForgeButton _cancel = new() { Text = "Cancel", IconName = "square", Kind = ButtonKind.Destructive, Enabled = false };
    private readonly ForgeButton _layoutButton = new() { IconName = "settings", Kind = ButtonKind.Tertiary, AccessibleName = "Layout options" };
    private readonly ProgressLine _progress = new();
    private readonly Label _status = new() { Text = "Ready — connect a repository to get started." };
    private readonly RichTextBox _log = new();
    private readonly ContextMenuStrip _layoutMenu = new() { ShowImageMargin = false };
    private readonly List<SdkInfo> _sdks = [];
    private CancellationTokenSource? _buildCts;
    private Process? _activeProcess;
    private string? _resolvedDotnet;
    private SectionHost _host = null!;
    private Section _activitySection = null!;
    private ActivityBody _activity = null!;
    private HeaderBar _header = null!;

    public MainForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "RepoForge";
        StartPosition = FormStartPosition.CenterScreen;
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("RepoForge.repoforge.ico")
            ?? throw new InvalidOperationException("The embedded RepoForge icon was not found."))
        {
            Icon = new Icon(iconStream);
        }
        BackColor = Theme.Canvas;
        ForeColor = Theme.Text;
        Font = Fonts.For(this, FontRole.Body);

        _platform.Items.AddRange(["Windows desktop", "Android APK"]);
        _platform.SelectedIndex = 0;
        _runtime.Items.AddRange(["win-x64", "win-x86", "win-arm64"]);
        _runtime.SelectedIndex = 0;
        _deployment.Items.AddRange([
            "Self-contained — includes .NET runtime",
            "Framework-dependent — smaller output"
        ]);
        _deployment.SelectedIndex = 0;
        _configuration.Items.AddRange(["Release", "Debug"]);
        _configuration.SelectedIndex = 0;
        _output.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "RepoForge Builds");

        BuildLayout();
        _platform.SelectedIndexChanged += (_, _) => UpdateTargetControls();
        UpdateTargetControls();
        ResumeLayout(true);

        Shown += async (_, _) => await DetectSdksAsync();
        _detect.Click += async (_, _) => await DetectSdksAsync();
        _browseSource.Click += (_, _) => BrowseSource();
        _browseDotnet.Click += (_, _) => BrowseDotnet();
        _browseProject.Click += (_, _) => _project.Clear();
        _browseOutput.Click += (_, _) => BrowseOutput();
        _build.Click += async (_, _) => await BuildAsync();
        _cancel.Click += (_, _) => _buildCts?.Cancel();

        FormClosing += (_, _) =>
        {
            try
            {
                _buildCts?.Cancel();
                _activeProcess?.Kill(true);
            }
            catch
            {
                // The process may already have exited.
            }
        };

        Disposed += (_, _) => _layoutMenu.Dispose();
    }

    private void UpdateTargetControls()
    {
        var windowsTarget = _platform.SelectedIndex == 0;
        _sdk.Enabled = windowsTarget;
        _detect.Enabled = windowsTarget;
        _dotnetPath.Enabled = windowsTarget;
        _browseDotnet.Enabled = windowsTarget;
        _runtime.Enabled = windowsTarget;
        _configuration.Enabled = windowsTarget;
        _deployment.Enabled = windowsTarget;
        _singleFile.Enabled = windowsTarget;
        _compression.Enabled = windowsTarget;
        _nativeBundle.Enabled = windowsTarget;
        _trim.Enabled = windowsTarget;
        _readyToRun.Enabled = windowsTarget;
        _makeInstaller.Enabled = windowsTarget;
        _packageId.Enabled = !windowsTarget;
        _build.Text = windowsTarget ? "Build project" : "Build APK";
    }

    private void BuildLayout()
    {
        var repository = new FieldGrid();
        repository.Add("Git repository URL or local project folder", _repository, _browseSource, wide: true);
        repository.Add("Branch / tag", _branch);
        repository.Add("Detected technology", _technology);
        repository.Add("Project path", _project, _browseProject, wide: true);

        var configuration = new FieldGrid();
        configuration.Add("Export target", _platform, wide: true);
        configuration.Add(".NET SDK (when needed)", _sdk, _detect, wide: true);
        configuration.Add("dotnet.exe", _dotnetPath, _browseDotnet, wide: true);
        configuration.Add("Target runtime", _runtime);
        configuration.Add("Configuration", _configuration);
        configuration.Add("Deployment type", _deployment, wide: true);
        configuration.Add("Application name", _appName);
        configuration.Add("Version", _appVersion);
        configuration.Add("Publisher / company", _publisher, wide: true);
        configuration.Add("Android package ID", _packageId, wide: true);

        var options = new OptionGrid();
        options.Add(_singleFile, _compression, _nativeBundle, _trim, _readyToRun, _makeInstaller);

        var output = new FieldGrid();
        output.Add("Destination folder", _output, _browseOutput, wide: true);
        output.AddFooter(_cleanOutput, 56);

        _activity = new ActivityBody(_status, _progress, _log);
        _activitySection = new Section(
            "activity",
            "Build Activity",
            "Progress, status and live build log",
            "terminal",
            _activity)
        {
            Stretch = true
        };

        var state = new LayoutState(
            ("repository", 0),
            ("configuration", 0),
            ("options", 0),
            ("output", 1),
            ("activity", 1));

        _host = new SectionHost(state, LayoutState.DefaultPath)
        {
            Dock = DockStyle.Fill
        };

        _host.AddSection(new Section(
            "repository",
            "Repository",
            "Source to clone and build",
            "git-branch",
            repository));

        _host.AddSection(new Section(
            "configuration",
            "Build Configuration",
            "SDK, runtime and deployment",
            "sliders-horizontal",
            configuration));

        _host.AddSection(new Section(
            "options",
            "Build Options",
            ".NET publishing and packaging",
            "hammer",
            options));

        _host.AddSection(new Section(
            "output",
            "Output",
            "Where the finished build is written",
            "folder",
            output));

        _host.AddSection(_activitySection);

        _layoutMenu.Items.Add(
            "Expand all sections",
            null,
            (_, _) => _host.SetAllExpanded(true));

        _layoutMenu.Items.Add(
            "Collapse all sections",
            null,
            (_, _) => _host.SetAllExpanded(false));

        _layoutMenu.Items.Add(
            "Reset layout",
            null,
            (_, _) => _host.ResetLayout());

        _layoutButton.Click += (_, _) =>
        {
            _layoutMenu.Font = Fonts.For(this, FontRole.Body);
            _layoutMenu.Show(
                _layoutButton,
                new Point(0, _layoutButton.Height + Theme.S(this, 4)));
        };

        _header = new HeaderBar(
            Icon!,
            _build,
            _cancel,
            _layoutButton);

        Controls.Add(_host);
        Controls.Add(_header);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        // Size the window using the actual monitor DPI and working area.
        var area = Screen.FromControl(this).WorkingArea;

        _header.Height = Theme.S(this, 80);

        MinimumSize = new Size(
            Math.Min(Theme.S(this, 720), area.Width),
            Math.Min(Theme.S(this, 560), area.Height));

        Size = new Size(
            Math.Min(Theme.S(this, 1280), area.Width),
            Math.Min(Theme.S(this, 900), area.Height));

        Location = new Point(
            area.X + (area.Width - Width) / 2,
            area.Y + (area.Height - Height) / 2);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);

        Font = Fonts.For(this, FontRole.Body);
        _header.Height = Theme.S(this, 80);
        _header.PerformLayout();
        _host.Arrange();
        Invalidate(true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
            _host.CancelDrag();

        return base.ProcessCmdKey(ref msg, keyData);
    }
}
