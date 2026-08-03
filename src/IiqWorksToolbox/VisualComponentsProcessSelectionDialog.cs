using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class VisualComponentsProcessSelectionDialog : Form
    {
        private sealed class ProcessChoice
        {
            internal VisualComponentsEngineProcessInfo Process { get; set; }
            internal int CurrentSessionId { get; set; }

            public override string ToString()
            {
                var session = Process.SessionId == CurrentSessionId
                    ? "当前会话 " + Process.SessionId
                    : "其他会话 " + Process.SessionId + "（可能仍在使用）";
                var memory = Process.WorkingSetBytes > 0
                    ? string.Format(
                        "约 {0:0.0} MB",
                        Process.WorkingSetBytes / 1024D / 1024D)
                    : "内存未知";
                return string.Format(
                    "VisualComponents.Engine  ·  PID {0}  ·  {1}  ·  {2}",
                    Process.ProcessId,
                    session,
                    memory);
            }
        }

        private readonly CheckedListBox processList;
        private readonly Button continueButton;

        internal IList<VisualComponentsEngineProcessInfo> SelectedTargets
        {
            get
            {
                return processList.CheckedItems
                    .Cast<ProcessChoice>()
                    .Select(item => item.Process)
                    .ToList();
            }
        }

        internal VisualComponentsProcessSelectionDialog(
            IEnumerable<VisualComponentsEngineProcessInfo> processes)
        {
            var processItems = (processes ??
                Enumerable.Empty<VisualComponentsEngineProcessInfo>())
                .ToList();
            var currentSessionId = Process.GetCurrentProcess().SessionId;
            var includesAnotherSession = processItems.Any(item =>
                item.SessionId != currentSessionId);
            Text = "选择要结束的 VC 后台进程";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(690, 360);
            BackColor = ToolboxTheme.Window;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var title = new Label
            {
                Text = "发现多个 VC Engine 实例",
                Location = new Point(24, 22),
                AutoSize = true,
                ForeColor = ToolboxTheme.Text,
                Font = new Font(
                    "Microsoft YaHei UI",
                    12F,
                    FontStyle.Bold),
            };
            Controls.Add(title);

            var hint = new Label
            {
                Text = includesAnotherSession
                    ? "包含其他 Windows 会话中的实例，可能仍在使用。仅勾选现场确认可结束的项。"
                    : "请选择现场确认已保存、可以强制结束的实例。默认不选择任何进程。",
                Location = new Point(25, 57),
                AutoSize = false,
                Size = new Size(642, 30),
                AutoEllipsis = true,
                ForeColor = includesAnotherSession
                    ? Color.FromArgb(245, 190, 67)
                    : ToolboxTheme.Muted,
            };
            Controls.Add(hint);

            processList = new CheckedListBox
            {
                Location = new Point(24, 92),
                Size = new Size(642, 190),
                CheckOnClick = true,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                IntegralHeight = false,
                HorizontalScrollbar = true,
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Bottom |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            foreach (var process in processItems)
            {
                processList.Items.Add(new ProcessChoice
                {
                    Process = process,
                    CurrentSessionId = currentSessionId,
                }, false);
            }
            processList.ItemCheck += delegate(
                object sender,
                ItemCheckEventArgs args)
            {
                var checkedCount = processList.CheckedItems.Count;
                if (args.CurrentValue != CheckState.Checked &&
                    args.NewValue == CheckState.Checked)
                {
                    checkedCount++;
                }
                else if (args.CurrentValue == CheckState.Checked &&
                    args.NewValue != CheckState.Checked)
                {
                    checkedCount--;
                }
                continueButton.Enabled = checkedCount > 0;
            };
            Controls.Add(processList);

            var cancelButton = ToolboxTheme.CreateButton("取消", false);
            cancelButton.Location = new Point(466, 304);
            cancelButton.Size = new Size(94, 34);
            cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            continueButton = ToolboxTheme.CreateButton("继续确认", true);
            continueButton.Location = new Point(572, 304);
            continueButton.Size = new Size(94, 34);
            continueButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            continueButton.Enabled = false;
            continueButton.DialogResult = DialogResult.OK;
            Controls.Add(continueButton);

            AcceptButton = continueButton;
            CancelButton = cancelButton;
        }
    }
}
