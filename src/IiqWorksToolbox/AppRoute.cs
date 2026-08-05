using System;
using System.Collections.Generic;

namespace IiqWorksToolbox
{
    internal sealed class AppRoute
    {
        internal const string ConfigurationSwitchId = "configuration-switch";
        internal const string ConfigurationId = "configuration";
        internal const string RepositoryId = "repository";
        internal const string DiagnosticsId = "diagnostics";
        internal const string LicensingId = "licensing";
        internal const string SettingsId = "settings";

        internal static readonly AppRoute Configuration = new AppRoute(
            ConfigurationId,
            "配置管理",
            "管理当前 Sim 配置与软件包组合。",
            1);

        internal static readonly AppRoute ConfigurationSwitch = new AppRoute(
            ConfigurationSwitchId,
            "配置切换",
            "快速查看并切换整套软件包配置。",
            0);

        internal static readonly AppRoute Repository = new AppRoute(
            RepositoryId,
            "仓库",
            "兼容旧版仓库入口。",
            99);

        internal static readonly AppRoute Diagnostics = new AppRoute(
            DiagnosticsId,
            "诊断中心",
            "检查设备、运行状态与诊断信息。",
            2);

        internal static readonly AppRoute Licensing = new AppRoute(
            LicensingId,
            "许可证",
            "查看许可证状态并执行受保护的许可证操作。",
            3);

        internal static readonly AppRoute Settings = new AppRoute(
            SettingsId,
            "设置",
            "配置路径、版本与工具行为。",
            4);

        private static readonly IReadOnlyList<AppRoute> VisibleRoutes =
            Array.AsReadOnly(new[]
            {
                ConfigurationSwitch,
                Configuration,
                Diagnostics,
                Licensing,
                Settings,
            });

        private static readonly IReadOnlyList<AppRoute> DefinedRoutes =
            Array.AsReadOnly(new[]
            {
                ConfigurationSwitch,
                Configuration,
                Repository,
                Diagnostics,
                Licensing,
                Settings,
            });

        private AppRoute(
            string id,
            string displayName,
            string description,
            int order)
        {
            Id = id;
            DisplayName = displayName;
            Description = description;
            Order = order;
        }

        internal string Id { get; private set; }
        internal string DisplayName { get; private set; }
        internal string Description { get; private set; }
        internal int Order { get; private set; }

        internal static IReadOnlyList<AppRoute> All
        {
            get { return VisibleRoutes; }
        }

        internal static AppRoute Find(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            foreach (var route in DefinedRoutes)
            {
                if (string.Equals(
                        route.Id,
                        id,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return route;
                }
            }

            return null;
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }
}
