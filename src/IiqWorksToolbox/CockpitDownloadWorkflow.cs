using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace IiqWorksToolbox
{
    internal sealed partial class ToolboxService
    {
        private const int DefaultCockpitDownloadRequestMilliseconds = 1800000;
        private const int DefaultCockpitProgressFinalizeMilliseconds = 10000;
        private const int CockpitCancelTimeoutMilliseconds = 5000;
        private const int CockpitFileReadyMaximumMilliseconds = 5000;
        private const int CockpitFileReadyPollMilliseconds = 100;

        private CockpitDownloadItemResult DownloadCockpitPackageOfficial(
            CockpitDownloadSelection selection,
            CancellationToken cancellationToken)
        {
            var result = new CockpitDownloadItemResult
            {
                Identifier = selection.Identifier,
                DisplayName = selection.DisplayName,
                Version = selection.Version,
                Type = selection.Type,
            };
            string downloadId = null;
            CancellationTokenSource transportCancellation = null;
            CockpitDownloadCancellationCoordinator cancellationCoordinator = null;
            CancellationTokenRegistration userCancellationRegistration = default(CancellationTokenRegistration);
            var userCancellationRegistered = false;
            ManualResetEventSlim progressStarted = null;
            Task progressTask = null;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(selection.Identifier) ||
                    string.IsNullOrWhiteSpace(selection.Version))
                {
                    throw new CockpitDownloadStageException(
                        "request",
                        "软件包标识和精确版本不能为空。");
                }

                var requestItem = new Dictionary<string, object>
                {
                    { "fileName", selection.FileName ?? string.Empty },
                    { "id", selection.Identifier },
                    { "name", selection.DisplayName ?? selection.Identifier },
                    { "version", selection.Version },
                    { "itemType", selection.Type ?? "kop" },
                    { "tags", selection.Tags ?? new string[0] },
                };
                var request = new Dictionary<string, object>
                {
                    { "itemsToDownload", new object[] { requestItem } },
                };

                downloadId = Guid.NewGuid().ToString("D");
                var requestTimeoutMilliseconds =
                    GetCockpitDownloadRequestMilliseconds();
                var progressFinalizeMilliseconds =
                    GetCockpitProgressFinalizeMilliseconds();
                transportCancellation = new CancellationTokenSource();
                cancellationCoordinator =
                    new CockpitDownloadCancellationCoordinator(
                        this,
                        downloadId,
                        transportCancellation);
                userCancellationRegistration = cancellationToken.Register(
                    cancellationCoordinator.QueueCancellation);
                userCancellationRegistered = true;
                progressStarted = new ManualResetEventSlim(false);
                progressTask = Task.Factory.StartNew(
                    () => ObserveCockpitDownloadProgress(
                        downloadId,
                        requestTimeoutMilliseconds,
                        progressStarted,
                        transportCancellation.Token),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
                if (!progressStarted.Wait(
                        5000,
                        transportCancellation.Token))
                {
                    throw new CockpitDownloadStageException(
                        "progress-start",
                        "Cockpit 下载进度监听未能启动。");
                }

                var payload = SendCockpitJson(
                    GetCockpitRepositoryBase() +
                    "/DownloadPackage?downloadId=" +
                    Uri.EscapeDataString(downloadId),
                    "POST",
                    request,
                    requestTimeoutMilliseconds,
                    transportCancellation.Token);
                var responseItems = AsList(payload);
                var response = responseItems.Count > 0
                    ? AsMap(responseItems[0])
                    : AsMap(payload);
                result.TargetFilePath = ReadString(
                    response,
                    "targetFilePath",
                    "TargetFilePath");
                result.Sha256 = ReadString(response, "sha256", "Sha256");
                if (string.IsNullOrWhiteSpace(result.TargetFilePath))
                {
                    throw new CockpitDownloadStageException(
                        "response",
                        "Cockpit 未返回下载文件位置。");
                }

                WaitForCockpitDownloadCompletion(
                    progressTask,
                    result.TargetFilePath,
                    progressFinalizeMilliseconds,
                    transportCancellation.Token,
                    result);
                result.FileExists = File.Exists(result.TargetFilePath);

                var actualHash = ComputeSha256(result.TargetFilePath);
                result.HashVerified = string.IsNullOrWhiteSpace(result.Sha256) ||
                    string.Equals(
                        actualHash,
                        result.Sha256,
                        StringComparison.OrdinalIgnoreCase);
                result.Sha256 = actualHash;
                if (!result.HashVerified)
                {
                    result.FailureStage = "hash";
                    result.Message = "下载文件的 SHA-256 校验未通过。";
                    return result;
                }

                result.EmbeddedVersionVerified = true;
                if (string.Equals(
                    Path.GetExtension(result.TargetFilePath),
                    ".kop",
                    StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var manifest = ReadKopManifest(result.TargetFilePath);
                        result.EmbeddedName = manifest.Name;
                        result.EmbeddedVersionVerified =
                            CockpitVersionEquals(
                                manifest.Version,
                                selection.Version);
                    }
                    catch (Exception ex)
                    {
                        throw new CockpitDownloadStageException(
                            "manifest",
                            "下载文件的 KOP 元数据无法验证。",
                            ex);
                    }
                }
                if (!result.EmbeddedVersionVerified)
                {
                    result.FailureStage = "version";
                    result.Message =
                        "下载文件的内嵌版本与请求版本不匹配。";
                    return result;
                }

                cancellationToken.ThrowIfCancellationRequested();
                result.Success = true;
                result.Message =
                    "下载完成并通过文件、哈希与内嵌版本校验。";
                return result;
            }
            catch (OperationCanceledException)
            {
                CancelCockpitDownload(
                    cancellationCoordinator,
                    downloadId);
                result.Cancelled = true;
                result.FailureStage = "cancelled";
                result.Message = "下载已取消。";
                return result;
            }
            catch (CockpitDownloadStageException ex)
            {
                if (ex.Stage.StartsWith(
                        "progress",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        ex.Stage,
                        "target-file",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        ex.Stage,
                        "response",
                        StringComparison.OrdinalIgnoreCase))
                {
                    CancelCockpitDownload(
                        cancellationCoordinator,
                        downloadId);
                }
                result.FailureStage = ex.Stage;
                result.Message = ex.Message;
                return result;
            }
            catch (WebException ex)
            {
                CancelCockpitDownload(
                    cancellationCoordinator,
                    downloadId);
                result.FailureStage = "request";
                result.Message =
                    "Cockpit 下载请求失败：" + DescribeWebException(ex);
                return result;
            }
            catch (Exception ex)
            {
                CancelCockpitDownload(
                    cancellationCoordinator,
                    downloadId);
                result.FailureStage = "unexpected";
                result.Message = "下载失败：" + ex.GetType().Name;
                return result;
            }
            finally
            {
                if (userCancellationRegistered)
                {
                    userCancellationRegistration.Dispose();
                }
                if (cancellationToken.IsCancellationRequested)
                {
                    CancelCockpitDownload(
                        cancellationCoordinator,
                        downloadId);
                }
                if (transportCancellation != null)
                {
                    try
                    {
                        transportCancellation.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    catch (AggregateException)
                    {
                    }
                }
                ObserveProgressTask(progressTask);
                if (progressStarted != null)
                {
                    progressStarted.Dispose();
                }
                if (transportCancellation != null)
                {
                    transportCancellation.Dispose();
                }
                AuditCockpitDownloadResult(result);
            }
        }

        internal static bool CockpitVersionEquals(
            string embedded,
            string requested)
        {
            Version embeddedVersion;
            Version requestedVersion;
            int embeddedComponents;
            int requestedComponents;
            if (!TryParseCockpitVersion(
                    embedded,
                    out embeddedVersion,
                    out embeddedComponents) ||
                !TryParseCockpitVersion(
                    requested,
                    out requestedVersion,
                    out requestedComponents))
            {
                return false;
            }
            if (embeddedVersion.Major != requestedVersion.Major ||
                embeddedVersion.Minor != requestedVersion.Minor ||
                embeddedVersion.Build != requestedVersion.Build)
            {
                return false;
            }
            return requestedComponents == 3 ||
                (embeddedComponents == 4 &&
                 embeddedVersion.Revision == requestedVersion.Revision);
        }

        private static bool TryParseCockpitVersion(
            string value,
            out Version version,
            out int componentCount)
        {
            version = null;
            componentCount = 0;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }
            var normalized = value.Trim();
            var parts = normalized.Split('.');
            if (parts.Length != 3 && parts.Length != 4)
            {
                return false;
            }
            foreach (var part in parts)
            {
                int ignored;
                if (part.Length == 0 ||
                    part.Any(character =>
                        character < '0' || character > '9') ||
                    !int.TryParse(part, out ignored))
                {
                    return false;
                }
            }
            if (!Version.TryParse(normalized, out version))
            {
                return false;
            }
            componentCount = parts.Length;
            return true;
        }

        private void ObserveCockpitDownloadProgress(
            string downloadId,
            int timeoutMilliseconds,
            ManualResetEventSlim started,
            CancellationToken cancellationToken)
        {
            var request = (HttpWebRequest)WebRequest.Create(
                GetCockpitRepositoryBase() +
                "/DownloadProgress/" +
                Uri.EscapeDataString(downloadId));
            request.Method = "GET";
            request.Accept = "text/event-stream";
            request.Timeout = timeoutMilliseconds;
            request.ReadWriteTimeout = timeoutMilliseconds;
            request.Proxy = null;
            request.KeepAlive = true;
            request.ServicePoint.ConnectionLimit = Math.Max(
                request.ServicePoint.ConnectionLimit,
                4);
            try
            {
                using (cancellationToken.Register(request.Abort))
                {
                    var pendingResponse = request.BeginGetResponse(null, null);
                    started.Set();
                    using (var response =
                        (HttpWebResponse)request.EndGetResponse(pendingResponse))
                    using (var stream = response.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        while (true)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var line = reader.ReadLine();
                            if (line == null)
                            {
                                throw new IOException(
                                    "Cockpit 下载进度流提前结束。");
                            }
                            if (!line.StartsWith(
                                    "data:",
                                    StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }
                            double progress;
                            var value = line.Substring(5)
                                .Trim()
                                .Replace(',', '.');
                            if (double.TryParse(
                                    value,
                                    System.Globalization.NumberStyles.Float,
                                    System.Globalization.CultureInfo.InvariantCulture,
                                    out progress) &&
                                progress >= 0.999999d)
                            {
                                return;
                            }
                        }
                    }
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
                    if (ex.Status == WebExceptionStatus.Timeout)
                    {
                        throw new TimeoutException(
                            "Cockpit 下载进度等待超时。",
                            ex);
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
        }

        private static void WaitForCockpitDownloadCompletion(
            Task progressTask,
            string targetFilePath,
            int timeoutMilliseconds,
            CancellationToken cancellationToken,
            CockpitDownloadItemResult result)
        {
            Exception progressFailure = null;
            try
            {
                if (!progressTask.Wait(
                        timeoutMilliseconds,
                        cancellationToken))
                {
                    progressFailure = new TimeoutException(
                        "Cockpit 下载进度等待超时。");
                }
                else
                {
                    progressTask.GetAwaiter().GetResult();
                    result.ProgressCompleted = true;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (AggregateException ex)
            {
                progressFailure = ex.Flatten().InnerExceptions.FirstOrDefault()
                    ?? ex;
            }
            catch (Exception ex)
            {
                progressFailure = ex;
            }

            if (progressFailure != null)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                result.ProgressFallbackUsed = true;
            }

            var fileWaitMilliseconds = Math.Max(
                CockpitFileReadyPollMilliseconds * 3,
                Math.Min(
                    timeoutMilliseconds,
                    CockpitFileReadyMaximumMilliseconds));
            if (!WaitForStableFile(
                    targetFilePath,
                    fileWaitMilliseconds,
                    cancellationToken))
            {
                throw new CockpitDownloadStageException(
                    IsTimeoutFailure(progressFailure)
                        ? "progress-timeout"
                        : progressFailure == null
                            ? "target-file"
                            : "progress",
                    progressFailure == null
                        ? "Cockpit 下载完成，但目标文件尚未就绪。"
                        : "Cockpit 下载进度未完成，且目标文件尚未就绪。");
            }
        }

        private static bool WaitForStableFile(
            string path,
            int timeoutMilliseconds,
            CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(
                timeoutMilliseconds);
            long previousLength = -1;
            var stableSamples = 0;
            while (DateTime.UtcNow <= deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (File.Exists(path))
                    {
                        long currentLength;
                        using (var stream = File.Open(
                            path,
                            FileMode.Open,
                            FileAccess.Read,
                            FileShare.Read))
                        {
                            currentLength = stream.Length;
                        }
                        if (currentLength > 0 &&
                            currentLength == previousLength)
                        {
                            stableSamples++;
                            if (stableSamples >= 2)
                            {
                                return true;
                            }
                        }
                        else
                        {
                            stableSamples = 0;
                        }
                        previousLength = currentLength;
                    }
                }
                catch (IOException)
                {
                    stableSamples = 0;
                    previousLength = -1;
                }
                catch (UnauthorizedAccessException)
                {
                    stableSamples = 0;
                    previousLength = -1;
                }

                if (cancellationToken.WaitHandle.WaitOne(
                        CockpitFileReadyPollMilliseconds))
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }
            return false;
        }

        private static bool IsTimeoutFailure(Exception error)
        {
            if (error == null)
            {
                return false;
            }
            if (error is TimeoutException)
            {
                return true;
            }
            var webError = error as WebException;
            if (webError != null &&
                webError.Status == WebExceptionStatus.Timeout)
            {
                return true;
            }
            return IsTimeoutFailure(error.InnerException);
        }

        private static int GetCockpitDownloadRequestMilliseconds()
        {
            var configured = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_DOWNLOAD_REQUEST_TIMEOUT_MS");
            int value;
            return int.TryParse(configured, out value) &&
                value >= 1000 &&
                value <= 3600000
                    ? value
                    : DefaultCockpitDownloadRequestMilliseconds;
        }

        private static int GetCockpitProgressFinalizeMilliseconds()
        {
            var configured = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_DOWNLOAD_WAIT_MS");
            int value;
            return int.TryParse(configured, out value) &&
                value >= 100 &&
                value <= 60000
                    ? value
                    : DefaultCockpitProgressFinalizeMilliseconds;
        }

        private void CancelCockpitDownload(
            CockpitDownloadCancellationCoordinator coordinator,
            string downloadId)
        {
            if (coordinator != null)
            {
                coordinator.CancelSynchronously();
                return;
            }
            TryCancelCockpitDownload(downloadId);
        }

        private void TryCancelCockpitDownload(string downloadId)
        {
            if (string.IsNullOrWhiteSpace(downloadId))
            {
                return;
            }
            try
            {
                SendCockpitJson(
                    GetCockpitRepositoryBase() +
                    "/Cancel?id=" + Uri.EscapeDataString(downloadId),
                    "POST",
                    null,
                    CockpitCancelTimeoutMilliseconds,
                    CancellationToken.None);
            }
            catch
            {
            }
        }

        private static void ObserveProgressTask(Task progressTask)
        {
            if (progressTask == null)
            {
                return;
            }
            try
            {
                progressTask.Wait(1000);
            }
            catch
            {
            }
        }

        private static void AuditCockpitDownloadResult(
            CockpitDownloadItemResult result)
        {
            var stage = result.Success
                ? "complete"
                : string.IsNullOrWhiteSpace(result.FailureStage)
                    ? "unknown"
                    : result.FailureStage;
            ToolboxAuditLog.Write(
                "cockpit",
                "download-package",
                result.Success,
                "itemKey=" + GetCockpitDownloadItemKey(result) +
                "; stage=" + stage +
                "; cancelled=" + result.Cancelled +
                "; progressCompleted=" + result.ProgressCompleted +
                "; progressFallback=" + result.ProgressFallbackUsed +
                "; targetPathReturned=" +
                    !string.IsNullOrWhiteSpace(result.TargetFilePath) +
                "; fileExists=" + result.FileExists +
                "; hashVerified=" + result.HashVerified +
                "; embeddedVersionVerified=" +
                    result.EmbeddedVersionVerified);
        }

        private static string GetCockpitDownloadItemKey(
            CockpitDownloadItemResult result)
        {
            var identifier = (result.Identifier ?? string.Empty)
                .Trim()
                .ToLowerInvariant();
            var version = (result.Version ?? string.Empty).Trim();
            using (var algorithm = SHA256.Create())
            {
                var hash = algorithm.ComputeHash(
                    Encoding.UTF8.GetBytes(identifier + "\n" + version));
                return BitConverter.ToString(hash)
                    .Replace("-", string.Empty)
                    .Substring(0, 12)
                    .ToLowerInvariant();
            }
        }

        private sealed class CockpitDownloadCancellationCoordinator
        {
            private readonly ToolboxService owner;
            private readonly string downloadId;
            private readonly CancellationTokenSource transportCancellation;
            private readonly TaskCompletionSource<bool> completed;
            private int started;

            internal CockpitDownloadCancellationCoordinator(
                ToolboxService owner,
                string downloadId,
                CancellationTokenSource transportCancellation)
            {
                this.owner = owner;
                this.downloadId = downloadId;
                this.transportCancellation = transportCancellation;
                completed = new TaskCompletionSource<bool>();
            }

            internal void QueueCancellation()
            {
                if (Interlocked.CompareExchange(ref started, 1, 0) != 0)
                {
                    return;
                }
                ThreadPool.QueueUserWorkItem(delegate { CancelThenAbort(); });
            }

            internal void CancelSynchronously()
            {
                if (Interlocked.CompareExchange(ref started, 1, 0) == 0)
                {
                    CancelThenAbort();
                    return;
                }
                completed.Task.Wait(CockpitCancelTimeoutMilliseconds + 1000);
            }

            private void CancelThenAbort()
            {
                try
                {
                    owner.TryCancelCockpitDownload(downloadId);
                }
                finally
                {
                    try
                    {
                        transportCancellation.Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                    catch (AggregateException)
                    {
                    }
                    completed.TrySetResult(true);
                }
            }
        }

        private sealed class CockpitDownloadStageException : Exception
        {
            internal string Stage { get; private set; }

            internal CockpitDownloadStageException(
                string stage,
                string message)
                : base(message)
            {
                Stage = stage;
            }

            internal CockpitDownloadStageException(
                string stage,
                string message,
                Exception innerException)
                : base(message, innerException)
            {
                Stage = stage;
            }
        }
    }
}
