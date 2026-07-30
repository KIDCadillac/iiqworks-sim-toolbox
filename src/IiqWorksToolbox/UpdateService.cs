using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class ToolboxUpdatePackage
    {
        public string FileName { get; set; }
        public string Url { get; set; }
        public string Sha256 { get; set; }
        public long Size { get; set; }
    }

    internal sealed class ToolboxUpdateManifest
    {
        public int SchemaVersion { get; set; }
        public string Channel { get; set; }
        public string Version { get; set; }
        public string PublishedAtUtc { get; set; }
        public string ReleaseUrl { get; set; }
        public ToolboxUpdatePackage Package { get; set; }
        public string[] Notes { get; set; }
    }

    internal sealed class ToolboxUpdateCheckResult
    {
        public bool Success { get; set; }
        public bool UpdateAvailable { get; set; }
        public string CurrentVersion { get; set; }
        public string LatestVersion { get; set; }
        public string Message { get; set; }
        public ToolboxUpdateManifest Manifest { get; set; }
    }

    internal sealed class ToolboxUpdateDownloadResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
        public string Version { get; set; }
        public string PackagePath { get; set; }
        public string PackageRoot { get; set; }
        public string ExecutablePath { get; set; }
        public string InstallerPath { get; set; }
    }

    internal sealed class ToolboxUpdateService
    {
        internal const string DefaultManifestUrl =
            "https://raw.githubusercontent.com/" +
            "KIDCadillac/iiqworks-sim-toolbox/main/update/latest.json";

        private static readonly HttpClient HttpClient = CreateHttpClient();
        private readonly string manifestUrl;
        private readonly string updateRoot;

        internal ToolboxUpdateService()
        {
            manifestUrl = ReadEnvironment(
                "IIQWORKS_TOOLBOX_UPDATE_MANIFEST_URL",
                DefaultManifestUrl);
            updateRoot = Path.GetFullPath(ReadEnvironment(
                "IIQWORKS_TOOLBOX_UPDATE_ROOT",
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "IiqWorksToolbox",
                    "Updates")));
        }

        internal string CurrentVersion
        {
            get
            {
                var version = Assembly.GetExecutingAssembly()
                    .GetName()
                    .Version;
                return version == null ? "0.0.0.0" : version.ToString();
            }
        }

        internal async Task<ToolboxUpdateCheckResult> CheckAsync(
            CancellationToken cancellationToken)
        {
            var currentVersion = CurrentVersion;
            try
            {
                ValidateRemoteUri(manifestUrl, "更新清单");
                var json = await ReadTextAsync(
                    manifestUrl,
                    cancellationToken).ConfigureAwait(false);
                var manifest = new JavaScriptSerializer()
                    .Deserialize<ToolboxUpdateManifest>(json);
                ValidateManifest(manifest);

                Version current;
                Version latest;
                if (!Version.TryParse(currentVersion, out current) ||
                    !Version.TryParse(manifest.Version, out latest))
                {
                    throw new InvalidDataException(
                        "更新清单中的版本号格式无效。");
                }

                var available = latest > current;
                return new ToolboxUpdateCheckResult
                {
                    Success = true,
                    UpdateAvailable = available,
                    CurrentVersion = current.ToString(),
                    LatestVersion = latest.ToString(),
                    Manifest = manifest,
                    Message = available
                        ? "发现新版本 " + latest + "。"
                        : "当前已是最新版本 " + current + "。",
                };
            }
            catch (Exception ex)
            {
                return new ToolboxUpdateCheckResult
                {
                    Success = false,
                    UpdateAvailable = false,
                    CurrentVersion = currentVersion,
                    Message = "检查更新失败：" + ex.Message,
                };
            }
        }

        internal async Task<ToolboxUpdateDownloadResult> DownloadAsync(
            ToolboxUpdateManifest manifest,
            IProgress<int> progress,
            CancellationToken cancellationToken)
        {
            try
            {
                ValidateManifest(manifest);
                Directory.CreateDirectory(updateRoot);

                var versionRoot = EnsureChildPath(
                    updateRoot,
                    Path.Combine(updateRoot, manifest.Version));
                if (Directory.Exists(versionRoot))
                {
                    Directory.Delete(versionRoot, true);
                }
                Directory.CreateDirectory(versionRoot);

                var fileName = string.IsNullOrWhiteSpace(
                    manifest.Package.FileName)
                    ? "IiqWorksToolbox-" + manifest.Version + "-portable.zip"
                    : Path.GetFileName(manifest.Package.FileName);
                if (!string.Equals(
                    fileName,
                    manifest.Package.FileName,
                    StringComparison.Ordinal))
                {
                    throw new InvalidDataException(
                        "更新包文件名包含不安全的目录信息。");
                }

                var packagePath = EnsureChildPath(
                    versionRoot,
                    Path.Combine(versionRoot, fileName));
                await DownloadFileAsync(
                    manifest.Package.Url,
                    packagePath,
                    progress,
                    cancellationToken).ConfigureAwait(false);

                var fileInfo = new FileInfo(packagePath);
                if (manifest.Package.Size > 0 &&
                    fileInfo.Length != manifest.Package.Size)
                {
                    throw new InvalidDataException(
                        "更新包大小与发布清单不一致。");
                }

                var packageHash = ComputeSha256(packagePath);
                if (!FixedTimeEquals(
                    packageHash,
                    manifest.Package.Sha256))
                {
                    throw new InvalidDataException(
                        "更新包 SHA-256 校验失败，文件可能不完整。");
                }

                var extractedRoot = EnsureChildPath(
                    versionRoot,
                    Path.Combine(versionRoot, "package"));
                Directory.CreateDirectory(extractedRoot);
                ExtractArchiveSafely(packagePath, extractedRoot);

                var portableManifestPaths = Directory.GetFiles(
                    extractedRoot,
                    "manifest.json",
                    SearchOption.AllDirectories);
                if (portableManifestPaths.Length != 1)
                {
                    throw new InvalidDataException(
                        "更新包必须包含且只能包含一个 manifest.json。");
                }

                var portableManifestPath = portableManifestPaths[0];
                var portableManifest = new JavaScriptSerializer()
                    .DeserializeObject(File.ReadAllText(
                        portableManifestPath,
                        Encoding.UTF8)) as IDictionary<string, object>;
                var portableVersion = ReadString(
                    portableManifest,
                    "version");
                var executableHash = ReadString(
                    portableManifest,
                    "executableSha256");
                if (!string.Equals(
                    portableVersion,
                    manifest.Version,
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException(
                        "便携包版本与更新清单不一致。");
                }

                var portableRoot = Path.GetDirectoryName(
                    portableManifestPath);
                var executablePath = Path.Combine(
                    portableRoot,
                    "IiqWorksToolbox.exe");
                var installerPath = Path.Combine(
                    portableRoot,
                    "Install.ps1");
                if (!File.Exists(executablePath) ||
                    !File.Exists(installerPath))
                {
                    throw new InvalidDataException(
                        "更新包缺少主程序或安装脚本。");
                }
                if (!FixedTimeEquals(
                    ComputeSha256(executablePath),
                    executableHash))
                {
                    throw new InvalidDataException(
                        "更新包内主程序 SHA-256 校验失败。");
                }

                if (progress != null)
                {
                    progress.Report(100);
                }
                return new ToolboxUpdateDownloadResult
                {
                    Success = true,
                    Version = manifest.Version,
                    PackagePath = packagePath,
                    PackageRoot = portableRoot,
                    ExecutablePath = executablePath,
                    InstallerPath = installerPath,
                    Message = "版本 " + manifest.Version +
                        " 已下载并通过完整性校验。",
                };
            }
            catch (Exception ex)
            {
                return new ToolboxUpdateDownloadResult
                {
                    Success = false,
                    Version = manifest == null ? null : manifest.Version,
                    Message = "下载更新失败：" + ex.Message,
                };
            }
        }

        internal bool LaunchInstaller(
            ToolboxUpdateDownloadResult download,
            out string message)
        {
            if (download == null ||
                !download.Success ||
                string.IsNullOrWhiteSpace(download.PackageRoot) ||
                !File.Exists(download.InstallerPath))
            {
                message = "没有可安装且已经校验的更新包。";
                return false;
            }

            try
            {
                var currentExecutable = Process.GetCurrentProcess()
                    .MainModule
                    .FileName;
                var installRoot = ResolveInstallRoot(currentExecutable);
                Directory.CreateDirectory(installRoot);

                var scriptPath = EnsureChildPath(
                    updateRoot,
                    Path.Combine(
                        Path.GetDirectoryName(download.PackageRoot),
                        "apply-update.ps1"));
                var logPath = EnsureChildPath(
                    updateRoot,
                    Path.Combine(
                        Path.GetDirectoryName(download.PackageRoot),
                        "apply-update.log"));
                File.WriteAllText(
                    scriptPath,
                    BuildInstallerScript(),
                    new UTF8Encoding(false));

                var arguments = string.Join(
                    " ",
                    "-NoProfile",
                    "-ExecutionPolicy Bypass",
                    "-WindowStyle Hidden",
                    "-File " + QuotePowerShellArgument(scriptPath),
                    "-PackageRoot " +
                        QuotePowerShellArgument(download.PackageRoot),
                    "-InstallRoot " +
                        QuotePowerShellArgument(installRoot),
                    "-Version " +
                        QuotePowerShellArgument(download.Version),
                    "-WaitForPid " +
                        Process.GetCurrentProcess().Id.ToString(
                            CultureInfo.InvariantCulture),
                    "-PreviousExecutable " +
                        QuotePowerShellArgument(currentExecutable),
                    "-LogPath " +
                        QuotePowerShellArgument(logPath));

                var process = Process.Start(new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = download.PackageRoot,
                });
                if (process == null)
                {
                    message = "无法启动后台更新程序。";
                    return false;
                }

                message = "后台更新程序已启动，工具箱将自动重启。";
                return true;
            }
            catch (Exception ex)
            {
                message = "启动安装失败：" + ex.Message;
                return false;
            }
        }

        private static HttpClient CreateHttpClient()
        {
            var client = new HttpClient();
            client.Timeout = TimeSpan.FromMinutes(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "iiQWorks-Sim-Toolbox-Updater/1.0");
            return client;
        }

        private static async Task<string> ReadTextAsync(
            string url,
            CancellationToken cancellationToken)
        {
            using (var response = await HttpClient.GetAsync(
                url,
                HttpCompletionOption.ResponseContentRead,
                cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync()
                    .ConfigureAwait(false);
            }
        }

        private static async Task DownloadFileAsync(
            string url,
            string targetPath,
            IProgress<int> progress,
            CancellationToken cancellationToken)
        {
            ValidateRemoteUri(url, "更新包");
            using (var response = await HttpClient.GetAsync(
                url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength;
                using (var input = await response.Content
                    .ReadAsStreamAsync().ConfigureAwait(false))
                using (var output = new FileStream(
                    targetPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    true))
                {
                    var buffer = new byte[81920];
                    long written = 0;
                    while (true)
                    {
                        var read = await input.ReadAsync(
                            buffer,
                            0,
                            buffer.Length,
                            cancellationToken).ConfigureAwait(false);
                        if (read <= 0)
                        {
                            break;
                        }
                        await output.WriteAsync(
                            buffer,
                            0,
                            read,
                            cancellationToken).ConfigureAwait(false);
                        written += read;
                        if (progress != null && total.HasValue &&
                            total.Value > 0)
                        {
                            progress.Report((int)Math.Min(
                                95,
                                written * 95 / total.Value));
                        }
                    }
                }
            }
        }

        private static void ValidateManifest(
            ToolboxUpdateManifest manifest)
        {
            if (manifest == null ||
                manifest.SchemaVersion != 1 ||
                string.IsNullOrWhiteSpace(manifest.Version) ||
                manifest.Package == null ||
                string.IsNullOrWhiteSpace(manifest.Package.Url) ||
                string.IsNullOrWhiteSpace(manifest.Package.Sha256))
            {
                throw new InvalidDataException(
                    "更新清单缺少必需字段或版本不受支持。");
            }

            Version parsed;
            if (!Version.TryParse(manifest.Version, out parsed))
            {
                throw new InvalidDataException("更新版本号格式无效。");
            }
            if (NormalizeHash(manifest.Package.Sha256).Length != 64)
            {
                throw new InvalidDataException(
                    "更新包 SHA-256 格式无效。");
            }
            ValidateRemoteUri(manifest.Package.Url, "更新包");
        }

        private static void ValidateRemoteUri(string value, string label)
        {
            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri))
            {
                throw new InvalidDataException(label + "地址无效。");
            }
            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return;
            }
            if (uri.Scheme == Uri.UriSchemeHttp &&
                (uri.IsLoopback ||
                 string.Equals(
                     uri.Host,
                     "localhost",
                     StringComparison.OrdinalIgnoreCase)))
            {
                return;
            }
            throw new InvalidDataException(
                label + "必须使用 HTTPS 地址。");
        }

        private static void ExtractArchiveSafely(
            string archivePath,
            string destinationRoot)
        {
            var destinationPrefix = Path.GetFullPath(destinationRoot)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            using (var archive = ZipFile.OpenRead(archivePath))
            {
                foreach (var entry in archive.Entries)
                {
                    var normalizedName = entry.FullName.Replace(
                        '/',
                        Path.DirectorySeparatorChar);
                    var targetPath = Path.GetFullPath(Path.Combine(
                        destinationRoot,
                        normalizedName));
                    if (!targetPath.StartsWith(
                        destinationPrefix,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException(
                            "更新包包含越界路径，已拒绝解压。");
                    }

                    if (string.IsNullOrEmpty(entry.Name))
                    {
                        Directory.CreateDirectory(targetPath);
                        continue;
                    }
                    Directory.CreateDirectory(
                        Path.GetDirectoryName(targetPath));
                    using (var input = entry.Open())
                    using (var output = new FileStream(
                        targetPath,
                        FileMode.Create,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        input.CopyTo(output);
                    }
                }
            }
        }

        private static string ComputeSha256(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var algorithm = SHA256.Create())
            {
                return BitConverter.ToString(
                    algorithm.ComputeHash(stream)).Replace("-", string.Empty);
            }
        }

        private static bool FixedTimeEquals(string left, string right)
        {
            var leftBytes = Encoding.ASCII.GetBytes(NormalizeHash(left));
            var rightBytes = Encoding.ASCII.GetBytes(NormalizeHash(right));
            if (leftBytes.Length != rightBytes.Length)
            {
                return false;
            }
            var difference = 0;
            for (var index = 0; index < leftBytes.Length; index++)
            {
                difference |= leftBytes[index] ^ rightBytes[index];
            }
            return difference == 0;
        }

        private static string NormalizeHash(string value)
        {
            return (value ?? string.Empty)
                .Replace("-", string.Empty)
                .Trim()
                .ToUpperInvariant();
        }

        private static string EnsureChildPath(string root, string candidate)
        {
            var normalizedRoot = Path.GetFullPath(root)
                .TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar);
            var normalizedCandidate = Path.GetFullPath(candidate);
            if (!normalizedCandidate.StartsWith(
                normalizedRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "更新路径超出允许的缓存目录。");
            }
            return normalizedCandidate;
        }

        private static string ResolveInstallRoot(string currentExecutable)
        {
            var defaultRoot = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "IiqWorksToolbox"));
            var currentDirectory = Path.GetFullPath(
                Path.GetDirectoryName(currentExecutable));
            var currentName = Path.GetFileName(currentExecutable);
            if (currentName.StartsWith(
                    "IiqWorksToolbox-",
                    StringComparison.OrdinalIgnoreCase) &&
                currentName.EndsWith(
                    ".exe",
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    currentDirectory,
                    defaultRoot,
                    StringComparison.OrdinalIgnoreCase))
            {
                return currentDirectory;
            }
            return defaultRoot;
        }

        private static string BuildInstallerScript()
        {
            return
@"[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string] $PackageRoot,
    [Parameter(Mandatory = $true)][string] $InstallRoot,
    [Parameter(Mandatory = $true)][string] $Version,
    [Parameter(Mandatory = $true)][int] $WaitForPid,
    [Parameter(Mandatory = $true)][string] $PreviousExecutable,
    [Parameter(Mandatory = $true)][string] $LogPath
)
$ErrorActionPreference = 'Stop'
try {
    Wait-Process -Id $WaitForPid -Timeout 90 -ErrorAction SilentlyContinue
    if (Get-Process -Id $WaitForPid -ErrorAction SilentlyContinue) {
        throw 'The previous toolbox process did not exit in time.'
    }
    & (Join-Path $PackageRoot 'Install.ps1') `
        -InstallRootOverride $InstallRoot
    $target = Join-Path $InstallRoot ('IiqWorksToolbox-' + $Version + '.exe')
    if (-not (Test-Path -LiteralPath $target -PathType Leaf)) {
        throw ('The updated executable was not installed: ' + $target)
    }
    Add-Content -LiteralPath $LogPath `
        -Value ((Get-Date).ToString('o') + ' update installed: ' + $Version)
    Start-Process -FilePath $target -WorkingDirectory $InstallRoot
    exit 0
} catch {
    Add-Content -LiteralPath $LogPath `
        -Value ((Get-Date).ToString('o') + ' update failed: ' + $_.Exception.Message)
    if (Test-Path -LiteralPath $PreviousExecutable -PathType Leaf) {
        Start-Process -FilePath $PreviousExecutable `
            -WorkingDirectory (Split-Path -Parent $PreviousExecutable)
    }
    exit 1
}
";
        }

        private static string QuotePowerShellArgument(string value)
        {
            return "\"" + (value ?? string.Empty)
                .Replace("\\", "\\")
                .Replace("\"", "\\\"") + "\"";
        }

        private static string ReadString(
            IDictionary<string, object> source,
            string name)
        {
            if (source == null)
            {
                return null;
            }
            foreach (var pair in source)
            {
                if (string.Equals(
                    pair.Key,
                    name,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return pair.Value == null
                        ? null
                        : Convert.ToString(
                            pair.Value,
                            CultureInfo.InvariantCulture);
                }
            }
            return null;
        }

        private static string ReadEnvironment(
            string name,
            string fallback)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }
    }
}
