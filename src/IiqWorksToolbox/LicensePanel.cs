using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class LicensePanel : UserControl
    {
        private static readonly Color WindowColor = Color.FromArgb(15, 20, 27);
        private static readonly Color CardColor = Color.FromArgb(25, 32, 42);
        private static readonly Color OutlineColor = Color.FromArgb(234, 105, 34);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color AccentColor = Color.FromArgb(234, 105, 34);
        private static readonly Color AccentSelectionColor =
            Color.FromArgb(91, 50, 28);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);

        private readonly ToolboxService service;
        private readonly Action<string, bool> report;
        private readonly Label toolState;
        private readonly Label modeState;
        private readonly TextBox details;
        private readonly ComboBox productKeys;
        private readonly TextBox newKey;
        private readonly TextBox networkServer;
        private readonly TextBox borrowTarget;
        private readonly NumericUpDown borrowDays;
        private readonly ComboBox borrowedLicenses;
        private readonly Button refreshButton;
        private readonly TabControl pages;
        private readonly DataGridView modeGrid;
        private readonly CheckedListBox cacheList;
        private readonly Label cacheState;
        private LicenseStatusInfo currentStatus;

        internal LicensePanel(
            ToolboxService service,
            Action<string, bool> report)
        {
            this.service = service;
            this.report = report;
            Dock = DockStyle.Fill;
            BackColor = WindowColor;

            pages = new DarkTabControl(
                WindowColor,
                Color.FromArgb(18, 24, 31),
                Color.FromArgb(31, 42, 54),
                TextColor,
                MutedColor,
                OutlineColor)
            {
                Dock = DockStyle.Fill,
                Font = new Font("Microsoft YaHei UI", 8.7F, FontStyle.Bold),
                ItemSize = new Size(148, 34),
                SizeMode = TabSizeMode.Fixed,
                Padding = new Point(12, 5),
            };
            Controls.Add(pages);

            var overview = NewPage("状态与模式");
            var keys = NewPage("激活与更换");
            var network = NewPage("网络与借用");
            var maintenance = NewPage("缓存维护");
            pages.TabPages.Add(overview);
            pages.TabPages.Add(keys);
            pages.TabPages.Add(network);
            pages.TabPages.Add(maintenance);

            toolState = NewLabel(
                "许可证工具：检查中",
                10F,
                FontStyle.Bold,
                TextColor);
            toolState.Location = new Point(22, 22);
            toolState.AutoSize = true;
            overview.Controls.Add(toolState);

            modeState = NewLabel(
                "运行模式：读取中",
                9F,
                FontStyle.Bold,
                MutedColor);
            modeState.Location = new Point(22, 50);
            modeState.AutoSize = true;
            overview.Controls.Add(modeState);

            refreshButton = NewButton("刷新许可证状态", true);
            refreshButton.Location = new Point(22, 78);
            refreshButton.Size = new Size(170, 38);
            refreshButton.Click += async delegate
            {
                await RefreshLicenseStatusAsync();
            };
            overview.Controls.Add(refreshButton);

            var sync = NewButton("在线同步", false);
            sync.Location = new Point(202, 78);
            sync.Size = new Size(125, 38);
            sync.Click += async delegate
            {
                if (!Authorize("在线同步许可证"))
                {
                    return;
                }
                await RunAsync(() => service.SynchronizeLicenses());
            };
            overview.Controls.Add(sync);

            var renew = NewButton("续期全部", false);
            renew.Location = new Point(337, 78);
            renew.Size = new Size(125, 38);
            renew.Click += async delegate
            {
                if (!Authorize("续期全部许可证"))
                {
                    return;
                }
                await RunAsync(() => service.RenewLicenses());
            };
            overview.Controls.Add(renew);

            modeGrid = NewModeGrid();
            modeGrid.Location = new Point(22, 132);
            modeGrid.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            modeGrid.Width = 690;
            modeGrid.Height = 176;
            modeGrid.CellContentClick += ModeGridCellContentClick;
            overview.Controls.Add(modeGrid);

            details = new TextBox
            {
                Location = new Point(22, 322),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom |
                    AnchorStyles.Left,
                Width = 690,
                Height = 234,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 8.7F),
                Text = "点击“刷新许可证状态”读取信息；产品密钥只显示掩码，不写入日志或设置文件。",
            };
            overview.Controls.Add(details);
            Action fitOverviewContent = delegate
            {
                var contentWidth = Math.Max(
                    620,
                    overview.ClientSize.Width - modeGrid.Left - 22);
                modeGrid.Width = contentWidth;
                details.Width = contentWidth;
            };
            overview.Resize += delegate { fitOverviewContent(); };
            fitOverviewContent();

            AddSectionTitle(keys, "已有许可证", 22);
            productKeys = NewComboBox();
            productKeys.Location = new Point(22, 58);
            productKeys.Width = 690;
            keys.Controls.Add(productKeys);

            var deactivate = NewButton("停用所选许可证", false);
            deactivate.Location = new Point(22, 105);
            deactivate.Size = new Size(175, 38);
            deactivate.Click += async delegate { await DeactivateSelectedAsync(); };
            keys.Controls.Add(deactivate);

            var remove = NewButton("移除已停用记录", false);
            remove.Location = new Point(207, 105);
            remove.Size = new Size(175, 38);
            remove.Click += async delegate { await RemoveSelectedAsync(); };
            keys.Controls.Add(remove);

            AddSectionTitle(keys, "新产品密钥", 172);
            newKey = new TextBox
            {
                Location = new Point(22, 208),
                Width = 690,
                Height = 32,
                UseSystemPasswordChar = true,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 10F),
            };
            keys.Controls.Add(newKey);

            var activate = NewButton("激活新许可证", true);
            activate.Location = new Point(22, 256);
            activate.Size = new Size(175, 40);
            activate.Click += async delegate { await ActivateNewAsync(); };
            keys.Controls.Add(activate);

            var replace = NewButton("验证并更换所选", false);
            replace.Location = new Point(207, 256);
            replace.Size = new Size(190, 40);
            replace.Click += async delegate { await ReplaceSelectedAsync(); };
            keys.Controls.Add(replace);

            var keyHint = NewLabel(
                "更换会先在线验证新密钥，再停用所选密钥并激活新密钥；失败时尝试恢复原密钥。",
                8.3F,
                FontStyle.Regular,
                MutedColor);
            keyHint.Location = new Point(24, 316);
            keyHint.AutoSize = true;
            keys.Controls.Add(keyHint);

            AddSectionTitle(network, "浮动网络许可证服务器", 22);
            networkServer = NewTextBox();
            networkServer.Location = new Point(22, 58);
            networkServer.Width = 440;
            network.Controls.Add(networkServer);

            var saveServer = NewButton("保存服务器", true);
            saveServer.Location = new Point(474, 54);
            saveServer.Size = new Size(116, 36);
            saveServer.Click += async delegate
            {
                if (!Authorize("保存网络许可证服务器"))
                {
                    return;
                }
                await RunAsync(() =>
                    service.ConfigureNetworkLicenseServer(networkServer.Text));
            };
            network.Controls.Add(saveServer);

            var disableServer = NewButton("停用", false);
            disableServer.Location = new Point(600, 54);
            disableServer.Size = new Size(82, 36);
            disableServer.Click += async delegate
            {
                if (!Authorize("停用网络许可证服务器"))
                {
                    return;
                }
                await RunAsync(() =>
                    service.ConfigureNetworkLicenseServer("-"));
            };
            network.Controls.Add(disableServer);

            AddSectionTitle(network, "借用许可证（离线使用）", 120);
            borrowTarget = NewTextBox();
            borrowTarget.Location = new Point(22, 156);
            borrowTarget.Width = 440;
            network.Controls.Add(borrowTarget);

            borrowDays = new NumericUpDown
            {
                Location = new Point(474, 156),
                Width = 92,
                Minimum = 1,
                Maximum = 365,
                Value = 7,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
            };
            network.Controls.Add(borrowDays);

            var borrow = NewButton("借用", true);
            borrow.Location = new Point(578, 152);
            borrow.Size = new Size(104, 36);
            borrow.Click += async delegate
            {
                if (!Authorize("借用离线许可证"))
                {
                    return;
                }
                await RunAsync(() =>
                    service.BorrowLicense(
                        borrowTarget.Text,
                        Decimal.ToInt32(borrowDays.Value)));
            };
            network.Controls.Add(borrow);

            AddSectionTitle(network, "已借用记录", 220);
            borrowedLicenses = NewComboBox();
            borrowedLicenses.Location = new Point(22, 256);
            borrowedLicenses.Width = 660;
            network.Controls.Add(borrowedLicenses);

            var returnSelected = NewButton("归还所选", false);
            returnSelected.Location = new Point(22, 304);
            returnSelected.Size = new Size(150, 38);
            returnSelected.Click += async delegate
            {
                var item = borrowedLicenses.SelectedItem as CommuterLicenseInfo;
                if (item == null)
                {
                    report("没有选中借用记录。", false);
                    return;
                }
                if (!Authorize("归还所选借用许可证"))
                {
                    return;
                }
                await RunAsync(() =>
                    service.ReturnBorrowedLicense(item.Index));
            };
            network.Controls.Add(returnSelected);

            var returnAll = NewButton("归还全部", false);
            returnAll.Location = new Point(182, 304);
            returnAll.Size = new Size(150, 38);
            returnAll.Click += async delegate
            {
                if (!Authorize("归还全部借用许可证"))
                {
                    return;
                }
                if (!Confirm("确认归还本机全部借用许可证吗？"))
                {
                    return;
                }
                await RunAsync(() => service.ReturnAllBorrowedLicenses());
            };
            network.Controls.Add(returnAll);

            var borrowHint = NewLabel(
                "借用/归还仅适用于浮动网络许可证；独立产品密钥不会启用借用状态。",
                8.3F,
                FontStyle.Regular,
                MutedColor);
            borrowHint.Location = new Point(24, 365);
            borrowHint.AutoSize = true;
            network.Controls.Add(borrowHint);

            AddSectionTitle(maintenance, "许可证界面缓存", 22);
            cacheState = NewLabel(
                "仅识别许可证专用 EBWebView 缓存；产品密钥、AppLicense 和 Cockpit 登录数据永不纳入。",
                8.3F,
                FontStyle.Regular,
                MutedColor);
            cacheState.Location = new Point(22, 58);
            cacheState.AutoSize = true;
            maintenance.Controls.Add(cacheState);

            cacheList = new CheckedListBox
            {
                Location = new Point(22, 92),
                Anchor = AnchorStyles.Top | AnchorStyles.Left |
                    AnchorStyles.Right,
                Width = 690,
                Height = 188,
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                CheckOnClick = true,
                Font = new Font("Consolas", 8.5F),
            };
            maintenance.Controls.Add(cacheList);

            var detectCaches = NewButton("重新检测缓存", false);
            detectCaches.Location = new Point(22, 296);
            detectCaches.Size = new Size(136, 38);
            detectCaches.Click += delegate { RefreshCacheCandidates(); };
            maintenance.Controls.Add(detectCaches);

            var resetCaches = NewButton("备份 ZIP 并重置", true);
            resetCaches.Location = new Point(170, 296);
            resetCaches.Size = new Size(180, 38);
            resetCaches.Click += async delegate
            {
                await BackupAndResetSelectedCachesAsync();
            };
            maintenance.Controls.Add(resetCaches);

            var importCaches = NewButton("导入缓存 ZIP", false);
            importCaches.Location = new Point(362, 296);
            importCaches.Size = new Size(150, 38);
            importCaches.Click += async delegate
            {
                await ImportCacheArchiveAsync();
            };
            maintenance.Controls.Add(importCaches);

            var cacheHint = NewLabel(
                "ZIP 由用户选择保存位置；可能含登录会话数据。导入前会自动保留回滚副本，绝不处理 AppLicense。",
                8.3F,
                FontStyle.Regular,
                MutedColor);
            cacheHint.Location = new Point(24, 352);
            cacheHint.AutoSize = true;
            maintenance.Controls.Add(cacheHint);

            UpdateModeState();
            UpdateToolState();
            RefreshCacheCandidates();
        }

        internal void ShowSection(int index)
        {
            if (index >= 0 && index < pages.TabPages.Count)
            {
                pages.SelectedIndex = index;
            }
        }

        internal void RefreshMode()
        {
            UpdateModeState();
            UpdateToolState();
        }

        private async Task RefreshLicenseStatusAsync()
        {
            refreshButton.Enabled = false;
            toolState.Text = "许可证工具：正在读取";
            try
            {
                currentStatus = await Task.Run(() => service.ReadLicenseStatus());
                toolState.Text = currentStatus.ActivatorFound
                    ? "许可证工具：已找到 · " + currentStatus.Summary
                    : "许可证工具：未安装/未找到软件";
                toolState.ForeColor = currentStatus.ActivatorFound
                    ? SuccessColor
                    : WarningColor;
                details.Text =
                    (currentStatus.DiagnosticSummary ?? string.Empty) +
                    Environment.NewLine +
                    Environment.NewLine +
                    currentStatus.SanitizedDetails;
                UpdateModeGrid();

                productKeys.Items.Clear();
                foreach (var key in currentStatus.ProductKeys)
                {
                    productKeys.Items.Add(key);
                }
                if (productKeys.Items.Count > 0)
                {
                    productKeys.SelectedIndex = 0;
                }

                borrowedLicenses.Items.Clear();
                foreach (var item in currentStatus.CommuterLicenses)
                {
                    borrowedLicenses.Items.Add(item);
                }
                if (borrowedLicenses.Items.Count > 0)
                {
                    borrowedLicenses.SelectedIndex = 0;
                }

                report(currentStatus.Summary, currentStatus.ExitCode == 0);
            }
            catch (Exception ex)
            {
                toolState.Text = "许可证工具：读取失败";
                toolState.ForeColor = WarningColor;
                details.Text = "无法读取许可证状态：" + ex.Message;
                report("许可证状态读取失败：" + ex.Message, false);
            }
            finally
            {
                refreshButton.Enabled = true;
            }
        }

        private async Task ActivateNewAsync()
        {
            if (!Authorize("激活新许可证"))
            {
                return;
            }
            var key = newKey.Text;
            newKey.Clear();
            await RunAsync(() => service.ActivateLicense(key));
            key = null;
        }

        private async Task DeactivateSelectedAsync()
        {
            var selected = productKeys.SelectedItem as LicenseKeyInfo;
            if (selected == null)
            {
                report("没有选中许可证。", false);
                return;
            }
            if (!Authorize("停用所选许可证"))
            {
                return;
            }
            if (!Confirm("确认在线停用所选许可证吗？停用后该席位才可转移。"))
            {
                return;
            }
            await RunAsync(() => service.DeactivateLicense(selected.ProductKey));
        }

        private async Task RemoveSelectedAsync()
        {
            var selected = productKeys.SelectedItem as LicenseKeyInfo;
            if (selected == null)
            {
                report("没有选中许可证。", false);
                return;
            }
            if (!Authorize("移除已停用许可证记录"))
            {
                return;
            }
            if (!Confirm("确认移除所选的已停用许可证记录吗？"))
            {
                return;
            }
            await RunAsync(() => service.RemoveLicense(selected.ProductKey));
        }

        private async Task ReplaceSelectedAsync()
        {
            var selected = productKeys.SelectedItem as LicenseKeyInfo;
            if (selected == null)
            {
                report("没有选中要更换的当前许可证。", false);
                return;
            }
            if (!Authorize("验证并更换许可证"))
            {
                return;
            }
            var replacement = newKey.Text;
            newKey.Clear();
            if (!Confirm(
                "确认更换许可证吗？工具会在线验证新密钥，然后停用当前密钥。"))
            {
                replacement = null;
                return;
            }
            await RunAsync(() =>
                service.ReplaceLicense(selected.ProductKey, replacement));
            replacement = null;
        }

        private async Task RunAsync(Func<OperationResult> operation)
        {
            try
            {
                var result = await Task.Run(operation);
                ToolboxAuditLog.Record(
                    "license",
                    "gui-operation",
                    result,
                    null);
                report(result.Message, result.Success);
                if (result.Success)
                {
                    await RefreshLicenseStatusAsync();
                }
            }
            catch (Exception ex)
            {
                ToolboxAuditLog.Record(
                    "license",
                    "gui-operation",
                    OperationResult.Fail(ex.Message),
                    null);
                report("许可证操作失败：" + ex.Message, false);
            }
        }

        private void SetMode(bool credential)
        {
            if (!Authorize(
                credential
                    ? "切换到账号凭据 / 订阅模式"
                    : "切换到独立 / 网络产品密钥模式"))
            {
                return;
            }
            try
            {
                OperationResult result;
                if (service.IsAdministrator())
                {
                    result = service.SetCredentialLicensingMode(credential);
                }
                else
                {
                    var authorization =
                        LicenseOperationGuard.CreateElevationAuthorization();
                    using (var process = Process.Start(
                        Program.CreateElevatedLicenseModeSwitchStartInfo(
                            service.Paths,
                            credential,
                            authorization)))
                    {
                        if (process == null)
                        {
                            report("无法启动管理员确认。", false);
                            return;
                        }
                        process.WaitForExit();
                        result = process.ExitCode == 0
                            ? OperationResult.Ok("许可证模式切换完成。", null)
                            : OperationResult.Fail(
                                "许可证模式未切换，退出码：" +
                                process.ExitCode + "。");
                    }
                }
                ToolboxAuditLog.Record(
                    "license",
                    credential
                        ? "switch-online-account"
                        : "switch-product-key",
                    result,
                    null);
                report(result.Message, result.Success);
                UpdateModeState();
                UpdateModeGrid();
            }
            catch (Win32Exception)
            {
                ToolboxAuditLog.Write(
                    "license",
                    "switch-mode",
                    false,
                    "用户取消管理员确认。",
                    null,
                    null);
                report("已取消管理员确认，许可证模式未修改。", false);
            }
            catch (Exception ex)
            {
                ToolboxAuditLog.Record(
                    "license",
                    "switch-mode",
                    OperationResult.Fail(ex.Message),
                    null);
                report("许可证模式切换失败：" + ex.Message, false);
            }
        }

        private void UpdateModeState()
        {
            try
            {
                var value = service.ReadCredentialLicensingMode();
                modeState.Text = value.HasValue
                    ? value.Value
                        ? "运行模式：账号凭据"
                        : "运行模式：独立/网络产品密钥"
                    : "运行模式：配置文件未找到或不可读";
                modeState.ForeColor = value.HasValue ? TextColor : WarningColor;
                UpdateModeGrid();
            }
            catch
            {
                modeState.Text = "运行模式：配置文件格式无效";
                modeState.ForeColor = WarningColor;
            }
        }

        private void UpdateToolState()
        {
            toolState.Text = service.Paths.ActivatorFound
                ? "许可证工具：已找到"
                : "许可证工具：未安装/未找到软件，可到“路径设置”指定";
            toolState.ForeColor = service.Paths.ActivatorFound
                ? SuccessColor
                : WarningColor;
        }

        private bool Confirm(string message)
        {
            return MessageBox.Show(
                    this,
                    message,
                    "iiQWorks.Sim 插件工具箱",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private bool Authorize(string action)
        {
            var authorized = LicenseOperationGuard.RequestAuthorization(
                this,
                action);
            if (!authorized)
            {
                report("已取消许可证操作，配置未修改。", false);
            }
            return authorized;
        }

        private void ModeGridCellContentClick(
            object sender,
            DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 ||
                e.ColumnIndex != modeGrid.Columns["Action"].Index)
            {
                return;
            }
            var mode = modeGrid.Rows[e.RowIndex].Tag as LicenseModeEntry;
            if (mode == null || mode.IsCurrent)
            {
                return;
            }
            if (mode.Kind == LicenseModeKind.CredentialSubscription)
            {
                SetMode(true);
            }
            else if (mode.Kind == LicenseModeKind.NodeLocked)
            {
                SetMode(false);
            }
            else
            {
                pages.SelectedIndex = 2;
                report(
                    mode.Kind == LicenseModeKind.NetworkServer
                        ? "请在“网络与借用”中配置许可证服务器；保存前需要口令确认。"
                        : "请在“网络与借用”中选择产品并设置离线借用天数。",
                    true);
            }
        }

        private void UpdateModeGrid()
        {
            modeGrid.Rows.Clear();
            List<LicenseModeEntry> modes;
            try
            {
                modes = service.ReadLicenseModes(currentStatus);
            }
            catch (Exception ex)
            {
                modeState.Text = "运行模式：读取失败 · " + ex.Message;
                modeState.ForeColor = WarningColor;
                return;
            }
            foreach (var mode in modes)
            {
                var index = modeGrid.Rows.Add(
                    mode.Name,
                    mode.State,
                    mode.Description,
                    mode.IsCurrent ? "当前模式" : "选择 / 配置");
                var row = modeGrid.Rows[index];
                row.Tag = mode;
                if (mode.IsCurrent)
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(38, 118, 89);
                    row.DefaultCellStyle.SelectionBackColor =
                        Color.FromArgb(38, 118, 89);
                    row.DefaultCellStyle.ForeColor = Color.White;
                }
            }
            var currentMode = modes.FirstOrDefault(mode => mode.IsCurrent);
            if (currentMode != null)
            {
                modeState.Text = "运行模式：" + currentMode.Name;
                if (currentStatus != null &&
                    currentStatus.NetworkServerEnabled == false &&
                    currentMode.Kind == LicenseModeKind.NodeLocked)
                {
                    modeState.Text += "（网络许可证开关已关闭）";
                }
                modeState.ForeColor = SuccessColor;
            }
        }

        private void RefreshCacheCandidates()
        {
            cacheList.Items.Clear();
            var candidates = service.DiscoverLicenseUiCaches();
            foreach (var candidate in candidates)
            {
                cacheList.Items.Add(candidate, true);
            }
            cacheState.Text = candidates.Count == 0
                ? "未发现可安全清理的许可证专用界面缓存；AppLicense 是实际许可证文件，已明确排除。"
                : "已发现 " + candidates.Count +
                  " 个许可证专用界面缓存。请选择后执行可恢复重置。";
            cacheState.ForeColor = candidates.Count == 0
                ? WarningColor
                : SuccessColor;
        }

        private LicenseCacheCandidate[] GetSelectedCaches()
        {
            return cacheList.CheckedItems
                .Cast<object>()
                .Select(item => item as LicenseCacheCandidate)
                .Where(item => item != null)
                .ToArray();
        }

        private async Task BackupAndResetSelectedCachesAsync()
        {
            var selected = GetSelectedCaches();
            if (selected.Length == 0)
            {
                report("未选择可安全重置的许可证界面缓存。", false);
                return;
            }
            if (!Authorize("备份并重置许可证激活界面缓存"))
            {
                return;
            }

            string archivePath;
            using (var dialog = new SaveFileDialog
            {
                Title = "保存许可证界面缓存备份",
                Filter = "ZIP 备份 (*.zip)|*.zip",
                AddExtension = true,
                DefaultExt = "zip",
                FileName = "iiQWorks-LicenseCache-" +
                    DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
                InitialDirectory = Environment.GetFolderPath(
                    Environment.SpecialFolder.MyDocuments),
                OverwritePrompt = true,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    report("已取消缓存备份与重置，未修改任何文件。", false);
                    return;
                }
                archivePath = Path.GetFullPath(dialog.FileName);
            }

            var result = await Task.Run(() =>
                service.BackupAndResetLicenseUiCaches(
                    selected,
                    archivePath));
            report(
                result.Message +
                (string.IsNullOrWhiteSpace(result.BackupPath)
                    ? string.Empty
                    : " 备份：" + result.BackupPath),
                result.Success);
            RefreshCacheCandidates();
        }

        private async Task ImportCacheArchiveAsync()
        {
            string archivePath;
            using (var dialog = new OpenFileDialog
            {
                Title = "选择许可证界面缓存备份",
                Filter = "iiQWorks 缓存 ZIP (*.zip)|*.zip",
                CheckFileExists = true,
                Multiselect = false,
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                archivePath = Path.GetFullPath(dialog.FileName);
            }

            if (!Authorize("导入许可证界面缓存 ZIP"))
            {
                return;
            }
            if (!Confirm(
                "只应导入由本工具生成且来源可信的缓存 ZIP。继续前请确认 iiQWorks.Sim 已关闭。"))
            {
                return;
            }

            var result = await Task.Run(() =>
                service.ImportLicenseUiCacheArchive(archivePath));
            report(
                result.Message +
                (string.IsNullOrWhiteSpace(result.BackupPath)
                    ? string.Empty
                    : " 回滚备份：" + result.BackupPath),
                result.Success);
            RefreshCacheCandidates();
        }

        private static DataGridView NewModeGrid()
        {
            var grid = new DataGridView
            {
                BackgroundColor = Color.FromArgb(17, 22, 29),
                BorderStyle = BorderStyle.FixedSingle,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
                MultiSelect = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                ScrollBars = ScrollBars.Vertical,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EnableHeadersVisualStyles = false,
                GridColor = Color.FromArgb(42, 54, 68),
                ColumnHeadersHeight = 31,
                RowTemplate = { Height = 34 },
            };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(31, 42, 54),
                ForeColor = TextColor,
                SelectionBackColor = Color.FromArgb(31, 42, 54),
                Font = new Font("Microsoft YaHei UI", 8.3F, FontStyle.Bold),
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                SelectionBackColor = AccentSelectionColor,
                SelectionForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 8.2F),
            };
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ModeName",
                HeaderText = "授权方式",
                Width = 150,
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ModeState",
                HeaderText = "状态",
                Width = 66,
            });
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Description",
                HeaderText = "说明",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = 340,
                MinimumWidth = 240,
            });
            grid.Columns.Add(new DataGridViewButtonColumn
            {
                Name = "Action",
                HeaderText = "操作",
                Width = 124,
                MinimumWidth = 112,
                Visible = true,
                FlatStyle = FlatStyle.Flat,
            });
            Action fitColumns = delegate
            {
                var available = Math.Max(580, grid.ClientSize.Width - 4);
                grid.Columns["ModeName"].Width = 150;
                grid.Columns["ModeState"].Width = 66;
                grid.Columns["Action"].Visible = true;
                grid.Columns["Action"].DisplayIndex = 3;
                grid.Columns["Action"].Width = 124;
                grid.Columns["Description"].Width = Math.Max(
                    240,
                    available - 150 - 66 - 124);
            };
            grid.Resize += delegate { fitColumns(); };
            grid.CellPainting += PaintModeActionCell;
            fitColumns();
            return grid;
        }

        private static void PaintModeActionCell(
            object sender,
            DataGridViewCellPaintingEventArgs e)
        {
            var grid = sender as DataGridView;
            if (grid == null ||
                e.RowIndex < 0 ||
                e.ColumnIndex != grid.Columns["Action"].Index)
            {
                return;
            }

            e.PaintBackground(e.ClipBounds, true);
            var text = Convert.ToString(e.FormattedValue) ?? string.Empty;
            var buttonBounds = new Rectangle(
                e.CellBounds.Left + 11,
                e.CellBounds.Top + 5,
                Math.Max(20, e.CellBounds.Width - 22),
                Math.Max(20, e.CellBounds.Height - 10));
            ToolboxTheme.PaintGridActionButton(
                e.Graphics,
                buttonBounds,
                text,
                text == "当前模式"
                    ? ToolboxButtonTone.Success
                    : ToolboxButtonTone.Secondary);
            e.Handled = true;
        }

        private void DrawNavigationTab(object sender, DrawItemEventArgs e)
        {
            var selected = e.Index == pages.SelectedIndex;
            var bounds = e.Bounds;
            using (var background = new SolidBrush(
                selected
                    ? Color.FromArgb(31, 42, 54)
                    : Color.FromArgb(18, 24, 31)))
            {
                e.Graphics.FillRectangle(background, bounds);
            }

            if (selected)
            {
                using (var accent = new SolidBrush(OutlineColor))
                {
                    e.Graphics.FillRectangle(
                        accent,
                        bounds.Left + 10,
                        bounds.Bottom - 3,
                        bounds.Width - 20,
                        3);
                }
            }

            TextRenderer.DrawText(
                e.Graphics,
                pages.TabPages[e.Index].Text,
                pages.Font,
                bounds,
                selected ? TextColor : MutedColor,
                TextFormatFlags.HorizontalCenter |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis);
        }

        private static TabPage NewPage(string text)
        {
            return new TabPage(text)
            {
                BackColor = WindowColor,
                Padding = new Padding(8),
            };
        }

        private static void AddSectionTitle(Control parent, string text, int y)
        {
            var label = NewLabel(text, 10F, FontStyle.Bold, TextColor);
            label.Location = new Point(22, y);
            label.AutoSize = true;
            parent.Controls.Add(label);
        }

        private static ComboBox NewComboBox()
        {
            return new DarkComboBox(
                Color.FromArgb(17, 22, 29),
                AccentSelectionColor,
                TextColor,
                MutedColor)
            {
                Font = new Font("Microsoft YaHei UI", 9F),
            };
        }

        private static TextBox NewTextBox()
        {
            return new TextBox
            {
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9.5F),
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
    }
}
