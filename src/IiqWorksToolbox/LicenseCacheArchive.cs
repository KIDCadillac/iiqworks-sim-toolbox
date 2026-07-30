using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class LicenseCacheArchiveManifest
    {
        public string Format { get; set; }
        public string CreatedUtc { get; set; }
        public List<LicenseCacheArchiveItem> Items { get; set; }

        public LicenseCacheArchiveManifest()
        {
            Items = new List<LicenseCacheArchiveItem>();
        }
    }

    internal sealed class LicenseCacheArchiveItem
    {
        public string RelativePath { get; set; }
        public string ArchivePrefix { get; set; }
    }

    internal sealed partial class ToolboxService
    {
        private const string LicenseCacheArchiveFormat =
            "IiqWorksToolbox.LicenseCache/1";
        private const long MaximumLicenseCacheArchiveBytes =
            2L * 1024L * 1024L * 1024L;

        internal OperationResult BackupAndResetLicenseUiCaches(
            IEnumerable<LicenseCacheCandidate> selected,
            string archivePath)
        {
            var candidates = NormalizeCacheCandidates(selected);
            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                var blocked = OperationResult.Fail(
                    "检测到仿真或许可证相关进程，未备份或重置缓存：" +
                    string.Join("、", blockers));
                ToolboxAuditLog.Record(
                    "license-cache",
                    "backup-and-reset",
                    blocked,
                    null);
                return blocked;
            }
            var export = ExportLicenseUiCacheArchive(
                candidates,
                archivePath);
            if (!export.Success)
            {
                return export;
            }

            var reset = ResetLicenseUiCaches(candidates);
            if (!reset.Success)
            {
                return OperationResult.Fail(
                    "ZIP 备份已创建，但缓存重置失败：" +
                    reset.Message +
                    " 备份文件：" +
                    Path.GetFileName(export.BackupPath));
            }

            var result = OperationResult.Ok(
                "许可证界面缓存已备份为 ZIP 并完成重置。" +
                " ZIP 可能含登录会话数据，请妥善保管。",
                export.BackupPath);
            ToolboxAuditLog.Record(
                "license-cache",
                "backup-and-reset",
                result,
                null);
            return result;
        }

        internal OperationResult ExportLicenseUiCacheArchive(
            IEnumerable<LicenseCacheCandidate> selected,
            string archivePath)
        {
            var candidates = NormalizeCacheCandidates(selected);
            if (candidates.Count == 0)
            {
                return OperationResult.Fail(
                    "未选择可安全备份的许可证界面缓存。");
            }
            if (string.IsNullOrWhiteSpace(archivePath) ||
                !string.Equals(
                    Path.GetExtension(archivePath),
                    ".zip",
                    StringComparison.OrdinalIgnoreCase))
            {
                return OperationResult.Fail("缓存备份文件必须使用 .zip 扩展名。");
            }

            var destination = Path.GetFullPath(archivePath);
            var destinationDirectory = Path.GetDirectoryName(destination);
            if (string.IsNullOrWhiteSpace(destinationDirectory))
            {
                return OperationResult.Fail("缓存备份目标目录无效。");
            }

            Directory.CreateDirectory(destinationDirectory);
            var temporary = Path.Combine(
                destinationDirectory,
                "." + Path.GetFileName(destination) + "." +
                Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                var manifest = new LicenseCacheArchiveManifest
                {
                    Format = LicenseCacheArchiveFormat,
                    CreatedUtc = DateTime.UtcNow.ToString("o"),
                };
                var localRoot = LocalApplicationDataRoot();
                using (var stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.ReadWrite,
                    FileShare.None))
                using (var archive = new ZipArchive(
                    stream,
                    ZipArchiveMode.Create,
                    false,
                    Encoding.UTF8))
                {
                    for (var index = 0;
                        index < candidates.Count;
                        index++)
                    {
                        var source = Path.GetFullPath(
                            candidates[index].Path);
                        var relativeTarget = source.Substring(
                                localRoot.Length)
                            .Replace(
                                Path.DirectorySeparatorChar,
                                '/');
                        var prefix = "cache/" + index.ToString("D2") + "/";
                        manifest.Items.Add(new LicenseCacheArchiveItem
                        {
                            RelativePath = relativeTarget,
                            ArchivePrefix = prefix,
                        });
                        archive.CreateEntry(prefix);

                        foreach (var file in EnumerateCacheFiles(source))
                        {
                            var relativeFile = file.Substring(
                                    source.TrimEnd(
                                        Path.DirectorySeparatorChar).Length + 1)
                                .Replace(
                                    Path.DirectorySeparatorChar,
                                    '/');
                            archive.CreateEntryFromFile(
                                file,
                                prefix + relativeFile,
                                CompressionLevel.Optimal);
                        }
                    }

                    var manifestEntry = archive.CreateEntry(
                        "manifest.json",
                        CompressionLevel.Optimal);
                    using (var writer = new StreamWriter(
                        manifestEntry.Open(),
                        new UTF8Encoding(false)))
                    {
                        writer.Write(
                            new JavaScriptSerializer().Serialize(manifest));
                    }
                }

                if (File.Exists(destination))
                {
                    var previous = destination + "." +
                        DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") +
                        ".previous.zip";
                    File.Replace(temporary, destination, previous, true);
                }
                else
                {
                    File.Move(temporary, destination);
                }

                var result = OperationResult.Ok(
                    "许可证界面缓存 ZIP 备份已创建。",
                    destination);
                ToolboxAuditLog.Record(
                    "license-cache",
                    "export-zip",
                    result,
                    null);
                return result;
            }
            catch (Exception ex)
            {
                TryDeleteFile(temporary);
                var result = OperationResult.Fail(
                    "许可证缓存 ZIP 备份失败：" + ex.Message);
                ToolboxAuditLog.Record(
                    "license-cache",
                    "export-zip",
                    result,
                    null);
                return result;
            }
        }

        internal OperationResult ImportLicenseUiCacheArchive(
            string archivePath)
        {
            if (string.IsNullOrWhiteSpace(archivePath) ||
                !File.Exists(archivePath))
            {
                return OperationResult.Fail("请选择存在的许可证缓存 ZIP。");
            }
            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真或许可证相关进程，未导入缓存：" +
                    string.Join("、", blockers));
            }

            var fullArchivePath = Path.GetFullPath(archivePath);
            var workRoot = Path.Combine(
                paths.BackupRoot,
                "LicenseCacheImport",
                DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            var extractedRoot = Path.Combine(workRoot, "Extracted");
            var rollbackRoot = Path.Combine(workRoot, "Rollback");
            var movedOriginals = new List<Tuple<string, string>>();
            var restoredTargets = new List<string>();
            try
            {
                Directory.CreateDirectory(extractedRoot);
                Directory.CreateDirectory(rollbackRoot);
                LicenseCacheArchiveManifest manifest;
                using (var archive = ZipFile.OpenRead(fullArchivePath))
                {
                    manifest = ReadAndValidateCacheManifest(archive);
                    ExtractValidatedCacheArchive(
                        archive,
                        manifest,
                        extractedRoot);
                }

                var localRoot = LocalApplicationDataRoot();
                for (var index = 0;
                    index < manifest.Items.Count;
                    index++)
                {
                    var item = manifest.Items[index];
                    var target = ResolveCacheTarget(
                        localRoot,
                        item.RelativePath);
                    var extracted = Path.GetFullPath(Path.Combine(
                        extractedRoot,
                        item.ArchivePrefix.Replace(
                            '/',
                            Path.DirectorySeparatorChar)));
                    if (!Directory.Exists(extracted))
                    {
                        Directory.CreateDirectory(extracted);
                    }

                    if (Directory.Exists(target))
                    {
                        var rollback = Path.Combine(
                            rollbackRoot,
                            index.ToString("D2") + "-EBWebView");
                        Directory.Move(target, rollback);
                        movedOriginals.Add(Tuple.Create(target, rollback));
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    Directory.Move(extracted, target);
                    restoredTargets.Add(target);
                }

                TryDeleteDirectory(extractedRoot);
                var result = OperationResult.Ok(
                    "许可证界面缓存 ZIP 已导入。重新打开许可证页面后生效。",
                    movedOriginals.Count == 0 ? null : rollbackRoot);
                ToolboxAuditLog.Record(
                    "license-cache",
                    "import-zip",
                    result,
                    null);
                return result;
            }
            catch (Exception ex)
            {
                for (var index = restoredTargets.Count - 1;
                    index >= 0;
                    index--)
                {
                    if (IsSafeLicenseCachePath(restoredTargets[index]))
                    {
                        TryDeleteDirectory(restoredTargets[index]);
                    }
                }
                for (var index = movedOriginals.Count - 1;
                    index >= 0;
                    index--)
                {
                    try
                    {
                        if (!Directory.Exists(movedOriginals[index].Item1) &&
                            Directory.Exists(movedOriginals[index].Item2))
                        {
                            Directory.Move(
                                movedOriginals[index].Item2,
                                movedOriginals[index].Item1);
                        }
                    }
                    catch
                    {
                    }
                }
                var result = OperationResult.Fail(
                    "许可证缓存 ZIP 导入失败，已尝试回滚：" +
                    ex.Message);
                ToolboxAuditLog.Record(
                    "license-cache",
                    "import-zip",
                    result,
                    null);
                return result;
            }
        }

        private List<LicenseCacheCandidate> NormalizeCacheCandidates(
            IEnumerable<LicenseCacheCandidate> selected)
        {
            return (selected ?? Enumerable.Empty<LicenseCacheCandidate>())
                .Where(item =>
                    item != null &&
                    !string.IsNullOrWhiteSpace(item.Path))
                .Select(item => new LicenseCacheCandidate
                {
                    Path = Path.GetFullPath(item.Path),
                    SizeBytes = item.SizeBytes,
                    Reason = item.Reason,
                })
                .Where(item =>
                    Directory.Exists(item.Path) &&
                    IsSafeLicenseCachePath(item.Path))
                .GroupBy(
                    item => item.Path,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        private static IEnumerable<string> EnumerateCacheFiles(string root)
        {
            var pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                foreach (var file in current.GetFiles())
                {
                    if ((file.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        yield return file.FullName;
                    }
                }
                foreach (var directory in current.GetDirectories())
                {
                    if ((directory.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        pending.Push(directory);
                    }
                }
            }
        }

        private static LicenseCacheArchiveManifest ReadAndValidateCacheManifest(
            ZipArchive archive)
        {
            var manifestEntry = archive.GetEntry("manifest.json");
            if (manifestEntry == null ||
                manifestEntry.Length > 1024L * 1024L)
            {
                throw new InvalidDataException(
                    "ZIP 缺少有效的 manifest.json。");
            }

            LicenseCacheArchiveManifest manifest;
            using (var reader = new StreamReader(
                manifestEntry.Open(),
                Encoding.UTF8,
                true))
            {
                manifest = new JavaScriptSerializer()
                    .Deserialize<LicenseCacheArchiveManifest>(
                        reader.ReadToEnd());
            }
            if (manifest == null ||
                !string.Equals(
                    manifest.Format,
                    LicenseCacheArchiveFormat,
                    StringComparison.Ordinal) ||
                manifest.Items == null ||
                manifest.Items.Count == 0)
            {
                throw new InvalidDataException(
                    "ZIP 不是受支持的许可证缓存备份格式。");
            }

            var manifestPrefixes = new HashSet<string>(
                StringComparer.Ordinal);
            var manifestTargets = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var item in manifest.Items)
            {
                if (item == null ||
                    string.IsNullOrWhiteSpace(item.RelativePath))
                {
                    throw new InvalidDataException(
                        "ZIP manifest 包含空的缓存目标。");
                }
                var prefix = NormalizeArchivePrefix(item.ArchivePrefix);
                if (!manifestPrefixes.Add(prefix) ||
                    !manifestTargets.Add(item.RelativePath))
                {
                    throw new InvalidDataException(
                        "ZIP manifest 包含重复的缓存目标或前缀。");
                }
            }

            long expandedBytes = 0;
            foreach (var entry in archive.Entries)
            {
                expandedBytes += entry.Length;
                if (expandedBytes > MaximumLicenseCacheArchiveBytes)
                {
                    throw new InvalidDataException(
                        "ZIP 解压大小超过 2 GB 安全限制。");
                }
            }
            return manifest;
        }

        private static void ExtractValidatedCacheArchive(
            ZipArchive archive,
            LicenseCacheArchiveManifest manifest,
            string extractionRoot)
        {
            var prefixes = new HashSet<string>(
                manifest.Items.Select(item =>
                    NormalizeArchivePrefix(item.ArchivePrefix)),
                StringComparer.Ordinal);
            var root = Path.GetFullPath(extractionRoot)
                .TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;

            foreach (var entry in archive.Entries)
            {
                var name = (entry.FullName ?? string.Empty)
                    .Replace('\\', '/');
                if (string.Equals(
                    name,
                    "manifest.json",
                    StringComparison.Ordinal))
                {
                    continue;
                }
                var prefix = prefixes.FirstOrDefault(item =>
                    name.StartsWith(item, StringComparison.Ordinal));
                if (prefix == null ||
                    name.IndexOf("../", StringComparison.Ordinal) >= 0 ||
                    name.StartsWith("/", StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        "ZIP 包含白名单之外或不安全的条目。");
                }

                var destination = Path.GetFullPath(Path.Combine(
                    extractionRoot,
                    name.Replace('/', Path.DirectorySeparatorChar)));
                if (!destination.StartsWith(
                    root,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "ZIP 条目越过了解压目录。");
                }
                if (name.EndsWith("/", StringComparison.Ordinal))
                {
                    Directory.CreateDirectory(destination);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                using (var source = entry.Open())
                using (var output = new FileStream(
                    destination,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    source.CopyTo(output);
                }
            }
        }

        private static string NormalizeArchivePrefix(string value)
        {
            var prefix = (value ?? string.Empty).Replace('\\', '/');
            if (!prefix.StartsWith(
                    "cache/",
                    StringComparison.Ordinal) ||
                !prefix.EndsWith(
                    "/",
                    StringComparison.Ordinal) ||
                prefix.IndexOf("../", StringComparison.Ordinal) >= 0)
            {
                throw new InvalidDataException(
                    "ZIP manifest 包含不安全的缓存前缀。");
            }
            return prefix;
        }

        private static string ResolveCacheTarget(
            string localRoot,
            string relativePath)
        {
            var relative = (relativePath ?? string.Empty)
                .Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relative) ||
                relative.Split(Path.DirectorySeparatorChar)
                    .Any(part => part == ".."))
            {
                throw new InvalidDataException(
                    "ZIP manifest 包含不安全的目标路径。");
            }
            var target = Path.GetFullPath(Path.Combine(localRoot, relative));
            if (!target.StartsWith(
                    localRoot,
                    StringComparison.OrdinalIgnoreCase) ||
                !IsSafeLicenseCachePath(target))
            {
                throw new InvalidDataException(
                    "ZIP 目标不在许可证界面缓存白名单内。");
            }
            return target;
        }

        private static string LocalApplicationDataRoot()
        {
            return Path.GetFullPath(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData))
                .TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) &&
                    Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
            }
        }
    }
}
