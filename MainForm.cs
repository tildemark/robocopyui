using System.Collections.Concurrent;
using System.Text;
using RoboCopyUI.Models;
using RoboCopyUI.Services;

namespace RoboCopyUI;

public sealed class MainForm : Form
{
    private const int MaxLogCharacters = 400_000;
    private const int TrimLogToCharacters = 200_000;

    private readonly RobocopyService _robocopyService = new();
    private readonly SettingsService _settingsService = new();

    private readonly ConcurrentQueue<string> _logQueue = new();
    private int _logFlushScheduled;
    private bool _suppressUiEvents;

    // Timers
    private readonly System.Windows.Forms.Timer _progressTimer;
    private readonly System.Windows.Forms.Timer _copyFeedbackTimer;

    // Input controls (disabled while running)
    private Label _lblSource = null!;
    private TextBox _txtSource = null!;
    private Button _btnBrowseSource = null!;
    private TextBox _txtDestination = null!;
    private Button _btnBrowseDestination = null!;

    private ComboBox _cmbDriveType = null!;
    private Label _lblDetectedDrive = null!;
    private string _lastAutoDetectedDrive = string.Empty;
    private NumericUpDown _numThreads = null!;
    private NumericUpDown _numRetries = null!;
    private NumericUpDown _numWaitSeconds = null!;
    private CheckBox _chkQuietLogging = null!;
    private CheckBox _chkDryRun = null!;
    private CheckBox _chkMoveDelete = null!;
    private CheckBox _chkFastDeleteOnly = null!;
    private CheckBox _chkShowProgress = null!;

    private CheckBox _chkExclNodeModules = null!;
    private CheckBox _chkExclGit = null!;
    private CheckBox _chkExclDist = null!;
    private CheckBox _chkExclBuild = null!;
    private CheckBox _chkExclBin = null!;
    private CheckBox _chkExclObj = null!;
    private CheckBox _chkExclNext = null!;
    private TextBox _txtCustomExclusions = null!;

    // Command preview
    private TextBox _txtCommandPreview = null!;
    private Button _btnCopyCommand = null!;

    // Action bar
    private Button _btnStart = null!;
    private Button _btnCancel = null!;
    private Button _btnClearLog = null!;
    private Button _btnAbout = null!;
    private Label _lblElapsed = null!;

    // Status banner
    private Panel _pnlStatusBanner = null!;
    private Label _lblStatusTitle = null!;
    private Label _lblStatusDetail = null!;

    // Progress indicators
    private ProgressBar _progressBar = null!;
    private Label _lblProgressStats = null!;
    private Label _lblSpeedEta = null!;
    private Label _lblCurrentItem = null!;

    // Output log
    private TextBox _txtLog = null!;

    // Containers disabled during execution
    private GroupBox _grpPaths = null!;
    private GroupBox _grpOptions = null!;
    private GroupBox _grpExclusions = null!;

    public MainForm()
    {
        Text = $"{AppMetadata.AppName} v{AppMetadata.Version} — Developer-Grade Windows File Copier";
        MinimumSize = new Size(760, 640);
        Size = new Size(920, 780);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = Color.FromArgb(245, 247, 250);
        Icon = AppMetadata.LoadAppIcon();

        _progressTimer = new System.Windows.Forms.Timer { Interval = 150 };
        _progressTimer.Tick += OnProgressTimerTick;

        _copyFeedbackTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _copyFeedbackTimer.Tick += (_, _) =>
        {
            _copyFeedbackTimer.Stop();
            _btnCopyCommand.Text = "Copy Command";
        };

        BuildLayout();
        WireEvents();
        LoadSavedSettings();
        DetectAndApplyDestinationDrive(applyPreset: false);
        UpdateDynamicUiState();

        FormClosing += OnMainFormClosing;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(12),
            AutoScroll = false
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 0: Paths
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 1: Options
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 2: Exclusions
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 3: Command Preview
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 4: Actions & Status Banner
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 5: Progress Section
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F)); // 6: Live Output Log

        root.Controls.Add(BuildPathsGroup(), 0, 0);
        root.Controls.Add(BuildOptionsGroup(), 0, 1);
        root.Controls.Add(BuildExclusionsGroup(), 0, 2);
        root.Controls.Add(BuildCommandPreviewGroup(), 0, 3);
        root.Controls.Add(BuildActionAndBannerSection(), 0, 4);
        root.Controls.Add(BuildProgressSection(), 0, 5);
        root.Controls.Add(BuildLogGroup(), 0, 6);

        Controls.Add(root);
    }

    private GroupBox BuildPathsGroup()
    {
        _grpPaths = new GroupBox
        {
            Text = "Folders (Drag & Drop Supported)",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 2
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblSource = new Label
        {
            Text = "Source Folder:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 8, 6)
        };

        _txtSource = new TextBox
        {
            Dock = DockStyle.Fill,
            AllowDrop = true,
            PlaceholderText = "Select or drop source folder...",
            Margin = new Padding(0, 3, 8, 3)
        };

        _btnBrowseSource = new Button
        {
            Text = "Browse...",
            AutoSize = true,
            MinimumSize = new Size(88, 26),
            Margin = new Padding(0, 2, 0, 2)
        };

        var lblDest = new Label
        {
            Text = "Destination Folder:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 6, 8, 4)
        };

        _txtDestination = new TextBox
        {
            Dock = DockStyle.Fill,
            AllowDrop = true,
            PlaceholderText = "Select or drop destination folder...",
            Margin = new Padding(0, 3, 8, 3)
        };

        _btnBrowseDestination = new Button
        {
            Text = "Browse...",
            AutoSize = true,
            MinimumSize = new Size(88, 26),
            Margin = new Padding(0, 2, 0, 2)
        };

        grid.Controls.Add(_lblSource, 0, 0);
        grid.Controls.Add(_txtSource, 1, 0);
        grid.Controls.Add(_btnBrowseSource, 2, 0);
        grid.Controls.Add(lblDest, 0, 1);
        grid.Controls.Add(_txtDestination, 1, 1);
        grid.Controls.Add(_btnBrowseDestination, 2, 1);

        _grpPaths.Controls.Add(grid);
        return _grpPaths;
    }

    private GroupBox BuildOptionsGroup()
    {
        _grpOptions = new GroupBox
        {
            Text = "Performance, Safety & Resume Options (Always copies subdirectories /E & resumes safely)",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 3
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Row 0: Drive Type, Threads, Retries, Wait Seconds
        var row0 = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 8,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 6)
        };
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Label Drive
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));  // Combo Drive
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Label Threads
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Num Threads
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Label Retries
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Num Retries
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Label Wait
        row0.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));       // Num Wait
        row0.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblDrive = new Label
        {
            Text = "Destination Drive:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 6, 0)
        };

        _cmbDriveType = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Margin = new Padding(0, 2, 12, 2)
        };
        _cmbDriveType.Items.Add("HDD / USB");
        _cmbDriveType.Items.Add("SATA SSD");
        _cmbDriveType.Items.Add("NVMe SSD");
        _cmbDriveType.SelectedIndex = 0;

        var lblThreads = new Label
        {
            Text = "Threads (/MT):",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 4, 0)
        };

        _numThreads = new NumericUpDown
        {
            Minimum = CopyOptions.MinThreads,
            Maximum = CopyOptions.MaxThreads,
            Value = CopyOptions.DefaultThreads,
            Width = 60,
            Margin = new Padding(0, 2, 12, 2)
        };

        var lblRetries = new Label
        {
            Text = "Retries (/R):",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 4, 0)
        };

        _numRetries = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 1000000,
            Value = CopyOptions.DefaultRetries,
            Width = 60,
            Margin = new Padding(0, 2, 12, 2)
        };

        var lblWait = new Label
        {
            Text = "Wait Sec (/W):",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 4, 0)
        };

        _numWaitSeconds = new NumericUpDown
        {
            Minimum = 0,
            Maximum = 3600,
            Value = CopyOptions.DefaultWaitSeconds,
            Width = 60,
            Margin = new Padding(0, 2, 0, 2)
        };

        row0.Controls.Add(lblDrive, 0, 0);
        row0.Controls.Add(_cmbDriveType, 1, 0);
        row0.Controls.Add(lblThreads, 2, 0);
        row0.Controls.Add(_numThreads, 3, 0);
        row0.Controls.Add(lblRetries, 4, 0);
        row0.Controls.Add(_numRetries, 5, 0);
        row0.Controls.Add(lblWait, 6, 0);
        row0.Controls.Add(_numWaitSeconds, 7, 0);

        // Row 1: Checkboxes
        var row1 = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0)
        };

        _chkShowProgress = new CheckBox
        {
            Text = "Show Overall Progress Bar & ETA (Pre-scans total size)",
            AutoSize = true,
            Checked = true,
            Margin = new Padding(0, 2, 18, 2)
        };

        _chkQuietLogging = new CheckBox
        {
            Text = "Quiet Logging (Minimizes log output overhead)",
            AutoSize = true,
            Checked = true,
            Margin = new Padding(0, 2, 18, 2)
        };

        _chkDryRun = new CheckBox
        {
            Text = "Dry Run / Preview Mode (/L)",
            AutoSize = true,
            Checked = false,
            Margin = new Padding(0, 2, 18, 2)
        };

        _chkMoveDelete = new CheckBox
        {
            Text = "Copy & Delete Source (/MOVE)",
            AutoSize = true,
            Checked = false,
            ForeColor = Color.FromArgb(185, 28, 28),
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0, 2, 18, 2)
        };

        _chkFastDeleteOnly = new CheckBox
        {
            Text = "Fast Delete Only (/MIR — no copy, bypasses Recycle Bin)",
            AutoSize = true,
            Checked = false,
            ForeColor = Color.FromArgb(185, 28, 28),
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0, 2, 0, 2)
        };

        row1.Controls.Add(_chkShowProgress);
        row1.Controls.Add(_chkQuietLogging);
        row1.Controls.Add(_chkDryRun);
        row1.Controls.Add(_chkMoveDelete);
        row1.Controls.Add(_chkFastDeleteOnly);

        _lblDetectedDrive = new Label
        {
            Text = "Destination drive will be auto-detected when a folder is selected.",
            AutoSize = true,
            ForeColor = Color.FromArgb(100, 116, 139),
            Font = new Font("Segoe UI", 8.25F, FontStyle.Italic, GraphicsUnit.Point),
            Margin = new Padding(2, 0, 0, 6)
        };

        layout.Controls.Add(row0, 0, 0);
        layout.Controls.Add(_lblDetectedDrive, 0, 1);
        layout.Controls.Add(row1, 0, 2);

        _grpOptions.Controls.Add(layout);
        return _grpOptions;
    }

    private GroupBox BuildExclusionsGroup()
    {
        _grpExclusions = new GroupBox
        {
            Text = "Developer Folder Exclusions (/XD)",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 2
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var flowChecks = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        _chkExclNodeModules = CreateExclusionCheckBox("node_modules", isChecked: true);
        _chkExclGit = CreateExclusionCheckBox(".git", isChecked: false);
        _chkExclDist = CreateExclusionCheckBox("dist", isChecked: false);
        _chkExclBuild = CreateExclusionCheckBox("build", isChecked: false);
        _chkExclBin = CreateExclusionCheckBox("bin", isChecked: false);
        _chkExclObj = CreateExclusionCheckBox("obj", isChecked: false);
        _chkExclNext = CreateExclusionCheckBox(".next", isChecked: false);

        flowChecks.Controls.AddRange(
        [
            _chkExclNodeModules,
            _chkExclGit,
            _chkExclDist,
            _chkExclBuild,
            _chkExclBin,
            _chkExclObj,
            _chkExclNext
        ]);

        layout.Controls.Add(flowChecks, 0, 0);
        layout.SetColumnSpan(flowChecks, 2);

        var lblCustom = new Label
        {
            Text = "Custom Exclusions:",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0, 5, 8, 2)
        };

        _txtCustomExclusions = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Comma-separated folder names (e.g., vendor, .venv, target)",
            Margin = new Padding(0, 2, 0, 2)
        };

        layout.Controls.Add(lblCustom, 0, 1);
        layout.Controls.Add(_txtCustomExclusions, 1, 1);

        _grpExclusions.Controls.Add(layout);
        return _grpExclusions;
    }

    private static CheckBox CreateExclusionCheckBox(string text, bool isChecked) => new()
    {
        Text = text,
        Checked = isChecked,
        AutoSize = true,
        Margin = new Padding(0, 2, 16, 2)
    };

    private GroupBox BuildCommandPreviewGroup()
    {
        var grpPreview = new GroupBox
        {
            Text = "Live Command Preview",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtCommandPreview = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point),
            BackColor = Color.FromArgb(240, 242, 245),
            ForeColor = Color.FromArgb(30, 34, 42),
            Margin = new Padding(0, 2, 8, 2)
        };

        _btnCopyCommand = new Button
        {
            Text = "Copy Command",
            AutoSize = true,
            MinimumSize = new Size(112, 26),
            Margin = new Padding(0, 1, 0, 1)
        };

        grid.Controls.Add(_txtCommandPreview, 0, 0);
        grid.Controls.Add(_btnCopyCommand, 1, 0);

        grpPreview.Controls.Add(grid);
        return grpPreview;
    }

    private Control BuildActionAndBannerSection()
    {
        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0, 0, 0, 8)
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Action row
        var actionBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        actionBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        actionBar.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _btnStart = new Button
        {
            Text = "Start Copy",
            MinimumSize = new Size(132, 34),
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(0, 103, 192),
            ForeColor = Color.White,
            Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold, GraphicsUnit.Point),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnStart.FlatAppearance.BorderSize = 0;

        _btnCancel = new Button
        {
            Text = "Cancel",
            MinimumSize = new Size(96, 34),
            AutoSize = true,
            Enabled = false,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(225, 228, 232),
            ForeColor = Color.FromArgb(55, 65, 81),
            Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0, 0, 8, 0)
        };
        _btnCancel.FlatAppearance.BorderColor = Color.FromArgb(200, 205, 212);

        _btnClearLog = new Button
        {
            Text = "Clear Log",
            MinimumSize = new Size(88, 34),
            AutoSize = true,
            Margin = new Padding(0, 0, 8, 0)
        };

        _btnAbout = new Button
        {
            Text = "About",
            MinimumSize = new Size(76, 34),
            AutoSize = true,
            Margin = new Padding(0)
        };

        _lblElapsed = new Label
        {
            Text = "Elapsed: 00:00:00",
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Font = new Font("Consolas", 10F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(45, 55, 72),
            Margin = new Padding(8, 8, 0, 0)
        };

        actionBar.Controls.Add(_btnStart, 0, 0);
        actionBar.Controls.Add(_btnCancel, 1, 0);
        actionBar.Controls.Add(_btnClearLog, 2, 0);
        actionBar.Controls.Add(_btnAbout, 3, 0);
        actionBar.Controls.Add(_lblElapsed, 4, 0);

        // Status banner
        _pnlStatusBanner = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = Color.FromArgb(233, 238, 245),
            Padding = new Padding(10, 7, 10, 7),
            Margin = new Padding(0)
        };

        var bannerLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        bannerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bannerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        bannerLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblStatusTitle = new Label
        {
            Text = "Ready",
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Height = 20,
            Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(30, 41, 59),
            Margin = new Padding(0)
        };

        _lblStatusDetail = new Label
        {
            Text = "Select Source and Destination folders, review options, and click Start Copy.",
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Height = 19,
            ForeColor = Color.FromArgb(71, 85, 105),
            Margin = new Padding(0, 2, 0, 0)
        };

        bannerLayout.Controls.Add(_lblStatusTitle, 0, 0);
        bannerLayout.Controls.Add(_lblStatusDetail, 0, 1);
        _pnlStatusBanner.Controls.Add(bannerLayout);

        container.Controls.Add(actionBar, 0, 0);
        container.Controls.Add(_pnlStatusBanner, 0, 1);

        return container;
    }

    private Control BuildProgressSection()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 3,
            Margin = new Padding(0, 0, 0, 8)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60F));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Height = 20,
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Style = ProgressBarStyle.Continuous,
            MarqueeAnimationSpeed = 25,
            Margin = new Padding(0, 0, 0, 4)
        };

        _lblProgressStats = new Label
        {
            Text = "Idle",
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Height = 20,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(30, 41, 59),
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0, 0, 8, 2)
        };

        _lblSpeedEta = new Label
        {
            Text = string.Empty,
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Height = 20,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Color.FromArgb(15, 81, 50),
            Font = new Font("Segoe UI Semibold", 9F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(8, 0, 0, 2)
        };

        _lblCurrentItem = new Label
        {
            Text = "Current File: —",
            AutoSize = false,
            AutoEllipsis = true,
            Dock = DockStyle.Fill,
            Height = 20,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Consolas", 8.5F, FontStyle.Regular, GraphicsUnit.Point),
            Margin = new Padding(0)
        };

        panel.Controls.Add(_progressBar, 0, 0);
        panel.SetColumnSpan(_progressBar, 2);
        panel.Controls.Add(_lblProgressStats, 0, 1);
        panel.Controls.Add(_lblSpeedEta, 1, 1);
        panel.Controls.Add(_lblCurrentItem, 0, 2);
        panel.SetColumnSpan(_lblCurrentItem, 2);

        return panel;
    }

    private GroupBox BuildLogGroup()
    {
        var grpLog = new GroupBox
        {
            Text = "Live Robocopy Output",
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 6, 8, 8),
            Margin = new Padding(0)
        };

        _txtLog = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point),
            BackColor = Color.FromArgb(24, 26, 31),
            ForeColor = Color.FromArgb(224, 228, 234),
            BorderStyle = BorderStyle.FixedSingle
        };

        grpLog.Controls.Add(_txtLog);
        return grpLog;
    }

    private void WireEvents()
    {
        // Browse buttons
        _btnBrowseSource.Click += (_, _) => BrowseFolder(_txtSource, "Select Source Folder", showNewFolderButton: false);
        _btnBrowseDestination.Click += (_, _) => BrowseFolder(_txtDestination, "Select Destination Folder", showNewFolderButton: true);

        // Drag-and-drop for Source and Destination
        WireFolderDragDrop(_txtSource);
        WireFolderDragDrop(_txtDestination);

        // Live command preview updates
        EventHandler optionChanged = (_, _) =>
        {
            if (_suppressUiEvents) return;
            UpdateDynamicUiState();
        };

        _txtSource.TextChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_chkFastDeleteOnly.Checked)
            {
                DetectAndApplyDestinationDrive(applyPreset: true);
            }
            UpdateDynamicUiState();
        };
        _txtDestination.TextChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            DetectAndApplyDestinationDrive(applyPreset: true);
            UpdateDynamicUiState();
        };
        _cmbDriveType.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;

            // Apply recommended thread count preset when switching SSD tiers (user can still customize).
            _suppressUiEvents = true;
            try
            {
                if (_cmbDriveType.SelectedIndex == (int)DriveTypeMode.SataSsd)
                {
                    _numThreads.Value = CopyOptions.DefaultSataThreads;
                }
                else if (_cmbDriveType.SelectedIndex == (int)DriveTypeMode.NvmeSsd)
                {
                    _numThreads.Value = CopyOptions.DefaultNvmeThreads;
                }
            }
            finally
            {
                _suppressUiEvents = false;
            }

            UpdateDynamicUiState();
        };
        _numThreads.ValueChanged += optionChanged;
        _numRetries.ValueChanged += optionChanged;
        _numWaitSeconds.ValueChanged += optionChanged;
        _chkQuietLogging.CheckedChanged += optionChanged;
        _chkDryRun.CheckedChanged += optionChanged;
        _chkMoveDelete.CheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_chkMoveDelete.Checked && _chkFastDeleteOnly.Checked)
            {
                _suppressUiEvents = true;
                _chkFastDeleteOnly.Checked = false;
                _suppressUiEvents = false;
            }
            DetectAndApplyDestinationDrive(applyPreset: false);
            UpdateDynamicUiState();
        };
        _chkFastDeleteOnly.CheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            if (_chkFastDeleteOnly.Checked && _chkMoveDelete.Checked)
            {
                _suppressUiEvents = true;
                _chkMoveDelete.Checked = false;
                _suppressUiEvents = false;
            }
            _lastAutoDetectedDrive = string.Empty;
            DetectAndApplyDestinationDrive(applyPreset: true);
            UpdateDynamicUiState();
        };
        _chkShowProgress.CheckedChanged += optionChanged;
        _chkExclNodeModules.CheckedChanged += optionChanged;
        _chkExclGit.CheckedChanged += optionChanged;
        _chkExclDist.CheckedChanged += optionChanged;
        _chkExclBuild.CheckedChanged += optionChanged;
        _chkExclBin.CheckedChanged += optionChanged;
        _chkExclObj.CheckedChanged += optionChanged;
        _chkExclNext.CheckedChanged += optionChanged;
        _txtCustomExclusions.TextChanged += optionChanged;

        // Actions
        _btnCopyCommand.Click += OnCopyCommandClick;
        _btnStart.Click += OnStartClick;
        _btnCancel.Click += OnCancelClick;
        _btnClearLog.Click += (_, _) => _txtLog.Clear();
        _btnAbout.Click += (_, _) => ShowAboutDialog();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F1)
            {
                e.Handled = true;
                ShowAboutDialog();
            }
        };
    }

    private void ShowAboutDialog()
    {
        using var dialog = new AboutForm(_settingsService.SettingsFilePath);
        dialog.ShowDialog(this);
    }

    private static void WireFolderDragDrop(TextBox target)
    {
        target.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true &&
                e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
                paths.Length > 0 &&
                Directory.Exists(paths[0]))
            {
                e.Effect = DragDropEffects.Copy;
            }
            else
            {
                e.Effect = DragDropEffects.None;
            }
        };

        target.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths &&
                paths.Length > 0 &&
                Directory.Exists(paths[0]))
            {
                target.Text = paths[0];
            }
        };
    }

    private void BrowseFolder(TextBox target, string description, bool showNewFolderButton)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = description,
            UseDescriptionForTitle = true,
            ShowNewFolderButton = showNewFolderButton
        };

        string currentPath = target.Text.Trim();
        if (Directory.Exists(currentPath))
        {
            dialog.InitialDirectory = currentPath;
            dialog.SelectedPath = currentPath;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            target.Text = dialog.SelectedPath;
        }
    }

    private void LoadSavedSettings()
    {
        CopyOptions loaded = _settingsService.Load();

        _suppressUiEvents = true;
        try
        {
            _txtSource.Text = loaded.SourcePath;
            _txtDestination.Text = loaded.DestinationPath;
            _cmbDriveType.SelectedIndex = (int)loaded.DriveType;
            _numThreads.Value = Math.Clamp(loaded.ThreadCount, (int)_numThreads.Minimum, (int)_numThreads.Maximum);
            _numRetries.Value = Math.Clamp(loaded.Retries, (int)_numRetries.Minimum, (int)_numRetries.Maximum);
            _numWaitSeconds.Value = Math.Clamp(loaded.WaitSeconds, (int)_numWaitSeconds.Minimum, (int)_numWaitSeconds.Maximum);
            _chkQuietLogging.Checked = loaded.QuietLogging;
            _chkDryRun.Checked = loaded.DryRun;
            _chkShowProgress.Checked = loaded.ShowOverallProgress;

            _chkExclNodeModules.Checked = loaded.ExcludeNodeModules;
            _chkExclGit.Checked = loaded.ExcludeGit;
            _chkExclDist.Checked = loaded.ExcludeDist;
            _chkExclBuild.Checked = loaded.ExcludeBuild;
            _chkExclBin.Checked = loaded.ExcludeBin;
            _chkExclObj.Checked = loaded.ExcludeObj;
            _chkExclNext.Checked = loaded.ExcludeNext;
            _txtCustomExclusions.Text = loaded.CustomExclusions;
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private CopyOptions CollectOptionsFromUi() => new()
    {
        SourcePath = _txtSource.Text.Trim(),
        DestinationPath = _txtDestination.Text.Trim(),
        DriveType = _cmbDriveType.SelectedIndex switch
        {
            (int)DriveTypeMode.SataSsd => DriveTypeMode.SataSsd,
            (int)DriveTypeMode.NvmeSsd => DriveTypeMode.NvmeSsd,
            _ => DriveTypeMode.HddOrUsb
        },
        ThreadCount = (int)_numThreads.Value,
        Retries = (int)_numRetries.Value,
        WaitSeconds = (int)_numWaitSeconds.Value,
        QuietLogging = _chkQuietLogging.Checked,
        DryRun = _chkDryRun.Checked,
        MoveAndDeleteSource = _chkMoveDelete.Checked,
        FastDeleteOnly = _chkFastDeleteOnly.Checked,
        ShowOverallProgress = _chkShowProgress.Checked,
        ExcludeNodeModules = _chkExclNodeModules.Checked,
        ExcludeGit = _chkExclGit.Checked,
        ExcludeDist = _chkExclDist.Checked,
        ExcludeBuild = _chkExclBuild.Checked,
        ExcludeBin = _chkExclBin.Checked,
        ExcludeObj = _chkExclObj.Checked,
        ExcludeNext = _chkExclNext.Checked,
        CustomExclusions = _txtCustomExclusions.Text.Trim()
    };

    private string GetSelectedDriveModeHint() => _cmbDriveType.SelectedIndex switch
    {
        (int)DriveTypeMode.SataSsd => $"Multi-Threaded, Balanced (/MT:{(int)_numThreads.Value})",
        (int)DriveTypeMode.NvmeSsd => $"Multi-Threaded, Max Speed (/MT:{(int)_numThreads.Value})",
        _ => "Single-Threaded, Prevents Thrashing (no /MT)"
    };

    private string GetDriveDetectionTargetPath() =>
        _chkFastDeleteOnly.Checked ? _txtSource.Text : _txtDestination.Text;

    private void DetectAndApplyDestinationDrive(bool applyPreset)
    {
        DetectedDriveInfo info = DriveDetectorService.Detect(GetDriveDetectionTargetPath());

        if (!info.Detected)
        {
            _lastAutoDetectedDrive = string.Empty;
            UpdateDriveHintLabel(info);
            return;
        }

        // Only auto-switch the dropdown when the destination drive letter changes,
        // so manual user overrides on the same drive are preserved.
        bool driveChanged = !string.Equals(_lastAutoDetectedDrive, info.DriveLabel, StringComparison.OrdinalIgnoreCase);
        _lastAutoDetectedDrive = info.DriveLabel;

        if (applyPreset && driveChanged && !_robocopyService.IsRunning)
        {
            _suppressUiEvents = true;
            try
            {
                _cmbDriveType.SelectedIndex = (int)info.RecommendedMode;
                if (info.RecommendedMode == DriveTypeMode.SataSsd)
                {
                    _numThreads.Value = CopyOptions.DefaultSataThreads;
                }
                else if (info.RecommendedMode == DriveTypeMode.NvmeSsd)
                {
                    _numThreads.Value = CopyOptions.DefaultNvmeThreads;
                }
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        UpdateDriveHintLabel(info);
    }

    private void UpdateDriveHintLabel(DetectedDriveInfo? info = null)
    {
        DetectedDriveInfo detected = info ?? DriveDetectorService.Detect(GetDriveDetectionTargetPath());
        string modeHint = GetSelectedDriveModeHint();

        if (!detected.Detected)
        {
            string targetWord = _chkFastDeleteOnly.Checked ? "target" : "destination";
            _lblDetectedDrive.Text = $"{modeHint} — Drive auto-detects when a {targetWord} folder is selected.";
            _lblDetectedDrive.ForeColor = Color.FromArgb(100, 116, 139);
            _lblDetectedDrive.Font = new Font("Segoe UI", 8.25F, FontStyle.Italic, GraphicsUnit.Point);
            return;
        }

        _lblDetectedDrive.Text = $"{detected.DisplayText} — {modeHint}";
        _lblDetectedDrive.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        _lblDetectedDrive.ForeColor = detected.RecommendedMode switch
        {
            DriveTypeMode.NvmeSsd => Color.FromArgb(15, 118, 110),
            DriveTypeMode.SataSsd => Color.FromArgb(0, 103, 192),
            _ => Color.FromArgb(180, 83, 9)
        };
    }

    private void UpdateDynamicUiState()
    {
        bool isRunning = _robocopyService.IsRunning;
        bool isDeleteOnly = _chkFastDeleteOnly.Checked;
        bool isMultiThreaded = _cmbDriveType.SelectedIndex is (int)DriveTypeMode.SataSsd or (int)DriveTypeMode.NvmeSsd;

        _numThreads.Enabled = isMultiThreaded && !isRunning;
        _lblSource.Text = isDeleteOnly ? "Folder to Delete:" : "Source Folder:";
        _txtDestination.Enabled = !isDeleteOnly && !isRunning;
        _btnBrowseDestination.Enabled = !isDeleteOnly && !isRunning;
        _grpExclusions.Enabled = !isDeleteOnly && !isRunning;
        _chkShowProgress.Enabled = !isDeleteOnly && !isRunning;

        UpdateDriveHintLabel();

        if (_chkDryRun.Checked)
        {
            _btnStart.Text = "Start Dry Run";
            if (!isRunning)
            {
                _btnStart.BackColor = Color.FromArgb(0, 103, 192);
            }
        }
        else if (isDeleteOnly)
        {
            _btnStart.Text = "Start Fast Delete";
            if (!isRunning)
            {
                _btnStart.BackColor = Color.FromArgb(185, 28, 28);
            }
        }
        else if (_chkMoveDelete.Checked)
        {
            _btnStart.Text = "Start Copy & Delete";
            if (!isRunning)
            {
                _btnStart.BackColor = Color.FromArgb(185, 28, 28);
            }
        }
        else
        {
            _btnStart.Text = "Start Copy";
            if (!isRunning)
            {
                _btnStart.BackColor = Color.FromArgb(0, 103, 192);
            }
        }

        CopyOptions current = CollectOptionsFromUi();
        _txtCommandPreview.Text = RobocopyService.BuildCommandPreview(current);

        if (!_robocopyService.IsRunning)
        {
            _lblCurrentItem.Text = _chkShowProgress.Checked ? "Current File: —" : "Current Folder: —";
        }
    }

    private void OnCopyCommandClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_txtCommandPreview.Text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(_txtCommandPreview.Text);
            _btnCopyCommand.Text = "Copied!";
            _copyFeedbackTimer.Stop();
            _copyFeedbackTimer.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Could not copy command to clipboard:\n{ex.Message}",
                "Clipboard Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    private async void OnStartClick(object? sender, EventArgs e)
    {
        if (_robocopyService.IsRunning)
        {
            return;
        }

        CopyOptions options = CollectOptionsFromUi();
        ValidationResult validation = RobocopyService.ValidateOptions(options);
        if (!validation.IsValid)
        {
            SetBannerState(
                Color.FromArgb(252, 232, 230),
                Color.FromArgb(197, 34, 31),
                "Validation Failed",
                validation.ErrorMessage ?? "Please check your Source and Destination paths.");

            MessageBox.Show(
                this,
                validation.ErrorMessage,
                "Invalid Configuration",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // Require explicit confirmation before permanently deleting a folder (Fast Delete Only /MIR).
        if (options.FastDeleteOnly && !options.DryRun)
        {
            string confirmDeleteMsg =
                "WARNING: Fast Delete Only (/MIR) is enabled.\n\n" +
                "The entire folder below and ALL files/subfolders inside it will be PERMANENTLY DELETED without copying anything.\n\n" +
                "Deleted items will NOT be sent to the Recycle Bin and CANNOT be undone.\n\n" +
                $"Folder to permanently delete:\n{options.SourcePath}\n\n" +
                "Are you sure you want to permanently delete this folder?";

            DialogResult confirm = MessageBox.Show(
                this,
                confirmDeleteMsg,
                "Confirm Permanent Folder Deletion (No Recycle Bin)",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                return;
            }
        }
        // Require explicit confirmation before permanently deleting source files (/MOVE).
        else if (options.MoveAndDeleteSource && !options.DryRun)
        {
            string confirmMessage =
                "WARNING: Fast Delete (/MOVE) is enabled.\n\n" +
                "All copied files and folders will be PERMANENTLY DELETED from the Source folder after copying.\n\n" +
                "Deleted files will NOT be sent to the Recycle Bin and CANNOT be undone.\n\n" +
                $"Source (will be deleted after copy):\n{options.SourcePath}\n\n" +
                $"Destination:\n{options.DestinationPath}\n\n" +
                "Are you sure you want to permanently delete the copied source files?";

            DialogResult confirm = MessageBox.Show(
                this,
                confirmMessage,
                "Confirm Permanent Deletion (No Recycle Bin)",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                return;
            }
        }

        // Persist valid settings before starting.
        _settingsService.Save(options);

        // Prepare UI for active run.
        while (_logQueue.TryDequeue(out _)) { }
        _txtLog.Clear();
        _lblElapsed.Text = "Elapsed: 00:00:00";
        _lblSpeedEta.Text = string.Empty;

        SetRunningUiState(isRunning: true);

        if (options.FastDeleteOnly)
        {
            _progressBar.Style = ProgressBarStyle.Marquee;
            _progressBar.Value = 0;
            _lblProgressStats.Text = options.DryRun
                ? "Running Fast Delete Dry Run..."
                : "Permanently deleting folder contents (/MIR)...";
            _lblCurrentItem.Text = $"Target: {options.SourcePath}";
            SetBannerState(
                Color.FromArgb(252, 232, 230),
                Color.FromArgb(197, 34, 31),
                options.DryRun ? "Fast Delete Dry Run in Progress" : "Fast Delete in Progress",
                options.DryRun
                    ? "Simulating permanent deletion without removing any files."
                    : "Permanently purging folder contents via robocopy /MIR (bypassing Recycle Bin).");
        }
        else if (options.ShowOverallProgress)
        {
            _progressBar.Style = ProgressBarStyle.Marquee;
            _progressBar.Value = 0;
            _lblProgressStats.Text = "Scanning files...";
            _lblCurrentItem.Text = "Current File: Scanning source and destination...";
            SetBannerState(
                Color.FromArgb(232, 240, 254),
                Color.FromArgb(25, 103, 210),
                "Scanning files...",
                "Pre-scanning total files and bytes to calculate accurate progress and ETA.");
        }
        else
        {
            _progressBar.Style = ProgressBarStyle.Marquee;
            _progressBar.Value = 0;
            _lblProgressStats.Text = options.DryRun
                ? "Running Dry Run (No Pre-Scan)..."
                : "Copying in Max Speed mode (No Pre-Scan)...";
            _lblCurrentItem.Text = "Current Folder: Starting...";
            SetBannerState(
                Color.FromArgb(232, 240, 254),
                Color.FromArgb(25, 103, 210),
                options.DryRun ? "Dry Run in Progress" : "Copy in Progress",
                "Running robocopy without pre-scan for maximum throughput.");
        }

        _progressTimer.Start();

        RobocopyResult result;
        try
        {
            result = await _robocopyService.RunAsync(
                options,
                onLogLine: EnqueueLogLine,
                onPhaseChanged: OnServicePhaseChanged);
        }
        finally
        {
            _progressTimer.Stop();
            FlushLogQueue();
            SetRunningUiState(isRunning: false);
        }

        ApplyFinalResult(result, options);
    }

    private void OnCancelClick(object? sender, EventArgs e)
    {
        if (!_robocopyService.IsRunning)
        {
            return;
        }

        _btnCancel.Enabled = false;
        SetBannerState(
            Color.FromArgb(254, 243, 226),
            Color.FromArgb(176, 96, 0),
            "Cancelling...",
            "Terminating robocopy process tree...");

        _robocopyService.Cancel();
    }

    private void OnServicePhaseChanged(CopyPhase phase)
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        BeginInvoke(() =>
        {
            if (IsDisposed) return;

            if (phase == CopyPhase.CopyingWithProgress)
            {
                _progressBar.Style = ProgressBarStyle.Continuous;
                _progressBar.Value = 0;
                SetBannerState(
                    Color.FromArgb(232, 240, 254),
                    Color.FromArgb(25, 103, 210),
                    _chkDryRun.Checked ? "Dry Run in Progress" : "Copying Files...",
                    "Tracking real-time file progress, transfer speed, and estimated time remaining.");
            }
        });
    }

    private void OnProgressTimerTick(object? sender, EventArgs e)
    {
        CopyProgressSnapshot snap = _robocopyService.GetProgressSnapshot();
        _lblElapsed.Text = $"Elapsed: {RobocopyService.FormatDuration(snap.Elapsed)}";

        switch (snap.Phase)
        {
            case CopyPhase.PreScanning:
                if (_progressBar.Style != ProgressBarStyle.Marquee)
                {
                    _progressBar.Style = ProgressBarStyle.Marquee;
                }
                _lblProgressStats.Text = "Scanning files...";
                _lblSpeedEta.Text = string.Empty;
                break;

            case CopyPhase.CopyingWithProgress:
                if (_progressBar.Style != ProgressBarStyle.Continuous)
                {
                    _progressBar.Style = ProgressBarStyle.Continuous;
                }

                int percent = ComputePercentage(snap);
                _progressBar.Value = Math.Clamp(percent, 0, 100);

                _lblProgressStats.Text =
                    $"{percent}% — {snap.CompletedFiles:N0} / {snap.TotalFiles:N0} files " +
                    $"({RobocopyService.FormatBytes(snap.CompletedBytes)} / {RobocopyService.FormatBytes(snap.TotalBytes)})";

                if (snap.BytesPerSecond > 0)
                {
                    string etaText = snap.EstimatedRemaining.HasValue
                        ? $"Est. {RobocopyService.FormatDuration(snap.EstimatedRemaining.Value)} remaining"
                        : "Estimating...";
                    _lblSpeedEta.Text = $"{RobocopyService.FormatSpeed(snap.BytesPerSecond)} — {etaText}";
                }
                else
                {
                    _lblSpeedEta.Text = snap.SessionTargetBytes == 0 ? "Up to date" : "Calculating speed...";
                }

                _lblCurrentItem.Text = string.IsNullOrEmpty(snap.CurrentItem)
                    ? "Current File: Preparing..."
                    : $"Current File: {snap.CurrentItem}";
                break;

            case CopyPhase.CopyingIndeterminate:
                if (_progressBar.Style != ProgressBarStyle.Marquee)
                {
                    _progressBar.Style = ProgressBarStyle.Marquee;
                }
                _lblSpeedEta.Text = "Max Speed Mode";
                _lblCurrentItem.Text = string.IsNullOrEmpty(snap.CurrentItem)
                    ? "Current Folder: Working..."
                    : $"Current Folder: {snap.CurrentItem}";
                break;
        }
    }

    private static int ComputePercentage(CopyProgressSnapshot snap)
    {
        if (snap.TotalBytes > 0)
        {
            return (int)Math.Clamp(Math.Round((double)snap.CompletedBytes * 100.0 / snap.TotalBytes), 0, 100);
        }

        if (snap.TotalFiles > 0)
        {
            return (int)Math.Clamp(Math.Round((double)snap.CompletedFiles * 100.0 / snap.TotalFiles), 0, 100);
        }

        return 0;
    }

    private void ApplyFinalResult(RobocopyResult result, CopyOptions options)
    {
        _lblElapsed.Text = $"Elapsed: {RobocopyService.FormatDuration(result.Elapsed)}";

        CopyProgressSnapshot finalSnap = _robocopyService.GetProgressSnapshot();

        if (_progressBar.Style == ProgressBarStyle.Marquee)
        {
            _progressBar.Style = ProgressBarStyle.Continuous;
        }

        switch (result.Outcome)
        {
            case RobocopyOutcome.Success:
                _progressBar.Value = 100;
                if (options.ShowOverallProgress && finalSnap.TotalFiles > 0)
                {
                    _lblProgressStats.Text =
                        $"100% — {finalSnap.CompletedFiles:N0} / {finalSnap.TotalFiles:N0} files " +
                        $"({RobocopyService.FormatBytes(finalSnap.CompletedBytes)} / {RobocopyService.FormatBytes(finalSnap.TotalBytes)})";
                }
                else
                {
                    _lblProgressStats.Text = options.DryRun ? "Dry Run Complete" : "Transfer Complete";
                }

                if (finalSnap.SessionCopiedBytes > 0 && result.Elapsed.TotalSeconds > 0.1)
                {
                    double avgSpeed = finalSnap.SessionCopiedBytes / result.Elapsed.TotalSeconds;
                    _lblSpeedEta.Text = $"Avg. {RobocopyService.FormatSpeed(avgSpeed)}";
                }
                else
                {
                    _lblSpeedEta.Text = "Completed";
                }

                SetBannerState(
                    Color.FromArgb(230, 244, 234),
                    Color.FromArgb(19, 115, 51),
                    result.Summary,
                    result.DetailedDescription);
                break;

            case RobocopyOutcome.Cancelled:
                if (!options.FastDeleteOnly && options.ShowOverallProgress)
                {
                    int pct = ComputePercentage(finalSnap);
                    _progressBar.Value = Math.Clamp(pct, 0, 100);
                    _lblProgressStats.Text =
                        $"Cancelled at {pct}% — {finalSnap.CompletedFiles:N0} / {finalSnap.TotalFiles:N0} files";
                }
                else
                {
                    _progressBar.Value = 0;
                    _lblProgressStats.Text = "Cancelled";
                }

                _lblSpeedEta.Text = "Stopped";

                SetBannerState(
                    Color.FromArgb(254, 243, 226),
                    Color.FromArgb(176, 96, 0),
                    result.Summary,
                    result.DetailedDescription);
                break;

            default:
                if (!options.FastDeleteOnly && options.ShowOverallProgress)
                {
                    _progressBar.Value = Math.Clamp(ComputePercentage(finalSnap), 0, 100);
                }
                else
                {
                    _progressBar.Value = 0;
                }

                _lblProgressStats.Text = $"Finished with errors (Exit Code {result.ExitCode})";
                _lblSpeedEta.Text = "Failed";

                SetBannerState(
                    Color.FromArgb(252, 232, 230),
                    Color.FromArgb(197, 34, 31),
                    result.Summary,
                    result.DetailedDescription);
                break;
        }
    }

    private void SetRunningUiState(bool isRunning)
    {
        _grpPaths.Enabled = !isRunning;
        _grpOptions.Enabled = !isRunning;
        _grpExclusions.Enabled = !isRunning;
        _btnStart.Enabled = !isRunning;
        _btnCancel.Enabled = isRunning;

        if (isRunning)
        {
            _btnStart.BackColor = Color.FromArgb(156, 188, 220);
            _btnCancel.BackColor = Color.FromArgb(217, 48, 37);
            _btnCancel.ForeColor = Color.White;
            _btnCancel.Cursor = Cursors.Hand;
        }
        else
        {
            _btnStart.BackColor = Color.FromArgb(0, 103, 192);
            _btnCancel.BackColor = Color.FromArgb(225, 228, 232);
            _btnCancel.ForeColor = Color.FromArgb(55, 65, 81);
            _btnCancel.Cursor = Cursors.Default;
            UpdateDynamicUiState();
        }
    }

    private void SetBannerState(Color backColor, Color foreColor, string title, string detail)
    {
        _pnlStatusBanner.BackColor = backColor;
        _lblStatusTitle.ForeColor = foreColor;
        _lblStatusTitle.Text = title;
        _lblStatusDetail.ForeColor = foreColor;
        _lblStatusDetail.Text = detail;
    }

    private void EnqueueLogLine(string line, bool isError)
    {
        string formatted = isError ? $"[ERR] {line}" : line;
        _logQueue.Enqueue(formatted);

        if (Interlocked.CompareExchange(ref _logFlushScheduled, 1, 0) == 0)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                Interlocked.Exchange(ref _logFlushScheduled, 0);
                return;
            }

            try
            {
                BeginInvoke(FlushLogQueue);
            }
            catch (ObjectDisposedException)
            {
                Interlocked.Exchange(ref _logFlushScheduled, 0);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Exchange(ref _logFlushScheduled, 0);
            }
        }
    }

    private void FlushLogQueue()
    {
        Interlocked.Exchange(ref _logFlushScheduled, 0);

        if (IsDisposed || _logQueue.IsEmpty)
        {
            return;
        }

        var batch = new StringBuilder();
        int count = 0;
        const int maxLinesPerFlush = 500;

        while (count < maxLinesPerFlush && _logQueue.TryDequeue(out string? line))
        {
            batch.AppendLine(line);
            count++;
        }

        if (batch.Length > 0)
        {
            if (_txtLog.TextLength + batch.Length > MaxLogCharacters)
            {
                string existing = _txtLog.Text;
                int keepStart = Math.Max(0, existing.Length - TrimLogToCharacters);
                int newlineIndex = existing.IndexOf('\n', keepStart);
                if (newlineIndex >= 0 && newlineIndex + 1 < existing.Length)
                {
                    keepStart = newlineIndex + 1;
                }

                _txtLog.Text = "[... earlier log output trimmed ...]" + Environment.NewLine + existing[keepStart..];
            }

            _txtLog.AppendText(batch.ToString());
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        // If more lines remain in the queue, schedule another UI pass.
        if (!_logQueue.IsEmpty && Interlocked.CompareExchange(ref _logFlushScheduled, 1, 0) == 0)
        {
            BeginInvoke(FlushLogQueue);
        }
    }

    private void OnMainFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_robocopyService.IsRunning)
        {
            DialogResult choice = MessageBox.Show(
                this,
                "A robocopy transfer is currently running.\n\nDo you want to stop the transfer and exit RoboCopyUI?",
                "Transfer In Progress",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (choice != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            _robocopyService.Cancel();
        }

        _progressTimer.Stop();
        _copyFeedbackTimer.Stop();
        _settingsService.Save(CollectOptionsFromUi());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _progressTimer.Dispose();
            _copyFeedbackTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}
