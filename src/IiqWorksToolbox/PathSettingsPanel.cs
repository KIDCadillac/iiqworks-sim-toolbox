using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class PathSettingsPanel : UserControl
    {
        private static readonly Color WindowColor = Color.FromArgb(15, 20, 27);
        private static readonly Color CardColor = Color.FromArgb(25, 32, 42);
        private static readonly Color OutlineColor = Color.FromArgb(234, 105, 34);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);
        private static readonly Color AccentColor = Color.FromArgb(234, 105, 34);

        private readonly ToolboxPaths paths;
        private readonly Action<string, bool> report;
        private readonly TextBox simRootText;
        private readonly TextBox installRootText;
        private readonly TextBox engineConfigText;
        private readonly TextBox activatorText;
        private readonly TextBox repositoryText;
        private readonly TextBox cockpitServiceText;
        private readonly TableLayoutPanel pathTable;

        internal PathSettingsPanel(
            ToolboxPaths paths,
            Action<string, bool> report)
        {
            this.paths = paths;
            this.report = report;
            Dock = DockStyle.Fill;
            BackColor = WindowColor;
            Padding = new Padding(12);
            AutoScroll = true;

            var title = NewLabel(
                "软件与数据路径",
                15F,
                FontStyle.Bold,
                TextColor);
            title.Location = new Point(18, 16);
            title.AutoSize = true;
            Controls.Add(title);

            var description = NewLabel(
                "优先自动检测；找不到时显示“未安装/未找到”，也可以手动指定路径。设置仅保存在本机。",
                9F,
                FontStyle.Regular,
                MutedColor);
            description.Location = new Point(20, 50);
            description.AutoSize = true;
            Controls.Add(description);

            pathTable = new TableLayoutPanel
            {
                Location = new Point(18, 86),
                Width = 720,
                Height = 460,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                ColumnCount = 4,
                RowCount = 6,
                BackColor = CardColor,
                Padding = new Padding(14),
            };
            pathTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            pathTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pathTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            pathTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            for (var index = 0; index < 6; index++)
            {
                pathTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            }
            pathTable.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (var border = new Pen(OutlineColor))
                {
                    e.Graphics.DrawRectangle(
                        border,
                        0,
                        0,
                        Math.Max(0, pathTable.ClientSize.Width - 1),
                        Math.Max(0, pathTable.ClientSize.Height - 1));
                }
            };
            Controls.Add(pathTable);

            simRootText = AddPathRow(
                pathTable,
                0,
                "Sim 用户数据",
                paths.SimRoot,
                paths.SimUserDataFound,
                false);
            installRootText = AddPathRow(
                pathTable,
                1,
                "iiQWorks.Sim 安装目录",
                paths.SimInstallRoot,
                paths.SimInstalled,
                false);
            engineConfigText = AddPathRow(
                pathTable,
                2,
                "许可证配置文件",
                paths.EngineConfigPath,
                File.Exists(paths.EngineConfigPath),
                true);
            activatorText = AddPathRow(
                pathTable,
                3,
                "许可证工具",
                paths.ActivatorPath,
                paths.ActivatorFound,
                true);
            repositoryText = AddPathRow(
                pathTable,
                4,
                "软件包仓库",
                paths.RepositoryRoot,
                paths.RepositoryFound,
                false);
            cockpitServiceText = AddPathRow(
                pathTable,
                5,
                "Cockpit 后台服务",
                paths.CockpitServicePath,
                paths.CockpitServiceFound,
                true);

            var save = NewButton("保存并重新启动工具箱", true);
            save.Location = new Point(18, 570);
            save.Size = new Size(220, 42);
            save.Click += delegate { SaveAndRestart(); };
            Controls.Add(save);

            var reset = NewButton("恢复自动检测", false);
            reset.Location = new Point(250, 570);
            reset.Size = new Size(170, 42);
            reset.Click += delegate { ResetAndRestart(); };
            Controls.Add(reset);

            var settings = NewLabel(
                "设置文件：" + paths.SettingsPath,
                8.3F,
                FontStyle.Regular,
                MutedColor);
            settings.Location = new Point(20, 630);
            settings.AutoSize = true;
            Controls.Add(settings);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (pathTable != null)
            {
                pathTable.Width = Math.Max(680, ClientSize.Width - 36);
            }
        }

        private TextBox AddPathRow(
            TableLayoutPanel table,
            int row,
            string label,
            string value,
            bool found,
            bool filePicker)
        {
            var name = NewLabel(label, 9F, FontStyle.Bold, TextColor);
            name.Dock = DockStyle.Fill;
            name.TextAlign = ContentAlignment.MiddleLeft;
            table.Controls.Add(name, 0, row);

            var text = new TextBox
            {
                Text = value ?? string.Empty,
                Dock = DockStyle.Fill,
                Margin = new Padding(4, 19, 8, 8),
                BackColor = Color.FromArgb(17, 22, 29),
                ForeColor = TextColor,
                BorderStyle = BorderStyle.FixedSingle,
            };
            table.Controls.Add(text, 1, row);

            var state = NewLabel(
                found ? "已找到" : "未安装/未找到",
                8.5F,
                FontStyle.Bold,
                found ? SuccessColor : WarningColor);
            state.Dock = DockStyle.Fill;
            state.TextAlign = ContentAlignment.MiddleCenter;
            table.Controls.Add(state, 2, row);

            var browse = NewButton("选择", false);
            browse.Dock = DockStyle.Fill;
            browse.Margin = new Padding(5, 14, 5, 14);
            browse.Click += delegate
            {
                BrowsePath(text, filePicker);
                if (ReferenceEquals(text, installRootText))
                {
                    FillInstallChildren(text.Text);
                }
            };
            table.Controls.Add(browse, 3, row);
            return text;
        }

        private void BrowsePath(TextBox target, bool filePicker)
        {
            if (filePicker)
            {
                using (var dialog = new OpenFileDialog
                {
                    CheckFileExists = true,
                    FileName = Path.GetFileName(target.Text),
                    InitialDirectory = Directory.Exists(
                            Path.GetDirectoryName(target.Text))
                        ? Path.GetDirectoryName(target.Text)
                        : null,
                    Filter = "可执行或配置文件|*.exe;*.config|所有文件|*.*",
                })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                    {
                        target.Text = dialog.FileName;
                    }
                }
                return;
            }

            using (var dialog = new FolderBrowserDialog
            {
                SelectedPath = Directory.Exists(target.Text)
                    ? target.Text
                    : string.Empty,
                Description = "选择路径",
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    target.Text = dialog.SelectedPath;
                }
            }
        }

        private void FillInstallChildren(string installRoot)
        {
            if (!Directory.Exists(installRoot))
            {
                return;
            }
            var engine = Path.Combine(
                installRoot,
                "VisualComponents.Engine.exe.config");
            var activator = Path.Combine(installRoot, "VcActivatorCmd.exe");
            if (File.Exists(engine))
            {
                engineConfigText.Text = engine;
            }
            if (File.Exists(activator))
            {
                activatorText.Text = activator;
            }
        }

        private void SaveAndRestart()
        {
            try
            {
                var settings = new ToolboxUserSettings
                {
                    SimRoot = ToolboxUserSettings.Normalize(simRootText.Text),
                    SimInstallRoot =
                        ToolboxUserSettings.Normalize(installRootText.Text),
                    EngineConfigPath =
                        ToolboxUserSettings.Normalize(engineConfigText.Text),
                    ActivatorPath =
                        ToolboxUserSettings.Normalize(activatorText.Text),
                    RepositoryRoot =
                        ToolboxUserSettings.Normalize(repositoryText.Text),
                    CockpitServicePath =
                        ToolboxUserSettings.Normalize(cockpitServiceText.Text),
                    SelectedSimVersion = paths.SimVersion,
                };
                settings.Save(paths.SettingsPath);
                Restart();
            }
            catch (Exception ex)
            {
                report("路径设置保存失败：" + ex.Message, false);
            }
        }

        private void ResetAndRestart()
        {
            try
            {
                new ToolboxUserSettings().Save(paths.SettingsPath);
                Restart();
            }
            catch (Exception ex)
            {
                report("自动检测设置恢复失败：" + ex.Message, false);
            }
        }

        private void Restart()
        {
            var executable = Process.GetCurrentProcess().MainModule.FileName;
            Process.Start(new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(executable),
            });
            FindForm().Close();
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
            return new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = accent
                    ? AccentColor
                    : Color.FromArgb(38, 40, 44),
                ForeColor = Color.White,
                FlatAppearance =
                {
                    BorderSize = accent ? 0 : 1,
                    BorderColor = Color.FromArgb(49, 62, 76),
                },
                Cursor = Cursors.Hand,
            };
        }
    }
}
