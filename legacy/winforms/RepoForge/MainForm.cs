using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace RepoForge;

public sealed class MainForm : Form
{
    private readonly TextBox _repository = new() { PlaceholderText = "https://github.com/owner/repository.git", Dock = DockStyle.Fill };
    private readonly TextBox _branch = new() { PlaceholderText = "Default branch (leave blank)", Dock = DockStyle.Fill };
    private readonly TextBox _dotnetPath = new() { PlaceholderText = "Auto-detect from PATH, or select dotnet.exe", Dock = DockStyle.Fill };
    private readonly ComboBox _sdk = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly TextBox _project = new() { PlaceholderText = "Auto-detect, or enter path relative to repository root", Dock = DockStyle.Fill };
    private readonly TextBox _output = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _runtime = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _deployment = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _configuration = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly CheckBox _singleFile = new() { Text = "Bundle managed dependencies into one executable", Checked = true, AutoSize = true };
    private readonly CheckBox _compression = new() { Text = "Compress single-file bundle", Checked = true, AutoSize = true };
    private readonly CheckBox _nativeBundle = new() { Text = "Bundle native libraries (self-extract at launch)", Checked = true, AutoSize = true };
    private readonly CheckBox _trim = new() { Text = "Trim unused code (may break reflection/plugins)", AutoSize = true };
    private readonly CheckBox _readyToRun = new() { Text = "ReadyToRun (may increase output size)", AutoSize = true };
    private readonly CheckBox _cleanOutput = new() { Text = "Clear output folder before publishing", Checked = true, AutoSize = true };
    private readonly CheckBox _makeInstaller = new() { Text = "Generate Inno Setup installer when available", AutoSize = true };
    private readonly Button _detect = new() { Text = "Refresh SDKs", AutoSize = true };
    private readonly Button _browseDotnet = new() { Text = "Browse…", AutoSize = true };
    private readonly Button _browseProject = new() { Text = "Auto", AutoSize = true };
    private readonly Button _browseOutput = new() { Text = "Browse…", AutoSize = true };
    private readonly Button _build = new() { Text = "BUILD PROJECT", Width = 190, Height = 43 };
    private readonly Button _cancel = new() { Text = "Cancel", Width = 100, Height = 43, Enabled = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 0 };
    private readonly Label _status = new() { Text = "Ready — connect a repository to get started.", AutoSize = true };
    private readonly RichTextBox _log = new() { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Color.FromArgb(15, 18, 24), ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.25f) };
    private readonly List<SdkInfo> _sdks = [];
    private CancellationTokenSource? _buildCts;
    private Process? _activeProcess;
    private string? _resolvedDotnet;
    private TableLayoutPanel? _rootLayout;
    private TableLayoutPanel? _sectionGrid;
    private Point _sectionDragStart;
    private Control? _draggedSection;
    private bool _repositoryExpanded = true;
    private bool _publishExpanded = true;
    private bool _optionsExpanded = true;
    private bool _logsExpanded = true;

    // Light visual system ported from the AI Studio redesign.
    private static readonly Color Background = Color.FromArgb(246, 248, 251);
    private static readonly Color Surface = Color.White;
    private static readonly Color InputBackground = Color.FromArgb(250, 251, 253);
    private static readonly Color Accent = Color.FromArgb(255, 128, 0);
    private static readonly Color TextPrimary = Color.FromArgb(31, 41, 55);
    private static readonly Color TextSecondary = Color.FromArgb(107, 117, 131);
    private static readonly Color Border = Color.FromArgb(225, 230, 237);

    public MainForm()
    {
        Text = "RepoForge";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1100, 900);
        Size = new Size(1360, 1040);
        Icon = RepoForgeIcon.Create();
        BackColor = Background;
        ForeColor = Color.FromArgb(235, 238, 243);
        Font = CreateUiFont(9.5f);

        _runtime.Items.AddRange(["win-x64", "win-x86", "win-arm64"]);
        _runtime.SelectedIndex = 0;
        _deployment.Items.AddRange(["Self-contained — includes .NET runtime", "Framework-dependent — smaller output"]);
        _deployment.SelectedIndex = 0;
        _configuration.Items.AddRange(["Release", "Debug"]);
        _configuration.SelectedIndex = 0;
        _output.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RepoForge Builds");

        BuildLayout();
        ApplyLightTheme(this);
        Shown += async (_, _) => await DetectSdksAsync();
        _detect.Click += async (_, _) => await DetectSdksAsync();
        _browseDotnet.Click += (_, _) => BrowseDotnet();
        _browseProject.Click += (_, _) => _project.Clear();
        _browseOutput.Click += (_, _) => BrowseOutput();
        _build.Click += async (_, _) => await BuildAsync();
        _cancel.Click += (_, _) => _buildCts?.Cancel();
        FormClosing += (_, _) => { try { _buildCts?.Cancel(); _activeProcess?.Kill(true); } catch { } };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(30, 24, 30, 24),
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Background
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 400));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _rootLayout = root;
        Controls.Add(root);

        var header = new Panel { Dock = DockStyle.Fill, BackColor = Background };
        var mark = new PictureBox
        {
            Image = Icon?.ToBitmap(),
            Size = new Size(54, 54),
            SizeMode = PictureBoxSizeMode.Zoom,
            Location = new Point(0, 3),
            BackColor = Color.Transparent
        };
        header.Controls.Add(mark);
        header.Controls.Add(new Label
        {
            Text = "RepoForge",
            Font = CreateUiFont(25, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(68, 0)
        });
        header.Controls.Add(new Label
        {
            Text = "A multi-language build workbench for Git repositories and applications",
            ForeColor = TextSecondary,
            AutoSize = true,
            Location = new Point(71, 41)
        });
        root.Controls.Add(header, 0, 0);

        var sections = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Background,
            Margin = Padding.Empty
        };
        sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        sections.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _sectionGrid = sections;
        var repositorySection = CreateRepositorySection();
        sections.Controls.Add(repositorySection, 0, 0);
        EnableSectionDragging(repositorySection, sections);
        var publishSection = CreatePublishSection();
        EnableSectionDragging(publishSection, sections);
        publishSection.Margin = new Padding(8, 4, 0, 4);
        sections.Controls.Add(publishSection, 1, 0);
        root.Controls.Add(sections, 0, 1);

        var optionsCard = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            Padding = new Padding(24, 20, 24, 18),
            Margin = new Padding(0, 10, 0, 6)
        };
        var optionsTitle = new Button
        {
            Text = "⌄  Publish options",
            Dock = DockStyle.Top,
            Height = 28,
            ForeColor = Accent,
            BackColor = Surface,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            Font = CreateUiFont(9.5f, FontStyle.Bold)
        };
        optionsTitle.FlatAppearance.BorderSize = 0;
        var options = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 4,
            BackColor = Surface,
            Padding = new Padding(0, 8, 0, 0)
        };
        optionsTitle.Click += (_, _) =>
        {
            _optionsExpanded = !_optionsExpanded;
            options.Visible = _optionsExpanded;
            optionsTitle.Text = (_optionsExpanded ? "⌄  " : "›  ") + "PUBLISH OPTIONS";
            UpdateSectionLayout();
        };
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        for (var i = 0; i < 4; i++) options.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        AddOption(options, _singleFile, 0, 0);
        AddOption(options, _compression, 1, 0);
        AddOption(options, _nativeBundle, 0, 1);
        AddOption(options, _cleanOutput, 1, 1);
        AddOption(options, _trim, 0, 2);
        AddOption(options, _makeInstaller, 1, 2);
        AddOption(options, _readyToRun, 0, 3);
        optionsCard.Controls.Add(options);
        optionsCard.Controls.Add(optionsTitle);
        root.Controls.Add(optionsCard, 0, 2);

        var activity = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(0, 12, 0, 8),
            BackColor = Background
        };
        activity.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        activity.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        activity.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _status.ForeColor = TextSecondary;
        _status.Font = CreateUiFont(9.5f);
        activity.Controls.Add(_status, 0, 0);
        activity.Controls.Add(_progress, 0, 1);
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 5, 0, 0),
            BackColor = Background
        };
        _build.BackColor = Accent;
        _build.ForeColor = Color.White;
        _build.FlatStyle = FlatStyle.Flat;
        _build.FlatAppearance.BorderSize = 0;
        _build.Font = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        _build.Margin = new Padding(8, 0, 0, 0);
        _cancel.BackColor = Color.FromArgb(242, 244, 247);
        _cancel.ForeColor = TextPrimary;
        _cancel.FlatStyle = FlatStyle.Flat;
        _cancel.FlatAppearance.BorderColor = Border;
        _cancel.Margin = new Padding(8, 0, 0, 0);
        actions.Controls.Add(_build);
        actions.Controls.Add(_cancel);
        activity.Controls.Add(actions, 0, 2);
        root.Controls.Add(activity, 0, 3);

        var logs = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 10, 0, 0),
            BackColor = Background
        };
        var logHeader = new Button
        {
            Text = "⌄  Build output",
            Dock = DockStyle.Top,
            Height = 30,
            ForeColor = Accent,
            BackColor = Background,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI Semibold", 9, FontStyle.Bold)
        };
        logHeader.FlatAppearance.BorderSize = 0;
        logHeader.Click += (_, _) =>
        {
            _logsExpanded = !_logsExpanded;
            _log.Visible = _logsExpanded;
            logHeader.Text = (_logsExpanded ? "⌄  " : "›  ") + "BUILD OUTPUT";
            UpdateSectionLayout();
        };
        _log.Dock = DockStyle.Fill;
        _log.BorderStyle = BorderStyle.FixedSingle;
        logs.Controls.Add(_log);
        logs.Controls.Add(logHeader);
        root.Controls.Add(logs, 0, 4);
        UpdateSectionLayout();
    }

    private void UpdateSectionLayout()
    {
        if (_rootLayout is null) return;
        _rootLayout.RowStyles[1].Height = _repositoryExpanded || _publishExpanded ? 400 : 100;
        _rootLayout.RowStyles[2].Height = _optionsExpanded ? 260 : 70;
        _rootLayout.RowStyles[4].SizeType = _logsExpanded ? SizeType.Percent : SizeType.Absolute;
        _rootLayout.RowStyles[4].Height = _logsExpanded ? 100 : 44;
        _rootLayout.PerformLayout();
    }

    private Panel CreateRepositorySection()
    {
        var card = CreateSectionCard("REPOSITORY", "Choose a source repository. RepoForge detects its build system.", expanded => { _repositoryExpanded = expanded; UpdateSectionLayout(); });
        var fields = CreateFieldTable(5);
        AddField(fields, 0, "Git repository", _repository);
        AddField(fields, 1, "Branch / tag", _branch);
        AddField(fields, 2, ".NET SDK (when needed)", _sdk, _detect);
        AddField(fields, 3, "dotnet.exe", _dotnetPath, _browseDotnet);
        AddField(fields, 4, "Project path", _project, _browseProject);
        card.Controls.Add(fields, 0, 2);
        return card;
    }

    private Panel CreatePublishSection()
    {
        var card = CreateSectionCard("PUBLISH TARGET", "Choose where and how the application is packaged.", expanded => { _publishExpanded = expanded; UpdateSectionLayout(); });
        var fields = CreateFieldTable(5);
        AddField(fields, 0, "Output folder", _output, _browseOutput);
        AddField(fields, 1, "Target runtime", _runtime);
        AddField(fields, 2, "Deployment", _deployment);
        AddField(fields, 3, "Configuration", _configuration);
        var hint = new Label
        {
            Text = "Project paths are relative to the repository. Leave blank for automatic technology detection.",
            Dock = DockStyle.Fill,
            ForeColor = TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = CreateUiFont(8.75f),
            Margin = new Padding(4, 1, 4, 1)
        };
        fields.Controls.Add(hint, 0, 4);
        fields.SetColumnSpan(hint, 3);
        card.Controls.Add(fields, 0, 2);
        return card;
    }

    private TableLayoutPanel CreateSectionCard(string heading, string subtitle, Action<bool> onToggle)
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Surface,
            Padding = new Padding(22, 20, 22, 18),
            Margin = new Padding(0, 6, 10, 6),
            ColumnCount = 1,
            RowCount = 3
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var expanded = true;
        var toggle = new Button
        {
            Text = "⌄  " + heading.ToLowerInvariant(),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(255, 157, 54),
            BackColor = Surface,
            FlatStyle = FlatStyle.Flat,
            Font = CreateUiFont(9.5f, FontStyle.Bold),
            Padding = new Padding(0)
        };
        toggle.FlatAppearance.BorderSize = 0;
        toggle.Click += (_, _) =>
        {
            expanded = !expanded;
            card.RowStyles[2].SizeType = expanded ? SizeType.Percent : SizeType.Absolute;
            card.RowStyles[2].Height = expanded ? 100 : 0;
            toggle.Text = (expanded ? "⌄  " : "›  ") + heading;
            onToggle(expanded);
        };
        card.Controls.Add(toggle, 0, 0);
        card.Controls.Add(new Label
        {
            Text = subtitle,
            Dock = DockStyle.Fill,
            ForeColor = Color.FromArgb(151, 160, 174),
            Font = new Font("Segoe UI", 8.25f)
        }, 0, 1);
        return card;
    }

    private static TableLayoutPanel CreateFieldTable(int rows)
    {
        var table = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = rows,
            BackColor = Surface,
            Padding = new Padding(0, 2, 0, 0),
            Margin = Padding.Empty
        };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        for (var i = 0; i < rows; i++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        return table;
    }

    private static void AddOption(TableLayoutPanel panel, CheckBox option, int column, int row)
    {
        option.ForeColor = Color.FromArgb(218, 223, 231);
        option.Font = new Font("Segoe UI", 9.25f);
        option.Margin = new Padding(4, 5, 14, 5);
        option.Anchor = AnchorStyles.Left;
        panel.Controls.Add(option, column, row);
    }

    private static void AddField(TableLayoutPanel panel, int row, string label, Control control, Control? action = null)
    {
        var caption = new Label
        {
            Text = label,
            Dock = DockStyle.Fill,
            ForeColor = TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = CreateUiFont(9f),
            Margin = new Padding(3, 4, 8, 4)
        };
        panel.Controls.Add(caption, 0, row);
        panel.Controls.Add(control, 1, row);
        if (action is null) panel.SetColumnSpan(control, 2);
        else panel.Controls.Add(action, 2, row);

        control.Margin = new Padding(4, 7, 4, 7);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        control.Font = new Font("Segoe UI", 9f);
        if (control is TextBox text)
        {
            text.BackColor = InputBackground;
            text.ForeColor = TextPrimary;
            text.BorderStyle = BorderStyle.FixedSingle;
        }
        if (control is ComboBox combo)
        {
            combo.BackColor = InputBackground;
            combo.ForeColor = TextPrimary;
            combo.FlatStyle = FlatStyle.Flat;
        }
        if (action is not null)
        {
            action.Dock = DockStyle.Fill;
            action.Margin = new Padding(8, 7, 2, 7);
            action.BackColor = Color.FromArgb(242, 244, 247);
            action.ForeColor = TextPrimary;
            action.Font = new Font("Segoe UI", 8.25f);
            if (action is Button button)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Border;
            }
        }
    }


    private static Font CreateUiFont(float size, FontStyle style = FontStyle.Regular)
    {
        var family = FontFamily.Families.FirstOrDefault(f => f.Name.Equals("Google Sans", StringComparison.OrdinalIgnoreCase))
            ?? new FontFamily("Segoe UI");
        return new Font(family, size, style, GraphicsUnit.Point);
    }

    private void ApplyLightTheme(Control root)
    {
        foreach (Control control in root.Controls)
        {
            control.Font = CreateUiFont(control.Font.Size, control.Font.Style);
            switch (control)
            {
                case TableLayoutPanel or Panel or FlowLayoutPanel:
                    control.BackColor = control.Parent is Form ? Background : Surface;
                    break;
                case Label:
                    control.ForeColor = TextPrimary;
                    break;
                case TextBox text:
                    text.BackColor = InputBackground;
                    text.ForeColor = TextPrimary;
                    text.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case ComboBox combo:
                    combo.BackColor = InputBackground;
                    combo.ForeColor = TextPrimary;
                    combo.FlatStyle = FlatStyle.Flat;
                    break;
                case CheckBox check:
                    check.ForeColor = TextPrimary;
                    break;
                case Button button:
                    button.FlatStyle = FlatStyle.Flat;
                    button.FlatAppearance.BorderColor = Border;
                    button.Cursor = Cursors.Hand;
                    if (ReferenceEquals(button, _build))
                    {
                        button.BackColor = Accent;
                        button.ForeColor = Color.White;
                        button.FlatAppearance.BorderSize = 0;
                    }
                    else if (button.Text.StartsWith("⌄", StringComparison.Ordinal) ||
                             button.Text.StartsWith("›", StringComparison.Ordinal))
                    {
                        button.BackColor = Surface;
                        button.ForeColor = Accent;
                        button.FlatAppearance.BorderSize = 0;
                    }
                    else
                    {
                        button.BackColor = Color.FromArgb(242, 244, 247);
                        button.ForeColor = TextPrimary;
                    }
                    break;
                case RichTextBox rich:
                    rich.BackColor = Color.FromArgb(250, 251, 253);
                    rich.ForeColor = TextPrimary;
                    rich.BorderStyle = BorderStyle.FixedSingle;
                    break;
            }
            ApplyLightTheme(control);
        }
    }

    private void EnableSectionDragging(Control card, TableLayoutPanel grid)
    {
        var handle = (card as TableLayoutPanel)?.GetControlFromPosition(0, 0);
        if (handle is null) return;
        handle.Cursor = Cursors.SizeAll;
        card.AllowDrop = true;
        handle.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) _sectionDragStart = e.Location;
        };
        handle.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left ||
                Math.Abs(e.X - _sectionDragStart.X) + Math.Abs(e.Y - _sectionDragStart.Y) < SystemInformation.DragSize.Width / 2)
                return;
            _draggedSection = card;
            grid.DoDragDrop(card, DragDropEffects.Move);
        };
        void WireDropTarget(Control target)
        {
            target.AllowDrop = true;
            target.DragEnter += (_, e) =>
            {
                if (e.Data?.GetDataPresent(typeof(Control)) == true) e.Effect = DragDropEffects.Move;
            };
            target.DragDrop += (_, e) =>
            {
                if (_draggedSection is null || e.Data?.GetData(typeof(Control)) is not Control dragged) return;
                var targetColumn = target == grid
                    ? (grid.PointToClient(new Point(e.X, e.Y)).X < grid.ClientSize.Width / 2 ? 0 : 1)
                    : grid.GetColumn(target);
                var sourceColumn = grid.GetColumn(dragged);
                var destination = grid.GetControlFromPosition(targetColumn, 0);
                if (destination is not null && destination != dragged)
                {
                    grid.SetColumn(dragged, targetColumn);
                    grid.SetColumn(destination, sourceColumn);
                }
                _draggedSection = null;
            };
        }
        WireDropTarget(grid);
        WireDropTarget(card);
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
            MessageBox.Show(this, "Enter a valid HTTPS or SSH Git repository URL.", "Repository required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(_output.Text))
        {
            MessageBox.Show(this, "Choose an output folder.", "Output required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetBuilding(true);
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

            Log("BUILD SUCCEEDED");
            Log("Build artifacts: " + output);
            _status.Text = "Build completed successfully.";
            MessageBox.Show(this, "Build completed successfully.\n\nBuild artifacts:\n" + output, "RepoForge", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (OperationCanceledException)
        {
            Log("Build cancelled by user.");
            _status.Text = "Build cancelled.";
        }
        catch (Exception ex)
        {
            LogError(ex.ToString());
            _status.Text = "Build failed — inspect the log for details.";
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
        _progress.Style = building ? ProgressBarStyle.Marquee : ProgressBarStyle.Blocks;
        _progress.MarqueeAnimationSpeed = building ? 25 : 0;
        if (!building && _status.Text.StartsWith("Cloning", StringComparison.OrdinalIgnoreCase)) _status.Text = "Ready.";
    }

    private void Log(string message) => AppendLog(message, false);
    private void LogError(string message) => AppendLog(message, true);

    private void AppendLog(string message, bool error)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => AppendLog(message, error)); return; }
        _log.SelectionStart = _log.TextLength;
        _log.SelectionColor = error ? Color.Firebrick : Color.FromArgb(55, 65, 81);
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {(error ? "ERROR: " : "")}{message}{Environment.NewLine}");
        _log.ScrollToCaret();
        if (!error && message.Length > 0) _status.Text = message.Length > 105 ? message[..105] + "…" : message;
    }

    private sealed record SdkInfo(string Version, string Path, Version Parsed);
}
