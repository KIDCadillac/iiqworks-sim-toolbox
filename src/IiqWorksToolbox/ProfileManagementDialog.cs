using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class ProfileManagementDialog : Form
    {
        private readonly TextBox nameTextBox;
        private readonly Label validationLabel;
        private readonly Button confirmButton;

        private ProfileManagementDialog(
            string title,
            string description,
            string initialName,
            string confirmText,
            bool destructive)
        {
            Text = title;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(500, 254);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = ToolboxTheme.Window;
            ForeColor = ToolboxTheme.Text;
            Font = new Font("Microsoft YaHei UI", 9F);

            var titleBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = ToolboxTheme.Surface,
            };
            Controls.Add(titleBar);

            var titleLabel = new Label
            {
                AutoSize = true,
                Location = new Point(18, 13),
                Text = title,
                ForeColor = ToolboxTheme.Text,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
            };
            titleBar.Controls.Add(titleLabel);

            var closeButton = new Button
            {
                Text = "×",
                Location = new Point(454, 4),
                Size = new Size(40, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Font = new Font("Microsoft YaHei UI", 15F),
                DialogResult = DialogResult.Cancel,
            };
            ToolboxTheme.ApplyIconButton(closeButton);
            titleBar.Controls.Add(closeButton);

            var descriptionLabel = new Label
            {
                AutoSize = false,
                Location = new Point(24, 68),
                Size = new Size(452, 44),
                Text = description,
                ForeColor = ToolboxTheme.Muted,
                AutoEllipsis = true,
            };
            Controls.Add(descriptionLabel);

            var nameLabel = new Label
            {
                AutoSize = true,
                Location = new Point(24, 125),
                Text = "配置名称",
                ForeColor = ToolboxTheme.Text,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
            };
            Controls.Add(nameLabel);

            nameTextBox = new TextBox
            {
                Location = new Point(112, 121),
                Size = new Size(364, 28),
                Text = initialName ?? string.Empty,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            nameTextBox.TextChanged += delegate { ValidateName(); };
            Controls.Add(nameTextBox);

            validationLabel = new Label
            {
                AutoSize = false,
                Location = new Point(112, 154),
                Size = new Size(364, 30),
                ForeColor = Color.FromArgb(245, 190, 67),
                Text = "仅允许字母、数字、点、下划线和短横线。",
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top |
                    AnchorStyles.Left |
                    AnchorStyles.Right,
            };
            Controls.Add(validationLabel);

            var cancelButton = ToolboxTheme.CreateButton("取消", false);
            cancelButton.Location = new Point(272, 198);
            cancelButton.Size = new Size(96, 38);
            cancelButton.DialogResult = DialogResult.Cancel;
            Controls.Add(cancelButton);

            confirmButton = ToolboxTheme.CreateButton(confirmText, !destructive);
            confirmButton.Location = new Point(380, 198);
            confirmButton.Size = new Size(96, 38);
            if (destructive)
            {
                confirmButton.BackColor = Color.FromArgb(152, 63, 34);
                confirmButton.FlatAppearance.BorderSize = 0;
                confirmButton.FlatAppearance.MouseOverBackColor =
                    Color.FromArgb(177, 72, 37);
                confirmButton.FlatAppearance.MouseDownBackColor =
                    Color.FromArgb(122, 49, 28);
            }
            confirmButton.DialogResult = DialogResult.OK;
            Controls.Add(confirmButton);

            // Destructive dialogs require an explicit button click. Pressing
            // Enter follows the safe cancel path, matching other confirmations.
            AcceptButton = destructive ? cancelButton : confirmButton;
            CancelButton = cancelButton;
            Shown += delegate
            {
                if (destructive)
                {
                    cancelButton.Focus();
                }
                else
                {
                    nameTextBox.Focus();
                    nameTextBox.SelectAll();
                }
                ValidateName();
            };
        }

        internal string ProfileName
        {
            get { return (nameTextBox.Text ?? string.Empty).Trim(); }
        }

        internal static bool TryGetName(
            IWin32Window owner,
            string title,
            string description,
            string initialName,
            string confirmText,
            out string profileName)
        {
            using (var dialog = new ProfileManagementDialog(
                title,
                description,
                initialName,
                confirmText,
                false))
            {
                var accepted = dialog.ShowDialog(owner) == DialogResult.OK;
                profileName = accepted ? dialog.ProfileName : null;
                return accepted;
            }
        }

        internal static bool ConfirmDelete(
            IWin32Window owner,
            string profileName)
        {
            using (var dialog = new ProfileManagementDialog(
                "删除配置",
                "将删除配置“" + profileName +
                "”。操作前会自动保存可恢复备份，活动配置不能删除。",
                profileName,
                "确认删除",
                true))
            {
                dialog.nameTextBox.ReadOnly = true;
                dialog.validationLabel.Text = "删除后可从 .toolbox-backups 恢复。";
                dialog.confirmButton.Enabled = true;
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private void ValidateName()
        {
            if (nameTextBox.ReadOnly)
            {
                confirmButton.Enabled = true;
                return;
            }

            var valid = Regex.IsMatch(
                ProfileName,
                "^[A-Za-z0-9_.-]+$");
            confirmButton.Enabled = valid;
            validationLabel.Text = valid
                ? "名称格式有效。"
                : "仅允许字母、数字、点、下划线和短横线。";
            validationLabel.ForeColor = valid
                ? Color.FromArgb(48, 185, 139)
                : Color.FromArgb(245, 190, 67);
        }
    }
}
