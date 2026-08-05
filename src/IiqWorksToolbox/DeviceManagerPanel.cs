using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class DeviceManagerPanel : UserControl
    {
        private sealed class CapabilityEntry
        {
            internal string Area { get; set; }
            internal string Capability { get; set; }
            internal string Risk { get; set; }
            internal string State { get; set; }
            internal string Note { get; set; }
        }

        private sealed class ControllerInstanceChoice
        {
            internal DeviceManagerControllerInstance Instance { get; set; }
            internal string Label { get; set; }

            public override string ToString()
            {
                return Label ?? string.Empty;
            }
        }

        private readonly DeviceManagerService service;
        private readonly DeviceManagerSelectionState selectionState;
        private readonly Action<string, bool> report;
        private readonly Label installStateLabel;
        private readonly Label trayStateLabel;
        private readonly Label pathLabel;
        private readonly Label connectionStepLabel;
        private readonly DarkComboBox addressBox;
        private readonly DarkComboBox controllerInstanceBox;
        private readonly DarkComboBox usernameBox;
        private readonly TextBox passwordBox;
        private readonly Button openConsoleButton;
        private readonly Button discoverButton;
        private readonly Button loadInstancesButton;
        private readonly Button loadUsersButton;
        private readonly DarkTabControl sections;
        private readonly TableLayoutPanel rootLayout;
        private readonly TableLayoutPanel connectionLayout;
        private TextBox overviewOutput;
        private TextBox reportOutput;
        private TextBox storageBox;
        private TextBox reportInstanceBox;
        private TextBox reportNamesBox;
        private TextBox destinationBox;
        private CheckBox performanceLogsBox;
        private CheckBox dumpsBox;
        private DataGridView capabilityGrid;
        private readonly List<Button> actionButtons;
        private Button queryInstancesButton;
        private Button realtimeButton;
        private Button showReportsButton;
        private Button createReportButton;
        private Button downloadReportsButton;
        private DeviceManagerStatus currentStatus;
        private bool busy;
        private bool updatingSelectionControls;

        internal bool LayoutStableForProbe
        {
            get
            {
                return rootLayout != null &&
                    rootLayout.ClientSize.Width > 0 &&
                    installStateLabel.Height >= installStateLabel.Font.Height &&
                    trayStateLabel.Height >= trayStateLabel.Font.Height &&
                    connectionStepLabel.Height >=
                        connectionStepLabel.Font.Height &&
                    openConsoleButton.Height >=
                        openConsoleButton.Font.Height + 8 &&
                    loadInstancesButton.Height >=
                        loadInstancesButton.Font.Height + 6;
            }
        }

        internal bool ReportActionsVisibleForProbe
        {
            get
            {
                return createReportButton != null &&
                    createReportButton.Parent != null &&
                    createReportButton.Visible &&
                    createReportButton.Bounds.Bottom <=
                        createReportButton.Parent.ClientSize.Height &&
                    createReportButton.Parent.Parent != null &&
                    createReportButton.Parent.Bounds.Bottom <=
                        createReportButton.Parent.Parent.ClientSize.Height &&
                    reportOutput != null &&
                    reportOutput.ClientSize.Height >= 16;
            }
        }

        internal DeviceManagerPanel(Action<string, bool> report)
        {
            this.report = report;
            service = new DeviceManagerService();
            selectionState = new DeviceManagerSelectionState();
            actionButtons = new List<Button>();

            Dock = DockStyle.Fill;
            BackColor = ToolboxTheme.Window;
            Padding = new Padding(0);

            rootLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = ToolboxTheme.Window,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(0),
                Margin = new Padding(0),
            };
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 184));
            rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(rootLayout);

            var header = NewPanel(ToolboxTheme.Card);
            header.Padding = new Padding(0);
            rootLayout.Controls.Add(header, 0, 0);

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 3,
                RowCount = 2,
                Padding = new Padding(20, 10, 20, 9),
                Margin = Padding.Empty,
            };
            headerLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            headerLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 150F));
            headerLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 122F));
            headerLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 30F));
            headerLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            header.Controls.Add(headerLayout);

            var title = NewLabel(
                "KUKA.DeviceManager 设备诊断",
                11F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            title.Dock = DockStyle.Fill;
            title.AutoEllipsis = true;
            title.TextAlign = ContentAlignment.MiddleLeft;
            title.Margin = Padding.Empty;
            headerLayout.Controls.Add(title, 0, 0);

            var statusLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            statusLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 60F));
            statusLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 40F));
            headerLayout.Controls.Add(statusLayout, 0, 1);

            installStateLabel = NewLabel(
                "正在检测官方控制台…",
                8.4F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            installStateLabel.Dock = DockStyle.Fill;
            installStateLabel.AutoEllipsis = true;
            installStateLabel.TextAlign = ContentAlignment.MiddleLeft;
            installStateLabel.Margin = Padding.Empty;
            statusLayout.Controls.Add(installStateLabel, 0, 0);

            trayStateLabel = NewLabel(
                string.Empty,
                8.4F,
                FontStyle.Bold,
                ToolboxTheme.Muted);
            trayStateLabel.Dock = DockStyle.Fill;
            trayStateLabel.AutoEllipsis = true;
            trayStateLabel.TextAlign = ContentAlignment.MiddleLeft;
            trayStateLabel.Margin = Padding.Empty;
            statusLayout.Controls.Add(trayStateLabel, 1, 0);

            openConsoleButton = NewButton("打开官方控制台", false);
            openConsoleButton.Dock = DockStyle.Fill;
            openConsoleButton.Margin = new Padding(0, 4, 10, 4);
            openConsoleButton.Click += delegate
            {
                var result = service.OpenOfficialConsole();
                Report(result.Message, result.Success);
                RefreshStatus();
            };
            headerLayout.Controls.Add(openConsoleButton, 1, 0);
            headerLayout.SetRowSpan(openConsoleButton, 2);

            var refreshButton = NewButton("刷新状态", true);
            refreshButton.Dock = DockStyle.Fill;
            refreshButton.Margin = new Padding(0, 4, 0, 4);
            refreshButton.Click += delegate { RefreshStatus(); };
            headerLayout.Controls.Add(refreshButton, 2, 0);
            headerLayout.SetRowSpan(refreshButton, 2);

            var connectionCard = NewPanel(ToolboxTheme.Card);
            connectionCard.Padding = new Padding(0);
            rootLayout.Controls.Add(connectionCard, 0, 1);

            connectionLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(20, 8, 20, 8),
                Margin = new Padding(0),
            };
            connectionLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            connectionLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 26F));
            connectionLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 40F));
            connectionLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 40F));
            connectionLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 28F));
            connectionLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            connectionCard.Controls.Add(connectionLayout);

            var connectionTitle = NewLabel(
                "目标设备连接",
                9.2F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            connectionTitle.Dock = DockStyle.Fill;
            connectionTitle.TextAlign = ContentAlignment.MiddleLeft;
            connectionLayout.Controls.Add(connectionTitle, 0, 0);

            var targetRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 6,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 60F));
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 35F));
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 112F));
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 60F));
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 65F));
            targetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 112F));
            connectionLayout.Controls.Add(targetRow, 0, 1);

            var addressLabel = NewFieldLabel("地址", Point.Empty);
            addressLabel.Dock = DockStyle.Fill;
            addressLabel.TextAlign = ContentAlignment.MiddleLeft;
            targetRow.Controls.Add(addressLabel, 0, 0);

            addressBox = NewSelectionCombo();
            addressBox.Dock = DockStyle.Fill;
            addressBox.Margin = new Padding(0, 4, 8, 4);
            targetRow.Controls.Add(addressBox, 1, 0);

            discoverButton = NewButton("搜索设备", false);
            discoverButton.Dock = DockStyle.Fill;
            discoverButton.Margin = new Padding(0, 3, 8, 3);
            discoverButton.Click += delegate { DiscoverDevices(true); };
            targetRow.Controls.Add(discoverButton, 2, 0);

            var instanceLabel = NewFieldLabel("实例", Point.Empty);
            instanceLabel.Dock = DockStyle.Fill;
            instanceLabel.TextAlign = ContentAlignment.MiddleLeft;
            targetRow.Controls.Add(instanceLabel, 3, 0);

            controllerInstanceBox = NewSelectionCombo();
            controllerInstanceBox.Dock = DockStyle.Fill;
            controllerInstanceBox.Margin = new Padding(0, 4, 8, 4);
            targetRow.Controls.Add(controllerInstanceBox, 4, 0);

            loadInstancesButton = NewButton("读取实例", false);
            loadInstancesButton.Dock = DockStyle.Fill;
            loadInstancesButton.Margin = new Padding(0, 3, 0, 3);
            loadInstancesButton.Click += async delegate
            {
                await LoadInstancesAsync();
            };
            targetRow.Controls.Add(loadInstancesButton, 5, 0);

            var credentialRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            credentialRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 60F));
            credentialRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 38F));
            credentialRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 86F));
            credentialRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 62F));
            credentialRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 112F));
            connectionLayout.Controls.Add(credentialRow, 0, 2);

            var usernameLabel = NewFieldLabel("用户名", Point.Empty);
            usernameLabel.Dock = DockStyle.Fill;
            usernameLabel.TextAlign = ContentAlignment.MiddleLeft;
            credentialRow.Controls.Add(usernameLabel, 0, 0);

            usernameBox = NewUsernameCombo();
            usernameBox.Dock = DockStyle.Fill;
            usernameBox.Margin = new Padding(0, 4, 8, 4);
            PopulateUsernameCandidates(null);
            credentialRow.Controls.Add(usernameBox, 1, 0);

            var passwordLabel = NewFieldLabel("设备密码", Point.Empty);
            passwordLabel.Dock = DockStyle.Fill;
            passwordLabel.TextAlign = ContentAlignment.MiddleLeft;
            credentialRow.Controls.Add(passwordLabel, 2, 0);

            passwordBox = NewInput(string.Empty);
            passwordBox.Dock = DockStyle.Fill;
            passwordBox.Margin = new Padding(0, 4, 8, 4);
            passwordBox.UseSystemPasswordChar = true;
            credentialRow.Controls.Add(passwordBox, 3, 0);

            loadUsersButton = NewButton("验证登录", false);
            loadUsersButton.Dock = DockStyle.Fill;
            loadUsersButton.Margin = new Padding(0, 3, 0, 3);
            loadUsersButton.Click += async delegate
            {
                await LoadUsersAsync();
            };
            credentialRow.Controls.Add(loadUsersButton, 4, 0);

            connectionStepLabel = NewLabel(
                "选择主机 → 读取实例 → 输入凭据 → 验证",
                8.2F,
                FontStyle.Bold,
                ToolboxTheme.Accent);
            connectionStepLabel.Dock = DockStyle.Fill;
            connectionStepLabel.AutoEllipsis = true;
            connectionStepLabel.TextAlign = ContentAlignment.MiddleLeft;
            connectionLayout.Controls.Add(connectionStepLabel, 0, 3);

            var connectionFooter = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            connectionFooter.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 68F));
            connectionFooter.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 32F));
            connectionLayout.Controls.Add(connectionFooter, 0, 4);

            var connectionHint = NewLabel(
                "组账号使用精确小写名（administrator / operator）；连接信息只保留在当前窗口内。",
                8F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            connectionHint.Dock = DockStyle.Fill;
            connectionHint.AutoEllipsis = true;
            connectionHint.TextAlign = ContentAlignment.MiddleLeft;
            connectionHint.Margin = new Padding(0, 0, 8, 0);
            connectionFooter.Controls.Add(connectionHint, 0, 0);

            pathLabel = NewLabel(
                string.Empty,
                8F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            pathLabel.Dock = DockStyle.Fill;
            pathLabel.AutoEllipsis = true;
            pathLabel.TextAlign = ContentAlignment.MiddleRight;
            connectionFooter.Controls.Add(pathLabel, 1, 0);

            addressBox.SelectedIndexChanged += delegate
            {
                if (updatingSelectionControls)
                {
                    return;
                }
                selectionState.SelectHost(SelectedControllerHost());
                ClearInstancesAndDownstream();
                UpdateConnectionControlState();
            };
            controllerInstanceBox.SelectedIndexChanged += delegate
            {
                if (updatingSelectionControls)
                {
                    return;
                }
                if (!selectionState.SelectInstance(
                    SelectedControllerInstance()))
                {
                    selectionState.SelectInstance(null);
                }
                ClearUsersAndSecret();
                UpdateReportInstanceSummary();
                UpdateConnectionControlState();
            };
            usernameBox.TextChanged += delegate
            {
                if (updatingSelectionControls)
                {
                    return;
                }
                selectionState.SelectUser(null);
                updatingSelectionControls = true;
                try
                {
                    passwordBox.Clear();
                }
                finally
                {
                    updatingSelectionControls = false;
                }
                UpdateConnectionControlState();
            };
            passwordBox.TextChanged += delegate
            {
                if (updatingSelectionControls)
                {
                    return;
                }
                selectionState.SelectUser(null);
                UpdateConnectionControlState();
            };

            sections = new DarkTabControl(
                ToolboxTheme.Window,
                ToolboxTheme.Surface,
                ToolboxTheme.Card,
                ToolboxTheme.Text,
                ToolboxTheme.Muted,
                ToolboxTheme.Accent)
            {
                Dock = DockStyle.Fill,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                ItemSize = new Size(174, 38),
                Padding = new Point(18, 6),
            };
            rootLayout.Controls.Add(sections, 0, 2);

            var overviewTab = NewTab("设备概览");
            var reportsTab = NewTab("诊断报告");
            var capabilitiesTab = NewTab("功能与风险");
            sections.TabPages.Add(overviewTab);
            sections.TabPages.Add(reportsTab);
            sections.TabPages.Add(capabilitiesTab);

            overviewOutput = BuildOverviewPage(overviewTab);
            reportOutput = BuildReportsPage(reportsTab);
            capabilityGrid = BuildCapabilitiesPage(capabilitiesTab);

            RefreshStatus();
            DiscoverDevices(false);
            LoadCapabilities();
            Resize += delegate { UpdateResponsiveLayout(); };
            UpdateResponsiveLayout();
        }

        internal void ShowSection(int index)
        {
            if (index < 0 || index >= sections.TabPages.Count)
            {
                index = 0;
            }
            sections.SelectedIndex = index;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                passwordBox.Clear();
            }
            base.Dispose(disposing);
        }

        private TextBox BuildOverviewPage(TabPage page)
        {
            var layout = NewPageLayout(3);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(layout);

            var intro = NewPanel(ToolboxTheme.Card);
            intro.Padding = new Padding(20, 10, 20, 8);
            layout.Controls.Add(intro, 0, 0);

            var heading = NewLabel(
                "实例与实时状态",
                10F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            heading.Location = new Point(20, 10);
            heading.AutoSize = true;
            intro.Controls.Add(heading);

            var text = NewLabel(
                "只读查询，不会启动、停止、删除或修改控制器实例。",
                8.3F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            text.Location = new Point(20, 38);
            text.AutoSize = true;
            intro.Controls.Add(text);

            var actions = NewPanel(ToolboxTheme.Window);
            actions.Padding = new Padding(0, 4, 0, 4);
            layout.Controls.Add(actions, 0, 1);

            queryInstancesButton = NewButton("读取实例列表", true);
            queryInstancesButton.Location = new Point(0, 4);
            queryInstancesButton.Size = new Size(148, 36);
            queryInstancesButton.Click += async delegate
            {
                await LoadInstancesAsync();
            };
            actions.Controls.Add(queryInstancesButton);
            actionButtons.Add(queryInstancesButton);

            realtimeButton = NewButton("读取实时实例", false);
            realtimeButton.Location = new Point(158, 4);
            realtimeButton.Size = new Size(148, 36);
            realtimeButton.Click += async delegate
            {
                await RunOverviewCommandAsync(true);
            };
            actions.Controls.Add(realtimeButton);
            actionButtons.Add(realtimeButton);

            var clearButton = NewButton("清空输出", false);
            clearButton.Location = new Point(316, 4);
            clearButton.Size = new Size(112, 36);
            clearButton.Click += delegate { overviewOutput.Clear(); };
            actions.Controls.Add(clearButton);

            var output = NewOutput();
            output.Text =
                "点击“读取实例列表”查看本机或目标设备中的控制器实例。\r\n" +
                "工具箱通过 kdmc.exe 的正式命令行接口读取，不模拟键盘或鼠标。";
            layout.Controls.Add(output, 0, 2);
            return output;
        }

        private TextBox BuildReportsPage(TabPage page)
        {
            var layout = NewPageLayout(3);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(layout);

            var formCard = NewPanel(ToolboxTheme.Card);
            formCard.Padding = new Padding(0);
            layout.Controls.Add(formCard, 0, 0);

            var formLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(20, 7, 20, 7),
                Margin = new Padding(0),
            };
            formLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            formLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 24F));
            formLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 30F));
            formLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 30F));
            formLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            formCard.Controls.Add(formLayout);

            var heading = NewLabel(
                "创建、读取和下载诊断报告",
                10F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            heading.Dock = DockStyle.Fill;
            heading.TextAlign = ContentAlignment.MiddleLeft;
            formLayout.Controls.Add(heading, 0, 0);

            var reportTargetRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 6,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 72F));
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 25F));
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 86F));
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 43F));
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 72F));
            reportTargetRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 32F));
            formLayout.Controls.Add(reportTargetRow, 0, 1);

            var storageLabel = NewFieldLabel("存储区", Point.Empty);
            storageLabel.Dock = DockStyle.Fill;
            storageLabel.TextAlign = ContentAlignment.MiddleLeft;
            reportTargetRow.Controls.Add(storageLabel, 0, 0);

            storageBox = NewInput("KUKA-DATA");
            storageBox.Dock = DockStyle.Fill;
            storageBox.Margin = new Padding(0, 4, 8, 4);
            reportTargetRow.Controls.Add(storageBox, 1, 0);

            var selectedInstanceLabel = NewFieldLabel(
                "所选实例",
                Point.Empty);
            selectedInstanceLabel.Dock = DockStyle.Fill;
            selectedInstanceLabel.TextAlign = ContentAlignment.MiddleLeft;
            reportTargetRow.Controls.Add(selectedInstanceLabel, 2, 0);

            reportInstanceBox = NewInput(string.Empty);
            reportInstanceBox.Dock = DockStyle.Fill;
            reportInstanceBox.Margin = new Padding(0, 4, 8, 4);
            reportInstanceBox.ReadOnly = true;
            reportTargetRow.Controls.Add(reportInstanceBox, 3, 0);

            var reportNameLabel = NewFieldLabel("报告名", Point.Empty);
            reportNameLabel.Dock = DockStyle.Fill;
            reportNameLabel.TextAlign = ContentAlignment.MiddleLeft;
            reportTargetRow.Controls.Add(reportNameLabel, 4, 0);

            reportNamesBox = NewInput(string.Empty);
            reportNamesBox.Dock = DockStyle.Fill;
            reportNamesBox.Margin = new Padding(0, 4, 0, 4);
            reportTargetRow.Controls.Add(reportNamesBox, 5, 0);

            var destinationRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 4,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            destinationRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 72F));
            destinationRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            destinationRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 112F));
            destinationRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 112F));
            formLayout.Controls.Add(destinationRow, 0, 2);

            var destinationLabel = NewFieldLabel("保存目录", Point.Empty);
            destinationLabel.Dock = DockStyle.Fill;
            destinationLabel.TextAlign = ContentAlignment.MiddleLeft;
            destinationRow.Controls.Add(destinationLabel, 0, 0);

            destinationBox = NewInput(service.DefaultDownloadDirectory());
            destinationBox.Dock = DockStyle.Fill;
            destinationBox.Margin = new Padding(0, 4, 8, 4);
            destinationRow.Controls.Add(destinationBox, 1, 0);

            var browseButton = NewButton("选择目录", false);
            browseButton.Dock = DockStyle.Fill;
            browseButton.Margin = new Padding(0, 3, 8, 3);
            browseButton.Click += delegate { ChooseDestination(); };
            destinationRow.Controls.Add(browseButton, 2, 0);

            var openFolderButton = NewButton("打开目录", false);
            openFolderButton.Dock = DockStyle.Fill;
            openFolderButton.Margin = new Padding(0, 3, 0, 3);
            openFolderButton.Click += delegate { OpenDestination(); };
            destinationRow.Controls.Add(openFolderButton, 3, 0);

            var reportOptionsRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 3,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            reportOptionsRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 150F));
            reportOptionsRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 150F));
            reportOptionsRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            formLayout.Controls.Add(reportOptionsRow, 0, 3);

            performanceLogsBox = NewCheckBox("包含性能日志");
            performanceLogsBox.Dock = DockStyle.Fill;
            performanceLogsBox.Margin = new Padding(0);
            reportOptionsRow.Controls.Add(performanceLogsBox, 0, 0);

            dumpsBox = NewCheckBox("包含转储文件");
            dumpsBox.Dock = DockStyle.Fill;
            dumpsBox.Margin = new Padding(0);
            reportOptionsRow.Controls.Add(dumpsBox, 1, 0);

            var hint = NewLabel(
                "登录实例后可创建或下载诊断报告。",
                8F,
                FontStyle.Regular,
                Color.FromArgb(245, 190, 67));
            hint.Dock = DockStyle.Fill;
            hint.AutoEllipsis = true;
            hint.TextAlign = ContentAlignment.MiddleRight;
            reportOptionsRow.Controls.Add(hint, 2, 0);

            var actions = NewPanel(ToolboxTheme.Window);
            actions.Padding = new Padding(0, 4, 0, 4);
            layout.Controls.Add(actions, 0, 1);

            showReportsButton = NewButton("读取报告列表", false);
            showReportsButton.Location = new Point(0, 4);
            showReportsButton.Size = new Size(148, 34);
            showReportsButton.Click += async delegate
            {
                await ShowReportsAsync();
            };
            actions.Controls.Add(showReportsButton);
            actionButtons.Add(showReportsButton);

            createReportButton = NewButton("创建并下载诊断包", true);
            createReportButton.Location = new Point(158, 4);
            createReportButton.Size = new Size(184, 34);
            createReportButton.Click += async delegate
            {
                await CreateReportAsync();
            };
            actions.Controls.Add(createReportButton);
            actionButtons.Add(createReportButton);

            downloadReportsButton = NewButton("下载指定报告", false);
            downloadReportsButton.Location = new Point(352, 4);
            downloadReportsButton.Size = new Size(158, 34);
            downloadReportsButton.Click += async delegate
            {
                await DownloadReportsAsync();
            };
            actions.Controls.Add(downloadReportsButton);
            actionButtons.Add(downloadReportsButton);

            var clearButton = NewButton("清空输出", false);
            clearButton.Location = new Point(520, 4);
            clearButton.Size = new Size(112, 34);
            clearButton.Click += delegate { reportOutput.Clear(); };
            actions.Controls.Add(clearButton);

            var output = NewOutput();
            output.Text =
                "先完成上方实例登录，再读取、创建或下载诊断报告。\r\n" +
                "用户名和密码仅保留在当前窗口，不写入日志。";
            layout.Controls.Add(output, 0, 2);
            return output;
        }

        private DataGridView BuildCapabilitiesPage(TabPage page)
        {
            var layout = NewPageLayout(2);
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(layout);

            var header = NewPanel(ToolboxTheme.Card);
            header.Padding = new Padding(20, 10, 20, 8);
            layout.Controls.Add(header, 0, 0);

            var heading = NewLabel(
                "控制台能力清单与接入边界",
                10F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            heading.Location = new Point(20, 10);
            heading.AutoSize = true;
            header.Controls.Add(heading);

            var hint = NewLabel(
                "绿色只读能力可直接使用；橙色能力需安全确认；红色能力不会做成无保护的一键按钮。",
                8.3F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            hint.Location = new Point(20, 40);
            hint.AutoSize = true;
            header.Controls.Add(hint);

            var grid = NewGrid();
            grid.Columns.Add(NewTextColumn(
                "Area",
                "模块",
                150));
            grid.Columns.Add(NewTextColumn(
                "Capability",
                "能力",
                265));
            grid.Columns.Add(NewTextColumn(
                "Risk",
                "风险",
                110));
            grid.Columns.Add(NewTextColumn(
                "State",
                "接入状态",
                130));
            var noteColumn = NewTextColumn(
                "Note",
                "说明",
                460);
            noteColumn.AutoSizeMode =
                DataGridViewAutoSizeColumnMode.Fill;
            grid.Columns.Add(noteColumn);
            grid.CellFormatting += CapabilityGridCellFormatting;
            layout.Controls.Add(grid, 0, 1);
            return grid;
        }

        private async Task LoadInstancesAsync()
        {
            if (busy || !EnsureDependencyAvailable())
            {
                return;
            }

            var requestedHost = SelectedControllerHost();
            if (requestedHost == null)
            {
                Report(
                    "请先从 Controller Manager 主机列表中选择目标。",
                    false);
                return;
            }
            if (!selectionState.IsCurrentHost(requestedHost))
            {
                selectionState.SelectHost(requestedHost);
            }
            ClearInstancesAndDownstream();
            SetBusy(true, "正在读取控制器实例…");
            var shouldOpenInstances = false;
            try
            {
                var result = await service.QueryControllerInstancesAsync(
                    requestedHost);
                if (IsDisposed || Disposing ||
                    !selectionState.IsCurrentHost(requestedHost))
                {
                    return;
                }

                updatingSelectionControls = true;
                try
                {
                    controllerInstanceBox.Items.Clear();
                    if (result.Success)
                    {
                        var ordinal = 1;
                        foreach (var instance in result.Instances)
                        {
                            controllerInstanceBox.Items.Add(
                                new ControllerInstanceChoice
                                {
                                    Instance = instance,
                                    Label = BuildControllerChoiceLabel(
                                        instance,
                                        ordinal++),
                                });
                        }
                    }
                    controllerInstanceBox.SelectedIndex = -1;
                    shouldOpenInstances = result.Success &&
                        result.Instances.Count > 0;
                }
                finally
                {
                    updatingSelectionControls = false;
                }
                SetControllerQueryOutput(overviewOutput, result);
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                {
                    SetBusy(false, null);
                }
            }
            if (shouldOpenInstances)
            {
                controllerInstanceBox.DroppedDown = true;
            }
        }

        private async Task RunOverviewCommandAsync(bool realtime)
        {
            if (busy || !EnsureDependencyAvailable())
            {
                return;
            }

            var connection = realtime ? CreateConnection() : null;
            var host = realtime ? null : SelectedControllerHost();
            if (!realtime && host == null)
            {
                Report(
                    "请先从 Controller Manager 主机列表中选择目标。",
                    false);
                return;
            }
            SetBusy(true, realtime
                ? "正在读取实时实例…"
                : "正在读取控制器实例…");
            try
            {
                if (realtime)
                {
                    SetCommandOutput(
                        overviewOutput,
                        await service.QueryRealtimeAsync(connection));
                }
                else
                {
                    SetControllerQueryOutput(
                        overviewOutput,
                        await service.QueryControllerInstancesAsync(host));
                }
            }
            finally
            {
                if (connection != null)
                {
                    connection.ClearSecret();
                }
                SetBusy(false, null);
            }
        }

        private async Task ShowReportsAsync()
        {
            if (busy || !EnsureDependencyAvailable())
            {
                return;
            }

            var connection = CreateConnection();
            SetBusy(true, "正在读取诊断报告列表…");
            try
            {
                var result = await service.ShowReportsAsync(connection);
                SetCommandOutput(reportOutput, result);
            }
            finally
            {
                connection.ClearSecret();
                SetBusy(false, null);
            }
        }

        private async Task CreateReportAsync()
        {
            if (busy ||
                !EnsureDependencyAvailable() ||
                !ValidateCreateReportTarget() ||
                !ValidateDestination())
            {
                return;
            }

            var request = CreateReportRequest();
            SetBusy(true, "正在创建并下载诊断包，这可能需要几分钟…");
            try
            {
                var result = await service.CreateReportAsync(request);
                SetCommandOutput(reportOutput, result);
                if (result.Success)
                {
                    Report(
                        "诊断包创建完成，已保存到所选目录。",
                        true);
                }
            }
            finally
            {
                request.Connection.ClearSecret();
                SetBusy(false, null);
            }
        }

        private async Task DownloadReportsAsync()
        {
            if (busy ||
                !EnsureDependencyAvailable())
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(reportNamesBox.Text))
            {
                Report("请先填写要下载的报告名。", false);
                return;
            }
            if (!ValidateDestination())
            {
                return;
            }

            var request = CreateReportRequest();
            SetBusy(true, "正在下载指定诊断报告…");
            try
            {
                var result = await service.DownloadReportsAsync(request);
                SetCommandOutput(reportOutput, result);
                if (result.Success)
                {
                    Report(
                        "诊断报告下载完成，已保存到所选目录。",
                        true);
                }
            }
            finally
            {
                request.Connection.ClearSecret();
                SetBusy(false, null);
            }
        }

        private DeviceManagerConnection CreateConnection()
        {
            var instance = SelectedControllerInstance();
            return new DeviceManagerConnection
            {
                Address = instance != null && instance.Host != null
                    ? instance.Host.CliAddress
                    : SelectedCliAddress(),
                Username = EnteredUsername(),
                Password = passwordBox.Text,
            };
        }

        private string EnteredUsername()
        {
            return (usernameBox.Text ?? string.Empty).Trim();
        }

        private string SelectedCliAddress()
        {
            var selected = addressBox.SelectedItem as DeviceManagerHost;
            return selected == null ? null : selected.CliAddress;
        }

        private DeviceManagerHost SelectedControllerHost()
        {
            var selected = addressBox.SelectedItem as DeviceManagerHost;
            return selected;
        }

        private DeviceManagerControllerInstance SelectedControllerInstance()
        {
            var choice = controllerInstanceBox.SelectedItem as
                ControllerInstanceChoice;
            return choice == null ? null : choice.Instance;
        }

        private DeviceManagerInstanceUser SelectedInstanceUser()
        {
            return usernameBox.SelectedItem as DeviceManagerInstanceUser;
        }

        private static string BuildControllerChoiceLabel(
            DeviceManagerControllerInstance instance,
            int ordinal)
        {
            return Math.Max(1, ordinal) + ". " +
                BuildControllerSummary(instance);
        }

        private static string BuildControllerSummary(
            DeviceManagerControllerInstance instance)
        {
            if (instance == null)
            {
                return string.Empty;
            }
            var displayName = string.IsNullOrWhiteSpace(
                    instance.DisplayName)
                ? "未命名实例"
                : instance.DisplayName.Trim();
            return string.Join(
                " · ",
                new[]
                {
                    displayName,
                    instance.Container,
                    instance.State,
                }.Where(value => !string.IsNullOrWhiteSpace(value)));
        }

        private DeviceManagerReportRequest CreateReportRequest()
        {
            return new DeviceManagerReportRequest
            {
                Connection = CreateConnection(),
                StorageId = storageBox.Text,
                InstanceIdentifiers = SelectedControllerInstance() == null
                    ? string.Empty
                    : SelectedControllerInstance().Identifier,
                ReportNames = reportNamesBox.Text,
                Destination = destinationBox.Text,
                IncludePerformanceLogs = performanceLogsBox.Checked,
                IncludeDumps = dumpsBox.Checked,
            };
        }

        private bool ValidateCreateReportTarget()
        {
            if (string.IsNullOrWhiteSpace(storageBox.Text))
            {
                Report(
                    "存储区 ID 不能为空，请刷新状态或填写有效的 Storage ID。",
                    false);
                return false;
            }
            if (SelectedControllerInstance() == null)
            {
                Report("请先读取并选择控制器实例。", false);
                return false;
            }
            return true;
        }

        private bool ValidateDestination()
        {
            if (string.IsNullOrWhiteSpace(destinationBox.Text))
            {
                Report("请选择诊断包保存目录。", false);
                return false;
            }
            try
            {
                Directory.CreateDirectory(destinationBox.Text.Trim());
                return true;
            }
            catch (Exception ex)
            {
                Report("无法创建保存目录：" + ex.Message, false);
                return false;
            }
        }

        private void SetCommandOutput(
            TextBox output,
            DeviceManagerCommandResult result)
        {
            if (result == null)
            {
                output.Text = "控制台没有返回结果。";
                Report("控制台没有返回结果。", false);
                return;
            }

            output.Text = string.IsNullOrWhiteSpace(result.Output)
                ? result.Message
                : result.Output;
            output.SelectionStart = 0;
            output.SelectionLength = 0;
            Report(result.Message, result.Success);
        }

        private void SetControllerQueryOutput(
            TextBox output,
            DeviceManagerControllerQueryResult result)
        {
            if (result == null)
            {
                output.Text = "控制台没有返回结果。";
                Report("控制台没有返回结果。", false);
                return;
            }

            if (!result.Success)
            {
                output.Text = result.Message;
            }
            else if (result.Instances.Count == 0)
            {
                output.Text = "目标主机未返回控制器实例。";
            }
            else
            {
                output.Lines = result.Instances
                    .Select(instance => string.Join(
                        " · ",
                        new[]
                        {
                            instance.DisplayName,
                            instance.Container,
                            instance.State,
                        }.Where(value =>
                            !string.IsNullOrWhiteSpace(value))))
                    .ToArray();
            }
            output.SelectionStart = 0;
            output.SelectionLength = 0;
            Report(result.Message, result.Success);
        }

        private void SetBusy(bool value, string message)
        {
            busy = value;
            UpdateConnectionControlState();
            if (!string.IsNullOrWhiteSpace(message))
            {
                Report(message, true);
            }
        }

        private void RefreshStatus()
        {
            var status = service.ReadStatus();
            currentStatus = status;
            if (!status.Found)
            {
                selectionState.SelectHost(null);
                ClearInstancesAndDownstream();
            }
            installStateLabel.Text = status.Found
                ? "官方控制台已找到 · 版本 " + status.ProductVersion
                : "未找到 KUKA.DeviceManager Console";
            installStateLabel.ForeColor = status.Found
                ? Color.FromArgb(48, 185, 139)
                : Color.FromArgb(245, 190, 67);
            trayStateLabel.Text = status.TrayProcessRunning
                ? "后台服务：正在运行"
                : "后台服务：未运行（只读本机查询仍可尝试）";
            trayStateLabel.ForeColor = status.TrayProcessRunning
                ? Color.FromArgb(48, 185, 139)
                : ToolboxTheme.Muted;
            pathLabel.Text = status.Found
                ? "接口：" + Path.GetFileName(status.ExecutablePath)
                : "可用路径设置或环境变量指定控制台";
            if (!string.IsNullOrWhiteSpace(status.DefaultStorage))
            {
                storageBox.Text = status.DefaultStorage;
            }
            UpdateConnectionControlState();
        }

        private void DiscoverDevices(bool openDropDown)
        {
            var selectedDisplay = SelectedControllerHost() == null
                ? null
                : SelectedControllerHost().DisplayAddress;
            selectionState.SelectHost(null);
            ClearInstancesAndDownstream();
            var hosts = service.DiscoverControllerHosts();
            updatingSelectionControls = true;
            addressBox.BeginUpdate();
            try
            {
                addressBox.Items.Clear();
                foreach (var host in hosts)
                {
                    addressBox.Items.Add(host);
                }
                var selectedIndex = hosts
                    .Select((host, index) => new { host, index })
                    .Where(item => string.Equals(
                        item.host.DisplayAddress,
                        selectedDisplay,
                        StringComparison.OrdinalIgnoreCase))
                    .Select(item => item.index)
                    .DefaultIfEmpty(hosts.Count > 0 ? 0 : -1)
                    .First();
                addressBox.SelectedIndex = selectedIndex;
            }
            finally
            {
                addressBox.EndUpdate();
                updatingSelectionControls = false;
            }
            selectionState.SelectHost(SelectedControllerHost());
            UpdateConnectionControlState();
            if (openDropDown)
            {
                addressBox.DroppedDown = hosts.Count > 1;
            }
        }

        private async Task LoadUsersAsync()
        {
            if (busy || !EnsureDependencyAvailable())
            {
                return;
            }
            var requestedInstance = SelectedControllerInstance();
            if (requestedInstance == null ||
                !selectionState.IsCurrentInstance(requestedInstance))
            {
                Report("请先读取并选择控制器实例。", false);
                return;
            }
            var requestedUsername = EnteredUsername();
            if (string.IsNullOrWhiteSpace(requestedUsername))
            {
                Report("请输入现场实际使用的设备用户名。", false);
                return;
            }
            if (string.IsNullOrEmpty(passwordBox.Text))
            {
                Report("请输入该设备用户名对应的密码。", false);
                return;
            }

            selectionState.SelectUser(null);
            var connection = new DeviceManagerConnection
            {
                Address = requestedInstance.Host.CliAddress,
                Username = requestedUsername,
                Password = passwordBox.Text,
            };
            SetBusy(true, "正在验证登录；验证成功后再按权限读取用户列表…");
            var shouldOpenUsers = false;
            try
            {
                var result = await service.QueryInstanceUsersAsync(
                    requestedInstance,
                    connection);
                if (IsDisposed || Disposing ||
                    !selectionState.IsCurrentInstance(requestedInstance))
                {
                    return;
                }

                updatingSelectionControls = true;
                usernameBox.BeginUpdate();
                try
                {
                    PopulateUsernameCandidates(
                        result.UserListSucceeded ? result.Users : null);
                    usernameBox.SelectedIndex = -1;
                    usernameBox.Text = requestedUsername;
                    shouldOpenUsers = result.UserListSucceeded &&
                        result.Users.Count > 0;
                }
                finally
                {
                    usernameBox.EndUpdate();
                    updatingSelectionControls = false;
                }

                if (result.AuthenticationSucceeded)
                {
                    var authenticatedUser = result.Users.FirstOrDefault(
                        user => string.Equals(
                            user.Name,
                            requestedUsername,
                            StringComparison.OrdinalIgnoreCase)) ??
                        new DeviceManagerInstanceUser
                        {
                            Instance = requestedInstance,
                            Name = requestedUsername,
                        };
                    selectionState.SelectUser(authenticatedUser);
                }
                else
                {
                    updatingSelectionControls = true;
                    try
                    {
                        passwordBox.Clear();
                    }
                    finally
                    {
                        updatingSelectionControls = false;
                    }
                }

                SetUserQueryOutput(result);
            }
            finally
            {
                connection.ClearSecret();
                if (!IsDisposed && !Disposing)
                {
                    SetBusy(false, null);
                }
            }
            if (shouldOpenUsers)
            {
                usernameBox.DroppedDown = true;
            }
        }

        private void SetUserQueryOutput(DeviceManagerUserQueryResult result)
        {
            if (result == null)
            {
                overviewOutput.Text = "控制台没有返回用户查询结果。";
                Report(overviewOutput.Text, false);
                return;
            }
            if (!result.AuthenticationSucceeded)
            {
                switch (result.Failure)
                {
                    case DeviceManagerAuthenticationFailure.Throttled:
                        overviewOutput.Text =
                            "KDM 已临时限制登录尝试。请等待限制解除后再试；" +
                            "密码已从当前输入框清除。";
                        break;
                    case DeviceManagerAuthenticationFailure.Unreachable:
                        overviewOutput.Text =
                            "当前无法连接到所选 KDM 目标。请确认实例正在运行；" +
                            "密码已从当前输入框清除。";
                        break;
                    case DeviceManagerAuthenticationFailure.PermissionDenied:
                        overviewOutput.Text =
                            "当前身份无权执行登录验证。请改用具备诊断权限的身份；" +
                            "密码已从当前输入框清除。";
                        break;
                    case DeviceManagerAuthenticationFailure.InvalidCredentials:
                        overviewOutput.Text =
                            "KDM 未接受当前登录凭据。请核对精确小写用户名和现场密码；" +
                            "不要填写中文角色名或 Cockpit 在线账号；" +
                            "密码已从当前输入框清除。";
                        break;
                    default:
                        overviewOutput.Text =
                            "KDM 登录验证失败，但不能据此断定密码错误；" +
                            "密码已从当前输入框清除。";
                        break;
                }
            }
            else if (!result.UserListSucceeded)
            {
                overviewOutput.Text =
                    "登录验证成功。当前身份无权读取用户列表或列表接口暂不可用；" +
                    "这不会阻止本次诊断操作。";
            }
            else if (result.Users.Count == 0)
            {
                overviewOutput.Text =
                    "登录验证成功，但所选主机未返回用户列表；" +
                    "当前登录名仍可用于诊断操作。";
            }
            else
            {
                overviewOutput.Text =
                    "登录验证成功，已读取 " + result.Users.Count +
                    " 个实例用户；当前登录名已通过验证。";
            }
            overviewOutput.SelectionStart = 0;
            overviewOutput.SelectionLength = 0;
            Report(result.Message, result.AuthenticationSucceeded);
        }

        private void ClearInstancesAndDownstream()
        {
            selectionState.SelectInstance(null);
            updatingSelectionControls = true;
            try
            {
                controllerInstanceBox.Items.Clear();
                controllerInstanceBox.SelectedIndex = -1;
            }
            finally
            {
                updatingSelectionControls = false;
            }
            ClearUsersAndSecret();
            UpdateReportInstanceSummary();
            if (overviewOutput != null)
            {
                overviewOutput.Text =
                    "请选择主机并读取控制器实例。";
            }
        }

        private void ClearUsersAndSecret()
        {
            selectionState.SelectUser(null);
            updatingSelectionControls = true;
            try
            {
                PopulateUsernameCandidates(null);
                usernameBox.SelectedIndex = -1;
                usernameBox.Text = string.Empty;
                passwordBox.Clear();
            }
            finally
            {
                updatingSelectionControls = false;
            }
            if (overviewOutput != null)
            {
                overviewOutput.Text =
                    "请输入现场实际用户名和密码，再验证登录。";
            }
        }

        private void PopulateUsernameCandidates(
            IEnumerable<DeviceManagerInstanceUser> users)
        {
            usernameBox.Items.Clear();
            var groupUsernames = new[]
            {
                "operator",
                "user",
                "expert",
                "safety-maintenance-technician",
                "administrator",
                "it-configurator",
                "identity-manager",
            };
            foreach (var username in groupUsernames)
            {
                usernameBox.Items.Add(username);
            }
            var names = new HashSet<string>(
                groupUsernames,
                StringComparer.OrdinalIgnoreCase);
            foreach (var user in users ??
                Enumerable.Empty<DeviceManagerInstanceUser>())
            {
                if (user != null &&
                    !string.IsNullOrWhiteSpace(user.Name) &&
                    names.Add(user.Name.Trim()))
                {
                    usernameBox.Items.Add(user);
                }
            }
        }

        private void UpdateReportInstanceSummary()
        {
            if (reportInstanceBox == null)
            {
                return;
            }
            var instance = SelectedControllerInstance();
            reportInstanceBox.Text = instance == null
                ? string.Empty
                : BuildControllerSummary(instance);
            if (reportOutput != null)
            {
                reportOutput.Text = instance == null
                    ? "先读取并选择控制器实例，再完成登录。"
                    : "实例已选择；完成登录后可读取、创建或下载诊断报告。";
            }
        }

        private bool EnsureDependencyAvailable()
        {
            if (currentStatus != null && currentStatus.Found)
            {
                return true;
            }
            Report(
                "未安装 KUKA.DeviceManager，设备诊断与报告下载功能不可用。",
                false);
            return false;
        }

        private void UpdateConnectionControlState()
        {
            var available = currentStatus != null && currentStatus.Found;
            var interactive = available && !busy;
            openConsoleButton.Enabled = interactive;
            discoverButton.Enabled = interactive;
            addressBox.Enabled = interactive;
            var selectedHost = SelectedControllerHost();
            var hasHost = selectedHost != null &&
                selectionState.IsCurrentHost(selectedHost);
            var selectedInstance = SelectedControllerInstance();
            var hasInstance = hasHost && selectedInstance != null &&
                selectionState.IsCurrentInstance(selectedInstance);
            var enteredUsername = EnteredUsername();
            var hasUsername = hasInstance &&
                !string.IsNullOrWhiteSpace(enteredUsername);
            var hasPassword = hasUsername &&
                !string.IsNullOrEmpty(passwordBox.Text);
            var authenticated = hasPassword &&
                selectionState.User != null &&
                object.ReferenceEquals(
                    selectionState.User.Instance,
                    selectedInstance) &&
                string.Equals(
                    selectionState.User.Name,
                    enteredUsername,
                    StringComparison.OrdinalIgnoreCase);
            loadInstancesButton.Enabled = interactive && hasHost;
            controllerInstanceBox.Enabled = interactive && hasHost;
            loadUsersButton.Enabled = interactive && hasPassword;
            usernameBox.Enabled = interactive;
            passwordBox.Enabled = interactive && hasUsername;
            foreach (var button in actionButtons)
            {
                button.Enabled = false;
            }
            if (queryInstancesButton != null)
            {
                queryInstancesButton.Enabled = interactive && hasHost;
            }
            if (realtimeButton != null)
            {
                realtimeButton.Enabled = interactive && authenticated;
            }
            if (showReportsButton != null)
            {
                showReportsButton.Enabled = interactive && authenticated;
            }
            if (createReportButton != null)
            {
                createReportButton.Enabled = interactive && authenticated;
            }
            if (downloadReportsButton != null)
            {
                downloadReportsButton.Enabled = interactive && authenticated;
            }
            if (!available)
            {
                connectionStepLabel.Text =
                    "未安装 KUKA.DeviceManager：连接、诊断和报告功能均不可用。";
                connectionStepLabel.ForeColor = Color.FromArgb(245, 190, 67);
            }
            else if (!hasHost)
            {
                connectionStepLabel.Text =
                    "下一步：从 Controller Manager 列表选择主机。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
            else if (!hasInstance)
            {
                connectionStepLabel.Text =
                    "下一步：读取并选择控制器/VRC 实例。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
            else if (!hasUsername)
            {
                connectionStepLabel.Text =
                    "下一步：输入设备上的实际用户名。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
            else if (!hasPassword)
            {
                connectionStepLabel.Text =
                    "下一步：输入设备密码。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
            else if (!authenticated)
            {
                connectionStepLabel.Text =
                    "下一步：验证登录。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
            else
            {
                connectionStepLabel.Text =
                    "已验证：可以读取状态或执行诊断报告操作。";
                connectionStepLabel.ForeColor = ToolboxTheme.Accent;
            }
        }

        private void UpdateResponsiveLayout()
        {
            if (rootLayout == null || connectionLayout == null)
            {
                return;
            }

            var compact = ClientSize.Height < 620;
            rootLayout.RowStyles[0].Height = compact ? 70F : 82F;
            rootLayout.RowStyles[1].Height = compact ? 158F : 184F;
            connectionLayout.RowStyles[0].Height = compact ? 22F : 26F;
            connectionLayout.RowStyles[1].Height = compact ? 34F : 40F;
            connectionLayout.RowStyles[2].Height = compact ? 34F : 40F;
            connectionLayout.RowStyles[3].Height = compact ? 24F : 28F;
            sections.ItemSize = new Size(
                compact ? 150 : 174,
                compact ? 34 : 38);
        }

        private void ChooseDestination()
        {
            using (var dialog = new FolderBrowserDialog
            {
                Description = "选择诊断报告保存目录",
                ShowNewFolderButton = true,
                SelectedPath = Directory.Exists(destinationBox.Text)
                    ? destinationBox.Text
                    : service.DefaultDownloadDirectory(),
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    destinationBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void OpenDestination()
        {
            if (!ValidateDestination())
            {
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + destinationBox.Text.Trim() + "\"",
                    UseShellExecute = true,
                });
                Report("已打开诊断包保存目录。", true);
            }
            catch (Exception ex)
            {
                Report("无法打开保存目录：" + ex.Message, false);
            }
        }

        private void LoadCapabilities()
        {
            capabilityGrid.Rows.Clear();
            foreach (var entry in CapabilityEntries())
            {
                var index = capabilityGrid.Rows.Add(
                    entry.Area,
                    entry.Capability,
                    entry.Risk,
                    entry.State,
                    entry.Note);
                capabilityGrid.Rows[index].Tag = entry;
            }
            capabilityGrid.ClearSelection();
        }

        private static IEnumerable<CapabilityEntry> CapabilityEntries()
        {
            return new[]
            {
                Entry("实例管理", "查看全部实例", "只读", "已接入",
                    "读取实例、容器、状态和运行信息。"),
                Entry("实例管理", "读取实时实例", "只读", "待认证",
                    "完成实例用户认证后再接入。"),
                Entry("诊断报告", "查看报告列表", "只读", "待认证",
                    "完成实例用户认证后再接入。"),
                Entry("诊断报告", "创建并下载报告", "中等", "待认证",
                    "下一轮验证凭据和实例绑定后再开放。"),
                Entry("诊断报告", "删除报告", "高风险", "受保护",
                    "不提供裸按钮；后续接入时必须倒计时、口令和日志。"),
                Entry("运行控制", "启动/停止实例", "高风险", "规划",
                    "会改变控制器运行状态，必须明确选择目标实例。"),
                Entry("运行控制", "申请/释放 SPOC", "高风险", "规划",
                    "属于控制权变更，必须倒计时、口令和审计。"),
                Entry("运行控制", "打开 WebUI / 设置实时实例", "中等", "规划",
                    "WebUI 可只读打开；实时实例切换属于受保护操作。"),
                Entry("项目管理", "查看/加载/激活项目", "高风险", "规划",
                    "查看可只读；加载与激活必须做版本和目标校验。"),
                Entry("安装管理", "查看/安装/移除软件包", "高风险", "规划",
                    "安装和移除会改变控制器软件状态。"),
                Entry("文件", "上传/下载系统文件", "中等", "规划",
                    "下载可只读；上传必须限制目标目录与文件类型。"),
                Entry("配置", "查看/更新系统配置", "高风险", "规划",
                    "网络、时间、重启和配置重置均需二次保护。"),
                Entry("数据存储", "查看存储区与运行数据", "只读", "规划",
                    "先接入枚举与查询，再评估写入能力。"),
                Entry("调度", "查看/创建/删除任务", "高风险", "规划",
                    "查看可只读；创建与删除任务必须审核。"),
                Entry("用户与角色", "查看/管理账户权限", "高风险", "规划",
                    "账户、密码和角色修改不会做成无保护操作。"),
                Entry("工厂设置", "清理与恢复出厂", "禁止裸操作", "不开放",
                    "可能造成数据丢失，只保留能力说明。"),
            };
        }

        private static CapabilityEntry Entry(
            string area,
            string capability,
            string risk,
            string state,
            string note)
        {
            return new CapabilityEntry
            {
                Area = area,
                Capability = capability,
                Risk = risk,
                State = state,
                Note = note,
            };
        }

        private static void CapabilityGridCellFormatting(
            object sender,
            DataGridViewCellFormattingEventArgs e)
        {
            var grid = sender as DataGridView;
            if (grid == null || e.RowIndex < 0)
            {
                return;
            }
            var entry = grid.Rows[e.RowIndex].Tag as CapabilityEntry;
            if (entry == null)
            {
                return;
            }

            if (e.ColumnIndex == grid.Columns["Risk"].Index)
            {
                e.CellStyle.ForeColor = entry.Risk == "只读"
                    ? Color.FromArgb(48, 185, 139)
                    : entry.Risk == "中等"
                        ? Color.FromArgb(245, 190, 67)
                        : Color.FromArgb(255, 119, 102);
            }
            if (e.ColumnIndex == grid.Columns["State"].Index)
            {
                e.CellStyle.ForeColor = entry.State == "已接入"
                    ? Color.FromArgb(48, 185, 139)
                    : ToolboxTheme.Muted;
            }
        }

        private void Report(string message, bool success)
        {
            if (report != null)
            {
                report(message, success);
            }
        }

        private static TableLayoutPanel NewPageLayout(int rows)
        {
            return new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = ToolboxTheme.Window,
                ColumnCount = 1,
                RowCount = rows,
                Padding = new Padding(12, 8, 12, 12),
                Margin = new Padding(0),
            };
        }

        private static Panel NewPanel(Color color)
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = color,
                Margin = new Padding(0),
            };
        }

        private static TabPage NewTab(string text)
        {
            return new TabPage(text)
            {
                BackColor = ToolboxTheme.Window,
                ForeColor = ToolboxTheme.Text,
                Padding = new Padding(0),
            };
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

        private static Label NewFieldLabel(string text, Point location)
        {
            var label = NewLabel(
                text,
                8.5F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            label.Location = location;
            label.AutoSize = false;
            return label;
        }

        private static TextBox NewInput(string text)
        {
            return new TextBox
            {
                Text = text,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 8.8F),
            };
        }

        private static DarkComboBox NewSelectionCombo()
        {
            return new DarkComboBox(
                ToolboxTheme.Surface,
                ToolboxTheme.Selection,
                ToolboxTheme.Text,
                ToolboxTheme.Muted,
                ComboBoxStyle.DropDownList)
            {
                Font = new Font("Microsoft YaHei UI", 8.8F),
                IntegralHeight = false,
                DropDownHeight = 220,
            };
        }

        private static DarkComboBox NewUsernameCombo()
        {
            return new DarkComboBox(
                ToolboxTheme.Surface,
                ToolboxTheme.Selection,
                ToolboxTheme.Text,
                ToolboxTheme.Muted,
                ComboBoxStyle.DropDown)
            {
                Font = new Font("Microsoft YaHei UI", 8.8F),
                IntegralHeight = false,
                DropDownHeight = 220,
                MaxLength = 256,
            };
        }

        private static TextBox NewOutput()
        {
            return new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9F),
                Margin = new Padding(0, 6, 0, 0),
            };
        }

        private static CheckBox NewCheckBox(string text)
        {
            return new CheckBox
            {
                Text = text,
                AutoSize = true,
                ForeColor = ToolboxTheme.Text,
                BackColor = Color.Transparent,
                Font = new Font("Microsoft YaHei UI", 8.4F),
            };
        }

        private static Button NewButton(string text, bool primary)
        {
            return ToolboxTheme.CreateButton(text, primary);
        }

        private static DataGridView NewGrid()
        {
            return new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                BackgroundColor = ToolboxTheme.Surface,
                BorderStyle = BorderStyle.None,
                CellBorderStyle =
                    DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle =
                    DataGridViewHeaderBorderStyle.Single,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(31, 42, 54),
                    ForeColor = ToolboxTheme.Text,
                    SelectionBackColor = Color.FromArgb(31, 42, 54),
                    SelectionForeColor = ToolboxTheme.Text,
                    Font = new Font(
                        "Microsoft YaHei UI",
                        8.5F,
                        FontStyle.Bold),
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = ToolboxTheme.Surface,
                    ForeColor = ToolboxTheme.Text,
                    SelectionBackColor = Color.FromArgb(105, 56, 31),
                    SelectionForeColor = Color.White,
                    Font = new Font("Microsoft YaHei UI", 8.4F),
                    Padding = new Padding(6, 2, 6, 2),
                },
                EnableHeadersVisualStyles = false,
                GridColor = ToolboxTheme.Border,
                ReadOnly = true,
                RowHeadersVisible = false,
                RowTemplate = { Height = 34 },
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                Margin = new Padding(12, 8, 12, 12),
            };
        }

        private static DataGridViewTextBoxColumn NewTextColumn(
            string name,
            string text,
            int width)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = text,
                Width = width,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            };
        }
    }
}
