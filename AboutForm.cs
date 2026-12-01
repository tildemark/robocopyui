using System.Diagnostics;
using System.Drawing.Drawing2D;
using RoboCopyUI.Models;

namespace RoboCopyUI;

/// <summary>
/// Modal About dialog crediting the developer, displaying version/runtime details,
/// local settings path, and official links (Website, Download, Privacy Policy, Terms, GitHub).
/// </summary>
public sealed class AboutForm : Form
{
    private readonly string _settingsFilePath;
    private Button _btnCopyInfo = null!;
    private readonly System.Windows.Forms.Timer _copyResetTimer;
    private Image? _logoImage;
    private Image? _companyLogoImage;

    public AboutForm(string settingsFilePath)
    {
        _settingsFilePath = settingsFilePath;

        Text = $"About {AppMetadata.AppName}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 450);
        Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        BackColor = Color.FromArgb(245, 247, 250);
        Icon = AppMetadata.LoadAppIcon();

        _copyResetTimer = new System.Windows.Forms.Timer { Interval = 1500 };
        _copyResetTimer.Tick += (_, _) =>
        {
            _copyResetTimer.Stop();
            _btnCopyInfo.Text = "Copy System Info";
        };

        BuildLayout();
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(16)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 0: Header banner
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 1: Details card
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 2: Links card
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));// 3: Spacer / privacy note
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 4: Footer buttons

        root.Controls.Add(BuildHeaderPanel(), 0, 0);
        root.Controls.Add(BuildDetailsGroup(), 0, 1);
        root.Controls.Add(BuildLinksGroup(), 0, 2);
        root.Controls.Add(BuildPrivacyNoteLabel(), 0, 3);
        root.Controls.Add(BuildFooterButtons(), 0, 4);

        Controls.Add(root);
    }

    private Control BuildHeaderPanel()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 76,
            BackColor = Color.FromArgb(15, 23, 42),
            Padding = new Padding(14, 12, 14, 12),
            Margin = new Padding(0, 0, 0, 12)
        };

        _logoImage = AppMetadata.LoadAppLogoImage();
        Control badge;
        if (_logoImage is not null)
        {
            badge = new PictureBox
            {
                Image = _logoImage,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(50, 50),
                Location = new Point(14, 13),
                BackColor = Color.Transparent
            };
        }
        else
        {
            var fallbackBadge = new Panel
            {
                Size = new Size(48, 48),
                Location = new Point(14, 14),
                BackColor = Color.Transparent
            };
            fallbackBadge.Paint += PaintAppBadge;
            badge = fallbackBadge;
        }

        var lblTitle = new Label
        {
            Text = $"{AppMetadata.AppName}  v{AppMetadata.Version}",
            AutoSize = true,
            Location = new Point(74, 14),
            Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.White,
            BackColor = Color.Transparent
        };

        var lblTagline = new Label
        {
            Text = AppMetadata.Tagline,
            AutoSize = true,
            Location = new Point(75, 42),
            Font = new Font("Segoe UI", 8.75F, FontStyle.Regular, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(148, 163, 184),
            BackColor = Color.Transparent
        };

        panel.Controls.Add(badge);
        panel.Controls.Add(lblTitle);
        panel.Controls.Add(lblTagline);

        _companyLogoImage = AppMetadata.LoadCompanyLogoImage();
        if (_companyLogoImage is not null)
        {
            var companyLogoBox = new PictureBox
            {
                Image = _companyLogoImage,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(40, 40),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(panel.Width - 54, 18),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand
            };
            companyLogoBox.Click += (_, _) => OpenExternalUrl(AppMetadata.DeveloperWebsiteUrl);
            panel.Controls.Add(companyLogoBox);
        }

        return panel;
    }

    private static void PaintAppBadge(object? sender, PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(0, 0, 47, 47);

        using var bgBrush = new LinearGradientBrush(
            rect,
            Color.FromArgb(37, 99, 235),
            Color.FromArgb(16, 185, 129),
            45F);
        using var path = CreateRoundedRectangle(rect, 10);
        e.Graphics.FillPath(bgBrush, path);

        using var iconFont = new Font("Consolas", 14F, FontStyle.Bold, GraphicsUnit.Point);
        using var textBrush = new SolidBrush(Color.White);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        e.Graphics.DrawString("RC", iconFont, textBrush, rect, sf);
    }

    private static GraphicsPath CreateRoundedRectangle(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    private GroupBox BuildDetailsGroup()
    {
        var grp = new GroupBox
        {
            Text = "Application & Credits",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 8, 10, 10),
            Margin = new Padding(0, 0, 0, 10)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 7
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        AddDetailRow(grid, 0, "Developer:", $"{AppMetadata.DeveloperName} ({AppMetadata.DeveloperHandle})", isLink: true, url: AppMetadata.DeveloperWebsiteUrl);
        AddDetailRow(grid, 1, "Contact:", AppMetadata.ContactEmail, isLink: true, url: $"mailto:{AppMetadata.ContactEmail}");
        AddDetailRow(grid, 2, "Version:", $"{AppMetadata.Version} ({AppMetadata.CopyrightNotice})");
        AddDetailRow(grid, 3, "Runtime:", AppMetadata.RuntimeDescription);
        AddDetailRow(grid, 4, "Platform:", AppMetadata.OsDescription);
        AddDetailRow(grid, 5, "Engine:", "Windows Built-in Robocopy (Zero third-party dependencies)");
        AddDetailRow(grid, 6, "Settings:", _settingsFilePath, isLink: true, openFolder: true);

        grp.Controls.Add(grid);
        return grp;
    }

    private void AddDetailRow(
        TableLayoutPanel grid,
        int rowIndex,
        string labelText,
        string valueText,
        bool isLink = false,
        string? url = null,
        bool openFolder = false)
    {
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblKey = new Label
        {
            Text = labelText,
            AutoSize = true,
            Font = new Font("Segoe UI Semibold", 8.75F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = Color.FromArgb(51, 65, 85),
            Margin = new Padding(0, 2, 10, 3)
        };

        Control valueControl;
        if (isLink)
        {
            var link = new LinkLabel
            {
                Text = valueText,
                AutoSize = false,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                Height = 19,
                LinkColor = Color.FromArgb(0, 103, 192),
                ActiveLinkColor = Color.FromArgb(0, 78, 152),
                Margin = new Padding(0, 2, 0, 3)
            };

            link.LinkClicked += (_, _) =>
            {
                if (openFolder)
                {
                    OpenSettingsFolder();
                }
                else if (!string.IsNullOrWhiteSpace(url))
                {
                    OpenExternalUrl(url);
                }
            };

            valueControl = link;
        }
        else
        {
            valueControl = new Label
            {
                Text = valueText,
                AutoSize = false,
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                Height = 19,
                ForeColor = Color.FromArgb(30, 41, 59),
                Margin = new Padding(0, 2, 0, 3)
            };
        }

        grid.Controls.Add(lblKey, 0, rowIndex);
        grid.Controls.Add(valueControl, 1, rowIndex);
    }

    private GroupBox BuildLinksGroup()
    {
        var grp = new GroupBox
        {
            Text = "Official Links & Legal",
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 8),
            Margin = new Padding(0, 0, 0, 8)
        };

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0)
        };

        flow.Controls.Add(CreateLink("Website (robocopyui.sanchez.ph)", AppMetadata.WebsiteUrl));
        flow.Controls.Add(CreateLink("Download / Updates", AppMetadata.DownloadUrl));
        flow.Controls.Add(CreateLink("Privacy Policy", AppMetadata.PrivacyPolicyUrl));
        flow.Controls.Add(CreateLink("Terms of Service", AppMetadata.TermsOfServiceUrl));
        flow.Controls.Add(CreateLink("GitHub Repository", AppMetadata.RepositoryUrl));

        grp.Controls.Add(flow);
        return grp;
    }

    private LinkLabel CreateLink(string text, string url)
    {
        var link = new LinkLabel
        {
            Text = text,
            AutoSize = true,
            LinkColor = Color.FromArgb(0, 103, 192),
            ActiveLinkColor = Color.FromArgb(0, 78, 152),
            Margin = new Padding(0, 2, 16, 4)
        };
        link.LinkClicked += (_, _) => OpenExternalUrl(url);
        return link;
    }

    private static Label BuildPrivacyNoteLabel() => new()
    {
        Text = AppMetadata.LicenseSummary + " — Runs entirely on your PC with no analytics or cloud calls.",
        AutoSize = false,
        Dock = DockStyle.Fill,
        ForeColor = Color.FromArgb(71, 85, 105),
        Font = new Font("Segoe UI", 8.25F, FontStyle.Italic, GraphicsUnit.Point),
        TextAlign = ContentAlignment.BottomLeft,
        Margin = new Padding(2, 0, 2, 8)
    };

    private Control BuildFooterButtons()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0)
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _btnCopyInfo = new Button
        {
            Text = "Copy System Info",
            AutoSize = true,
            MinimumSize = new Size(124, 30),
            Anchor = AnchorStyles.Left,
            Margin = new Padding(0)
        };
        _btnCopyInfo.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetText(AppMetadata.BuildDiagnosticSummary(_settingsFilePath));
                _btnCopyInfo.Text = "Copied!";
                _copyResetTimer.Stop();
                _copyResetTimer.Start();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Could not copy system info:\n{ex.Message}", "Clipboard Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        var btnClose = new Button
        {
            Text = "Close",
            DialogResult = DialogResult.OK,
            AutoSize = true,
            MinimumSize = new Size(88, 30),
            Anchor = AnchorStyles.Right,
            Margin = new Padding(8, 0, 0, 0)
        };

        AcceptButton = btnClose;
        CancelButton = btnClose;

        bar.Controls.Add(_btnCopyInfo, 0, 0);
        bar.Controls.Add(btnClose, 1, 0);
        return bar;
    }

    private void OpenSettingsFolder()
    {
        try
        {
            string? dir = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo
                {
                    FileName = dir,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open settings folder:\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open link:\n{url}\n\n{ex.Message}", "Error",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _copyResetTimer.Dispose();
            _logoImage?.Dispose();
            _companyLogoImage?.Dispose();
        }

        base.Dispose(disposing);
    }
}
