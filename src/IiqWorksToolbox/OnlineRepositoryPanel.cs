using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class OnlineRepositoryPanel : UserControl
    {
        private sealed class CatalogTypeOption
        {
            internal string Value { get; set; }
            internal string Label { get; set; }

            public override string ToString()
            {
                return Label ?? Value ?? string.Empty;
            }
        }

        private static readonly Color WindowColor = Color.FromArgb(15, 20, 27);
        private static readonly Color CardColor = Color.FromArgb(25, 32, 42);
        private static readonly Color GridColor = Color.FromArgb(18, 24, 31);
        private static readonly Color HeaderColor = Color.FromArgb(31, 42, 54);
        private static readonly Color OutlineColor = Color.FromArgb(234, 105, 34);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);

        private readonly ToolboxService service;
        private readonly Action<string, bool> report;
        private readonly Action returnToConfiguration;
        private readonly ToolTip actionToolTip;
        private readonly Label connectionState;
        private readonly TextBox filterBox;
        private readonly DarkComboBox typeFilterBox;
        private readonly DataGridView packageGrid;
        private readonly CheckedListBox versionList;
        private readonly RichTextBox detailBox;
        private readonly DataGridView queueGrid;
        private readonly Panel progressTrack;
        private readonly Panel progressFill;
        private readonly Label progressLabel;
        private readonly Button refreshButton;
        private readonly Button addButton;
        private readonly Button downloadButton;
        private readonly Button cancelButton;
        private readonly Button loginButton;
        private readonly List<CockpitCatalogItem> catalog;
        private readonly List<CockpitDownloadSelection> queue;
        private CancellationTokenSource downloadCancellation;
        private CockpitCatalogSnapshot snapshot;
        private bool suppressVersionEvents;
        private bool suppressTypeFilterEvents;
        private bool previewMode;
        private int detailRequestSerial;

        internal OnlineRepositoryPanel(
            ToolboxService service,
            Action<string, bool> report,
            Action returnToConfiguration = null)
        {
            this.service = service;
            this.report = report;
            this.returnToConfiguration = returnToConfiguration;
            actionToolTip = new ToolTip
            {
                AutomaticDelay = 250,
                AutoPopDelay = 7000,
                InitialDelay = 250,
                ReshowDelay = 80,
                ShowAlways = true,
            };
            catalog = new List<CockpitCatalogItem>();
            queue = new List<CockpitDownloadSelection>();
            Dock = DockStyle.Fill;
            BackColor = WindowColor;
            Padding = new Padding(0);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = WindowColor,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(0),
            };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 64));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
            Controls.Add(root);

            var header = NewPanel(CardColor);
            header.Padding = new Padding(18, 12, 18, 10);
            root.Controls.Add(header, 0, 0);

            var title = NewLabel(
                "Cockpit 在线软件包",
                11F,
                FontStyle.Bold,
                TextColor);
            title.Location = new Point(
                returnToConfiguration == null ? 18 : 62,
                10);
            title.AutoSize = true;
            header.Controls.Add(title);

            if (returnToConfiguration != null)
            {
                var backButton = NewButton(string.Empty, false);
                ToolboxTheme.ApplyCompactIconButton(
                    backButton,
                    ToolboxIconKind.Back,
                    "返回配置管理");
                backButton.Location = new Point(14, 12);
                backButton.Size = new Size(36, 36);
                backButton.Click += delegate { returnToConfiguration(); };
                actionToolTip.SetToolTip(backButton, "返回配置管理");
                header.Controls.Add(backButton);
            }

            connectionState = NewLabel(
                string.Empty,
                8.4F,
                FontStyle.Regular,
                MutedColor);
            connectionState.Location = new Point(
                returnToConfiguration == null ? 18 : 62,
                36);
            connectionState.AutoSize = true;
            header.Controls.Add(connectionState);

            loginButton = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                loginButton,
                ToolboxIconKind.Login,
                "启动并登录");
            loginButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            loginButton.Size = new Size(38, 38);
            loginButton.Location = new Point(806, 13);
            loginButton.Click += async delegate
            {
                await LoginAsync();
            };
            actionToolTip.SetToolTip(loginButton, "启动并登录");
            header.Controls.Add(loginButton);

            refreshButton = NewButton(string.Empty, true);
            ToolboxTheme.ApplyCompactIconButton(
                refreshButton,
                ToolboxIconKind.Refresh,
                "刷新在线目录",
                true);
            refreshButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            refreshButton.Size = new Size(38, 38);
            refreshButton.Location = new Point(852, 13);
            refreshButton.Click += async delegate { await RefreshAsync(); };
            actionToolTip.SetToolTip(refreshButton, "刷新在线目录");
            header.Controls.Add(refreshButton);
            header.Resize += delegate
            {
                refreshButton.Left = Math.Max(
                    120,
                    header.ClientSize.Width - refreshButton.Width - 18);
                loginButton.Left = refreshButton.Left -
                    loginButton.Width -
                    8;
            };

            var catalogSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                BackColor = WindowColor,
                SplitterWidth = 6,
                FixedPanel = FixedPanel.None,
            };
            catalogSplit.SizeChanged += delegate
            {
                if (catalogSplit.ClientSize.Width > 720)
                {
                    var target = Math.Max(
                        360,
                        (int)(catalogSplit.ClientSize.Width * 0.57));
                    var maximum = catalogSplit.ClientSize.Width - 300 -
                        catalogSplit.SplitterWidth;
                    catalogSplit.SplitterDistance = Math.Min(target, maximum);
                }
            };
            root.Controls.Add(catalogSplit, 0, 1);
            catalogSplit.Panel1.Padding = new Padding(0, 10, 6, 6);
            catalogSplit.Panel2.Padding = new Padding(6, 10, 0, 6);

            var leftCard = NewPanel(CardColor);
            leftCard.Padding = new Padding(14);
            catalogSplit.Panel1.Controls.Add(leftCard);

            var leftLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            leftCard.Controls.Add(leftLayout);

            var filterLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            filterLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            leftLayout.Controls.Add(filterLayout, 0, 0);

            filterBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Height = 30,
                BackColor = GridColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Margin = new Padding(0, 0, 8, 6),
            };
            filterBox.TextChanged += delegate { ApplyFilter(); };
            filterLayout.Controls.Add(filterBox, 0, 0);

            typeFilterBox = new DarkComboBox(
                GridColor,
                Color.FromArgb(105, 56, 31),
                TextColor,
                MutedColor)
            {
                Dock = DockStyle.Fill,
                Font = new Font("Microsoft YaHei UI", 8.5F),
                Margin = new Padding(0, 0, 0, 6),
                DropDownWidth = 190,
            };
            typeFilterBox.SelectedIndexChanged += delegate
            {
                if (!suppressTypeFilterEvents)
                {
                    ApplyFilter();
                }
            };
            filterLayout.Controls.Add(typeFilterBox, 1, 0);

            packageGrid = NewGrid();
            packageGrid.Dock = DockStyle.Fill;
            packageGrid.Margin = new Padding(0);
            packageGrid.Columns.Add(NewTextColumn("displayName", "软件包", 238));
            packageGrid.Columns.Add(NewTextColumn("version", "最新版本", 105));
            packageGrid.Columns.Add(NewTextColumn("type", "类型", 104));
            packageGrid.SelectionChanged += async delegate
            {
                await LoadSelectedPackageAsync();
            };
            leftLayout.Controls.Add(packageGrid, 0, 1);

            var rightCard = NewPanel(CardColor);
            rightCard.Padding = new Padding(14);
            catalogSplit.Panel2.Controls.Add(rightCard);

            var detailLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 4,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            detailLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            detailLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            detailLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            detailLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            rightCard.Controls.Add(detailLayout);

            var versionTitle = NewLabel(
                "精确版本",
                9.2F,
                FontStyle.Bold,
                TextColor);
            versionTitle.Dock = DockStyle.Fill;
            versionTitle.TextAlign = ContentAlignment.MiddleLeft;
            detailLayout.Controls.Add(versionTitle, 0, 0);

            versionList = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                BackColor = GridColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                CheckOnClick = true,
                Font = new Font("Consolas", 9F),
            };
            versionList.SelectedIndexChanged += async delegate
            {
                if (!suppressVersionEvents)
                {
                    await LoadSelectedPackageDetailsAsync();
                }
            };
            detailLayout.Controls.Add(versionList, 0, 1);

            addButton = NewButton(string.Empty, true);
            ToolboxTheme.ApplyCompactIconButton(
                addButton,
                ToolboxIconKind.Queue,
                "加入批量下载队列",
                true);
            addButton.Dock = DockStyle.Right;
            addButton.Size = new Size(38, 34);
            addButton.Margin = new Padding(0, 6, 0, 0);
            addButton.Click += delegate { AddCheckedVersionsToQueue(); };
            actionToolTip.SetToolTip(addButton, "加入批量下载队列");
            detailLayout.Controls.Add(addButton, 0, 2);

            detailBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                ScrollBars = RichTextBoxScrollBars.ForcedVertical,
                WordWrap = true,
                DetectUrls = true,
                BackColor = GridColor,
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 8.5F),
                Text = string.Empty,
            };
            detailBox.Margin = new Padding(0, 8, 0, 0);
            detailLayout.Controls.Add(detailBox, 0, 3);

            var queueCard = NewPanel(CardColor);
            queueCard.Padding = new Padding(14, 10, 14, 10);
            root.Controls.Add(queueCard, 0, 2);

            var queueTitle = NewLabel(
                "批量下载队列",
                9.3F,
                FontStyle.Bold,
                TextColor);
            queueTitle.Dock = DockStyle.Top;
            queueTitle.Height = 26;
            queueCard.Controls.Add(queueTitle);

            queueGrid = NewGrid();
            queueGrid.Dock = DockStyle.Fill;
            queueGrid.Columns.Add(NewTextColumn("name", "软件包", 280));
            queueGrid.Columns.Add(NewTextColumn("version", "精确版本", 105));
            queueGrid.Columns.Add(NewTextColumn("type", "类型", 72));
            queueGrid.Columns.Add(NewTextColumn("state", "校验状态", 260));
            queueCard.Controls.Add(queueGrid);
            queueGrid.BringToFront();

            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 5, 0, 0),
            };
            queueCard.Controls.Add(actions);

            downloadButton = NewButton(string.Empty, true);
            ToolboxTheme.ApplyCompactIconButton(
                downloadButton,
                ToolboxIconKind.Download,
                "开始批量下载",
                true);
            downloadButton.Size = new Size(38, 34);
            downloadButton.Click += async delegate { await DownloadQueueAsync(); };
            actionToolTip.SetToolTip(downloadButton, "开始批量下载");
            actions.Controls.Add(downloadButton);

            var remove = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                remove,
                ToolboxIconKind.Trash,
                "移除所选任务");
            remove.Size = new Size(38, 34);
            remove.Click += delegate { RemoveSelectedQueueItem(); };
            actionToolTip.SetToolTip(remove, "移除所选任务");
            actions.Controls.Add(remove);

            var clear = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                clear,
                ToolboxIconKind.Clear,
                "清空队列");
            clear.Size = new Size(38, 34);
            clear.Click += delegate
            {
                queue.Clear();
                RefreshQueueGrid();
            };
            actionToolTip.SetToolTip(clear, "清空队列");
            actions.Controls.Add(clear);

            cancelButton = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                cancelButton,
                ToolboxIconKind.Cancel,
                "取消下载");
            cancelButton.Size = new Size(38, 34);
            cancelButton.Enabled = false;
            cancelButton.Click += delegate
            {
                if (downloadCancellation != null)
                {
                    progressLabel.Text = "正在取消…";
                    cancelButton.Enabled = false;
                    report(
                        "已请求取消；正在通知 Cockpit 停止当前文件和后续任务。",
                        false);
                    downloadCancellation.Cancel();
                }
            };
            actionToolTip.SetToolTip(cancelButton, "取消下载");
            actions.Controls.Add(cancelButton);

            progressLabel = NewLabel(
                "等待任务",
                8.2F,
                FontStyle.Regular,
                MutedColor);
            progressLabel.AutoSize = false;
            progressLabel.Size = new Size(220, 30);
            progressLabel.TextAlign = ContentAlignment.MiddleLeft;
            actions.Controls.Add(progressLabel);

            progressTrack = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 5,
                BackColor = Color.FromArgb(42, 54, 68),
            };
            progressFill = new Panel
            {
                Dock = DockStyle.Left,
                Width = 0,
                BackColor = OutlineColor,
            };
            progressTrack.Controls.Add(progressFill);
            queueCard.Controls.Add(progressTrack);

            UpdateDependencyState();
        }

        internal async Task RefreshAsync()
        {
            previewMode = false;
            if (!EnsureCockpitAvailable())
            {
                return;
            }
            snapshot = null;
            refreshButton.Enabled = false;
            downloadButton.Enabled = false;
            connectionState.Text = "正在读取 Cockpit 登录状态和在线目录…";
            connectionState.ForeColor = MutedColor;
            try
            {
                snapshot = await Task.Run(() => service.ReadCockpitCatalog());
                catalog.Clear();
                catalog.AddRange(snapshot.Items);
                RefreshTypeFilter();
                connectionState.Text = snapshot.Message;
                connectionState.ForeColor =
                    snapshot.LoggedIn &&
                    snapshot.CatalogAvailable &&
                    !snapshot.UsedCachedIndex
                        ? SuccessColor
                        : WarningColor;
                ApplyFilter();
                report(
                    snapshot.Message,
                    snapshot.CatalogAvailable);
            }
            catch (Exception ex)
            {
                connectionState.Text = "在线目录读取失败：" + ex.Message;
                connectionState.ForeColor = WarningColor;
                report(connectionState.Text, false);
            }
            finally
            {
                UpdateLoginButton();
                SetDownloadRunning(false);
            }
        }

        private async Task LoginAsync()
        {
            previewMode = false;
            if (!EnsureCockpitAvailable())
            {
                return;
            }
            loginButton.Enabled = false;
            refreshButton.Enabled = false;
            connectionState.Text =
                "正在启动 Cockpit 后台服务并读取官方授权地址…";
            connectionState.ForeColor = MutedColor;
            try
            {
                var result = await Task.Run(() =>
                    service.OpenCockpitLogin());
                connectionState.Text = result.Message;
                connectionState.ForeColor = result.Success
                    ? SuccessColor
                    : WarningColor;
                report(result.Message, result.Success);
                if (result.Success)
                {
                    await RefreshAsync();
                }
            }
            catch (Exception ex)
            {
                connectionState.Text =
                    "Cockpit 启动或登录流程失败：" + ex.Message;
                connectionState.ForeColor = WarningColor;
                report(connectionState.Text, false);
            }
            finally
            {
                refreshButton.Enabled = true;
                UpdateLoginButton();
            }
        }

        private void UpdateLoginButton()
        {
            loginButton.Text = string.Empty;
            string hint;
            if (previewMode)
            {
                hint = "预览模式";
                loginButton.Enabled = false;
            }
            else if (!service.Paths.CockpitFeatureAvailable)
            {
                hint = "Cockpit 未安装";
                loginButton.Enabled = false;
            }
            else if (snapshot != null && snapshot.LoggedIn)
            {
                hint = "Cockpit 已登录";
                loginButton.Enabled = false;
            }
            else if (snapshot != null && snapshot.ServiceAvailable)
            {
                hint = "浏览器授权";
                loginButton.Enabled = true;
            }
            else
            {
                hint = "启动并登录";
                loginButton.Enabled = true;
            }
            loginButton.AccessibleDescription = hint;
            actionToolTip.SetToolTip(loginButton, hint);
        }

        internal void LoadPreviewData()
        {
            previewMode = true;
            snapshot = new CockpitCatalogSnapshot
            {
                ServiceAvailable = true,
                LoggedIn = true,
                CatalogAvailable = true,
                UsedCachedIndex = false,
                CatalogSource = "preview",
                CatalogUpdatedAt = DateTime.Now.ToString(
                    "yyyy-MM-dd HH:mm:ss"),
                Message = "Cockpit 已登录 · 在线目录 5 个软件包 · 本地下载 2 个版本",
            };
            catalog.Clear();
            var vision = new CockpitCatalogItem
            {
                Identifier = "iiqka.ai.vision",
                DisplayName = "iiQKA.AI Vision",
                Version = "2.1.0",
                Versions = new[] { "2.1.0", "2.0.2", "2.0.0", "1.5.0" },
                Type = "kop",
                FileName = "iiQKA.AIVision_2.1.0.26.kop",
                UploadedAt = "2026-07-18 09:26:41",
                Tags = new[] { "vision", "picking", "point-cloud" },
                Description =
                    "用于在 iiQWorks.Sim 中创建视觉应用的软件包，" +
                    "支持目标检测、定位、视觉伺服抓取与点云编辑。",
                Author = "KUKA",
                ArticleNumber = "0000-TEST",
                DocumentationUrl =
                    "https://my.kuka.com/s/product/iiQKA-AI-Vision",
                ReleaseNotes =
                    "2.1.0：补充点云工具与精确版本兼容信息。",
                ChecksumSha256 =
                    "4388c148943f73807a098669e4d15c1b" +
                    "676db076617d610e7848f63a4545e950",
            };
            vision.FileNamesByVersion["2.1.0"] =
                "iiQKA.AIVision_2.1.0.26.kop";
            vision.FileNamesByVersion["2.0.2"] =
                "iiQKA.AIVision_2.0.2.18.kop";
            vision.FileNamesByVersion["2.0.0"] =
                "iiQKA.AIVision_2.0.0.19.kop";
            vision.FileNamesByVersion["1.5.0"] =
                "iiQKA.AIVision_1.5.0.7.kop";
            vision.Dependencies.Add(new CockpitDependencyInfo
            {
                Identifier = "KRC",
                Type = "application",
                VersionRange = "[9.3.0;9.4.0)",
                IsSupported = true,
            });
            vision.Dependencies.Add(new CockpitDependencyInfo
            {
                Identifier = "IIQWORKSSIM",
                Type = "application",
                VersionRange = "[1.3.0;1.4.0)",
                IsSupported = true,
            });
            vision.Dependencies.Add(new CockpitDependencyInfo
            {
                Identifier = "iiQKA.UI Creator",
                Type = "kop",
                VersionRange = "[1.2.0;1.3.0)",
                IsSupported = true,
            });
            catalog.Add(vision);
            catalog.Add(new CockpitCatalogItem
            {
                Identifier = "iiqka.apptech",
                DisplayName = "iiQKA.AppTech",
                Version = "2.0.2.18",
                Versions = new[] { "2.0.2.18", "2.0.2.11", "2.0.1.6" },
                Type = "kop",
                Description =
                    "机器人应用技术基础包，保留完整四段式软件包版本。",
            });
            catalog.Add(new CockpitCatalogItem
            {
                Identifier = "dl_carton_m",
                DisplayName = "DL_Carton_M",
                Version = "1.0.0",
                Versions = new[] { "1.0.0" },
                Type = "application",
                Description = "纸箱检测示例应用。",
            });
            catalog.Add(new CockpitCatalogItem
            {
                Identifier = "iiqka.device.connector",
                DisplayName = "iiQKA.DeviceConnector pre-installed",
                Version = "3.3.0",
                Versions = new[] { "3.3.0", "3.2.1" },
                Type = "kip",
                Description = "控制器侧预安装设备连接组件。",
            });
            catalog.Add(new CockpitCatalogItem
            {
                Identifier = "iiqworks.sample.layout",
                DisplayName = "iiQWorks Sample Cell",
                Version = "1.0.4",
                Versions = new[] { "1.0.4", "1.0.3" },
                Type = "vcmx",
                Description = "可直接载入 iiQWorks.Sim 的示例三维布局。",
            });
            connectionState.Text = snapshot.Message;
            connectionState.ForeColor = SuccessColor;
            RefreshTypeFilter();
            ApplyFilter();
            UpdateLoginButton();
            SetDownloadRunning(false);
        }

        internal bool SelectPackageTypeForPreview(string packageType)
        {
            var normalized = NormalizeCatalogTypeValue(packageType);
            for (var index = 0; index < typeFilterBox.Items.Count; index++)
            {
                var option = typeFilterBox.Items[index] as CatalogTypeOption;
                if (option != null &&
                    string.Equals(
                        NormalizeCatalogTypeValue(option.Value),
                        normalized,
                        StringComparison.OrdinalIgnoreCase))
                {
                    typeFilterBox.SelectedIndex = index;
                    return true;
                }
            }
            return false;
        }

        internal bool IsBatchDownloadEnabledForTesting
        {
            get { return downloadButton.Enabled; }
        }

        internal int QueuedDownloadCountForTesting
        {
            get { return queue.Count; }
        }

        internal int EnqueueSelections(
            IEnumerable<CockpitDownloadSelection> selections)
        {
            var added = 0;
            foreach (var selection in selections ??
                Enumerable.Empty<CockpitDownloadSelection>())
            {
                if (selection == null ||
                    string.IsNullOrWhiteSpace(selection.Identifier) ||
                    string.IsNullOrWhiteSpace(selection.Version) ||
                    queue.Any(existing =>
                        string.Equals(
                            existing.Identifier,
                            selection.Identifier,
                            StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(
                            existing.Version,
                            selection.Version,
                            StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }
                queue.Add(new CockpitDownloadSelection
                {
                    Identifier = selection.Identifier,
                    DisplayName = selection.DisplayName,
                    Version = selection.Version,
                    Type = selection.Type,
                    FileName = selection.FileName,
                    Tags = selection.Tags == null
                        ? new string[0]
                        : selection.Tags.ToArray(),
                });
                added++;
            }
            if (added > 0)
            {
                RefreshQueueGrid();
            }
            return added;
        }

        private void RefreshTypeFilter()
        {
            var selectedType = SelectedPackageType();
            var canonicalTypes = new[]
            {
                "application",
                "bundle",
                "devicedescription",
                "kop",
                "kip",
                "os",
                "script",
                "swu",
                "vcmx",
            };
            var availableTypes = canonicalTypes
                .Concat(catalog.Select(item => item.Type))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .GroupBy(
                    NormalizeCatalogTypeValue,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(TypeSortOrder)
                .ThenBy(FormatPackageType, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            suppressTypeFilterEvents = true;
            try
            {
                typeFilterBox.Items.Clear();
                typeFilterBox.Items.Add(new CatalogTypeOption
                {
                    Value = string.Empty,
                    Label = "全部类型",
                });
                foreach (var type in availableTypes)
                {
                    typeFilterBox.Items.Add(new CatalogTypeOption
                    {
                        Value = type,
                        Label = FormatPackageType(type),
                    });
                }
                var selectedIndex = 0;
                for (var index = 1; index < typeFilterBox.Items.Count; index++)
                {
                    var option = typeFilterBox.Items[index] as CatalogTypeOption;
                    if (option != null &&
                        string.Equals(
                            NormalizeCatalogTypeValue(option.Value),
                            NormalizeCatalogTypeValue(selectedType),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                        break;
                    }
                }
                typeFilterBox.SelectedIndex = selectedIndex;
            }
            finally
            {
                suppressTypeFilterEvents = false;
            }
        }

        private void ApplyFilter()
        {
            detailRequestSerial++;
            var filter = (filterBox.Text ?? string.Empty).Trim();
            var selectedType = NormalizeCatalogTypeValue(
                SelectedPackageType());
            var visible = catalog.Where(item =>
                (string.IsNullOrWhiteSpace(selectedType) ||
                 string.Equals(
                     NormalizeCatalogTypeValue(item.Type),
                     selectedType,
                     StringComparison.OrdinalIgnoreCase)) &&
                (string.IsNullOrWhiteSpace(filter) ||
                 (item.DisplayName ?? string.Empty).IndexOf(
                     filter,
                     StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                 (item.Identifier ?? string.Empty).IndexOf(
                     filter,
                     StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            packageGrid.Rows.Clear();
            foreach (var item in visible)
            {
                var index = packageGrid.Rows.Add(
                    item.DisplayName,
                    item.Version,
                    FormatPackageType(item.Type));
                packageGrid.Rows[index].Tag = item;
            }
            if (packageGrid.Rows.Count > 0)
            {
                packageGrid.ClearSelection();
                packageGrid.CurrentCell = packageGrid.Rows[0].Cells[0];
                packageGrid.Rows[0].Selected = true;
            }
            else
            {
                suppressVersionEvents = true;
                versionList.Items.Clear();
                suppressVersionEvents = false;
                detailBox.Text = "没有符合当前名称和类型筛选条件的软件包。";
            }
        }

        private async Task LoadSelectedPackageAsync()
        {
            var item = SelectedCatalogItem();
            suppressVersionEvents = true;
            versionList.Items.Clear();
            if (item != null)
            {
                foreach (var version in (item.Versions ?? new string[0]))
                {
                    versionList.Items.Add(version, false);
                }
                if (versionList.Items.Count > 0)
                {
                    versionList.SelectedIndex = 0;
                }
            }
            suppressVersionEvents = false;
            if (item == null)
            {
                detailBox.Clear();
                return;
            }
            await LoadSelectedPackageDetailsAsync();
        }

        private async Task LoadSelectedPackageDetailsAsync()
        {
            var item = SelectedCatalogItem();
            if (item == null)
            {
                return;
            }
            var version = versionList.SelectedItem as string ?? item.Version;
            var requestSerial = ++detailRequestSerial;
            detailBox.Text = "正在读取 " + item.DisplayName + " " + version + "…";
            try
            {
                CockpitCatalogItem details;
                if (!previewMode)
                {
                    details = await Task.Run(() =>
                        service.ReadCockpitPackageDetails(item, version));
                }
                else
                {
                    details = item;
                }
                if (requestSerial != detailRequestSerial ||
                    !ReferenceEquals(item, SelectedCatalogItem()))
                {
                    return;
                }
                detailBox.Text = FormatDetails(details, version);
            }
            catch (Exception ex)
            {
                if (requestSerial != detailRequestSerial)
                {
                    return;
                }
                detailBox.Text =
                    FormatDetails(item, version) +
                    Environment.NewLine +
                    Environment.NewLine +
                    "官方详情接口暂不可用：" + ex.Message;
            }
        }

        private void AddCheckedVersionsToQueue()
        {
            var item = SelectedCatalogItem();
            if (item == null)
            {
                report("请先选择在线软件包。", false);
                return;
            }
            var versions = versionList.CheckedItems
                .Cast<object>()
                .Select(Convert.ToString)
                .ToList();
            if (versions.Count == 0 && versionList.SelectedItem != null)
            {
                versions.Add(Convert.ToString(versionList.SelectedItem));
            }
            if (versions.Count == 0)
            {
                report("请勾选至少一个精确版本。", false);
                return;
            }
            var added = EnqueueSelections(versions.Select(version =>
                new CockpitDownloadSelection
                {
                    Identifier = item.Identifier,
                    DisplayName = item.DisplayName,
                    Version = version,
                    Type = item.Type,
                    FileName = BuildVersionFileName(item, version),
                    Tags = item.Tags,
                }));
            report(
                added > 0
                    ? "已加入批量下载队列：" + added + " 项。"
                    : "所选精确版本已在下载队列中。",
                true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                actionToolTip.Dispose();
                if (downloadCancellation != null)
                {
                    try
                    {
                        downloadCancellation.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                }
            }
            base.Dispose(disposing);
        }

        private async Task DownloadQueueAsync()
        {
            if (!EnsureCockpitAvailable())
            {
                return;
            }
            if (queue.Count == 0)
            {
                report("批量下载队列为空。", false);
                return;
            }
            if (snapshot == null || !snapshot.LoggedIn)
            {
                report(
                    "请先点击“启动并登录”或“浏览器授权”，" +
                    "完成 KUKA 登录后刷新在线目录。",
                    false);
                return;
            }

            downloadCancellation = new CancellationTokenSource();
            SetDownloadRunning(true);
            SetProgress(0);
            try
            {
                var count = queue.Count;
                progressLabel.Text = "0 / " + count + " · 正在提交";
                report(
                    "批量下载已启动，共 " + count + " 个精确版本。",
                    true);
                var result = await Task.Run(() =>
                    service.DownloadCockpitPackages(
                        queue.ToArray(),
                        delegate(CockpitDownloadItemResult item, int completed, int total)
                        {
                            if (IsDisposed || !IsHandleCreated)
                            {
                                return;
                            }
                            try
                            {
                                BeginInvoke((Action)delegate
                                {
                                    if (IsDisposed || !IsHandleCreated)
                                    {
                                        return;
                                    }
                                    SetProgress(Math.Min(
                                        100,
                                        total == 0
                                            ? 0
                                            : completed * 100 / total));
                                    progressLabel.Text =
                                        completed + " / " + total +
                                        " · " + item.Version;
                                    UpdateQueueResult(item);
                                });
                            }
                            catch (InvalidOperationException)
                            {
                            }
                        },
                        downloadCancellation.Token));
                if (result.Cancelled)
                {
                    progressLabel.Text = "已取消";
                    report(
                        "批量下载已取消；已完成的文件仍保留在 Cockpit Downloads。",
                        false);
                    return;
                }
                report(
                    result.Success
                        ? "批量下载完成：" + result.Completed + " 个版本全部校验通过。"
                        : "批量下载完成：" + result.Completed + " 个成功，" +
                          result.Failed + " 个失败。",
                    result.Success);
                progressLabel.Text = result.Completed + " / " + count + " 完成";
            }
            catch (OperationCanceledException)
            {
                progressLabel.Text = "已取消";
                report("批量下载已取消；已完成的文件仍保留在 Cockpit Downloads。", false);
            }
            catch (Exception ex)
            {
                progressLabel.Text = "下载失败";
                report("批量下载启动失败：" + ex.Message, false);
            }
            finally
            {
                SetDownloadRunning(false);
                downloadCancellation.Dispose();
                downloadCancellation = null;
            }
        }

        private void UpdateQueueResult(CockpitDownloadItemResult result)
        {
            foreach (DataGridViewRow row in queueGrid.Rows)
            {
                var selection = row.Tag as CockpitDownloadSelection;
                if (selection != null &&
                    string.Equals(
                        selection.Identifier,
                        result.Identifier,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        selection.Version,
                        result.Version,
                        StringComparison.OrdinalIgnoreCase))
                {
                    row.Cells[3].Value = result.Cancelled
                        ? "已取消"
                        : result.Success
                            ? "已下载 · 哈希/版本通过"
                            : "失败 · " + result.Message;
                    row.DefaultCellStyle.ForeColor = result.Success
                        ? SuccessColor
                        : WarningColor;
                    break;
                }
            }
        }

        private void RemoveSelectedQueueItem()
        {
            var selected = queueGrid.SelectedRows
                .Cast<DataGridViewRow>()
                .Select(row => row.Tag as CockpitDownloadSelection)
                .Where(item => item != null)
                .ToList();
            foreach (var item in selected)
            {
                queue.Remove(item);
            }
            RefreshQueueGrid();
        }

        private void RefreshQueueGrid()
        {
            queueGrid.Rows.Clear();
            foreach (var item in queue)
            {
                var index = queueGrid.Rows.Add(
                    item.DisplayName,
                    item.Version,
                    item.Type,
                    "等待下载");
                queueGrid.Rows[index].Tag = item;
            }
        }

        private void SetDownloadRunning(bool running)
        {
            var available = previewMode ||
                service.Paths.CockpitFeatureAvailable;
            refreshButton.Enabled = !running && available;
            loginButton.Enabled = !running &&
                !previewMode &&
                available &&
                (snapshot == null || !snapshot.LoggedIn);
            addButton.Enabled = !running && available;
            downloadButton.Enabled =
                !running &&
                available &&
                (previewMode ||
                 (snapshot != null && snapshot.LoggedIn));
            cancelButton.Enabled = running;
            filterBox.Enabled = !running && available;
            typeFilterBox.Enabled = !running && available;
            packageGrid.Enabled = !running && available;
            versionList.Enabled = !running && available;
        }

        private bool EnsureCockpitAvailable()
        {
            if (previewMode || service.Paths.CockpitFeatureAvailable)
            {
                return true;
            }
            UpdateDependencyState();
            report(
                "未安装 iiQWorks.Cockpit 1.4，在线目录、登录和批量下载功能不可用。",
                false);
            return false;
        }

        private void UpdateDependencyState()
        {
            if (previewMode)
            {
                return;
            }
            var paths = service.Paths;
            var available = paths.CockpitFeatureAvailable;
            var version = string.IsNullOrWhiteSpace(
                    paths.CockpitProductVersion)
                ? null
                : paths.CockpitProductVersion;
            connectionState.Text = available
                ? "Cockpit " + (version ?? "已安装") + " · 可用"
                : "Cockpit 1.4 · 未安装";
            connectionState.ForeColor = available
                ? SuccessColor
                : WarningColor;
            loginButton.Text = string.Empty;
            var loginHint = available
                ? "启动并登录"
                : "Cockpit 未安装";
            loginButton.AccessibleDescription = loginHint;
            actionToolTip.SetToolTip(loginButton, loginHint);
            loginButton.Enabled = available;
            refreshButton.Enabled = available;
            addButton.Enabled = available;
            downloadButton.Enabled = false;
            cancelButton.Enabled = false;
            filterBox.Enabled = available;
            typeFilterBox.Enabled = available;
            packageGrid.Enabled = available;
            versionList.Enabled = available;
        }

        private void SetProgress(int value)
        {
            var normalized = Math.Max(0, Math.Min(100, value));
            progressFill.Width =
                progressTrack.ClientSize.Width * normalized / 100;
        }

        private CockpitCatalogItem SelectedCatalogItem()
        {
            return packageGrid.SelectedRows.Count == 0
                ? null
                : packageGrid.SelectedRows[0].Tag as CockpitCatalogItem;
        }

        private static string BuildVersionFileName(
            CockpitCatalogItem item,
            string version)
        {
            string exactFileName;
            if (item.FileNamesByVersion.TryGetValue(
                    version ?? string.Empty,
                    out exactFileName) &&
                !string.IsNullOrWhiteSpace(exactFileName))
            {
                return exactFileName;
            }
            if (!string.IsNullOrWhiteSpace(item.FileName) &&
                string.Equals(
                    version,
                    item.Version,
                    StringComparison.OrdinalIgnoreCase))
            {
                return item.FileName;
            }
            var extension = string.Equals(
                item.Type,
                "kop",
                StringComparison.OrdinalIgnoreCase)
                ? ".kop"
                : string.Empty;
            return (item.Identifier ?? item.DisplayName) + "_" +
                version + extension;
        }

        private static string FormatDetails(
            CockpitCatalogItem item,
            string version)
        {
            var lines = new List<string>
            {
                (item.DisplayName ?? item.Identifier) + "  " + version,
                "类型：" + FormatPackageType(item.Type),
            };
            if (!string.IsNullOrWhiteSpace(item.Description))
            {
                lines.Add(string.Empty);
                lines.Add(item.Description);
            }
            else
            {
                lines.Add(string.Empty);
                lines.Add(
                    "当前官方索引未提供文字介绍。完成 Cockpit 浏览器授权后首次读取，" +
                    "工具箱会把完整介绍、文档与依赖信息安全缓存到本机；" +
                    "此后 Cockpit 未运行时仍可查看。");
            }
            lines.Add(string.Empty);
            string exactFileName;
            if (item.FileNamesByVersion.TryGetValue(
                    version ?? string.Empty,
                    out exactFileName) &&
                !string.IsNullOrWhiteSpace(exactFileName))
            {
                lines.Add("文件：" + exactFileName);
            }
            else if (string.Equals(
                         version,
                         item.Version,
                         StringComparison.OrdinalIgnoreCase) &&
                     !string.IsNullOrWhiteSpace(item.FileName))
            {
                lines.Add("文件：" + item.FileName);
            }
            if (!string.IsNullOrWhiteSpace(item.UploadedAt))
            {
                lines.Add("上传时间：" + item.UploadedAt);
            }
            if (item.Tags != null && item.Tags.Length > 0)
            {
                lines.Add("标签：" + string.Join("、", item.Tags));
            }
            if (!string.IsNullOrWhiteSpace(item.Author))
            {
                lines.Add("作者：" + item.Author);
            }
            if (!string.IsNullOrWhiteSpace(item.ArticleNumber))
            {
                lines.Add("物料号：" + item.ArticleNumber);
            }
            if (!string.IsNullOrWhiteSpace(item.ReleaseNotes))
            {
                lines.Add(string.Empty);
                lines.Add("版本说明：" + item.ReleaseNotes);
            }
            if (!string.IsNullOrWhiteSpace(item.DocumentationUrl))
            {
                lines.Add(string.Empty);
                lines.Add("文档：" + item.DocumentationUrl);
            }
            if (item.Dependencies.Count > 0)
            {
                lines.Add(string.Empty);
                lines.Add("依赖与系统适配：");
                lines.AddRange(item.Dependencies.Select(
                    dependency => "  • " + dependency));
            }
            else
            {
                lines.Add(string.Empty);
                lines.Add(
                    "依赖与系统适配：当前数据源未声明；登录 Cockpit 后首次读取可补全，" +
                    "并保留在工具箱详情缓存中。");
            }
            if (!string.IsNullOrWhiteSpace(item.ChecksumSha256))
            {
                lines.Add(string.Empty);
                lines.Add("SHA-256（官方索引）：" + item.ChecksumSha256);
            }
            return string.Join(Environment.NewLine, lines);
        }

        private string SelectedPackageType()
        {
            var option = typeFilterBox == null
                ? null
                : typeFilterBox.SelectedItem as CatalogTypeOption;
            return option == null ? string.Empty : option.Value;
        }

        private static string NormalizeCatalogTypeValue(string value)
        {
            return (value ?? string.Empty)
                .Trim()
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();
        }

        private static int TypeSortOrder(string value)
        {
            switch (NormalizeCatalogTypeValue(value))
            {
                case "application": return 0;
                case "bundle": return 1;
                case "devicedescription": return 2;
                case "kop": return 3;
                case "kip": return 4;
                case "os": return 5;
                case "script": return 6;
                case "swu": return 7;
                case "vcmx": return 8;
                default: return 100;
            }
        }

        private static string FormatPackageType(string value)
        {
            switch (NormalizeCatalogTypeValue(value))
            {
                case "application": return "Application";
                case "bundle": return "Bundle";
                case "devicedescription": return "Device Description";
                case "kop": return "KOP";
                case "kip": return "KIP";
                case "os": return "OS";
                case "script": return "Script";
                case "swu": return "SWU";
                case "vcmx": return "VCMX";
                default:
                    return string.IsNullOrWhiteSpace(value)
                        ? "未知"
                        : value.Trim();
            }
        }

        private static Panel NewPanel(Color color)
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = color,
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

        private static Button NewButton(string text, bool accent)
        {
            return ToolboxTheme.CreateButton(text, accent);
        }

        private static DataGridView NewGrid()
        {
            return new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                BackgroundColor = GridColor,
                BorderStyle = BorderStyle.FixedSingle,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
                ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = HeaderColor,
                    ForeColor = TextColor,
                    SelectionBackColor = HeaderColor,
                    SelectionForeColor = TextColor,
                    Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                },
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    BackColor = GridColor,
                    ForeColor = TextColor,
                    SelectionBackColor = Color.FromArgb(91, 50, 28),
                    SelectionForeColor = Color.White,
                    Font = new Font("Microsoft YaHei UI", 8.5F),
                },
                EnableHeadersVisualStyles = false,
                GridColor = Color.FromArgb(42, 54, 68),
                MultiSelect = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                RowTemplate = { Height = 30 },
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            };
        }

        private static DataGridViewTextBoxColumn NewTextColumn(
            string name,
            string header,
            int width)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                Width = width,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            };
        }
    }
}
