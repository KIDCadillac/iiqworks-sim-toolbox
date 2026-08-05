using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

namespace IiqWorksToolbox
{
    internal sealed partial class ToolboxService
    {
        private static readonly string[] BlockingProcessNames =
        {
            "VisualComponents.Engine",
            "VisualComponents.Engine.Launcher",
            "VisualComponents.Engine.Headless",
            "SimScriptRunner",
        };

        private ToolboxPaths paths;

        internal ToolboxService(ToolboxPaths paths)
        {
            this.paths = paths;
        }

        internal ToolboxPaths Paths
        {
            get { return paths; }
        }

        internal void UpdatePaths(ToolboxPaths updatedPaths)
        {
            if (updatedPaths == null)
            {
                throw new ArgumentNullException("updatedPaths");
            }

            paths = updatedPaths;
        }

        internal ToolboxStatus ReadStatus()
        {
            return ReadStatus(true);
        }

        internal ToolboxStatus ReadStatus(bool includeRepository)
        {
            var status = new ToolboxStatus();
            try
            {
                status.ActiveProfile = ReadActiveProfile();
                status.Profiles.AddRange(ReadProfiles());
            }
            catch (Exception ex)
            {
                status.Error = ex.Message;
            }

            if (includeRepository)
            {
                try
                {
                    status.RepositoryPackages.AddRange(
                        ReadRepositoryPackages(
                            status.Profiles,
                            status.ActiveProfile));
                    status.LocalResources.AddRange(
                        ReadLocalResources(status.RepositoryPackages));
                }
                catch (Exception ex)
                {
                    status.RepositoryError = ex.Message;
                }
            }

            try
            {
                var blockingProcesses = GetBlockingProcesses();
                status.BlockingProcesses.AddRange(blockingProcesses);
                status.VisualComponentsEngineProcessCount =
                    GetVisualComponentsEngineProcesses().Count;
                status.CredentialLicensingEnabled = ReadCredentialLicensingMode();
            }
            catch (Exception ex)
            {
                if (string.IsNullOrWhiteSpace(status.Error))
                {
                    status.Error = ex.Message;
                }
            }

            return status;
        }

        internal string ReadActiveProfile()
        {
            return ReadActiveProfile(paths.AppConfigPath);
        }

        private static string ReadActiveProfile(string appConfigPath)
        {
            if (!File.Exists(appConfigPath))
            {
                throw new FileNotFoundException(
                    "找不到 iiQWorks.Sim 用户配置。", appConfigPath);
            }

            var document = LoadXml(appConfigPath);
            var node = document.SelectSingleNode(
                "//OptionPackageHandlingConfigurationSection/OptionProfile");
            if (node == null || node.Attributes == null)
            {
                throw new InvalidDataException("用户配置中缺少 OptionProfile 节点。");
            }

            var attribute = node.Attributes["ProfileName"];
            if (attribute == null || string.IsNullOrWhiteSpace(attribute.Value))
            {
                throw new InvalidDataException("当前 KOP 配置名称为空。");
            }

            return attribute.Value.Trim();
        }

        internal IList<KopProfileInfo> ReadProfiles()
        {
            return ReadProfiles(paths.ProfilesRoot);
        }

        private static IList<KopProfileInfo> ReadProfiles(
            string profilesRoot)
        {
            var result = new List<KopProfileInfo>();
            if (!Directory.Exists(profilesRoot))
            {
                return result;
            }

            foreach (var file in Directory.GetFiles(profilesRoot, "*.profile")
                .OrderBy(item => item, StringComparer.OrdinalIgnoreCase))
            {
                var profile = new KopProfileInfo
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    FilePath = file,
                };

                try
                {
                    var document = LoadXml(file);
                    ValidateProfileDocument(document, profile.Name);
                    var nodes = document.SelectNodes("//OptionPackageConfiguration");
                    if (nodes != null)
                    {
                        foreach (XmlNode node in nodes)
                        {
                            var name = ChildText(node, "Name");
                            if (string.IsNullOrWhiteSpace(name))
                            {
                                continue;
                            }

                            profile.Packages.Add(new OptionPackageInfo
                            {
                                Name = name,
                                Version = ReadVersion(node.SelectSingleNode("Version")),
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    profile.Error = ex.Message;
                }

                result.Add(profile);
            }

            return result;
        }

        internal IList<RepositoryPackageInfo> ReadRepositoryPackages(
            IList<KopProfileInfo> profiles,
            string activeProfile)
        {
            var result = new List<RepositoryPackageInfo>();
            if (!Directory.Exists(paths.RepositoryRoot))
            {
                return result;
            }

            var profileScopes = paths.AvailableSimVersions
                .Where(version =>
                    version != null &&
                    !string.IsNullOrWhiteSpace(version.Version))
                .Select(version =>
                {
                    string scopedActive = null;
                    try
                    {
                        scopedActive = ReadActiveProfile(
                            version.AppConfigPath);
                    }
                    catch
                    {
                    }
                    return new
                    {
                        version.Version,
                        Profiles = ReadProfiles(version.ProfilesRoot),
                        ActiveProfile = scopedActive,
                    };
                })
                .ToList();

            foreach (var packageRoot in Directory.GetDirectories(
                paths.RepositoryRoot))
            {
                var packageName = Path.GetFileName(packageRoot);
                if (string.IsNullOrWhiteSpace(packageName) ||
                    packageName.StartsWith("_", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] versionRoots;
                try
                {
                    versionRoots = Directory.GetDirectories(packageRoot);
                }
                catch
                {
                    continue;
                }

                foreach (var versionRoot in versionRoots)
                {
                    var versionText = Path.GetFileName(versionRoot);
                    Version parsedVersion;
                    if (!Version.TryParse(versionText, out parsedVersion))
                    {
                        continue;
                    }

                    var item = new RepositoryPackageInfo
                    {
                        Name = packageName,
                        Version = versionText,
                        VersionRoot = versionRoot,
                    };

                    try
                    {
                        var preferredKop = Path.Combine(
                            versionRoot, packageName + ".kop");
                        var kopCandidates = Directory.GetFiles(
                            versionRoot,
                            "*.kop",
                            SearchOption.TopDirectoryOnly)
                            .OrderBy(
                                path => path,
                                StringComparer.OrdinalIgnoreCase)
                            .ToArray();
                        item.KopPath = File.Exists(preferredKop)
                            ? preferredKop
                            : kopCandidates.FirstOrDefault();
                        if (string.IsNullOrWhiteSpace(item.KopPath))
                        {
                            item.Error = "版本目录中缺少 .kop 文件";
                        }
                        else
                        {
                            var file = new FileInfo(item.KopPath);
                            item.SizeBytes = file.Length;
                            item.Sha256 = ComputeSha256(item.KopPath);
                            var manifest = ReadKopManifest(item.KopPath);
                            item.Name = manifest.Name;
                            item.Version = manifest.Version;
                            item.SupportedKrcVersion =
                                manifest.SupportedKrcVersion;
                            item.ControllerCompatibility =
                                manifest.ControllerCompatibility;
                            item.SimCompatibility =
                                manifest.SimCompatibility;

                            var identityErrors = new List<string>();
                            if (kopCandidates.Length != 1)
                            {
                                identityErrors.Add(
                                    "版本目录必须且只能包含一个 .kop 文件");
                            }
                            if (!string.Equals(
                                manifest.Name,
                                packageName,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                identityErrors.Add(
                                    "目录包名 " + packageName +
                                    " 与元数据 " + manifest.Name + " 不一致");
                            }
                            if (!string.Equals(
                                manifest.Version,
                                versionText,
                                StringComparison.OrdinalIgnoreCase))
                            {
                                identityErrors.Add(
                                    "目录版本 " + versionText +
                                    " 与元数据 " + manifest.Version + " 不一致");
                            }
                            if (identityErrors.Count > 0)
                            {
                                item.Error = string.Join(
                                    "；",
                                    identityErrors);
                            }
                        }

                        foreach (var scope in profileScopes)
                        {
                            foreach (var profile in scope.Profiles)
                            {
                                if (!profile.Packages.Any(package =>
                                    string.Equals(
                                        package.Name,
                                        item.Name,
                                        StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(
                                        package.Version,
                                        item.Version,
                                        StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                item.ReferencedProfiles.Add(
                                    scope.Version + " / " + profile.Name);
                                if (string.Equals(
                                    scope.Version,
                                    paths.SimVersion,
                                    StringComparison.OrdinalIgnoreCase) &&
                                    string.Equals(
                                        profile.Name,
                                        scope.ActiveProfile,
                                        StringComparison.OrdinalIgnoreCase))
                                {
                                    item.IsLoadedByActiveProfile = true;
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        item.Error = ex.Message;
                    }

                    result.Add(item);
                }
            }

            return result
                .OrderBy(
                    item => item.Name,
                    StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(item => ParseVersionOrZero(item.Version))
                .ToList();
        }

        internal IList<string> GetBlockingProcesses()
        {
            var result = new List<string>();
            if (paths.IsSandbox)
            {
                return result;
            }

            foreach (var processName in BlockingProcessNames)
            {
                Process[] processes;
                try
                {
                    processes = Process.GetProcessesByName(processName);
                }
                catch
                {
                    continue;
                }

                foreach (var process in processes)
                {
                    using (process)
                    {
                        var hasExited = false;
                        var threadCount = -1;
                        try
                        {
                            hasExited = process.HasExited;
                        }
                        catch
                        {
                        }
                        try
                        {
                            threadCount = process.Threads.Count;
                        }
                        catch
                        {
                        }
                        if (!VisualComponentsProcessControl
                            .ShouldOfferProcessForTermination(
                                hasExited,
                                threadCount))
                        {
                            continue;
                        }

                        result.Add(process.ProcessName + " (PID " +
                            process.Id.ToString(CultureInfo.InvariantCulture) + ")");
                    }
                }
            }

            return result
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private IList<KopInstallCandidate> ReadRepositoryInstallCandidates(
            string packageName)
        {
            var result = new List<KopInstallCandidate>();
            if (!IsSafeRepositoryIdentitySegment(packageName) ||
                string.IsNullOrWhiteSpace(paths.RepositoryRoot) ||
                !Directory.Exists(paths.RepositoryRoot))
            {
                return result;
            }

            var repositoryRoot = Path.GetFullPath(paths.RepositoryRoot)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            var packageRoot = Path.GetFullPath(Path.Combine(
                paths.RepositoryRoot,
                packageName));
            if (!packageRoot.StartsWith(
                    repositoryRoot,
                    StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(packageRoot))
            {
                return result;
            }

            foreach (var versionRoot in Directory.GetDirectories(packageRoot))
            {
                var directoryVersion = Path.GetFileName(versionRoot);
                Version parsedVersion;
                if (!Version.TryParse(directoryVersion, out parsedVersion))
                {
                    continue;
                }
                try
                {
                    var kopFiles = Directory.GetFiles(
                            versionRoot,
                            "*.kop",
                            SearchOption.TopDirectoryOnly)
                        .OrderBy(
                            path => path,
                            StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (kopFiles.Length != 1)
                    {
                        continue;
                    }
                    var manifest = ReadKopManifest(kopFiles[0]);
                    if (!string.Equals(
                            manifest.Name,
                            packageName,
                            StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(
                            manifest.Version,
                            directoryVersion,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    result.Add(new KopInstallCandidate
                    {
                        Manifest = manifest,
                        Sha256 = ComputeSha256(kopFiles[0]),
                    });
                }
                catch
                {
                }
            }

            return result
                .OrderByDescending(item => ParseVersionOrZero(item.Version))
                .ThenBy(
                    item => item.KopPath,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        internal OperationResult SwitchProfile(string profileName, bool dryRun)
        {
            if (!IsSafeProfileName(profileName))
            {
                return OperationResult.Fail("配置名称不安全或为空。");
            }

            var profilePath = Path.Combine(paths.ProfilesRoot, profileName + ".profile");
            if (!File.Exists(profilePath))
            {
                return OperationResult.Fail("配置不存在：" + profileName);
            }

            try
            {
                var profileDocument = LoadXml(profilePath);
                ValidateProfileDocument(profileDocument, profileName);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("配置文件结构无效：" + ex.Message);
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未进行切换：" +
                    string.Join("、", blockers));
            }

            string current;
            try
            {
                current = ReadActiveProfile();
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex.Message);
            }

            if (string.Equals(current, profileName, StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Ok("当前已经是 " + profileName + "。", null);
            }

            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可以从 " + current + " 切换到 " + profileName + "。",
                    null);
            }

            string backupPath = null;
            try
            {
                var document = LoadXml(paths.AppConfigPath);
                var node = document.SelectSingleNode(
                    "//OptionPackageHandlingConfigurationSection/OptionProfile");
                if (node == null || node.Attributes == null)
                {
                    return OperationResult.Fail("用户配置中缺少 OptionProfile 节点。");
                }

                var attribute = node.Attributes["ProfileName"];
                if (attribute == null)
                {
                    return OperationResult.Fail("用户配置中缺少 ProfileName 属性。");
                }

                var backupDirectory = Path.Combine(
                    paths.BackupRoot,
                    "KopProfiles",
                    paths.SimVersion);
                Directory.CreateDirectory(backupDirectory);
                backupPath = Path.Combine(
                    backupDirectory,
                    "app.config." + DateTime.Now.ToString(
                        "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".bak");
                File.Copy(paths.AppConfigPath, backupPath, false);

                ValidateProfileDocument(LoadXml(profilePath), profileName);
                attribute.Value = profileName;
                AtomicSave(document, paths.AppConfigPath);

                var verified = ReadActiveProfile();
                if (!string.Equals(
                    verified, profileName, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(backupPath, paths.AppConfigPath, true);
                    return OperationResult.Fail(
                        "写入后验证失败，已恢复原配置。");
                }

                return OperationResult.Ok(
                    "iiQWorks.Sim " + paths.SimVersion +
                    " 已切换到 " + profileName + "，下次启动生效。",
                    backupPath);
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrWhiteSpace(backupPath) && File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(backupPath, paths.AppConfigPath, true);
                    }
                    catch
                    {
                    }
                }

                return OperationResult.Fail("切换失败：" + ex.Message);
            }
        }

        internal OperationResult CreateProfile(
            string profileName,
            string sourceProfileName,
            bool dryRun)
        {
            if (!IsSafeProfileName(profileName))
            {
                return OperationResult.Fail("配置名称不安全或为空。");
            }

            var profilePath = Path.Combine(
                paths.ProfilesRoot,
                profileName + ".profile");
            if (File.Exists(profilePath))
            {
                return OperationResult.Fail("配置已经存在：" + profileName);
            }

            XmlDocument document;
            if (string.IsNullOrWhiteSpace(sourceProfileName))
            {
                document = CreateEmptyProfileDocument(profileName);
            }
            else
            {
                if (!IsSafeProfileName(sourceProfileName))
                {
                    return OperationResult.Fail("源配置名称不安全或为空。");
                }

                var sourcePath = Path.Combine(
                    paths.ProfilesRoot,
                    sourceProfileName + ".profile");
                if (!File.Exists(sourcePath))
                {
                    return OperationResult.Fail(
                        "源配置不存在：" + sourceProfileName);
                }

                try
                {
                    document = LoadXml(sourcePath);
                    ValidateProfileDocument(document, sourceProfileName);
                    RetargetProfileDocument(document, newProfileName: profileName);
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(
                        "源配置文件结构无效：" + ex.Message);
                }
            }

            try
            {
                ValidateProfileDocument(document, profileName);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("新配置文件结构无效：" + ex.Message);
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未创建配置：" +
                    string.Join("、", blockers));
            }

            var sourceDescription = string.IsNullOrWhiteSpace(sourceProfileName)
                ? "空配置"
                : sourceProfileName + " 的副本";
            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可以创建 " + profileName +
                    "（" + sourceDescription + "）。",
                    null);
            }

            try
            {
                Directory.CreateDirectory(paths.ProfilesRoot);
                AtomicSave(document, profilePath);
                var verified = ReadProfiles().FirstOrDefault(item =>
                    string.Equals(
                        item.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase));
                if (verified == null || !string.IsNullOrWhiteSpace(verified.Error))
                {
                    if (File.Exists(profilePath))
                    {
                        File.Delete(profilePath);
                    }
                    return OperationResult.Fail(
                        "创建后验证失败，未保留新配置。" +
                        (verified == null ? string.Empty : " " + verified.Error));
                }

                return OperationResult.Ok(
                    "已创建配置 " + profileName +
                    "（" + sourceDescription + "）。",
                    null);
            }
            catch (Exception ex)
            {
                if (File.Exists(profilePath))
                {
                    try
                    {
                        File.Delete(profilePath);
                    }
                    catch
                    {
                    }
                }
                return OperationResult.Fail("创建配置失败：" + ex.Message);
            }
        }

        internal OperationResult RenameProfile(
            string profileName,
            string newProfileName,
            bool dryRun)
        {
            if (!IsSafeProfileName(profileName) ||
                !IsSafeProfileName(newProfileName))
            {
                return OperationResult.Fail("配置名称不安全或为空。");
            }
            if (string.Equals(
                profileName,
                newProfileName,
                StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Ok("配置名称没有变化。", null);
            }

            var profilePath = Path.Combine(
                paths.ProfilesRoot,
                profileName + ".profile");
            var newProfilePath = Path.Combine(
                paths.ProfilesRoot,
                newProfileName + ".profile");
            if (!File.Exists(profilePath))
            {
                return OperationResult.Fail("配置不存在：" + profileName);
            }
            if (File.Exists(newProfilePath))
            {
                return OperationResult.Fail("目标配置已经存在：" + newProfileName);
            }

            XmlDocument renamedDocument;
            try
            {
                renamedDocument = LoadXml(profilePath);
                ValidateProfileDocument(renamedDocument, profileName);
                RetargetProfileDocument(renamedDocument, newProfileName);
                ValidateProfileDocument(renamedDocument, newProfileName);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("配置文件结构无效：" + ex.Message);
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未重命名配置：" +
                    string.Join("、", blockers));
            }

            string activeProfile;
            try
            {
                activeProfile = ReadActiveProfile();
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex.Message);
            }
            var renamingActive = string.Equals(
                activeProfile,
                profileName,
                StringComparison.OrdinalIgnoreCase);
            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可以将 " + profileName +
                    " 重命名为 " + newProfileName +
                    (renamingActive ? "，并同步活动配置指针。" : "。"),
                    null);
            }

            var backupDirectory = Path.Combine(
                paths.BackupRoot,
                "KopProfiles",
                paths.SimVersion,
                "ProfileChanges");
            var stamp = DateTime.Now.ToString(
                "yyyyMMdd-HHmmss-fff",
                CultureInfo.InvariantCulture);
            string profileBackup = null;
            string configBackup = null;
            try
            {
                Directory.CreateDirectory(backupDirectory);
                profileBackup = Path.Combine(
                    backupDirectory,
                    profileName + "." + stamp + ".profile.bak");
                File.Copy(profilePath, profileBackup, false);

                if (renamingActive)
                {
                    configBackup = Path.Combine(
                        backupDirectory,
                        "app.config.pre-rename." + stamp + ".bak");
                    File.Copy(paths.AppConfigPath, configBackup, false);
                }

                AtomicSave(renamedDocument, newProfilePath);
                ValidateProfileDocument(LoadXml(newProfilePath), newProfileName);
                if (renamingActive)
                {
                    var document = LoadXml(paths.AppConfigPath);
                    var node = document.SelectSingleNode(
                        "//OptionPackageHandlingConfigurationSection/OptionProfile");
                    var attribute = node == null || node.Attributes == null
                        ? null
                        : node.Attributes["ProfileName"];
                    if (attribute == null)
                    {
                        throw new InvalidDataException(
                            "用户配置中缺少 ProfileName 属性。");
                    }
                    attribute.Value = newProfileName;
                    AtomicSave(document, paths.AppConfigPath);
                }

                File.Delete(profilePath);
                if (File.Exists(profilePath) ||
                    !File.Exists(newProfilePath) ||
                    (renamingActive && !string.Equals(
                        ReadActiveProfile(),
                        newProfileName,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    throw new IOException("重命名后验证失败。");
                }

                return OperationResult.Ok(
                    "已将配置 " + profileName +
                    " 重命名为 " + newProfileName +
                    (renamingActive ? "，活动配置指针已同步。" : "。"),
                    profileBackup);
            }
            catch (Exception ex)
            {
                try
                {
                    if (!File.Exists(profilePath) &&
                        !string.IsNullOrWhiteSpace(profileBackup) &&
                        File.Exists(profileBackup))
                    {
                        File.Copy(profileBackup, profilePath, true);
                    }
                    if (!File.Exists(profilePath))
                    {
                        throw new IOException("原配置文件无法恢复。");
                    }
                    ValidateProfileDocument(LoadXml(profilePath), profileName);

                    if (renamingActive)
                    {
                        if (!string.IsNullOrWhiteSpace(configBackup) &&
                            File.Exists(configBackup))
                        {
                            File.Copy(configBackup, paths.AppConfigPath, true);
                        }
                        if (!string.Equals(
                                ReadActiveProfile(),
                                profileName,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            throw new IOException("活动配置指针无法恢复。");
                        }
                    }
                    if (File.Exists(newProfilePath))
                    {
                        File.Delete(newProfilePath);
                    }
                }
                catch (Exception rollbackEx)
                {
                    return OperationResult.Fail(
                        "重命名配置失败，回滚未完成；已保留可用副本以避免活动指针悬空：" +
                        ex.Message + "；" + rollbackEx.Message);
                }
                return OperationResult.Fail(
                    "重命名配置失败，已尝试恢复：" + ex.Message);
            }
        }

        internal OperationResult DeleteProfile(string profileName, bool dryRun)
        {
            if (!IsSafeProfileName(profileName))
            {
                return OperationResult.Fail("配置名称不安全或为空。");
            }

            var profilePath = Path.Combine(
                paths.ProfilesRoot,
                profileName + ".profile");
            if (!File.Exists(profilePath))
            {
                return OperationResult.Fail("配置不存在：" + profileName);
            }

            string activeProfile;
            try
            {
                activeProfile = ReadActiveProfile();
                LoadXml(profilePath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex.Message);
            }
            if (string.Equals(
                activeProfile,
                profileName,
                StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail(
                    "不能删除当前活动配置，请先切换到其他配置。");
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未删除配置：" +
                    string.Join("、", blockers));
            }
            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可以删除配置 " + profileName +
                    "；删除前会创建备份。",
                    null);
            }

            var backupDirectory = Path.Combine(
                paths.BackupRoot,
                "KopProfiles",
                paths.SimVersion,
                "DeletedProfiles");
            string backupPath = null;
            try
            {
                Directory.CreateDirectory(backupDirectory);
                backupPath = Path.Combine(
                    backupDirectory,
                    profileName + "." + DateTime.Now.ToString(
                        "yyyyMMdd-HHmmss-fff",
                        CultureInfo.InvariantCulture) + ".profile.bak");
                File.Copy(profilePath, backupPath, false);
                File.Delete(profilePath);
                if (File.Exists(profilePath))
                {
                    throw new IOException("删除后验证失败。");
                }

                return OperationResult.Ok(
                    "已删除配置 " + profileName + "，备份已保留。",
                    backupPath);
            }
            catch (Exception ex)
            {
                if (!File.Exists(profilePath) &&
                    !string.IsNullOrWhiteSpace(backupPath) &&
                    File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(backupPath, profilePath, true);
                    }
                    catch
                    {
                    }
                }
                return OperationResult.Fail(
                    "删除配置失败，已尝试恢复：" + ex.Message);
            }
        }

        internal OperationResult RestoreLatestProfileBackup()
        {
            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未执行恢复：" +
                    string.Join("、", blockers));
            }

            var backupDirectory = Path.Combine(
                paths.BackupRoot,
                "KopProfiles",
                paths.SimVersion);
            if (!Directory.Exists(backupDirectory))
            {
                return OperationResult.Fail("还没有可恢复的 KOP 配置备份。");
            }

            var latest = Directory.GetFiles(
                    backupDirectory, "app.config.*.bak")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            if (string.IsNullOrWhiteSpace(latest))
            {
                return OperationResult.Fail("还没有可恢复的 KOP 配置备份。");
            }

            string safetyBackup = null;
            try
            {
                var backupDocument = LoadXml(latest);
                var backupNode = backupDocument.SelectSingleNode(
                    "//OptionPackageHandlingConfigurationSection/OptionProfile");
                if (backupNode == null || backupNode.Attributes == null ||
                    backupNode.Attributes["ProfileName"] == null)
                {
                    return OperationResult.Fail("最近的备份缺少 KOP 配置指针。");
                }

                var profileName = backupNode.Attributes["ProfileName"].Value.Trim();
                if (!IsSafeProfileName(profileName))
                {
                    return OperationResult.Fail(
                        "备份引用的配置名称不安全，未执行恢复。");
                }
                var profilePath = Path.Combine(
                    paths.ProfilesRoot, profileName + ".profile");
                if (!File.Exists(profilePath))
                {
                    return OperationResult.Fail(
                        "备份引用的配置已经不存在：" + profileName);
                }
                ValidateProfileDocument(LoadXml(profilePath), profileName);

                safetyBackup = Path.Combine(
                    backupDirectory,
                    "app.config.pre-restore." +
                    DateTime.Now.ToString(
                        "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                    ".bak");
                File.Copy(paths.AppConfigPath, safetyBackup, false);
                AtomicSave(backupDocument, paths.AppConfigPath);

                var restoredProfile = ReadActiveProfile();
                if (!string.Equals(
                        restoredProfile,
                        profileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("恢复后活动配置指针不一致。");
                }
                ValidateProfileDocument(LoadXml(profilePath), restoredProfile);

                return OperationResult.Ok(
                    "iiQWorks.Sim " + paths.SimVersion +
                    " 已恢复到 " + profileName + "，下次启动生效。",
                    safetyBackup);
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrWhiteSpace(safetyBackup) &&
                    File.Exists(safetyBackup))
                {
                    try
                    {
                        File.Copy(safetyBackup, paths.AppConfigPath, true);
                        return OperationResult.Fail(
                            "恢复失败，已回到恢复前配置：" + ex.Message);
                    }
                    catch (Exception rollbackEx)
                    {
                        return OperationResult.Fail(
                            "恢复失败，且活动配置指针回滚失败：" +
                            ex.Message + "；" + rollbackEx.Message);
                    }
                }
                return OperationResult.Fail("恢复失败：" + ex.Message);
            }
        }

        internal KopPackageManifest ReadKopManifest(string kopPath)
        {
            if (string.IsNullOrWhiteSpace(kopPath))
            {
                throw new ArgumentException("KOP 文件路径为空。", "kopPath");
            }

            var fullPath = Path.GetFullPath(kopPath);
            if (!File.Exists(fullPath) ||
                !string.Equals(
                    Path.GetExtension(fullPath),
                    ".kop",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new FileNotFoundException("请选择有效的 .kop 软件包。", fullPath);
            }

            using (var stream = File.Open(
                fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(
                stream, ZipArchiveMode.Read, false))
            {
                var metadata = archive.Entries.FirstOrDefault(entry =>
                    string.Equals(
                        entry.FullName.Replace('\\', '/').TrimStart('/'),
                        "MetaData.xml",
                        StringComparison.OrdinalIgnoreCase));
                if (metadata == null)
                {
                    throw new InvalidDataException(
                        "KOP 中缺少 MetaData.xml，无法确认软件包身份。");
                }

                var document = new XmlDocument();
                using (var metadataStream = metadata.Open())
                {
                    document.Load(metadataStream);
                }

                var name = LocalNameText(document, "Name");
                var displayName = LocalNameText(document, "DisplayName");
                var versionNode = document.SelectSingleNode(
                    "/*[local-name()='OptionData']/*[local-name()='Version']");
                var version = ReadVersionByLocalName(versionNode);
                if (string.IsNullOrWhiteSpace(name) ||
                    string.IsNullOrWhiteSpace(version))
                {
                    throw new InvalidDataException(
                        "KOP 元数据缺少 Name 或 Version。");
                }

                var manifest = new KopPackageManifest
                {
                    Name = name,
                    DisplayName = string.IsNullOrWhiteSpace(displayName)
                        ? name
                        : displayName,
                    Version = version,
                    FilePath = fullPath,
                    SupportedKrcVersion = LocalNameText(
                        document,
                        "SupportedKRCVersion"),
                };

                var dependencyNodes = document.SelectNodes(
                    "/*[local-name()='OptionData']/" +
                    "*[local-name()='Dependencies']/" +
                    "*[local-name()='Dependency']");
                if (dependencyNodes != null)
                {
                    foreach (XmlNode dependencyNode in dependencyNodes)
                    {
                        var dependencyType = ChildLocalNameText(
                            dependencyNode,
                            "DependencyType");
                        var identifier = ChildLocalNameText(
                            dependencyNode,
                            "Identifier");
                        var ignoreInSimText = ChildLocalNameText(
                            dependencyNode,
                            "IgnoreDependencyInSimOptionManagement");
                        bool ignoreInSim;
                        var ignoreInSimValue = bool.TryParse(
                                ignoreInSimText,
                                out ignoreInSim)
                            ? (bool?)ignoreInSim
                            : null;
                        var versionNodes = dependencyNode.SelectNodes(
                            "*[local-name()='Versions']/" +
                            "*[local-name()='DependencyVersion']");
                        if (versionNodes == null)
                        {
                            continue;
                        }

                        foreach (XmlNode dependencyVersion in versionNodes)
                        {
                            var supportedText = ChildLocalNameText(
                                dependencyVersion,
                                "IsSupported");
                            bool supported;
                            manifest.Dependencies.Add(
                                new KopDependencyVersionInfo
                                {
                                    DependencyType = dependencyType,
                                    Identifier = identifier,
                                    VersionRange = ChildLocalNameText(
                                        dependencyVersion,
                                        "Version"),
                                    IsSupported = bool.TryParse(
                                        supportedText,
                                        out supported)
                                        ? (bool?)supported
                                        : null,
                                    IgnoreDependencyInSimOptionManagement =
                                        ignoreInSimValue,
                                });
                        }
                    }
                }

                return manifest;
            }
        }

        internal OperationResult ImportKopToRepository(
            string kopPath,
            bool dryRun)
        {
            return ImportKopToRepository(
                kopPath,
                null,
                null,
                null,
                dryRun);
        }

        internal OperationResult ImportKopToRepository(
            string kopPath,
            string expectedName,
            string expectedVersion,
            string expectedSha256,
            bool dryRun)
        {
            KopPackageManifest manifest;
            try
            {
                manifest = ReadKopManifest(kopPath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("读取 KOP 失败：" + ex.Message);
            }

            Version parsedVersion;
            if (!IsSafeRepositoryIdentitySegment(manifest.Name) ||
                !Version.TryParse(manifest.Version, out parsedVersion))
            {
                return OperationResult.Fail(
                    "KOP 元数据中的名称或版本不适合作为中央仓库标识。");
            }

            string sourceHash;
            try
            {
                sourceHash = ComputeSha256(manifest.FilePath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("读取 KOP 哈希失败：" + ex.Message);
            }

            var expectedIdentityProvided =
                !string.IsNullOrWhiteSpace(expectedName) ||
                !string.IsNullOrWhiteSpace(expectedVersion) ||
                !string.IsNullOrWhiteSpace(expectedSha256);
            if (expectedIdentityProvided)
            {
                Version expectedParsedVersion;
                if (!IsSafeRepositoryIdentitySegment(expectedName) ||
                    !Version.TryParse(
                        expectedVersion,
                        out expectedParsedVersion) ||
                    !IsSafeSha256(expectedSha256))
                {
                    return OperationResult.Fail(
                        "下载校验身份不完整，未导入中央仓库。");
                }
                if (!string.Equals(
                        manifest.Name,
                        expectedName,
                        StringComparison.OrdinalIgnoreCase) ||
                    !CockpitVersionEquals(
                        manifest.Version,
                        expectedVersion) ||
                    !string.Equals(
                        sourceHash,
                        expectedSha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "下载文件的名称、版本或 SHA-256 已与校验结果不一致，" +
                        "未导入中央仓库。");
                }
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未导入中央仓库：" +
                    string.Join("、", blockers));
            }

            try
            {
                var repositoryKop = Path.Combine(
                    paths.RepositoryRoot,
                    manifest.Name,
                    manifest.Version,
                    manifest.Name + ".kop");
                var versionRoot = Path.GetDirectoryName(repositoryKop);
                var existingKops = Directory.Exists(versionRoot)
                    ? Directory.GetFiles(
                        versionRoot,
                        "*.kop",
                        SearchOption.TopDirectoryOnly)
                    : new string[0];
                if (existingKops.Length > 0)
                {
                    if (existingKops.Length != 1)
                    {
                        return OperationResult.Fail(
                            "中央仓库版本目录包含多个 KOP 文件，无法唯一确认内容；" +
                            "未执行导入。");
                    }

                    KopPackageManifest existingManifest;
                    try
                    {
                        existingManifest = ReadKopManifest(existingKops[0]);
                    }
                    catch
                    {
                        return OperationResult.Fail(
                            "中央仓库版本目录中的现有 KOP 无法校验；未执行导入。");
                    }
                    if (!string.Equals(
                            existingManifest.Name,
                            manifest.Name,
                            StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(
                            existingManifest.Version,
                            manifest.Version,
                            StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(
                            ComputeSha256(existingKops[0]),
                            sourceHash,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return OperationResult.Fail(
                            "中央仓库已存在同名同版本的软件包，但文件内容不同。" +
                            "为避免覆盖缓存，请提高 KOP 版本号后再导入。");
                    }

                    return OperationResult.Ok(
                        manifest + " 已存在于中央仓库，文件校验一致。",
                        null);
                }

                if (dryRun)
                {
                    return OperationResult.Ok(
                        "检查通过：可将 " + manifest + " 导入中央仓库；" +
                        "不会绑定任何配置。",
                        null);
                }

                var preflightManifest = ReadKopManifest(manifest.FilePath);
                if (!string.Equals(
                        preflightManifest.Name,
                        manifest.Name,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        preflightManifest.Version,
                        manifest.Version,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        ComputeSha256(manifest.FilePath),
                        sourceHash,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "KOP 文件在确认期间发生变化，未执行导入。");
                }

                bool cockpitServiceStarted;
                string cockpitServiceError;
                if (!EnsureCockpitBackgroundService(
                        out cockpitServiceStarted,
                        out cockpitServiceError))
                {
                    return OperationResult.Fail(
                        "Cockpit 后台服务未就绪：" + cockpitServiceError);
                }

                var itemId = Guid.NewGuid().ToString();
                var items = new object[]
                {
                    new Dictionary<string, object>
                    {
                        { "id", itemId },
                        { "itemType", "kop" },
                        { "name", manifest.Name },
                        { "version", manifest.Version },
                        { "targetFilePath", manifest.FilePath },
                        { "exception", new Dictionary<string, object>() },
                    },
                };
                string response;
                using (File.Open(
                    manifest.FilePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read))
                {
                    if (!string.Equals(
                            ComputeSha256(manifest.FilePath),
                            sourceHash,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return OperationResult.Fail(
                            "KOP 文件在提交前发生变化，未执行导入。");
                    }
                    response = PostCockpit(
                        "InstallIntoSoftwareRepo",
                        "cancellationId=" + Uri.EscapeDataString(itemId),
                        items);
                }
                ValidateCockpitResponse(response, "导入 Cockpit 软件仓库");

                if (!File.Exists(repositoryKop) ||
                    !string.Equals(
                        ComputeSha256(repositoryKop),
                        sourceHash,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "Cockpit 返回成功，但中央仓库文件或 SHA-256 校验失败；" +
                        "未绑定任何配置。");
                }

                var importedManifest = ReadKopManifest(repositoryKop);
                if (!string.Equals(
                        importedManifest.Name,
                        manifest.Name,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        importedManifest.Version,
                        manifest.Version,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "中央仓库回读的 KOP 标识与源文件不一致；" +
                        "未绑定任何配置。");
                }

                return OperationResult.Ok(
                    "已将 " + manifest + " 导入中央仓库；未绑定任何配置。",
                    null);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("导入中央仓库失败：" + ex.Message);
            }
        }

        internal KopInstallPlan PlanRepositoryPackageInstall(
            string packageName,
            string packageVersion,
            string profileName,
            string expectedSha256)
        {
            Version parsedVersion;
            if (!IsSafeRepositoryIdentitySegment(packageName) ||
                !Version.TryParse(packageVersion, out parsedVersion))
            {
                return KopInstallPlan.Fail(
                    packageName,
                    packageVersion,
                    "中央仓库软件包名称或版本无效。");
            }

            var gate = ValidatePackageMutation(profileName);
            if (gate != null)
            {
                return KopInstallPlan.Fail(
                    packageName,
                    packageVersion,
                    gate.Message);
            }

            try
            {
                var profile = ReadProfiles().FirstOrDefault(item =>
                    string.Equals(
                        item.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase));
                if (profile == null || !string.IsNullOrWhiteSpace(profile.Error))
                {
                    return KopInstallPlan.Fail(
                        packageName,
                        packageVersion,
                        profile == null
                            ? "配置不存在：" + profileName
                            : "目标配置文件异常：" + profile.Error);
                }
                if (!string.Equals(
                        ReadActiveProfile(),
                        profileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return KopInstallPlan.Fail(
                        packageName,
                        packageVersion,
                        "只能向当前配置安装软件包；请先将 " +
                        profileName + " 设为当前配置。");
                }

                var candidateCache = new Dictionary<
                    string,
                    IList<KopInstallCandidate>>(
                        StringComparer.OrdinalIgnoreCase);
                Func<string, IEnumerable<KopInstallCandidate>> provider = name =>
                {
                    IList<KopInstallCandidate> candidates;
                    if (!candidateCache.TryGetValue(name, out candidates))
                    {
                        candidates = ReadRepositoryInstallCandidates(name);
                        candidateCache[name] = candidates;
                    }
                    return candidates;
                };
                var requested = provider(packageName)
                    .Where(item => string.Equals(
                        item.Version,
                        packageVersion,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (requested.Count != 1)
                {
                    return KopInstallPlan.Fail(
                        packageName,
                        packageVersion,
                        requested.Count == 0
                            ? "本地仓库找不到可校验的精确版本。"
                            : "本地仓库存在多个相同的精确版本。");
                }
                if (!string.IsNullOrWhiteSpace(expectedSha256) &&
                    (!IsSafeSha256(expectedSha256) ||
                     !string.Equals(
                         requested[0].Sha256,
                         expectedSha256,
                         StringComparison.OrdinalIgnoreCase)))
                {
                    return KopInstallPlan.Fail(
                        packageName,
                        packageVersion,
                        "本地仓库软件包已与选择时的 SHA-256 不一致；" +
                        "请刷新本地资源后重试。");
                }
                return KopInstallPlanner.Build(
                    requested[0],
                    profile.Packages,
                    provider);
            }
            catch (Exception ex)
            {
                return KopInstallPlan.Fail(
                    packageName,
                    packageVersion,
                    "依赖计划读取失败：" + ex.Message);
            }
        }

        internal OperationResult BindRepositoryPackageToProfile(
            string packageName,
            string packageVersion,
            string profileName,
            bool dryRun)
        {
            return BindRepositoryPackageToProfile(
                packageName,
                packageVersion,
                profileName,
                null,
                dryRun);
        }

        internal OperationResult BindRepositoryPackageToProfile(
            string packageName,
            string packageVersion,
            string profileName,
            string expectedSha256,
            bool dryRun)
        {
            return BindRepositoryPackageToProfile(
                packageName,
                packageVersion,
                profileName,
                expectedSha256,
                dryRun,
                null);
        }

        internal OperationResult BindRepositoryPackageToProfile(
            string packageName,
            string packageVersion,
            string profileName,
            string expectedSha256,
            bool dryRun,
            IProgress<PackageInstallProgress> progress)
        {
            var progressReporter = new PackageInstallProgressReporter(progress);
            progressReporter.Report(
                PackageInstallProgressStage.ResolvingDependencies,
                5,
                false,
                "正在读取软件包和前置依赖……");
            Version parsedVersion;
            if (!IsSafeRepositoryIdentitySegment(packageName) ||
                !Version.TryParse(packageVersion, out parsedVersion))
            {
                return OperationResult.Fail(
                    "中央仓库软件包名称或版本无效。");
            }

            var gate = ValidatePackageMutation(profileName);
            if (gate != null)
            {
                return gate;
            }

            try
            {
                var profiles = ReadProfiles();
                var profile = profiles.FirstOrDefault(item => string.Equals(
                    item.Name,
                    profileName,
                    StringComparison.OrdinalIgnoreCase));
                if (profile == null)
                {
                    return OperationResult.Fail(
                        "配置不存在：" + profileName);
                }
                if (!string.IsNullOrWhiteSpace(profile.Error))
                {
                    return OperationResult.Fail(
                        "目标配置文件异常，未绑定软件包：" + profile.Error);
                }

                var activeProfile = ReadActiveProfile();
                if (!string.Equals(
                        activeProfile,
                        profileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "只能向当前配置绑定软件包；请先将 " +
                        profileName + " 设为当前配置。");
                }

                var usable = ReadRepositoryInstallCandidates(packageName)
                    .Where(item => string.Equals(
                        item.Version,
                        packageVersion,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (usable.Count == 0)
                {
                    return OperationResult.Fail(
                        "中央仓库中找不到可校验的精确软件包版本：" +
                        packageName + " " + packageVersion + "。");
                }
                if (usable.Count != 1)
                {
                    return OperationResult.Fail(
                        "中央仓库中存在多个相同名称和版本的软件包，" +
                        "为避免绑定错误，操作已拒绝。");
                }

                var selectedCandidate = usable[0];
                var repositoryPackage = new RepositoryPackageInfo
                {
                    Name = selectedCandidate.Name,
                    Version = selectedCandidate.Version,
                    KopPath = selectedCandidate.KopPath,
                    VersionRoot = Path.GetDirectoryName(
                        selectedCandidate.KopPath),
                    Sha256 = selectedCandidate.Sha256,
                };
                var expectedVersionRoot = Path.GetFullPath(Path.Combine(
                    paths.RepositoryRoot,
                    packageName,
                    packageVersion));
                var actualVersionRoot = Path.GetFullPath(
                    repositoryPackage.VersionRoot);
                if (!string.Equals(
                        expectedVersionRoot,
                        actualVersionRoot,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "中央仓库软件包目录与请求的精确名称和版本不匹配。");
                }

                var manifest = ReadKopManifest(repositoryPackage.KopPath);
                if (!string.Equals(
                        manifest.Name,
                        packageName,
                        StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        manifest.Version,
                        packageVersion,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "中央仓库 KOP 元数据与请求的名称或版本不匹配。");
                }

                var repositoryHash = ComputeSha256(repositoryPackage.KopPath);
                if (!string.IsNullOrWhiteSpace(expectedSha256) &&
                    (!IsSafeSha256(expectedSha256) ||
                     !string.Equals(
                        repositoryHash,
                        expectedSha256,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    return OperationResult.Fail(
                        "中央仓库软件包已与拖入时校验的 SHA-256 不一致，" +
                        "未执行绑定；请刷新仓库后重试。");
                }
                if (!string.IsNullOrWhiteSpace(repositoryPackage.Sha256) &&
                    !string.Equals(
                        repositoryHash,
                        repositoryPackage.Sha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "中央仓库软件包在读取期间发生变化，未执行绑定。");
                }

                var candidateCache = new Dictionary<
                    string,
                    IList<KopInstallCandidate>>(
                        StringComparer.OrdinalIgnoreCase);
                candidateCache[packageName] =
                    new List<KopInstallCandidate> { selectedCandidate };
                Func<string, IEnumerable<KopInstallCandidate>>
                    candidateProvider = dependencyName =>
                    {
                        IList<KopInstallCandidate> candidates;
                        if (!candidateCache.TryGetValue(
                                dependencyName,
                                out candidates))
                        {
                            candidates = ReadRepositoryInstallCandidates(
                                dependencyName);
                            candidateCache[dependencyName] = candidates;
                        }
                        return candidates;
                    };
                var installPlan = KopInstallPlanner.Build(
                    selectedCandidate,
                    profile.Packages,
                    candidateProvider);
                if (!installPlan.Success)
                {
                    return OperationResult.Fail(
                        "前置依赖检查失败：" + installPlan.Error);
                }
                progressReporter.Report(
                    PackageInstallProgressStage.ResolvingDependencies,
                    15,
                    false,
                    installPlan.Items.Count <= 1
                        ? "依赖检查完成，无需额外前置软件包。"
                        : "依赖检查完成，将按顺序安装 " +
                          installPlan.Items.Count + " 个软件包。");

                var differentVersion = profile.Packages.FirstOrDefault(package =>
                    string.Equals(
                        package.Name,
                        manifest.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(
                        package.Version,
                        manifest.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (differentVersion != null)
                {
                    return OperationResult.Fail(
                        "配置 " + profileName + " 已包含 " +
                        differentVersion + "。不会隐式替换版本；" +
                        "请先从当前配置移除旧版本，再绑定 " + manifest + "。");
                }

                var exactBinding = profile.Packages.FirstOrDefault(package =>
                    string.Equals(
                        package.Name,
                        manifest.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        package.Version,
                        manifest.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (exactBinding != null && installPlan.Items.Count == 0)
                {
                    return OperationResult.Ok(
                        manifest + " 已经在配置 " + profileName + " 中。",
                        null);
                }

                if (dryRun)
                {
                    return OperationResult.Ok(
                        "检查通过：可将中央仓库中的 " + manifest +
                        " 绑定到配置 " + profileName + "。" +
                        (installPlan.DependenciesToInstall.Any()
                            ? " 将先安装前置软件包；顺序：" +
                              installPlan.InstallOrderText + "。"
                            : " 无需新增前置软件包。"),
                        null);
                }

                activeProfile = ReadActiveProfile();
                if (!string.Equals(
                        activeProfile,
                        profileName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Fail(
                        "确认期间当前配置已变化，未执行绑定。请刷新后重试。");
                }
                foreach (var planItem in installPlan.Items)
                {
                    if (!File.Exists(planItem.KopPath))
                    {
                        return OperationResult.Fail(
                            "软件包在确认期间已不存在，未执行安装：" +
                            planItem.Name + " " + planItem.Version + "。");
                    }
                }

                progressReporter.Report(
                    PackageInstallProgressStage.StartingCockpitService,
                    20,
                    true,
                    "正在确认 Cockpit 后台服务……",
                    0,
                    installPlan.Items.Count);
                bool cockpitServiceStarted;
                string cockpitServiceError;
                if (!EnsureCockpitBackgroundService(
                        out cockpitServiceStarted,
                        out cockpitServiceError))
                {
                    return OperationResult.Fail(
                        "Cockpit 后台服务未就绪：" + cockpitServiceError);
                }
                progressReporter.Report(
                    PackageInstallProgressStage.StartingCockpitService,
                    28,
                    false,
                    cockpitServiceStarted
                        ? "Cockpit 后台服务已静默启动。"
                        : "Cockpit 后台服务已就绪。",
                    0,
                    installPlan.Items.Count);

                var operationId = Guid.NewGuid().ToString();
                var items = installPlan.Items
                    .Select(planItem => (object)new Dictionary<string, object>
                    {
                        { "id", Guid.NewGuid().ToString() },
                        { "itemType", "kop" },
                        { "name", planItem.Name },
                        { "version", planItem.Version },
                        { "targetFilePath", planItem.KopPath },
                        { "exception", new Dictionary<string, object>() },
                    })
                    .ToArray();
                string response;
                var packageLocks = new List<FileStream>();
                try
                {
                    foreach (var planItem in installPlan.Items)
                    {
                        packageLocks.Add(File.Open(
                            planItem.KopPath,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.Read));
                        if (!string.Equals(
                                ComputeSha256(planItem.KopPath),
                                planItem.Sha256,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return OperationResult.Fail(
                                "软件包在提交前发生变化，未执行安装：" +
                                planItem.Name + " " + planItem.Version + "。");
                        }
                    }
                    progressReporter.Report(
                        PackageInstallProgressStage.InstallingPackages,
                        35,
                        true,
                        installPlan.Items.Count == 1
                            ? "Cockpit 正在安装 " +
                              installPlan.Items[0].Name + " " +
                              installPlan.Items[0].Version + "……"
                            : "Cockpit 正在按前置顺序批量安装 " +
                              installPlan.Items.Count + " 个软件包……",
                        0,
                        installPlan.Items.Count);
                    response = PostCockpit(
                        "InstallIntoSim",
                        "cancellationId=" + Uri.EscapeDataString(operationId),
                        new Dictionary<string, object>
                        {
                            { "items", items },
                            { "simProfile", profileName },
                            { "simVersion", paths.SimVersion },
                        });
                }
                finally
                {
                    foreach (var packageLock in packageLocks)
                    {
                        packageLock.Dispose();
                    }
                }
                ValidateCockpitResponse(
                    response,
                    "绑定中央仓库软件包到 iiQWorks.Sim 配置");
                progressReporter.Report(
                    PackageInstallProgressStage.VerifyingProfile,
                    75,
                    false,
                    "Cockpit 已返回，正在逐项回读配置……",
                    0,
                    installPlan.Items.Count);

                var changedItem = installPlan.Items.FirstOrDefault(planItem =>
                    !File.Exists(planItem.KopPath) ||
                    !string.Equals(
                        ComputeSha256(planItem.KopPath),
                        planItem.Sha256,
                        StringComparison.OrdinalIgnoreCase));
                if (changedItem != null)
                {
                    return OperationResult.Fail(
                        "Cockpit 返回成功，但软件包在安装期间发生变化：" +
                        changedItem.Name + " " + changedItem.Version +
                        "；配置结果不可确认。");
                }

                var verified = ReadProfiles().FirstOrDefault(item =>
                    string.Equals(
                        item.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase));
                if (verified == null ||
                    !string.IsNullOrWhiteSpace(verified.Error))
                {
                    return OperationResult.Fail(
                        "Cockpit 已接受安装，但配置回读失败；" +
                        "请刷新后检查，工具不会隐式重试。");
                }
                for (var itemIndex = 0;
                     itemIndex < installPlan.Items.Count;
                     itemIndex++)
                {
                    var planItem = installPlan.Items[itemIndex];
                    if (!verified.Packages.Any(package =>
                            string.Equals(
                                package.Name,
                                planItem.Name,
                                StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(
                                package.Version,
                                planItem.Version,
                                StringComparison.OrdinalIgnoreCase)))
                    {
                        return OperationResult.Fail(
                            "Cockpit 已接受安装，但配置回读缺少 " +
                            planItem.Name + " " + planItem.Version +
                            "；请刷新后检查，工具不会隐式重试或替换版本。");
                    }
                    progressReporter.Report(
                        PackageInstallProgressStage.VerifyingProfile,
                        75 + (20 * (itemIndex + 1) /
                            Math.Max(1, installPlan.Items.Count)),
                        false,
                        "已验证 " + (itemIndex + 1) + "/" +
                            installPlan.Items.Count + "：" +
                            planItem.Name + " " + planItem.Version,
                        itemIndex + 1,
                        installPlan.Items.Count);
                }

                progressReporter.Report(
                    PackageInstallProgressStage.Completed,
                    100,
                    false,
                    "安装完成，配置回读校验通过。",
                    installPlan.Items.Count,
                    installPlan.Items.Count);
                return OperationResult.Ok(
                    "已将中央仓库中的 " + manifest + " 绑定到 " +
                    profileName + "（iiQWorks.Sim " + paths.SimVersion +
                    "）。" +
                    (installPlan.DependenciesToInstall.Any()
                        ? " 已按顺序补齐 " +
                          installPlan.DependenciesToInstall.Count() +
                          " 个前置软件包。"
                        : string.Empty) +
                    " 下次启动生效。",
                    null);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("绑定中央仓库软件包失败：" + ex.Message);
            }
        }

        internal OperationResult InstallKop(
            string kopPath,
            string profileName,
            bool dryRun)
        {
            return InstallKop(kopPath, profileName, dryRun, null);
        }

        internal OperationResult InstallKop(
            string kopPath,
            string profileName,
            bool dryRun,
            IProgress<PackageInstallProgress> progress)
        {
            var progressReporter = new PackageInstallProgressReporter(progress);
            progressReporter.Report(
                PackageInstallProgressStage.ResolvingDependencies,
                5,
                false,
                "正在读取软件包和前置依赖……");
            KopPackageManifest manifest;
            try
            {
                manifest = ReadKopManifest(kopPath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("读取 KOP 失败：" + ex.Message);
            }

            var gate = ValidatePackageMutation(profileName);
            if (gate != null)
            {
                return gate;
            }

            var profile = ReadProfiles().First(item => string.Equals(
                item.Name, profileName, StringComparison.OrdinalIgnoreCase));
            if (!string.Equals(
                    ReadActiveProfile(),
                    profileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail(
                    "只能向当前配置安装软件包；请先将 " +
                    profileName + " 设为当前配置。");
            }

            string sourceHash;
            try
            {
                sourceHash = ComputeSha256(manifest.FilePath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(
                    "读取 KOP 哈希失败：" + ex.Message);
            }
            var candidateCache = new Dictionary<
                string,
                IList<KopInstallCandidate>>(
                    StringComparer.OrdinalIgnoreCase);
            Func<string, IEnumerable<KopInstallCandidate>> provider = name =>
            {
                IList<KopInstallCandidate> candidates;
                if (!candidateCache.TryGetValue(name, out candidates))
                {
                    candidates = ReadRepositoryInstallCandidates(name);
                    candidateCache[name] = candidates;
                }
                return candidates;
            };
            var requestedCandidate = new KopInstallCandidate
            {
                Manifest = manifest,
                Sha256 = sourceHash,
            };
            var installPlan = KopInstallPlanner.Build(
                requestedCandidate,
                profile.Packages,
                provider);
            if (!installPlan.Success)
            {
                return OperationResult.Fail(
                    "前置依赖检查失败：" + installPlan.Error);
            }
            progressReporter.Report(
                PackageInstallProgressStage.ResolvingDependencies,
                15,
                false,
                installPlan.Items.Count <= 1
                    ? "依赖检查完成，无需额外前置软件包。"
                    : "依赖检查完成，将按顺序安装 " +
                      installPlan.Items.Count + " 个软件包。");
            if (profile.Packages.Any(package =>
                string.Equals(
                    package.Name,
                    manifest.Name,
                    StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                    package.Version,
                    manifest.Version,
                    StringComparison.OrdinalIgnoreCase)) &&
                installPlan.Items.Count == 0)
            {
                return OperationResult.Ok(
                    manifest + " 已经在配置 " + profileName + " 中。",
                    null);
            }

            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可将 " + manifest + " 安装到 " +
                    profileName + "。" +
                    (installPlan.DependenciesToInstall.Any()
                        ? " 将先安装前置软件包；顺序：" +
                          installPlan.InstallOrderText + "。"
                        : " 无需新增前置软件包。"),
                    null);
            }

            progressReporter.Report(
                PackageInstallProgressStage.StartingCockpitService,
                20,
                true,
                "正在确认 Cockpit 后台服务……",
                0,
                installPlan.Items.Count);
            bool cockpitServiceStarted;
            string cockpitServiceError;
            if (!EnsureCockpitBackgroundService(
                    out cockpitServiceStarted,
                    out cockpitServiceError))
            {
                return OperationResult.Fail(
                    "Cockpit 后台服务未就绪：" + cockpitServiceError);
            }
            progressReporter.Report(
                PackageInstallProgressStage.StartingCockpitService,
                28,
                false,
                cockpitServiceStarted
                    ? "Cockpit 后台服务已静默启动。"
                    : "Cockpit 后台服务已就绪。",
                0,
                installPlan.Items.Count);

            try
            {
                var repositoryKop = Path.Combine(
                    paths.RepositoryRoot,
                    manifest.Name,
                    manifest.Version,
                    manifest.Name + ".kop");
                var rootItem = new Dictionary<string, object>
                {
                    { "id", Guid.NewGuid().ToString() },
                    { "itemType", "kop" },
                    { "name", manifest.Name },
                    { "version", manifest.Version },
                    { "targetFilePath", manifest.FilePath },
                    { "exception", new Dictionary<string, object>() },
                };
                var rootItems = new object[] { rootItem };

                if (!File.Exists(repositoryKop))
                {
                    var repoResponse = PostCockpit(
                        "InstallIntoSoftwareRepo",
                        "cancellationId=" + Uri.EscapeDataString(
                            (string)rootItem["id"]),
                        rootItems);
                    ValidateCockpitResponse(
                        repoResponse, "导入 Cockpit 软件仓库");
                }
                else if (!FilesHaveSameSha256(
                    repositoryKop, manifest.FilePath))
                {
                    return OperationResult.Fail(
                        "中央仓库已存在同名同版本的软件包，但文件内容不同。" +
                        "为避免覆盖缓存，请提高 KOP 版本号后再安装。");
                }

                var operationId = Guid.NewGuid().ToString();
                var simItems = installPlan.Items
                    .Select(planItem => (object)new Dictionary<string, object>
                    {
                        { "id", Guid.NewGuid().ToString() },
                        { "itemType", "kop" },
                        { "name", planItem.Name },
                        { "version", planItem.Version },
                        { "targetFilePath", planItem.KopPath },
                        { "exception", new Dictionary<string, object>() },
                    })
                    .ToArray();
                progressReporter.Report(
                    PackageInstallProgressStage.InstallingPackages,
                    35,
                    true,
                    installPlan.Items.Count == 1
                        ? "Cockpit 正在安装 " +
                          installPlan.Items[0].Name + " " +
                          installPlan.Items[0].Version + "……"
                        : "Cockpit 正在按前置顺序批量安装 " +
                          installPlan.Items.Count + " 个软件包……",
                    0,
                    installPlan.Items.Count);
                var simResponse = PostCockpit(
                    "InstallIntoSim",
                    "cancellationId=" + Uri.EscapeDataString(operationId),
                    new Dictionary<string, object>
                    {
                        { "items", simItems },
                        { "simProfile", profileName },
                        { "simVersion", paths.SimVersion },
                    });
                ValidateCockpitResponse(simResponse, "安装到 iiQWorks.Sim 配置");

                if (!File.Exists(repositoryKop) ||
                    !FilesHaveSameSha256(repositoryKop, manifest.FilePath))
                {
                    return OperationResult.Fail(
                        "Cockpit 返回成功，但中央仓库文件校验失败，" +
                        "配置结果不可信。");
                }

                var verified = ReadProfiles().FirstOrDefault(itemProfile =>
                    string.Equals(
                        itemProfile.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase));
                if (verified == null ||
                    !string.IsNullOrWhiteSpace(verified.Error))
                {
                    return OperationResult.Fail(
                        "Cockpit 已接受安装，但配置回读失败。请刷新后检查。");
                }
                for (var itemIndex = 0;
                     itemIndex < installPlan.Items.Count;
                     itemIndex++)
                {
                    var planItem = installPlan.Items[itemIndex];
                    if (!verified.Packages.Any(package =>
                            string.Equals(
                                package.Name,
                                planItem.Name,
                                StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(
                                package.Version,
                                planItem.Version,
                                StringComparison.OrdinalIgnoreCase)))
                    {
                        return OperationResult.Fail(
                            "Cockpit 已接受安装，但配置回读缺少 " +
                            planItem.Name + " " + planItem.Version + "。" +
                            "请刷新后检查，工具不会隐式重试。");
                    }
                    progressReporter.Report(
                        PackageInstallProgressStage.VerifyingProfile,
                        75 + (20 * (itemIndex + 1) /
                            Math.Max(1, installPlan.Items.Count)),
                        false,
                        "已验证 " + (itemIndex + 1) + "/" +
                            installPlan.Items.Count + "：" +
                            planItem.Name + " " + planItem.Version,
                        itemIndex + 1,
                        installPlan.Items.Count);
                }

                progressReporter.Report(
                    PackageInstallProgressStage.Completed,
                    100,
                    false,
                    "安装完成，配置回读校验通过。",
                    installPlan.Items.Count,
                    installPlan.Items.Count);
                return OperationResult.Ok(
                    "已安装 " + manifest + " 到 " + profileName +
                    "（iiQWorks.Sim " + paths.SimVersion +
                    "）。" +
                    (installPlan.DependenciesToInstall.Any()
                        ? " 已按顺序补齐 " +
                          installPlan.DependenciesToInstall.Count() +
                          " 个前置软件包。"
                        : string.Empty) +
                    " 下次启动生效。",
                    null);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("安装失败：" + ex.Message);
            }
        }

        internal OperationResult RemovePackageFromActiveProfile(
            string profileName,
            OptionPackageInfo package,
            bool dryRun)
        {
            if (package == null)
            {
                return OperationResult.Fail("请选择要移除的软件包。");
            }

            var gate = ValidatePackageMutation(profileName);
            if (gate != null)
            {
                return gate;
            }

            string activeProfile;
            try
            {
                activeProfile = ReadActiveProfile();
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex.Message);
            }

            if (!string.Equals(
                activeProfile, profileName, StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail(
                    "为避免误改项目，只能从当前配置中移除软件包。" +
                    "请先切换到 " + profileName + "，再执行移除。");
            }

            var profilePath = Path.Combine(
                paths.ProfilesRoot, profileName + ".profile");
            XmlDocument document;
            XmlNode target = null;
            try
            {
                document = LoadXml(profilePath);
                ValidateProfileDocument(document, profileName);
                var nodes = document.SelectNodes("//OptionPackageConfiguration");
                if (nodes != null)
                {
                    foreach (XmlNode node in nodes)
                    {
                        if (string.Equals(
                            ChildText(node, "Name"),
                            package.Name,
                            StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(
                                ReadVersion(node.SelectSingleNode("Version")),
                                package.Version,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            target = node;
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("读取配置失败：" + ex.Message);
            }

            if (target == null)
            {
                return OperationResult.Fail(
                    "配置中找不到 " + package + "，未做修改。");
            }

            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可从 " + profileName + " 移除 " +
                    package + "；中央仓库文件会保留。",
                    null);
            }

            string confirmedActiveProfile;
            try
            {
                confirmedActiveProfile = ReadActiveProfile();
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(ex.Message);
            }
            if (!string.Equals(
                confirmedActiveProfile,
                profileName,
                StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail(
                    "确认期间当前配置已变化，未执行移除；请刷新后重试。");
            }

            var backupDirectory = Path.Combine(
                paths.BackupRoot,
                "KopPackages",
                paths.SimVersion);
            Directory.CreateDirectory(backupDirectory);
            var backupPath = Path.Combine(
                backupDirectory,
                profileName + "." +
                DateTime.Now.ToString(
                    "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                ".profile.bak");
            try
            {
                File.Copy(profilePath, backupPath, false);
                target.ParentNode.RemoveChild(target);
                AtomicSave(document, profilePath);

                var verified = ReadProfiles().FirstOrDefault(item =>
                    string.Equals(
                        item.Name,
                        profileName,
                        StringComparison.OrdinalIgnoreCase));
                if (verified == null ||
                    !string.IsNullOrWhiteSpace(verified.Error) ||
                    verified.Packages.Any(item =>
                    string.Equals(
                        item.Name,
                        package.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        item.Version,
                        package.Version,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    File.Copy(backupPath, profilePath, true);
                    return OperationResult.Fail(
                        "移除后回读验证失败，已恢复原配置。");
                }

                return OperationResult.Ok(
                    "已从当前配置移除 " + package +
                    "。中央仓库仍保留，可随时重新安装。",
                    backupPath);
            }
            catch (Exception ex)
            {
                try
                {
                    if (File.Exists(backupPath))
                    {
                        File.Copy(backupPath, profilePath, true);
                    }
                }
                catch
                {
                }

                return OperationResult.Fail("移除失败：" + ex.Message);
            }
        }

        private OperationResult ValidatePackageMutation(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName) ||
                !Regex.IsMatch(profileName, "^[A-Za-z0-9_.-]+$"))
            {
                return OperationResult.Fail("KOP 配置名称不安全或为空。");
            }

            if (!File.Exists(Path.Combine(
                paths.ProfilesRoot, profileName + ".profile")))
            {
                return OperationResult.Fail("配置不存在：" + profileName);
            }

            try
            {
                var profilePath = Path.Combine(
                    paths.ProfilesRoot, profileName + ".profile");
                ValidateProfileDocument(LoadXml(profilePath), profileName);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail(
                    "配置文件结构无效，未修改软件包：" + ex.Message);
            }

            var blockers = GetBlockingProcesses();
            return blockers.Count == 0
                ? null
                : OperationResult.Fail(
                    "检测到仿真相关进程，未修改软件包：" +
                    string.Join("、", blockers));
        }

        private string PostCockpit(
            string operation,
            string query,
            object payload)
        {
            bool cockpitServiceStarted;
            string cockpitServiceError;
            if (!EnsureCockpitBackgroundService(
                    out cockpitServiceStarted,
                    out cockpitServiceError))
            {
                throw new InvalidOperationException(
                    "Cockpit 后台服务未就绪：" + cockpitServiceError);
            }

            var url = paths.ResolveCockpitRestBase() + "/" + operation;
            if (!string.IsNullOrWhiteSpace(query))
            {
                url += "?" + query;
            }

            var serializer = new JavaScriptSerializer();
            var body = Encoding.UTF8.GetBytes(serializer.Serialize(payload));
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = "application/json";
            request.Accept = "application/json";
            request.Timeout = 120000;
            request.ReadWriteTimeout = 120000;
            request.ContentLength = body.Length;
            request.Proxy = null;
            using (var requestStream = request.GetRequestStream())
            {
                requestStream.Write(body, 0, body.Length);
            }

            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                var response = ex.Response as HttpWebResponse;
                if (response == null)
                {
                    throw new InvalidOperationException(
                        "无法连接 Cockpit 服务（" + url + "）。", ex);
                }

                using (response)
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    throw new InvalidOperationException(
                        "Cockpit HTTP " + (int)response.StatusCode + "：" +
                        reader.ReadToEnd(), ex);
                }
            }
        }

        private static void ValidateCockpitResponse(
            string response,
            string operation)
        {
            if (string.IsNullOrWhiteSpace(response))
            {
                throw new InvalidDataException(operation + " 返回空结果。");
            }

            var normalized = Regex.Replace(response, "\\s+", string.Empty);
            if (normalized.IndexOf(
                    "\"success\":false",
                    StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(
                    normalized, "false", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    operation + " 返回失败：" + response);
            }
        }

        internal bool? ReadCredentialLicensingMode()
        {
            if (!File.Exists(paths.EngineConfigPath))
            {
                return null;
            }

            var document = LoadXml(paths.EngineConfigPath);
            var setting = document.SelectSingleNode(
                "//appSettings/add[@key='CredentialBasedLicensingEnabled']");
            if (setting == null || setting.Attributes == null)
            {
                return null;
            }

            var value = setting.Attributes["value"];
            bool parsed;
            return value != null && bool.TryParse(value.Value, out parsed)
                ? (bool?)parsed
                : null;
        }

        internal OperationResult SetProductKeyMode()
        {
            return SetCredentialLicensingMode(false);
        }

        internal OperationResult SetCredentialLicensingMode(bool enabled)
        {
            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未修改许可证模式：" +
                    string.Join("、", blockers));
            }

            if (!File.Exists(paths.EngineConfigPath))
            {
                return OperationResult.Fail(
                    "找不到许可证配置：" + paths.EngineConfigPath);
            }

            string backupPath = null;
            try
            {
                var document = LoadXml(paths.EngineConfigPath);
                var setting = document.SelectSingleNode(
                    "//appSettings/add[@key='CredentialBasedLicensingEnabled']");
                if (setting == null || setting.Attributes == null)
                {
                    return OperationResult.Fail(
                        "配置中缺少 CredentialBasedLicensingEnabled。");
                }

                var value = setting.Attributes["value"];
                if (value == null)
                {
                    return OperationResult.Fail("许可证模式配置缺少 value 属性。");
                }

                var desired = enabled ? "true" : "false";
                if (string.Equals(
                    value.Value,
                    desired,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return OperationResult.Ok(
                        enabled
                            ? "当前已经是账号凭据模式。"
                            : "当前已经是产品密钥模式。",
                        null);
                }

                var backupDirectory = Path.Combine(paths.BackupRoot, "Licensing");
                Directory.CreateDirectory(backupDirectory);
                backupPath = Path.Combine(
                    backupDirectory,
                    "VisualComponents.Engine.exe.config." +
                    DateTime.Now.ToString(
                        "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                    ".bak");
                File.Copy(paths.EngineConfigPath, backupPath, false);

                value.Value = desired;
                AtomicSave(document, paths.EngineConfigPath);
                var verified = ReadCredentialLicensingMode();
                if (verified != enabled)
                {
                    File.Copy(backupPath, paths.EngineConfigPath, true);
                    return OperationResult.Fail("模式验证失败，已恢复原配置。");
                }

                return OperationResult.Ok(
                    enabled
                        ? "已切换到账号凭据模式。"
                        : "已切换到独立产品密钥模式。",
                    backupPath);
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrWhiteSpace(backupPath) && File.Exists(backupPath))
                {
                    try
                    {
                        File.Copy(backupPath, paths.EngineConfigPath, true);
                    }
                    catch
                    {
                    }
                }

                return OperationResult.Fail("许可证模式修改失败：" + ex.Message);
            }
        }

        internal OperationResult ActivateLicense(string productKey)
        {
            if (string.IsNullOrWhiteSpace(productKey))
            {
                return OperationResult.Fail("请输入产品密钥。");
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未执行激活：" +
                    string.Join("、", blockers));
            }

            if (!File.Exists(paths.ActivatorPath))
            {
                return OperationResult.Fail("找不到 VcActivatorCmd.exe。");
            }

            var serverCheck = RunActivator("-T -o -z");
            if (serverCheck != 0)
            {
                return OperationResult.Fail(
                    "无法连接许可证服务器，激活未执行。退出码：" +
                    serverCheck.ToString(CultureInfo.InvariantCulture));
            }

            var exitCode = RunActivator(
                "-A " + QuoteArgument(productKey.Trim()) + " -o -z");
            return exitCode == 0
                ? OperationResult.Ok("许可证激活成功。", null)
                : OperationResult.Fail(
                    "许可证激活失败。退出码：" +
                    exitCode.ToString(CultureInfo.InvariantCulture));
        }

        internal bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                return new WindowsPrincipal(identity).IsInRole(
                    WindowsBuiltInRole.Administrator);
            }
        }

        private int RunActivator(string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = paths.ActivatorPath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetDirectoryName(paths.ActivatorPath),
            };

            using (var process = Process.Start(startInfo))
            {
                if (process == null)
                {
                    return -1;
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static XmlDocument LoadXml(string path)
        {
            var document = new XmlDocument
            {
                PreserveWhitespace = true,
            };
            document.Load(path);
            return document;
        }

        private static XmlDocument CreateEmptyProfileDocument(string profileName)
        {
            if (!IsSafeProfileName(profileName))
            {
                throw new InvalidDataException("配置名称不能用于 KUKA 配置文件。");
            }

            var document = new XmlDocument
            {
                PreserveWhitespace = true,
            };
            document.AppendChild(document.CreateXmlDeclaration(
                "1.0", "utf-8", null));
            var root = document.CreateElement("OptionProfileConfiguration");
            document.AppendChild(root);

            var name = document.CreateElement("Name");
            name.InnerText = profileName;
            root.AppendChild(name);
            root.AppendChild(document.CreateElement("OptionPackages"));
            return document;
        }

        private static void RetargetProfileDocument(
            XmlDocument document,
            string newProfileName)
        {
            if (document == null)
            {
                throw new ArgumentNullException("document");
            }
            if (!IsSafeProfileName(newProfileName))
            {
                throw new InvalidDataException("目标配置名称不能用于 KUKA 配置文件。");
            }

            var root = document.DocumentElement;
            if (root == null)
            {
                throw new InvalidDataException("配置文件缺少根节点。");
            }

            var nameNode = root.SelectSingleNode("./Name");
            if (nameNode == null)
            {
                throw new InvalidDataException("配置文件缺少直接 Name 节点。");
            }
            nameNode.InnerText = newProfileName;
        }

        private static void ValidateProfileDocument(
            XmlDocument document,
            string expectedProfileName)
        {
            if (document == null)
            {
                throw new ArgumentNullException("document");
            }
            if (!IsSafeProfileName(expectedProfileName))
            {
                throw new InvalidDataException("配置名称不能用于 KUKA 配置文件。");
            }

            var root = document.DocumentElement;
            if (root == null)
            {
                throw new InvalidDataException("配置文件缺少根节点。");
            }
            if (!string.Equals(
                root.Name,
                "OptionProfileConfiguration",
                StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    "根节点必须是 OptionProfileConfiguration。");
            }

            var nameNodes = root.SelectNodes("./Name");
            if (nameNodes == null || nameNodes.Count != 1)
            {
                throw new InvalidDataException(
                    "配置文件必须包含一个直接 Name 节点。");
            }
            var declaredName = (nameNodes[0].InnerText ?? string.Empty).Trim();
            if (!string.Equals(
                declaredName,
                expectedProfileName,
                StringComparison.Ordinal))
            {
                throw new InvalidDataException(
                    "Name 节点必须与配置文件名一致。");
            }

            var packagesNodes = root.SelectNodes("./OptionPackages");
            if (packagesNodes == null || packagesNodes.Count != 1)
            {
                throw new InvalidDataException(
                    "配置文件必须包含一个直接 OptionPackages 节点。");
            }
        }

        private static bool IsSafeProfileName(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName) ||
                !Regex.IsMatch(profileName, "^[A-Za-z0-9_.-]+$"))
            {
                return false;
            }

            return true;
        }

        private static bool IsSafeRepositoryIdentitySegment(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                string.Equals(value, value.Trim(), StringComparison.Ordinal) &&
                !string.Equals(value, ".", StringComparison.Ordinal) &&
                !string.Equals(value, "..", StringComparison.Ordinal) &&
                value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                value.IndexOf(Path.DirectorySeparatorChar) < 0 &&
                value.IndexOf(Path.AltDirectorySeparatorChar) < 0;
        }

        private static void AtomicSave(XmlDocument document, string destination)
        {
            var directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new InvalidOperationException("目标目录无效。");
            }

            var temporary = Path.Combine(
                directory,
                "." + Path.GetFileName(destination) + "." +
                Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                var settings = new XmlWriterSettings
                {
                    Encoding = new UTF8Encoding(false),
                    Indent = false,
                    NewLineHandling = NewLineHandling.None,
                };
                using (var writer = XmlWriter.Create(temporary, settings))
                {
                    document.Save(writer);
                }

                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        private static void AtomicCopy(string source, string destination)
        {
            var directory = Path.GetDirectoryName(destination);
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new InvalidOperationException("目标目录无效。");
            }

            var temporary = Path.Combine(
                directory,
                "." + Path.GetFileName(destination) + "." +
                Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.Copy(source, temporary, false);
                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        private static string ChildText(XmlNode node, string childName)
        {
            var child = node.SelectSingleNode(childName);
            return child == null ? string.Empty : child.InnerText.Trim();
        }

        private static string LocalNameText(
            XmlDocument document,
            string localName)
        {
            var node = document.SelectSingleNode(
                "/*[local-name()='OptionData']/*[local-name()='" +
                localName + "']");
            return node == null ? string.Empty : node.InnerText.Trim();
        }

        private static string ChildLocalNameText(
            XmlNode parent,
            string localName)
        {
            if (parent == null)
            {
                return string.Empty;
            }

            var node = parent.SelectSingleNode(
                "*[local-name()='" + localName + "']");
            return node == null ? string.Empty : node.InnerText.Trim();
        }

        private static bool FilesHaveSameSha256(
            string firstPath,
            string secondPath)
        {
            using (var algorithm = SHA256.Create())
            using (var first = File.OpenRead(firstPath))
            using (var second = File.OpenRead(secondPath))
            {
                var firstHash = algorithm.ComputeHash(first);
                algorithm.Initialize();
                var secondHash = algorithm.ComputeHash(second);
                return firstHash.SequenceEqual(secondHash);
            }
        }

        private static string ComputeSha256(string filePath)
        {
            using (var algorithm = SHA256.Create())
            using (var stream = File.Open(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read))
            {
                return BitConverter.ToString(
                    algorithm.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool IsSafeSha256(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                Regex.IsMatch(value, "^[A-Fa-f0-9]{64}$");
        }

        private static Version ParseVersionOrZero(string value)
        {
            Version version;
            return Version.TryParse(value, out version)
                ? version
                : new Version(0, 0, 0, 0);
        }

        private static string ReadVersionByLocalName(XmlNode versionNode)
        {
            if (versionNode == null)
            {
                return string.Empty;
            }

            var parts = new[] { "Major", "Minor", "Build", "Revision" }
                .Select(localName =>
                {
                    var node = versionNode.SelectSingleNode(
                        "*[local-name()='" + localName + "']");
                    return node == null || string.IsNullOrWhiteSpace(node.InnerText)
                        ? "0"
                        : node.InnerText.Trim();
                });
            return string.Join(".", parts);
        }

        private static string ReadVersion(XmlNode versionNode)
        {
            if (versionNode == null)
            {
                return string.Empty;
            }

            var parts = new[]
            {
                ChildText(versionNode, "Major"),
                ChildText(versionNode, "Minor"),
                ChildText(versionNode, "Build"),
                ChildText(versionNode, "Revision"),
            };
            return string.Join(".", parts.Select(
                part => string.IsNullOrWhiteSpace(part) ? "0" : part));
        }
    }
}
