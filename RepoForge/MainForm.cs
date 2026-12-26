using System.Diagnostics;
using System.Text.Json;
using RepoForge.Controls;

namespace RepoForge;

public sealed class MainForm : Form
{
    // Repository controls
    private readonly ModernTextBox _repository = new() { PlaceholderText = "https://github.com/owner/repository.git", Monospace = true };
    private readonly ModernTextBox _branch = new() { PlaceholderText = "Default branch (leave blank)" };
    private readonly ModernTextBox _project = new() { PlaceholderText = "Auto-detect relative to root", Monospace = true };
    private readonly ModernButton _autoProject = new() { Text = "Auto", Variant = ButtonVariant.Secondary };
    private readonly DetectionBanner _detectionBanner = new();

    // Build configuration controls
    private readonly ModernComboBox _sdk = new();
    private readonly ModernButton _refreshSdks = new() { Text = "Refresh", Variant = ButtonVariant.Secondary, Icon = AppIcon.Refresh };
    private readonly ModernTextBox _dotnetPath = new() { PlaceholderText = "Auto-detect from PATH", Monospace = true };
    private readonly ModernButton _browseDotnet = new() { Text = "Browse", Variant = ButtonVariant.Secondary, Icon = AppIcon.FolderOpen };
    private readonly ModernComboBox _runtime = new();
    private readonly ModernComboBox _deployment = new();
    private readonly ModernComboBox _configuration = new();

    // Build options controls (exact original defaults)
    private readonly ModernCheckBox _singleFile = new() { Text = "Single-file executable", Description = "Bundle managed dependencies into one executable", Checked = true };
    private readonly ModernCheckBox _compression = new() { Text = "Compress single-file bundle", Description = "Reduce output size when single-file is enabled", Checked = true };
    private readonly ModernCheckBox _nativeBundle = new() { Text = "Bundle native libraries", Description = "Self-extract native binaries at launch", Checked = true };
    private readonly ModernCheckBox _trim = new() { Text = "Trim unused code", Description = "May break reflection or dynamic plugins" };
    private readonly ModernCheckBox _readyToRun = new() { Text = "ReadyToRun", Description = "Faster startup; may increase output size" };
    private readonly ModernCheckBox _makeInstaller = new() { Text = "Generate Inno Setup installer", Description = "Runs automatically when ISCC.exe is available" };
    private readonly ModernCheckBox _cleanOutput = new() { Text = "Clear output folder before publishing", Description = "Removes stale artifacts from earlier runs", Checked = true };

    // Output controls
    private readonly ModernTextBox _output = new() { Monospace = true };
    private readonly ModernButton _browseOutput = new() { Text = "Browse", Variant = ButtonVariant.Secondary, Icon = AppIcon.FolderOpen };
    private readonly Panel _artifactBar = new() { Visible = false, Height = 46, BackColor = Theme.BgSurface };
    private readonly Label _artifactSummary = new() { AutoSize = true, ForeColor = Theme.TextSecondary };
    private readonly ModernButton _openOutput = new() { Text = "Open folder", Variant = ButtonVariant.Secondary, Icon = AppIcon.ExternalLink };

    // Activity & log controls
    private readonly Panel _statusRow = new() { Height = 26, BackColor = Theme.BgSurface };
    private readonly Label _statusLabel = new() { Text = "Ready — connect a repository to get started.", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ModernProgressBar _progress = new() { Dock = DockStyle.Top, Height = 6 };
    private readonly Panel _logFrame = new() { Dock = DockStyle.Fill, BackColor = Theme.BgLog, Padding = new Padding(12, 10, 12, 10) };
    private readonly RichTextBox _log = new() { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.BgLog, ForeColor = Theme.TextPrimary };
    private readonly ModernButton _copyLog = new() { Text = "Copy log", Variant = ButtonVariant.Tertiary, Compact = true, Icon = AppIcon.Copy, IconSize = 13, Enabled = false };
    private readonly ModernButton _clearLog = new() { Text = "Clear", Variant = ButtonVariant.Tertiary, Compact = true, Icon = AppIcon.Trash, IconSize = 13, Enabled = false };

    // Topbar actions
    private readonly Panel _topBar = new() { Dock = DockStyle.Top, Height = 64, BackColor = Theme.BgSurface };
    private readonly Panel _topBarInner = new() { BackColor = Theme.BgSurface };
    private readonly PictureBox _brandIcon = new() { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.BgSurface };
    private readonly Label _brandWordmark = new() { Text = "RepoForge", AutoSize = true, BackColor = Theme.BgSurface, ForeColor = Theme.TextPrimary };
    private readonly ModernButton _resetLayout = new() { Text = "Reset layout", Variant = ButtonVariant.Tertiary, Icon = AppIcon.RotateCcw, IconSize = 14, Visible = false };
    private readonly ModernButton _cancel = new() { Text = "Cancel", Variant = ButtonVariant.Destructive, Icon = AppIcon.Stop, IconSize = 12, Enabled = false };
    private readonly ModernButton _build = new() { Text = "Build Project", Variant = ButtonVariant.Primary, Icon = AppIcon.Play, IconSize = 13 };

    // Layout & state
    private readonly DraggableSectionHost _host = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<string, DraggableSectionPanel> _sections = new(StringComparer.OrdinalIgnoreCase);
    private readonly UiSettings _settings;
    private readonly List<SdkInfo> _sdks = [];
    private CancellationTokenSource? _buildCts;
    private Process? _activeProcess;
    private string? _lastOutputDir;
    private VisualBuildState _visualState = VisualBuildState.Idle;
    private System.Windows.Forms.Timer? _copyResetTimer;

    private enum VisualBuildState { Idle, Running, Succeeded, Failed, Cancelled }

    public MainForm()
    {
        _settings = UiSettings.Load();

        Text = "RepoForge";
        Icon = RepoForgeIcon.Create();
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(860, 640);
        Size = new Size(1180, 960);
        BackColor = Theme.BgCanvas;
        ForeColor = Theme.TextPrimary;
        Font = Theme.BodyFont(9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;

        _brandIcon.Image = RepoForgeIcon.RenderBitmap(64);
        _brandWordmark.Font = Theme.DisplayFont(13.5f, FontStyle.Bold);
        _statusLabel.Font = Theme.BodyFont(9f);
        _statusLabel.ForeColor = Theme.TextSecondary;
        _log.Font = Theme.MonoFont(8.75f);

        _runtime.Items.AddRange(["win-x64 (64-bit Windows)", "win-x86 (32-bit Windows)", "win-arm64 (ARM64 Windows)"]);
        _runtime.SelectedIndex = 0;
        _deployment.Items.AddRange(["Self-contained — includes .NET runtime", "Framework-dependent — smaller output"]);
        _deployment.SelectedIndex = 0;
        _configuration.Items.AddRange(["Release", "Debug"]);
        _configuration.SelectedIndex = 0;
        _output.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RepoForge Builds");

        BuildLayout();
        WireEvents();
        UpdateResetLayoutVisibility();
    }

    private void BuildLayout()
    {
        // Top Bar
        _topBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, 0, _topBar.Height - 1, _topBar.Width, _topBar.Height - 1);
        };
        _topBarInner.Controls.AddRange([_brandIcon, _brandWordmark, _resetLayout, _cancel, _build]);
        _topBar.Controls.Add(_topBarInner);
        _topBar.Resize += (_, _) => LayoutTopBar();

        // Intro Header Row inside workspace scroll host
        var intro = new Panel { BackColor = Theme.BgCanvas, Height = 28 };
        var introSubtitle = new Label
        {
            Text = "Multi-language build workbench for cloning Git repositories and packaging release artifacts",
            ForeColor = Theme.TextSecondary,
            Font = Theme.BodyFont(9.25f),
            AutoSize = true,
            BackColor = Theme.BgCanvas
        };
        var introHint = new Label
        {
            Text = "Drag section headers to rearrange  ·  Layout saved automatically",
            ForeColor = Theme.TextMuted,
            Font = Theme.BodyFont(8.25f),
            AutoSize = true,
            BackColor = Theme.BgCanvas
        };
        intro.Controls.Add(introSubtitle);
        intro.Controls.Add(introHint);
        intro.Layout += (_, _) =>
        {
            introSubtitle.Location = new Point(2, (intro.Height - introSubtitle.Height) / 2);
            introHint.Visible = intro.Width > introSubtitle.Width + introHint.Width + 24;
            introHint.Location = new Point(Math.Max(0, intro.Width - introHint.Width - 2), (intro.Height - introHint.Height) / 2);
        };
        _host.SetIntroHeader(intro);

        // 5 Draggable, Collapsible Major Sections
        var repositorySection = CreateRepositorySection();
        var configSection = CreateConfigurationSection();
        var optionsSection = CreateOptionsSection();
        var outputSection = CreateOutputSection();
        var activitySection = CreateActivitySection();

        foreach (var section in new[] { repositorySection, configSection, optionsSection, outputSection, activitySection })
        {
            _sections[section.SectionId] = section;
            section.ExpandedChanged += (_, _) => PersistUiSettings();
            _host.AddSection(section);
        }

        _host.ApplyOrder(_settings.SectionOrder);
        _host.OrderChanged += (_, _) => PersistUiSettings();

        Controls.Add(_host);
        Controls.Add(_topBar);
        LayoutTopBar();
    }

    private void LayoutTopBar()
    {
        var scale = Theme.DpiScale(this);
        var h = (int)Math.Round(64 * scale);
        if (_topBar.Height != h) _topBar.Height = h;

        var padX = (int)Math.Round(Theme.Space24 * scale);
        var maxW = (int)Math.Round(1120 * scale);
        var innerW = Math.Min(maxW, Math.Max(320, _topBar.ClientSize.Width - padX * 2));
        var innerLeft = Math.Max(padX, (_topBar.ClientSize.Width - innerW) / 2);
        _topBarInner.SetBounds(innerLeft, 0, innerW, h - 1);

        var iconSz = (int)Math.Round(32 * scale);
        _brandIcon.SetBounds(0, (h - iconSz) / 2, iconSz, iconSz);
        _brandWordmark.Location = new Point(_brandIcon.Right + (int)Math.Round(10 * scale), (h - _brandWordmark.Height) / 2);

        _build.UpdatePreferredSize();
        _cancel.UpdatePreferredSize();
        _resetLayout.UpdatePreferredSize();

        var gap = (int)Math.Round(Theme.Space8 * scale);
        var right = innerW;
        _build.Location = new Point(right - _build.Width, (h - _build.Height) / 2);
        right = _build.Left - gap;
        _cancel.Location = new Point(right - _cancel.Width, (h - _cancel.Height) / 2);
        right = _cancel.Left - gap;
        _resetLayout.Location = new Point(right - _resetLayout.Width, (h - _resetLayout.Height) / 2);
    }

    private DraggableSectionPanel CreateRepositorySection()
    {
        var section = new DraggableSectionPanel(
            "repository",
            "Repository",
            "Source URL, branch, detection and entry project",
            AppIcon.GitBranch,
            _settings.ExpandedSections.GetValueOrDefault("repository", true))
        {
            ExpandedBodyHeight = 228
        };

        var grid = CreateTwoColumnGrid();
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));

        var repoField = CreateLabeledField("Git repository", _repository);
        grid.Controls.Add(repoField, 0, 0);
        grid.SetColumnSpan(repoField, 2);

        grid.Controls.Add(CreateLabeledField("Branch or tag", _branch), 0, 1);
        grid.Controls.Add(CreateLabeledField("Project path", CreateInputWithButton(_project, _autoProject)), 1, 1);

        var detectionWrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgSurface, Padding = new Padding(0, 8, 0, 0) };
        _detectionBanner.Dock = DockStyle.Top;
        detectionWrap.Controls.Add(_detectionBanner);
        grid.Controls.Add(detectionWrap, 0, 2);
        grid.SetColumnSpan(detectionWrap, 2);

        section.Body.Controls.Add(grid);
        return section;
    }

    private DraggableSectionPanel CreateConfigurationSection()
    {
        var section = new DraggableSectionPanel(
            "configuration",
            "Build Configuration",
            "SDK discovery, runtime target and deployment mode",
            AppIcon.Sliders,
            _settings.ExpandedSections.GetValueOrDefault("configuration", true))
        {
            ExpandedBodyHeight = 248
        };

        var grid = CreateTwoColumnGrid();
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));

        grid.Controls.Add(CreateLabeledField(".NET SDK (when needed)", CreateInputWithButton(_sdk, _refreshSdks)), 0, 0);
        grid.Controls.Add(CreateLabeledField("dotnet executable", CreateInputWithButton(_dotnetPath, _browseDotnet)), 1, 0);
        grid.Controls.Add(CreateLabeledField("Target runtime", _runtime), 0, 1);
        grid.Controls.Add(CreateLabeledField("Configuration", _configuration), 1, 1);

        var deployField = CreateLabeledField("Deployment type", _deployment);
        grid.Controls.Add(deployField, 0, 2);
        grid.SetColumnSpan(deployField, 2);

        section.Body.Controls.Add(grid);
        return section;
    }

    private DraggableSectionPanel CreateOptionsSection()
    {
        var section = new DraggableSectionPanel(
            "options",
            "Build Options",
            "Bundling, optimization and installer settings",
            AppIcon.Settings,
            _settings.ExpandedSections.GetValueOrDefault("options", true))
        {
            ExpandedBodyHeight = 258
        };

        var grid = CreateTwoColumnGrid();
        for (var i = 0; i < 4; i++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));

        var options = new (ModernCheckBox box, int col, int row)[]
        {
            (_singleFile, 0, 0),
            (_compression, 1, 0),
            (_nativeBundle, 0, 1),
            (_trim, 1, 1),
            (_readyToRun, 0, 2),
            (_makeInstaller, 1, 2),
            (_cleanOutput, 0, 3)
        };

        foreach (var (box, col, row) in options)
        {
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, col == 0 ? 12 : 0, 2);
            grid.Controls.Add(box, col, row);
        }

        section.Body.Controls.Add(grid);
        return section;
    }

    private DraggableSectionPanel CreateOutputSection()
    {
        var section = new DraggableSectionPanel(
            "output",
            "Output",
            "Destination folder and collected release artifacts",
            AppIcon.Folder,
            _settings.ExpandedSections.GetValueOrDefault("output", true))
        {
            ExpandedBodyHeight = 148
        };

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.BgSurface,
            Margin = Padding.Empty
        };
        container.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        container.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        container.Controls.Add(CreateLabeledField("Destination folder", CreateInputWithButton(_output, _browseOutput)), 0, 0);

        var note = new Label
        {
            Text = "All work runs in an isolated temporary clone; generated files are never committed back to the source repository.",
            ForeColor = Theme.TextMuted,
            Font = Theme.BodyFont(8.25f),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        container.Controls.Add(note, 0, 1);

        _artifactBar.Dock = DockStyle.Top;
        _artifactBar.Margin = new Padding(0, 10, 0, 0);
        _artifactBar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, 0, 0, _artifactBar.Width, 0);
            RepoForgeIcons.Draw(e.Graphics, AppIcon.CheckCircle, new RectangleF(0, 17, 16, 16), Theme.SuccessText);
        };
        _artifactSummary.Font = Theme.BodyFont(8.75f);
        _artifactSummary.AutoSize = false;
        _artifactSummary.AutoEllipsis = true;
        _artifactSummary.TextAlign = ContentAlignment.MiddleLeft;
        _artifactSummary.Location = new Point(24, 10);
        _artifactSummary.Height = 28;
        _openOutput.UpdatePreferredSize();
        _openOutput.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        _artifactBar.Resize += (_, _) =>
        {
            _openOutput.Location = new Point(_artifactBar.Width - _openOutput.Width, 8);
            _artifactSummary.Width = Math.Max(60, _openOutput.Left - _artifactSummary.Left - 12);
        };
        _artifactBar.Controls.Add(_artifactSummary);
        _artifactBar.Controls.Add(_openOutput);
        container.Controls.Add(_artifactBar, 0, 2);

        section.Body.Controls.Add(container);
        return section;
    }

    private DraggableSectionPanel CreateActivitySection()
    {
        var section = new DraggableSectionPanel(
            "activity",
            "Build Activity",
            "Progress, status and live pipeline output",
            AppIcon.Terminal,
            _settings.ExpandedSections.GetValueOrDefault("activity", true))
        {
            ExpandedBodyHeight = 310,
            StretchWhenLast = true
        };

        section.AddHeaderAction(_copyLog);
        section.AddHeaderAction(_clearLog);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Theme.BgSurface,
            Margin = Padding.Empty
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _statusRow.Dock = DockStyle.Fill;
        _statusRow.Paint += PaintStatusIcon;
        _statusRow.Padding = new Padding(0, 0, 0, 2);
        _statusLabel.Dock = DockStyle.Fill;
        _statusRow.Controls.Add(_statusLabel);

        var progressWrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgSurface, Padding = new Padding(0, 4, 0, 0) };
        progressWrap.Controls.Add(_progress);

        _logFrame.Paint += (_, e) =>
        {
            var scale = Theme.DpiScale(_logFrame);
            var rect = new RectangleF(0.5f, 0.5f, _logFrame.Width - 1.5f, _logFrame.Height - 1.5f);
            using var path = Theme.CreateRoundedRect(rect, Theme.RadiusMd * scale);
            using var fill = new SolidBrush(Theme.BgLog);
            using var pen = new Pen(Theme.BorderSubtle, 1f);
            e.Graphics.FillPath(fill, path);
            e.Graphics.DrawPath(pen, path);
        };
        _logFrame.Controls.Add(_log);

        layout.Controls.Add(_statusRow, 0, 0);
        layout.Controls.Add(progressWrap, 0, 1);
        layout.Controls.Add(_logFrame, 0, 2);

        section.Body.Controls.Add(layout);
        return section;
    }

    private void PaintStatusIcon(object? sender, PaintEventArgs e)
    {
        var showIcon = _visualState is VisualBuildState.Succeeded or VisualBuildState.Failed or VisualBuildState.Cancelled;
        var padLeft = showIcon ? 22 : 0;
        _statusLabel.Padding = new Padding(padLeft, 0, 0, 0);
        if (!showIcon) return;

        var (icon, color) = _visualState switch
        {
            VisualBuildState.Succeeded => (AppIcon.CheckCircle, Theme.SuccessText),
            VisualBuildState.Failed => (AppIcon.AlertCircle, Theme.DangerText),
            _ => (AppIcon.AlertTriangle, Theme.WarningText)
        };
        RepoForgeIcons.Draw(e.Graphics, icon, new RectangleF(0, (_statusRow.Height - 15) / 2f - 1, 15, 15), color);
    }

    private static TableLayoutPanel CreateTwoColumnGrid()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            BackColor = Theme.BgSurface,
            Margin = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        return grid;
    }

    private static Panel CreateLabeledField(string labelText, Control control)
    {
        var wrap = new Panel { Dock = DockStyle.Fill, BackColor = Theme.BgSurface, Padding = new Padding(0, 0, 12, 0), Margin = Padding.Empty };
        var label = new Label
        {
            Text = labelText,
            ForeColor = Theme.TextSecondary,
            Font = Theme.BodyFont(8.5f, FontStyle.Bold),
            AutoSize = false,
            Dock = DockStyle.Top,
            Height = 20,
            TextAlign = ContentAlignment.BottomLeft
        };
        var spacer = new Panel { Dock = DockStyle.Top, Height = 5, BackColor = Theme.BgSurface };
        control.Dock = DockStyle.Top;
        wrap.Controls.Add(control);
        wrap.Controls.Add(spacer);
        wrap.Controls.Add(label);
        return wrap;
    }

    private static Panel CreateInputWithButton(Control input, ModernButton button)
    {
        button.UpdatePreferredSize();
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Theme.BgSurface,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        input.Dock = DockStyle.Fill;
        input.Margin = new Padding(0, 0, 8, 0);
        button.Margin = Padding.Empty;
        row.Controls.Add(input, 0, 0);
        row.Controls.Add(button, 1, 0);
        return row;
    }

    private void WireEvents()
    {
        Shown += async (_, _) => await DetectSdksAsync();
        _refreshSdks.Clicked += async (_, _) => await DetectSdksAsync();
        _browseDotnet.Clicked += (_, _) => BrowseDotnet();
        _autoProject.Clicked += (_, _) => _project.Clear();
        _browseOutput.Clicked += (_, _) => BrowseOutput();
        _openOutput.Clicked += (_, _) => OpenOutputFolder();
        _build.Clicked += async (_, _) => await BuildAsync();
        _cancel.Clicked += (_, _) => _buildCts?.Cancel();
        _resetLayout.Clicked += (_, _) => ResetLayout();
        _copyLog.Clicked += (_, _) => CopyLog();
        _clearLog.Clicked += (_, _) =>
        {
            _log.Clear();
            _copyLog.Enabled = false;
            _clearLog.Enabled = false;
        };
        _singleFile.CheckedChanged += (_, _) =>
        {
            _compression.Enabled = _singleFile.Checked;
            _nativeBundle.Enabled = _singleFile.Checked;
        };
        FormClosing += (_, _) =>
        {
            _copyResetTimer?.Dispose();
            try { _buildCts?.Cancel(); _activeProcess?.Kill(true); } catch { }
        };
    }

    private void PersistUiSettings()
    {
        _settings.SectionOrder = [.. _host.SectionOrder];
        foreach (var (id, panel) in _sections)
        {
            _settings.ExpandedSections[id] = panel.Expanded;
        }
        _settings.Save();
        UpdateResetLayoutVisibility();
    }

    private void UpdateResetLayoutVisibility()
    {
        var orderChanged = !_host.SectionOrder.SequenceEqual(UiSettings.DefaultSectionOrder, StringComparer.OrdinalIgnoreCase);
        var anyCollapsed = _sections.Values.Any(s => !s.Expanded);
        _resetLayout.Visible = orderChanged || anyCollapsed;
        LayoutTopBar();
    }

    private void ResetLayout()
    {
        _settings.ResetLayout();
        foreach (var panel in _sections.Values)
        {
            panel.SetExpanded(true, raiseEvent: false);
        }
        _host.ApplyOrder(_settings.SectionOrder);
        _settings.Save();
        UpdateResetLayoutVisibility();
    }

    private void CopyLog()
    {
        if (string.IsNullOrEmpty(_log.Text)) return;
        try
        {
            Clipboard.SetText(_log.Text);
            _copyLog.Text = "Copied";
            _copyResetTimer?.Dispose();
            _copyResetTimer = new System.Windows.Forms.Timer { Interval = 1800 };
            _copyResetTimer.Tick += (_, _) =>
            {
                _copyLog.Text = "Copy log";
                _copyResetTimer?.Dispose();
                _copyResetTimer = null;
            };
            _copyResetTimer.Start();
        }
        catch (Exception ex)
        {
            LogError("Could not copy log: " + ex.Message);
        }
    }

    private void OpenOutputFolder()
    {
        var folder = _lastOutputDir ?? _output.Text.Trim().Trim('"');
        if (!Directory.Exists(folder))
        {
            ModernDialog.Show(this, "Folder not found", "The output folder does not exist yet.", DialogTone.Warning);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ModernDialog.Show(this, "Could not open folder", ex.Message, DialogTone.Error);
        }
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
            _sdk.Enabled = _sdks.Count > 0;
            Log($"Found {_sdks.Count} installed SDK(s) using {exe}");
            foreach (var item in _sdks) Log($"  {item.Version}  [{item.Path}]");
            if (_sdks.Count == 0) LogError("No .NET SDKs found. Install an SDK or select its dotnet.exe.");
        }
        catch (Exception ex)
        {
            _sdk.Enabled = false;
            LogError("SDK detection failed: " + ex.Message);
        }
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

    private void BrowseOutput()
    {
        using var dialog = new FolderBrowserDialog { Description = "Choose where RepoForge should place the published application" };
        if (Directory.Exists(_output.Text)) dialog.SelectedPath = _output.Text;
        if (dialog.ShowDialog(this) == DialogResult.OK) _output.Text = dialog.SelectedPath;
    }

    private async Task BuildAsync()
    {
        var repository = _repository.Text.Trim();
        if (!Uri.TryCreate(repository, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeSsh))
        {
            ModernDialog.Show(this, "Repository required", "Enter a valid HTTPS or SSH Git repository URL.", DialogTone.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_output.Text))
        {
            ModernDialog.Show(this, "Output folder required", "Choose a destination folder for build artifacts.", DialogTone.Warning);
            return;
        }

        _artifactBar.Visible = false;
        _detectionBanner.Reset();
        if (_sections.TryGetValue("activity", out var activitySection) && !activitySection.Expanded)
        {
            activitySection.SetExpanded(true);
        }

        SetBuildState(VisualBuildState.Running, "Starting build...");
        _buildCts = new CancellationTokenSource();
        var token = _buildCts.Token;
        var workspace = Path.Combine(Path.GetTempPath(), "RepoForge", Guid.NewGuid().ToString("N"));
        var source = Path.Combine(workspace, "source");

        try
        {
            Directory.CreateDirectory(workspace);
            Log("");
            Log("========== REPOFORGE BUILD STARTED ==========");
            Log("Temporary workspace: " + workspace);

            var gitArgs = new List<string> { "clone", "--depth", "1" };
            if (!string.IsNullOrWhiteSpace(_branch.Text)) { gitArgs.Add("--branch"); gitArgs.Add(_branch.Text.Trim()); }
            gitArgs.Add(repository);
            gitArgs.Add(source);
            await RunCheckedAsync("git", gitArgs, workspace, token);

            var plan = RepositoryBuildEngine.Detect(source);
            _detectionBanner.SetPlan(plan.Name, plan.Description);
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
                await File.WriteAllTextAsync(Path.Combine(source, "global.json"), globalJson, token);
                Log($"Pinned SDK {sdk.Version} for this isolated clone.");

                var runtimeRid = _runtime.SelectedItem?.ToString()?.Split(' ')[0] ?? "win-x64";
                var args = new List<string>
                {
                    "publish", target,
                    "-c", _configuration.SelectedItem?.ToString() ?? "Release",
                    "-r", runtimeRid,
                    "-o", output,
                    "--self-contained", _deployment.SelectedIndex == 0 ? "true" : "false",
                    "-p:PublishSingleFile=" + _singleFile.Checked.ToString().ToLowerInvariant(),
                    "-p:EnableCompressionInSingleFile=" + (_singleFile.Checked && _compression.Checked).ToString().ToLowerInvariant(),
                    "-p:IncludeNativeLibrariesForSelfExtract=" + (_singleFile.Checked && _nativeBundle.Checked).ToString().ToLowerInvariant(),
                    "-p:PublishTrimmed=" + _trim.Checked.ToString().ToLowerInvariant(),
                    "-p:PublishReadyToRun=" + _readyToRun.Checked.ToString().ToLowerInvariant(),
                    "-p:DebugType=None",
                    "-p:DebugSymbols=false"
                };

                var dotnet = ResolveDotnetPath();
                Log("Publishing " + target);
                Log($"Runtime: {runtimeRid} | {_deployment.SelectedItem}");
                await RunCheckedAsync(dotnet, args, source, token);
                if (_makeInstaller.Checked) await TryCreateInstallerAsync(output, workspace, token);
            }
            else
            {
                Log($"Running {plan.Name} build pipeline...");
                await RepositoryBuildEngine.BuildAsync(plan, source, output, RunCheckedAsync, Log, token);
                if (_makeInstaller.Checked)
                    Log("Installer generation is currently available for .NET Windows executable builds only; skipped for this artifact type.");
            }

            _lastOutputDir = output;
            _artifactSummary.Text = $"Collected artifacts in {output}";
            _artifactBar.Visible = true;
            if (_sections.TryGetValue("output", out var outSection))
            {
                outSection.ExpandedBodyHeight = 204;
                _host.ReflowSections();
            }

            Log("BUILD SUCCEEDED");
            Log("Build artifacts: " + output);
            SetBuildState(VisualBuildState.Succeeded, "Build completed successfully.");
            ModernDialog.Show(this, "Build succeeded", "Build completed successfully.\n\nBuild artifacts:\n" + output, DialogTone.Success);
        }
        catch (OperationCanceledException)
        {
            Log("Build cancelled by user.");
            SetBuildState(VisualBuildState.Cancelled, "Build cancelled.");
        }
        catch (Exception ex)
        {
            LogError(ex.ToString());
            SetBuildState(VisualBuildState.Failed, "Build failed — inspect the log for details.");
            ModernDialog.Show(this, "Build failed", ex.Message, DialogTone.Error);
        }
        finally
        {
            await CleanupWorkspaceAsync(workspace);
            _buildCts.Dispose();
            _buildCts = null;
            _build.Enabled = true;
            _cancel.Enabled = false;
        }
    }

    private void SetBuildState(VisualBuildState state, string status)
    {
        _visualState = state;
        _statusLabel.Text = status;
        _statusLabel.ForeColor = state switch
        {
            VisualBuildState.Succeeded => Theme.SuccessText,
            VisualBuildState.Failed => Theme.DangerText,
            VisualBuildState.Cancelled => Theme.WarningText,
            VisualBuildState.Running => Theme.TextPrimary,
            _ => Theme.TextSecondary
        };
        _progress.VisualState = state switch
        {
            VisualBuildState.Running => ProgressVisualState.Running,
            VisualBuildState.Succeeded => ProgressVisualState.Succeeded,
            VisualBuildState.Failed => ProgressVisualState.Failed,
            _ => ProgressVisualState.Idle
        };
        _build.Enabled = state != VisualBuildState.Running;
        _build.Text = state == VisualBuildState.Running ? "Building…" : "Build Project";
        _cancel.Enabled = state == VisualBuildState.Running;
        LayoutTopBar();
        _statusRow.Invalidate();
    }

    private async Task CleanupWorkspaceAsync(string workspace)
    {
        if (!Directory.Exists(workspace)) return;
        Exception? lastError = null;
        for (var attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                Directory.Delete(workspace, true);
                Log("Temporary workspace cleaned.");
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                lastError = ex;
                await Task.Delay(Math.Min(250 * attempt, 1500));
            }
        }
        LogError("Temporary workspace is still locked after 10 cleanup attempts and was left at " + workspace + ". Close programs scanning or using that folder, then delete it manually. Last error: " + lastError?.Message);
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

        var solutions = Directory.GetFiles(source, "*.sln", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(source, "*.slnx", SearchOption.AllDirectories)).ToArray();
        if (solutions.Length == 1) return solutions[0];
        if (solutions.Length > 1) throw new InvalidOperationException("Multiple solutions were found. Enter the desired solution path relative to the repository root.");
        var projects = Directory.GetFiles(source, "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(source, "*.fsproj", SearchOption.AllDirectories))
            .Concat(Directory.GetFiles(source, "*.vbproj", SearchOption.AllDirectories)).ToArray();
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
        while (!reader.EndOfStream && !token.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(token);
            if (line is null) continue;
            if (isError) LogError(line); else Log(line);
        }
    }

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunCaptureAsync(string executable, IReadOnlyList<string> arguments, string workingDirectory)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start " + executable);
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }

    private void Log(string message) => AppendLog(message, false);
    private void LogError(string message) => AppendLog(message, true);

    private void AppendLog(string message, bool error)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => AppendLog(message, error)); return; }

        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = Theme.TextDisabled;
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}]  ");

        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = error ? Theme.DangerText : Theme.TextPrimary;
        _log.AppendText($"{(error ? "ERROR: " : "")}{message}{Environment.NewLine}");
        _log.ScrollToCaret();

        _copyLog.Enabled = _log.TextLength > 0;
        _clearLog.Enabled = _log.TextLength > 0;
        if (!error && message.Length > 0 && _visualState == VisualBuildState.Running)
        {
            _statusLabel.Text = message.Length > 110 ? message[..110] + "…" : message;
        }
    }

    private sealed record SdkInfo(string Version, string Path, Version Parsed);
}
