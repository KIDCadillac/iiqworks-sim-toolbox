using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal enum ToolboxButtonTone
    {
        Secondary,
        Success,
        Disabled,
    }

    internal enum ToolboxIconKind
    {
        Add,
        Copy,
        Edit,
        Trash,
        Activate,
        LocalRepository,
        Folder,
        OnlineRepository,
        Import,
        Refresh,
        Login,
        Download,
        Queue,
        Back,
        Clear,
        Cancel,
        Log,
        Help,
    }

    internal static class ToolboxTheme
    {
        internal const int IconButtonSize = 30;
        internal const int IconGlyphSize = 18;
        private const string SystemIconFontName = "Segoe MDL2 Assets";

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

        internal static bool SystemIconLibraryAvailableForProbe
        {
            get
            {
                using (var font = new Font(
                    SystemIconFontName,
                    IconGlyphSize,
                    FontStyle.Regular,
                    GraphicsUnit.Pixel))
                {
                    if (!string.Equals(
                            font.Name,
                            SystemIconFontName,
                            System.StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }

                foreach (ToolboxIconKind icon in System.Enum.GetValues(
                    typeof(ToolboxIconKind)))
                {
                    if (string.IsNullOrEmpty(ResolveSystemIconGlyph(icon)))
                    {
                        return false;
                    }
                }
                return true;
            }
        }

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

        internal static void ApplyCompactIconButton(
            Button button,
            ToolboxIconKind icon,
            string accessibleName,
            bool primary = false)
        {
            if (button == null)
            {
                return;
            }

            if (primary)
            {
                ApplyButton(button, true);
            }
            else
            {
                ApplyIconButton(button);
            }
            button.Text = string.Empty;
            button.AccessibleName = accessibleName ?? string.Empty;
            button.Image = CreateLineIcon(icon, Text, IconGlyphSize);
            button.ImageAlign = ContentAlignment.MiddleCenter;
            button.TextImageRelation = TextImageRelation.Overlay;
            button.Padding = Padding.Empty;
        }

        internal static void ApplySegmentedSourceButton(
            Button button,
            ToolboxIconKind icon,
            string text,
            string accessibleName)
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
                8.5F,
                FontStyle.Bold);
            button.Text = text ?? string.Empty;
            button.TextAlign = ContentAlignment.MiddleCenter;
            button.ImageAlign = ContentAlignment.MiddleCenter;
            button.TextImageRelation = TextImageRelation.ImageBeforeText;
            button.Padding = new Padding(10, 0, 10, 0);
            button.Margin = Padding.Empty;
            button.AccessibleName = accessibleName ?? string.Empty;
            button.Image = CreateLineIcon(icon, Color.White, IconGlyphSize);
            button.FlatAppearance.BorderSize = 1;
            ApplySegmentedSourceState(button, false);
        }

        internal static void ApplySegmentedSourceState(
            Button button,
            bool selected)
        {
            if (button == null)
            {
                return;
            }

            button.BackColor = selected ? Accent : SecondaryButton;
            button.ForeColor = selected ? Color.White : Text;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = selected ? Accent : Border;
            button.FlatAppearance.MouseOverBackColor = selected
                ? AccentHover
                : SecondaryButtonHover;
            button.FlatAppearance.MouseDownBackColor = selected
                ? AccentPressed
                : SecondaryButtonPressed;
        }

        internal static Bitmap CreateLineIcon(
            ToolboxIconKind icon,
            Color color,
            int size)
        {
            var safeSize = System.Math.Max(16, size);
            var bitmap = new Bitmap(safeSize, safeSize);
            bitmap.SetResolution(96F, 96F);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Transparent);
                PaintLineIcon(
                    graphics,
                    new Rectangle(0, 0, safeSize, safeSize),
                    icon,
                    color);
            }
            return bitmap;
        }

        internal static void PaintLineIcon(
            Graphics graphics,
            Rectangle squareBounds,
            ToolboxIconKind icon,
            Color color)
        {
            if (graphics == null)
            {
                return;
            }

            PaintSystemIcon(
                graphics,
                squareBounds,
                ResolveSystemIconGlyph(icon),
                color,
                icon == ToolboxIconKind.Trash
                    ? System.Math.Min(
                        24,
                        System.Math.Min(
                            squareBounds.Width,
                            squareBounds.Height))
                    : IconGlyphSize);
        }

        private static string ResolveSystemIconGlyph(ToolboxIconKind icon)
        {
            switch (icon)
            {
                case ToolboxIconKind.Add:
                    return "\uE710";
                case ToolboxIconKind.Copy:
                    return "\uE8C8";
                case ToolboxIconKind.Edit:
                    return "\uE70F";
                case ToolboxIconKind.Trash:
                    return "\uE74D";
                case ToolboxIconKind.Activate:
                    return "\uE8FB";
                case ToolboxIconKind.LocalRepository:
                    return "\uE8F1";
                case ToolboxIconKind.Folder:
                    return "\uEC50";
                case ToolboxIconKind.OnlineRepository:
                    return "\uE774";
                case ToolboxIconKind.Import:
                    return "\uE8B5";
                case ToolboxIconKind.Refresh:
                    return "\uE72C";
                case ToolboxIconKind.Login:
                    return "\uE77B";
                case ToolboxIconKind.Download:
                    return "\uE896";
                case ToolboxIconKind.Queue:
                    return "\uE8FD";
                case ToolboxIconKind.Back:
                    return "\uE72B";
                case ToolboxIconKind.Clear:
                    return "\uE894";
                case ToolboxIconKind.Cancel:
                    return "\uE711";
                case ToolboxIconKind.Log:
                    return "\uE8A5";
                case ToolboxIconKind.Help:
                    return "\uE897";
                default:
                    return "\uE897";
            }
        }

        private static void PaintSystemIcon(
            Graphics graphics,
            Rectangle bounds,
            string glyph,
            Color color,
            int requestedSize)
        {
            if (graphics == null ||
                bounds.Width <= 0 ||
                bounds.Height <= 0 ||
                string.IsNullOrEmpty(glyph))
            {
                return;
            }

            var iconSize = System.Math.Max(
                12,
                System.Math.Min(
                    requestedSize,
                    System.Math.Min(bounds.Width, bounds.Height)));
            var glyphBounds = CenterSquare(bounds, iconSize);
            var fontPixelSize = System.Math.Max(10, iconSize - 2);
            using (var font = new Font(
                SystemIconFontName,
                fontPixelSize,
                FontStyle.Regular,
                GraphicsUnit.Pixel))
            using (var brush = new SolidBrush(color))
            using (var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap |
                    StringFormatFlags.NoClip,
            })
            {
                var previousHint = graphics.TextRenderingHint;
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(glyph, font, brush, glyphBounds, format);
                graphics.TextRenderingHint = previousHint;
            }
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
            PaintSystemIcon(
                graphics,
                squareBounds,
                "\uEC50",
                color,
                IconGlyphSize);
        }

        internal static void PaintTrashIcon(
            Graphics graphics,
            Rectangle squareBounds,
            Color color)
        {
            PaintSystemIcon(
                graphics,
                squareBounds,
                "\uE74D",
                color,
                System.Math.Min(
                    24,
                    System.Math.Min(
                        squareBounds.Width,
                        squareBounds.Height)));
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
