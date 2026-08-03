using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class RepositoryPanel : Panel
    {
        private static readonly Color WindowColor = Color.FromArgb(15, 20, 27);
        private static readonly Color SurfaceColor = Color.FromArgb(25, 32, 42);
        private static readonly Color BorderColor = Color.FromArgb(49, 62, 76);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color AccentColor = Color.FromArgb(234, 105, 34);
        private static readonly Color AccentSelectionColor =
            Color.FromArgb(91, 50, 28);

        private readonly ToolboxService service;
        private readonly Action refreshAll;
        private readonly Action<string, bool> reportStatus;
        private readonly Action<string> selectSimVersion;
        private readonly bool readOnlyMode;
        private readonly DataGridView repositoryGrid;
        private readonly TextBox filterTextBox;
        private readonly ComboBox versionComboBox;
        private readonly ComboBox profileComboBox;
        private readonly Button installButton;
        private readonly Button uninstallButton;
        private readonly Button openFolderButton;
        private readonly Label summaryLabel;
        private ToolboxStatus currentStatus;

        internal RepositoryPanel(
            ToolboxService service,
            Action refreshAll,
            Action<string, bool> reportStatus,
            Action<string> selectSimVersion,
            bool readOnlyMode = false)
        {
            this.service = service;
            this.refreshAll = refreshAll;
            this.reportStatus = reportStatus;
            this.selectSimVersion = selectSimVersion;
            this.readOnlyMode = readOnlyMode;

            Dock = DockStyle.Fill;
            Size = new Size(780, 640);
            BackColor = SurfaceColor;
            BorderStyle = BorderStyle.None;
            Font = new Font("Microsoft YaHei UI", 9F);
            var title = NewLabel(
                readOnlyMode ? "中央仓库浏览" : "软件包仓库管理",
                12F,
                FontStyle.Bold,
                TextColor);
            title.Location = new Point(22, 19);
            title.AutoSize = true;
            Controls.Add(title);

            summaryLabel = NewLabel(
                "正在扫描中央仓库……",
                8.4F,
                FontStyle.Regular,
                MutedColor);
            summaryLabel.Location = new Point(22, 69);
            summaryLabel.AutoSize = true;
            Controls.Add(summaryLabel);

            var filterLabel = NewLabel(
                "筛选",
                8.5F,
                FontStyle.Bold,
                MutedColor);
            filterLabel.Location = new Point(22, 105);
            filterLabel.AutoSize = true;
            Controls.Add(filterLabel);

            filterTextBox = new TextBox
            {
                Location = new Point(72, 101),
                Width = 250,
                Height = 30,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
            };
            filterTextBox.TextChanged += delegate { PopulateGrid(); };
            Controls.Add(filterTextBox);

            repositoryGrid = new DataGridView
            {
                Location = new Point(22, 143),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                    AnchorStyles.Left | AnchorStyles.Right,
                Width = 720,
                Height = 385,
                BackgroundColor = Color.FromArgb(17, 22, 29),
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
            };
            repositoryGrid.ColumnHeadersDefaultCellStyle =
                new DataGridViewCellStyle
                {
                    BackColor = Color.FromArgb(40, 48, 61),
                    ForeColor = MutedColor,
                    Font = new Font(
                        "Microsoft YaHei UI",
                        8.5F,
                        FontStyle.Bold),
                    SelectionBackColor = Color.FromArgb(40, 48, 61),
                    Alignment = DataGridViewContentAlignment.MiddleLeft,
                };
            repositoryGrid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(25, 31, 40),
                ForeColor = TextColor,
                SelectionBackColor = AccentSelectionColor,
                SelectionForeColor = Color.White,
                Padding = new Padding(8, 0, 8, 0),
            };
            repositoryGrid.RowTemplate.Height = 38;
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "软件包",
                Width = 195,
            });
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "软件包版本",
                Width = 125,
            });
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "状态",
                Width = 100,
            });
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "适配系统",
                Width = 330,
            });
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "引用（版本 / 配置）",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            });
            repositoryGrid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = "KOP 大小",
                Width = 95,
            });
            repositoryGrid.SelectionChanged +=
                delegate { UpdateButtons(); };
            Controls.Add(repositoryGrid);

            var versionLabel = NewLabel(
                "软件版本",
                8.5F,
                FontStyle.Bold,
                MutedColor);
            versionLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            versionLabel.Location = new Point(22, 548);
            versionLabel.AutoSize = true;
            Controls.Add(versionLabel);

            versionComboBox = new DarkComboBox(
                Color.FromArgb(17, 22, 29),
                AccentSelectionColor,
                TextColor,
                MutedColor)
            {
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Location = new Point(91, 544),
                Width = 175,
            };
            foreach (var version in service.Paths.AvailableSimVersions)
            {
                versionComboBox.Items.Add(version);
            }
            versionComboBox.SelectedItem =
                service.Paths.AvailableSimVersions.FirstOrDefault(item =>
                    string.Equals(
                        item.Version,
                        service.Paths.SimVersion,
                        StringComparison.OrdinalIgnoreCase));
            versionComboBox.SelectionChangeCommitted += delegate
            {
                var selected = versionComboBox.SelectedItem as SimVersionInfo;
                if (selected != null &&
                    !string.Equals(
                        selected.Version,
                        service.Paths.SimVersion,
                        StringComparison.OrdinalIgnoreCase))
                {
                    selectSimVersion(selected.Version);
                }
            };
            Controls.Add(versionComboBox);

            var profileLabel = NewLabel(
                "目标配置",
                8.5F,
                FontStyle.Bold,
                MutedColor);
            profileLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            profileLabel.Location = new Point(281, 548);
            profileLabel.AutoSize = true;
            Controls.Add(profileLabel);

            profileComboBox = new DarkComboBox(
                Color.FromArgb(17, 22, 29),
                AccentSelectionColor,
                TextColor,
                MutedColor)
            {
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Location = new Point(350, 544),
                Width = 160,
            };
            profileComboBox.SelectedIndexChanged +=
                delegate { UpdateButtons(); };
            Controls.Add(profileComboBox);

            installButton = NewButton("安装到所选配置", true);
            installButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            installButton.Location = new Point(525, 538);
            installButton.Size = new Size(160, 40);
            installButton.Click +=
                async delegate { await InstallSelectedAsync(); };
            Controls.Add(installButton);

            uninstallButton = NewButton("从当前配置卸载", false);
            uninstallButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            uninstallButton.Location = new Point(654, 538);
            uninstallButton.Size = new Size(165, 40);
            uninstallButton.Click +=
                async delegate { await UninstallSelectedAsync(); };
            Controls.Add(uninstallButton);

            openFolderButton = NewButton("打开仓库位置", false);
            openFolderButton.Anchor =
                AnchorStyles.Bottom | AnchorStyles.Right;
            openFolderButton.Location = new Point(602, 538);
            openFolderButton.Size = new Size(140, 40);
            openFolderButton.Click += delegate { OpenSelectedFolder(); };
            Controls.Add(openFolderButton);

            var hint = NewLabel(
                readOnlyMode
                    ? "V2 请在“配置管理”中从本地仓库拖入或移除；此页只读浏览。"
                    : "卸载只解除当前配置绑定；中央仓库文件保留，防止其他配置失效。",
                8.2F,
                FontStyle.Regular,
                MutedColor);
            hint.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            hint.Location = new Point(22, 592);
            hint.AutoSize = true;
            Controls.Add(hint);
            if (readOnlyMode)
            {
                // V2 keeps this route as a pure repository browser. Hiding the
                // legacy mutation controls avoids presenting disabled writers
                // and prevents their fixed button bounds from overlapping the
                // only action that remains valid here.
                profileLabel.Visible = false;
                profileComboBox.Visible = false;
                installButton.Visible = false;
                uninstallButton.Visible = false;
                openFolderButton.Text = "打开所选资源位置";
            }
        }

        internal void RefreshData(ToolboxStatus status)
        {
            currentStatus = status;
            RefreshVersionChoices();
            var selectedProfile = profileComboBox.SelectedItem as string;
            profileComboBox.Items.Clear();
            foreach (var profile in status.Profiles)
            {
                profileComboBox.Items.Add(profile.Name);
            }

            if (!string.IsNullOrWhiteSpace(selectedProfile) &&
                profileComboBox.Items.Contains(selectedProfile))
            {
                profileComboBox.SelectedItem = selectedProfile;
            }
            else if (!string.IsNullOrWhiteSpace(status.ActiveProfile) &&
                profileComboBox.Items.Contains(status.ActiveProfile))
            {
                profileComboBox.SelectedItem = status.ActiveProfile;
            }
            else if (profileComboBox.Items.Count > 0)
            {
                profileComboBox.SelectedIndex = 0;
            }

            summaryLabel.Text = string.IsNullOrWhiteSpace(
                    status.RepositoryError)
                ? "中央仓库：" + service.Paths.RepositoryRoot +
                    "  ·  " + status.RepositoryPackages.Count + " 个版本"
                : "仓库读取失败：" + status.RepositoryError;
            PopulateGrid();
        }

        internal void PrepareForVersionSwitch()
        {
            currentStatus = null;
            repositoryGrid.Rows.Clear();
            profileComboBox.Items.Clear();
            summaryLabel.Text =
                "正在读取 Sim " +
                service.Paths.SimVersionDisplay +
                " 软件包仓库……";
            installButton.Enabled = false;
            uninstallButton.Enabled = false;
            openFolderButton.Enabled = false;
            RefreshVersionChoices();
        }

        private void RefreshVersionChoices()
        {
            versionComboBox.BeginUpdate();
            try
            {
                versionComboBox.Items.Clear();
                foreach (var version in service.Paths.AvailableSimVersions)
                {
                    versionComboBox.Items.Add(version);
                }
                versionComboBox.SelectedItem =
                    service.Paths.AvailableSimVersions.FirstOrDefault(item =>
                        string.Equals(
                            item.Version,
                            service.Paths.SimVersion,
                            StringComparison.OrdinalIgnoreCase));
                if (versionComboBox.SelectedIndex < 0 &&
                    versionComboBox.Items.Count > 0)
                {
                    versionComboBox.SelectedIndex = 0;
                }
            }
            finally
            {
                versionComboBox.EndUpdate();
            }
        }

        private void PopulateGrid()
        {
            var selected = SelectedPackage();
            var selectedKey = selected == null
                ? null
                : selected.Name + "\n" + selected.Version;
            repositoryGrid.Rows.Clear();
            if (currentStatus == null)
            {
                return;
            }

            var filter = filterTextBox.Text.Trim();
            foreach (var package in currentStatus.RepositoryPackages.Where(
                item => string.IsNullOrWhiteSpace(filter) ||
                    item.Name.IndexOf(
                        filter,
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    item.Version.IndexOf(
                        filter,
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (item.ControllerCompatibility ?? string.Empty).IndexOf(
                        filter,
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (item.SimCompatibility ?? string.Empty).IndexOf(
                        filter,
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (item.SupportedKrcVersion ?? string.Empty).IndexOf(
                        filter,
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    item.ReferencedProfiles.Any(reference =>
                        reference.IndexOf(
                            filter,
                            StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                var state = !string.IsNullOrWhiteSpace(package.Error)
                    ? "文件异常"
                    : package.IsLoadedByActiveProfile
                        ? "当前已加载"
                        : package.ReferencedProfiles.Count > 0
                            ? "已被引用"
                            : "仓库可用";
                var references = package.ReferencedProfiles.Count == 0
                    ? "—"
                    : string.Join(", ", package.ReferencedProfiles);
                var index = repositoryGrid.Rows.Add(
                    package.Name,
                    package.Version,
                    state,
                    package.CompatibilitySummary,
                    references,
                    FormatBytes(package.SizeBytes));
                repositoryGrid.Rows[index].Tag = package;
                var toolTip =
                    "软件包版本: " + package.Version +
                    Environment.NewLine +
                    "适配控制器: " +
                    (string.IsNullOrWhiteSpace(
                            package.ControllerCompatibility)
                        ? "未声明"
                        : package.ControllerCompatibility) +
                    Environment.NewLine +
                    "适配 iiQWorks.Sim: " +
                    (string.IsNullOrWhiteSpace(package.SimCompatibility)
                        ? "未声明"
                        : package.SimCompatibility) +
                    Environment.NewLine +
                    "旧版 KRC 字段: " +
                    (string.IsNullOrWhiteSpace(package.SupportedKrcVersion)
                        ? "未声明"
                        : package.SupportedKrcVersion) +
                    Environment.NewLine +
                    "SHA-256: " +
                    (string.IsNullOrWhiteSpace(package.Sha256)
                        ? "不可用"
                        : package.Sha256) +
                    Environment.NewLine +
                    "路径: " + package.VersionRoot;
                foreach (DataGridViewCell cell in
                    repositoryGrid.Rows[index].Cells)
                {
                    cell.ToolTipText = toolTip;
                }
                if (selectedKey == package.Name + "\n" + package.Version)
                {
                    repositoryGrid.CurrentCell =
                        repositoryGrid.Rows[index].Cells[0];
                }
            }

            if (repositoryGrid.CurrentCell == null &&
                repositoryGrid.Rows.Count > 0)
            {
                repositoryGrid.Rows[0].Selected = true;
            }

            UpdateButtons();
        }

        private RepositoryPackageInfo SelectedPackage()
        {
            return repositoryGrid.SelectedRows.Count == 0
                ? null
                : repositoryGrid.SelectedRows[0].Tag as
                    RepositoryPackageInfo;
        }

        private void UpdateButtons()
        {
            var package = SelectedPackage();
            var profile = profileComboBox.SelectedItem as string;
            var blocked = currentStatus != null &&
                currentStatus.BlockingProcesses.Count > 0;
            var alreadyBound = package != null &&
                package.ReferencedProfiles.Any(name => string.Equals(
                    name,
                    service.Paths.SimVersion + " / " + profile,
                    StringComparison.OrdinalIgnoreCase));

            installButton.Enabled =
                !readOnlyMode &&
                package != null &&
                string.IsNullOrWhiteSpace(package.Error) &&
                File.Exists(package.KopPath) &&
                !string.IsNullOrWhiteSpace(profile) &&
                !alreadyBound &&
                !blocked;
            uninstallButton.Enabled =
                !readOnlyMode &&
                package != null &&
                package.IsLoadedByActiveProfile &&
                !blocked;
            openFolderButton.Enabled =
                package != null &&
                Directory.Exists(package.VersionRoot);
        }

        private async Task InstallSelectedAsync()
        {
            if (readOnlyMode)
            {
                reportStatus(
                    "V2 仓库浏览页只读；请在配置管理页从本地仓库拖入。",
                    false);
                return;
            }
            var package = SelectedPackage();
            var profile = profileComboBox.SelectedItem as string;
            if (package == null || string.IsNullOrWhiteSpace(profile))
            {
                reportStatus("请选择仓库软件包和目标配置。", false);
                return;
            }

            var confirmation = ToolboxMessageDialog.Confirm(
                this,
                "确认安装仓库软件包",
                "仓库软件包：" + package + "\r\n" +
                "软件包版本：" + package.Version + "\r\n" +
                "适配控制器：" + package.ControllerCompatibility + "\r\n" +
                "适配 iiQWorks.Sim：" + package.SimCompatibility + "\r\n" +
                "软件版本：iiQWorks.Sim " +
                    service.Paths.SimVersionDisplay + "\r\n" +
                "目标配置：" + profile + "\r\n\r\n" +
                "将通过 KUKA Cockpit 正式接口绑定到该配置。" +
                "iiQWorks.Sim 必须保持关闭。\r\n\r\n继续安装吗？",
                "确认安装",
                "取消");
            if (!confirmation)
            {
                return;
            }

            SetBusy(true);
            reportStatus("正在安装 " + package + " 到 " + profile + "……", true);
            var result = await Task.Run(() =>
                service.InstallKop(package.KopPath, profile, false));
            refreshAll();
            reportStatus(result.Message, result.Success);
            SetBusy(false);
        }

        private async Task UninstallSelectedAsync()
        {
            if (readOnlyMode)
            {
                reportStatus(
                    "V2 仓库浏览页只读；请在配置管理页拖出软件包。",
                    false);
                return;
            }
            var package = SelectedPackage();
            if (package == null || currentStatus == null)
            {
                reportStatus("请选择当前配置正在加载的软件包。", false);
                return;
            }

            var confirmation = ToolboxMessageDialog.Confirm(
                this,
                "确认从当前配置卸载",
                "当前配置：" + currentStatus.ActiveProfile + "\r\n" +
                "卸载软件包：" + package + "\r\n\r\n" +
                "只解除当前配置绑定，中央仓库版本不会删除。" +
                "操作前会备份完整配置。\r\n\r\n继续卸载吗？",
                "确认卸载",
                "取消",
                true);
            if (!confirmation)
            {
                return;
            }

            SetBusy(true);
            reportStatus("正在备份配置并卸载 " + package + "……", true);
            var result = await Task.Run(() =>
                service.RemovePackageFromActiveProfile(
                    currentStatus.ActiveProfile,
                    new OptionPackageInfo
                    {
                        Name = package.Name,
                        Version = package.Version,
                    },
                    false));
            refreshAll();
            reportStatus(result.Message, result.Success);
            SetBusy(false);
        }

        private void OpenSelectedFolder()
        {
            var package = SelectedPackage();
            if (package == null || !Directory.Exists(package.VersionRoot))
            {
                reportStatus("仓库版本目录不存在。", false);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = "\"" + package.VersionRoot + "\"",
                    UseShellExecute = true,
                });
                reportStatus("已打开仓库版本目录。", true);
            }
            catch (Exception ex)
            {
                reportStatus("打开仓库目录失败：" + ex.Message, false);
            }
        }

        private void SetBusy(bool busy)
        {
            repositoryGrid.Enabled = !busy;
            versionComboBox.Enabled = !busy;
            profileComboBox.Enabled = !busy && !readOnlyMode;
            filterTextBox.Enabled = !busy;
            if (busy)
            {
                installButton.Enabled = false;
                uninstallButton.Enabled = false;
                openFolderButton.Enabled = false;
            }
            else
            {
                UpdateButtons();
            }
        }

        private static string FormatBytes(long value)
        {
            if (value <= 0)
            {
                return "—";
            }

            if (value >= 1024L * 1024L)
            {
                return (value / (1024D * 1024D)).ToString("0.0") + " MB";
            }

            return (value / 1024D).ToString("0.0") + " KB";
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

        private static Button NewButton(string text, bool primary)
        {
            return ToolboxTheme.CreateButton(text, primary);
        }
    }
}
