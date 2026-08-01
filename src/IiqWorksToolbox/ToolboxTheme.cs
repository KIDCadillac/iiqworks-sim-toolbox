using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal enum ToolboxButtonTone
    {
        Secondary,
        Success,
        Disabled,
    }

    internal static class ToolboxTheme
    {
        internal const int IconButtonSize = 30;
        internal const int IconGlyphSize = 18;

        internal static readonly Color Window = Color.FromArgb(15, 20, 27);
        internal static readonly Color Card = Color.FromArgb(25, 32, 42);
        internal static readonly Color Surface = Color.FromArgb(17, 22, 29);
        internal static readonly Color Border = Color.FromArgb(49, 62, 76);
        internal static readonly Color Selection = Color.FromArgb(105, 56, 31);
        internal static readonly Color Text = Color.FromArgb(232, 239, 246);
        internal static readonly Color Muted = Color.FromArgb(143, 158, 174);
        internal static readonly Color Accent = Color.FromArgb(234, 105, 34);
        internal static readonly Color AccentHover = Color.FromArgb(255, 124, 47);
        internal static readonly Color AccentPressed = Color.FromArgb(198, 78, 18);
        internal static readonly Color SecondaryButton = Color.FromArgb(38, 40, 44);
        internal static readonly Color SecondaryButtonHover =
            Color.FromArgb(47, 51, 57);
        internal static readonly Color SecondaryButtonPressed =
            Color.FromArgb(31, 34, 39);
        internal static readonly Color IconHover = Color.FromArgb(38, 48, 59);
        internal static readonly Color DisabledButton = Color.FromArgb(55, 63, 72);

        internal static Button CreateButton(string text, bool primary)
        {
            var button = new Button
            {
                Text = text,
            };
            ApplyButton(button, primary);
            return button;
        }

        internal static void ApplyButton(Button button, bool primary)
        {
            if (button == null)
            {
                return;
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.Font = new Font(
                "Microsoft YaHei UI",
                9F,
                FontStyle.Bold);
            button.BackColor = primary ? Accent : SecondaryButton;
            button.ForeColor = primary ? Color.White : Text;
            button.FlatAppearance.BorderSize = primary ? 0 : 1;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor =
                primary ? AccentHover : SecondaryButtonHover;
            button.FlatAppearance.MouseDownBackColor =
                primary ? AccentPressed : SecondaryButtonPressed;
        }

        internal static void ApplyIconButton(Button button)
        {
            if (button == null)
            {
                return;
            }

            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            button.BackColor = Color.Transparent;
            button.ForeColor = Muted;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = IconHover;
            button.FlatAppearance.MouseDownBackColor = SecondaryButtonPressed;
        }

        internal static Rectangle CenterSquare(Rectangle bounds, int size)
        {
            var safeSize = System.Math.Max(
                1,
                System.Math.Min(size, System.Math.Min(bounds.Width, bounds.Height)));
            return new Rectangle(
                bounds.Left + (bounds.Width - safeSize) / 2,
                bounds.Top + (bounds.Height - safeSize) / 2,
                safeSize,
                safeSize);
        }

        internal static void PaintFolderIcon(
            Graphics graphics,
            Rectangle squareBounds,
            Color color)
        {
            var glyph = CenterSquare(squareBounds, IconGlyphSize);
            var left = glyph.Left;
            var top = glyph.Top + 1;
            var right = glyph.Right - 1;
            var bottom = glyph.Bottom - 2;

            using (var path = new GraphicsPath())
            using (var pen = new Pen(color, 1.7F))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                pen.LineJoin = LineJoin.Round;
                path.StartFigure();
                path.AddLine(left + 1, top + 3, left + 7, top + 3);
                path.AddLine(left + 7, top + 3, left + 10, top + 6);
                path.AddLine(left + 10, top + 6, right, top + 6);
                path.AddLine(right, top + 6, right, bottom);
                path.AddLine(right, bottom, left + 1, bottom);
                path.CloseFigure();
                graphics.DrawPath(pen, path);
                graphics.DrawLine(pen, left + 1, top + 6, right, top + 6);
            }
        }

        internal static void PaintGridActionButton(
            Graphics graphics,
            Rectangle bounds,
            string text,
            ToolboxButtonTone tone)
        {
            var fillColor = tone == ToolboxButtonTone.Success
                ? Color.FromArgb(31, 91, 72)
                : tone == ToolboxButtonTone.Disabled
                    ? DisabledButton
                    : SecondaryButton;
            var borderColor = tone == ToolboxButtonTone.Success
                ? Color.FromArgb(39, 166, 121)
                : Border;
            var textColor = tone == ToolboxButtonTone.Disabled
                ? Muted
                : Text;

            using (var path = CreateRoundedRectangle(bounds, 4))
            using (var fill = new SolidBrush(fillColor))
            using (var border = new Pen(borderColor))
            using (var font = new Font(
                "Microsoft YaHei UI",
                8.5F,
                FontStyle.Bold))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(fill, path);
                graphics.DrawPath(border, path);
                TextRenderer.DrawText(
                    graphics,
                    text ?? string.Empty,
                    font,
                    bounds,
                    textColor,
                    TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);
            }
        }

        private static GraphicsPath CreateRoundedRectangle(
            Rectangle bounds,
            int radius)
        {
            var diameter = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(
                bounds.Left,
                bounds.Top,
                diameter,
                diameter,
                180,
                90);
            path.AddArc(
                bounds.Right - diameter,
                bounds.Top,
                diameter,
                diameter,
                270,
                90);
            path.AddArc(
                bounds.Right - diameter,
                bounds.Bottom - diameter,
                diameter,
                diameter,
                0,
                90);
            path.AddArc(
                bounds.Left,
                bounds.Bottom - diameter,
                diameter,
                diameter,
                90,
                90);
            path.CloseFigure();
            return path;
        }
    }
}
