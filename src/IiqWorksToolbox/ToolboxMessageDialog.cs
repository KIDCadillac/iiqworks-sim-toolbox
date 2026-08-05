using System;
using System.Drawing;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class ToolboxMessageDialog : Form
    {
        private const int DialogWidth = 520;
        private const int MinimumDialogHeight = 246;
        private const int MaximumDialogHeight = 520;
        private const int MinimumMessageHeight = 102;

        private readonly Button cancelButton;
        private readonly Button confirmButton;

        private ToolboxMessageDialog(
            string title,
            string message,
            bool confirmation,
            string confirmText,
            string cancelText,
            bool dangerous,
            Color? dangerousColor)
        {
            Text = title ?? string.Empty;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(DialogWidth, MinimumDialogHeight);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = ToolboxTheme.Window;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = ToolboxTheme.Surface,
            };
            Controls.Add(titleBar);

            var accent = new Panel
            {
                Location = new Point(0, 0),
                Size = new Size(4, titleBar.Height),
                BackColor = ToolboxTheme.Accent,
            };
            titleBar.Controls.Add(accent);

            var titleLabel = new Label
            {
                AutoSize = false,
                Location = new Point(18, 0),
                Size = new Size(440, titleBar.Height),
                Text = title ?? string.Empty,
                ForeColor = ToolboxTheme.Text,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            titleBar.Controls.Add(titleLabel);

            var closeButton = new Button
            {
                Text = "×",
                Location = new Point(474, 5),
                Size = new Size(40, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Font = new Font("Microsoft YaHei UI", 14F),
                DialogResult = DialogResult.Cancel,
                AccessibleName = "关闭",
            };
            ToolboxTheme.ApplyIconButton(closeButton);
            titleBar.Controls.Add(closeButton);

            var symbolLabel = new Label
            {
                AutoSize = false,
                Location = new Point(24, 72),
                Size = new Size(34, 34),
                Text = dangerous ? "!" : confirmation ? "?" : "i",
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = dangerous
                    ? (dangerousColor ?? Color.FromArgb(152, 63, 34))
                    : ToolboxTheme.Accent,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            };
            Controls.Add(symbolLabel);

            var messageBox = new TextBox
            {
                Location = new Point(76, 68),
                Size = new Size(418, MinimumMessageHeight),
                Text = message ?? string.Empty,
                ForeColor = ToolboxTheme.Text,
                BackColor = ToolboxTheme.Window,
                Font = new Font("Microsoft YaHei UI", 9F),
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.None,
                BorderStyle = BorderStyle.None,
                TabStop = false,
                AccessibleName = "消息内容",
            };
            Controls.Add(messageBox);

            var measuredMessageHeight = TextRenderer.MeasureText(
                messageBox.Text,
                messageBox.Font,
                new Size(messageBox.Width - 4, MaximumDialogHeight),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
            var maximumMessageHeight = MinimumMessageHeight +
                MaximumDialogHeight - MinimumDialogHeight;
            var messageHeight = Math.Max(
                MinimumMessageHeight,
                Math.Min(
                    maximumMessageHeight,
                    measuredMessageHeight + 8));
            messageBox.ScrollBars = measuredMessageHeight + 8 >
                maximumMessageHeight
                    ? ScrollBars.Vertical
                    : ScrollBars.None;
            var dialogHeight = MinimumDialogHeight +
                messageHeight - MinimumMessageHeight;
            messageBox.Height = messageHeight;
            ClientSize = new Size(DialogWidth, dialogHeight);

            cancelButton = ToolboxTheme.CreateButton(
                confirmation ? (cancelText ?? "取消") : (confirmText ?? "知道了"),
                false);
            cancelButton.Location = confirmation
                ? new Point(304, dialogHeight - 56)
                : new Point(398, dialogHeight - 56);
            cancelButton.Size = new Size(96, 38);
            cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            cancelButton.DialogResult = confirmation
                ? DialogResult.No
                : DialogResult.OK;
            Controls.Add(cancelButton);

            if (confirmation)
            {
                confirmButton = ToolboxTheme.CreateButton(
                    confirmText ?? "确认",
                    !dangerous);
                confirmButton.Location = new Point(410, dialogHeight - 56);
                confirmButton.Size = new Size(96, 38);
                confirmButton.Anchor =
                    AnchorStyles.Bottom | AnchorStyles.Right;
                confirmButton.DialogResult = DialogResult.Yes;
                if (dangerous)
                {
                    ApplyDangerousButton(
                        confirmButton,
                        dangerousColor ?? Color.FromArgb(152, 63, 34));
                }

                Controls.Add(confirmButton);

                // Confirmation dialogs must fail safe: Enter, Escape and the
                // close button all choose the non-destructive path by default.
                AcceptButton = cancelButton;
                CancelButton = cancelButton;
            }
            else
            {
                confirmButton = null;
                AcceptButton = cancelButton;
                CancelButton = closeButton;
            }

            Paint += PaintDialogBorder;
            Shown += delegate
            {
                cancelButton.Focus();
            };
        }

        internal static DialogResult ShowInformation(
            IWin32Window owner,
            string title,
            string message,
            string buttonText = "知道了")
        {
            using (var dialog = new ToolboxMessageDialog(
                title,
                message,
                false,
                buttonText,
                null,
                false,
                null))
            {
                return ShowOwned(dialog, owner);
            }
        }

        internal static bool Confirm(
            IWin32Window owner,
            string title,
            string message,
            string confirmText = "确认",
            string cancelText = "取消",
            bool dangerous = false,
            Color? dangerousColor = null)
        {
            using (var dialog = new ToolboxMessageDialog(
                title,
                message,
                true,
                confirmText,
                cancelText,
                dangerous,
                dangerousColor))
            {
                return ShowOwned(dialog, owner) == DialogResult.Yes;
            }
        }

        internal static Form CreateConfirmationPreview()
        {
            return new ToolboxMessageDialog(
                "需要切换当前配置",
                "“commissioning-cell”目前不是当前配置，因此只能查看。\r\n\r\n" +
                "Cockpit 只允许修改当前配置。先将它设为当前配置，再继续添加软件包。\r\n" +
                "本次切换不会自动添加或删除软件包。",
                true,
                "设为当前",
                "暂不切换",
                false,
                null);
        }

        private static DialogResult ShowOwned(
            Form dialog,
            IWin32Window owner)
        {
            return owner == null
                ? dialog.ShowDialog()
                : dialog.ShowDialog(owner);
        }

        private static void ApplyDangerousButton(Button button, Color color)
        {
            button.BackColor = color;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(color);
            button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(color);
        }

        private void PaintDialogBorder(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(ToolboxTheme.Border))
            {
                e.Graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    ClientSize.Width - 1,
                    ClientSize.Height - 1);
            }
        }

        protected override bool ProcessCmdKey(
            ref Message msg,
            Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
