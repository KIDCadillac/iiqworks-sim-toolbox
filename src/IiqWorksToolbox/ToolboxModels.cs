using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class ToolboxPaths
    {
        private static readonly string[] SimInstallEvidenceFiles =
        {
            "UX.Kuka.Sim.ApplicationCore.dll",
            "KRCLicensing.dll",
            "VisualComponents.Engine.exe",
            "VisualComponents.Engine.Launcher.exe",
        };

        private static readonly string[] SimProductVersionFiles =
        {
            "UX.Kuka.Sim.ApplicationCore.dll",
            "KRCLicensing.dll",
        };

        internal string SimRoot { get; private set; }
        internal string AppConfigPath { get; private set; }
        internal string ProfilesRoot { get; private set; }
        internal string EngineConfigPath { get; private set; }
        internal string ActivatorPath { get; private set; }
        internal string LauncherPath { get; private set; }
        internal string BackupRoot { get; private set; }
        internal string CockpitRestBase { get; private set; }
        internal string CockpitInstallRoot { get; private set; }
        internal string CockpitExecutablePath { get; private set; }
        internal string CockpitServicePath { get; private set; }
        internal string CockpitProductVersion { get; private set; }
        internal string SimVersion { get; private set; }
        internal string SimInstallRoot { get; private set; }
        internal string CockpitConnectionPath { get; private set; }
        internal string RepositoryRoot { get; private set; }
        internal bool IsSandbox { get; private set; }
        internal string SettingsPath { get; private set; }
        internal List<SimVersionInfo> AvailableSimVersions { get; private set; }
        internal bool CockpitRestBasePinned { get; private set; }

        internal bool SimInstalled
        {
            get
            {
                var selected = SelectedSimVersionInfo();
                return selected != null
                    ? selected.Installed
                    : HasSimInstallationEvidence(SimInstallRoot);
            }
        }

        internal string SimProductVersion
        {
            get
            {
                var selected = SelectedSimVersionInfo();
                return selected == null ? null : selected.ProductVersion;
            }
        }

        internal string SimVersionDisplay
        {
            get
            {
                var selected = SelectedSimVersionInfo();
                return selected == null
                    ? SimVersion
                    : selected.DisplayVersion;
            }
        }

        internal bool SimUserDataFound
        {
            get { return Directory.Exists(SimRoot); }
        }

        internal bool ActivatorFound
        {
            get { return File.Exists(ActivatorPath); }
        }

        internal bool RepositoryFound
        {
            get { return Directory.Exists(RepositoryRoot); }
        }

        internal bool CockpitServiceFound
        {
            get { return File.Exists(CockpitServicePath); }
        }

        internal bool CockpitInstalled
        {
            get
            {
                return CockpitServiceFound &&
                    !string.IsNullOrWhiteSpace(CockpitInstallRoot) &&
                    Directory.Exists(CockpitInstallRoot);
            }
        }

        internal bool CockpitFeatureAvailable
        {
            get { return CockpitInstalled; }
        }

        internal string ResolveCockpitRestBase()
        {
            if (CockpitRestBasePinned)
            {
                return CockpitRestBase;
            }

            var detected = CockpitBaseFromConnection(CockpitConnectionPath);
            return string.IsNullOrWhiteSpace(detected)
                ? CockpitRestBase
                : detected;
        }

        internal static ToolboxPaths Create(
            string simRootOverride,
            string engineConfigOverride,
            string cockpitBaseOverride,
            string repositoryRootOverride)
        {
            return Create(
                simRootOverride,
                null,
                engineConfigOverride,
                null,
                cockpitBaseOverride,
                repositoryRootOverride);
        }

        internal static ToolboxPaths Create(
            string simRootOverride,
            string simInstallRootOverride,
            string engineConfigOverride,
            string activatorPathOverride,
            string cockpitBaseOverride,
            string repositoryRootOverride)
        {
            return Create(
                simRootOverride,
                simInstallRootOverride,
                engineConfigOverride,
                activatorPathOverride,
                cockpitBaseOverride,
                repositoryRootOverride,
                null);
        }

        internal static ToolboxPaths Create(
            string simRootOverride,
            string simInstallRootOverride,
            string engineConfigOverride,
            string activatorPathOverride,
            string cockpitBaseOverride,
            string repositoryRootOverride,
            string simVersionOverride)
        {
            var localAppData = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_LOCALAPPDATA");
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);
            }

            var programFiles = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_PROGRAMFILES");
            if (string.IsNullOrWhiteSpace(programFiles))
            {
                programFiles = Environment.GetEnvironmentVariable("ProgramW6432");
            }
            if (string.IsNullOrWhiteSpace(programFiles))
            {
                programFiles = Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFiles);
            }

            var commonAppData = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COMMONAPPDATA");
            if (string.IsNullOrWhiteSpace(commonAppData))
            {
                commonAppData = Environment.GetFolderPath(
                    Environment.SpecialFolder.CommonApplicationData);
            }

            var publicRoot = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_PUBLIC");
            if (string.IsNullOrWhiteSpace(publicRoot))
            {
                publicRoot = Environment.GetEnvironmentVariable("PUBLIC");
            }

            var userKukaRoot = Path.Combine(localAppData, "KUKA");
            var installKukaRoot = Path.Combine(programFiles, "KUKA");
            var isSandbox = !string.IsNullOrWhiteSpace(simRootOverride);
            var settings = isSandbox
                ? new ToolboxUserSettings()
                : ToolboxUserSettings.Load(localAppData);
            var selectedVersion = FirstValue(
                simVersionOverride,
                settings.SelectedSimVersion);
            var effectiveSimRoot = FirstValue(
                simRootOverride, settings.SimRoot);
            var effectiveInstallRoot = FirstValue(
                simInstallRootOverride, settings.SimInstallRoot);
            var effectiveEngineConfig = FirstValue(
                engineConfigOverride, settings.EngineConfigPath);
            var effectiveActivator = FirstValue(
                activatorPathOverride, settings.ActivatorPath);
            var effectiveRepository = FirstValue(
                repositoryRootOverride, settings.RepositoryRoot);
            var effectiveCockpitService = FirstValue(
                Environment.GetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_COCKPIT_SERVICE"),
                settings.CockpitServicePath);
            var availableVersions = DiscoverSimVersions(
                userKukaRoot,
                installKukaRoot);
            if (isSandbox && !string.Equals(
                Environment.GetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_SANDBOX_DISCOVER_ALL"),
                "1",
                StringComparison.Ordinal))
            {
                availableVersions.Clear();
            }

            if (!string.IsNullOrWhiteSpace(selectedVersion))
            {
                if (string.IsNullOrWhiteSpace(simRootOverride) &&
                    !string.Equals(
                        ProductVersionFromDirectory(
                            effectiveSimRoot,
                            "iiQWorks.Sim "),
                        selectedVersion,
                        StringComparison.OrdinalIgnoreCase))
                {
                    effectiveSimRoot = null;
                }
                if (string.IsNullOrWhiteSpace(simInstallRootOverride) &&
                    !string.Equals(
                        ProductVersionFromDirectory(
                            effectiveInstallRoot,
                            "iiQWorks.Sim "),
                        selectedVersion,
                        StringComparison.OrdinalIgnoreCase))
                {
                    effectiveInstallRoot = null;
                    if (string.IsNullOrWhiteSpace(engineConfigOverride))
                    {
                        effectiveEngineConfig = null;
                    }
                    if (string.IsNullOrWhiteSpace(activatorPathOverride))
                    {
                        effectiveActivator = null;
                    }
                }
            }

            var simRoot = string.IsNullOrWhiteSpace(effectiveSimRoot)
                ? !string.IsNullOrWhiteSpace(selectedVersion)
                    ? Path.Combine(
                        userKukaRoot,
                        "iiQWorks.Sim " + selectedVersion)
                    : FindBestSimUserDirectory(
                        userKukaRoot, installKukaRoot)
                : Path.GetFullPath(effectiveSimRoot);
            if (string.IsNullOrWhiteSpace(simRoot))
            {
                simRoot = Path.Combine(userKukaRoot, "iiQWorks.Sim 1.3");
            }

            var simVersion = ProductVersionFromDirectory(
                simRoot, "iiQWorks.Sim ");
            if (string.IsNullOrWhiteSpace(simVersion))
            {
                simVersion = "1.3";
            }

            var exactInstallRoot = Path.Combine(
                installKukaRoot, "iiQWorks.Sim " + simVersion);
            var installRoot = !string.IsNullOrWhiteSpace(effectiveInstallRoot)
                ? Path.GetFullPath(effectiveInstallRoot)
                : Directory.Exists(exactInstallRoot)
                    ? exactInstallRoot
                    : FindHighestProductDirectory(
                        installKukaRoot, "iiQWorks.Sim ");
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                installRoot = exactInstallRoot;
            }

            var appConfigPath = FindAppConfig(simRoot, simVersion);
            var selectedVersionInfo = availableVersions.FirstOrDefault(item =>
                string.Equals(
                    item.Version,
                    simVersion,
                    StringComparison.OrdinalIgnoreCase));
            if (selectedVersionInfo == null)
            {
                selectedVersionInfo = new SimVersionInfo
                {
                    Version = simVersion,
                };
                availableVersions.Add(selectedVersionInfo);
            }
            selectedVersionInfo.UserRoot = simRoot;
            selectedVersionInfo.InstallRoot = installRoot;
            selectedVersionInfo.AppConfigPath = appConfigPath;
            selectedVersionInfo.ProfilesRoot = Path.Combine(
                simRoot,
                "OptionProfiles");
            selectedVersionInfo.UserDataFound = Directory.Exists(simRoot);
            PopulateSimInstallationMetadata(selectedVersionInfo);
            availableVersions = availableVersions
                .OrderByDescending(item =>
                    ParseVersionOrZero(item.Version))
                .ToList();
            var cockpitConnection = FindCockpitConnection(userKukaRoot);
            var environmentCockpitBase = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_BASE");
            var cockpitBasePinned =
                !string.IsNullOrWhiteSpace(cockpitBaseOverride) ||
                !string.IsNullOrWhiteSpace(environmentCockpitBase);
            var cockpitBase = string.IsNullOrWhiteSpace(cockpitBaseOverride)
                ? environmentCockpitBase
                : cockpitBaseOverride;
            if (string.IsNullOrWhiteSpace(cockpitBase))
            {
                cockpitBase = CockpitBaseFromConnection(cockpitConnection);
            }
            var cockpitInstallRoot = FindHighestProductDirectory(
                installKukaRoot,
                "iiQWorks.Cockpit ");
            if (string.IsNullOrWhiteSpace(cockpitInstallRoot))
            {
                cockpitInstallRoot = Path.Combine(
                    installKukaRoot,
                    "iiQWorks.Cockpit 1.4");
            }
            var cockpitServicePath =
                !string.IsNullOrWhiteSpace(effectiveCockpitService)
                    ? Path.GetFullPath(effectiveCockpitService)
                    : Path.Combine(
                        cockpitInstallRoot,
                        "Service",
                        "Kuka.Cockpit.Service.exe");
            if (!string.IsNullOrWhiteSpace(effectiveCockpitService))
            {
                var serviceDirectory = Path.GetDirectoryName(
                    cockpitServicePath);
                if (!string.IsNullOrWhiteSpace(serviceDirectory) &&
                    string.Equals(
                        Path.GetFileName(serviceDirectory),
                        "Service",
                        StringComparison.OrdinalIgnoreCase))
                {
                    var derivedInstallRoot = Directory.GetParent(
                        serviceDirectory);
                    if (derivedInstallRoot != null)
                    {
                        cockpitInstallRoot = derivedInstallRoot.FullName;
                    }
                }
            }
            var cockpitExecutablePath = Path.Combine(
                cockpitInstallRoot,
                "Kuka.Cockpit.exe");
            var cockpitFamilyVersion = ProductVersionFromDirectory(
                cockpitInstallRoot,
                "iiQWorks.Cockpit ");
            var cockpitProductVersion = DetectProductVersion(
                cockpitFamilyVersion,
                cockpitExecutablePath,
                cockpitServicePath);

            var repositoryRoot = string.IsNullOrWhiteSpace(
                    effectiveRepository)
                ? null
                : Path.GetFullPath(effectiveRepository);
            if (string.IsNullOrWhiteSpace(repositoryRoot))
            {
                if (isSandbox)
                {
                    repositoryRoot = Path.Combine(
                        simRoot, ".software-repository");
                }
                else
                {
                    var publicRepository =
                        string.IsNullOrWhiteSpace(publicRoot)
                            ? null
                            : Path.Combine(
                                publicRoot,
                                "KUKA",
                                "iiQWorks",
                                "OptionPackages");
                    var commonRepository = Path.Combine(
                        commonAppData,
                        "KUKA",
                        "iiQWorks",
                        "OptionPackages");
                    repositoryRoot =
                        !string.IsNullOrWhiteSpace(publicRepository) &&
                        Directory.Exists(publicRepository)
                            ? publicRepository
                            : Directory.Exists(commonRepository)
                                ? commonRepository
                                : publicRepository ?? commonRepository;
                }
            }

            return new ToolboxPaths
            {
                SimRoot = simRoot,
                SimVersion = simVersion,
                SimInstallRoot = installRoot,
                AppConfigPath = appConfigPath,
                ProfilesRoot = Path.Combine(simRoot, "OptionProfiles"),
                EngineConfigPath = string.IsNullOrWhiteSpace(effectiveEngineConfig)
                    ? Path.Combine(installRoot, "VisualComponents.Engine.exe.config")
                    : Path.GetFullPath(effectiveEngineConfig),
                ActivatorPath = string.IsNullOrWhiteSpace(effectiveActivator)
                    ? Path.Combine(installRoot, "VcActivatorCmd.exe")
                    : Path.GetFullPath(effectiveActivator),
                LauncherPath = Path.Combine(
                    installRoot, "VisualComponents.Engine.Launcher.exe"),
                BackupRoot = !isSandbox
                    ? Path.Combine(
                        localAppData,
                        "KUKA",
                        "iiQWorks Plugin Toolbox",
                        "Backups")
                    : Path.Combine(simRoot, ".toolbox-backups"),
                CockpitRestBase = cockpitBase,
                CockpitRestBasePinned = cockpitBasePinned,
                CockpitInstallRoot = cockpitInstallRoot,
                CockpitExecutablePath = cockpitExecutablePath,
                CockpitServicePath = cockpitServicePath,
                CockpitProductVersion = cockpitProductVersion,
                CockpitConnectionPath = cockpitConnection,
                RepositoryRoot = repositoryRoot,
                IsSandbox = isSandbox,
                SettingsPath = ToolboxUserSettings.GetSettingsPath(localAppData),
                AvailableSimVersions = availableVersions,
            };
        }

        private static string FirstValue(string first, string second)
        {
            return !string.IsNullOrWhiteSpace(first) ? first : second;
        }

        private static string FindHighestProductDirectory(
            string root,
            string prefix)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            {
                return null;
            }

            return Directory.GetDirectories(root, prefix + "*")
                .Select(path => new
                {
                    Path = path,
                    Version = ParseProductVersion(path, prefix),
                })
                .Where(item => item.Version != null)
                .OrderByDescending(item => item.Version)
                .ThenByDescending(item =>
                    Directory.GetLastWriteTimeUtc(item.Path))
                .Select(item => item.Path)
                .FirstOrDefault();
        }

        private static string FindBestSimUserDirectory(
            string userKukaRoot,
            string installKukaRoot)
        {
            const string prefix = "iiQWorks.Sim ";
            if (!Directory.Exists(userKukaRoot))
            {
                return null;
            }

            var candidates = Directory.GetDirectories(
                    userKukaRoot, prefix + "*")
                .Select(path => new
                {
                    Path = path,
                    Version = ParseProductVersion(path, prefix),
                })
                .Where(item => item.Version != null)
                .Select(item => new
                {
                    item.Path,
                    item.Version,
                    Installed = HasSimInstallationEvidence(Path.Combine(
                        installKukaRoot,
                        prefix + item.Version)),
                    HasAppConfig = Directory.Exists(Path.Combine(
                        item.Path, "AppConfig")),
                })
                .OrderByDescending(item =>
                    item.Installed && item.HasAppConfig)
                .ThenByDescending(item => item.Version)
                .ToList();
            return candidates.Select(item => item.Path).FirstOrDefault();
        }

        private static List<SimVersionInfo> DiscoverSimVersions(
            string userKukaRoot,
            string installKukaRoot)
        {
            const string prefix = "iiQWorks.Sim ";
            var versions = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(userKukaRoot))
            {
                foreach (var path in Directory.GetDirectories(
                    userKukaRoot,
                    prefix + "*"))
                {
                    var version = ProductVersionFromDirectory(path, prefix);
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        versions.Add(version);
                    }
                }
            }
            if (Directory.Exists(installKukaRoot))
            {
                foreach (var path in Directory.GetDirectories(
                    installKukaRoot,
                    prefix + "*"))
                {
                    var version = ProductVersionFromDirectory(path, prefix);
                    if (!string.IsNullOrWhiteSpace(version))
                    {
                        versions.Add(version);
                    }
                }
            }

            return versions
                .Select(version =>
                {
                    var userRoot = Path.Combine(
                        userKukaRoot,
                        prefix + version);
                    var installRoot = Path.Combine(
                        installKukaRoot,
                        prefix + version);
                    var result = new SimVersionInfo
                    {
                        Version = version,
                        UserRoot = userRoot,
                        InstallRoot = installRoot,
                        AppConfigPath = FindAppConfig(userRoot, version),
                        ProfilesRoot = Path.Combine(
                            userRoot,
                            "OptionProfiles"),
                        UserDataFound = Directory.Exists(userRoot),
                    };
                    PopulateSimInstallationMetadata(result);
                    return result;
                })
                .OrderByDescending(item => ParseVersionOrZero(item.Version))
                .ToList();
        }

        private SimVersionInfo SelectedSimVersionInfo()
        {
            return AvailableSimVersions == null
                ? null
                : AvailableSimVersions.FirstOrDefault(item => string.Equals(
                    item.Version,
                    SimVersion,
                    StringComparison.OrdinalIgnoreCase));
        }

        private static void PopulateSimInstallationMetadata(
            SimVersionInfo versionInfo)
        {
            versionInfo.Installed = HasSimInstallationEvidence(
                versionInfo.InstallRoot);
            versionInfo.ProductVersion = null;
            versionInfo.ProductVersionSource = null;
            if (!versionInfo.Installed)
            {
                return;
            }

            foreach (var fileName in SimProductVersionFiles)
            {
                var candidate = Path.Combine(
                    versionInfo.InstallRoot,
                    fileName);
                if (!File.Exists(candidate))
                {
                    continue;
                }

                try
                {
                    var metadata = FileVersionInfo.GetVersionInfo(candidate);
                    var detected = ExactVersionForFamily(
                        metadata.FileVersion,
                        versionInfo.Version);
                    if (string.IsNullOrWhiteSpace(detected))
                    {
                        detected = ExactVersionForFamily(
                            metadata.ProductVersion,
                            versionInfo.Version);
                    }
                    if (!string.IsNullOrWhiteSpace(detected))
                    {
                        versionInfo.ProductVersion = detected;
                        versionInfo.ProductVersionSource = fileName;
                        return;
                    }
                }
                catch
                {
                }
            }
        }

        private static bool HasSimInstallationEvidence(string installRoot)
        {
            return !string.IsNullOrWhiteSpace(installRoot) &&
                Directory.Exists(installRoot) &&
                SimInstallEvidenceFiles.Any(fileName =>
                    File.Exists(Path.Combine(installRoot, fileName)));
        }

        private static string ExactVersionForFamily(
            string rawVersion,
            string familyVersion)
        {
            if (string.IsNullOrWhiteSpace(rawVersion) ||
                string.IsNullOrWhiteSpace(familyVersion))
            {
                return null;
            }

            var match = Regex.Match(
                rawVersion,
                "(?<!\\d)(\\d+(?:\\.\\d+){2,3})(?!\\d)");
            if (!match.Success)
            {
                return null;
            }

            Version exact;
            Version family;
            if (!Version.TryParse(match.Groups[1].Value, out exact) ||
                !Version.TryParse(familyVersion, out family) ||
                exact.Major != family.Major ||
                exact.Minor != family.Minor)
            {
                return null;
            }

            return match.Groups[1].Value;
        }

        private static string DetectProductVersion(
            string familyVersion,
            params string[] candidateFiles)
        {
            foreach (var candidate in candidateFiles ?? new string[0])
            {
                if (string.IsNullOrWhiteSpace(candidate) ||
                    !File.Exists(candidate))
                {
                    continue;
                }
                try
                {
                    var metadata = FileVersionInfo.GetVersionInfo(candidate);
                    var detected = ExactVersionForFamily(
                        metadata.ProductVersion,
                        familyVersion);
                    if (string.IsNullOrWhiteSpace(detected))
                    {
                        detected = ExactVersionForFamily(
                            metadata.FileVersion,
                            familyVersion);
                    }
                    if (!string.IsNullOrWhiteSpace(detected))
                    {
                        return detected;
                    }
                }
                catch
                {
                }
            }
            return familyVersion;
        }

        private static Version ParseVersionOrZero(string value)
        {
            Version version;
            return Version.TryParse(value, out version)
                ? version
                : new Version(0, 0);
        }

        private static Version ParseProductVersion(
            string path,
            string prefix)
        {
            var text = ProductVersionFromDirectory(path, prefix);
            Version version;
            return Version.TryParse(text, out version) ? version : null;
        }

        private static string ProductVersionFromDirectory(
            string path,
            string prefix)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }
            var name = Path.GetFileName(
                path.TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(name) ||
                !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var candidate = name.Substring(prefix.Length).Trim();
            return Regex.IsMatch(candidate, "^\\d+(\\.\\d+){1,3}$")
                ? candidate
                : null;
        }

        private static string FindAppConfig(
            string simRoot,
            string simVersion)
        {
            var appConfigRoot = Path.Combine(simRoot, "AppConfig");
            var preferred = Path.Combine(
                appConfigRoot, simVersion + ".0", "app.config");
            if (File.Exists(preferred))
            {
                return preferred;
            }

            if (Directory.Exists(appConfigRoot))
            {
                var discovered = Directory.GetFiles(
                        appConfigRoot,
                        "app.config",
                        SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(discovered))
                {
                    return discovered;
                }
            }

            return preferred;
        }

        private static string FindCockpitConnection(string userKukaRoot)
        {
            var cockpitRoot = FindHighestProductDirectory(
                userKukaRoot, "iiQWorks.Cockpit ");
            if (string.IsNullOrWhiteSpace(cockpitRoot))
            {
                return null;
            }

            var connection = Path.Combine(
                cockpitRoot, "communication", "connectioninfo.json");
            return File.Exists(connection) ? connection : null;
        }

        internal static string CockpitBaseFromConnection(string connectionPath)
        {
            const string endpoint = "/api/SoftwareRepoItem";
            if (!string.IsNullOrWhiteSpace(connectionPath) &&
                File.Exists(connectionPath))
            {
                try
                {
                    var serializer = new JavaScriptSerializer();
                    var payload = serializer.Deserialize<
                        Dictionary<string, object>>(
                        File.ReadAllText(connectionPath));
                    object rawPort;
                    int grpcPort;
                    if (payload != null &&
                        payload.TryGetValue("Port", out rawPort) &&
                        int.TryParse(
                            Convert.ToString(rawPort),
                            out grpcPort) &&
                        grpcPort > 0 &&
                        grpcPort < 65535)
                    {
                        return "http://127.0.0.1:" +
                            (grpcPort + 1) + endpoint;
                    }
                }
                catch
                {
                }
            }

            return "http://127.0.0.1:23192" + endpoint;
        }
    }

    internal sealed class SimVersionInfo
    {
        internal string Version { get; set; }
        internal string ProductVersion { get; set; }
        internal string ProductVersionSource { get; set; }
        internal string UserRoot { get; set; }
        internal string InstallRoot { get; set; }
        internal string AppConfigPath { get; set; }
        internal string ProfilesRoot { get; set; }
        internal bool UserDataFound { get; set; }
        internal bool Installed { get; set; }

        internal string DisplayVersion
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(ProductVersion))
                {
                    return ProductVersion;
                }
                if (Installed)
                {
                    return Version + "（小版本未知）";
                }
                if (UserDataFound)
                {
                    return Version + "（仅配置）";
                }
                return Version + "（未安装）";
            }
        }

        public override string ToString()
        {
            return DisplayVersion;
        }
    }

    internal sealed class KopPackageManifest
    {
        internal string Name { get; set; }
        internal string DisplayName { get; set; }
        internal string Version { get; set; }
        internal string FilePath { get; set; }
        internal string SupportedKrcVersion { get; set; }
        internal List<KopDependencyVersionInfo> Dependencies
        {
            get;
            private set;
        }

        internal KopPackageManifest()
        {
            Dependencies = new List<KopDependencyVersionInfo>();
        }

        internal string ControllerCompatibility
        {
            get
            {
                var declared = Dependencies
                    .Where(item =>
                        item.IsSupported == true &&
                        item.IsApplication &&
                        !item.IsSimDependency)
                    .Select(item => item.DisplayText)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                if (declared.Length > 0)
                {
                    return string.Join("、", declared);
                }

                return string.IsNullOrWhiteSpace(SupportedKrcVersion)
                    ? "未声明"
                    : "KRC " + SupportedKrcVersion + "（旧字段）";
            }
        }

        internal string SimCompatibility
        {
            get
            {
                var declared = Dependencies
                    .Where(item =>
                        item.IsSupported == true &&
                        item.IsApplication &&
                        item.IsSimDependency)
                    .Select(item => item.DisplayText)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                return declared.Length == 0
                    ? "未声明"
                    : string.Join("、", declared);
            }
        }

        public override string ToString()
        {
            return Name + "  " + Version;
        }
    }

    internal sealed class KopDependencyVersionInfo
    {
        internal string DependencyType { get; set; }
        internal string Identifier { get; set; }
        internal string VersionRange { get; set; }
        internal bool? IsSupported { get; set; }
        internal bool? IgnoreDependencyInSimOptionManagement { get; set; }

        internal bool IsApplication
        {
            get
            {
                return string.Equals(
                    DependencyType,
                    "Application",
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        internal bool IsSimDependency
        {
            get
            {
                var normalized = (Identifier ?? string.Empty)
                    .Replace(".", string.Empty)
                    .Replace(" ", string.Empty);
                return string.Equals(
                    normalized,
                    "IiQWorksSim",
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        internal string DisplayIdentifier
        {
            get
            {
                return IsSimDependency
                    ? "iiQWorks.Sim"
                    : string.IsNullOrWhiteSpace(Identifier)
                        ? "未知系统"
                        : Identifier;
            }
        }

        internal string DisplayText
        {
            get
            {
                return DisplayIdentifier + " " +
                    (string.IsNullOrWhiteSpace(VersionRange)
                        ? "版本未声明"
                        : VersionRange);
            }
        }
    }

    internal sealed class OptionPackageInfo
    {
        internal string Name { get; set; }
        internal string Version { get; set; }

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(Version)
                ? Name
                : Name + "  " + Version;
        }
    }

    internal sealed class KopProfileInfo
    {
        internal string Name { get; set; }
        internal string FilePath { get; set; }
        internal List<OptionPackageInfo> Packages { get; private set; }
        internal string Error { get; set; }

        internal KopProfileInfo()
        {
            Packages = new List<OptionPackageInfo>();
        }

        internal string PackageSummary
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Error))
                {
                    return "配置文件异常";
                }

                if (Packages.Count == 0)
                {
                    return "无附加软件包";
                }

                return Packages.Count == 1
                    ? Packages[0].ToString()
                    : Packages.Count + " 个软件包";
            }
        }
    }

    internal sealed class RepositoryPackageInfo
    {
        internal string Name { get; set; }
        internal string Version { get; set; }
        internal string KopPath { get; set; }
        internal string VersionRoot { get; set; }
        internal string Sha256 { get; set; }
        internal long SizeBytes { get; set; }
        internal string SupportedKrcVersion { get; set; }
        internal string ControllerCompatibility { get; set; }
        internal string SimCompatibility { get; set; }
        internal List<string> ReferencedProfiles { get; private set; }
        internal bool IsLoadedByActiveProfile { get; set; }
        internal string Error { get; set; }

        internal RepositoryPackageInfo()
        {
            ReferencedProfiles = new List<string>();
        }

        internal string CompatibilitySummary
        {
            get
            {
                return
                    (string.IsNullOrWhiteSpace(ControllerCompatibility)
                        ? "未声明"
                        : ControllerCompatibility) +
                    "  ·  " +
                    (string.IsNullOrWhiteSpace(SimCompatibility)
                        ? "未声明"
                        : SimCompatibility);
            }
        }

        public override string ToString()
        {
            return Name + "  " + Version;
        }
    }

    /// <summary>
    /// One exact local resource version. This catalog includes both the
    /// installable KOP repository and the read-only Cockpit Downloads trees.
    /// Only records explicitly marked as installable KOPs may be bound to a
    /// Sim configuration.
    /// </summary>
    internal sealed class LocalResourceInfo
    {
        internal string ResourceType { get; set; }
        internal string Identifier { get; set; }
        internal string DisplayName { get; set; }
        internal string Version { get; set; }
        internal string LocalPath { get; set; }
        internal string Sha256 { get; set; }
        internal string Description { get; set; }
        internal string Author { get; set; }
        internal string ControllerCompatibility { get; set; }
        internal string SimCompatibility { get; set; }
        internal string Source { get; set; }
        internal bool IsInstallableKop { get; set; }
        internal bool IsLoadedByActiveProfile { get; set; }
        internal string Error { get; set; }
        internal List<string> ReferencedProfiles { get; private set; }

        internal LocalResourceInfo()
        {
            ReferencedProfiles = new List<string>();
        }
    }

    internal sealed class ToolboxStatus
    {
        internal string ActiveProfile { get; set; }
        internal List<KopProfileInfo> Profiles { get; private set; }
        internal List<RepositoryPackageInfo> RepositoryPackages
        {
            get;
            private set;
        }
        internal List<LocalResourceInfo> LocalResources
        {
            get;
            private set;
        }
        internal List<string> BlockingProcesses { get; private set; }
        internal int VisualComponentsEngineProcessCount { get; set; }
        internal bool? CredentialLicensingEnabled { get; set; }
        internal string RepositoryError { get; set; }
        internal string Error { get; set; }

        internal ToolboxStatus()
        {
            Profiles = new List<KopProfileInfo>();
            RepositoryPackages = new List<RepositoryPackageInfo>();
            LocalResources = new List<LocalResourceInfo>();
            BlockingProcesses = new List<string>();
        }
    }

    internal sealed class OperationResult
    {
        internal bool Success { get; set; }
        internal string Message { get; set; }
        internal string BackupPath { get; set; }

        internal static OperationResult Ok(string message, string backupPath)
        {
            return new OperationResult
            {
                Success = true,
                Message = message,
                BackupPath = backupPath,
            };
        }

        internal static OperationResult Fail(string message)
        {
            return new OperationResult
            {
                Success = false,
                Message = message,
            };
        }
    }
}
