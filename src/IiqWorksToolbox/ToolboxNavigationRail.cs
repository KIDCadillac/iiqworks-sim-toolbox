using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal enum RepositorySource
    {
        Local,
        Online,
    }

    internal sealed class NavigationRequestEventArgs : EventArgs
    {
        internal NavigationRequestEventArgs(
            AppRoute route,
            RepositorySource repositorySource)
        {
            Route = route;
            RepositorySource = repositorySource;
        }

        internal AppRoute Route { get; private set; }
        internal RepositorySource RepositorySource { get; private set; }
    }

    internal sealed class ToolboxNavigationRail : Panel
    {
        private static readonly Color RailColor = Color.FromArgb(18, 24, 31);
        private static readonly Color SurfaceColor = Color.FromArgb(25, 32, 42);
        private static readonly Color TextColor = Color.FromArgb(232, 239, 246);
        private static readonly Color MutedColor = Color.FromArgb(143, 158, 174);
        private static readonly Color AccentColor = Color.FromArgb(234, 105, 34);
        private static readonly Color ActiveColor = Color.FromArgb(70, 45, 31);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);

        private readonly Dictionary<string, Button> routeButtons =
            new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Panel contextCard;
        private readonly Label profileValue;
        private readonly Label simValue;
        private readonly Label resourceValue;
        private readonly Label workspaceStateValue;
        private string activeRouteId;
        private RepositorySource activeRepositorySource;

        internal event EventHandler<NavigationRequestEventArgs> RouteRequested;

        internal string ActiveRouteId
        {
            get { return activeRouteId; }
        }

        internal RepositorySource ActiveRepositorySource
        {
            get { return activeRepositorySource; }
        }

        internal bool ContextCardLayoutStableForProbe
        {
            get
            {
                if (contextCard == null || !contextCard.Visible)
                {
                    return true;
                }

                return profileValue.Width > 72 &&
                    profileValue.Height >= profileValue.Font.Height &&
                    simValue.Width > 48 &&
                    simValue.Height >= simValue.Font.Height &&
                    resourceValue.Width > 48 &&
                    resourceValue.Height >= resourceValue.Font.Height &&
                    workspaceStateValue.Width >= 40 &&
                    workspaceStateValue.Height >=
                        workspaceStateValue.Font.Height;
            }
        }

        internal ToolboxNavigationRail()
        {
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 14, 0);
            BackColor = RailColor;
            Padding = new Padding(14, 16, 14, 14);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 9,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 116F));
            Controls.Add(layout);

            var brand = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(4, 0, 4, 8),
            };
            layout.Controls.Add(brand, 0, 0);
            var brandAccent = new Panel
            {
                BackColor = AccentColor,
                Location = new Point(0, 5),
                Size = new Size(4, 48),
            };
            brand.Controls.Add(brandAccent);
            var brandTitle = NewLabel(
                "KUKA 工程资源",
                11.5F,
                FontStyle.Bold,
                TextColor,
                new Point(14, 3));
            brandTitle.AutoSize = false;
            brandTitle.AutoEllipsis = true;
            brandTitle.Size = new Size(174, 27);
            brandTitle.Anchor = AnchorStyles.Top |
                AnchorStyles.Left |
                AnchorStyles.Right;
            brand.Controls.Add(brandTitle);
            var brandSubtitle = NewLabel(
                "iiQWorks.Sim · V2",
                7.5F,
                FontStyle.Regular,
                MutedColor,
                new Point(15, 32));
            brandSubtitle.AutoSize = false;
            brandSubtitle.AutoEllipsis = true;
            brandSubtitle.Size = new Size(173, 18);
            brandSubtitle.Anchor = AnchorStyles.Top |
                AnchorStyles.Left |
                AnchorStyles.Right;
            brand.Controls.Add(brandSubtitle);

            var sectionLabel = NewLabel(
                "工作区",
                8F,
                FontStyle.Bold,
                MutedColor,
                Point.Empty);
            sectionLabel.Dock = DockStyle.Fill;
            sectionLabel.TextAlign = ContentAlignment.BottomLeft;
            sectionLabel.Padding = new Padding(8, 0, 0, 5);
            layout.Controls.Add(sectionLabel, 0, 1);

            AddRouteButton(layout, AppRoute.ConfigurationSwitch, 2);
            AddRouteButton(layout, AppRoute.Configuration, 3);
            AddRouteButton(layout, AppRoute.Diagnostics, 4);
            AddRouteButton(layout, AppRoute.Licensing, 5);
            AddRouteButton(layout, AppRoute.Settings, 6);

            contextCard = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SurfaceColor,
                Margin = new Padding(0, 8, 0, 0),
                Padding = new Padding(12, 9, 12, 9),
                AccessibleName = "当前配置摘要",
            };
            layout.Controls.Add(contextCard, 0, 8);
            contextCard.Paint += delegate(object sender, PaintEventArgs args)
            {
                using (var border = new Pen(Color.FromArgb(39, 50, 63)))
                using (var accent = new SolidBrush(AccentColor))
                {
                    args.Graphics.DrawRectangle(
                        border,
                        0,
                        0,
                        Math.Max(0, contextCard.ClientSize.Width - 1),
                        Math.Max(0, contextCard.ClientSize.Height - 1));
                    args.Graphics.FillRectangle(
                        accent,
                        0,
                        0,
                        3,
                        contextCard.ClientSize.Height);
                }
            };

            var contextLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 4,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            contextLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            contextLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 24F));
            contextLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 26F));
            contextLayout.RowStyles.Add(
                new RowStyle(SizeType.Absolute, 20F));
            contextLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            contextCard.Controls.Add(contextLayout);

            var contextHeader = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            contextHeader.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            contextHeader.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 52F));
            contextLayout.Controls.Add(contextHeader, 0, 0);

            var contextTitle = NewLabel(
                "当前配置",
                8F,
                FontStyle.Bold,
                MutedColor,
                Point.Empty);
            contextTitle.AutoSize = false;
            contextTitle.Dock = DockStyle.Fill;
            contextTitle.Image = ToolboxTheme.CreateLineIcon(
                ToolboxIconKind.Folder,
                MutedColor,
                16);
            contextTitle.ImageAlign = ContentAlignment.MiddleLeft;
            contextTitle.TextAlign = ContentAlignment.MiddleLeft;
            contextTitle.Padding = new Padding(22, 0, 0, 0);
            contextHeader.Controls.Add(contextTitle, 0, 0);

            workspaceStateValue = NewLabel(
                "检查中",
                7.5F,
                FontStyle.Bold,
                WarningColor,
                Point.Empty);
            workspaceStateValue.AutoSize = false;
            workspaceStateValue.AutoEllipsis = true;
            workspaceStateValue.Dock = DockStyle.Fill;
            workspaceStateValue.TextAlign = ContentAlignment.MiddleRight;
            contextHeader.Controls.Add(workspaceStateValue, 1, 0);

            profileValue = NewLabel(
                "配置读取中",
                9.2F,
                FontStyle.Bold,
                TextColor,
                Point.Empty);
            profileValue.AutoSize = false;
            profileValue.AutoEllipsis = true;
            profileValue.Dock = DockStyle.Fill;
            profileValue.TextAlign = ContentAlignment.MiddleLeft;
            profileValue.Padding = new Padding(1, 0, 0, 0);
            contextLayout.Controls.Add(profileValue, 0, 1);

            simValue = NewLabel(
                "Sim 读取中",
                7.8F,
                FontStyle.Regular,
                MutedColor,
                Point.Empty);
            simValue.AutoSize = false;
            simValue.AutoEllipsis = true;
            simValue.Dock = DockStyle.Fill;
            simValue.TextAlign = ContentAlignment.MiddleLeft;
            simValue.Padding = new Padding(1, 0, 0, 0);
            contextLayout.Controls.Add(simValue, 0, 2);

            resourceValue = NewLabel(
                "资源读取中",
                7.8F,
                FontStyle.Regular,
                MutedColor,
                Point.Empty);
            resourceValue.AutoSize = false;
            resourceValue.AutoEllipsis = true;
            resourceValue.Dock = DockStyle.Fill;
            resourceValue.TextAlign = ContentAlignment.MiddleLeft;
            resourceValue.Padding = new Padding(1, 0, 0, 0);
            contextLayout.Controls.Add(resourceValue, 0, 3);

            SetActiveRoute(
                AppRoute.ConfigurationSwitch,
                RepositorySource.Local);

            Action updateResponsiveLayout = delegate
            {
                var compact = ClientSize.Height < 540;
                layout.RowStyles[0].Height = compact ? 58F : 68F;
                layout.RowStyles[1].Height = compact ? 22F : 24F;
                for (var row = 2; row <= 6; row++)
                {
                    layout.RowStyles[row].Height = compact ? 36F : 40F;
                }
                layout.RowStyles[8].Height = compact ? 0F : 116F;
                contextCard.Visible = !compact;
            };
            Resize += delegate { updateResponsiveLayout(); };
            updateResponsiveLayout();
        }

        internal void SetActiveRoute(
            AppRoute route,
            RepositorySource repositorySource)
        {
            if (route == null)
            {
                route = AppRoute.ConfigurationSwitch;
            }

            activeRouteId = route.Id;
            activeRepositorySource = repositorySource;

            foreach (var pair in routeButtons)
            {
                var selected = string.Equals(
                    pair.Key,
                    route.Id,
                    StringComparison.OrdinalIgnoreCase);
                pair.Value.BackColor = selected
                    ? ActiveColor
                    : RailColor;
                pair.Value.ForeColor = selected ? TextColor : MutedColor;
            }

        }

        internal bool PerformRouteClickForPreview(
            string routeId,
            RepositorySource repositorySource)
        {
            var route = AppRoute.Find(routeId);
            if (route == null)
            {
                return false;
            }

            if (object.ReferenceEquals(route, AppRoute.Repository))
            {
                return false;
            }

            Button button;
            if (!routeButtons.TryGetValue(route.Id, out button))
            {
                return false;
            }
            button.PerformClick();
            return true;
        }

        internal void UpdateContext(WorkspaceContext context)
        {
            if (context == null)
            {
                return;
            }

            profileValue.Text = string.IsNullOrWhiteSpace(context.ActiveProfile)
                ? "未选择配置"
                : context.ActiveProfile;
            simValue.Text = "Sim " +
                (string.IsNullOrWhiteSpace(context.SimVersionDisplay)
                    ? "版本未知"
                    : context.SimVersionDisplay);
            resourceValue.Text = string.Format(
                "{0} 已配 · {1} 本地",
                context.ActiveProfileResourceCount,
                context.RepositoryPackageCount);
            workspaceStateValue.Text = context.HasError
                ? "异常"
                : context.HasBlockingProcesses
                    ? "锁定"
                    : context.SimInstalled
                        ? "可用"
                        : "未安装";
            workspaceStateValue.ForeColor =
                !context.HasError &&
                !context.HasBlockingProcesses &&
                context.SimInstalled
                    ? SuccessColor
                    : WarningColor;
        }

        private void AddRouteButton(
            TableLayoutPanel layout,
            AppRoute route,
            int row)
        {
            var button = CreateRouteButton(route.DisplayName);
            button.Tag = route.Id;
            button.AccessibleName = route.DisplayName;
            button.Click += delegate
            {
                RaiseRouteRequested(route, RepositorySource.Local);
            };
            routeButtons[route.Id] = button;
            layout.Controls.Add(button, 0, row);
        }

        private void RaiseRouteRequested(
            AppRoute route,
            RepositorySource repositorySource)
        {
            var handler = RouteRequested;
            if (handler != null)
            {
                handler(
                    this,
                    new NavigationRequestEventArgs(
                        route,
                        repositorySource));
            }
        }

        private static Button CreateRouteButton(string text)
        {
            var button = new Button
            {
                Dock = DockStyle.Fill,
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 6, 0),
                Margin = new Padding(0, 2, 0, 2),
                FlatStyle = FlatStyle.Flat,
                BackColor = RailColor,
                ForeColor = MutedColor,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Bold),
                Cursor = Cursors.Hand,
                TabStop = true,
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(42, 35, 31);
            button.FlatAppearance.MouseDownBackColor = ActiveColor;
            return button;
        }

        private static Label NewLabel(
            string text,
            float size,
            FontStyle style,
            Color color,
            Point location)
        {
            return new Label
            {
                Text = text,
                Location = location,
                AutoSize = true,
                BackColor = Color.Transparent,
                ForeColor = color,
                Font = new Font("Microsoft YaHei UI", size, style),
            };
        }
    }
}
