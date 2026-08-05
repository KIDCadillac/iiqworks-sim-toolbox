using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal enum PendingProfileUiActionKind
    {
        SelectProfile,
        ConfirmSwitch,
    }

    internal sealed class PendingProfileUiAction
    {
        internal PendingProfileUiActionKind Kind { get; private set; }
        internal string TargetProfileName { get; private set; }
        internal long RequiredRefreshTicket { get; private set; }
        internal string SuccessMessage { get; private set; }

        internal PendingProfileUiAction(
            PendingProfileUiActionKind kind,
            string targetProfileName,
            long requiredRefreshTicket,
            string successMessage)
        {
            Kind = kind;
            TargetProfileName = targetProfileName;
            RequiredRefreshTicket = requiredRefreshTicket;
            SuccessMessage = successMessage;
        }

        internal bool Matches(ToolboxStatus status)
        {
            if (status == null || string.IsNullOrWhiteSpace(TargetProfileName))
            {
                return false;
            }

            var targetExists = status.Profiles.Any(profile =>
                profile != null &&
                string.IsNullOrWhiteSpace(profile.Error) &&
                string.Equals(
                    profile.Name,
                    TargetProfileName,
                    StringComparison.OrdinalIgnoreCase));
            if (!targetExists)
            {
                return false;
            }

            return Kind != PendingProfileUiActionKind.ConfirmSwitch ||
                string.Equals(
                    status.ActiveProfile,
                    TargetProfileName,
                    StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class ProfileRefreshSequencer
    {
        private long nextTicket;
        private PendingProfileUiAction pendingAction;

        internal bool HasPendingAction
        {
            get { return pendingAction != null; }
        }

        internal long NextTicket()
        {
            nextTicket = checked(nextTicket + 1L);
            return nextTicket;
        }

        internal void Register(
            PendingProfileUiActionKind kind,
            string targetProfileName,
            long requiredRefreshTicket,
            string successMessage)
        {
            if (pendingAction != null)
            {
                throw new InvalidOperationException(
                    "已有配置操作正在等待状态刷新。");
            }
            pendingAction = new PendingProfileUiAction(
                kind,
                targetProfileName,
                requiredRefreshTicket,
                successMessage);
        }

        internal PendingProfileUiAction PendingFor(long appliedRefreshTicket)
        {
            return pendingAction != null &&
                appliedRefreshTicket >= pendingAction.RequiredRefreshTicket
                    ? pendingAction
                    : null;
        }

        internal void Complete(PendingProfileUiAction action)
        {
            if (object.ReferenceEquals(pendingAction, action))
            {
                pendingAction = null;
            }
        }

        internal void Clear()
        {
            pendingAction = null;
        }
    }

    internal sealed class MainForm : Form
    {
        private const int WindowNonClientHitTest = 0x0084;
        private const int WindowNonClientMouseMove = 0x00A0;
        private const int WindowNonClientLeftButtonDown = 0x00A1;
        private const int WindowNonClientLeftButtonUp = 0x00A2;
        private const int WindowCancelMode = 0x001F;
        private const int WindowMouseMove = 0x0200;
        private const int WindowLeftButtonUp = 0x0202;
        private const int WindowCaptureChanged = 0x0215;
        private const int ClientArea = 1;
        private const int CaptionArea = 2;
        private const int HitLeft = 10;
        private const int HitRight = 11;
        private const int HitTop = 12;
        private const int HitTopLeft = 13;
        private const int HitTopRight = 14;
        private const int HitBottom = 15;
        private const int HitBottomLeft = 16;
        private const int HitBottomRight = 17;
        private const int WindowResizeFrameStyle = 0x00040000;
        private const int WindowResizeGripLogicalPixels = 10;

        private enum WindowButtonGlyph
        {
            Minimize,
            Maximize,
            Restore,
            Close,
        }

        private static readonly Color WindowColor = Color.FromArgb(15, 20, 27);
        private static readonly Color CardColor = Color.FromArgb(25, 32, 42);
        private static readonly Color BorderColor = Color.FromArgb(49, 62, 76);
        private static readonly Color OutlineColor = Color.FromArgb(234, 105, 34);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color AccentColor = Color.FromArgb(234, 105, 34);
        private static readonly Color AccentSelectionColor =
            Color.FromArgb(91, 50, 28);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);

        private readonly ToolboxService service;
        private readonly ToolboxUpdateService updateService;
        private readonly ToolTip actionToolTip;
        private readonly Label activeProfileLabel;
        private readonly Label runtimeStatusLabel;
        private readonly Label subtitleLabel;
        private readonly ComboBox simVersionComboBox;
        private readonly Label licenseModeLabel;
        private readonly Label operationStatusLabel;
        private readonly TextBox keyTextBox;
        private readonly DataGridView profileGrid;
        private readonly ListBox packageList;
        private readonly Button restoreProfileButton;
        private readonly Button createProfileButton;
        private readonly Button cloneProfileButton;
        private readonly Button renameProfileButton;
        private readonly Button deleteProfileButton;
        private readonly Button activateButton;
        private readonly Button productKeyModeButton;
        private readonly Button installPackageButton;
        private readonly Button removePackageButton;
        private readonly Button editProfileContentsButton;
        private readonly Button updateButton;
        private readonly Button stopVisualComponentsButton;
        private readonly ToolboxNavigationRail navigationRail;
        private readonly RepositoryPanel repositoryPanel;
        private readonly ConfigurationWorkbenchPanel configurationWorkbenchPanel;
        private readonly OnlineRepositoryPanel onlineRepositoryPanel;
        private readonly LicensePanel licensePanel;
        private readonly DeviceManagerPanel deviceManagerPanel;
        private PathSettingsPanel pathSettingsPanel;
        private readonly TabPage profileTab;
        private readonly TabPage profileSwitchTab;
        private readonly TabPage repositoryTab;
        private readonly TabPage onlineRepositoryTab;
        private readonly TabPage licenseTab;
        private readonly TabPage deviceManagerTab;
        private readonly TabPage pathTab;
        private readonly Panel profileSwitchCard;
        private readonly DarkTabControl rightTabs;
        private ToolboxStatus currentStatus;
        private WorkspaceContext workspaceContext;
        private AppRoute activeRoute = AppRoute.ConfigurationSwitch;
        private RepositorySource activeRepositorySource =
            RepositorySource.Local;
        private bool initialStatusLoaded;
        private bool repositoryLoaded;
        private bool onlineRepositoryLoaded;
        private bool previewCaptureMode;
        private bool formShown;
        private bool licenseWorkspaceNoticeShowing;
        private bool allowLicenseTabSelection;
        private int pendingLicenseSection = -1;
        private bool refreshRunning;
        private bool refreshQueued;
        private bool repositoryRefreshQueued;
        private bool updateCheckRunning;
        private bool visualComponentsStopRunning;
        private bool configurationWorkbenchBusy;
        private readonly ProfileRefreshSequencer profileRefreshSequencer =
            new ProfileRefreshSequencer();
        private long queuedRefreshTicket;
        private string queuedRefreshMessage;
        private bool? queuedRefreshMessageSuccess;
        private string queuedSimVersion;
        private int profileLocationHoverRow = -1;
        private int windowDragSurfaceCount;
        private bool headerLayoutStableForProbe;
        private int manualResizeHit = ClientArea;
        private Point manualResizeCursorStart;
        private Rectangle manualResizeBoundsStart;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr window,
            int message,
            IntPtr parameter,
            IntPtr data);

        internal MainForm(ToolboxService service)
        {
            this.service = service;
            updateService = new ToolboxUpdateService();
            actionToolTip = new ToolTip
            {
                AutomaticDelay = 250,
                AutoPopDelay = 7000,
                InitialDelay = 250,
                ReshowDelay = 80,
                ShowAlways = true,
            };
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            DoubleBuffered = true;
            Text = "iiQWorks.Sim 插件工具箱";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1500, 960);
            MinimumSize = new Size(1160, 680);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(0);
            BackColor = WindowColor;
            ForeColor = TextColor;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            Icon = LoadApplicationIcon();
            Load += delegate { FitInitialSizeToWorkingArea(); };

            var topArea = new Panel
            {
                Dock = DockStyle.Top,
                Height = 102,
                BackColor = WindowColor,
            };
            Controls.Add(topArea);

            var header = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 68,
                BackColor = Color.FromArgb(20, 27, 35),
                Padding = new Padding(26, 14, 26, 12),
            };
            topArea.Controls.Add(header);

            var titleBar = CreateWindowTitleBar();
            topArea.Controls.Add(titleBar);

            var title = NewLabel(
                "iiQWorks.Sim 工具箱",
                15F,
                FontStyle.Bold,
                TextColor);
            title.Location = new Point(26, 13);
            title.AutoSize = true;
            header.Controls.Add(title);

            subtitleLabel = NewLabel(
                string.Empty,
                9F,
                FontStyle.Regular,
                MutedColor);
            subtitleLabel.Location = new Point(28, 48);
            subtitleLabel.AutoSize = true;
            subtitleLabel.Visible = false;
            header.Controls.Add(subtitleLabel);

            var simVersionLabel = NewLabel(
                "Sim",
                8.2F,
                FontStyle.Bold,
                MutedColor);
            simVersionLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            simVersionLabel.Location = new Point(467, 18);
            simVersionLabel.AutoSize = true;
            header.Controls.Add(simVersionLabel);

            simVersionComboBox = new DarkComboBox(
                Color.FromArgb(17, 22, 29),
                AccentSelectionColor,
                TextColor,
                MutedColor)
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(535, 14),
                Size = new Size(230, 28),
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
            };
            foreach (var version in service.Paths.AvailableSimVersions)
            {
                simVersionComboBox.Items.Add(version);
            }
            simVersionComboBox.SelectedItem =
                service.Paths.AvailableSimVersions.FirstOrDefault(item =>
                    string.Equals(
                        item.Version,
                        service.Paths.SimVersion,
                        StringComparison.OrdinalIgnoreCase));
            if (simVersionComboBox.SelectedIndex < 0 &&
                simVersionComboBox.Items.Count > 0)
            {
                simVersionComboBox.SelectedIndex = 0;
            }
            simVersionComboBox.SelectionChangeCommitted +=
                delegate { SwitchSimVersion(); };
            header.Controls.Add(simVersionComboBox);

            activeProfileLabel = CreateBadge("当前配置：读取中", AccentColor);
            activeProfileLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            activeProfileLabel.Location = new Point(700, 14);
            activeProfileLabel.Size = new Size(304, 25);
            header.Controls.Add(activeProfileLabel);

            runtimeStatusLabel = CreateBadge("正在检查进程", MutedColor);
            runtimeStatusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            runtimeStatusLabel.Location = new Point(700, 43);
            runtimeStatusLabel.Size = new Size(304, 25);
            header.Controls.Add(runtimeStatusLabel);

            var refreshButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                refreshButton,
                ToolboxIconKind.Refresh,
                "刷新状态");
            refreshButton.Size = new Size(38, 36);
            refreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refreshButton.Location = new Point(1042, 16);
            refreshButton.Click += delegate { RefreshStatus("状态已刷新。"); };
            actionToolTip.SetToolTip(refreshButton, "刷新状态");
            header.Controls.Add(refreshButton);

            updateButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                updateButton,
                ToolboxIconKind.Download,
                "检查更新");
            updateButton.Size = new Size(38, 36);
            updateButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            updateButton.Location = new Point(1088, 16);
            updateButton.Click += async delegate
            {
                await CheckForUpdatesAsync(false);
            };
            actionToolTip.SetToolTip(updateButton, "检查更新");
            header.Controls.Add(updateButton);

            var logButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                logButton,
                ToolboxIconKind.Log,
                "日志");
            logButton.Size = new Size(38, 36);
            logButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            logButton.Location = new Point(1134, 16);
            logButton.Click += delegate { OpenAuditLogFolder(); };
            actionToolTip.SetToolTip(logButton, "日志");
            header.Controls.Add(logButton);

            var helpButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                helpButton,
                ToolboxIconKind.Help,
                "帮助");
            helpButton.Size = new Size(38, 36);
            helpButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            helpButton.Location = new Point(1180, 16);
            helpButton.Click += delegate { ShowToolboxHelp(); };
            actionToolTip.SetToolTip(helpButton, "帮助");
            header.Controls.Add(helpButton);
            Action layoutHeaderActions = delegate
            {
                var compactHeader = header.ClientSize.Width < 1350;
                activeProfileLabel.Width = compactHeader ? 256 : 304;
                runtimeStatusLabel.Width = activeProfileLabel.Width;
                simVersionComboBox.Width = compactHeader ? 160 : 230;
                var right = header.ClientSize.Width - 26;
                helpButton.Left = right - helpButton.Width;
                logButton.Left = helpButton.Left - logButton.Width - 8;
                updateButton.Left = logButton.Left - updateButton.Width - 8;
                refreshButton.Left =
                    updateButton.Left - refreshButton.Width - 8;
                var badgeRight = refreshButton.Left - 16;
                activeProfileLabel.Left =
                    badgeRight - activeProfileLabel.Width;
                runtimeStatusLabel.Left = activeProfileLabel.Left;
                var comboRight = activeProfileLabel.Left - 16;
                simVersionComboBox.Left =
                    comboRight - simVersionComboBox.Width;
                simVersionLabel.Left =
                    simVersionComboBox.Left - simVersionLabel.Width - 10;
                headerLayoutStableForProbe =
                    title.Right + 28 <= simVersionLabel.Left &&
                    simVersionLabel.Right + 10 <= simVersionComboBox.Left &&
                    simVersionComboBox.Right + 16 <= activeProfileLabel.Left &&
                    activeProfileLabel.Right + 16 <= refreshButton.Left;
            };
            header.Resize += delegate { layoutHeaderActions(); };
            layoutHeaderActions();

            RegisterWindowDragSurface(header);
            RegisterWindowDragSurface(title);
            RegisterWindowDragSurface(subtitleLabel);
            RegisterWindowDragSurface(simVersionLabel);
            RegisterWindowDragSurface(activeProfileLabel);
            RegisterWindowDragSurface(runtimeStatusLabel);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                BackColor = Color.FromArgb(20, 27, 35),
                Padding = new Padding(24, 8, 24, 8),
            };
            Controls.Add(footer);

            var footerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            footerLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            footerLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 184F));
            footerLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            footer.Controls.Add(footerLayout);

            stopVisualComponentsButton = CreateButton(
                "结束 VC 后台进程",
                false);
            stopVisualComponentsButton.Dock = DockStyle.Fill;
            stopVisualComponentsButton.Margin = new Padding(8, 0, 0, 0);
            stopVisualComponentsButton.Visible = false;
            stopVisualComponentsButton.Enabled = false;
            stopVisualComponentsButton.Click += async delegate
            {
                await StopVisualComponentsEngineAsync();
            };
            footerLayout.Controls.Add(stopVisualComponentsButton, 1, 0);

            operationStatusLabel = NewLabel(
                "就绪",
                9F,
                FontStyle.Regular,
                MutedColor);
            operationStatusLabel.Dock = DockStyle.Fill;
            operationStatusLabel.AutoEllipsis = true;
            operationStatusLabel.UseMnemonic = false;
            operationStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
            footerLayout.Controls.Add(operationStatusLabel, 0, 0);

            var content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = WindowColor,
                Padding = new Padding(20, 16, 20, 18),
                ColumnCount = 2,
                RowCount = 1,
            };
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 244F));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            Controls.Add(content);
            content.BringToFront();

            var left = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0, 0, 18, 0),
                Visible = false,
            };
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 56F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 44F));
            content.Controls.Add(left, 0, 0);

            navigationRail = new ToolboxNavigationRail();
            navigationRail.RouteRequested += NavigationRailRouteRequested;
            content.Controls.Add(navigationRail, 0, 0);
            navigationRail.BringToFront();

            var activationCard = CreateCard();
            activationCard.Margin = new Padding(0, 0, 0, 14);
            left.Controls.Add(activationCard, 0, 0);
            AddCardHeader(
                activationCard,
                "激活 iiQWorks 许可证",
                "产品密钥不会保存到文件或操作日志。");

            keyTextBox = new TextBox
            {
                Location = new Point(22, 126),
                Width = 276,
                Height = 34,
                UseSystemPasswordChar = true,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 11F),
            };
            activationCard.Controls.Add(keyTextBox);

            activateButton = CreateButton("检查并激活", true);
            activateButton.Location = new Point(22, 174);
            activateButton.Size = new Size(276, 40);
            activateButton.Click += async delegate { await ActivateLicenseAsync(); };
            activationCard.Controls.Add(activateButton);

            var activationHint = NewLabel(
                "激活前会检查许可证服务器和仿真进程。",
                8.2F,
                FontStyle.Regular,
                MutedColor);
            activationHint.Location = new Point(22, 225);
            activationHint.AutoSize = true;
            activationCard.Controls.Add(activationHint);

            var modeCard = CreateCard();
            modeCard.Margin = new Padding(0);
            left.Controls.Add(modeCard, 0, 1);
            AddCardHeader(
                modeCard,
                "许可证运行模式",
                "安全替代原“产品密钥模式”命令脚本。");

            licenseModeLabel = NewLabel(
                "当前模式：读取中",
                10F,
                FontStyle.Bold,
                TextColor);
            licenseModeLabel.Location = new Point(22, 121);
            licenseModeLabel.AutoSize = true;
            modeCard.Controls.Add(licenseModeLabel);

            productKeyModeButton = CreateButton("切换到产品密钥模式", false);
            productKeyModeButton.Location = new Point(22, 158);
            productKeyModeButton.Size = new Size(276, 40);
            productKeyModeButton.Click += delegate { SetProductKeyMode(); };
            modeCard.Controls.Add(productKeyModeButton);

            rightTabs = new DarkTabControl(
                WindowColor,
                Color.FromArgb(18, 24, 31),
                Color.FromArgb(31, 42, 54),
                TextColor,
                MutedColor,
                OutlineColor)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                ItemSize = new Size(132, 40),
                SizeMode = TabSizeMode.Fixed,
                Padding = new Point(16, 6),
                HeadersVisible = false,
            };
            content.Controls.Add(rightTabs, 1, 0);

            profileTab = new TabPage("配置管理")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            profileSwitchTab = new TabPage("配置切换")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            repositoryTab = new TabPage("软件包仓库")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            onlineRepositoryTab = new TabPage("在线下载")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            licenseTab = new TabPage("许可证管理")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            deviceManagerTab = new TabPage("设备诊断")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            pathTab = new TabPage("路径设置")
            {
                BackColor = WindowColor,
                Padding = new Padding(0, 10, 0, 0),
            };
            rightTabs.TabPages.Add(profileSwitchTab);
            rightTabs.TabPages.Add(profileTab);
            rightTabs.TabPages.Add(onlineRepositoryTab);
            rightTabs.TabPages.Add(licenseTab);
            rightTabs.TabPages.Add(deviceManagerTab);
            rightTabs.TabPages.Add(pathTab);

            profileSwitchCard = CreateCard();
            profileSwitchCard.Margin = new Padding(0);
            profileSwitchTab.Controls.Add(profileSwitchCard);
            AddCardHeader(
                profileSwitchCard,
                "配置快速切换",
                string.Empty);

            profileGrid = new DataGridView
            {
                Location = new Point(22, 72),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Width = 640,
                Height = 270,
                BackgroundColor = Color.FromArgb(14, 19, 25),
                BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                MultiSelect = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EnableHeadersVisualStyles = false,
                GridColor = BorderColor,
                ColumnHeadersHeight = 34,
                ColumnHeadersHeightSizeMode =
                    DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Regular),
            };
            profileGrid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(31, 41, 52),
                ForeColor = MutedColor,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                SelectionBackColor = Color.FromArgb(31, 41, 52),
                Alignment = DataGridViewContentAlignment.MiddleLeft,
            };
            profileGrid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(20, 27, 35),
                ForeColor = TextColor,
                SelectionBackColor = AccentSelectionColor,
                SelectionForeColor = Color.White,
                Padding = new Padding(6, 0, 6, 0),
            };
            profileGrid.RowTemplate.Height = 42;
            profileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Profile",
                HeaderText = "配置名称",
                DataPropertyName = "Profile",
                Width = 220,
            });
            profileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "SimVersion",
                HeaderText = "Sim 版本",
                Width = 185,
            });
            profileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "State",
                HeaderText = "状态",
                DataPropertyName = "State",
                Width = 84,
            });
            profileGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Packages",
                HeaderText = "软件包",
                DataPropertyName = "Packages",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            });
            profileGrid.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "ProfileLocation",
                HeaderText = string.Empty,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                UseColumnTextForButtonValue = false,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ToolTipText = "打开配置文件所在目录",
            });
            profileGrid.Columns["ProfileLocation"].HeaderCell.Style.Alignment =
                DataGridViewContentAlignment.MiddleCenter;
            profileGrid.Columns["ProfileLocation"].HeaderCell.ToolTipText =
                "打开配置文件所在目录";
            profileGrid.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "Action",
                HeaderText = string.Empty,
                Width = 46,
                FlatStyle = FlatStyle.Flat,
                UseColumnTextForButtonValue = false,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ToolTipText = "设为当前配置",
            });
            profileGrid.Columns["Action"].HeaderCell.ToolTipText =
                "设为当前配置";
            profileGrid.SelectionChanged += delegate
            {
                ShowSelectedPackages();
                UpdateProfileManagementButtons();
            };
            profileGrid.CellContentClick += ProfileGridCellContentClick;
            profileGrid.CellPainting += PaintProfileActionCell;
            profileGrid.CellMouseEnter += ProfileGridCellMouseEnter;
            profileGrid.CellMouseLeave += ProfileGridCellMouseLeave;
            profileGrid.MouseLeave += delegate
            {
                SetProfileLocationHoverRow(-1);
            };
            profileSwitchCard.Controls.Add(profileGrid);

            var packageTitle = NewLabel(
                "配置内的软件包",
                9F,
                FontStyle.Bold,
                MutedColor);
            packageTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            packageTitle.Location = new Point(22, 399);
            packageTitle.AutoSize = true;
            profileSwitchCard.Controls.Add(packageTitle);

            packageList = new ListBox
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(22, 426),
                Width = 640,
                Height = 86,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                Font = new Font("Consolas", 9F),
            };
            packageList.SelectedIndexChanged +=
                delegate { UpdatePackageButtons(); };
            profileSwitchCard.Controls.Add(packageList);

            restoreProfileButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                restoreProfileButton,
                ToolboxIconKind.Refresh,
                "恢复上一次配置");
            restoreProfileButton.Location = new Point(502, 18);
            restoreProfileButton.Size = new Size(38, 38);
            restoreProfileButton.Click += delegate { RestoreLastProfile(); };
            actionToolTip.SetToolTip(
                restoreProfileButton,
                "恢复上一次配置");
            profileSwitchCard.Controls.Add(restoreProfileButton);

            createProfileButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                createProfileButton,
                ToolboxIconKind.Add,
                "新建配置");
            createProfileButton.Size = new Size(38, 38);
            createProfileButton.Click += delegate { CreateProfile(); };
            actionToolTip.SetToolTip(createProfileButton, "新建配置");
            profileSwitchCard.Controls.Add(createProfileButton);

            cloneProfileButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                cloneProfileButton,
                ToolboxIconKind.Copy,
                "复制配置");
            cloneProfileButton.Size = new Size(38, 38);
            cloneProfileButton.Click += delegate { CloneSelectedProfile(); };
            actionToolTip.SetToolTip(cloneProfileButton, "复制配置");
            profileSwitchCard.Controls.Add(cloneProfileButton);

            renameProfileButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                renameProfileButton,
                ToolboxIconKind.Edit,
                "重命名配置");
            renameProfileButton.Size = new Size(38, 38);
            renameProfileButton.Click += delegate { RenameSelectedProfile(); };
            actionToolTip.SetToolTip(renameProfileButton, "重命名配置");
            profileSwitchCard.Controls.Add(renameProfileButton);

            deleteProfileButton = CreateButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                deleteProfileButton,
                ToolboxIconKind.Trash,
                "删除配置");
            deleteProfileButton.Size = new Size(38, 38);
            deleteProfileButton.Click += delegate { DeleteSelectedProfile(); };
            actionToolTip.SetToolTip(deleteProfileButton, "删除配置");
            profileSwitchCard.Controls.Add(deleteProfileButton);

            installPackageButton = CreateButton("安装 .kop 到所选配置", true);
            installPackageButton.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            installPackageButton.Location = new Point(22, 523);
            installPackageButton.Size = new Size(220, 40);
            installPackageButton.Click +=
                async delegate { await InstallPackageAsync(); };
            profileSwitchCard.Controls.Add(installPackageButton);
            installPackageButton.Visible = false;

            removePackageButton = CreateButton("从当前配置移除", false);
            removePackageButton.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            removePackageButton.Location = new Point(254, 523);
            removePackageButton.Size = new Size(190, 40);
            removePackageButton.Click +=
                async delegate { await RemovePackageAsync(); };
            profileSwitchCard.Controls.Add(removePackageButton);
            removePackageButton.Visible = false;

            editProfileContentsButton = CreateButton(string.Empty, true);
            ToolboxTheme.ApplyCompactIconButton(
                editProfileContentsButton,
                ToolboxIconKind.Edit,
                "编辑配置内容",
                true);
            editProfileContentsButton.Anchor =
                AnchorStyles.Top | AnchorStyles.Left;
            editProfileContentsButton.Size = new Size(40, 40);
            editProfileContentsButton.Click += delegate
            {
                NavigateToRoute(
                    AppRoute.Configuration,
                    RepositorySource.Local);
            };
            actionToolTip.SetToolTip(
                editProfileContentsButton,
                "编辑配置内容");
            profileSwitchCard.Controls.Add(editProfileContentsButton);

            var switchHint = NewLabel(
                string.Empty,
                8.2F,
                FontStyle.Regular,
                MutedColor);
            switchHint.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            switchHint.Location = new Point(22, 576);
            switchHint.AutoSize = true;
            switchHint.Visible = false;
            profileSwitchCard.Controls.Add(switchHint);

            EventHandler layoutKopCard = delegate
            {
                var cardWidth = Math.Max(
                    680,
                    profileSwitchCard.ClientSize.Width);
                var cardHeight = Math.Max(
                    590,
                    profileSwitchCard.ClientSize.Height);
                var right = cardWidth - 22;
                restoreProfileButton.Size = new Size(38, 38);
                restoreProfileButton.Location = new Point(
                    right - restoreProfileButton.Width,
                    18);
                right = restoreProfileButton.Left - 8;
                deleteProfileButton.Location = new Point(
                    right - deleteProfileButton.Width,
                    18);
                right = deleteProfileButton.Left - 8;
                renameProfileButton.Location = new Point(
                    right - renameProfileButton.Width,
                    18);
                right = renameProfileButton.Left - 8;
                cloneProfileButton.Location = new Point(
                    right - cloneProfileButton.Width,
                    18);
                right = cloneProfileButton.Left - 8;
                createProfileButton.Location = new Point(
                    right - createProfileButton.Width,
                    18);
                profileGrid.Size = new Size(
                    cardWidth - 44,
                    Math.Max(205, cardHeight - 350));
                packageTitle.Location = new Point(
                    22,
                    profileGrid.Bottom + 14);
                packageList.Location = new Point(
                    22,
                    packageTitle.Bottom + 9);
                packageList.Size = new Size(cardWidth - 44, 76);
                editProfileContentsButton.Location = new Point(
                    22,
                    packageList.Bottom + 11);
                switchHint.Location = new Point(
                    22,
                    editProfileContentsButton.Bottom + 11);
            };
            profileSwitchCard.Resize += layoutKopCard;
            layoutKopCard(profileSwitchCard, EventArgs.Empty);

            configurationWorkbenchPanel = new ConfigurationWorkbenchPanel(
                service,
                delegate { RequestStatusRefresh(null, true); },
                SetOperationStatus,
                SelectLegacyProfileRow,
                CreateProfile,
                CloneProfileFromWorkbench,
                RenameProfileFromWorkbench,
                DeleteProfileFromWorkbench,
                SwitchProfileFromWorkbench,
                delegate { ShowOnlineRepositoryPage(false); },
                QueueWorkbenchOnlineDownloads,
                SetConfigurationWorkbenchBusy);
            profileTab.Controls.Add(configurationWorkbenchPanel);
            configurationWorkbenchPanel.BringToFront();

            repositoryPanel = new RepositoryPanel(
                service,
                delegate { RefreshStatus(null); },
                SetOperationStatus,
                SwitchSimVersion,
                true);
            repositoryTab.Controls.Add(repositoryPanel);
            onlineRepositoryPanel = new OnlineRepositoryPanel(
                service,
                SetOperationStatus,
                ReturnToConfigurationOnline);
            onlineRepositoryTab.Controls.Add(onlineRepositoryPanel);
            licensePanel = new LicensePanel(service, SetOperationStatus);
            licenseTab.Controls.Add(licensePanel);
            deviceManagerPanel = new DeviceManagerPanel(SetOperationStatus);
            deviceManagerTab.Controls.Add(deviceManagerPanel);
            pathSettingsPanel = new PathSettingsPanel(
                service.Paths,
                SetOperationStatus);
            pathTab.Controls.Add(pathSettingsPanel);

            rightTabs.Selecting += RightTabsSelecting;
            rightTabs.SelectedIndexChanged += async delegate
            {
                if (object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        repositoryTab) &&
                    !repositoryLoaded)
                {
                    RequestStatusRefresh(null, true);
                }
                if (object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        onlineRepositoryTab) &&
                    !onlineRepositoryLoaded)
                {
                    onlineRepositoryLoaded = true;
                    await onlineRepositoryPanel.RefreshAsync();
                }
                if (IsDisposed || Disposing || rightTabs.IsDisposed)
                {
                    return;
                }
                SynchronizeNavigationRoute();
            };
            workspaceContext = WorkspaceContext.Create(
                service.Paths,
                new ToolboxStatus());
            navigationRail.UpdateContext(workspaceContext);
            SynchronizeNavigationRoute();
            EnableDoubleBuffering(this);
            Shown += async delegate
            {
                formShown = true;
                if (pendingLicenseSection >= 0)
                {
                    QueueLicenseWorkspaceNotice();
                }
                ToolboxAuditLog.Write(
                    "application",
                    "start",
                    true,
                    "工具箱已启动。");
                if (!initialStatusLoaded)
                {
                    RequestStatusRefresh(null, false);
                }
                if (!previewCaptureMode)
                {
                    await Task.Delay(800);
                    await CheckForUpdatesAsync(true);
                }
            };
        }

        private void FitInitialSizeToWorkingArea()
        {
            if (previewCaptureMode)
            {
                return;
            }

            var workingArea = Screen.FromControl(this).WorkingArea;
            var maximumClientWidth = Math.Max(
                900,
                workingArea.Width - 48);
            var maximumClientHeight = Math.Max(
                600,
                workingArea.Height - 48);
            if (MinimumSize.Width > maximumClientWidth ||
                MinimumSize.Height > maximumClientHeight)
            {
                MinimumSize = new Size(
                    Math.Min(MinimumSize.Width, maximumClientWidth),
                    Math.Min(MinimumSize.Height, maximumClientHeight));
            }

            ClientSize = new Size(
                Math.Min(ClientSize.Width, maximumClientWidth),
                Math.Min(ClientSize.Height, maximumClientHeight));
            Location = new Point(
                workingArea.Left +
                    Math.Max(0, (workingArea.Width - Width) / 2),
                workingArea.Top +
                    Math.Max(0, (workingArea.Height - Height) / 2));
        }

        private async Task CheckForUpdatesAsync(bool silent)
        {
            if (updateCheckRunning || previewCaptureMode)
            {
                return;
            }

            updateCheckRunning = true;
            updateButton.Enabled = false;
            updateButton.Text = string.Empty;
            actionToolTip.SetToolTip(updateButton, "正在检查更新");
            try
            {
                var check = await updateService.CheckAsync(
                    CancellationToken.None);
                ToolboxAuditLog.Write(
                    "update",
                    "check",
                    check.Success,
                    check.Message);

                if (!check.Success)
                {
                    if (!silent)
                    {
                        SetOperationStatus(check.Message, false);
                        ToolboxMessageDialog.ShowInformation(
                            this,
                            "检查更新",
                            check.Message);
                    }
                    return;
                }

                if (!check.UpdateAvailable)
                {
                    if (!silent)
                    {
                        SetOperationStatus(check.Message, true);
                        ToolboxMessageDialog.ShowInformation(
                            this,
                            "检查更新",
                            check.Message);
                    }
                    return;
                }

                updateButton.Text = string.Empty;
                actionToolTip.SetToolTip(
                    updateButton,
                    "发现新版本 " + check.LatestVersion);
                var notes = check.Manifest.Notes == null
                    ? string.Empty
                    : string.Join(
                        Environment.NewLine,
                        check.Manifest.Notes
                            .Where(item =>
                                !string.IsNullOrWhiteSpace(item))
                            .Select(item => "• " + item));
                var prompt =
                    "发现 iiQWorks.Sim 插件工具箱 " +
                    check.LatestVersion + "。" +
                    Environment.NewLine +
                    "当前版本：" + check.CurrentVersion +
                    (string.IsNullOrWhiteSpace(notes)
                        ? string.Empty
                        : Environment.NewLine +
                            Environment.NewLine +
                            notes) +
                    Environment.NewLine +
                    Environment.NewLine +
                    "是否下载、校验并安装？安装完成后工具箱会自动重启。";
                if (!ToolboxMessageDialog.Confirm(
                    this,
                    "发现新版本",
                    prompt,
                    "下载并安装",
                    "暂不更新"))
                {
                    SetOperationStatus(
                        "发现新版本 " + check.LatestVersion +
                        "，本次暂不更新。",
                        false);
                    return;
                }

                var progress = new Progress<int>(value =>
                {
                    updateButton.Text = string.Empty;
                    actionToolTip.SetToolTip(
                        updateButton,
                        "下载 " + value + "%");
                    operationStatusLabel.Text =
                        "正在下载并校验版本 " +
                        check.LatestVersion + "：" + value + "%";
                    operationStatusLabel.ForeColor = MutedColor;
                });
                var download = await updateService.DownloadAsync(
                    check.Manifest,
                    progress,
                    CancellationToken.None);
                ToolboxAuditLog.Write(
                    "update",
                    "download",
                    download.Success,
                    download.Message);
                if (!download.Success)
                {
                    SetOperationStatus(download.Message, false);
                    ToolboxMessageDialog.ShowInformation(
                        this,
                        "更新失败",
                        download.Message);
                    return;
                }

                string launchMessage;
                if (!updateService.LaunchInstaller(
                    download,
                    out launchMessage))
                {
                    SetOperationStatus(launchMessage, false);
                    ToolboxMessageDialog.ShowInformation(
                        this,
                        "更新失败",
                        launchMessage);
                    return;
                }

                ToolboxAuditLog.Write(
                    "update",
                    "install-launched",
                    true,
                    launchMessage);
                SetOperationStatus(launchMessage, true);
                Application.Exit();
            }
            catch (Exception ex)
            {
                var message = "更新操作失败：" + ex.Message;
                ToolboxAuditLog.Write(
                    "update",
                    "unexpected-error",
                    false,
                    message);
                if (!silent)
                {
                    SetOperationStatus(message, false);
                    ToolboxMessageDialog.ShowInformation(
                        this,
                        "更新失败",
                        message);
                }
            }
            finally
            {
                updateCheckRunning = false;
                if (!IsDisposed)
                {
                    updateButton.Enabled = true;
                    updateButton.Text = string.Empty;
                    actionToolTip.SetToolTip(updateButton, "检查更新");
                }
            }
        }

        private void OpenAuditLogFolder()
        {
            try
            {
                Directory.CreateDirectory(ToolboxAuditLog.LogDirectory);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + ToolboxAuditLog.LogDirectory + "\"",
                    UseShellExecute = true,
                });
                ToolboxAuditLog.Write(
                    "application",
                    "open-log-folder",
                    true,
                    "用户打开审计日志目录。");
            }
            catch (Exception ex)
            {
                SetOperationStatus(
                    "无法打开日志目录：" + ex.Message,
                    false);
            }
        }

        private void ShowToolboxHelp()
        {
            using (var dialog = new AboutDialog())
            {
                dialog.ShowDialog(this);
            }
        }

        private static void EnableDoubleBuffering(Control control)
        {
            var property = typeof(Control).GetProperty(
                "DoubleBuffered",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (property != null)
            {
                try
                {
                    property.SetValue(control, true, null);
                }
                catch (TargetInvocationException)
                {
                }
            }

            foreach (Control child in control.Controls)
            {
                EnableDoubleBuffering(child);
            }
        }

        private Panel CreateWindowTitleBar()
        {
            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                BackColor = Color.FromArgb(12, 16, 22),
            };

            var iconBox = new PictureBox
            {
                Location = new Point(8, 6),
                Size = new Size(22, 22),
                BackColor = Color.Transparent,
                Image = Icon.ToBitmap(),
                SizeMode = PictureBoxSizeMode.CenterImage,
            };
            titleBar.Controls.Add(iconBox);

            var titleLabel = NewLabel(
                Text,
                9F,
                FontStyle.Regular,
                TextColor);
            titleLabel.Location = new Point(36, 7);
            titleLabel.AutoSize = true;
            titleBar.Controls.Add(titleLabel);

            var windowButtons = new Panel
            {
                Dock = DockStyle.Right,
                Width = 138,
                BackColor = Color.Transparent,
            };
            titleBar.Controls.Add(windowButtons);

            var neutralHoverColor = Color.FromArgb(34, 39, 46);
            var neutralPressedColor = Color.FromArgb(45, 51, 59);
            var minimizeButton = CreateWindowButton(
                WindowButtonGlyph.Minimize,
                neutralHoverColor,
                neutralPressedColor);
            minimizeButton.Location = new Point(0, 0);
            minimizeButton.Click += delegate
            {
                WindowState = FormWindowState.Minimized;
            };
            windowButtons.Controls.Add(minimizeButton);

            var maximizeButton = CreateWindowButton(
                WindowButtonGlyph.Maximize,
                neutralHoverColor,
                neutralPressedColor);
            maximizeButton.Location = new Point(46, 0);
            maximizeButton.Click += delegate { ToggleMaximizeRestore(); };
            windowButtons.Controls.Add(maximizeButton);

            var closeButton = CreateWindowButton(
                WindowButtonGlyph.Close,
                Color.FromArgb(181, 47, 35),
                Color.FromArgb(145, 37, 29));
            closeButton.Location = new Point(92, 0);
            closeButton.Click += delegate { Close(); };
            windowButtons.Controls.Add(closeButton);

            EventHandler updateMaximizeGlyph = delegate
            {
                maximizeButton.Tag =
                    WindowState == FormWindowState.Maximized
                        ? WindowButtonGlyph.Restore
                        : WindowButtonGlyph.Maximize;
                maximizeButton.Invalidate();
            };
            Resize += updateMaximizeGlyph;
            updateMaximizeGlyph(this, EventArgs.Empty);

            RegisterWindowDragSurface(titleBar);
            RegisterWindowDragSurface(titleLabel);
            RegisterWindowDragSurface(iconBox);

            return titleBar;
        }

        private void RegisterWindowDragSurface(Control control)
        {
            if (control == null)
            {
                return;
            }

            control.MouseDown += BeginWindowDrag;
            control.MouseDoubleClick += WindowDragSurfaceMouseDoubleClick;
            windowDragSurfaceCount++;
        }

        private void WindowDragSurfaceMouseDoubleClick(
            object sender,
            MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ToggleMaximizeRestore();
            }
        }

        private static Button CreateWindowButton(
            WindowButtonGlyph glyph,
            Color hoverColor,
            Color pressedColor)
        {
            var button = new Button
            {
                Text = string.Empty,
                Size = new Size(46, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(12, 16, 22),
                ForeColor = TextColor,
                TabStop = false,
                Cursor = Cursors.Default,
                Tag = glyph,
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = hoverColor;
            button.FlatAppearance.MouseDownBackColor = pressedColor;
            button.Paint += DrawWindowButtonGlyph;
            return button;
        }

        private static void DrawWindowButtonGlyph(
            object sender,
            PaintEventArgs e)
        {
            var button = sender as Button;
            if (button == null || !(button.Tag is WindowButtonGlyph))
            {
                return;
            }

            var glyph = (WindowButtonGlyph)button.Tag;
            var scale = Math.Max(1F, button.DeviceDpi / 96F);
            var centerX = button.ClientSize.Width / 2F;
            var centerY = button.ClientSize.Height / 2F;
            var span = 10F * scale;
            var halfSpan = span / 2F;
            var penWidth = 1.25F * scale;
            using (var pen = new Pen(TextColor, penWidth))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

                if (glyph == WindowButtonGlyph.Minimize)
                {
                    e.Graphics.DrawLine(
                        pen,
                        centerX - halfSpan,
                        centerY + (2F * scale),
                        centerX + halfSpan,
                        centerY + (2F * scale));
                    return;
                }

                if (glyph == WindowButtonGlyph.Maximize)
                {
                    e.Graphics.DrawRectangle(
                        pen,
                        centerX - halfSpan,
                        centerY - halfSpan,
                        span,
                        span);
                    return;
                }

                if (glyph == WindowButtonGlyph.Restore)
                {
                    var restoreSize = 8F * scale;
                    var offset = 2F * scale;
                    e.Graphics.DrawRectangle(
                        pen,
                        centerX - (restoreSize / 2F) + offset,
                        centerY - (restoreSize / 2F) - offset,
                        restoreSize,
                        restoreSize);
                    using (var fillBrush = new SolidBrush(button.BackColor))
                    {
                        e.Graphics.FillRectangle(
                            fillBrush,
                            centerX - (restoreSize / 2F) - 1F,
                            centerY - (restoreSize / 2F) + 1F,
                            restoreSize,
                            restoreSize);
                    }
                    e.Graphics.DrawRectangle(
                        pen,
                        centerX - (restoreSize / 2F) - offset,
                        centerY - (restoreSize / 2F) + offset,
                        restoreSize,
                        restoreSize);
                    return;
                }

                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                e.Graphics.DrawLine(
                    pen,
                    centerX - halfSpan,
                    centerY - halfSpan,
                    centerX + halfSpan,
                    centerY + halfSpan);
                e.Graphics.DrawLine(
                    pen,
                    centerX + halfSpan,
                    centerY - halfSpan,
                    centerX - halfSpan,
                    centerY + halfSpan);
            }
        }

        private void BeginWindowDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var source = sender as Control;
            var cursorPosition = source == null
                ? Cursor.Position
                : source.PointToScreen(e.Location);
            if (WindowState == FormWindowState.Maximized)
            {
                var maximizedClientPoint = PointToClient(cursorPosition);
                var horizontalRatio = ClientSize.Width <= 0
                    ? 0.5D
                    : Math.Max(
                        0D,
                        Math.Min(
                            1D,
                            maximizedClientPoint.X /
                                (double)ClientSize.Width));
                WindowState = FormWindowState.Normal;
                var workingArea = Screen.FromPoint(cursorPosition).WorkingArea;
                var restoredLeft = cursorPosition.X -
                    (int)Math.Round(Width * horizontalRatio);
                var restoredTop = Math.Max(
                    workingArea.Top,
                    cursorPosition.Y -
                        Math.Max(16, (int)Math.Round(17F * DeviceDpi / 96F)));
                Location = new Point(restoredLeft, restoredTop);
            }

            ReleaseCapture();
            SendMessage(
                Handle,
                WindowNonClientLeftButtonDown,
                new IntPtr(CaptionArea),
                IntPtr.Zero);
        }

        private void ToggleMaximizeRestore()
        {
            if (WindowState == FormWindowState.Maximized)
            {
                WindowState = FormWindowState.Normal;
                return;
            }

            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = FormWindowState.Maximized;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WindowNonClientLeftButtonDown &&
                WindowState == FormWindowState.Normal)
            {
                var hit = unchecked((int)message.WParam.ToInt64());
                if (IsWindowResizeHit(hit))
                {
                    BeginManualWindowResize(hit);
                    message.Result = IntPtr.Zero;
                    return;
                }
            }

            if (IsManualWindowResizeActive)
            {
                if (message.Msg == WindowMouseMove ||
                    message.Msg == WindowNonClientMouseMove)
                {
                    ContinueManualWindowResize(Cursor.Position);
                    message.Result = IntPtr.Zero;
                    return;
                }

                if (message.Msg == WindowLeftButtonUp ||
                    message.Msg == WindowNonClientLeftButtonUp ||
                    message.Msg == WindowCancelMode)
                {
                    EndManualWindowResize(true);
                    message.Result = IntPtr.Zero;
                    return;
                }

                if (message.Msg == WindowCaptureChanged)
                {
                    EndManualWindowResize(false);
                }
            }

            if (message.Msg == WindowNonClientHitTest &&
                WindowState == FormWindowState.Normal)
            {
                base.WndProc(ref message);
                if (message.Result == new IntPtr(ClientArea))
                {
                    var packed = message.LParam.ToInt64();
                    var screenPoint = new Point(
                        unchecked((short)(packed & 0xFFFF)),
                        unchecked((short)((packed >> 16) & 0xFFFF)));
                    var clientPoint = PointToClient(screenPoint);
                    var grip = Math.Max(
                        8,
                        (int)Math.Ceiling(
                            WindowResizeGripLogicalPixels *
                            DeviceDpi /
                            96F));
                    message.Result = new IntPtr(
                        ResolveWindowChromeHitTest(
                            ClientSize,
                            clientPoint,
                            grip));
                }
                return;
            }

            base.WndProc(ref message);
        }

        private bool IsManualWindowResizeActive
        {
            get { return IsWindowResizeHit(manualResizeHit); }
        }

        private static bool IsWindowResizeHit(int hit)
        {
            return hit == HitLeft ||
                hit == HitRight ||
                hit == HitTop ||
                hit == HitTopLeft ||
                hit == HitTopRight ||
                hit == HitBottom ||
                hit == HitBottomLeft ||
                hit == HitBottomRight;
        }

        private void BeginManualWindowResize(int hit)
        {
            if (!IsWindowResizeHit(hit) ||
                WindowState != FormWindowState.Normal)
            {
                return;
            }

            manualResizeHit = hit;
            manualResizeCursorStart = Cursor.Position;
            manualResizeBoundsStart = Bounds;
            Capture = true;
        }

        private void ContinueManualWindowResize(Point cursorPosition)
        {
            if (!IsManualWindowResizeActive ||
                WindowState != FormWindowState.Normal)
            {
                return;
            }

            var cursorDelta = new Point(
                cursorPosition.X - manualResizeCursorStart.X,
                cursorPosition.Y - manualResizeCursorStart.Y);
            var nextBounds = ResolveManualWindowResizeBounds(
                manualResizeBoundsStart,
                cursorDelta,
                MinimumSize,
                MaximumSize,
                manualResizeHit);
            if (nextBounds != Bounds)
            {
                Bounds = nextBounds;
            }
        }

        private void EndManualWindowResize(bool releaseCapture)
        {
            manualResizeHit = ClientArea;
            manualResizeCursorStart = Point.Empty;
            manualResizeBoundsStart = Rectangle.Empty;
            if (releaseCapture && Capture)
            {
                Capture = false;
            }
        }

        private static Rectangle ResolveManualWindowResizeBounds(
            Rectangle startBounds,
            Point cursorDelta,
            Size minimumSize,
            Size maximumSize,
            int hit)
        {
            if (!IsWindowResizeHit(hit))
            {
                return startBounds;
            }

            var resizeLeft = hit == HitLeft ||
                hit == HitTopLeft ||
                hit == HitBottomLeft;
            var resizeRight = hit == HitRight ||
                hit == HitTopRight ||
                hit == HitBottomRight;
            var resizeTop = hit == HitTop ||
                hit == HitTopLeft ||
                hit == HitTopRight;
            var resizeBottom = hit == HitBottom ||
                hit == HitBottomLeft ||
                hit == HitBottomRight;

            var left = startBounds.Left;
            var top = startBounds.Top;
            var width = startBounds.Width;
            var height = startBounds.Height;
            var minimumWidth = Math.Max(1, minimumSize.Width);
            var minimumHeight = Math.Max(1, minimumSize.Height);
            var maximumWidth = maximumSize.Width > 0
                ? Math.Max(minimumWidth, maximumSize.Width)
                : int.MaxValue;
            var maximumHeight = maximumSize.Height > 0
                ? Math.Max(minimumHeight, maximumSize.Height)
                : int.MaxValue;

            if (resizeLeft)
            {
                width = Math.Max(
                    minimumWidth,
                    Math.Min(
                        maximumWidth,
                        startBounds.Width - cursorDelta.X));
                left = startBounds.Right - width;
            }
            else if (resizeRight)
            {
                width = Math.Max(
                    minimumWidth,
                    Math.Min(
                        maximumWidth,
                        startBounds.Width + cursorDelta.X));
            }

            if (resizeTop)
            {
                height = Math.Max(
                    minimumHeight,
                    Math.Min(
                        maximumHeight,
                        startBounds.Height - cursorDelta.Y));
                top = startBounds.Bottom - height;
            }
            else if (resizeBottom)
            {
                height = Math.Max(
                    minimumHeight,
                    Math.Min(
                        maximumHeight,
                        startBounds.Height + cursorDelta.Y));
            }

            return new Rectangle(left, top, width, height);
        }

        private static int ResolveWindowChromeHitTest(
            Size clientSize,
            Point clientPoint,
            int requestedGrip)
        {
            if (clientSize.Width <= 0 ||
                clientSize.Height <= 0 ||
                clientPoint.X < 0 ||
                clientPoint.Y < 0 ||
                clientPoint.X >= clientSize.Width ||
                clientPoint.Y >= clientSize.Height)
            {
                return ClientArea;
            }

            var grip = Math.Max(
                1,
                Math.Min(
                    requestedGrip,
                    Math.Min(clientSize.Width, clientSize.Height) / 2));
            var left = clientPoint.X < grip;
            var right = clientPoint.X >= clientSize.Width - grip;
            var top = clientPoint.Y < grip;
            var bottom = clientPoint.Y >= clientSize.Height - grip;

            if (left && top)
            {
                return HitTopLeft;
            }
            if (right && top)
            {
                return HitTopRight;
            }
            if (left && bottom)
            {
                return HitBottomLeft;
            }
            if (right && bottom)
            {
                return HitBottomRight;
            }
            if (left)
            {
                return HitLeft;
            }
            if (right)
            {
                return HitRight;
            }
            if (top)
            {
                return HitTop;
            }
            if (bottom)
            {
                return HitBottom;
            }
            return ClientArea;
        }

        private void NavigationRailRouteRequested(
            object sender,
            NavigationRequestEventArgs e)
        {
            if (e == null || e.Route == null)
            {
                return;
            }

            if (object.ReferenceEquals(e.Route, AppRoute.Licensing))
            {
                ShowLicensePage(0);
                return;
            }

            NavigateToRoute(e.Route, e.RepositorySource);
            if (object.ReferenceEquals(e.Route, AppRoute.Diagnostics))
            {
                deviceManagerPanel.ShowSection(0);
            }
        }

        private void NavigateToRoute(
            AppRoute route,
            RepositorySource repositorySource)
        {
            if (route == null)
            {
                return;
            }

            var pageSelected = true;
            if (object.ReferenceEquals(route, AppRoute.Configuration))
            {
                if (object.ReferenceEquals(
                    activeRoute,
                    AppRoute.ConfigurationSwitch))
                {
                    var selectedProfile = GetSelectedProfile();
                    if (selectedProfile != null)
                    {
                        configurationWorkbenchPanel.SelectProfile(
                            selectedProfile.Name);
                    }
                }
                rightTabs.SelectedTab = profileTab;
                if (!repositoryLoaded)
                {
                    RequestStatusRefresh(null, true);
                }
            }
            else if (object.ReferenceEquals(
                route,
                AppRoute.ConfigurationSwitch))
            {
                rightTabs.SelectedTab = profileSwitchTab;
            }
            else if (object.ReferenceEquals(route, AppRoute.Repository))
            {
                rightTabs.SelectedTab = profileTab;
                configurationWorkbenchPanel.ShowRepositorySource(
                    repositorySource == RepositorySource.Online
                        ? ResourceCatalogSource.Online
                        : ResourceCatalogSource.Local);
            }
            else if (object.ReferenceEquals(route, AppRoute.Diagnostics))
            {
                rightTabs.SelectedTab = deviceManagerTab;
            }
            else if (object.ReferenceEquals(route, AppRoute.Settings))
            {
                rightTabs.SelectedTab = pathTab;
            }
            else
            {
                pageSelected = false;
            }

            if (pageSelected)
            {
                SynchronizeNavigationRoute();
            }
        }

        private void SynchronizeNavigationRoute()
        {
            var selectedPage = rightTabs.SelectedTab;
            var route = AppRoute.ConfigurationSwitch;
            var repositorySource = RepositorySource.Local;
            if (object.ReferenceEquals(selectedPage, profileTab))
            {
                route = AppRoute.Configuration;
            }
            else if (object.ReferenceEquals(selectedPage, profileSwitchTab))
            {
                route = AppRoute.ConfigurationSwitch;
            }
            else if (object.ReferenceEquals(selectedPage, onlineRepositoryTab))
            {
                route = AppRoute.Configuration;
            }
            else if (object.ReferenceEquals(selectedPage, licenseTab))
            {
                route = AppRoute.Licensing;
            }
            else if (object.ReferenceEquals(selectedPage, deviceManagerTab))
            {
                route = AppRoute.Diagnostics;
            }
            else if (object.ReferenceEquals(selectedPage, pathTab))
            {
                route = AppRoute.Settings;
            }

            activeRoute = route;
            activeRepositorySource = repositorySource;
            navigationRail.SetActiveRoute(route, repositorySource);
        }

        internal string ActiveRouteId
        {
            get { return activeRoute == null ? null : activeRoute.Id; }
        }

        internal WorkspaceContext CurrentWorkspaceContext
        {
            get { return workspaceContext; }
        }

        internal bool V2ShellConfigured
        {
            get
            {
                return navigationRail != null &&
                    navigationRail.Dock == DockStyle.Fill &&
                    !rightTabs.HeadersVisible;
            }
        }

        internal bool WindowChromeConfiguredForProbe
        {
            get
            {
                var parameters = CreateParams;
                return FormBorderStyle == FormBorderStyle.None &&
                    (parameters.Style & WindowResizeFrameStyle) == 0 &&
                    windowDragSurfaceCount >= 9;
            }
        }

        internal bool HeaderLayoutStableForProbe
        {
            get { return headerLayoutStableForProbe; }
        }

        internal bool NavigationContextLayoutStableForProbe
        {
            get
            {
                return navigationRail != null &&
                    navigationRail.ContextCardLayoutStableForProbe;
            }
        }

        internal bool PathSettingsLayoutStableForProbe
        {
            get
            {
                return pathSettingsPanel != null &&
                    pathSettingsPanel.LayoutStableForProbe;
            }
        }

        internal bool DeviceManagerLayoutStableForProbe
        {
            get
            {
                return deviceManagerPanel != null &&
                    deviceManagerPanel.LayoutStableForProbe;
            }
        }

        internal bool DeviceManagerReportActionsVisibleForProbe
        {
            get
            {
                return deviceManagerPanel != null &&
                    deviceManagerPanel.ReportActionsVisibleForProbe;
            }
        }

        internal bool WindowChromeHitTestsStableForProbe
        {
            get
            {
                var size = new Size(800, 600);
                const int grip = 10;
                return ResolveWindowChromeHitTest(
                        size,
                        new Point(0, 0),
                        grip) == HitTopLeft &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(799, 0),
                        grip) == HitTopRight &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(0, 599),
                        grip) == HitBottomLeft &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(799, 599),
                        grip) == HitBottomRight &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(0, 300),
                        grip) == HitLeft &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(799, 300),
                        grip) == HitRight &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(400, 0),
                        grip) == HitTop &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(400, 599),
                        grip) == HitBottom &&
                    ResolveWindowChromeHitTest(
                        size,
                        new Point(400, 300),
                        grip) == ClientArea;
            }
        }

        internal bool WindowManualResizeBoundsStableForProbe
        {
            get
            {
                var start = new Rectangle(100, 100, 800, 600);
                var minimum = new Size(500, 400);
                var maximum = new Size(1000, 800);
                var delta = new Point(50, 30);
                return ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitLeft) == new Rectangle(150, 100, 750, 600) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitRight) == new Rectangle(100, 100, 850, 600) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitTop) == new Rectangle(100, 130, 800, 570) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitBottom) == new Rectangle(100, 100, 800, 630) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitTopLeft) == new Rectangle(150, 130, 750, 570) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitTopRight) == new Rectangle(100, 130, 850, 570) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitBottomLeft) == new Rectangle(150, 100, 750, 630) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        HitBottomRight) == new Rectangle(100, 100, 850, 630) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        new Point(500, 400),
                        minimum,
                        maximum,
                        HitTopLeft) == new Rectangle(400, 300, 500, 400) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        new Point(-400, -300),
                        minimum,
                        maximum,
                        HitTopLeft) == new Rectangle(-100, -100, 1000, 800) &&
                    ResolveManualWindowResizeBounds(
                        start,
                        delta,
                        minimum,
                        maximum,
                        ClientArea) == start;
            }
        }

        internal bool NavigationSelectionMatchesCurrentPage
        {
            get
            {
                return string.Equals(
                        navigationRail.ActiveRouteId,
                        ActiveRouteId,
                        StringComparison.OrdinalIgnoreCase) &&
                    (!object.ReferenceEquals(activeRoute, AppRoute.Repository) ||
                        navigationRail.ActiveRepositorySource ==
                            activeRepositorySource);
            }
        }

        internal bool PerformV2RouteClickForPreview(
            string routeId,
            RepositorySource repositorySource)
        {
            if (!previewCaptureMode)
            {
                return false;
            }

            var route = AppRoute.Find(routeId);
            if (object.ReferenceEquals(route, AppRoute.Repository) &&
                repositorySource == RepositorySource.Online)
            {
                onlineRepositoryLoaded = true;
            }

            return navigationRail.PerformRouteClickForPreview(
                routeId,
                repositorySource);
        }

        internal bool ActiveRouteHostsExpectedV1Page
        {
            get
            {
                if (object.ReferenceEquals(activeRoute, AppRoute.Configuration))
                {
                    return object.ReferenceEquals(
                            rightTabs.SelectedTab,
                            profileTab) ||
                        object.ReferenceEquals(
                            rightTabs.SelectedTab,
                            onlineRepositoryTab);
                }
                if (object.ReferenceEquals(
                    activeRoute,
                    AppRoute.ConfigurationSwitch))
                {
                    return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        profileSwitchTab);
                }
                if (object.ReferenceEquals(activeRoute, AppRoute.Repository))
                {
                    return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        activeRepositorySource == RepositorySource.Online
                            ? onlineRepositoryTab
                            : repositoryTab);
                }
                if (object.ReferenceEquals(activeRoute, AppRoute.Diagnostics))
                {
                    return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        deviceManagerTab);
                }
                if (object.ReferenceEquals(activeRoute, AppRoute.Licensing))
                {
                    return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        licenseTab);
                }
                if (object.ReferenceEquals(activeRoute, AppRoute.Settings))
                {
                    return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        pathTab);
                }
                return false;
            }
        }

        internal bool WorkspaceContextMatchesV1Status
        {
            get
            {
                return workspaceContext != null &&
                    currentStatus != null &&
                    string.Equals(
                        workspaceContext.ActiveProfile,
                        currentStatus.ActiveProfile,
                        StringComparison.Ordinal) &&
                    workspaceContext.ProfileCount ==
                        currentStatus.Profiles.Count &&
                    workspaceContext.RepositoryPackageCount ==
                        currentStatus.RepositoryPackages.Count;
            }
        }

        internal void ShowRepositoryPage()
        {
            NavigateToRoute(AppRoute.Configuration, RepositorySource.Local);
            configurationWorkbenchPanel.ShowRepositorySource(
                ResourceCatalogSource.Local);
        }

        internal void ShowConfigurationSwitchPage()
        {
            NavigateToRoute(
                AppRoute.ConfigurationSwitch,
                RepositorySource.Local);
        }

        internal void ShowLicensePage(int section)
        {
            pendingLicenseSection = section;
            if (previewCaptureMode)
            {
                allowLicenseTabSelection = true;
                try
                {
                    rightTabs.SelectedTab = licenseTab;
                }
                finally
                {
                    allowLicenseTabSelection = false;
                }
                SynchronizeNavigationRoute();
                licensePanel.RefreshMode();
                licensePanel.ShowSection(section);
                pendingLicenseSection = -1;
                return;
            }

            QueueLicenseWorkspaceNotice();
        }

        internal void ShowOnlineRepositoryPage(bool preview)
        {
            onlineRepositoryLoaded = true;
            rightTabs.SelectedTab = onlineRepositoryTab;
            SynchronizeNavigationRoute();
            if (preview)
            {
                onlineRepositoryPanel.LoadPreviewData();
            }
        }

        private int QueueWorkbenchOnlineDownloads(
            IEnumerable<CockpitDownloadSelection> selections)
        {
            return onlineRepositoryPanel == null
                ? 0
                : onlineRepositoryPanel.EnqueueSelections(selections);
        }

        private void ReturnToConfigurationOnline()
        {
            rightTabs.SelectedTab = profileTab;
            configurationWorkbenchPanel.ShowRepositorySource(
                ResourceCatalogSource.Online);
            SynchronizeNavigationRoute();
        }

        internal bool SelectOnlinePackageTypeForPreview(string packageType)
        {
            return onlineRepositoryPanel.SelectPackageTypeForPreview(
                packageType);
        }

        internal void ShowPathSettingsPage()
        {
            NavigateToRoute(AppRoute.Settings, RepositorySource.Local);
        }

        internal void ShowDeviceManagerPage(int section)
        {
            NavigateToRoute(AppRoute.Diagnostics, RepositorySource.Local);
            deviceManagerPanel.ShowSection(section);
        }

        internal void SelectProfileForPreview(string profileName)
        {
            SelectLegacyProfileRow(profileName);
            configurationWorkbenchPanel.SelectProfileForPreview(profileName);
        }

        private void SelectLegacyProfileRow(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName))
            {
                return;
            }

            var row = profileGrid.Rows
                .Cast<DataGridViewRow>()
                .FirstOrDefault(item =>
                {
                    var profile = item.Tag as KopProfileInfo;
                    return profile != null && string.Equals(
                        profile.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase);
                });
            profileGrid.ClearSelection();
            if (row != null)
            {
                row.Selected = true;
                profileGrid.CurrentCell = row.Cells[0];
            }
        }

        internal void LoadStatusForPreview(bool includeRepository)
        {
            previewCaptureMode = true;
            ApplyStatus(
                service.ReadStatus(includeRepository),
                null,
                includeRepository,
                null);
        }

        internal void LoadConfigurationWorkbenchPreview()
        {
            previewCaptureMode = true;
            initialStatusLoaded = true;
            repositoryLoaded = true;
            onlineRepositoryLoaded = true;
            NavigateToRoute(AppRoute.Configuration, RepositorySource.Local);
            configurationWorkbenchPanel.LoadPreviewData();
            activeProfileLabel.Text =
                "当前配置：pipeline-simulator";
            runtimeStatusLabel.Text = "V2 预览 · 零网络、零写入";
        }

        internal void LoadConfigurationSwitchPreview()
        {
            previewCaptureMode = true;
            var status = new ToolboxStatus
            {
                ActiveProfile = "pipeline-simulator",
            };
            var activeProfile = new KopProfileInfo
            {
                Name = "pipeline-simulator",
                FilePath = Path.Combine(
                    service.Paths.ProfilesRoot,
                    "pipeline-simulator.profile"),
            };
            activeProfile.Packages.Add(new OptionPackageInfo
            {
                Name = "iiQKA.Base",
                Version = "1.2.0",
            });
            activeProfile.Packages.Add(new OptionPackageInfo
            {
                Name = "GripperControl",
                Version = "1.4.2",
            });
            var commissioningProfile = new KopProfileInfo
            {
                Name = "commissioning-cell",
                FilePath = Path.Combine(
                    service.Paths.ProfilesRoot,
                    "commissioning-cell.profile"),
            };
            commissioningProfile.Packages.Add(new OptionPackageInfo
            {
                Name = "iiQKA.Vision",
                Version = "2.1.0",
            });
            var minimalProfile = new KopProfileInfo
            {
                Name = "minimal-startup",
                FilePath = Path.Combine(
                    service.Paths.ProfilesRoot,
                    "minimal-startup.profile"),
            };
            status.Profiles.Add(activeProfile);
            status.Profiles.Add(commissioningProfile);
            status.Profiles.Add(minimalProfile);
            ApplyStatus(status, null, false, null);
            NavigateToRoute(
                AppRoute.ConfigurationSwitch,
                RepositorySource.Local);
            activeProfileLabel.Text =
                "当前配置：pipeline-simulator";
            runtimeStatusLabel.Text = "V2 预览 · 零网络、零写入";
        }

        internal bool ConfigurationSwitchPageReadyForProbe
        {
            get
            {
                return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        profileSwitchTab) &&
                    object.ReferenceEquals(
                        profileSwitchCard.Parent,
                        profileSwitchTab) &&
                    profileSwitchTab.Controls.GetChildIndex(
                        profileSwitchCard) == 0 &&
                    object.ReferenceEquals(
                        profileGrid.Parent,
                        profileSwitchCard) &&
                    profileGrid.Columns["Action"] != null &&
                    object.ReferenceEquals(
                        editProfileContentsButton.Parent,
                        profileSwitchCard);
            }
        }

        internal bool ConfigurationSwitchIsStartupPageForProbe
        {
            get
            {
                return object.ReferenceEquals(
                        activeRoute,
                        AppRoute.ConfigurationSwitch) &&
                    object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        profileSwitchTab) &&
                    NavigationSelectionMatchesCurrentPage;
            }
        }

        internal bool ConfigurationSwitchPackagesReadOnlyForProbe
        {
            get
            {
                return !installPackageButton.Visible &&
                    !removePackageButton.Visible;
            }
        }

        internal int ConfigurationSwitchProfileCountForProbe
        {
            get { return profileGrid.Rows.Count; }
        }

        internal string LegacySelectedProfileNameForProbe
        {
            get
            {
                var profile = GetSelectedProfile();
                return profile == null ? string.Empty : profile.Name;
            }
        }

        internal string WorkbenchSelectedProfileNameForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SelectedProfileNameForProbe;
            }
        }

        internal bool ExerciseConfigurationSwitchSelectionHandoffForProbe(
            string profileName)
        {
            if (!previewCaptureMode ||
                !object.ReferenceEquals(
                    activeRoute,
                    AppRoute.ConfigurationSwitch))
            {
                return false;
            }

            SelectLegacyProfileRow(profileName);
            NavigateToRoute(
                AppRoute.Configuration,
                RepositorySource.Local);
            return string.Equals(
                    ActiveRouteId,
                    AppRoute.ConfigurationId,
                    StringComparison.Ordinal) &&
                string.Equals(
                    configurationWorkbenchPanel
                        .SelectedProfileNameForProbe,
                    profileName,
                    StringComparison.OrdinalIgnoreCase);
        }

        internal bool WorkbenchConfigurationLeftForProbe
        {
            get
            {
                return object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        profileTab) &&
                    configurationWorkbenchPanel.Visible &&
                    profileTab.Controls.GetChildIndex(
                        configurationWorkbenchPanel) == 0 &&
                    configurationWorkbenchPanel
                        .HorizontalLayoutReadyForProbe &&
                    configurationWorkbenchPanel.LeftPanePercentForProbe > 0;
            }
        }

        internal bool WorkbenchCatalogRightForProbe
        {
            get
            {
                return WorkbenchConfigurationLeftForProbe &&
                    configurationWorkbenchPanel.LeftPanePercentForProbe < 100;
            }
        }

        internal int WorkbenchLeftPanePercentForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .LeftPanePercentForProbe;
            }
        }

        internal bool WorkbenchSplitLayoutFollowsPolicyForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SplitLayoutFollowsPolicyForProbe;
            }
        }

        internal bool WorkbenchDropTargetsConfiguredForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .DropTargetsConfiguredForProbe;
            }
        }

        internal bool WorkbenchTrashBetweenPanesForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .TrashBetweenPanesForProbe;
            }
        }

        internal bool WorkbenchSourceButtonsEqualForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonsEqualForProbe;
            }
        }

        internal bool WorkbenchSourceButtonsLabeledForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonsLabeledForProbe;
            }
        }

        internal bool WorkbenchSourceButtonsCompactForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonsCompactForProbe;
            }
        }

        internal int WorkbenchSourceButtonWidthForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonWidthForProbe;
            }
        }

        internal int WorkbenchSourceButtonHeightForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonHeightForProbe;
            }
        }

        internal int WorkbenchSourceButtonGapForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonGapForProbe;
            }
        }

        internal string WorkbenchSourceButtonGeometryForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SourceButtonGeometryForProbe;
            }
        }

        internal bool WorkbenchIconGuidanceForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .IconGuidanceForProbe;
            }
        }

        internal bool WorkbenchOnlineQueueButtonAdjacentForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .OnlineQueueButtonAdjacentForProbe;
            }
        }

        internal bool WorkbenchSystemIconLibraryForProbe
        {
            get { return ToolboxTheme.SystemIconLibraryAvailableForProbe; }
        }

        internal bool WorkbenchOnlineAllTypesAvailableForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .OnlineAllTypesAvailableForProbe;
            }
        }

        internal bool WorkbenchLocalAllTypesAvailableForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .LocalAllTypesAvailableForProbe;
            }
        }

        internal bool WorkbenchTypeFiltersBilingualForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .TypeFiltersBilingualForProbe;
            }
        }

        internal bool WorkbenchResourceDetailsAndVersionsVisibleForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .ResourceDetailsAndVersionsVisibleForProbe;
            }
        }

        internal bool WorkbenchOnlineDirectInstallReadyForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .OnlineDirectInstallReadyForProbe;
            }
        }

        internal bool ExerciseWorkbenchOnlineMultiSelectForPreview()
        {
            return configurationWorkbenchPanel
                .ExerciseOnlineMultiSelectForPreview();
        }

        internal bool ExerciseWorkbenchOnlineQueueForPreview()
        {
            return configurationWorkbenchPanel
                    .ExerciseOnlineQueueForPreview() &&
                onlineRepositoryPanel.QueuedDownloadCountForTesting == 2;
        }

        internal bool ExerciseWorkbenchOnlineDirectInstallForPreview()
        {
            return configurationWorkbenchPanel
                .ExerciseOnlineDirectInstallForPreview();
        }

        internal bool WorkbenchLocalOnlyKopInstallableForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .LocalOnlyKopInstallableForProbe;
            }
        }

        internal bool WorkbenchLocalFolderGuidanceForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .LocalFolderGuidanceForProbe;
            }
        }

        internal bool ExerciseWorkbenchLocalVersionSelectionForPreview()
        {
            return configurationWorkbenchPanel
                .ExerciseLocalVersionSelectionForPreview();
        }

        internal bool WorkbenchLocalNonKopRejectedForPreview
        {
            get
            {
                return configurationWorkbenchPanel
                    .LocalNonKopRejectedForPreview();
            }
        }

        internal bool WorkbenchOnlineNonKopFilesRemainNonKopForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .OnlineNonKopFilesRemainNonKopForProbe;
            }
        }

        internal bool ExerciseWorkbenchOnlineTypeDownloadForPreview(
            string type,
            bool expectKopImport)
        {
            return configurationWorkbenchPanel
                .ExerciseOnlineTypeDownloadForPreview(
                    type,
                    expectKopImport);
        }

        internal bool WorkbenchDragThresholdConfiguredForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .DragThresholdConfiguredForProbe;
            }
        }

        internal bool WorkbenchTrashAcceptsBoundPackageForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .TrashAcceptsBoundPackageForProbe;
            }
        }

        internal bool WorkbenchTrashRejectsCatalogResourceForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .TrashRejectsCatalogResourceForProbe;
            }
        }

        internal bool WorkbenchTrashRejectsStalePackageForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .TrashRejectsStalePackageForProbe;
            }
        }

        internal ResourceCatalogSource WorkbenchSelectedSourceForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .SelectedSourceForProbe;
            }
        }

        internal bool WorkbenchPreviewModeForProbe
        {
            get
            {
                return configurationWorkbenchPanel.PreviewModeForProbe;
            }
        }

        internal int WorkbenchNetworkCallCountForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .NetworkCallCountForProbe;
            }
        }

        internal int WorkbenchMutationCallCountForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .MutationCallCountForProbe;
            }
        }

        internal bool ExerciseWorkbenchBusyGateForProbe()
        {
            if (!previewCaptureMode || refreshRunning)
            {
                return false;
            }

            SetConfigurationWorkbenchBusy(true);
            var locked = configurationWorkbenchBusy &&
                !simVersionComboBox.Enabled;
            SetConfigurationWorkbenchBusy(false);
            return locked &&
                !configurationWorkbenchBusy &&
                simVersionComboBox.Enabled;
        }

        internal string[] WorkbenchLocalResourceIdsForProbe
        {
            get
            {
                return configurationWorkbenchPanel
                    .LocalResourceIdsForProbe;
            }
        }

        internal bool SelectWorkbenchSourceForPreview(
            ResourceCatalogSource source)
        {
            return configurationWorkbenchPanel
                .SelectSourceForPreview(source);
        }

        internal bool SelectWorkbenchProfileForPreview(string profileName)
        {
            return configurationWorkbenchPanel
                .SelectProfileForPreview(profileName);
        }

        internal ConfigurationResourceDragToken
            CreateWorkbenchDragTokenForPreview(string resourceId)
        {
            return configurationWorkbenchPanel
                .CreateDragTokenForPreview(resourceId);
        }

        internal ConfigurationResourceDragToken
            CreateWorkbenchOnlineDragTokenForPreview(string resourceId)
        {
            return configurationWorkbenchPanel
                .CreateOnlineDragTokenForPreview(resourceId);
        }

        internal ConfigurationWorkbenchDecision
            EvaluateWorkbenchAddForPreview(
                string resourceId,
                string revision)
        {
            return configurationWorkbenchPanel.EvaluateAddForPreview(
                resourceId,
                revision);
        }

        internal ConfigurationWorkbenchDecision
            EvaluateWorkbenchRemoveForPreview(
                string resourceId,
                string revision)
        {
            return configurationWorkbenchPanel.EvaluateRemoveForPreview(
                resourceId,
                revision);
        }

        internal bool WorkbenchTokenResolvesForPreview(
            string resourceId,
            string revision)
        {
            return configurationWorkbenchPanel
                .ResolvesDragTokenForPreview(resourceId, revision);
        }

        private void RightTabsSelecting(
            object sender,
            TabControlCancelEventArgs e)
        {
            if (configurationWorkbenchBusy &&
                !object.ReferenceEquals(e.TabPage, profileTab))
            {
                e.Cancel = true;
                SetOperationStatus(
                    "资源操作正在进行，完成前不能离开配置管理。",
                    false);
                return;
            }
            if (!object.ReferenceEquals(e.TabPage, licenseTab) ||
                previewCaptureMode ||
                allowLicenseTabSelection)
            {
                return;
            }

            e.Cancel = true;
            pendingLicenseSection = -1;
            QueueLicenseWorkspaceNotice();
        }

        private void QueueLicenseWorkspaceNotice()
        {
            if (previewCaptureMode ||
                !formShown ||
                licenseWorkspaceNoticeShowing)
            {
                return;
            }

            licenseWorkspaceNoticeShowing = true;
            BeginInvoke(new Action(ShowLicenseWorkspaceNotice));
        }

        private void ShowLicenseWorkspaceNotice()
        {
            try
            {
                if (previewCaptureMode)
                {
                    return;
                }

                if (LicenseOperationGuard.ShowWorkspaceNotice(this))
                {
                    allowLicenseTabSelection = true;
                    try
                    {
                        rightTabs.SelectedTab = licenseTab;
                    }
                    finally
                    {
                        allowLicenseTabSelection = false;
                    }
                    SynchronizeNavigationRoute();
                    licensePanel.RefreshMode();
                    if (pendingLicenseSection >= 0)
                    {
                        licensePanel.ShowSection(pendingLicenseSection);
                    }
                    return;
                }
            }
            finally
            {
                pendingLicenseSection = -1;
                licenseWorkspaceNoticeShowing = false;
            }
        }

        private void RefreshStatus(
            string message,
            bool? messageSuccess = null)
        {
            RequestStatusRefresh(
                message,
                repositoryLoaded || object.ReferenceEquals(
                    rightTabs.SelectedTab,
                    repositoryTab),
                messageSuccess);
        }

        private void SetConfigurationWorkbenchBusy(bool busy)
        {
            configurationWorkbenchBusy = busy;
            simVersionComboBox.Enabled = !busy && !refreshRunning;
            navigationRail.Enabled = !busy;
        }

        private long RequestStatusRefresh(
            string message,
            bool includeRepository,
            bool? messageSuccess = null,
            PendingProfileUiActionKind? pendingActionKind = null,
            string pendingProfileName = null,
            string pendingSuccessMessage = null)
        {
            var refreshTicket = profileRefreshSequencer.NextTicket();
            if (pendingActionKind.HasValue)
            {
                profileRefreshSequencer.Register(
                    pendingActionKind.Value,
                    pendingProfileName,
                    refreshTicket,
                    pendingSuccessMessage);
            }

            refreshQueued = true;
            queuedRefreshTicket = refreshTicket;
            repositoryRefreshQueued =
                repositoryRefreshQueued || includeRepository;
            if (!string.IsNullOrWhiteSpace(message))
            {
                queuedRefreshMessage = message;
                queuedRefreshMessageSuccess = messageSuccess;
            }

            if (refreshRunning)
            {
                return refreshTicket;
            }

            ProcessStatusRefreshQueue();
            return refreshTicket;
        }

        private async void ProcessStatusRefreshQueue()
        {
            refreshRunning = true;
            simVersionComboBox.Enabled = false;
            try
            {
                while (refreshQueued && !IsDisposed && !Disposing)
                {
                    refreshQueued = false;
                    var applyingRefreshTicket = queuedRefreshTicket;
                    var loadRepository = repositoryRefreshQueued;
                    repositoryRefreshQueued = false;
                    var pendingMessage = queuedRefreshMessage;
                    queuedRefreshMessage = null;
                    var pendingMessageSuccess = queuedRefreshMessageSuccess;
                    queuedRefreshMessageSuccess = null;

                    var nextStatus = await Task.Run(
                        () => service.ReadStatus(loadRepository));
                    if (IsDisposed || Disposing)
                    {
                        return;
                    }

                    ApplyStatus(
                        nextStatus,
                        pendingMessage,
                        loadRepository,
                        pendingMessageSuccess);
                    CompletePendingProfileUiAction(applyingRefreshTicket);
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                {
                    SetOperationStatus(
                        "读取工具箱状态失败：" + ex.Message,
                        false);
                }
            }
            finally
            {
                refreshRunning = false;
                simVersionComboBox.Enabled = !configurationWorkbenchBusy;
                if (!string.IsNullOrWhiteSpace(queuedSimVersion) &&
                    !IsDisposed &&
                    !Disposing)
                {
                    var pendingVersion = queuedSimVersion;
                    queuedSimVersion = null;
                    SwitchSimVersion(pendingVersion);
                }
            }
        }

        private void ApplyStatus(
            ToolboxStatus status,
            string message,
            bool includeRepository,
            bool? messageSuccess)
        {
            currentStatus = status;
            initialStatusLoaded = true;
            workspaceContext = WorkspaceContext.Create(
                service.Paths,
                currentStatus);
            navigationRail.UpdateContext(workspaceContext);
            activeProfileLabel.Text = string.IsNullOrWhiteSpace(currentStatus.ActiveProfile)
                ? "当前配置：未知"
                : "当前配置：" + currentStatus.ActiveProfile;

            var blocked = currentStatus.BlockingProcesses.Count > 0;
            runtimeStatusLabel.Text = !service.Paths.SimInstalled
                ? "未安装/未找到 iiQWorks.Sim"
                : blocked
                    ? "切换已锁定 · " +
                        currentStatus.BlockingProcesses.Count + " 个进程"
                    : "Sim 已关闭 · 可以切换";
            runtimeStatusLabel.BackColor =
                !service.Paths.SimInstalled || blocked
                    ? Color.FromArgb(84, 67, 33)
                    : Color.FromArgb(31, 83, 65);
            runtimeStatusLabel.ForeColor =
                !service.Paths.SimInstalled || blocked
                    ? WarningColor
                    : SuccessColor;

            var engineStopAvailable =
                currentStatus.VisualComponentsEngineProcessCount > 0;
            stopVisualComponentsButton.Visible =
                engineStopAvailable || visualComponentsStopRunning;
            stopVisualComponentsButton.Enabled =
                engineStopAvailable && !visualComponentsStopRunning;

            if (currentStatus.CredentialLicensingEnabled.HasValue)
            {
                licenseModeLabel.Text = currentStatus.CredentialLicensingEnabled.Value
                    ? "当前模式：账号凭据"
                    : "当前模式：独立产品密钥";
                productKeyModeButton.Text = currentStatus.CredentialLicensingEnabled.Value
                    ? "切换到产品密钥模式"
                    : "已是产品密钥模式";
            }
            else
            {
                licenseModeLabel.Text = "当前模式：无法读取";
            }

            profileGrid.Rows.Clear();
            foreach (var profile in currentStatus.Profiles)
            {
                var isActive = string.Equals(
                    profile.Name,
                    currentStatus.ActiveProfile,
                    StringComparison.OrdinalIgnoreCase);
                var index = profileGrid.Rows.Add(
                    profile.Name,
                    service.Paths.SimVersionDisplay,
                    isActive
                        ? "● 当前"
                        : "可用",
                    profile.PackageSummary,
                    string.Empty,
                    isActive
                        ? "当前配置"
                        : blocked
                            ? "Sim 运行中"
                            : "切换到此配置");
                var row = profileGrid.Rows[index];
                row.Tag = profile;
                row.Cells["ProfileLocation"].ToolTipText =
                    "打开目录并定位 " + Path.GetFileName(profile.FilePath);
                row.Cells["Action"].ToolTipText = isActive
                    ? "当前配置"
                    : blocked
                        ? "关闭 Sim 后切换"
                        : "切换到此配置";
                if (isActive)
                {
                    row.DefaultCellStyle.BackColor =
                        Color.FromArgb(28, 78, 61);
                    row.DefaultCellStyle.ForeColor = SuccessColor;
                    row.DefaultCellStyle.SelectionBackColor =
                        Color.FromArgb(39, 108, 84);
                    row.DefaultCellStyle.SelectionForeColor = Color.White;
                    row.DefaultCellStyle.Font = new Font(
                        "Microsoft YaHei UI",
                        9F,
                        FontStyle.Bold);
                    row.Cells["Action"].Style.BackColor =
                        Color.FromArgb(28, 78, 61);
                    row.Cells["ProfileLocation"].Style.BackColor =
                        Color.FromArgb(28, 78, 61);
                }
                else
                {
                    row.Cells["Action"].Style.BackColor =
                        Color.FromArgb(20, 27, 35);
                    row.Cells["Action"].Style.ForeColor = Color.White;
                    row.Cells["ProfileLocation"].Style.BackColor =
                        Color.FromArgb(20, 27, 35);
                }
            }

            var activeRow = profileGrid.Rows
                .Cast<DataGridViewRow>()
                .FirstOrDefault(row =>
                {
                    var profile = row.Tag as KopProfileInfo;
                    return profile != null && string.Equals(
                        profile.Name,
                        currentStatus.ActiveProfile,
                        StringComparison.OrdinalIgnoreCase);
                });
            if (activeRow != null)
            {
                activeRow.Selected = true;
                profileGrid.CurrentCell = activeRow.Cells[0];
            }
            else if (profileGrid.Rows.Count > 0)
            {
                profileGrid.Rows[0].Selected = true;
            }

            restoreProfileButton.Enabled = !blocked;
            activateButton.Enabled = !blocked && service.Paths.ActivatorFound;
            productKeyModeButton.Enabled =
                !blocked &&
                System.IO.File.Exists(service.Paths.EngineConfigPath) &&
                currentStatus.CredentialLicensingEnabled != false;
            if (includeRepository)
            {
                repositoryLoaded = true;
                repositoryPanel.RefreshData(currentStatus);
            }
            configurationWorkbenchPanel.RefreshData(
                currentStatus,
                includeRepository);
            licensePanel.RefreshMode();
            UpdatePackageButtons();
            UpdateProfileManagementButtons();

            if (!string.IsNullOrWhiteSpace(currentStatus.Error))
            {
                SetOperationStatus(currentStatus.Error, false);
            }
            else if (blocked)
            {
                var engineHint =
                    currentStatus.VisualComponentsEngineProcessCount > 0
                        ? "若工程已保存并关闭，可使用右侧“结束 VC 后台进程”。"
                        : "这些进程不会被工具自动结束。";
                var blockedMessage = string.Format(
                    "检测到 {0} 个 Sim/VC 相关进程，配置切换保持锁定。{1}",
                    currentStatus.BlockingProcesses.Count,
                    engineHint);
                SetOperationStatus(
                    string.IsNullOrWhiteSpace(message)
                        ? blockedMessage
                        : message + " " + blockedMessage,
                    false);
            }
            else if (!string.IsNullOrWhiteSpace(message))
            {
                SetOperationStatus(
                    message,
                    messageSuccess.GetValueOrDefault(true));
            }
            else if (!service.Paths.SimInstalled)
            {
                SetOperationStatus(
                    "未安装/未找到 iiQWorks.Sim；可在“路径设置”中手动指定。",
                    false);
            }
        }

        private void ShowSelectedPackages()
        {
            packageList.Items.Clear();
            if (profileGrid.SelectedRows.Count == 0)
            {
                UpdatePackageButtons();
                return;
            }

            var profile = profileGrid.SelectedRows[0].Tag as KopProfileInfo;
            if (profile == null)
            {
                UpdatePackageButtons();
                return;
            }

            if (!string.IsNullOrWhiteSpace(profile.Error))
            {
                packageList.Items.Add("配置异常：" + profile.Error);
                UpdatePackageButtons();
                return;
            }

            if (profile.Packages.Count == 0)
            {
                packageList.Items.Add("（无附加软件包）");
                UpdatePackageButtons();
                return;
            }

            foreach (var package in profile.Packages)
            {
                packageList.Items.Add(package);
            }
            UpdatePackageButtons();
        }

        private KopProfileInfo GetSelectedProfile()
        {
            return profileGrid.SelectedRows.Count == 0
                ? null
                : profileGrid.SelectedRows[0].Tag as KopProfileInfo;
        }

        private void UpdatePackageButtons()
        {
            if (installPackageButton == null || removePackageButton == null)
            {
                return;
            }

            var profile = GetSelectedProfile();
            var blocked = currentStatus != null &&
                currentStatus.BlockingProcesses.Count > 0;
            installPackageButton.Enabled = profile != null &&
                string.IsNullOrWhiteSpace(profile.Error) &&
                !blocked;
            removePackageButton.Enabled = profile != null &&
                currentStatus != null &&
                string.Equals(
                    profile.Name,
                    currentStatus.ActiveProfile,
                    StringComparison.OrdinalIgnoreCase) &&
                packageList.SelectedItem is OptionPackageInfo &&
                !blocked;
        }

        private void UpdateProfileManagementButtons()
        {
            if (createProfileButton == null ||
                cloneProfileButton == null ||
                renameProfileButton == null ||
                deleteProfileButton == null)
            {
                return;
            }

            var profile = GetSelectedProfile();
            var blocked = currentStatus != null &&
                currentStatus.BlockingProcesses.Count > 0;
            var available = currentStatus != null &&
                service.Paths.SimInstalled &&
                !blocked &&
                !profileRefreshSequencer.HasPendingAction;
            var selectedValid = available &&
                profile != null &&
                string.IsNullOrWhiteSpace(profile.Error);

            createProfileButton.Enabled = available;
            cloneProfileButton.Enabled = selectedValid;
            renameProfileButton.Enabled = selectedValid;
            deleteProfileButton.Enabled = selectedValid &&
                !string.Equals(
                    profile.Name,
                    currentStatus.ActiveProfile,
                    StringComparison.OrdinalIgnoreCase);
        }

        private void CreateProfile()
        {
            if (!CanBeginProfileMutation())
            {
                return;
            }
            string profileName;
            if (!ProfileManagementDialog.TryGetName(
                this,
                "新建配置",
                "创建一个不带附加软件包的配置。正式写入前会检查 Sim 进程和名称。",
                SuggestProfileName("New_Profile"),
                "创建",
                out profileName))
            {
                return;
            }

            CompleteProfileMutation(
                service.CreateProfile(profileName, null, false),
                profileName);
        }

        private void CloneSelectedProfile()
        {
            var profile = GetSelectedProfile();
            if (profile == null)
            {
                return;
            }
            CloneProfileFromWorkbench(profile.Name);
        }

        private void CloneProfileFromWorkbench(string sourceProfileName)
        {
            if (!CanBeginProfileMutation())
            {
                return;
            }
            var profile = FindStatusProfile(sourceProfileName);
            if (profile == null)
            {
                SetOperationStatus(
                    "所选配置已变化，请刷新后重新选择。",
                    false);
                return;
            }

            string profileName;
            if (!ProfileManagementDialog.TryGetName(
                this,
                "复制配置",
                "原样复制“" + profile.Name +
                "”，源配置不会被重新写入或改变。",
                SuggestProfileName(profile.Name + "_copy"),
                "复制",
                out profileName))
            {
                return;
            }

            CompleteProfileMutation(
                service.CreateProfile(profileName, profile.Name, false),
                profileName);
        }

        private void RenameSelectedProfile()
        {
            var profile = GetSelectedProfile();
            if (profile == null)
            {
                return;
            }
            RenameProfileFromWorkbench(profile.Name);
        }

        private void RenameProfileFromWorkbench(string sourceProfileName)
        {
            if (!CanBeginProfileMutation())
            {
                return;
            }
            var profile = FindStatusProfile(sourceProfileName);
            if (profile == null)
            {
                SetOperationStatus(
                    "所选配置已变化，请刷新后重新选择。",
                    false);
                return;
            }

            string profileName;
            if (!ProfileManagementDialog.TryGetName(
                this,
                "重命名配置",
                "重命名“" + profile.Name +
                "”。若它是活动配置，活动指针也会原子更新。",
                profile.Name,
                "重命名",
                out profileName))
            {
                return;
            }

            if (string.Equals(
                profile.Name,
                profileName,
                StringComparison.OrdinalIgnoreCase))
            {
                SetOperationStatus("配置名称没有变化。", true);
                return;
            }

            CompleteProfileMutation(
                service.RenameProfile(profile.Name, profileName, false),
                profileName);
        }

        private void DeleteSelectedProfile()
        {
            var profile = GetSelectedProfile();
            if (profile == null)
            {
                return;
            }
            DeleteProfileFromWorkbench(profile.Name);
        }

        private void DeleteProfileFromWorkbench(string profileName)
        {
            if (!CanBeginProfileMutation())
            {
                return;
            }
            var profile = FindStatusProfile(profileName);
            if (profile == null)
            {
                SetOperationStatus(
                    "所选配置已变化，请刷新后重新选择。",
                    false);
                return;
            }
            if (!ProfileManagementDialog.ConfirmDelete(this, profile.Name))
            {
                return;
            }

            CompleteProfileMutation(
                service.DeleteProfile(profile.Name, false));
        }

        private KopProfileInfo FindStatusProfile(string profileName)
        {
            if (currentStatus == null || string.IsNullOrWhiteSpace(profileName))
            {
                return null;
            }
            return currentStatus.Profiles.FirstOrDefault(item =>
                item != null && string.Equals(
                    item.Name,
                    profileName,
                    StringComparison.OrdinalIgnoreCase));
        }

        private void CompleteProfileMutation(
            OperationResult result,
            string preferredProfileName = null)
        {
            SetOperationStatus(result.Message, result.Success);
            if (result.Success && !string.IsNullOrWhiteSpace(
                    preferredProfileName))
            {
                RequestStatusRefresh(
                    result.Message,
                    repositoryLoaded || object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        repositoryTab),
                    true,
                    PendingProfileUiActionKind.SelectProfile,
                    preferredProfileName,
                    result.Message +
                        " 已选中该配置；设为当前后即可添加或移除软件包。");
                return;
            }
            RefreshStatus(result.Success ? result.Message : null);
        }

        private OperationResult SwitchProfileFromWorkbench(string profileName)
        {
            if (!CanBeginProfileMutation())
            {
                return OperationResult.Fail(
                    "配置状态正在刷新，请稍候再切换。");
            }
            if (string.IsNullOrWhiteSpace(profileName) || currentStatus == null)
            {
                var missing = OperationResult.Fail("请选择要切换的配置。");
                SetOperationStatus(missing.Message, false);
                return missing;
            }
            if (currentStatus.BlockingProcesses.Count > 0)
            {
                var blocked = OperationResult.Fail(
                    "Sim 正在运行，配置切换已锁定；工具不会结束这些进程。");
                SetOperationStatus(blocked.Message, false);
                return blocked;
            }

            var result = service.SwitchProfile(profileName, false);
            if (result.Success)
            {
                RequestStatusRefresh(
                    result.Message,
                    repositoryLoaded || object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        repositoryTab),
                    true,
                    PendingProfileUiActionKind.ConfirmSwitch,
                    profileName,
                    "已将“" + profileName +
                        "”设为当前配置；现在可以继续编辑。");
            }
            else
            {
                RefreshStatus(null, false);
            }
            SetOperationStatus(result.Message, result.Success);
            return result;
        }

        private bool CanBeginProfileMutation()
        {
            if (!profileRefreshSequencer.HasPendingAction)
            {
                return true;
            }
            SetOperationStatus(
                "上一项配置操作正在刷新确认，请稍候再继续。",
                false);
            return false;
        }

        private void CompletePendingProfileUiAction(long appliedRefreshTicket)
        {
            var action = profileRefreshSequencer.PendingFor(
                appliedRefreshTicket);
            if (action == null)
            {
                return;
            }
            if (currentStatus == null ||
                !string.IsNullOrWhiteSpace(currentStatus.Error) ||
                !action.Matches(currentStatus))
            {
                SetOperationStatus(
                    "配置写入已经完成，但最新状态尚未确认；" +
                    "请点击“刷新状态”，工具不会重复执行写入。",
                    false);
                return;
            }

            SelectLegacyProfileRow(action.TargetProfileName);
            if (!configurationWorkbenchPanel.SelectProfile(
                    action.TargetProfileName))
            {
                SetOperationStatus(
                    "配置状态已确认，但界面选择尚未同步；请刷新状态。",
                    false);
                return;
            }

            profileRefreshSequencer.Complete(action);
            UpdateProfileManagementButtons();
            SetOperationStatus(action.SuccessMessage, true);
        }

        private string SuggestProfileName(string baseName)
        {
            var existing = currentStatus == null
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(
                    currentStatus.Profiles.Select(item => item.Name),
                    StringComparer.OrdinalIgnoreCase);
            if (!existing.Contains(baseName))
            {
                return baseName;
            }

            for (var index = 2; index < 1000; index++)
            {
                var candidate = baseName + "_" + index;
                if (!existing.Contains(candidate))
                {
                    return candidate;
                }
            }

            return baseName + "_" + DateTime.Now.ToString("yyyyMMddHHmmss");
        }

        private async Task InstallPackageAsync()
        {
            var profile = GetSelectedProfile();
            if (profile == null)
            {
                SetOperationStatus("请选择目标 KOP 配置。", false);
                return;
            }

            using (var dialog = new OpenFileDialog
            {
                Title = "选择要安装的 KOP 软件包",
                Filter = "KUKA Option Package (*.kop)|*.kop",
                CheckFileExists = true,
                Multiselect = false,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                KopPackageManifest manifest;
                try
                {
                    manifest = service.ReadKopManifest(dialog.FileName);
                }
                catch (Exception ex)
                {
                    SetOperationStatus("读取 KOP 失败：" + ex.Message, false);
                    return;
                }

                var confirmation = ToolboxMessageDialog.Confirm(
                    this,
                    "确认安装软件包",
                    "软件包：" + manifest.Name + "\r\n" +
                    "软件包版本：" + manifest.Version + "\r\n" +
                    "适配控制器：" +
                        manifest.ControllerCompatibility + "\r\n" +
                    "适配 iiQWorks.Sim：" +
                        manifest.SimCompatibility + "\r\n" +
                    "目标配置：" + profile.Name + "\r\n\r\n" +
                    "将通过 KUKA Cockpit 正式安装接口执行。" +
                    "iiQWorks.Sim 必须保持关闭。\r\n\r\n继续安装吗？",
                    "继续安装",
                    "取消");
                if (!confirmation)
                {
                    return;
                }

                installPackageButton.Enabled = false;
                removePackageButton.Enabled = false;
                SetOperationStatus(
                    "正在通过 Cockpit 安装 " + manifest + "……", true);
                var result = await Task.Run(() =>
                    service.InstallKop(
                        manifest.FilePath, profile.Name, false));
                RefreshStatus(null);
                SetOperationStatus(result.Message, result.Success);
            }
        }

        private async Task RemovePackageAsync()
        {
            var profile = GetSelectedProfile();
            var package = packageList.SelectedItem as OptionPackageInfo;
            if (profile == null || package == null)
            {
                SetOperationStatus(
                    "请在当前配置的软件包列表中选择一项。", false);
                return;
            }

            var confirmation = ToolboxMessageDialog.Confirm(
                this,
                "确认从当前配置移除",
                "当前配置：" + profile.Name + "\r\n" +
                "移除软件包：" + package + "\r\n\r\n" +
                "只会解除该配置的绑定；中央仓库和源文件保留。" +
                "工具会先备份完整 .profile。\r\n\r\n" +
                "依赖此包的其他插件可能无法加载，确定继续吗？",
                "确认移除",
                "取消",
                true);
            if (!confirmation)
            {
                return;
            }

            installPackageButton.Enabled = false;
            removePackageButton.Enabled = false;
            SetOperationStatus("正在备份并移除 " + package + "……", true);
            var result = await Task.Run(() =>
                service.RemovePackageFromActiveProfile(
                    profile.Name, package, false));
            RefreshStatus(null);
            SetOperationStatus(result.Message, result.Success);
        }

        private void DrawNavigationTab(object sender, DrawItemEventArgs e)
        {
            var selected = e.Index == rightTabs.SelectedIndex;
            var bounds = e.Bounds;
            var background = selected
                ? Color.FromArgb(31, 42, 54)
                : Color.FromArgb(18, 24, 31);
            using (var brush = new SolidBrush(background))
            {
                e.Graphics.FillRectangle(brush, bounds);
            }

            if (selected)
            {
                using (var accent = new SolidBrush(OutlineColor))
                {
                    e.Graphics.FillRectangle(
                        accent,
                        bounds.Left + 12,
                        bounds.Bottom - 3,
                        bounds.Width - 24,
                        3);
                }
            }

            TextRenderer.DrawText(
                e.Graphics,
                rightTabs.TabPages[e.Index].Text,
                rightTabs.Font,
                bounds,
                selected ? TextColor : MutedColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis);
        }

        private void PaintProfileActionCell(
            object sender,
            DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            if (e.ColumnIndex ==
                profileGrid.Columns["ProfileLocation"].Index)
            {
                PaintProfileLocationCell(e);
                return;
            }

            if (e.ColumnIndex != profileGrid.Columns["Action"].Index)
            {
                return;
            }

            e.PaintBackground(e.ClipBounds, true);

            var text = Convert.ToString(e.FormattedValue) ?? string.Empty;
            var current = text == "当前配置";
            var blocked = text == "Sim 运行中";
            var buttonBounds = ToolboxTheme.CenterSquare(
                e.CellBounds,
                Math.Min(32, Math.Max(20, e.CellBounds.Height - 10)));

            ToolboxTheme.PaintGridActionButton(
                e.Graphics,
                buttonBounds,
                string.Empty,
                current
                    ? ToolboxButtonTone.Success
                    : blocked
                        ? ToolboxButtonTone.Disabled
                        : ToolboxButtonTone.Secondary);
            ToolboxTheme.PaintLineIcon(
                e.Graphics,
                buttonBounds,
                ToolboxIconKind.Activate,
                blocked ? ToolboxTheme.Muted : Color.White);
            e.Handled = true;
        }

        private void PaintProfileLocationCell(
            DataGridViewCellPaintingEventArgs e)
        {
            e.PaintBackground(e.ClipBounds, true);

            var row = profileGrid.Rows[e.RowIndex];
            var profile = row.Tag as KopProfileInfo;
            var available =
                profile != null &&
                !string.IsNullOrWhiteSpace(profile.FilePath);

            var hoverBounds = ToolboxTheme.CenterSquare(
                e.CellBounds,
                ToolboxTheme.IconButtonSize);
            if (available && profileLocationHoverRow == e.RowIndex)
            {
                using (var hoverPath =
                    CreateRoundedRectangle(hoverBounds, 5))
                using (var hoverFill =
                    new SolidBrush(ToolboxTheme.IconHover))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(hoverFill, hoverPath);
                }
            }

            var iconColor = !available
                ? Color.FromArgb(83, 94, 106)
                : profileLocationHoverRow == e.RowIndex
                    ? ToolboxTheme.Text
                    : ToolboxTheme.Muted;

            ToolboxTheme.PaintFolderIcon(
                e.Graphics,
                hoverBounds,
                iconColor);

            e.Handled = true;
        }

        private void ProfileGridCellMouseEnter(
            object sender,
            DataGridViewCellEventArgs e)
        {
            if (e.RowIndex >= 0 &&
                e.ColumnIndex ==
                profileGrid.Columns["ProfileLocation"].Index)
            {
                SetProfileLocationHoverRow(e.RowIndex);
                profileGrid.Cursor = Cursors.Hand;
            }
        }

        private void ProfileGridCellMouseLeave(
            object sender,
            DataGridViewCellEventArgs e)
        {
            if (e.ColumnIndex ==
                profileGrid.Columns["ProfileLocation"].Index)
            {
                SetProfileLocationHoverRow(-1);
                profileGrid.Cursor = Cursors.Default;
            }
        }

        private void SetProfileLocationHoverRow(int rowIndex)
        {
            if (profileLocationHoverRow == rowIndex)
            {
                return;
            }

            var columnIndex =
                profileGrid.Columns["ProfileLocation"].Index;
            var previous = profileLocationHoverRow;
            profileLocationHoverRow = rowIndex;
            if (previous >= 0 && previous < profileGrid.Rows.Count)
            {
                profileGrid.InvalidateCell(columnIndex, previous);
            }
            if (rowIndex >= 0 && rowIndex < profileGrid.Rows.Count)
            {
                profileGrid.InvalidateCell(columnIndex, rowIndex);
            }
        }

        private static GraphicsPath CreateRoundedRectangle(
            Rectangle bounds,
            int radius)
        {
            var diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(
                bounds.Right - diameter,
                bounds.Top,
                diameter,
                diameter,
                270,
                90);
            path.AddArc(
                bounds.Right - diameter,
                bounds.Bottom - diameter,
                diameter,
                diameter,
                0,
                90);
            path.AddArc(
                bounds.Left,
                bounds.Bottom - diameter,
                diameter,
                diameter,
                90,
                90);
            path.CloseFigure();
            return path;
        }

        private void ProfileGridCellContentClick(
            object sender,
            DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            var profile = profileGrid.Rows[e.RowIndex].Tag as KopProfileInfo;
            if (profile == null)
            {
                return;
            }

            if (e.ColumnIndex ==
                profileGrid.Columns["ProfileLocation"].Index)
            {
                OpenProfileLocation(profile);
                return;
            }

            if (e.ColumnIndex != profileGrid.Columns["Action"].Index)
            {
                return;
            }

            if (string.Equals(
                profile.Name,
                currentStatus.ActiveProfile,
                StringComparison.OrdinalIgnoreCase))
            {
                SetOperationStatus("当前已经是 " + profile.Name + "。", true);
                return;
            }

            if (currentStatus.BlockingProcesses.Count > 0)
            {
                SetOperationStatus(
                    "Sim 正在运行，配置切换已锁定；工具不会结束这些进程。",
                    false);
                return;
            }

            var result = service.SwitchProfile(profile.Name, false);
            RefreshStatus(null);
            SetOperationStatus(result.Message, result.Success);
        }

        private void OpenProfileLocation(KopProfileInfo profile)
        {
            try
            {
                var profilesRoot = Path.GetFullPath(
                    service.Paths.ProfilesRoot);
                var profilePath = Path.GetFullPath(profile.FilePath);
                var rootWithSeparator =
                    profilesRoot.TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                if (!profilePath.StartsWith(
                    rootWithSeparator,
                    StringComparison.OrdinalIgnoreCase))
                {
                    SetOperationStatus(
                        "配置文件不在当前 Sim 版本的 OptionProfiles 目录内。",
                        false);
                    return;
                }

                if (!File.Exists(profilePath))
                {
                    SetOperationStatus(
                        "配置文件不存在：" + profilePath,
                        false);
                    return;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "/select,\"" + profilePath + "\"",
                    UseShellExecute = true,
                });
                SetOperationStatus(
                    "已打开配置目录并定位：" + profile.Name,
                    true);
            }
            catch (Exception ex)
            {
                SetOperationStatus(
                    "无法打开配置目录：" + ex.Message,
                    false);
            }
        }

        private void RestoreLastProfile()
        {
            var result = service.RestoreLatestProfileBackup();
            RefreshStatus(null);
            SetOperationStatus(result.Message, result.Success);
        }

        private void SwitchSimVersion()
        {
            if (configurationWorkbenchBusy)
            {
                SelectHeaderSimVersion(service.Paths.SimVersion);
                SetOperationStatus(
                    "资源操作正在进行，完成后才能切换 Sim 版本。",
                    false);
                return;
            }
            var selected = simVersionComboBox.SelectedItem as SimVersionInfo;
            if (selected == null)
            {
                return;
            }
            SwitchSimVersion(selected.Version);
        }

        private void SwitchSimVersion(string version)
        {
            if (configurationWorkbenchBusy)
            {
                SelectHeaderSimVersion(service.Paths.SimVersion);
                SetOperationStatus(
                    "资源操作正在进行，完成后才能切换 Sim 版本。",
                    false);
                return;
            }
            if (string.IsNullOrWhiteSpace(version) ||
                string.Equals(
                    version,
                    service.Paths.SimVersion,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (refreshRunning)
            {
                queuedSimVersion = version;
                SetOperationStatus(
                    "当前读取完成后切换到 Sim " + version + "。",
                    true);
                return;
            }

            var previousPaths = service.Paths;
            var settings = ToolboxUserSettings.LoadFromPath(
                previousPaths.SettingsPath);
            var previousSelectedVersion = settings.SelectedSimVersion;
            try
            {
                var available = previousPaths.AvailableSimVersions
                    .FirstOrDefault(item => string.Equals(
                        item.Version,
                        version,
                        StringComparison.OrdinalIgnoreCase));
                if (available == null)
                {
                    throw new InvalidOperationException(
                        "没有找到 Sim " + version + " 的软件或用户数据。");
                }

                var updatedPaths = ToolboxPaths.Create(
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    version);
                if (!string.Equals(
                    updatedPaths.SimVersion,
                    version,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "版本路径解析结果与选择不一致。");
                }

                settings.SelectedSimVersion = version;
                settings.Save(previousPaths.SettingsPath);
                service.UpdatePaths(updatedPaths);

                repositoryLoaded = false;
                repositoryRefreshQueued = false;
                profileRefreshSequencer.Clear();
                currentStatus = null;
                profileGrid.Rows.Clear();
                packageList.Items.Clear();
                restoreProfileButton.Enabled = false;
                installPackageButton.Enabled = false;
                removePackageButton.Enabled = false;
                activeProfileLabel.Text = "当前配置：读取中";
                runtimeStatusLabel.Text =
                    "正在切换到 Sim " + service.Paths.SimVersion;
                runtimeStatusLabel.BackColor = Color.FromArgb(84, 67, 33);
                runtimeStatusLabel.ForeColor = WarningColor;
                subtitleLabel.Text =
                    "自动检测 iiQWorks.Sim " +
                    service.Paths.SimVersionDisplay +
                    " · 许可证 · KOP 配置 · 软件包仓库";
                SelectHeaderSimVersion(service.Paths.SimVersion);
                repositoryPanel.PrepareForVersionSwitch();
                configurationWorkbenchPanel.PrepareForVersionSwitch();
                RebuildPathSettingsPanel();

                RequestStatusRefresh(
                    "已在当前窗口切换到 Sim " +
                    service.Paths.SimVersion + "。",
                    object.ReferenceEquals(
                        rightTabs.SelectedTab,
                        repositoryTab));
            }
            catch (Exception ex)
            {
                service.UpdatePaths(previousPaths);
                try
                {
                    settings.SelectedSimVersion = previousSelectedVersion;
                    settings.Save(previousPaths.SettingsPath);
                }
                catch
                {
                }
                SelectHeaderSimVersion(previousPaths.SimVersion);
                SetOperationStatus(
                    "切换软件版本失败：" + ex.Message,
                    false);
            }
        }

        private void SelectHeaderSimVersion(string version)
        {
            simVersionComboBox.SelectedItem =
                service.Paths.AvailableSimVersions.FirstOrDefault(item =>
                    string.Equals(
                        item.Version,
                        version,
                        StringComparison.OrdinalIgnoreCase));
        }

        private void RebuildPathSettingsPanel()
        {
            var replacement = new PathSettingsPanel(
                service.Paths,
                SetOperationStatus);
            pathTab.Controls.Add(replacement);
            EnableDoubleBuffering(replacement);

            var previous = pathSettingsPanel;
            pathSettingsPanel = replacement;
            if (previous != null)
            {
                pathTab.Controls.Remove(previous);
                previous.Dispose();
            }
        }

        private async Task ActivateLicenseAsync()
        {
            if (!LicenseOperationGuard.RequestAuthorization(
                    this,
                    "激活 iiQWorks 许可证"))
            {
                SetOperationStatus("已取消许可证激活，配置未修改。", false);
                return;
            }
            var key = keyTextBox.Text;
            keyTextBox.Clear();
            activateButton.Enabled = false;
            SetOperationStatus("正在检查许可证服务器并执行激活……", true);
            try
            {
                var result = await Task.Run(() => service.ActivateLicense(key));
                SetOperationStatus(result.Message, result.Success);
            }
            finally
            {
                key = null;
                RefreshStatus(null);
            }
        }

        private void SetProductKeyMode()
        {
            if (!LicenseOperationGuard.RequestAuthorization(
                    this,
                    "切换到产品密钥模式"))
            {
                SetOperationStatus("已取消模式切换，配置未修改。", false);
                return;
            }
            try
            {
                OperationResult result;
                if (service.IsAdministrator())
                {
                    result = service.SetProductKeyMode();
                }
                else
                {
                    var authorization =
                        LicenseOperationGuard.CreateElevationAuthorization();
                    using (var process = Process.Start(
                        Program.CreateElevatedModeSwitchStartInfo(
                            service.Paths,
                            authorization)))
                    {
                        if (process == null)
                        {
                            SetOperationStatus("无法启动管理员确认。", false);
                            return;
                        }

                        process.WaitForExit();
                        result = process.ExitCode == 0
                            ? OperationResult.Ok("产品密钥模式设置完成。", null)
                            : OperationResult.Fail(
                                "产品密钥模式设置未完成，退出码：" +
                                process.ExitCode + "。");
                    }
                }

                RefreshStatus(null);
                SetOperationStatus(result.Message, result.Success);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                SetOperationStatus("已取消管理员确认，配置未修改。", false);
            }
            catch (Exception ex)
            {
                SetOperationStatus("模式切换失败：" + ex.Message, false);
            }
        }

        private async Task StopVisualComponentsEngineAsync()
        {
            if (visualComponentsStopRunning)
            {
                return;
            }

            string authorizationPath = null;
            string refreshMessage = null;
            bool? refreshMessageSuccess = null;
            visualComponentsStopRunning = true;
            stopVisualComponentsButton.Visible = true;
            stopVisualComponentsButton.Enabled = false;
            stopVisualComponentsButton.Text = "正在检查……";
            try
            {
                var targets = await Task.Run(
                    () => service.GetVisualComponentsEngineProcesses());
                if (IsDisposed || Disposing)
                {
                    return;
                }
                if (targets.Count == 0)
                {
                    SetOperationStatus(
                        "没有发现仍在运行、可安全结束的 VC Engine；已终止的 0 线程残留不会重复执行结束。",
                        true);
                    return;
                }

                IList<VisualComponentsEngineProcessInfo> selectedTargets =
                    targets;
                if (targets.Count > 1)
                {
                    using (var selection =
                        new VisualComponentsProcessSelectionDialog(targets))
                    {
                        if (selection.ShowDialog(this) != DialogResult.OK)
                        {
                            SetOperationStatus(
                                "已取消选择，没有结束 VC 后台进程。",
                                true);
                            return;
                        }
                        selectedTargets = selection.SelectedTargets;
                    }
                    if (selectedTargets.Count == 0)
                    {
                        SetOperationStatus(
                            "没有选择要结束的 VC 后台进程。",
                            true);
                        return;
                    }
                }

                var expectedSessionId = Process.GetCurrentProcess().SessionId;
                var includesAnotherSession = selectedTargets.Any(item =>
                    item.SessionId != expectedSessionId);
                var targetLines = string.Join(
                    Environment.NewLine,
                    selectedTargets.Select(item =>
                    {
                        var session = item.SessionId == expectedSessionId
                            ? "当前会话 " + item.SessionId
                            : "其他会话 " + item.SessionId +
                                "（可能仍在使用）";
                        var memory = item.WorkingSetBytes > 0
                            ? string.Format(
                                "约 {0:0.0} MB",
                                item.WorkingSetBytes / 1024D / 1024D)
                            : "内存未知";
                        return string.Format(
                            "• VisualComponents.Engine · PID {0} · {1} · {2}",
                            item.ProcessId,
                            session,
                            memory);
                    }));
                var confirmation = ToolboxMessageDialog.Confirm(
                    this,
                    "确认结束 VC 后台进程",
                    "请仅在 VC 工程已经保存并正常关闭后使用。" +
                    Environment.NewLine +
                    "将尝试强制结束以下 VC Engine 实例；任何未保存状态都会永久丢失：" +
                    Environment.NewLine + Environment.NewLine +
                    targetLines + Environment.NewLine + Environment.NewLine +
                    (includesAnotherSession
                        ? "其中包含其他 Windows 会话中的实例，可能仍在使用；请确认对应会话已不再使用 VC。" +
                            Environment.NewLine
                        : string.Empty) +
                    "结束前会再次核对 Windows 用户、精确名称、安装路径和启动时间；任一不匹配都会拒绝。" +
                    Environment.NewLine +
                    "确定要继续吗？",
                    "确认结束",
                    "取消",
                    true);
                if (!confirmation)
                {
                    SetOperationStatus(
                        "已取消结束 VC 后台进程，没有执行任何操作。",
                        true);
                    return;
                }

                var targetSpecification = VisualComponentsProcessControl
                    .SerializeTargetSpecification(selectedTargets);
                stopVisualComponentsButton.Text = "正在结束……";
                SetOperationProgressStatus("正在结束 VC 后台进程……");

                if (selectedTargets.Count == 1)
                {
                    var localStop = await Task.Run(() => service
                        .ForceStopVisualComponentsEngineProcesses(
                            selectedTargets,
                            expectedSessionId));
                    if (IsDisposed || Disposing)
                    {
                        return;
                    }
                    var localResult = localStop.ToOperationResult();
                    if (localResult.Success)
                    {
                        ToolboxAuditLog.Record(
                            "process",
                            "force-stop-vc-engine",
                            localResult,
                            null);
                        refreshMessage =
                            "已复查：所选 VC Engine 实例已结束。";
                        refreshMessageSuccess = true;
                        SetOperationStatus(localResult.Message, true);
                        return;
                    }
                }

                SetOperationProgressStatus(
                    "需要管理员权限，正在请求 Windows 确认……");
                authorizationPath = VisualComponentsEngineStopAuthorization
                    .Create(
                        targetSpecification,
                        expectedSessionId,
                        service.Paths.SimInstallRoot);
                var startInfo = Program
                    .CreateElevatedVisualComponentsStopStartInfo(
                        service.Paths,
                        selectedTargets,
                        expectedSessionId,
                        authorizationPath);
                var exitCode = await Task.Run(delegate
                {
                    using (var elevatedProcess = Process.Start(startInfo))
                    {
                        if (elevatedProcess == null)
                        {
                            return -1;
                        }
                        if (!elevatedProcess.WaitForExit(90000))
                        {
                            return -2;
                        }
                        return elevatedProcess.ExitCode;
                    }
                });
                if (IsDisposed || Disposing)
                {
                    return;
                }
                if (exitCode == 0)
                {
                    refreshMessage =
                        "已复查：所选 VC Engine 实例已结束。";
                    refreshMessageSuccess = true;
                    SetOperationProgressStatus(
                        "结束请求已完成，正在复查状态……");
                }
                else
                {
                    refreshMessage =
                        GetVisualComponentsStopFailureMessage(exitCode);
                    refreshMessageSuccess = false;
                    SetOperationStatus(refreshMessage, false);
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (!IsDisposed && !Disposing)
                {
                    refreshMessage = ex.NativeErrorCode == 1223
                        ? "已取消管理员确认，没有结束 VC 后台进程。"
                        : "无法启动管理员进程，VC 后台进程保持不变。";
                    refreshMessageSuccess = false;
                    SetOperationStatus(refreshMessage, false);
                }
            }
            catch (Exception)
            {
                if (!IsDisposed && !Disposing)
                {
                    refreshMessage =
                        "结束 VC 后台进程时发生错误，未确认结束的实例保持不变。";
                    refreshMessageSuccess = false;
                    SetOperationStatus(refreshMessage, false);
                }
            }
            finally
            {
                VisualComponentsEngineStopAuthorization.TryDelete(
                    authorizationPath);
                visualComponentsStopRunning = false;
                if (!IsDisposed && !Disposing)
                {
                    stopVisualComponentsButton.Text = "结束 VC 后台进程";
                    stopVisualComponentsButton.Enabled = false;
                    RefreshStatus(
                        refreshMessage,
                        refreshMessageSuccess);
                }
            }
        }

        private static string GetVisualComponentsStopFailureMessage(
            int exitCode)
        {
            switch (exitCode)
            {
                case 8:
                    return "未全部完成：一次性管理员授权无效或已过期，未访问目标进程。";
                case 2:
                    return "未全部完成：Windows 结束请求失败或等待退出超时，正在复查剩余进程。";
                case 21:
                    return "未全部完成：至少一个 Engine 不属于已安装的 iiQWorks.Sim、KUKA.Sim 或 Visual Components 官方目录。";
                case 22:
                    return "未全部完成：至少一个 Engine 的安装路径无法读取，安全校验保持拒绝。";
                case 23:
                    return "未全部完成：至少一个 Engine 的 Windows 用户无法确认，安全校验保持拒绝。";
                case 24:
                    return "未全部完成：至少一个进程的名称、会话或启动时间已经变化，未对可能复用的进程执行结束。";
                case 25:
                    return "未全部完成：调用会话、目标参数或官方安装目录校验失败。";
                case 26:
                    return "未全部完成：Windows 无法读取至少一个目标的进程状态，安全校验保持拒绝。";
                case -2:
                    return "未全部完成：管理员进程等待超时，正在复查剩余进程。";
                case -1:
                    return "未全部完成：无法启动管理员进程，目标保持不变。";
                default:
                    return "结束请求未完全成功，正在复查剩余进程；安全校验未通过的目标保持不变。";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                actionToolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (configurationWorkbenchBusy &&
                e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                ToolboxMessageDialog.ShowInformation(
                    this,
                    "操作尚未完成",
                    "资源操作正在进行，请等待下载、入库或配置写入完成后再关闭工具箱。");
                return;
            }
            if (visualComponentsStopRunning &&
                e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                ToolboxMessageDialog.ShowInformation(
                    this,
                    "操作尚未完成",
                    "VC 进程结束操作正在进行，请等待状态复查完成后再关闭工具箱。");
                return;
            }

            base.OnFormClosing(e);
        }

        private void SetOperationProgressStatus(string message)
        {
            operationStatusLabel.Text = message;
            operationStatusLabel.ForeColor = WarningColor;
        }

        private void SetOperationStatus(string message, bool success)
        {
            operationStatusLabel.Text = message;
            operationStatusLabel.ForeColor = success ? SuccessColor : WarningColor;
            ToolboxAuditLog.Write(
                "ui",
                "operation-status",
                success,
                message);
        }

        private static Panel CreateCard()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = CardColor,
                BorderStyle = BorderStyle.None,
            };
        }

        private static void AddCardHeader(
            Control card,
            string title,
            string subtitle)
        {
            var titleLabel = NewLabel(title, 12F, FontStyle.Bold, TextColor);
            titleLabel.Location = new Point(22, 19);
            titleLabel.AutoSize = true;
            card.Controls.Add(titleLabel);

            var subtitleLabel = NewLabel(
                subtitle, 8.4F, FontStyle.Regular, MutedColor);
            subtitleLabel.Location = new Point(22, 69);
            subtitleLabel.MaximumSize = new Size(620, 38);
            subtitleLabel.AutoSize = true;
            subtitleLabel.Visible = !string.IsNullOrWhiteSpace(subtitle);
            card.Controls.Add(subtitleLabel);
        }

        private static Label NewLabel(
            string text,
            float size,
            FontStyle style,
            Color color)
        {
            return new Label
            {
                Text = text,
                Font = new Font("Microsoft YaHei UI", size, style),
                ForeColor = color,
                BackColor = Color.Transparent,
            };
        }

        private static Label CreateBadge(string text, Color accent)
        {
            return new Label
            {
                Text = text,
                AutoSize = false,
                Size = new Size(172, 26),
                BackColor = Color.FromArgb(49, 35, 28),
                ForeColor = accent,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Padding = new Padding(6, 0, 6, 0),
                AutoEllipsis = true,
            };
        }

        private static Button CreateButton(string text, bool primary)
        {
            return ToolboxTheme.CreateButton(text, primary);
        }

        private static Icon LoadApplicationIcon()
        {
            // Keep the desktop/shortcut asset unchanged, but use a dedicated
            // small-frame rendering in the title bar. Scaling the full-size
            // gear down to 16 px made its white body look like a flag.
            return CreateToolboxIcon();
        }

        private static Icon CreateToolboxIcon()
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var brush = new SolidBrush(AccentColor))
            using (var gearBrush = new SolidBrush(Color.White))
            using (var centerBrush = new SolidBrush(AccentColor))
            {
                graphics.SmoothingMode =
                    System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.Clear(AccentColor);
                graphics.FillRectangle(brush, 0, 0, 32, 32);

                var points = new List<PointF>();
                for (var tooth = 0; tooth < 8; tooth++)
                {
                    var centerAngle = (-90D + (tooth * 45D)) *
                        Math.PI / 180D;
                    var offsets = new[] { -18D, -12D, 12D, 18D };
                    var radii = new[] { 5.9D, 8.2D, 8.2D, 5.9D };
                    for (var part = 0; part < offsets.Length; part++)
                    {
                        var angle = centerAngle +
                            (offsets[part] * Math.PI / 180D);
                        points.Add(new PointF(
                            (float)(16D + (Math.Cos(angle) * radii[part])),
                            (float)(16D + (Math.Sin(angle) * radii[part]))));
                    }
                }

                graphics.FillPolygon(gearBrush, points.ToArray());
                graphics.FillEllipse(centerBrush, 14.4F, 14.4F, 3.2F, 3.2F);
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }
    }
}
