using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class AboutDialog : Form
    {
        internal const string SupportEmail = "chaoxu.liang@kuka.com";

        private static readonly Color WindowColor = ToolboxTheme.Window;
        private static readonly Color TitleColor = ToolboxTheme.Surface;
        private static readonly Color CardColor = ToolboxTheme.Card;
        private static readonly Color InputColor = ToolboxTheme.Surface;
        private static readonly Color BorderColor = ToolboxTheme.Border;
        private static readonly Color AccentColor = ToolboxTheme.Accent;
        private static readonly Color AccentHoverColor = ToolboxTheme.AccentHover;
        private static readonly Color AccentSelectionColor =
            Color.FromArgb(91, 50, 28);
        private static readonly Color TextColor = ToolboxTheme.Text;
        private static readonly Color MutedColor = ToolboxTheme.Muted;
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);

        private readonly Label copyStatusLabel;
        private readonly Button closeButton;

        internal AboutDialog()
        {
            Text = "关于 iiQWorks.Sim 插件工具箱";
            Name = "AboutDialog";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(860, 560);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = WindowColor;
            ForeColor = TextColor;
            Font = new Font("Microsoft YaHei UI", 9F);
            KeyPreview = true;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);

            TrySetApplicationIcon();

            var titleBar = CreateTitleBar();
            Controls.Add(titleBar);

            var productTitle = new Label
            {
                AutoSize = true,
                Location = new Point(28, 58),
                Font = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold),
                ForeColor = TextColor,
                Text = "iiQWorks.Sim 插件工具箱",
            };
            Controls.Add(productTitle);

            var versionBadge = new Label
            {
                Location = new Point(687, 60),
                Size = new Size(145, 30),
                BackColor = AccentSelectionColor,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                ForeColor = AccentColor,
                Text = "版本 " + ReadDisplayVersion(),
                TextAlign = ContentAlignment.MiddleCenter,
            };
            Controls.Add(versionBadge);

            var subtitle = new Label
            {
                Location = new Point(30, 98),
                Size = new Size(800, 24),
                ForeColor = MutedColor,
                Text =
                    "KOP 配置、软件包仓库、许可证维护与 Cockpit 批量下载。",
            };
            Controls.Add(subtitle);

            var overviewCard = CreateCard(
                new Point(28, 130),
                new Size(500, 350));
            Controls.Add(overviewCard);
            AddOverviewContent(overviewCard);

            var contactCard = CreateCard(
                new Point(544, 130),
                new Size(288, 350));
            Controls.Add(contactCard);

            AddCardHeading(contactCard, "维护与支持");

            var contactHint = new Label
            {
                Location = new Point(20, 58),
                Size = new Size(248, 44),
                ForeColor = MutedColor,
                Text = "点击按钮即可复制工作邮箱，不显示可编辑文本框。",
            };
            contactCard.Controls.Add(contactHint);

            var supportEmailLabel = new Label
            {
                Location = new Point(20, 104),
                Size = new Size(248, 24),
                ForeColor = TextColor,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.8F,
                    FontStyle.Bold),
                Text = SupportEmail,
                TextAlign = ContentAlignment.MiddleCenter,
            };
            contactCard.Controls.Add(supportEmailLabel);

            var copyEmailButton = CreateOutlineButton(
                "复制工作邮箱",
                "CopySupportEmailButton",
                new Point(20, 140),
                new Size(248, 48));
            copyEmailButton.Click += delegate
            {
                CopyValue("邮箱", SupportEmail);
            };
            contactCard.Controls.Add(copyEmailButton);

            copyStatusLabel = new Label
            {
                Name = "CopyStatusLabel",
                Location = new Point(30, 494),
                Size = new Size(560, 28),
                ForeColor = MutedColor,
                Text =
                    "日志不会记录产品密钥、密码或完整本机路径。",
                TextAlign = ContentAlignment.MiddleLeft,
            };
            Controls.Add(copyStatusLabel);

            closeButton = CreateAccentButton(
                "关闭",
                "CloseAboutButton",
                new Point(702, 494),
                new Size(130, 36));
            closeButton.DialogResult = DialogResult.OK;
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);

            AcceptButton = closeButton;
            CancelButton = closeButton;

            Shown += delegate { closeButton.Focus(); };
        }

        internal static string ReadDisplayVersion()
        {
            var assembly = Assembly.GetExecutingAssembly();
            try
            {
                if (!string.IsNullOrWhiteSpace(assembly.Location))
                {
                    var fileVersion = FileVersionInfo
                        .GetVersionInfo(assembly.Location)
                        .FileVersion;
                    if (!string.IsNullOrWhiteSpace(fileVersion))
                    {
                        return fileVersion;
                    }
                }
            }
            catch (Exception)
            {
            }

            var assemblyVersion = assembly.GetName().Version;
            return assemblyVersion == null
                ? "未知"
                : assemblyVersion.ToString();
        }

        private Panel CreateTitleBar()
        {
            var titleBar = new Panel
            {
                Name = "AboutTitleBar",
                Location = new Point(1, 1),
                Size = new Size(858, 38),
                BackColor = TitleColor,
                Anchor = AnchorStyles.Top |
                         AnchorStyles.Left |
                         AnchorStyles.Right,
            };
            titleBar.MouseDown += BeginWindowDrag;

            if (Icon != null)
            {
                var iconBox = new PictureBox
                {
                    Location = new Point(9, 7),
                    Size = new Size(24, 24),
                    SizeMode = PictureBoxSizeMode.StretchImage,
                    Image = Icon.ToBitmap(),
                };
                titleBar.Controls.Add(iconBox);
                iconBox.MouseDown += BeginWindowDrag;
            }

            var titleLabel = new Label
            {
                AutoSize = true,
                Location = new Point(40, 10),
                ForeColor = TextColor,
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                Text = "关于 iiQWorks.Sim 插件工具箱",
            };
            titleBar.Controls.Add(titleLabel);
            titleLabel.MouseDown += BeginWindowDrag;

            var titleCloseButton = new Button
            {
                Name = "AboutTitleCloseButton",
                Location = new Point(812, 1),
                Size = new Size(45, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = TitleColor,
                ForeColor = TextColor,
                FlatStyle = FlatStyle.Flat,
                Text = string.Empty,
                TabStop = false,
                UseVisualStyleBackColor = false,
            };
            titleCloseButton.FlatAppearance.BorderSize = 0;
            titleCloseButton.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(196, 43, 28);
            titleCloseButton.FlatAppearance.MouseDownBackColor =
                Color.FromArgb(155, 31, 21);
            titleCloseButton.Paint += delegate(
                object sender,
                PaintEventArgs args)
            {
                args.Graphics.SmoothingMode =
                    System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                var centerX = titleCloseButton.ClientSize.Width / 2;
                var centerY = titleCloseButton.ClientSize.Height / 2;
                using (var pen = new Pen(TextColor, 1.8F))
                {
                    args.Graphics.DrawLine(
                        pen,
                        centerX - 6,
                        centerY - 6,
                        centerX + 6,
                        centerY + 6);
                    args.Graphics.DrawLine(
                        pen,
                        centerX + 6,
                        centerY - 6,
                        centerX - 6,
                        centerY + 6);
                }
            };
            titleCloseButton.Click += delegate { Close(); };
            titleBar.Controls.Add(titleCloseButton);

            return titleBar;
        }

        private static Panel CreateCard(Point location, Size size)
        {
            var card = new Panel
            {
                Location = location,
                Size = size,
                BackColor = CardColor,
            };
            card.Paint += delegate(object sender, PaintEventArgs args)
            {
                using (var pen = new Pen(BorderColor))
                {
                    args.Graphics.DrawRectangle(
                        pen,
                        0,
                        0,
                        card.ClientSize.Width - 1,
                        card.ClientSize.Height - 1);
                }
            };
            return card;
        }

        private static void AddCardHeading(Panel card, string text)
        {
            var accentStrip = new Panel
            {
                Location = new Point(20, 20),
                Size = new Size(4, 28),
                BackColor = AccentColor,
            };
            card.Controls.Add(accentStrip);

            var heading = new Label
            {
                AutoSize = true,
                Location = new Point(34, 21),
                Font = new Font(
                    "Microsoft YaHei UI",
                    12F,
                    FontStyle.Bold),
                ForeColor = TextColor,
                Text = text,
            };
            card.Controls.Add(heading);
        }

        private static void AddOverviewContent(Panel card)
        {
            AddCardHeading(card, "功能与安全说明");

            var featureHeading = new Label
            {
                AutoSize = true,
                Location = new Point(20, 67),
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                ForeColor = AccentColor,
                Text = "主要功能",
            };
            card.Controls.Add(featureHeading);

            var features = new Label
            {
                Location = new Point(20, 90),
                Size = new Size(456, 100),
                Font = new Font("Microsoft YaHei UI", 8.5F),
                ForeColor = TextColor,
                Text =
                    "• 快速切换 iiQWorks.Sim KOP 软件包配置" +
                    Environment.NewLine +
                    "• 管理本地软件包仓库与精确版本" +
                    Environment.NewLine +
                    "• 查看、备份和维护许可证状态" +
                    Environment.NewLine +
                    "• 通过 Cockpit 目录组织批量下载任务",
            };
            card.Controls.Add(features);

            var divider = new Panel
            {
                Location = new Point(20, 202),
                Size = new Size(456, 1),
                BackColor = BorderColor,
            };
            card.Controls.Add(divider);

            var safetyHeading = new Label
            {
                AutoSize = true,
                Location = new Point(20, 215),
                Font = new Font(
                    "Microsoft YaHei UI",
                    9F,
                    FontStyle.Bold),
                ForeColor = AccentColor,
                Text = "许可证安全规则",
            };
            card.Controls.Add(safetyHeading);

            var safety = new Label
            {
                Location = new Point(20, 243),
                Size = new Size(456, 90),
                Font = new Font("Microsoft YaHei UI", 8.5F),
                ForeColor = TextColor,
                Text =
                    "• 高风险操作必须等待 5 秒并输入管理员口令。" +
                    Environment.NewLine +
                    "• 缓存 ZIP 可能包含登录会话信息，请妥善保管。" +
                    Environment.NewLine +
                    "• 随意修改可能导致软件无法启动或许可证无法归还。" +
                    Environment.NewLine +
                    "• 所有关键操作均写入本地审计日志。",
            };
            card.Controls.Add(safety);
        }

        private static Label CreateFieldLabel(string text, int top)
        {
            return new Label
            {
                AutoSize = true,
                Location = new Point(20, top),
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Bold),
                ForeColor = MutedColor,
                Text = text,
            };
        }

        private static Button CreateOutlineButton(
            string text,
            string name,
            Point location,
            Size size)
        {
            var button = ToolboxTheme.CreateButton(text, false);
            button.Name = name;
            button.Location = location;
            button.Size = size;
            return button;
        }

        private static Button CreateAccentButton(
            string text,
            string name,
            Point location,
            Size size)
        {
            var button = ToolboxTheme.CreateButton(text, true);
            button.Name = name;
            button.Location = location;
            button.Size = size;
            return button;
        }

        private void CopyValue(string valueLabel, string value)
        {
            try
            {
                Clipboard.SetText(value);
                copyStatusLabel.ForeColor = SuccessColor;
                copyStatusLabel.Text = valueLabel + "已复制到剪贴板。";
            }
            catch (Exception)
            {
                copyStatusLabel.ForeColor = AccentColor;
                copyStatusLabel.Text =
                    "复制失败，请选择文字后按 Ctrl+C。";
            }
        }

        private void TrySetApplicationIcon()
        {
            try
            {
                using (var extracted =
                    System.Drawing.Icon.ExtractAssociatedIcon(
                        Assembly.GetExecutingAssembly().Location))
                {
                    if (extracted != null)
                    {
                        Icon = (Icon)extracted.Clone();
                    }
                }
            }
            catch (Exception)
            {
            }
        }

        private void BeginWindowDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            ReleaseCapture();
            SendMessage(
                Handle,
                0x00A1,
                new IntPtr(0x0002),
                IntPtr.Zero);
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr hWnd,
            uint message,
            IntPtr wParam,
            IntPtr lParam);
    }
}
