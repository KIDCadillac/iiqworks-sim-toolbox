using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class DarkComboBox : ComboBox
    {
        private readonly Color surfaceColor;
        private readonly Color selectedColor;
        private readonly Color textColor;
        private readonly Color mutedColor;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            IntPtr window,
            string subApplicationName,
            string subIdentifierList);

        internal DarkComboBox(
            Color surfaceColor,
            Color selectedColor,
            Color textColor,
            Color mutedColor,
            ComboBoxStyle dropDownStyle = ComboBoxStyle.DropDownList)
        {
            this.surfaceColor = surfaceColor;
            this.selectedColor = selectedColor;
            this.textColor = textColor;
            this.mutedColor = mutedColor;

            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = dropDownStyle;
            FlatStyle = FlatStyle.Flat;
            BackColor = surfaceColor;
            ForeColor = textColor;
            ItemHeight = 23;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                SetWindowTheme(Handle, "DarkMode_CFD", null);
            }
            catch (DllNotFoundException)
            {
            }
            catch (EntryPointNotFoundException)
            {
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0)
            {
                return;
            }

            var selected = (e.State & DrawItemState.Selected) != 0;
            using (var background = new SolidBrush(
                selected ? selectedColor : surfaceColor))
            {
                e.Graphics.FillRectangle(background, e.Bounds);
            }

            var value = GetItemText(Items[e.Index]);
            TextRenderer.DrawText(
                e.Graphics,
                value,
                Font,
                new Rectangle(
                    e.Bounds.Left + 6,
                    e.Bounds.Top,
                    e.Bounds.Width - 12,
                    e.Bounds.Height),
                Enabled ? textColor : mutedColor,
                TextFormatFlags.Left |
                TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis);
        }
    }
}
