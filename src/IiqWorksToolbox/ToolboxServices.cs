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
                        item.KopPath = File.Exists(preferredKop)
                            ? preferredKop
                            : Directory.GetFiles(
                                versionRoot,
                                "*.kop",
                                SearchOption.TopDirectoryOnly)
                                .OrderBy(
                                    path => path,
                                    StringComparer.OrdinalIgnoreCase)
                                .FirstOrDefault();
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
                LoadXml(profilePath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("配置 XML 无效：" + ex.Message);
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
            string cloneSourcePath = null;
            if (string.IsNullOrWhiteSpace(sourceProfileName))
            {
                document = new XmlDocument
                {
                    PreserveWhitespace = true,
                };
                document.LoadXml(
                    "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                    "<OptionProfileConfiguration>" +
                    "<OptionPackages />" +
                    "</OptionProfileConfiguration>");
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
                    cloneSourcePath = sourcePath;
                }
                catch (Exception ex)
                {
                    return OperationResult.Fail(
                        "源配置 XML 无效：" + ex.Message);
                }
            }

            if (document.SelectSingleNode("/OptionProfileConfiguration") == null)
            {
                return OperationResult.Fail(
                    "配置 XML 缺少 OptionProfileConfiguration 根节点。");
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
                if (string.IsNullOrWhiteSpace(cloneSourcePath))
                {
                    AtomicSave(document, profilePath);
                }
                else
                {
                    AtomicCopy(cloneSourcePath, profilePath);
                }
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

            try
            {
                LoadXml(profilePath);
            }
            catch (Exception ex)
            {
                return OperationResult.Fail("配置 XML 无效：" + ex.Message);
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

                File.Move(profilePath, newProfilePath);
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

                LoadXml(newProfilePath);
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
                    if (File.Exists(newProfilePath) && !File.Exists(profilePath))
                    {
                        File.Move(newProfilePath, profilePath);
                    }
                    else if (!File.Exists(profilePath) &&
                        !string.IsNullOrWhiteSpace(profileBackup) &&
                        File.Exists(profileBackup))
                    {
                        File.Copy(profileBackup, profilePath, true);
                    }
                    if (renamingActive &&
                        !string.IsNullOrWhiteSpace(configBackup) &&
                        File.Exists(configBackup))
                    {
                        File.Copy(configBackup, paths.AppConfigPath, true);
                    }
                }
                catch
                {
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
                var profilePath = Path.Combine(
                    paths.ProfilesRoot, profileName + ".profile");
                if (!File.Exists(profilePath))
                {
                    return OperationResult.Fail(
                        "备份引用的配置已经不存在：" + profileName);
                }

                var safetyBackup = Path.Combine(
                    backupDirectory,
                    "app.config.pre-restore." +
                    DateTime.Now.ToString(
                        "yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) +
                    ".bak");
                File.Copy(paths.AppConfigPath, safetyBackup, false);
                AtomicSave(backupDocument, paths.AppConfigPath);

                if (!string.Equals(
                    ReadActiveProfile(),
                    profileName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(safetyBackup, paths.AppConfigPath, true);
                    return OperationResult.Fail(
                        "恢复后验证失败，已回到恢复前配置。");
                }

                return OperationResult.Ok(
                    "iiQWorks.Sim " + paths.SimVersion +
                    " 已恢复到 " + profileName + "，下次启动生效。",
                    safetyBackup);
            }
            catch (Exception ex)
            {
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
                                });
                        }
                    }
                }

                return manifest;
            }
        }

        internal OperationResult InstallKop(
            string kopPath,
            string profileName,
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

            var gate = ValidatePackageMutation(profileName);
            if (gate != null)
            {
                return gate;
            }

            var profile = ReadProfiles().First(item => string.Equals(
                item.Name, profileName, StringComparison.OrdinalIgnoreCase));
            if (profile.Packages.Any(package =>
                string.Equals(
                    package.Name,
                    manifest.Name,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    package.Version,
                    manifest.Version,
                    StringComparison.OrdinalIgnoreCase)))
            {
                return OperationResult.Ok(
                    manifest + " 已经在配置 " + profileName + " 中。",
                    null);
            }

            if (dryRun)
            {
                return OperationResult.Ok(
                    "检查通过：可将 " + manifest + " 安装到 " +
                    profileName + "。",
                    null);
            }

            try
            {
                var repositoryKop = Path.Combine(
                    paths.RepositoryRoot,
                    manifest.Name,
                    manifest.Version,
                    manifest.Name + ".kop");
                var item = new Dictionary<string, object>
                {
                    { "id", Guid.NewGuid().ToString() },
                    { "itemType", "kop" },
                    { "name", manifest.Name },
                    { "version", manifest.Version },
                    { "targetFilePath", manifest.FilePath },
                    { "exception", new Dictionary<string, object>() },
                };
                var items = new object[] { item };

                if (!File.Exists(repositoryKop))
                {
                    var repoResponse = PostCockpit(
                        "InstallIntoSoftwareRepo",
                        "cancellationId=" + Uri.EscapeDataString((string)item["id"]),
                        items);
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

                var simResponse = PostCockpit(
                    "InstallIntoSim",
                    "cancellationId=" + Uri.EscapeDataString((string)item["id"]),
                    new Dictionary<string, object>
                    {
                        { "items", items },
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
                if (verified == null || !verified.Packages.Any(package =>
                    string.Equals(
                        package.Name,
                        manifest.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        package.Version,
                        manifest.Version,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    return OperationResult.Fail(
                        "Cockpit 已接受安装，但配置回读暂未出现该软件包。" +
                        "请刷新一次；如仍未出现，重启 Cockpit 服务后再检查。");
                }

                return OperationResult.Ok(
                    "已安装 " + manifest + " 到 " + profileName +
                    "（iiQWorks.Sim " + paths.SimVersion +
                    "）。下次启动生效。",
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
                if (verified == null || verified.Packages.Any(item =>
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

        private static bool IsSafeProfileName(string profileName)
        {
            return !string.IsNullOrWhiteSpace(profileName) &&
                Regex.IsMatch(profileName, "^[A-Za-z0-9_.-]+$");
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
