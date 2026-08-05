using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class CockpitCatalogItem
    {
        internal string Identifier { get; set; }
        internal string DisplayName { get; set; }
        internal string Version { get; set; }
        internal string Type { get; set; }
        internal string FileName { get; set; }
        internal string UploadedAt { get; set; }
        internal string[] Tags { get; set; }
        internal string[] Versions { get; set; }
        internal string Description { get; set; }
        internal string Author { get; set; }
        internal string ArticleNumber { get; set; }
        internal string DocumentationUrl { get; set; }
        internal string ReleaseNotes { get; set; }
        internal string ChecksumSha256 { get; set; }
        internal Dictionary<string, string> FileNamesByVersion { get; private set; }
        internal List<CockpitDependencyInfo> Dependencies { get; private set; }

        internal CockpitCatalogItem()
        {
            Tags = new string[0];
            Versions = new string[0];
            FileNamesByVersion = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            Dependencies = new List<CockpitDependencyInfo>();
        }
    }

    internal sealed class CockpitDependencyInfo
    {
        internal string Identifier { get; set; }
        internal string Type { get; set; }
        internal string VersionRange { get; set; }
        internal bool IsSupported { get; set; }

        public override string ToString()
        {
            return (Identifier ?? "未知依赖") + " · " +
                (VersionRange ?? "未声明版本范围") +
                (IsSupported ? string.Empty : " · 不支持");
        }
    }

    internal sealed class CockpitDetailsCacheDocument
    {
        public string Format { get; set; }
        public string SavedUtc { get; set; }
        public CockpitDetailsCacheItem Item { get; set; }
    }

    internal sealed class CockpitDetailsCacheItem
    {
        public string Identifier { get; set; }
        public string DisplayName { get; set; }
        public string Version { get; set; }
        public string Type { get; set; }
        public string FileName { get; set; }
        public string UploadedAt { get; set; }
        public string[] Tags { get; set; }
        public string[] Versions { get; set; }
        public string Description { get; set; }
        public string Author { get; set; }
        public string ArticleNumber { get; set; }
        public string DocumentationUrl { get; set; }
        public string ReleaseNotes { get; set; }
        public string ChecksumSha256 { get; set; }
        public Dictionary<string, string> FileNamesByVersion { get; set; }
        public List<CockpitDetailsCacheDependency> Dependencies { get; set; }
    }

    internal sealed class CockpitDetailsCacheDependency
    {
        public string Identifier { get; set; }
        public string Type { get; set; }
        public string VersionRange { get; set; }
        public bool IsSupported { get; set; }
    }

    internal sealed class CockpitDownloadedItem
    {
        internal string Identifier { get; set; }
        internal string Name { get; set; }
        internal string Version { get; set; }
        internal string TargetFilePath { get; set; }
        internal string Sha256 { get; set; }
    }

    internal sealed class CockpitCatalogSnapshot
    {
        internal bool ServiceAvailable { get; set; }
        internal bool LoggedIn { get; set; }
        internal bool CatalogAvailable { get; set; }
        internal bool UsedCachedIndex { get; set; }
        internal string CatalogSource { get; set; }
        internal string CatalogUpdatedAt { get; set; }
        internal string Message { get; set; }
        internal List<CockpitCatalogItem> Items { get; private set; }
        internal List<CockpitDownloadedItem> DownloadedItems { get; private set; }

        internal CockpitCatalogSnapshot()
        {
            Items = new List<CockpitCatalogItem>();
            DownloadedItems = new List<CockpitDownloadedItem>();
        }
    }

    internal sealed class CockpitDownloadSelection
    {
        internal string Identifier { get; set; }
        internal string DisplayName { get; set; }
        internal string Version { get; set; }
        internal string Type { get; set; }
        internal string FileName { get; set; }
        internal string[] Tags { get; set; }
    }

    internal sealed class CockpitDownloadItemResult
    {
        internal string Identifier { get; set; }
        internal string DisplayName { get; set; }
        internal string Version { get; set; }
        internal string Type { get; set; }
        internal string TargetFilePath { get; set; }
        internal string Sha256 { get; set; }
        internal string EmbeddedName { get; set; }
        internal bool Success { get; set; }
        internal bool FileExists { get; set; }
        internal bool HashVerified { get; set; }
        internal bool EmbeddedVersionVerified { get; set; }
        internal bool ProgressCompleted { get; set; }
        internal bool ProgressFallbackUsed { get; set; }
        internal bool Cancelled { get; set; }
        internal string FailureStage { get; set; }
        internal string Message { get; set; }
    }

    internal sealed class CockpitBatchDownloadResult
    {
        internal bool Success { get; set; }
        internal bool Cancelled { get; set; }
        internal int Completed { get; set; }
        internal int Failed { get; set; }
        internal List<CockpitDownloadItemResult> Items { get; private set; }

        internal CockpitBatchDownloadResult()
        {
            Items = new List<CockpitDownloadItemResult>();
        }
    }

    internal sealed class CockpitServiceStartAttempt
    {
        internal bool Success { get; private set; }
        internal bool ServiceStarted { get; private set; }
        internal bool HiddenStart { get; private set; }
        internal bool CockpitUiStarted { get; private set; }
        internal string Error { get; private set; }

        internal static CockpitServiceStartAttempt ReadyToWait(
            bool serviceStarted,
            bool hiddenStart,
            bool cockpitUiStarted)
        {
            return new CockpitServiceStartAttempt
            {
                Success = true,
                ServiceStarted = serviceStarted,
                HiddenStart = hiddenStart,
                CockpitUiStarted = cockpitUiStarted,
            };
        }

        internal static CockpitServiceStartAttempt Fail(string error)
        {
            return new CockpitServiceStartAttempt
            {
                Success = false,
                Error = error,
            };
        }
    }

    internal sealed class CockpitServiceReadinessOutcome
    {
        internal bool Ready { get; set; }
        internal bool ServiceStarted { get; set; }
        internal bool HiddenStart { get; set; }
        internal bool CockpitUiStarted { get; set; }
        internal bool PostAllowed { get; set; }
        internal string Error { get; set; }
    }

    internal static class CockpitServiceReadinessPolicy
    {
        internal static CockpitServiceReadinessOutcome Ensure(
            Func<bool> probe,
            Func<CockpitServiceStartAttempt> startService,
            Action wait,
            int maximumAttempts,
            string timeoutError)
        {
            if (probe == null)
            {
                throw new ArgumentNullException("probe");
            }
            if (startService == null)
            {
                throw new ArgumentNullException("startService");
            }
            if (wait == null)
            {
                throw new ArgumentNullException("wait");
            }
            if (maximumAttempts < 1)
            {
                throw new ArgumentOutOfRangeException("maximumAttempts");
            }

            if (probe())
            {
                return new CockpitServiceReadinessOutcome
                {
                    Ready = true,
                    PostAllowed = true,
                };
            }

            CockpitServiceStartAttempt start;
            try
            {
                start = startService();
            }
            catch (Exception ex)
            {
                start = CockpitServiceStartAttempt.Fail(
                    "Cockpit 后台服务启动失败：" + ex.Message);
            }
            if (start == null || !start.Success)
            {
                return new CockpitServiceReadinessOutcome
                {
                    Error = start == null
                        ? "Cockpit 后台服务启动没有返回结果。"
                        : start.Error,
                };
            }

            for (var attempt = 0; attempt < maximumAttempts; attempt++)
            {
                if (probe())
                {
                    return new CockpitServiceReadinessOutcome
                    {
                        Ready = true,
                        ServiceStarted = start.ServiceStarted,
                        HiddenStart = start.HiddenStart,
                        CockpitUiStarted = start.CockpitUiStarted,
                        PostAllowed = true,
                    };
                }
                if (attempt + 1 < maximumAttempts)
                {
                    wait();
                }
            }

            return new CockpitServiceReadinessOutcome
            {
                ServiceStarted = start.ServiceStarted,
                HiddenStart = start.HiddenStart,
                CockpitUiStarted = start.CockpitUiStarted,
                Error = timeoutError,
            };
        }
    }

    internal sealed partial class ToolboxService
    {
        private const string CockpitDetailsCacheFormat =
            "IiqWorksToolbox.CockpitDetails/1";
        private static readonly object CockpitServiceStartGate = new object();

        internal OperationResult OpenCockpitLogin()
        {
            try
            {
                bool serviceStarted;
                string serviceError;
                if (!EnsureCockpitBackgroundService(
                        out serviceStarted,
                        out serviceError))
                {
                    return RecordCockpitLoginResult(
                        "start-background-service",
                        OperationResult.Fail(serviceError));
                }

                bool loggedIn;
                if (!TryReadCockpitLoginState(out loggedIn))
                {
                    return RecordCockpitLoginResult(
                        "check-login-state",
                        OperationResult.Fail(
                            "Cockpit 后台服务已启动，但登录接口仍未就绪。" +
                            "请稍后刷新；如持续失败，可手动打开 Cockpit 1.4 检查。"));
                }
                if (loggedIn)
                {
                    return RecordCockpitLoginResult(
                        "reuse-login-session",
                        OperationResult.Ok(
                            "Cockpit 后台服务已登录，无需重复登录；" +
                            "正在读取在线目录。",
                            null));
                }

                var payload = GetCockpitJson(
                    GetCockpitApiRoot() + "/Login/getLoginUrl",
                    5000);
                var candidate = payload as string ??
                    ReadString(
                        AsMap(payload),
                        "loginUrl",
                        "url",
                        "result");
                Uri trustedUri;
                if (!IsTrustedKukaLoginUrl(candidate, out trustedUri))
                {
                    return RecordCockpitLoginResult(
                        "resolve-official-login",
                        OperationResult.Fail(
                            "Cockpit 后台服务未返回可信的 KUKA 官方登录地址。" +
                            "为保护账号，工具箱没有打开任何网页。"));
                }
                Process.Start(new ProcessStartInfo
                {
                    FileName = trustedUri.AbsoluteUri,
                    UseShellExecute = true,
                });
                return RecordCockpitLoginResult(
                    serviceStarted
                        ? "start-service-and-open-official-login"
                        : "open-official-login",
                    OperationResult.Ok(
                        (serviceStarted
                            ? "已隐藏启动 Cockpit 后台服务，并"
                            : "Cockpit 后台服务已就绪，") +
                        "在默认浏览器打开其提供的 KUKA 官方授权页。" +
                        "完成后返回工具箱并刷新在线目录。",
                        null));
            }
            catch (Exception ex)
            {
                return RecordCockpitLoginResult(
                    "open-login",
                    OperationResult.Fail(
                        "无法启动 Cockpit 登录流程：" + ex.Message));
            }
        }

        private bool EnsureCockpitBackgroundService(
            out bool serviceStarted,
            out string error)
        {
            lock (CockpitServiceStartGate)
            {
                var outcome = CockpitServiceReadinessPolicy.Ensure(
                    delegate
                    {
                        bool loggedIn;
                        return TryReadCockpitLoginState(out loggedIn);
                    },
                    delegate
                    {
                        if (!paths.CockpitFeatureAvailable)
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "未安装 iiQWorks.Cockpit 1.4，" +
                                "后台仓库接口不可用。");
                        }
                        if (string.Equals(
                                Environment.GetEnvironmentVariable(
                                    "IIQWORKS_TOOLBOX_DISABLE_COCKPIT_AUTOSTART"),
                                "1",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "Cockpit 后台服务不可用，且当前已禁用自动启动。");
                        }

                        var running = Process.GetProcessesByName(
                            "Kuka.Cockpit.Service");
                        try
                        {
                            var activeProcessFound = false;
                            foreach (var process in running)
                            {
                                try
                                {
                                    activeProcessFound = !process.HasExited &&
                                        process.Threads.Count > 0;
                                }
                                catch
                                {
                                    activeProcessFound = false;
                                }
                                if (activeProcessFound)
                                {
                                    break;
                                }
                            }
                            if (activeProcessFound)
                            {
                                return CockpitServiceStartAttempt.ReadyToWait(
                                    false,
                                    true,
                                    false);
                            }
                        }
                        finally
                        {
                            foreach (var process in running)
                            {
                                process.Dispose();
                            }
                        }

                        var executable = paths.CockpitServicePath;
                        if (string.IsNullOrWhiteSpace(executable) ||
                            !File.Exists(executable))
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "未找到 Cockpit 后台服务。" +
                                "请在“路径设置”中选择 Kuka.Cockpit.Service.exe。");
                        }
                        if (!string.Equals(
                                Path.GetFileName(executable),
                                "Kuka.Cockpit.Service.exe",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "Cockpit 后台服务路径不是 " +
                                "Kuka.Cockpit.Service.exe，已拒绝启动。");
                        }

                        var version = FileVersionInfo.GetVersionInfo(executable);
                        if (!string.Equals(
                                version.ProductName,
                                "iiQWorks.Cockpit",
                                StringComparison.OrdinalIgnoreCase) ||
                            string.IsNullOrWhiteSpace(version.CompanyName) ||
                            !version.CompanyName.StartsWith(
                                "KUKA",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "Cockpit 后台服务身份校验失败，已拒绝启动。");
                        }

                        var started = Process.Start(new ProcessStartInfo
                        {
                            FileName = executable,
                            WorkingDirectory = Path.GetDirectoryName(executable),
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            WindowStyle = ProcessWindowStyle.Hidden,
                        });
                        if (started == null)
                        {
                            return CockpitServiceStartAttempt.Fail(
                                "Cockpit 后台服务启动没有返回进程。");
                        }
                        started.Dispose();
                        return CockpitServiceStartAttempt.ReadyToWait(
                            true,
                            true,
                            false);
                    },
                    delegate { Thread.Sleep(250); },
                    80,
                    "Cockpit 后台服务未在 20 秒内就绪。" +
                        "请检查 Cockpit 安装或工具箱日志；" +
                        "工具箱没有启动 Cockpit 主界面。");
                serviceStarted = outcome.ServiceStarted;
                error = outcome.Error;
                return outcome.Ready;
            }
        }

        private bool TryReadCockpitLoginState(out bool loggedIn)
        {
            loggedIn = false;
            try
            {
                var payload = GetCockpitJson(
                    GetCockpitApiRoot() + "/Login/loggedin",
                    1000);
                loggedIn = ReadLoggedIn(payload);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static OperationResult RecordCockpitLoginResult(
            string action,
            OperationResult result)
        {
            ToolboxAuditLog.Record(
                "cockpit",
                action,
                result,
                null);
            return result;
        }

        private static bool IsTrustedKukaLoginUrl(
            string value,
            out Uri uri)
        {
            uri = null;
            Uri candidate;
            if (!Uri.TryCreate(value, UriKind.Absolute, out candidate) ||
                !string.Equals(
                    candidate.Scheme,
                    Uri.UriSchemeHttps,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            var host = candidate.Host ?? string.Empty;
            if (!string.Equals(
                    host,
                    "kuka.com",
                    StringComparison.OrdinalIgnoreCase) &&
                !host.EndsWith(
                    ".kuka.com",
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            uri = candidate;
            return true;
        }

        internal CockpitCatalogSnapshot ReadCockpitCatalog()
        {
            var snapshot = new CockpitCatalogSnapshot();
            try
            {
                bool serviceStarted;
                string serviceError;
                if (!EnsureCockpitBackgroundService(
                        out serviceStarted,
                        out serviceError))
                {
                    snapshot.ServiceAvailable = false;
                    string cachePath;
                    DateTime cacheUpdatedAt;
                    List<CockpitCatalogItem> cachedCatalog;
                    if (TryReadOfficialCockpitIndex(
                            out cachedCatalog,
                            out cachePath,
                            out cacheUpdatedAt))
                    {
                        snapshot.Items.AddRange(
                            ConsolidateCatalogItems(cachedCatalog));
                        snapshot.CatalogAvailable = snapshot.Items.Count > 0;
                        snapshot.UsedCachedIndex = snapshot.CatalogAvailable;
                        snapshot.CatalogSource = snapshot.CatalogAvailable
                            ? "official-index-cache"
                            : null;
                        snapshot.CatalogUpdatedAt = snapshot.CatalogAvailable
                            ? cacheUpdatedAt.ToString("yyyy-MM-dd HH:mm:ss")
                            : null;
                    }
                    snapshot.Message = snapshot.CatalogAvailable
                        ? serviceError + " 已从 Cockpit 官方索引缓存读取 " +
                          snapshot.Items.Count + " 个软件包" +
                          "（缓存更新：" + snapshot.CatalogUpdatedAt + "）。" +
                          "目录可以浏览，类型和精确版本可离线筛选；" +
                          "已读取过的完整详情也会保留在本地缓存。" +
                          "下载前仍需完成 Cockpit 授权。"
                        : serviceError;
                    return snapshot;
                }

                var loginPayload = GetCockpitJson(
                    GetCockpitApiRoot() + "/Login/loggedin");
                snapshot.ServiceAvailable = true;
                snapshot.LoggedIn = ReadLoggedIn(loginPayload);

                string liveIndexError = null;
                var rawCatalog = new List<CockpitCatalogItem>();
                if (snapshot.LoggedIn)
                {
                    try
                    {
                        rawCatalog.AddRange(ParseCatalogPayload(
                            UnwrapCockpitResult(GetCockpitJson(
                                GetCockpitRepositoryBase() + "/GetIndex"))));
                        if (rawCatalog.Count == 0)
                        {
                            liveIndexError = "在线目录接口返回空结果";
                        }
                    }
                    catch (WebException ex)
                    {
                        liveIndexError =
                            "在线目录接口返回 " + DescribeWebException(ex);
                    }
                }
                else
                {
                    liveIndexError =
                        "Cockpit 本地后台尚未登录";
                }

                if (rawCatalog.Count == 0)
                {
                    string cachePath;
                    DateTime cacheUpdatedAt;
                    List<CockpitCatalogItem> cachedCatalog;
                    if (TryReadOfficialCockpitIndex(
                            out cachedCatalog,
                            out cachePath,
                            out cacheUpdatedAt))
                    {
                        rawCatalog.AddRange(cachedCatalog);
                        snapshot.UsedCachedIndex = true;
                        snapshot.CatalogSource = "official-index-cache";
                        snapshot.CatalogUpdatedAt =
                            cacheUpdatedAt.ToString("yyyy-MM-dd HH:mm:ss");
                    }
                }
                else
                {
                    snapshot.CatalogSource = "live";
                    snapshot.CatalogUpdatedAt =
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                }

                snapshot.Items.AddRange(
                    ConsolidateCatalogItems(rawCatalog));
                snapshot.CatalogAvailable = snapshot.Items.Count > 0;

                string downloadedError = null;
                try
                {
                    var downloadedPayload = UnwrapCockpitResult(
                        GetCockpitJson(
                            GetCockpitRepositoryBase() +
                            "/GetDownloadedItems"));
                    foreach (var value in AsList(downloadedPayload))
                    {
                        var item = ParseDownloadedItem(AsMap(value));
                        if (item != null)
                        {
                            snapshot.DownloadedItems.Add(item);
                        }
                    }
                }
                catch (WebException ex)
                {
                    downloadedError =
                        "本地下载记录读取失败：" + DescribeWebException(ex);
                }

                if (!snapshot.CatalogAvailable)
                {
                    snapshot.Message = snapshot.LoggedIn
                        ? "Cockpit 已登录，但" +
                          (liveIndexError ?? "在线目录没有返回可用内容") +
                          "，且未找到可用的 Cockpit 官方索引缓存。" +
                          "这不是“0 个软件包”；请先在 Cockpit 软件仓库刷新一次后重试。"
                        : (serviceStarted
                            ? "Cockpit 后台服务已静默启动，但尚未登录；"
                            : "Cockpit 后台服务已连接，但尚未登录；") +
                          "同时未找到可用的 Cockpit 官方索引缓存。" +
                          "这不是“0 个软件包”；请点击“浏览器授权”，" +
                          "或先在 Cockpit 软件仓库刷新一次后重试。";
                }
                else if (snapshot.UsedCachedIndex)
                {
                    snapshot.Message =
                        (snapshot.LoggedIn
                            ? "Cockpit 已登录；" +
                              (liveIndexError ?? "实时目录暂不可用") + "，"
                            : (serviceStarted
                                ? "Cockpit 后台服务已静默启动，但尚未登录；"
                                : "Cockpit 后台服务已连接，但尚未登录；")) +
                        "已从 Cockpit 官方索引缓存读取 " +
                        snapshot.Items.Count + " 个软件包" +
                        "（缓存更新：" + snapshot.CatalogUpdatedAt + "），" +
                        snapshot.DownloadedItems.Count + " 个本地下载记录。";
                    if (!snapshot.LoggedIn)
                    {
                        snapshot.Message +=
                            " 目录可以浏览，类型和精确版本可离线筛选；" +
                            "已读取过的完整详情也会保留在本地缓存。" +
                            "下载前请点击“浏览器授权”。";
                    }
                }
                else
                {
                    snapshot.Message =
                        "Cockpit 已登录；已读取 " + snapshot.Items.Count +
                        " 个在线软件包，" + snapshot.DownloadedItems.Count +
                        " 个本地下载记录。";
                }
                if (!string.IsNullOrWhiteSpace(downloadedError))
                {
                    snapshot.Message += " " + downloadedError + "。";
                }
                return snapshot;
            }
            catch (WebException)
            {
                snapshot.ServiceAvailable = false;
                snapshot.LoggedIn = false;
                snapshot.Message =
                    "Cockpit 后台服务未运行或尚未就绪。" +
                    "点击“启动并登录”后，工具箱会隐藏启动服务；" +
                    "不会打开 Cockpit 主界面。";
                return snapshot;
            }
            catch (Exception ex)
            {
                snapshot.Message = "读取 Cockpit 软件仓库失败：" + ex.Message;
                return snapshot;
            }
        }

        internal CockpitCatalogItem ReadCockpitPackageDetails(
            CockpitCatalogItem item,
            string version)
        {
            if (item == null)
            {
                throw new ArgumentNullException("item");
            }

            var selectedVersion = string.IsNullOrWhiteSpace(version)
                ? item.Version
                : version.Trim();
            var url = GetCockpitRepositoryBase() +
                "/ItemDetails?name=" + Uri.EscapeDataString(
                    item.DisplayName ?? item.Identifier ?? string.Empty) +
                "&version=" + Uri.EscapeDataString(selectedVersion ?? string.Empty) +
                "&id=" + Uri.EscapeDataString(item.Identifier ?? string.Empty);
            IDictionary<string, object> payload;
            try
            {
                payload = AsMap(UnwrapCockpitResult(GetCockpitJson(url)));
            }
            catch (WebException ex)
            {
                CockpitCatalogItem cached;
                if (TryReadToolboxCockpitPackageDetails(
                        item,
                        selectedVersion,
                        out cached))
                {
                    return cached;
                }
                if (TryReadCachedCockpitPackageDetails(
                        item,
                        selectedVersion,
                        out cached))
                {
                    return cached;
                }
                throw new InvalidOperationException(
                    "Cockpit 详细信息接口不可用（" +
                    DescribeWebException(ex) +
                    "），官方索引缓存中也没有该精确版本。",
                    ex);
            }
            var result = ParseCatalogItem(payload) ?? new CockpitCatalogItem();
            MergeCatalogItem(result, item);
            result.Version = selectedVersion;
            var dependencies = new List<CockpitDependencyInfo>();
            AddDistinctDependencies(dependencies, result.Dependencies);
            AddDistinctDependencies(
                dependencies,
                ParseDependencies(GetValue(
                    payload,
                    "Dependencies",
                    "Requirements",
                    "RequiredSoftware")));

            object originalValue;
            if (TryGet(payload, "OriginalResult", out originalValue))
            {
                var original = AsMap(originalValue);
                AddDistinctDependencies(
                    dependencies,
                    ParseDependencies(GetValue(
                        original,
                        "Dependencies",
                        "Requirements",
                        "RequiredSoftware")));
                object latestValue;
                if (TryGet(original, "Latest", out latestValue))
                {
                    var latest = AsMap(latestValue);
                    MergeCatalogItem(result, ParseCatalogItem(latest));
                    AddDistinctDependencies(
                        dependencies,
                        ParseDependencies(GetValue(
                            latest,
                            "Dependencies",
                            "Requirements",
                            "RequiredSoftware")));
                }
                MergeCatalogItem(result, ParseCatalogItem(original));
            }
            result.Dependencies.Clear();
            result.Dependencies.AddRange(dependencies);
            TryWriteToolboxCockpitPackageDetails(result);
            return result;
        }

        private static void AddDistinctDependencies(
            ICollection<CockpitDependencyInfo> target,
            IEnumerable<CockpitDependencyInfo> source)
        {
            foreach (var dependency in source ??
                Enumerable.Empty<CockpitDependencyInfo>())
            {
                if (dependency == null)
                {
                    continue;
                }
                var exists = target.Any(existing =>
                    string.Equals(
                        existing.Identifier,
                        dependency.Identifier,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        existing.Type,
                        dependency.Type,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        existing.VersionRange,
                        dependency.VersionRange,
                        StringComparison.OrdinalIgnoreCase) &&
                    existing.IsSupported == dependency.IsSupported);
                if (!exists)
                {
                    target.Add(dependency);
                }
            }
        }

        private static bool TryReadToolboxCockpitPackageDetails(
            CockpitCatalogItem item,
            string selectedVersion,
            out CockpitCatalogItem result)
        {
            result = null;
            try
            {
                var path = GetCockpitDetailsCachePath(
                    item.Identifier ?? item.DisplayName,
                    selectedVersion);
                if (!File.Exists(path))
                {
                    return false;
                }
                var file = new FileInfo(path);
                if (file.Length <= 0 || file.Length > 4L * 1024L * 1024L)
                {
                    return false;
                }
                var document = new JavaScriptSerializer
                {
                    MaxJsonLength = 8 * 1024 * 1024,
                }.Deserialize<CockpitDetailsCacheDocument>(
                    File.ReadAllText(path, Encoding.UTF8));
                if (document == null ||
                    !string.Equals(
                        document.Format,
                        CockpitDetailsCacheFormat,
                        StringComparison.Ordinal) ||
                    document.Item == null ||
                    !string.Equals(
                        document.Item.Version,
                        selectedVersion,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                var cached = FromCockpitDetailsCache(document.Item);
                if (!string.IsNullOrWhiteSpace(item.Identifier) &&
                    !string.Equals(
                        cached.Identifier,
                        item.Identifier,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                MergeCatalogItem(cached, item);
                cached.Version = selectedVersion;
                result = cached;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void TryWriteToolboxCockpitPackageDetails(
            CockpitCatalogItem item)
        {
            if (item == null ||
                string.IsNullOrWhiteSpace(item.Version) ||
                (string.IsNullOrWhiteSpace(item.Description) &&
                 string.IsNullOrWhiteSpace(item.DocumentationUrl) &&
                 string.IsNullOrWhiteSpace(item.ReleaseNotes) &&
                 string.IsNullOrWhiteSpace(item.Author) &&
                 string.IsNullOrWhiteSpace(item.ArticleNumber) &&
                 item.Dependencies.Count == 0))
            {
                return;
            }
            string temporary = null;
            try
            {
                var path = GetCockpitDetailsCachePath(
                    item.Identifier ?? item.DisplayName,
                    item.Version);
                var root = Path.GetDirectoryName(path);
                Directory.CreateDirectory(root);
                temporary = Path.Combine(
                    root,
                    Guid.NewGuid().ToString("N") + ".tmp");
                var document = new CockpitDetailsCacheDocument
                {
                    Format = CockpitDetailsCacheFormat,
                    SavedUtc = DateTime.UtcNow.ToString("o"),
                    Item = ToCockpitDetailsCache(item),
                };
                var json = new JavaScriptSerializer
                {
                    MaxJsonLength = 8 * 1024 * 1024,
                }.Serialize(document);
                File.WriteAllText(
                    temporary,
                    json,
                    new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }
                temporary = null;
            }
            catch
            {
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private static string GetCockpitDetailsCachePath(
            string identifier,
            string version)
        {
            var configured = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_DETAILS_CACHE_ROOT");
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "IiqWorksToolbox",
                    "Cockpit",
                    "PackageDetails")
                : Environment.ExpandEnvironmentVariables(configured.Trim());
            var identity = (identifier ?? string.Empty).Trim() + "|" +
                (version ?? string.Empty).Trim();
            byte[] digest;
            using (var sha256 = SHA256.Create())
            {
                digest = sha256.ComputeHash(Encoding.UTF8.GetBytes(identity));
            }
            var fileName = BitConverter.ToString(digest)
                .Replace("-", string.Empty)
                .ToLowerInvariant() + ".json";
            return Path.Combine(Path.GetFullPath(root), fileName);
        }

        private static CockpitDetailsCacheItem ToCockpitDetailsCache(
            CockpitCatalogItem item)
        {
            return new CockpitDetailsCacheItem
            {
                Identifier = item.Identifier,
                DisplayName = item.DisplayName,
                Version = item.Version,
                Type = item.Type,
                FileName = item.FileName,
                UploadedAt = item.UploadedAt,
                Tags = item.Tags ?? new string[0],
                Versions = item.Versions ?? new string[0],
                Description = item.Description,
                Author = item.Author,
                ArticleNumber = item.ArticleNumber,
                DocumentationUrl = item.DocumentationUrl,
                ReleaseNotes = item.ReleaseNotes,
                ChecksumSha256 = item.ChecksumSha256,
                FileNamesByVersion =
                    new Dictionary<string, string>(
                        item.FileNamesByVersion,
                        StringComparer.OrdinalIgnoreCase),
                Dependencies = item.Dependencies.Select(dependency =>
                    new CockpitDetailsCacheDependency
                    {
                        Identifier = dependency.Identifier,
                        Type = dependency.Type,
                        VersionRange = dependency.VersionRange,
                        IsSupported = dependency.IsSupported,
                    }).ToList(),
            };
        }

        private static CockpitCatalogItem FromCockpitDetailsCache(
            CockpitDetailsCacheItem source)
        {
            var result = new CockpitCatalogItem
            {
                Identifier = source.Identifier,
                DisplayName = source.DisplayName,
                Version = source.Version,
                Type = source.Type,
                FileName = source.FileName,
                UploadedAt = source.UploadedAt,
                Tags = source.Tags ?? new string[0],
                Versions = source.Versions ?? new string[0],
                Description = source.Description,
                Author = source.Author,
                ArticleNumber = source.ArticleNumber,
                DocumentationUrl = source.DocumentationUrl,
                ReleaseNotes = source.ReleaseNotes,
                ChecksumSha256 = source.ChecksumSha256,
            };
            foreach (var pair in source.FileNamesByVersion ??
                new Dictionary<string, string>())
            {
                result.FileNamesByVersion[pair.Key] = pair.Value;
            }
            foreach (var dependency in source.Dependencies ??
                new List<CockpitDetailsCacheDependency>())
            {
                result.Dependencies.Add(new CockpitDependencyInfo
                {
                    Identifier = dependency.Identifier,
                    Type = dependency.Type,
                    VersionRange = dependency.VersionRange,
                    IsSupported = dependency.IsSupported,
                });
            }
            return result;
        }

        private bool TryReadCachedCockpitPackageDetails(
            CockpitCatalogItem item,
            string selectedVersion,
            out CockpitCatalogItem result)
        {
            result = null;
            List<CockpitCatalogItem> cachedCatalog;
            string ignoredPath;
            DateTime ignoredUpdatedAt;
            if (!TryReadOfficialCockpitIndex(
                    out cachedCatalog,
                    out ignoredPath,
                    out ignoredUpdatedAt))
            {
                return false;
            }

            var cached = cachedCatalog.FirstOrDefault(candidate =>
                string.Equals(
                    candidate.Identifier,
                    item.Identifier,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    candidate.Version,
                    selectedVersion,
                    StringComparison.OrdinalIgnoreCase)) ??
                cachedCatalog.FirstOrDefault(candidate =>
                    string.Equals(
                        candidate.DisplayName,
                        item.DisplayName,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        candidate.Version,
                        selectedVersion,
                        StringComparison.OrdinalIgnoreCase));
            if (cached == null)
            {
                return false;
            }

            MergeCatalogItem(cached, item);
            cached.Version = selectedVersion;
            cached.Versions = (item.Versions ?? new string[0])
                .Concat(new[] { selectedVersion })
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            foreach (var pair in item.FileNamesByVersion)
            {
                if (!cached.FileNamesByVersion.ContainsKey(pair.Key))
                {
                    cached.FileNamesByVersion[pair.Key] = pair.Value;
                }
            }
            result = cached;
            return true;
        }

        private static List<CockpitCatalogItem> ParseCatalogPayload(
            object payload)
        {
            var items = new List<CockpitCatalogItem>();
            foreach (var value in AsList(UnwrapCockpitResult(payload)))
            {
                var item = ParseCatalogItem(AsMap(value));
                if (item != null)
                {
                    items.Add(item);
                }
            }
            return items;
        }

        private static List<CockpitCatalogItem> ConsolidateCatalogItems(
            IEnumerable<CockpitCatalogItem> source)
        {
            var groups = new Dictionary<string, List<CockpitCatalogItem>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var item in (source ??
                Enumerable.Empty<CockpitCatalogItem>())
                .Where(value => value != null))
            {
                var identity = !string.IsNullOrWhiteSpace(item.Identifier)
                    ? item.Identifier.Trim()
                    : (item.DisplayName ?? string.Empty).Trim();
                var key = identity + "|" + (item.Type ?? string.Empty);
                List<CockpitCatalogItem> group;
                if (!groups.TryGetValue(key, out group))
                {
                    group = new List<CockpitCatalogItem>();
                    groups[key] = group;
                }
                group.Add(item);
            }

            var result = new List<CockpitCatalogItem>();
            foreach (var group in groups.Values)
            {
                group.Sort((left, right) =>
                    CompareCatalogVersions(right.Version, left.Version));
                var latest = group[0];
                var versions = group
                    .SelectMany(item =>
                        (item.Versions ?? new string[0])
                        .Concat(new[] { item.Version }))
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                versions.Sort((left, right) =>
                    CompareCatalogVersions(right, left));
                latest.Versions = versions.ToArray();

                foreach (var item in group)
                {
                    if (!string.IsNullOrWhiteSpace(item.Version) &&
                        !string.IsNullOrWhiteSpace(item.FileName))
                    {
                        latest.FileNamesByVersion[item.Version] =
                            item.FileName;
                    }
                    foreach (var pair in item.FileNamesByVersion.ToArray())
                    {
                        latest.FileNamesByVersion[pair.Key] = pair.Value;
                    }
                }
                string latestFileName;
                if (!string.IsNullOrWhiteSpace(latest.Version) &&
                    latest.FileNamesByVersion.TryGetValue(
                        latest.Version,
                        out latestFileName))
                {
                    latest.FileName = latestFileName;
                }
                result.Add(latest);
            }

            result.Sort((left, right) =>
                string.Compare(
                    left.DisplayName,
                    right.DisplayName,
                    StringComparison.CurrentCultureIgnoreCase));
            return result;
        }

        private static int CompareCatalogVersions(string left, string right)
        {
            Version leftVersion;
            Version rightVersion;
            if (Version.TryParse(left ?? string.Empty, out leftVersion) &&
                Version.TryParse(right ?? string.Empty, out rightVersion))
            {
                return leftVersion.CompareTo(rightVersion);
            }
            return string.Compare(
                left,
                right,
                StringComparison.OrdinalIgnoreCase);
        }

        private static object UnwrapCockpitResult(object payload)
        {
            var current = payload;
            for (var depth = 0; depth < 4; depth++)
            {
                var map = AsMap(current);
                object nested;
                if (map.Count == 0 ||
                    !(TryGet(map, "result", out nested) ||
                      TryGet(map, "items", out nested) ||
                      TryGet(map, "data", out nested) ||
                      TryGet(map, "value", out nested)) ||
                    nested == null ||
                    ReferenceEquals(nested, current))
                {
                    break;
                }
                current = nested;
            }
            return current;
        }

        /// <summary>
        /// Builds the local, offline catalog without starting Cockpit or
        /// calling its REST API. The installable OptionPackages repository is
        /// combined with every Cockpit Downloads tree found on this machine.
        /// </summary>
        internal IList<LocalResourceInfo> ReadLocalResources(
            IEnumerable<RepositoryPackageInfo> repositoryPackages)
        {
            var resources = new Dictionary<string, LocalResourceInfo>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var package in repositoryPackages ??
                Enumerable.Empty<RepositoryPackageInfo>())
            {
                if (package == null)
                {
                    continue;
                }
                var resource = new LocalResourceInfo
                {
                    ResourceType = "kop",
                    Identifier = package.Name,
                    DisplayName = package.Name,
                    Version = package.Version,
                    LocalPath = !string.IsNullOrWhiteSpace(package.KopPath)
                        ? package.KopPath
                        : package.VersionRoot,
                    Sha256 = package.Sha256,
                    ControllerCompatibility =
                        package.ControllerCompatibility,
                    SimCompatibility = package.SimCompatibility,
                    Source = "option-packages",
                    IsInstallableKop =
                        string.IsNullOrWhiteSpace(package.Error) &&
                        !string.IsNullOrWhiteSpace(package.KopPath) &&
                        !string.IsNullOrWhiteSpace(package.Sha256),
                    IsLoadedByActiveProfile =
                        package.IsLoadedByActiveProfile,
                    Error = package.Error,
                };
                resource.ReferencedProfiles.AddRange(
                    package.ReferencedProfiles ?? new List<string>());
                AddPreferredLocalResource(resources, resource);
            }

            var officialCatalog = new List<CockpitCatalogItem>();
            string ignoredCachePath;
            DateTime ignoredCacheTime;
            TryReadOfficialCockpitIndex(
                out officialCatalog,
                out ignoredCachePath,
                out ignoredCacheTime);

            foreach (var downloadsRoot in FindCockpitDownloadsRoots())
            {
                ScanCockpitDownloadsRoot(
                    downloadsRoot,
                    officialCatalog,
                    resources);
            }

            foreach (var resource in resources.Values)
            {
                EnrichLocalResourceMetadata(resource, officialCatalog);
            }

            return resources.Values
                .OrderBy(item => item.DisplayName,
                    StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(item => item.ResourceType,
                    StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(item => ParseLocalCatalogVersion(
                    item.Version))
                .ThenByDescending(item => item.Version,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void EnrichLocalResourceMetadata(
            LocalResourceInfo resource,
            IEnumerable<CockpitCatalogItem> officialCatalog)
        {
            if (resource == null)
            {
                return;
            }
            var match = (officialCatalog ??
                    Enumerable.Empty<CockpitCatalogItem>())
                .Where(item => item != null && string.Equals(
                    item.Identifier,
                    resource.Identifier,
                    StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => string.Equals(
                    item.Version,
                    resource.Version,
                    StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(item => (item.Versions ?? new string[0])
                    .Contains(
                        resource.Version,
                        StringComparer.OrdinalIgnoreCase))
                .FirstOrDefault();
            if (match == null)
            {
                return;
            }

            CockpitCatalogItem detailed;
            if (TryReadToolboxCockpitPackageDetails(
                    match,
                    resource.Version,
                    out detailed) ||
                TryReadCachedCockpitPackageDetails(
                    match,
                    resource.Version,
                    out detailed))
            {
                match = detailed;
            }
            if (string.IsNullOrWhiteSpace(resource.Description))
            {
                resource.Description = match.Description;
            }
            if (string.IsNullOrWhiteSpace(resource.Author))
            {
                resource.Author = match.Author;
            }
        }

        internal string PreferredLocalResourceFolder()
        {
            return FindCockpitDownloadsRoots().FirstOrDefault() ??
                paths.RepositoryRoot;
        }

        private void ScanCockpitDownloadsRoot(
            string downloadsRoot,
            IList<CockpitCatalogItem> officialCatalog,
            IDictionary<string, LocalResourceInfo> resources)
        {
            string[] familyRoots;
            try
            {
                familyRoots = Directory.GetDirectories(downloadsRoot);
            }
            catch
            {
                return;
            }

            foreach (var familyRoot in familyRoots.OrderBy(
                value => value,
                StringComparer.OrdinalIgnoreCase))
            {
                string[] versionRoots;
                try
                {
                    versionRoots = Directory.GetDirectories(familyRoot);
                }
                catch
                {
                    continue;
                }

                var directoryIdentifier = Path.GetFileName(familyRoot);
                foreach (var versionRoot in versionRoots)
                {
                    var directoryVersion = Path.GetFileName(versionRoot);
                    if (string.IsNullOrWhiteSpace(directoryIdentifier) ||
                        string.IsNullOrWhiteSpace(directoryVersion))
                    {
                        continue;
                    }

                    string[] files;
                    try
                    {
                        files = Directory.GetFiles(
                            versionRoot,
                            "*",
                            SearchOption.TopDirectoryOnly);
                    }
                    catch
                    {
                        files = new string[0];
                    }

                    var catalogMatches = (officialCatalog ??
                        new List<CockpitCatalogItem>())
                        .Where(item => item != null &&
                            string.Equals(
                                item.Identifier,
                                directoryIdentifier,
                                StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(
                                item.Version,
                                directoryVersion,
                                StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    var catalogItem = catalogMatches.FirstOrDefault(item =>
                        FindExpectedLocalFile(files, item) != null) ??
                        catalogMatches.FirstOrDefault();
                    var selectedFile = FindExpectedLocalFile(
                        files,
                        catalogItem) ??
                        files.FirstOrDefault(IsRecognizedLocalPackageFile);
                    if (selectedFile == null &&
                        files.Length == 0 &&
                        !HasLocalResourceContent(versionRoot))
                    {
                        continue;
                    }

                    var resourceType = catalogItem == null
                        ? InferLocalResourceType(
                            selectedFile,
                            directoryIdentifier)
                        : catalogItem.Type;
                    var resource = new LocalResourceInfo
                    {
                        ResourceType = string.IsNullOrWhiteSpace(resourceType)
                            ? "unknown"
                            : resourceType,
                        Identifier = directoryIdentifier,
                        DisplayName = catalogItem == null ||
                            string.IsNullOrWhiteSpace(catalogItem.DisplayName)
                                ? directoryIdentifier
                                : catalogItem.DisplayName,
                        Version = directoryVersion,
                        LocalPath = selectedFile ?? versionRoot,
                        Source = "cockpit-downloads",
                        IsInstallableKop = false,
                    };

                    if (string.Equals(
                            NormalizeLocalResourceType(resource.ResourceType),
                            "kop",
                            StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(
                            Path.GetExtension(selectedFile ?? string.Empty),
                            ".kop",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        resource.ResourceType = "kop";
                        if (string.IsNullOrWhiteSpace(selectedFile))
                        {
                            resource.Error =
                                "Cockpit 下载目录中缺少 KOP 文件";
                        }
                        else
                        {
                            try
                            {
                                var manifest = ReadKopManifest(selectedFile);
                                resource.Identifier = manifest.Name;
                                resource.DisplayName = manifest.DisplayName;
                                resource.Version = manifest.Version;
                                resource.Sha256 = ComputeSha256(selectedFile);
                            }
                            catch (Exception ex)
                            {
                                resource.Error =
                                    "KOP 元数据无法读取：" + ex.Message;
                            }
                        }
                    }

                    AddPreferredLocalResource(resources, resource);
                }
            }
        }

        private static void AddPreferredLocalResource(
            IDictionary<string, LocalResourceInfo> resources,
            LocalResourceInfo candidate)
        {
            if (candidate == null ||
                string.IsNullOrWhiteSpace(candidate.Identifier) ||
                string.IsNullOrWhiteSpace(candidate.Version))
            {
                return;
            }
            var key = string.Join(
                "|",
                NormalizeLocalResourceType(candidate.ResourceType),
                candidate.Identifier.Trim().ToLowerInvariant(),
                candidate.Version.Trim().ToLowerInvariant());
            LocalResourceInfo existing;
            if (!resources.TryGetValue(key, out existing) ||
                (!existing.IsInstallableKop &&
                 candidate.IsInstallableKop))
            {
                resources[key] = candidate;
            }
        }

        private static string FindExpectedLocalFile(
            IEnumerable<string> files,
            CockpitCatalogItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.FileName))
            {
                return null;
            }
            var expectedName = Path.GetFileName(item.FileName);
            return (files ?? Enumerable.Empty<string>()).FirstOrDefault(file =>
                string.Equals(
                    Path.GetFileName(file),
                    expectedName,
                    StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsRecognizedLocalPackageFile(string path)
        {
            switch ((Path.GetExtension(path) ?? string.Empty).ToLowerInvariant())
            {
                case ".kop":
                case ".kip":
                case ".swu":
                case ".vcmx":
                case ".zip":
                case ".msi":
                case ".exe":
                case ".cab":
                case ".7z":
                case ".json":
                case ".xml":
                case ".yaml":
                case ".yml":
                    return true;
                default:
                    return false;
            }
        }

        private static bool HasLocalResourceContent(string directory)
        {
            try
            {
                return Directory.EnumerateFileSystemEntries(directory).Any();
            }
            catch
            {
                return false;
            }
        }

        private static string InferLocalResourceType(
            string path,
            string identifier)
        {
            switch ((Path.GetExtension(path ?? string.Empty) ??
                string.Empty).ToLowerInvariant())
            {
                case ".kop": return "kop";
                case ".kip": return "kip";
                case ".swu": return "swu";
                case ".vcmx": return "vcmx";
                case ".msi":
                case ".exe": return "application";
                case ".json":
                case ".xml":
                case ".yaml":
                case ".yml": return "devicedescription";
                case ".zip":
                    return (identifier ?? string.Empty).IndexOf(
                            "os",
                            StringComparison.OrdinalIgnoreCase) >= 0
                        ? "os"
                        : "bundle";
                default: return "unknown";
            }
        }

        private static string NormalizeLocalResourceType(string value)
        {
            return (value ?? string.Empty)
                .Trim()
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();
        }

        private static Version ParseLocalCatalogVersion(string value)
        {
            Version parsed;
            return Version.TryParse(value ?? string.Empty, out parsed)
                ? parsed
                : new Version(0, 0);
        }

        private static IList<string> FindCockpitDownloadsRoots()
        {
            var result = new List<string>();
            var configured = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_DOWNLOADS");
            foreach (var value in (configured ?? string.Empty).Split(
                new[] { Path.PathSeparator },
                StringSplitOptions.RemoveEmptyEntries))
            {
                AddCockpitDownloadsRoot(result, value);
            }

            if (result.Count == 0)
            {
                var localAppData = Environment.GetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_LOCALAPPDATA");
                if (string.IsNullOrWhiteSpace(localAppData))
                {
                    localAppData = Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData);
                }
                var localKuka = Path.Combine(localAppData, "KUKA");
                if (Directory.Exists(localKuka))
                {
                    try
                    {
                        foreach (var directory in Directory.GetDirectories(
                            localKuka,
                            "iiQWorks.Cockpit*",
                            SearchOption.TopDirectoryOnly))
                        {
                            AddCockpitDownloadsRoot(
                                result,
                                Path.Combine(directory, "Downloads"));
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return result
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(value => value,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void AddCockpitDownloadsRoot(
            ICollection<string> result,
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            try
            {
                var path = Path.GetFullPath(
                    Environment.ExpandEnvironmentVariables(value.Trim()));
                if (Directory.Exists(path))
                {
                    result.Add(path);
                }
            }
            catch
            {
            }
        }

        private static bool TryReadOfficialCockpitIndex(
            out List<CockpitCatalogItem> items,
            out string sourcePath,
            out DateTime updatedAt)
        {
            items = new List<CockpitCatalogItem>();
            sourcePath = null;
            updatedAt = DateTime.MinValue;
            var candidates = new List<string>();
            var configured = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE");
            foreach (var value in (configured ?? string.Empty).Split(
                new[] { Path.PathSeparator },
                StringSplitOptions.RemoveEmptyEntries))
            {
                AddCockpitIndexCandidates(candidates, value.Trim());
            }

            if (candidates.Count == 0)
            {
                var localKuka = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "KUKA");
                if (Directory.Exists(localKuka))
                {
                    try
                    {
                        foreach (var directory in
                            Directory.EnumerateDirectories(
                                localKuka,
                                "iiQWorks.Cockpit*",
                                SearchOption.TopDirectoryOnly))
                        {
                            AddCockpitIndexCandidates(
                                candidates,
                                Path.Combine(directory, "IndexCache"));
                        }
                    }
                    catch
                    {
                    }
                }
            }

            foreach (var path in candidates
                .Where(File.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(File.GetLastWriteTimeUtc))
            {
                try
                {
                    var file = new FileInfo(path);
                    if (file.Length <= 0 ||
                        file.Length > 64L * 1024L * 1024L)
                    {
                        continue;
                    }
                    var json = File.ReadAllText(path, Encoding.UTF8);
                    var payload = new JavaScriptSerializer
                    {
                        MaxJsonLength = int.MaxValue,
                    }.DeserializeObject(json);
                    var parsed = ParseCatalogPayload(payload);
                    if (parsed.Count == 0)
                    {
                        continue;
                    }
                    items = parsed;
                    sourcePath = path;
                    updatedAt = File.GetLastWriteTime(path);
                    return true;
                }
                catch
                {
                }
            }
            return false;
        }

        private static void AddCockpitIndexCandidates(
            ICollection<string> candidates,
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            try
            {
                var path = Path.GetFullPath(
                    Environment.ExpandEnvironmentVariables(value));
                if (File.Exists(path))
                {
                    candidates.Add(path);
                    return;
                }
                if (!Directory.Exists(path))
                {
                    return;
                }
                foreach (var file in Directory.EnumerateFiles(
                    path,
                    "SoftwareRepositoryIndex_*.json",
                    SearchOption.TopDirectoryOnly))
                {
                    candidates.Add(file);
                }
            }
            catch
            {
            }
        }

        internal CockpitBatchDownloadResult DownloadCockpitPackages(
            IEnumerable<CockpitDownloadSelection> selections,
            Action<CockpitDownloadItemResult, int, int> progress,
            CancellationToken cancellationToken)
        {
            var requested = (selections ?? Enumerable.Empty<CockpitDownloadSelection>())
                .Where(item => item != null)
                .ToList();
            var batch = new CockpitBatchDownloadResult();
            for (var index = 0; index < requested.Count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    batch.Cancelled = true;
                    break;
                }
                var result = DownloadCockpitPackageOfficial(
                    requested[index],
                    cancellationToken);
                batch.Items.Add(result);
                if (result.Cancelled)
                {
                    batch.Cancelled = true;
                }
                else if (result.Success)
                {
                    batch.Completed++;
                }
                else
                {
                    batch.Failed++;
                }
                if (progress != null)
                {
                    progress(result, index + 1, requested.Count);
                }
                if (batch.Cancelled)
                {
                    break;
                }
            }
            batch.Success = requested.Count > 0 &&
                !batch.Cancelled &&
                batch.Failed == 0 &&
                batch.Completed == requested.Count;
            return batch;
        }

        private string GetCockpitApiRoot()
        {
            var baseUrl = GetCockpitRepositoryBase();
            const string marker = "/SoftwareRepoItem";
            var index = baseUrl.LastIndexOf(
                marker,
                StringComparison.OrdinalIgnoreCase);
            return index >= 0 ? baseUrl.Substring(0, index) : baseUrl;
        }

        private string GetCockpitRepositoryBase()
        {
            return (paths.ResolveCockpitRestBase() ?? string.Empty)
                .TrimEnd('/');
        }

        private static CockpitCatalogItem ParseCatalogItem(
            IDictionary<string, object> source)
        {
            if (source == null || source.Count == 0)
            {
                return null;
            }
            var item = new CockpitCatalogItem
            {
                Identifier = ReadString(source, "Identifier", "Id", "id"),
                DisplayName = ReadString(
                    source,
                    "DisplayName",
                    "Name",
                    "name"),
                Version = ReadString(source, "Version", "version"),
                Type = ReadString(source, "Type", "ItemType", "itemType"),
                FileName = ReadString(source, "FileName", "fileName"),
                UploadedAt = ReadString(
                    source,
                    "UploadedAt",
                    "PublishedAt",
                    "ReleaseDate",
                    "UploadDate",
                    "PublicationDate"),
                Description = ReadString(
                    source,
                    "Description",
                    "ShortDescription",
                    "Summary",
                    "LongDescription",
                    "ProductDescription",
                    "DescriptionMarkdown"),
                Author = ReadString(source, "Author", "Publisher"),
                ArticleNumber = ReadString(
                    source,
                    "ArticleNumber",
                    "MaterialNumber"),
                DocumentationUrl = ReadString(
                    source,
                    "DocumentationUrl",
                    "DocumentationUri",
                    "DocumentationLink",
                    "Documentation",
                    "XpertLink",
                    "XpertUri"),
                ReleaseNotes = ReadString(
                    source,
                    "ReleaseNotes",
                    "VersionNotes",
                    "Changelog",
                    "ChangeLog",
                    "VersionDescription"),
                ChecksumSha256 = ReadString(
                    source,
                    "ChecksumSha256Hex",
                    "Sha256",
                    "sha256"),
            };
            item.Tags = ReadStrings(GetValue(source, "Tags"));
            var versions = ReadStrings(
                GetValue(source, "AvailableVersions", "Versions"));
            item.Versions = versions.Length > 0
                ? versions
                : string.IsNullOrWhiteSpace(item.Version)
                    ? new string[0]
                    : new[] { item.Version };
            if (!string.IsNullOrWhiteSpace(item.Version) &&
                !string.IsNullOrWhiteSpace(item.FileName))
            {
                item.FileNamesByVersion[item.Version] = item.FileName;
            }
            item.Dependencies.AddRange(ParseDependencies(GetValue(
                source,
                "Dependencies",
                "Requirements",
                "RequiredSoftware")));
            if (string.IsNullOrWhiteSpace(item.Identifier) &&
                string.IsNullOrWhiteSpace(item.DisplayName))
            {
                return null;
            }
            if (string.IsNullOrWhiteSpace(item.DisplayName))
            {
                item.DisplayName = item.Identifier;
            }
            return item;
        }

        private static CockpitDownloadedItem ParseDownloadedItem(
            IDictionary<string, object> source)
        {
            if (source == null || source.Count == 0)
            {
                return null;
            }
            return new CockpitDownloadedItem
            {
                Identifier = ReadString(source, "id", "Id", "identifier"),
                Name = ReadString(source, "name", "Name"),
                Version = ReadString(source, "version", "Version"),
                TargetFilePath = ReadString(
                    source,
                    "targetFilePath",
                    "TargetFilePath"),
                Sha256 = ReadString(source, "sha256", "Sha256"),
            };
        }

        private static IEnumerable<CockpitDependencyInfo> ParseDependencies(
            object value)
        {
            foreach (var dependencyValue in AsList(value))
            {
                var dependency = AsMap(dependencyValue);
                var versions = AsList(GetValue(dependency, "Versions"));
                if (versions.Count == 0)
                {
                    yield return new CockpitDependencyInfo
                    {
                        Identifier = ReadString(
                            dependency,
                            "Identifier",
                            "Name"),
                        Type = ReadString(dependency, "Type", "DependencyType"),
                        VersionRange = ReadString(
                            dependency,
                            "Version",
                            "VersionRange"),
                        IsSupported = true,
                    };
                    continue;
                }
                foreach (var versionValue in versions)
                {
                    var version = AsMap(versionValue);
                    yield return new CockpitDependencyInfo
                    {
                        Identifier = ReadString(
                            dependency,
                            "Identifier",
                            "Name"),
                        Type = ReadString(dependency, "Type", "DependencyType"),
                        VersionRange = ReadString(
                            version,
                            "Version",
                            "VersionRange"),
                        IsSupported = ReadBoolean(
                            version,
                            true,
                            "IsSupported"),
                    };
                }
            }
        }

        private static void MergeCatalogItem(
            CockpitCatalogItem target,
            CockpitCatalogItem source)
        {
            if (target == null || source == null)
            {
                return;
            }
            target.Identifier = FirstText(target.Identifier, source.Identifier);
            if (string.IsNullOrWhiteSpace(target.DisplayName) ||
                (string.Equals(
                     target.DisplayName,
                     target.Identifier,
                     StringComparison.OrdinalIgnoreCase) &&
                 !string.IsNullOrWhiteSpace(source.DisplayName) &&
                 !string.Equals(
                     source.DisplayName,
                     source.Identifier,
                     StringComparison.OrdinalIgnoreCase)))
            {
                target.DisplayName = source.DisplayName;
            }
            target.Version = FirstText(target.Version, source.Version);
            target.Type = FirstText(target.Type, source.Type);
            target.FileName = FirstText(target.FileName, source.FileName);
            target.UploadedAt = FirstText(target.UploadedAt, source.UploadedAt);
            target.Description = FirstText(target.Description, source.Description);
            target.Author = FirstText(target.Author, source.Author);
            target.ArticleNumber = FirstText(
                target.ArticleNumber,
                source.ArticleNumber);
            target.DocumentationUrl = FirstText(
                target.DocumentationUrl,
                source.DocumentationUrl);
            target.ReleaseNotes = FirstText(
                target.ReleaseNotes,
                source.ReleaseNotes);
            target.ChecksumSha256 = FirstText(
                target.ChecksumSha256,
                source.ChecksumSha256);
            if ((target.Tags == null || target.Tags.Length == 0) &&
                source.Tags != null)
            {
                target.Tags = source.Tags;
            }
            if ((target.Versions == null || target.Versions.Length == 0) &&
                source.Versions != null)
            {
                target.Versions = source.Versions;
            }
            if (target.Dependencies.Count == 0 &&
                source.Dependencies.Count > 0)
            {
                target.Dependencies.AddRange(source.Dependencies);
            }
            foreach (var pair in source.FileNamesByVersion)
            {
                if (!target.FileNamesByVersion.ContainsKey(pair.Key))
                {
                    target.FileNamesByVersion[pair.Key] = pair.Value;
                }
            }
        }

        private static string FirstText(string current, string fallback)
        {
            return string.IsNullOrWhiteSpace(current) ? fallback : current;
        }

        private object GetCockpitJson(string url)
        {
            return SendCockpitJson(url, "GET", null);
        }

        private object GetCockpitJson(string url, int timeoutMilliseconds)
        {
            return SendCockpitJson(
                url,
                "GET",
                null,
                timeoutMilliseconds);
        }

        private object PostCockpitJson(string url, object body)
        {
            return SendCockpitJson(url, "POST", body);
        }

        private object SendCockpitJson(string url, string method, object body)
        {
            return SendCockpitJson(url, method, body, 180000);
        }

        private object SendCockpitJson(
            string url,
            string method,
            object body,
            int timeoutMilliseconds)
        {
            return SendCockpitJson(
                url,
                method,
                body,
                timeoutMilliseconds,
                CancellationToken.None);
        }

        private object SendCockpitJson(
            string url,
            string method,
            object body,
            int timeoutMilliseconds,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Accept = "application/json";
            request.ContentType = "application/json; charset=utf-8";
            request.Timeout = timeoutMilliseconds;
            request.ReadWriteTimeout = timeoutMilliseconds;
            request.Proxy = null;
            request.ServicePoint.ConnectionLimit = Math.Max(
                request.ServicePoint.ConnectionLimit,
                4);
            var cancellationRegistration =
                cancellationToken.Register(request.Abort);
            try
            {
                if (body != null)
                {
                    var json = new JavaScriptSerializer().Serialize(body);
                    var bytes = Encoding.UTF8.GetBytes(json);
                    request.ContentLength = bytes.Length;
                    using (var stream = request.GetRequestStream())
                    {
                        stream.Write(bytes, 0, bytes.Length);
                    }
                }
                else if (string.Equals(
                    method,
                    "POST",
                    StringComparison.OrdinalIgnoreCase))
                {
                    request.ContentLength = 0;
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var json = reader.ReadToEnd();
                    return string.IsNullOrWhiteSpace(json)
                        ? null
                        : new JavaScriptSerializer
                        {
                            MaxJsonLength = int.MaxValue,
                        }.DeserializeObject(json);
                }
            }
            catch (WebException ex)
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        throw new OperationCanceledException(
                            cancellationToken);
                    }
                    throw;
                }
                finally
                {
                    if (ex.Response != null)
                    {
                        ex.Response.Close();
                    }
                }
            }
            finally
            {
                cancellationRegistration.Dispose();
            }
        }

        private static bool ReadLoggedIn(object payload)
        {
            if (payload is bool)
            {
                return (bool)payload;
            }
            var map = AsMap(payload);
            return ReadBoolean(map, false, "isLoggedIn", "loggedIn", "result");
        }

        private static string DescribeWebException(WebException exception)
        {
            var response = exception.Response as HttpWebResponse;
            return response == null
                ? exception.Message
                : ((int)response.StatusCode) + " " + response.StatusDescription;
        }

        private static IDictionary<string, object> AsMap(object value)
        {
            return value as IDictionary<string, object> ??
                new Dictionary<string, object>(
                    StringComparer.OrdinalIgnoreCase);
        }

        private static List<object> AsList(object value)
        {
            if (value == null || value is string)
            {
                return new List<object>();
            }
            var array = value as object[];
            if (array != null)
            {
                return array.ToList();
            }
            var list = value as ArrayList;
            if (list != null)
            {
                return list.Cast<object>().ToList();
            }
            var enumerable = value as IEnumerable;
            return enumerable == null
                ? new List<object>()
                : enumerable.Cast<object>().ToList();
        }

        private static bool TryGet(
            IDictionary<string, object> source,
            string name,
            out object value)
        {
            value = null;
            if (source == null)
            {
                return false;
            }
            foreach (var pair in source)
            {
                if (string.Equals(
                    pair.Key,
                    name,
                    StringComparison.OrdinalIgnoreCase))
                {
                    value = pair.Value;
                    return true;
                }
            }
            return false;
        }

        private static object GetValue(
            IDictionary<string, object> source,
            params string[] names)
        {
            object value;
            foreach (var name in names)
            {
                if (TryGet(source, name, out value))
                {
                    return value;
                }
            }
            return null;
        }

        private static string ReadString(
            IDictionary<string, object> source,
            params string[] names)
        {
            var value = GetValue(source, names);
            return value == null ? null : Convert.ToString(value);
        }

        private static string[] ReadStrings(object value)
        {
            return AsList(value)
                .Select(Convert.ToString)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static bool ReadBoolean(
            IDictionary<string, object> source,
            bool fallback,
            params string[] names)
        {
            var value = GetValue(source, names);
            bool result;
            return value != null &&
                bool.TryParse(Convert.ToString(value), out result)
                ? result
                : fallback;
        }
    }
}
