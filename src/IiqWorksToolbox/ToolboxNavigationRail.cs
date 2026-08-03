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
        private static readonly Color ChildActiveColor =
            Color.FromArgb(49, 39, 34);
        private static readonly Color SuccessColor = Color.FromArgb(48, 185, 139);
        private static readonly Color WarningColor = Color.FromArgb(245, 190, 67);

        private readonly Dictionary<string, Button> routeButtons =
            new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private readonly Button localRepositoryButton;
        private readonly Button onlineRepositoryButton;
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
                RowCount = 11,
                Margin = new Padding(0),
                Padding = new Padding(0),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 132F));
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
            brand.Controls.Add(NewLabel(
                "KUKA 工程资源",
                13F,
                FontStyle.Bold,
                TextColor,
                new Point(14, 3)));
            brand.Controls.Add(NewLabel(
                "iiQWorks.Sim Toolbox · V2",
                7.8F,
                FontStyle.Regular,
                MutedColor,
                new Point(15, 34)));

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
            AddRouteButton(layout, AppRoute.Repository, 4);

            var repositorySources = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(14, 0, 0, 4),
                Padding = new Padding(0),
            };
            repositorySources.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            repositorySources.RowStyles.Add(
                new RowStyle(SizeType.Percent, 50F));
            repositorySources.RowStyles.Add(
                new RowStyle(SizeType.Percent, 50F));
            localRepositoryButton = CreateSourceButton("本地资源");
            localRepositoryButton.Click += delegate
            {
                RaiseRouteRequested(
                    AppRoute.Repository,
                    RepositorySource.Local);
            };
            repositorySources.Controls.Add(localRepositoryButton, 0, 0);
            onlineRepositoryButton = CreateSourceButton("在线资源");
            onlineRepositoryButton.Click += delegate
            {
                RaiseRouteRequested(
                    AppRoute.Repository,
                    RepositorySource.Online);
            };
            repositorySources.Controls.Add(onlineRepositoryButton, 0, 1);
            layout.Controls.Add(repositorySources, 0, 5);

            AddRouteButton(layout, AppRoute.Diagnostics, 6);
            AddRouteButton(layout, AppRoute.Licensing, 7);
            AddRouteButton(layout, AppRoute.Settings, 8);

            var contextCard = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SurfaceColor,
                Margin = new Padding(0, 8, 0, 0),
                Padding = new Padding(12),
            };
            layout.Controls.Add(contextCard, 0, 10);
            var contextTitle = NewLabel(
                "当前工作区",
                8F,
                FontStyle.Bold,
                MutedColor,
                new Point(12, 7));
            contextCard.Controls.Add(contextTitle);
            profileValue = NewLabel(
                "配置读取中",
                9.5F,
                FontStyle.Bold,
                TextColor,
                new Point(12, 26));
            profileValue.AutoEllipsis = true;
            profileValue.Size = new Size(168, 22);
            contextCard.Controls.Add(profileValue);
            simValue = NewLabel(
                "Sim 读取中",
                8F,
                FontStyle.Regular,
                MutedColor,
                new Point(12, 49));
            simValue.AutoEllipsis = true;
            simValue.Size = new Size(168, 20);
            contextCard.Controls.Add(simValue);
            resourceValue = NewLabel(
                "资源读取中",
                8F,
                FontStyle.Regular,
                MutedColor,
                new Point(12, 70));
            resourceValue.AutoEllipsis = true;
            resourceValue.Size = new Size(168, 20);
            contextCard.Controls.Add(resourceValue);
            workspaceStateValue = NewLabel(
                "正在检查状态",
                8F,
                FontStyle.Bold,
                WarningColor,
                new Point(12, 94));
            workspaceStateValue.AutoEllipsis = true;
            workspaceStateValue.Size = new Size(168, 20);
            contextCard.Controls.Add(workspaceStateValue);

            SetActiveRoute(
                AppRoute.ConfigurationSwitch,
                RepositorySource.Local);

            Action updateResponsiveLayout = delegate
            {
                var compact = ClientSize.Height < 540;
                layout.RowStyles[0].Height = compact ? 58F : 68F;
                layout.RowStyles[1].Height = compact ? 22F : 24F;
                for (var row = 2; row <= 8; row++)
                {
                    layout.RowStyles[row].Height = row == 5
                        ? (compact ? 52F : 58F)
                        : (compact ? 36F : 40F);
                }
                layout.RowStyles[10].Height = compact ? 0F : 132F;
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

            var repositoryActive = object.ReferenceEquals(
                route,
                AppRoute.Repository);
            StyleSourceButton(
                localRepositoryButton,
                repositoryActive &&
                    repositorySource == RepositorySource.Local);
            StyleSourceButton(
                onlineRepositoryButton,
                repositoryActive &&
                    repositorySource == RepositorySource.Online);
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
                (repositorySource == RepositorySource.Online
                    ? onlineRepositoryButton
                    : localRepositoryButton).PerformClick();
                return true;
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
                "当前 {0} 个资源 · 仓库 {1} 个",
                context.ActiveProfileResourceCount,
                context.RepositoryPackageCount);
            workspaceStateValue.Text = context.HasError
                ? "工作区状态异常"
                : context.HasBlockingProcesses
                    ? "资源写入已锁定"
                    : context.SimInstalled
                        ? "工作区可用"
                        : "Sim 尚未安装";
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
                    9F,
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

        private static Button CreateSourceButton(string text)
        {
            var button = new Button
            {
                Dock = DockStyle.Fill,
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(13, 0, 4, 0),
                Margin = new Padding(0),
                FlatStyle = FlatStyle.Flat,
                BackColor = RailColor,
                ForeColor = MutedColor,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8F,
                    FontStyle.Regular),
                Cursor = Cursors.Hand,
                TabStop = true,
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor =
                Color.FromArgb(38, 32, 29);
            return button;
        }

        private static void StyleSourceButton(Button button, bool selected)
        {
            button.BackColor = selected ? ChildActiveColor : RailColor;
            button.ForeColor = selected ? AccentColor : MutedColor;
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
