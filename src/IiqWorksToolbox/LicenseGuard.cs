using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal static class LicenseOperationGuard
    {
        private const string RequiredPassword = "kuka";

        internal static bool IsAuthorizedPassword(string value)
        {
            return string.Equals(
                value,
                RequiredPassword,
                StringComparison.Ordinal);
        }

        internal static bool RequestAuthorization(
            IWin32Window owner,
            string action)
        {
            using (var warning = new LicenseRiskWarningDialog(action))
            {
                if (warning.ShowDialog(owner) != DialogResult.OK)
                {
                    ToolboxAuditLog.Write(
                        "license",
                        action,
                        false,
                        "用户在五秒风险警示阶段取消操作。");
                    return false;
                }
            }

            using (var dialog = new LicensePasswordDialog(action))
            {
                var authorized =
                    dialog.ShowDialog(owner) == DialogResult.OK;
                ToolboxAuditLog.Write(
                    "license",
                    action,
                    authorized,
                    authorized
                        ? "五秒风险警示和密码验证均已通过。"
                        : "用户取消密码验证或密码不正确。");
                return authorized;
            }
        }

        internal static bool ShowWorkspaceNotice(IWin32Window owner)
        {
            using (var notice = new LicenseWorkspaceNoticeDialog())
            {
                var accepted = notice.ShowDialog(owner) == DialogResult.OK;
                ToolboxAuditLog.Write(
                    "license",
                    "workspace-notice",
                    accepted,
                    accepted
                        ? "已阅读许可证管理提示。"
                        : "用户取消进入许可证管理。"
                );
                return accepted;
            }
        }

        internal static string CreateElevationAuthorization()
        {
            var root = GetAuthorizationRoot();
            Directory.CreateDirectory(root);
            var path = Path.Combine(
                root,
                Guid.NewGuid().ToString("N") + ".token");
            var content = string.Join(
                "|",
                Environment.UserName,
                DateTime.UtcNow.Ticks.ToString(),
                Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return path;
        }

        internal static bool ValidateAndConsumeElevationAuthorization(
            string tokenPath)
        {
            if (string.IsNullOrWhiteSpace(tokenPath))
            {
                return false;
            }

            var root = Path.GetFullPath(GetAuthorizationRoot())
                .TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            var fullPath = Path.GetFullPath(tokenPath);
            if (!fullPath.StartsWith(
                    root,
                    StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    Path.GetExtension(fullPath),
                    ".token",
                    StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath))
            {
                return false;
            }

            try
            {
                var parts = File.ReadAllText(fullPath, Encoding.UTF8)
                    .Split('|');
                long ticks;
                if (parts.Length != 3 ||
                    !string.Equals(
                        parts[0],
                        Environment.UserName,
                        StringComparison.OrdinalIgnoreCase) ||
                    !long.TryParse(parts[1], out ticks))
                {
                    return false;
                }
                var created = new DateTime(ticks, DateTimeKind.Utc);
                var age = DateTime.UtcNow - created;
                return age >= TimeSpan.Zero &&
                    age <= TimeSpan.FromMinutes(3);
            }
            finally
            {
                try
                {
                    File.Delete(fullPath);
                }
                catch
                {
                }
            }
        }

        private static string GetAuthorizationRoot()
        {
            return Path.Combine(
                Path.GetTempPath(),
                "IiqWorksToolbox",
                "license-auth");
        }
    }

    internal sealed class LicenseWorkspaceNoticeDialog : Form
    {
        private readonly Button confirm;
        private readonly Timer countdownTimer;
        private int remainingSeconds;

        internal LicenseWorkspaceNoticeDialog()
        {
            remainingSeconds = 5;
            Text = "许可证管理提示";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(650, 410);
            BackColor = ToolboxTheme.Card;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = ToolboxTheme.Surface,
            };
            Controls.Add(titleBar);
            titleBar.BringToFront();

            var title = new Label
            {
                Text = "进入许可证管理",
                Location = new Point(18, 12),
                AutoSize = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    10.5F,
                    FontStyle.Bold),
                ForeColor = ToolboxTheme.Text,
            };
            titleBar.Controls.Add(title);

            var close = new Button
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 46,
                Font = new Font("Segoe UI", 13F),
                DialogResult = DialogResult.Cancel,
            };
            ToolboxTheme.ApplyIconButton(close);
            titleBar.Controls.Add(close);
            CancelButton = close;

            var heading = new Label
            {
                Text = "请先确认你了解许可证操作的影响",
                Location = new Point(26, 70),
                AutoSize = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    13F,
                    FontStyle.Bold),
                ForeColor = Color.FromArgb(245, 190, 67),
            };
            Controls.Add(heading);
            heading.BringToFront();

            var hint = new Label
            {
                Text = "状态查看和刷新是只读操作；真正修改时仍会再次要求风险确认和管理员口令。",
                Location = new Point(27, 105),
                Size = new Size(592, 38),
                ForeColor = ToolboxTheme.Muted,
            };
            Controls.Add(hint);
            hint.BringToFront();

            var warning = new TextBox
            {
                Location = new Point(27, 148),
                Size = new Size(596, 172),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Text =
                    "• 可以安全查看当前授权模式、产品密钥脱敏信息和借用状态。\r\n\r\n" +
                    "• 切换模式、激活或停用、借用或归还、缓存导入和重置都属于高风险操作。\r\n\r\n" +
                    "• 随意反复激活、删除或切换，可能导致 iiQWorks.Sim 无法启动、许可证无法归还，" +
                    "或需要许可证管理员人工修复。\r\n\r\n" +
                    "• 工具箱会记录操作结果，但不会把产品密钥、口令或完整本机路径写入日志。",
            };
            Controls.Add(warning);
            warning.BringToFront();

            confirm = ToolboxTheme.CreateButton(string.Empty, false);
            confirm.Size = new Size(180, 40);
            confirm.Location = new Point(
                (ClientSize.Width - confirm.Width) / 2,
                348);
            confirm.Enabled = false;
            confirm.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(confirm);
            confirm.BringToFront();
            AcceptButton = confirm;

            countdownTimer = new Timer { Interval = 1000 };
            countdownTimer.Tick += delegate
            {
                remainingSeconds--;
                if (remainingSeconds <= 0)
                {
                    remainingSeconds = 0;
                    countdownTimer.Stop();
                }
                UpdateConfirmState();
            };
            UpdateConfirmState();

        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            countdownTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                countdownTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private void UpdateConfirmState()
        {
            var ready = remainingSeconds == 0;
            confirm.Enabled = ready;
            confirm.Text = ready
                ? "我已了解，进入许可证管理"
                : "请阅读（" + remainingSeconds + " 秒）";
            confirm.UseVisualStyleBackColor = false;
            confirm.BackColor = ready
                ? ToolboxTheme.Accent
                : ToolboxTheme.DisabledButton;
            confirm.ForeColor = ready
                ? Color.White
                : ToolboxTheme.Muted;
            confirm.FlatAppearance.BorderSize = 0;
        }
    }

    internal sealed class LicenseRiskWarningDialog : Form
    {
        private readonly Button confirm;
        private readonly CheckBox acknowledgement;
        private readonly Timer countdownTimer;
        private int remainingSeconds;

        internal LicenseRiskWarningDialog(string action)
        {
            remainingSeconds = 5;
            Text = "许可证高风险操作警示";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(590, 425);
            BackColor = ToolboxTheme.Window;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = ToolboxTheme.Surface,
            };
            Controls.Add(titleBar);

            var dialogTitle = new Label
            {
                Text = "许可证高风险操作警示",
                Location = new Point(16, 11),
                AutoSize = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9.5F,
                    FontStyle.Bold),
                ForeColor = ToolboxTheme.Text,
            };
            titleBar.Controls.Add(dialogTitle);

            var close = new Button
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 42,
                Font = new Font("Segoe UI", 13F),
                DialogResult = DialogResult.Cancel,
            };
            ToolboxTheme.ApplyIconButton(close);
            titleBar.Controls.Add(close);

            var heading = new Label
            {
                Text = "请先阅读：这是高风险许可证操作",
                Location = new Point(24, 62),
                AutoSize = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    12F,
                    FontStyle.Bold),
                ForeColor = Color.FromArgb(245, 190, 67),
            };
            Controls.Add(heading);

            var actionLabel = new Label
            {
                Text = "即将执行：" + (action ?? "许可证变更"),
                Location = new Point(24, 96),
                AutoSize = false,
                Size = new Size(542, 24),
                AutoEllipsis = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9.5F,
                    FontStyle.Bold),
                ForeColor = ToolboxTheme.Accent,
            };
            Controls.Add(actionLabel);

            var warning = new TextBox
            {
                Location = new Point(24, 126),
                Size = new Size(542, 190),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Microsoft YaHei UI", 9F),
                Text =
                    "• 随意切换模式、删除文件或反复激活，可能导致 iiQWorks.Sim 无法启动。\r\n\r\n" +
                    "• 错误停用、借用或归还许可证，可能造成许可证席位无法归还、其他电脑无法使用，" +
                    "甚至需要许可证管理员人工修复。\r\n\r\n" +
                    "• 操作前必须关闭 iiQWorks.Sim/Engine，确认当前授权类型和备份位置；" +
                    "只执行你理解且被授权的操作。\r\n\r\n" +
                    "• 缓存维护只允许处理界面缓存；AppLicense 实际许可证和 Cockpit 登录数据严禁删除。",
            };
            Controls.Add(warning);

            acknowledgement = new CheckBox
            {
                Text = "我已看完并理解上述风险，确认不是随便试按。",
                Location = new Point(24, 330),
                AutoSize = false,
                Size = new Size(542, 32),
                ForeColor = ToolboxTheme.Text,
            };
            acknowledgement.CheckedChanged += delegate
            {
                UpdateConfirmState();
            };
            Controls.Add(acknowledgement);

            confirm = NewButton(string.Empty, false);
            confirm.Location = new Point(340, 375);
            confirm.Size = new Size(136, 34);
            confirm.Enabled = false;
            confirm.Click += delegate
            {
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(confirm);
            AcceptButton = confirm;

            var cancel = NewButton("取消", false);
            cancel.Location = new Point(486, 375);
            cancel.Size = new Size(80, 34);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            CancelButton = cancel;
            titleBar.BringToFront();

            countdownTimer = new Timer
            {
                Interval = 1000,
            };
            countdownTimer.Tick += delegate
            {
                remainingSeconds--;
                if (remainingSeconds <= 0)
                {
                    remainingSeconds = 0;
                    countdownTimer.Stop();
                }
                UpdateConfirmState();
            };
            UpdateConfirmState();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            countdownTimer.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                countdownTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        private void UpdateConfirmState()
        {
            var ready =
                remainingSeconds == 0 && acknowledgement.Checked;
            confirm.Enabled = ready;
            confirm.Text = remainingSeconds > 0
                ? "确认（" + remainingSeconds + "）"
                : acknowledgement.Checked
                    ? "确认并继续"
                    : "请勾选确认";
            confirm.UseVisualStyleBackColor = false;
            confirm.BackColor = ready
                ? ToolboxTheme.Accent
                : ToolboxTheme.DisabledButton;
            confirm.ForeColor = ready
                ? Color.White
                : ToolboxTheme.Muted;
            confirm.FlatAppearance.BorderSize = 0;
        }

        private static Button NewButton(string text, bool accent)
        {
            return ToolboxTheme.CreateButton(text, accent);
        }
    }

    internal sealed class LicensePasswordDialog : Form
    {
        private readonly TextBox password;

        internal LicensePasswordDialog(string action)
        {
            Text = "许可证操作确认";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(450, 245);
            BackColor = ToolboxTheme.Window;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = ToolboxTheme.Surface,
            };
            Controls.Add(titleBar);

            var dialogTitle = new Label
            {
                Text = "许可证操作确认",
                Location = new Point(16, 11),
                AutoSize = true,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9.5F,
                    FontStyle.Bold),
                ForeColor = ToolboxTheme.Text,
            };
            titleBar.Controls.Add(dialogTitle);

            var close = new Button
            {
                Text = "×",
                Dock = DockStyle.Right,
                Width = 42,
                Font = new Font("Segoe UI", 13F),
                DialogResult = DialogResult.Cancel,
            };
            ToolboxTheme.ApplyIconButton(close);
            titleBar.Controls.Add(close);

            var heading = new Label
            {
                Text = "受保护的许可证操作",
                Location = new Point(24, 62),
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold),
                ForeColor = ToolboxTheme.Accent,
            };
            Controls.Add(heading);

            var hint = new Label
            {
                Text = (action ?? "许可证变更") +
                    "\r\n请输入管理员口令；口令不会保存到文件或日志。",
                Location = new Point(24, 94),
                Size = new Size(380, 42),
                ForeColor = ToolboxTheme.Muted,
            };
            Controls.Add(hint);

            password = new TextBox
            {
                Location = new Point(24, 145),
                Size = new Size(402, 28),
                BackColor = ToolboxTheme.Surface,
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                UseSystemPasswordChar = true,
                Font = new Font("Consolas", 10F),
            };
            Controls.Add(password);

            var confirm = NewButton("确认", true);
            confirm.Location = new Point(246, 195);
            confirm.Click += delegate
            {
                if (!LicenseOperationGuard.IsAuthorizedPassword(password.Text))
                {
                    password.Clear();
                    ToolboxMessageDialog.ShowInformation(
                        this,
                        "许可证操作确认",
                        "口令不正确，许可证配置未修改。",
                        "知道了");
                    password.Focus();
                    return;
                }
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(confirm);

            var cancel = NewButton("取消", false);
            cancel.Location = new Point(346, 195);
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);

            AcceptButton = confirm;
            CancelButton = cancel;
            titleBar.BringToFront();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            password.Focus();
        }

        private static Button NewButton(string text, bool accent)
        {
            var button = ToolboxTheme.CreateButton(text, accent);
            button.Size = new Size(80, 32);
            return button;
        }
    }

    internal enum LicenseModeKind
    {
        NodeLocked,
        NetworkServer,
        CredentialSubscription,
        BorrowedOffline,
    }

    internal sealed class LicenseModeEntry
    {
        internal LicenseModeKind Kind { get; set; }
        internal string Name { get; set; }
        internal string State { get; set; }
        internal string Description { get; set; }
        internal bool IsCurrent { get; set; }
    }

    internal sealed class LicenseCacheCandidate
    {
        internal string Path { get; set; }
        internal long SizeBytes { get; set; }
        internal string Reason { get; set; }

        public override string ToString()
        {
            return Path + " · " + FormatBytes(SizeBytes);
        }

        private static string FormatBytes(long value)
        {
            if (value >= 1024L * 1024L)
            {
                return (value / (1024D * 1024D)).ToString("0.0") + " MB";
            }
            if (value >= 1024L)
            {
                return (value / 1024D).ToString("0.0") + " KB";
            }
            return value + " B";
        }
    }

    internal sealed partial class ToolboxService
    {
        internal List<LicenseModeEntry> ReadLicenseModes(
            LicenseStatusInfo status)
        {
            var credential = ReadCredentialLicensingMode();
            var current = DetermineCurrentLicenseMode(credential, status);

            return new List<LicenseModeEntry>
            {
                NewMode(
                    LicenseModeKind.NodeLocked,
                    "独立产品密钥",
                    "单机绑定；基础版/高级版均由产品密钥激活。",
                    current),
                NewMode(
                    LicenseModeKind.NetworkServer,
                    "网络许可证服务器",
                    "使用组织的浮动许可证服务器，可配置 host:port。",
                    current),
                NewMode(
                    LicenseModeKind.CredentialSubscription,
                    "账号凭据 / 订阅",
                    "使用 KUKA Center 账号凭据登录激活。",
                    current),
                NewMode(
                    LicenseModeKind.BorrowedOffline,
                    "借用离线许可证",
                    "浮动许可证的离线借用状态，不是独立的永久授权类型。",
                    current),
            };
        }

        internal static LicenseModeKind DetermineCurrentLicenseMode(
            bool? credential,
            LicenseStatusInfo status)
        {
            if (credential.GetValueOrDefault())
            {
                return LicenseModeKind.CredentialSubscription;
            }
            if (status != null && status.CommuterLicenses.Count > 0)
            {
                return LicenseModeKind.BorrowedOffline;
            }

            var network = status != null &&
                (status.NetworkServerEnabled == true ||
                 (!status.NetworkServerEnabled.HasValue &&
                  !string.IsNullOrWhiteSpace(status.NetworkServerHost)));
            return network
                ? LicenseModeKind.NetworkServer
                : LicenseModeKind.NodeLocked;
        }

        internal List<LicenseCacheCandidate> DiscoverLicenseUiCaches()
        {
            var candidates = new List<LicenseCacheCandidate>();
            var roots = new List<string>
            {
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "KUKA",
                    "License",
                    "EBWebView"),
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "KUKA",
                    "Licensing",
                    "EBWebView"),
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "Visual Components",
                    "Licensing",
                    "EBWebView"),
            };
            var overrideRoots = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_LICENSE_CACHE_ROOTS");
            if (!string.IsNullOrWhiteSpace(overrideRoots))
            {
                roots.AddRange(overrideRoots.Split(
                    new[] { ';' },
                    StringSplitOptions.RemoveEmptyEntries));
            }

            foreach (var root in roots
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(root) ||
                    !IsSafeLicenseCachePath(root))
                {
                    continue;
                }
                candidates.Add(new LicenseCacheCandidate
                {
                    Path = root,
                    SizeBytes = CalculateDirectorySize(root),
                    Reason = "许可证登录/激活界面 WebView 缓存",
                });
            }
            return candidates;
        }

        internal OperationResult ResetLicenseUiCaches(
            IEnumerable<LicenseCacheCandidate> selected)
        {
            var candidates = (selected ?? Enumerable.Empty<LicenseCacheCandidate>())
                .Where(item => item != null)
                .ToList();
            if (candidates.Count == 0)
            {
                return OperationResult.Fail(
                    "未发现可安全清理的许可证界面缓存；实际许可证文件不会被触碰。");
            }
            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真或许可证相关进程，未重置缓存：" +
                    string.Join("、", blockers));
            }

            var backupRoot = Path.Combine(
                paths.BackupRoot,
                "LicenseCache",
                DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(backupRoot);
            var moved = new List<Tuple<string, string>>();
            try
            {
                foreach (var candidate in candidates)
                {
                    var source = Path.GetFullPath(candidate.Path);
                    if (!Directory.Exists(source) ||
                        !IsSafeLicenseCachePath(source))
                    {
                        continue;
                    }
                    var target = Path.Combine(
                        backupRoot,
                        moved.Count.ToString("D2") + "-" +
                        Path.GetFileName(source));
                    Directory.Move(source, target);
                    moved.Add(Tuple.Create(source, target));
                }
                if (moved.Count == 0)
                {
                    return OperationResult.Fail(
                        "缓存目录已不存在或不在安全白名单内，未执行任何变更。");
                }
                return OperationResult.Ok(
                    "许可证界面缓存已移入可恢复备份；下次打开激活画面会重新初始化。",
                    backupRoot);
            }
            catch (Exception ex)
            {
                for (var index = moved.Count - 1; index >= 0; index--)
                {
                    try
                    {
                        if (!Directory.Exists(moved[index].Item1) &&
                            Directory.Exists(moved[index].Item2))
                        {
                            Directory.Move(
                                moved[index].Item2,
                                moved[index].Item1);
                        }
                    }
                    catch
                    {
                    }
                }
                return OperationResult.Fail(
                    "许可证缓存重置失败，已尝试回滚：" + ex.Message);
            }
        }

        private static LicenseModeEntry NewMode(
            LicenseModeKind kind,
            string name,
            string description,
            LicenseModeKind current)
        {
            return new LicenseModeEntry
            {
                Kind = kind,
                Name = name,
                State = kind == current ? "当前" : "可用",
                Description = description,
                IsCurrent = kind == current,
            };
        }

        private static bool IsSafeLicenseCachePath(string value)
        {
            var path = Path.GetFullPath(value);
            var local = Path.GetFullPath(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData))
                .TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (!path.StartsWith(
                    local,
                    StringComparison.OrdinalIgnoreCase) ||
                path.IndexOf(
                    "Cockpit",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf(
                    "AppLicense",
                    StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return false;
            }
            var licensingPath =
                path.IndexOf(
                    "license",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf(
                    "licensing",
                    StringComparison.OrdinalIgnoreCase) >= 0;
            return licensingPath &&
                string.Equals(
                    Path.GetFileName(path),
                    "EBWebView",
                    StringComparison.OrdinalIgnoreCase);
        }

        private static long CalculateDirectorySize(string root)
        {
            try
            {
                return Directory.EnumerateFiles(
                        root,
                        "*",
                        SearchOption.AllDirectories)
                    .Select(path =>
                    {
                        try
                        {
                            return new FileInfo(path).Length;
                        }
                        catch
                        {
                            return 0L;
                        }
                    })
                    .Sum();
            }
            catch
            {
                return 0L;
            }
        }
    }
}
