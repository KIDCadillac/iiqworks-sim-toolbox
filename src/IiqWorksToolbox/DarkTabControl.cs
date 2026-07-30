using System;
using System.Drawing;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal sealed class DarkTabControl : TabControl
    {
        private readonly Color backgroundColor;
        private readonly Color tabColor;
        private readonly Color selectedTabColor;
        private readonly Color textColor;
        private readonly Color mutedColor;
        private readonly Color accentColor;
        private int hoverIndex = -1;

        internal DarkTabControl(
            Color backgroundColor,
            Color tabColor,
            Color selectedTabColor,
            Color textColor,
            Color mutedColor,
            Color accentColor)
        {
            this.backgroundColor = backgroundColor;
            this.tabColor = tabColor;
            this.selectedTabColor = selectedTabColor;
            this.textColor = textColor;
            this.mutedColor = mutedColor;
            this.accentColor = accentColor;

            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Appearance = TabAppearance.Normal;
            SizeMode = TabSizeMode.Fixed;
            BackColor = backgroundColor;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var nextHover = -1;
            for (var index = 0; index < TabCount; index++)
            {
                if (GetTabRect(index).Contains(e.Location))
                {
                    nextHover = index;
                    break;
                }
            }

            if (hoverIndex != nextHover)
            {
                hoverIndex = nextHover;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverIndex = -1;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(backgroundColor);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(backgroundColor);

            using (var separator = new Pen(Color.FromArgb(49, 62, 76)))
            {
                var y = ItemSize.Height + 7;
                e.Graphics.DrawLine(separator, 0, y, ClientSize.Width, y);
            }

            for (var index = 0; index < TabCount; index++)
            {
                var bounds = GetTabRect(index);
                bounds.Inflate(-3, -2);
                var selected = index == SelectedIndex;
                var hovering = index == hoverIndex;
                var fillColor = selected
                    ? selectedTabColor
                    : hovering
                        ? Color.FromArgb(38, 31, 27)
                        : tabColor;

                using (var fill = new SolidBrush(fillColor))
                {
                    e.Graphics.FillRectangle(fill, bounds);
                }

                if (selected)
                {
                    using (var accent = new SolidBrush(accentColor))
                    {
                        e.Graphics.FillRectangle(
                            accent,
                            bounds.Left + 12,
                            bounds.Bottom - 3,
                            bounds.Width - 24,
                            3);
                    }
                }

                TextRenderer.DrawText(
                    e.Graphics,
                    TabPages[index].Text,
                    Font,
                    bounds,
                    selected ? textColor : mutedColor,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);
            }
        }
    }
}
