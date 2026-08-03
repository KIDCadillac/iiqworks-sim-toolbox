using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace IiqWorksToolbox
{
    internal sealed class VisualComponentsEngineProcessInfo
    {
        internal int ProcessId { get; set; }
        internal int SessionId { get; set; }
        internal long StartTimeUtcTicks { get; set; }
        internal bool StartTimeFromWmi { get; set; }
        internal long WorkingSetBytes { get; set; }
    }

    internal sealed class VisualComponentsEngineStopResult
    {
        internal const string InvalidRequest = "invalid-request";
        internal const string NoAllowedInstallRoot = "no-allowed-install-root";
        internal const string ProcessStateUnreadable = "process-state-unreadable";
        internal const string OwnerRejected = "owner-rejected";
        internal const string NameMismatch = "name-mismatch";
        internal const string SessionMismatch = "session-mismatch";
        internal const string StartTimeMismatch = "start-time-mismatch";
        internal const string PathUnreadable = "path-unreadable";
        internal const string PathOutsideOfficialRoot =
            "path-outside-official-root";

        private readonly HashSet<string> rejectionReasons =
            new HashSet<string>(StringComparer.Ordinal);

        internal int Requested { get; set; }
        internal int Stopped { get; set; }
        internal int AlreadyExited { get; set; }
        internal int Rejected { get; set; }
        internal int Failed { get; set; }

        internal IEnumerable<string> RejectionReasons
        {
            get { return rejectionReasons.OrderBy(item => item).ToArray(); }
        }

        internal void AddRejection(string reason)
        {
            Rejected++;
            if (!string.IsNullOrWhiteSpace(reason))
            {
                rejectionReasons.Add(reason);
            }
        }

        internal int GetHelperExitCode()
        {
            if (Rejected == 0 && Failed == 0)
            {
                return 0;
            }
            if (Failed > 0)
            {
                return 2;
            }
            if (rejectionReasons.Contains(PathOutsideOfficialRoot))
            {
                return 21;
            }
            if (rejectionReasons.Contains(PathUnreadable))
            {
                return 22;
            }
            if (rejectionReasons.Contains(OwnerRejected))
            {
                return 23;
            }
            if (rejectionReasons.Contains(NameMismatch) ||
                rejectionReasons.Contains(SessionMismatch) ||
                rejectionReasons.Contains(StartTimeMismatch))
            {
                return 24;
            }
            if (rejectionReasons.Contains(InvalidRequest) ||
                rejectionReasons.Contains(NoAllowedInstallRoot))
            {
                return 25;
            }
            if (rejectionReasons.Contains(ProcessStateUnreadable))
            {
                return 26;
            }
            return 20;
        }

        internal OperationResult ToOperationResult()
        {
            var success = Rejected == 0 && Failed == 0;
            var reasonSummary = BuildReasonSummary();
            var message = string.Format(
                CultureInfo.InvariantCulture,
                success
                    ? "VC 后台进程处理完成：已结束 {0} 个，已退出 {1} 个。"
                    : "VC 后台进程处理未完全成功：已结束 {0} 个，已退出 {1} 个，安全校验拒绝 {2} 个，失败 {3} 个。{4}",
                Stopped,
                AlreadyExited,
                Rejected,
                Failed,
                reasonSummary);
            return success
                ? OperationResult.Ok(message, null)
                : OperationResult.Fail(message);
        }

        private string BuildReasonSummary()
        {
            var labels = rejectionReasons.Select(reason =>
            {
                switch (reason)
                {
                    case InvalidRequest:
                        return "调用会话或目标参数无效";
                    case NoAllowedInstallRoot:
                        return "未找到受支持的官方安装目录";
                    case ProcessStateUnreadable:
                        return "进程状态无法读取";
                    case OwnerRejected:
                        return "进程所属用户无法核对或不匹配";
                    case NameMismatch:
                        return "进程名称已变化";
                    case SessionMismatch:
                        return "Windows 会话已变化";
                    case StartTimeMismatch:
                        return "启动时间已变化或无法读取";
                    case PathUnreadable:
                        return "安装路径无法读取";
                    case PathOutsideOfficialRoot:
                        return "不属于受支持的官方安装目录";
                    default:
                        return null;
                }
            })
                .Where(label => !string.IsNullOrWhiteSpace(label))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            return labels.Length == 0
                ? string.Empty
                : " 原因：" + string.Join("、", labels) + "。";
        }
    }

    internal static class VisualComponentsProcessControl
    {
        internal const string EngineProcessName = "VisualComponents.Engine";
        private const string EngineExecutableName =
            "VisualComponents.Engine.exe";
        internal const int MaximumTargetCount = 8;

        internal static bool ShouldOfferProcessForTermination(
            bool hasExited,
            int threadCount)
        {
            return !hasExited && threadCount != 0;
        }

        internal static bool IsEligibleVisualComponentsEngineTarget(
            string processName,
            string executablePath,
            int sessionId,
            long actualStartTimeUtcTicks,
            int expectedSessionId,
            long expectedStartTimeUtcTicks,
            IEnumerable<string> allowedInstallRoots)
        {
            return string.IsNullOrWhiteSpace(
                GetEligibilityRejectionReason(
                    processName,
                    executablePath,
                    sessionId,
                    actualStartTimeUtcTicks,
                    expectedSessionId,
                    expectedStartTimeUtcTicks,
                    allowedInstallRoots));
        }

        internal static string GetEligibilityRejectionReason(
            string processName,
            string executablePath,
            int sessionId,
            long actualStartTimeUtcTicks,
            int expectedSessionId,
            long expectedStartTimeUtcTicks,
            IEnumerable<string> allowedInstallRoots)
        {
            if (!string.Equals(
                processName,
                EngineProcessName,
                StringComparison.OrdinalIgnoreCase))
            {
                return VisualComponentsEngineStopResult.NameMismatch;
            }
            if (sessionId != expectedSessionId)
            {
                return VisualComponentsEngineStopResult.SessionMismatch;
            }
            if (expectedStartTimeUtcTicks <= 0 ||
                actualStartTimeUtcTicks <= 0 ||
                actualStartTimeUtcTicks != expectedStartTimeUtcTicks)
            {
                return VisualComponentsEngineStopResult.StartTimeMismatch;
            }
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return VisualComponentsEngineStopResult.PathUnreadable;
            }
            if (allowedInstallRoots == null)
            {
                return VisualComponentsEngineStopResult
                    .PathOutsideOfficialRoot;
            }

            string candidatePath;
            try
            {
                candidatePath = Path.GetFullPath(executablePath);
            }
            catch
            {
                return VisualComponentsEngineStopResult.PathUnreadable;
            }

            foreach (var root in allowedInstallRoots)
            {
                if (string.IsNullOrWhiteSpace(root))
                {
                    continue;
                }

                try
                {
                    var allowedPath = Path.GetFullPath(
                        Path.Combine(root, EngineExecutableName));
                    if (string.Equals(
                        candidatePath,
                        allowedPath,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return null;
                    }
                }
                catch
                {
                }
            }

            return VisualComponentsEngineStopResult.PathOutsideOfficialRoot;
        }

        internal static IList<string>
            FindOfficialVisualComponentsInstallRoots(
                IEnumerable<string> productParentRoots)
        {
            var result = new List<string>();
            if (productParentRoots == null)
            {
                return result;
            }

            foreach (var parentRoot in productParentRoots)
            {
                string normalizedParent;
                try
                {
                    normalizedParent = Path.GetFullPath(parentRoot);
                }
                catch
                {
                    continue;
                }
                if (!Directory.Exists(normalizedParent))
                {
                    continue;
                }

                var parentName = new DirectoryInfo(normalizedParent).Name;
                string[] supportedPrefixes;
                if (string.Equals(
                    parentName,
                    "KUKA",
                    StringComparison.OrdinalIgnoreCase))
                {
                    supportedPrefixes = new[]
                    {
                        "iiQWorks.Sim ",
                        "KUKA.Sim ",
                    };
                }
                else if (string.Equals(
                    parentName,
                    "Visual Components",
                    StringComparison.OrdinalIgnoreCase))
                {
                    supportedPrefixes = new[] { "Visual Components " };
                }
                else
                {
                    continue;
                }

                IEnumerable<string> productRoots;
                try
                {
                    productRoots = Directory.EnumerateDirectories(
                        normalizedParent,
                        "*",
                        SearchOption.TopDirectoryOnly).ToArray();
                }
                catch
                {
                    continue;
                }

                foreach (var productRoot in productRoots)
                {
                    try
                    {
                        var directory = new DirectoryInfo(productRoot);
                        if ((directory.Attributes &
                                FileAttributes.ReparsePoint) != 0 ||
                            !supportedPrefixes.Any(prefix =>
                                directory.Name.StartsWith(
                                    prefix,
                                    StringComparison.OrdinalIgnoreCase)))
                        {
                            continue;
                        }

                        var normalizedProductRoot = Path.GetFullPath(
                            directory.FullName);
                        if (File.Exists(Path.Combine(
                            normalizedProductRoot,
                            EngineExecutableName)))
                        {
                            result.Add(normalizedProductRoot);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return result
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        internal static string SerializeTargetSpecification(
            IEnumerable<VisualComponentsEngineProcessInfo> targets)
        {
            if (targets == null)
            {
                return string.Empty;
            }

            return string.Join(
                ",",
                targets
                    .Where(item => item != null && item.ProcessId > 0)
                    .GroupBy(item => item.ProcessId)
                    .Select(group => group.First())
                    .OrderBy(item => item.ProcessId)
                    .Take(MaximumTargetCount)
                    .Select(item =>
                        item.ProcessId.ToString(CultureInfo.InvariantCulture) +
                        ":" +
                        item.SessionId.ToString(CultureInfo.InvariantCulture) +
                        ":" +
                        Math.Max(0, item.StartTimeUtcTicks).ToString(
                            CultureInfo.InvariantCulture) +
                        ":" +
                        (item.StartTimeFromWmi ? "1" : "0")));
        }

        internal static bool TryParseTargetSpecification(
            string specification,
            out IList<VisualComponentsEngineProcessInfo> targets)
        {
            var result = new List<VisualComponentsEngineProcessInfo>();
            targets = result;
            if (string.IsNullOrWhiteSpace(specification))
            {
                return false;
            }

            var parts = specification.Split(',');
            if (parts.Length == 0 || parts.Length > MaximumTargetCount)
            {
                return false;
            }

            var processIds = new HashSet<int>();
            foreach (var part in parts)
            {
                var values = part.Split(':');
                int processId;
                int sessionId;
                long startTimeUtcTicks;
                int startTimeSource;
                if (values.Length != 4 ||
                    !int.TryParse(
                        values[0],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out processId) ||
                    !int.TryParse(
                        values[1],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out sessionId) ||
                    !long.TryParse(
                        values[2],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out startTimeUtcTicks) ||
                    !int.TryParse(
                        values[3],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out startTimeSource) ||
                    processId <= 0 ||
                    sessionId < 0 ||
                    startTimeUtcTicks <= 0 ||
                    (startTimeSource != 0 && startTimeSource != 1) ||
                    !processIds.Add(processId))
                {
                    return false;
                }

                result.Add(new VisualComponentsEngineProcessInfo
                {
                    ProcessId = processId,
                    SessionId = sessionId,
                    StartTimeUtcTicks = startTimeUtcTicks,
                    StartTimeFromWmi = startTimeSource == 1,
                });
            }

            return true;
        }
    }

    internal static class VisualComponentsEngineStopAuthorization
    {
        private const string AuthorizationFolderName = "vc-engine-stop-auth";

        internal static string Create(
            string targetSpecification,
            int expectedSessionId,
            string simInstallRoot)
        {
            var normalizedInstallRoot = NormalizeInstallRoot(simInstallRoot);
            if (string.IsNullOrWhiteSpace(targetSpecification) ||
                expectedSessionId < 0 ||
                string.IsNullOrWhiteSpace(normalizedInstallRoot))
            {
                throw new ArgumentException("VC 进程操作授权参数无效。");
            }

            var root = GetAuthorizationRoot();
            Directory.CreateDirectory(root);
            var path = Path.Combine(
                root,
                Guid.NewGuid().ToString("N") + ".token");
            var content = string.Join(
                "|",
                Environment.UserName,
                DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture),
                expectedSessionId.ToString(CultureInfo.InvariantCulture),
                targetSpecification,
                normalizedInstallRoot,
                Guid.NewGuid().ToString("N"));
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return path;
        }

        internal static bool ValidateAndConsume(
            string tokenPath,
            string targetSpecification,
            string expectedSessionText,
            string simInstallRoot)
        {
            var normalizedInstallRoot = NormalizeInstallRoot(simInstallRoot);
            if (string.IsNullOrWhiteSpace(tokenPath) ||
                string.IsNullOrWhiteSpace(targetSpecification) ||
                string.IsNullOrWhiteSpace(expectedSessionText) ||
                string.IsNullOrWhiteSpace(normalizedInstallRoot))
            {
                return false;
            }

            string fullPath;
            string root;
            try
            {
                root = Path.GetFullPath(GetAuthorizationRoot())
                    .TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                fullPath = Path.GetFullPath(tokenPath);
            }
            catch
            {
                return false;
            }

            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(
                    Path.GetExtension(fullPath),
                    ".token",
                    StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath))
            {
                return false;
            }

            var consumedPath = fullPath + "." +
                Guid.NewGuid().ToString("N") + ".consumed";
            try
            {
                File.Move(fullPath, consumedPath);
            }
            catch
            {
                return false;
            }

            try
            {
                var parts = File.ReadAllText(
                    consumedPath,
                    Encoding.UTF8).Split('|');
                long ticks;
                int expectedSessionId;
                if (parts.Length != 6 ||
                    !string.Equals(
                        parts[0],
                        Environment.UserName,
                        StringComparison.OrdinalIgnoreCase) ||
                    !long.TryParse(
                        parts[1],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out ticks) ||
                    !int.TryParse(
                        expectedSessionText,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out expectedSessionId) ||
                    !string.Equals(
                        parts[2],
                        expectedSessionId.ToString(CultureInfo.InvariantCulture),
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        parts[3],
                        targetSpecification,
                        StringComparison.Ordinal) ||
                    !string.Equals(
                        parts[4],
                        normalizedInstallRoot,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var created = new DateTime(ticks, DateTimeKind.Utc);
                var age = DateTime.UtcNow - created;
                return age >= TimeSpan.Zero &&
                    age <= TimeSpan.FromMinutes(3);
            }
            catch
            {
                return false;
            }
            finally
            {
                TryDelete(consumedPath);
            }
        }

        internal static void TryDelete(string tokenPath)
        {
            if (string.IsNullOrWhiteSpace(tokenPath))
            {
                return;
            }

            try
            {
                File.Delete(tokenPath);
            }
            catch
            {
            }
        }

        private static string GetAuthorizationRoot()
        {
            return Path.Combine(
                Path.GetTempPath(),
                "IiqWorksToolbox",
                AuthorizationFolderName);
        }

        private static string NormalizeInstallRoot(string simInstallRoot)
        {
            if (string.IsNullOrWhiteSpace(simInstallRoot))
            {
                return null;
            }

            try
            {
                return Path.GetFullPath(simInstallRoot)
                    .TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return null;
            }
        }
    }

    internal sealed partial class ToolboxService
    {
        private const uint ProcessQueryLimitedInformation = 0x1000;
        private const uint TokenQuery = 0x0008;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(
            uint desiredAccess,
            bool inheritHandle,
            int processId);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(
            IntPtr processHandle,
            uint desiredAccess,
            out IntPtr tokenHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(
            IntPtr tokenHandle,
            int tokenInformationClass,
            IntPtr tokenInformation,
            int tokenInformationLength,
            out int returnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        internal IList<VisualComponentsEngineProcessInfo>
            GetVisualComponentsEngineProcesses()
        {
            var result = new List<VisualComponentsEngineProcessInfo>();
            if (paths.IsSandbox)
            {
                return result;
            }

            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(
                    VisualComponentsProcessControl.EngineProcessName);
            }
            catch
            {
                return result;
            }

            foreach (var process in processes)
            {
                using (process)
                {
                    try
                    {
                        if (!string.Equals(
                                process.ProcessName,
                                VisualComponentsProcessControl.EngineProcessName,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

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

                        var item = new VisualComponentsEngineProcessInfo
                        {
                            ProcessId = process.Id,
                            SessionId = process.SessionId,
                        };
                        bool startTimeFromWmi;
                        item.StartTimeUtcTicks =
                            ReadProcessStartTimeUtcTicks(
                                process,
                                out startTimeFromWmi);
                        item.StartTimeFromWmi = startTimeFromWmi;
                        if (item.StartTimeUtcTicks <= 0)
                        {
                            continue;
                        }
                        try
                        {
                            item.WorkingSetBytes = process.WorkingSet64;
                        }
                        catch
                        {
                            item.WorkingSetBytes = 0;
                        }
                        result.Add(item);
                    }
                    catch
                    {
                    }
                }
            }

            return result
                .GroupBy(item => item.ProcessId)
                .Select(group => group.First())
                .OrderByDescending(item => item.WorkingSetBytes)
                .ThenBy(item => item.ProcessId)
                .Take(VisualComponentsProcessControl.MaximumTargetCount)
                .ToList();
        }

        internal VisualComponentsEngineStopResult
            ForceStopVisualComponentsEngineProcesses(
                IEnumerable<VisualComponentsEngineProcessInfo> targets,
                int expectedSessionId)
        {
            var requestedTargets = targets == null
                ? new List<VisualComponentsEngineProcessInfo>()
                : targets
                    .Where(item => item != null && item.ProcessId > 0)
                    .GroupBy(item => item.ProcessId)
                    .Select(group => group.First())
                    .Take(VisualComponentsProcessControl.MaximumTargetCount)
                    .ToList();
            var result = new VisualComponentsEngineStopResult
            {
                Requested = requestedTargets.Count,
            };

            if (paths.IsSandbox ||
                expectedSessionId != Process.GetCurrentProcess().SessionId ||
                requestedTargets.Count == 0)
            {
                var rejectedCount = Math.Max(1, requestedTargets.Count);
                for (var index = 0; index < rejectedCount; index++)
                {
                    result.AddRejection(
                        VisualComponentsEngineStopResult.InvalidRequest);
                }
                return result;
            }

            var allowedInstallRoots = GetAllowedVisualComponentsInstallRoots();
            if (allowedInstallRoots.Count == 0)
            {
                foreach (var ignored in requestedTargets)
                {
                    result.AddRejection(
                        VisualComponentsEngineStopResult.NoAllowedInstallRoot);
                }
                return result;
            }

            var deadline = Stopwatch.StartNew();
            for (var index = 0; index < requestedTargets.Count; index++)
            {
                if (deadline.Elapsed >= TimeSpan.FromSeconds(70))
                {
                    result.Failed += requestedTargets.Count - index;
                    break;
                }
                StopResolvedTarget(
                    requestedTargets[index],
                    allowedInstallRoots,
                    result);
            }

            return result;
        }

        private static void StopResolvedTarget(
            VisualComponentsEngineProcessInfo target,
            IList<string> allowedInstallRoots,
            VisualComponentsEngineStopResult result)
        {
            Process process;
            try
            {
                process = Process.GetProcessById(target.ProcessId);
            }
            catch (ArgumentException)
            {
                result.AlreadyExited++;
                return;
            }
            catch
            {
                result.Failed++;
                return;
            }

            using (process)
            {
                try
                {
                    string rejectionReason;
                    bool alreadyExited;
                    if (!ValidateResolvedTarget(
                            process,
                            target,
                            allowedInstallRoots,
                            out rejectionReason,
                            out alreadyExited))
                    {
                        if (alreadyExited)
                        {
                            result.AlreadyExited++;
                        }
                        else
                        {
                            result.AddRejection(rejectionReason);
                        }
                        return;
                    }

                    process.Kill();
                    if (!process.WaitForExit(5000) || !process.HasExited)
                    {
                        result.Failed++;
                        return;
                    }

                    result.Stopped++;
                }
                catch (InvalidOperationException)
                {
                    result.AlreadyExited++;
                }
                catch
                {
                    result.Failed++;
                }
            }
        }

        private static bool ValidateResolvedTarget(
            Process process,
            VisualComponentsEngineProcessInfo target,
            IEnumerable<string> allowedInstallRoots,
            out string rejectionReason,
            out bool alreadyExited)
        {
            rejectionReason = null;
            alreadyExited = false;
            try
            {
                if (process.HasExited)
                {
                    alreadyExited = true;
                    return false;
                }

                if (!IsOwnedByCurrentWindowsUser(process.Id))
                {
                    rejectionReason =
                        VisualComponentsEngineStopResult.OwnerRejected;
                    return false;
                }

                var actualStartTimeUtcTicks = target.StartTimeFromWmi
                    ? ReadWmiProcessStartTimeUtcTicks(process.Id)
                    : ReadDirectProcessStartTimeUtcTicks(process);
                string processName;
                int sessionId;
                try
                {
                    processName = process.ProcessName;
                    sessionId = process.SessionId;
                }
                catch
                {
                    rejectionReason = VisualComponentsEngineStopResult
                        .ProcessStateUnreadable;
                    return false;
                }

                string executablePath;
                try
                {
                    executablePath = process.MainModule.FileName;
                }
                catch
                {
                    rejectionReason =
                        VisualComponentsEngineStopResult.PathUnreadable;
                    return false;
                }

                rejectionReason = VisualComponentsProcessControl
                    .GetEligibilityRejectionReason(
                        processName,
                        executablePath,
                        sessionId,
                        actualStartTimeUtcTicks,
                        target.SessionId,
                        target.StartTimeUtcTicks,
                        allowedInstallRoots);
                return string.IsNullOrWhiteSpace(rejectionReason);
            }
            catch (InvalidOperationException)
            {
                alreadyExited = true;
                return false;
            }
            catch
            {
                rejectionReason = VisualComponentsEngineStopResult
                    .ProcessStateUnreadable;
                return false;
            }
        }

        private static long ReadProcessStartTimeUtcTicks(
            Process process,
            out bool fromWmi)
        {
            fromWmi = false;
            if (process == null)
            {
                return 0;
            }

            var direct = ReadDirectProcessStartTimeUtcTicks(process);
            if (direct > 0)
            {
                return direct;
            }

            var wmi = ReadWmiProcessStartTimeUtcTicks(process.Id);
            if (wmi > 0)
            {
                fromWmi = true;
            }
            return wmi;
        }

        private static long ReadDirectProcessStartTimeUtcTicks(
            Process process)
        {
            try
            {
                return process.StartTime.ToUniversalTime().Ticks;
            }
            catch
            {
                return 0;
            }
        }

        private static long ReadWmiProcessStartTimeUtcTicks(int processId)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT CreationDate FROM Win32_Process WHERE ProcessId = " +
                    processId.ToString(CultureInfo.InvariantCulture)))
                {
                    searcher.Options.Timeout = TimeSpan.FromSeconds(2);
                    using (var matches = searcher.Get())
                    {
                        foreach (ManagementObject match in matches)
                        {
                            using (match)
                            {
                                var value = Convert.ToString(
                                    match["CreationDate"],
                                    CultureInfo.InvariantCulture);
                                if (!string.IsNullOrWhiteSpace(value))
                                {
                                    return ManagementDateTimeConverter
                                        .ToDateTime(value)
                                        .ToUniversalTime()
                                        .Ticks;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return 0;
        }

        private static bool IsOwnedByCurrentWindowsUser(int processId)
        {
            var processHandle = IntPtr.Zero;
            var tokenHandle = IntPtr.Zero;
            var tokenInformation = IntPtr.Zero;
            try
            {
                processHandle = OpenProcess(
                    ProcessQueryLimitedInformation,
                    false,
                    processId);
                if (processHandle == IntPtr.Zero ||
                    !OpenProcessToken(
                        processHandle,
                        TokenQuery,
                        out tokenHandle))
                {
                    return false;
                }

                int requiredLength;
                GetTokenInformation(
                    tokenHandle,
                    1,
                    IntPtr.Zero,
                    0,
                    out requiredLength);
                if (requiredLength <= 0)
                {
                    return false;
                }

                tokenInformation = Marshal.AllocHGlobal(requiredLength);
                if (!GetTokenInformation(
                    tokenHandle,
                    1,
                    tokenInformation,
                    requiredLength,
                    out requiredLength))
                {
                    return false;
                }

                var sidPointer = Marshal.ReadIntPtr(tokenInformation);
                if (sidPointer == IntPtr.Zero)
                {
                    return false;
                }

                var processOwner = new SecurityIdentifier(sidPointer);
                using (var currentIdentity = WindowsIdentity.GetCurrent())
                {
                    var currentOwner = currentIdentity.User;
                    return currentOwner != null &&
                        currentOwner.Equals(processOwner);
                }
            }
            catch
            {
                return false;
            }
            finally
            {
                if (tokenInformation != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(tokenInformation);
                }
                if (tokenHandle != IntPtr.Zero)
                {
                    CloseHandle(tokenHandle);
                }
                if (processHandle != IntPtr.Zero)
                {
                    CloseHandle(processHandle);
                }
            }
        }

        private IList<string> GetAllowedVisualComponentsInstallRoots()
        {
            var roots = new List<string>();
            if (!string.IsNullOrWhiteSpace(paths.SimInstallRoot))
            {
                roots.Add(paths.SimInstallRoot);
            }
            if (paths.AvailableSimVersions != null)
            {
                roots.AddRange(paths.AvailableSimVersions
                    .Where(item => item != null)
                    .Select(item => item.InstallRoot));
            }

            var productParentRoots = new List<string>();
            foreach (var programFilesRoot in new[]
            {
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFilesX86),
            }
                .Where(root => !string.IsNullOrWhiteSpace(root))
                .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                productParentRoots.Add(Path.Combine(
                    programFilesRoot,
                    "KUKA"));
                productParentRoots.Add(Path.Combine(
                    programFilesRoot,
                    "Visual Components"));
            }
            roots.AddRange(VisualComponentsProcessControl
                .FindOfficialVisualComponentsInstallRoots(
                    productParentRoots));

            return roots
                .Where(root => !string.IsNullOrWhiteSpace(root))
                .Select(root =>
                {
                    try
                    {
                        return Path.GetFullPath(root);
                    }
                    catch
                    {
                        return null;
                    }
                })
                .Where(root =>
                    !string.IsNullOrWhiteSpace(root) &&
                    File.Exists(Path.Combine(
                        root,
                        "VisualComponents.Engine.exe")))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
