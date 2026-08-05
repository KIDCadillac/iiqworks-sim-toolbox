using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal sealed class DeviceManagerStatus
    {
        internal bool Found { get; set; }
        internal string ExecutablePath { get; set; }
        internal string ProductVersion { get; set; }
        internal bool TrayProcessRunning { get; set; }
        internal string DefaultStorage { get; set; }
    }

    internal sealed class DeviceManagerHost
    {
        internal string DisplayAddress { get; set; }
        internal string CliAddress { get; set; }
        internal bool IsLocal { get; set; }

        public override string ToString()
        {
            return DisplayAddress ?? string.Empty;
        }
    }

    internal sealed class DeviceManagerControllerInstance
    {
        internal DeviceManagerHost Host { get; set; }
        internal string DisplayName { get; set; }
        internal string Container { get; set; }
        internal string Identifier { get; set; }
        internal string State { get; set; }
        internal string IpAddress { get; set; }

        public override string ToString()
        {
            return string.IsNullOrWhiteSpace(DisplayName)
                ? "未命名实例"
                : DisplayName;
        }
    }

    internal sealed class DeviceManagerConnection
    {
        internal string Address { get; set; }
        internal string Username { get; set; }
        internal string Password { get; set; }

        internal string EffectiveAddress
        {
            get
            {
                return string.IsNullOrWhiteSpace(Address)
                    ? "*"
                    : Address.Trim();
            }
        }

        internal void ClearSecret()
        {
            Password = null;
        }
    }

    internal sealed class DeviceManagerReportRequest
    {
        internal DeviceManagerConnection Connection { get; set; }
        internal string StorageId { get; set; }
        internal string InstanceIdentifiers { get; set; }
        internal string ReportNames { get; set; }
        internal string Destination { get; set; }
        internal bool IncludePerformanceLogs { get; set; }
        internal bool IncludeDumps { get; set; }
    }

    internal sealed class DeviceManagerCommandResult
    {
        internal bool Success { get; set; }
        internal int ExitCode { get; set; }
        internal bool TimedOut { get; set; }
        internal string Output { get; set; }
        internal string Message { get; set; }
    }

    internal sealed class DeviceManagerControllerQueryResult
    {
        internal bool Success { get; set; }
        internal int ExitCode { get; set; }
        internal bool TimedOut { get; set; }
        internal string Message { get; set; }
        internal IList<DeviceManagerControllerInstance> Instances
        {
            get;
            set;
        }
    }

    internal sealed class DeviceManagerInstanceUser
    {
        internal DeviceManagerControllerInstance Instance { get; set; }
        internal string Name { get; set; }

        public override string ToString()
        {
            return Name ?? string.Empty;
        }
    }

    internal sealed class DeviceManagerUserQueryResult
    {
        internal bool Success { get; set; }
        internal bool AuthenticationSucceeded { get; set; }
        internal bool UserListSucceeded { get; set; }
        internal DeviceManagerAuthenticationFailure Failure { get; set; }
        internal int ExitCode { get; set; }
        internal bool TimedOut { get; set; }
        internal string Message { get; set; }
        internal IList<DeviceManagerInstanceUser> Users { get; set; }
    }

    internal enum DeviceManagerAuthenticationFailure
    {
        None,
        InvalidCredentials,
        Throttled,
        PermissionDenied,
        Unreachable,
        TimedOut,
        CommandFailed,
    }

    internal sealed class DeviceManagerSelectionState
    {
        internal DeviceManagerHost Host { get; private set; }
        internal DeviceManagerControllerInstance Instance { get; private set; }
        internal DeviceManagerInstanceUser User { get; private set; }

        internal bool CanEnterPassword
        {
            get { return User != null; }
        }

        internal void SelectHost(DeviceManagerHost host)
        {
            Host = host;
            Instance = null;
            User = null;
        }

        internal bool SelectInstance(
            DeviceManagerControllerInstance instance)
        {
            if (instance == null)
            {
                Instance = null;
                User = null;
                return true;
            }
            if (!object.ReferenceEquals(instance.Host, Host))
            {
                return false;
            }
            Instance = instance;
            User = null;
            return true;
        }

        internal bool SelectUser(DeviceManagerInstanceUser user)
        {
            if (user == null)
            {
                User = null;
                return true;
            }
            if (!object.ReferenceEquals(user.Instance, Instance))
            {
                return false;
            }
            User = user;
            return true;
        }

        internal bool IsCurrentHost(DeviceManagerHost host)
        {
            return object.ReferenceEquals(Host, host);
        }

        internal bool IsCurrentInstance(
            DeviceManagerControllerInstance instance)
        {
            return object.ReferenceEquals(Instance, instance);
        }
    }

    internal sealed class DeviceManagerService
    {
        private static readonly Regex AnsiEscape = new Regex(
            @"\x1B(?:[@-_]|\[[0-?]*[ -/]*[@-~])",
            RegexOptions.Compiled);

        private readonly string executablePath;

        internal DeviceManagerService()
        {
            executablePath = LocateExecutable();
        }

        internal DeviceManagerStatus ReadStatus()
        {
            var found = File.Exists(executablePath);
            var version = string.Empty;
            if (found)
            {
                try
                {
                    version = FileVersionInfo
                        .GetVersionInfo(executablePath)
                        .FileVersion;
                }
                catch
                {
                    version = string.Empty;
                }
            }

            return new DeviceManagerStatus
            {
                Found = found,
                ExecutablePath = executablePath,
                ProductVersion = string.IsNullOrWhiteSpace(version)
                    ? "未知"
                    : version,
                TrayProcessRunning = IsTrayProcessRunning(),
                DefaultStorage = ReadDefaultStorage(),
            };
        }

        internal async Task<DeviceManagerControllerQueryResult>
            QueryControllerInstancesAsync(DeviceManagerHost host)
        {
            var command = await RunAsync(
                BuildControllerQueryArguments(host),
                30,
                "read-controller-instances");
            return new DeviceManagerControllerQueryResult
            {
                Success = command.Success,
                ExitCode = command.ExitCode,
                TimedOut = command.TimedOut,
                Message = command.Message,
                Instances = command.Success
                    ? ParseControllerInstances(host, command.Output)
                    : new List<DeviceManagerControllerInstance>(),
            };
        }

        internal IList<string> BuildControllerQueryArguments(
            DeviceManagerHost host)
        {
            var address = NormalizeControllerCliAddress(host);
            return new List<string>
            {
                "-controllers",
                "-show",
                "-address=" + address,
                "-timeout=20",
            };
        }

        internal IList<string> BuildUserQueryArguments(
            DeviceManagerControllerInstance instance)
        {
            ValidateSelectedControllerInstance(instance);
            return new List<string>
            {
                "-users",
                "-show",
                "-address=" + NormalizeControllerCliAddress(instance.Host),
                "-timeout=20",
            };
        }

        internal IList<string> BuildAuthenticatedUserQueryArguments(
            DeviceManagerControllerInstance instance,
            DeviceManagerConnection connection)
        {
            ValidateSelectedControllerInstance(instance);
            ValidateUserQueryCredentials(connection);
            return new List<string>
            {
                "-users",
                "-show",
                "-address=" + NormalizeControllerCliAddress(instance.Host),
                "-username=" + connection.Username.Trim(),
                "-password=" + connection.Password,
                "-timeout=20",
            };
        }

        internal IList<string> BuildAuthenticationProbeArguments(
            DeviceManagerControllerInstance instance,
            DeviceManagerConnection connection)
        {
            ValidateSelectedControllerInstance(instance);
            ValidateUserQueryCredentials(connection);
            return new List<string>
            {
                "-controllers",
                "-getrealtimeinstance",
                "-address=" + NormalizeControllerCliAddress(instance.Host),
                "-username=" + connection.Username.Trim(),
                "-password=" + connection.Password,
                "-timeout=20",
            };
        }

        internal IList<DeviceManagerControllerInstance>
            ParseControllerInstances(DeviceManagerHost host, string output)
        {
            if (host == null)
            {
                throw new ArgumentNullException("host");
            }

            var parsed = new List<DeviceManagerControllerInstance>();
            DeviceManagerControllerInstance current = null;
            var inInstanceTable = false;
            var nameIndex = -1;
            var containerIndex = -1;
            var identifierIndex = -1;
            var stateIndex = -1;
            var ipIndex = -1;
            var clean = CleanOutput(output);
            foreach (var rawLine in clean.Split(new[]
            {
                "\r\n",
                "\n",
            }, StringSplitOptions.None))
            {
                var cells = SplitTableCells(rawLine);
                if (!inInstanceTable)
                {
                    if (cells == null)
                    {
                        continue;
                    }

                    nameIndex = FindControllerColumn(
                        cells,
                        "name",
                        "displayname");
                    containerIndex = FindControllerColumn(
                        cells,
                        "container");
                    identifierIndex = FindControllerColumn(
                        cells,
                        "identifier",
                        "instanceidentifier");
                    stateIndex = FindControllerColumn(
                        cells,
                        "state",
                        "status");
                    ipIndex = FindControllerColumn(
                        cells,
                        "ip",
                        "ipaddress");
                    inInstanceTable = nameIndex >= 0 &&
                        identifierIndex >= 0;
                    continue;
                }

                if (current != null && IsTableBottom(rawLine))
                {
                    AddParsedController(parsed, current);
                    current = null;
                    break;
                }
                if (cells == null)
                {
                    continue;
                }

                var name = ReadControllerCell(cells, nameIndex);
                var container = ReadControllerCell(
                    cells,
                    containerIndex);
                var identifier = ReadControllerCell(
                    cells,
                    identifierIndex);
                var state = ReadControllerCell(cells, stateIndex);
                var ipAddress = ReadControllerCell(cells, ipIndex);
                if (string.IsNullOrWhiteSpace(name) &&
                    string.IsNullOrWhiteSpace(container) &&
                    string.IsNullOrWhiteSpace(identifier) &&
                    string.IsNullOrWhiteSpace(state) &&
                    string.IsNullOrWhiteSpace(ipAddress))
                {
                    continue;
                }

                if (current == null || IsControllerRecordStart(
                    current,
                    name,
                    container,
                    identifier,
                    state,
                    ipAddress))
                {
                    AddParsedController(parsed, current);
                    current = new DeviceManagerControllerInstance
                    {
                        Host = host,
                    };
                }

                current.DisplayName = AppendWrappedCell(
                    current.DisplayName,
                    name);
                current.Container = AppendWrappedCell(
                    current.Container,
                    container);
                current.Identifier = AppendWrappedCell(
                    current.Identifier,
                    identifier);
                current.State = AppendWrappedCell(current.State, state);
                current.IpAddress = AppendWrappedCell(
                    current.IpAddress,
                    ipAddress);
            }
            AddParsedController(parsed, current);

            var identifiers = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            return parsed
                .Where(instance => identifiers.Add(instance.Identifier))
                .OrderBy(
                    instance => instance.DisplayName,
                    StringComparer.OrdinalIgnoreCase)
                .ThenBy(
                    instance => instance.Identifier,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        internal async Task<DeviceManagerUserQueryResult>
            QueryInstanceUsersAsync(DeviceManagerControllerInstance instance)
        {
            var command = await RunAsync(
                BuildUserQueryArguments(instance),
                30,
                "read-instance-users");
            return new DeviceManagerUserQueryResult
            {
                Success = command.Success,
                AuthenticationSucceeded = false,
                UserListSucceeded = command.Success,
                Failure = command.Success
                    ? DeviceManagerAuthenticationFailure.None
                    : ClassifyAuthenticationFailure(command),
                ExitCode = command.ExitCode,
                TimedOut = command.TimedOut,
                Message = command.Success
                    ? "用户列表查询完成。"
                    : command.TimedOut
                        ? "用户列表查询超时。"
                        : "用户列表读取失败；KDM 可能要求认证。",
                Users = command.Success
                    ? ParseInstanceUsers(instance, command.Output)
                    : new List<DeviceManagerInstanceUser>(),
            };
        }

        internal async Task<DeviceManagerUserQueryResult>
            QueryInstanceUsersAsync(
                DeviceManagerControllerInstance instance,
                DeviceManagerConnection connection)
        {
            DeviceManagerCommandResult authenticationCommand;
            try
            {
                authenticationCommand = await RunAsync(
                    BuildAuthenticationProbeArguments(
                        instance,
                        connection),
                    30,
                    "authenticate-instance");
                if (!authenticationCommand.Success)
                {
                    var failure = ClassifyAuthenticationFailure(
                        authenticationCommand);
                    return new DeviceManagerUserQueryResult
                    {
                        Success = false,
                        AuthenticationSucceeded = false,
                        UserListSucceeded = false,
                        Failure = failure,
                        ExitCode = authenticationCommand.ExitCode,
                        TimedOut = authenticationCommand.TimedOut,
                        Message = AuthenticationFailureMessage(failure),
                        Users = new List<DeviceManagerInstanceUser>(),
                    };
                }

                var userCommand = await RunAsync(
                    BuildAuthenticatedUserQueryArguments(
                        instance,
                        connection),
                    30,
                    "read-authenticated-instance-users");
                var userFailure = userCommand.Success
                    ? DeviceManagerAuthenticationFailure.None
                    : ClassifyAuthenticationFailure(userCommand);
                return new DeviceManagerUserQueryResult
                {
                    Success = true,
                    AuthenticationSucceeded = true,
                    UserListSucceeded = userCommand.Success,
                    Failure = userFailure,
                    ExitCode = userCommand.ExitCode,
                    TimedOut = userCommand.TimedOut,
                    Message = userCommand.Success
                        ? "登录验证成功，用户列表查询完成。"
                        : userFailure ==
                            DeviceManagerAuthenticationFailure.PermissionDenied
                            ? "登录验证成功；当前身份无读取用户列表权限。"
                            : "登录验证成功；用户列表暂时不可用。",
                    Users = userCommand.Success
                        ? ParseInstanceUsers(instance, userCommand.Output)
                        : new List<DeviceManagerInstanceUser>(),
                };
            }
            finally
            {
                if (connection != null)
                {
                    connection.ClearSecret();
                }
            }
        }

        internal DeviceManagerAuthenticationFailure
            ClassifyAuthenticationFailure(DeviceManagerCommandResult command)
        {
            if (command == null)
            {
                return DeviceManagerAuthenticationFailure.CommandFailed;
            }
            if (command.TimedOut)
            {
                return DeviceManagerAuthenticationFailure.TimedOut;
            }
            var output = (command.Output ?? string.Empty).ToLowerInvariant();
            if (output.Contains("too many failed") ||
                output.Contains("resume in") ||
                output.Contains("throttl") ||
                output.Contains("locked out") ||
                output.Contains("temporarily locked"))
            {
                return DeviceManagerAuthenticationFailure.Throttled;
            }
            if (output.Contains("no valid authentication credentials") ||
                output.Contains("invalid credential") ||
                output.Contains("unauthenticated") ||
                output.Contains("login failed"))
            {
                return DeviceManagerAuthenticationFailure.InvalidCredentials;
            }
            if (output.Contains("permission denied") ||
                output.Contains("access denied") ||
                output.Contains("forbidden") ||
                output.Contains("not authorized"))
            {
                return DeviceManagerAuthenticationFailure.PermissionDenied;
            }
            if (output.Contains("connection refused") ||
                output.Contains("unreachable") ||
                output.Contains("could not connect") ||
                output.Contains("connection failed") ||
                output.Contains("unavailable"))
            {
                return DeviceManagerAuthenticationFailure.Unreachable;
            }
            return DeviceManagerAuthenticationFailure.CommandFailed;
        }

        private static string AuthenticationFailureMessage(
            DeviceManagerAuthenticationFailure failure)
        {
            switch (failure)
            {
                case DeviceManagerAuthenticationFailure.InvalidCredentials:
                    return "登录凭据未被 KDM 接受。";
                case DeviceManagerAuthenticationFailure.Throttled:
                    return "登录尝试已被 KDM 临时限制，请等待后再试。";
                case DeviceManagerAuthenticationFailure.PermissionDenied:
                    return "当前身份没有执行登录验证命令的权限。";
                case DeviceManagerAuthenticationFailure.Unreachable:
                    return "KDM 当前无法连接到目标。";
                case DeviceManagerAuthenticationFailure.TimedOut:
                    return "KDM 登录验证超时。";
                default:
                    return "KDM 登录验证失败。";
            }
        }

        internal IList<DeviceManagerHost> DiscoverControllerHosts()
        {
            var hosts = new Dictionary<string, DeviceManagerHost>(
                StringComparer.OrdinalIgnoreCase);
            var localHost = new DeviceManagerHost
            {
                DisplayAddress = "localhost:5018",
                CliAddress = "*",
                IsLocal = true,
            };
            hosts[localHost.CliAddress] = localHost;

            try
            {
                var workspacePath = LocateControllerManagerWorkspace();
                if (!File.Exists(workspacePath))
                {
                    return hosts.Values.ToList();
                }

                var serializer = new JavaScriptSerializer();
                var workspace = serializer.DeserializeObject(
                    File.ReadAllText(workspacePath, Encoding.UTF8)) as
                    IDictionary<string, object>;
                object connectionsValue;
                var connections = workspace != null &&
                    workspace.TryGetValue("Connections", out connectionsValue)
                    ? connectionsValue as object[]
                    : null;
                foreach (var value in connections ?? new object[0])
                {
                    var connection = value as IDictionary<string, object>;
                    if (connection == null)
                    {
                        continue;
                    }
                    var host = CreateWorkspaceHost(
                        ReadWorkspaceString(connection, "Address"),
                        ReadWorkspacePort(connection));
                    if (host != null && !hosts.ContainsKey(host.CliAddress))
                    {
                        hosts[host.CliAddress] = host;
                    }
                }
            }
            catch
            {
            }

            return hosts.Values
                .OrderBy(value => value.IsLocal ? 0 : 1)
                .ThenBy(
                    value => value.DisplayAddress,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        internal IList<DeviceManagerInstanceUser> ParseInstanceUsers(
            DeviceManagerControllerInstance instance,
            string output)
        {
            ValidateSelectedControllerInstance(instance);
            var values = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            var clean = CleanOutput(output);
            foreach (var rawLine in clean.Split(new[]
            {
                "\r\n",
                "\n",
            }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = rawLine.Trim();
                var named = Regex.Match(
                    line,
                    @"^USER\s*:\s*(?<value>.+?)\s*$",
                    RegexOptions.IgnoreCase);
                if (named.Success)
                {
                    var value = named.Groups["value"].Value.Trim();
                    if (value.Length > 0 &&
                        value.Length <= 256 &&
                        !string.Equals(
                            value,
                            "<unknown>",
                            StringComparison.OrdinalIgnoreCase) &&
                        !value.Any(char.IsControl))
                    {
                        values.Add(value);
                    }
                }
            }
            return values
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .Select(value => new DeviceManagerInstanceUser
                {
                    Instance = instance,
                    Name = value,
                })
                .ToList();
        }

        internal Task<DeviceManagerCommandResult> QueryRealtimeAsync(
            DeviceManagerConnection connection)
        {
            var arguments = new List<string>
            {
                "-controllers",
                "-getrealtimeinstance",
            };
            AppendConnection(arguments, connection);
            AppendOption(arguments, "-timeout", "20");
            return RunAsync(arguments, 30, "read-realtime-instance");
        }

        internal Task<DeviceManagerCommandResult> ShowReportsAsync(
            DeviceManagerConnection connection)
        {
            return RunAsync(
                BuildShowReportsArguments(connection),
                60,
                "show-reports");
        }

        internal IList<string> BuildShowReportsArguments(
            DeviceManagerConnection connection)
        {
            var arguments = new List<string>
            {
                "-reporting",
                "-showreportscommand",
            };
            AppendConnection(arguments, connection);
            AppendOption(arguments, "-timeout", "45");
            return arguments;
        }

        internal Task<DeviceManagerCommandResult> CreateReportAsync(
            DeviceManagerReportRequest request)
        {
            var invalid = ValidateCreateReportRequest(request);
            if (invalid != null)
            {
                return Task.FromResult(invalid);
            }
            return RunAsync(
                BuildCreateReportArguments(request),
                660,
                "create-report");
        }

        internal IList<string> BuildCreateReportArguments(
            DeviceManagerReportRequest request)
        {
            var arguments = new List<string>
            {
                "-reporting",
                "-createreportcommand",
            };
            AppendOption(
                arguments,
                "-storageid",
                request == null ? null : request.StorageId);
            AppendOption(
                arguments,
                "-target_instances",
                request == null ? null : request.InstanceIdentifiers);
            if (request != null && request.IncludePerformanceLogs)
            {
                AppendOption(arguments, "-with_perf_logs", "true");
            }
            if (request != null && request.IncludeDumps)
            {
                AppendOption(arguments, "-with_dumps", "true");
            }
            AppendOption(
                arguments,
                "-download",
                request == null ? null : request.Destination);
            AppendConnection(
                arguments,
                request == null ? null : request.Connection);
            AppendOption(arguments, "-timeout", "600");
            return arguments;
        }

        internal Task<DeviceManagerCommandResult> DownloadReportsAsync(
            DeviceManagerReportRequest request)
        {
            var invalid = ValidateDownloadReportsRequest(request);
            if (invalid != null)
            {
                return Task.FromResult(invalid);
            }
            return RunAsync(
                BuildDownloadReportsArguments(request),
                360,
                "download-reports");
        }

        internal IList<string> BuildDownloadReportsArguments(
            DeviceManagerReportRequest request)
        {
            var arguments = new List<string>
            {
                "-reporting",
                "-downloadreportscommand",
            };
            AppendOption(
                arguments,
                "-reports",
                request == null ? null : request.ReportNames);
            AppendOption(
                arguments,
                "-download",
                request == null ? null : request.Destination);
            AppendConnection(
                arguments,
                request == null ? null : request.Connection);
            AppendOption(arguments, "-timeout", "300");
            return arguments;
        }

        private static DeviceManagerCommandResult ValidateCreateReportRequest(
            DeviceManagerReportRequest request)
        {
            if (request == null)
            {
                return Failure("诊断包请求无效。", -1, false);
            }
            if (string.IsNullOrWhiteSpace(request.StorageId))
            {
                return Failure(
                    "存储区 ID 不能为空；请刷新状态或填写有效的 Storage ID。",
                    -1,
                    false);
            }
            if (string.IsNullOrWhiteSpace(request.InstanceIdentifiers))
            {
                return Failure("请先读取并选择控制器实例。", -1, false);
            }
            if (string.IsNullOrWhiteSpace(request.Destination))
            {
                return Failure("请选择诊断包保存目录。", -1, false);
            }
            return null;
        }

        private static DeviceManagerCommandResult ValidateDownloadReportsRequest(
            DeviceManagerReportRequest request)
        {
            if (request == null)
            {
                return Failure("诊断报告下载请求无效。", -1, false);
            }
            if (string.IsNullOrWhiteSpace(request.ReportNames))
            {
                return Failure("请先填写要下载的报告名。", -1, false);
            }
            if (string.IsNullOrWhiteSpace(request.Destination))
            {
                return Failure("请选择诊断包保存目录。", -1, false);
            }
            return null;
        }

        internal OperationResult OpenOfficialConsole()
        {
            if (!File.Exists(executablePath))
            {
                return OperationResult.Fail(
                    "未找到 KUKA.DeviceManager Console，请先在路径设置中确认软件是否已安装。");
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = executablePath,
                    WorkingDirectory = Path.GetDirectoryName(executablePath),
                    UseShellExecute = true,
                });
                ToolboxAuditLog.Write(
                    "device-manager",
                    "open-official-console",
                    true,
                    "已由用户主动打开官方控制台。");
                return OperationResult.Ok(
                    "已打开 KUKA.DeviceManager Console。",
                    null);
            }
            catch (Exception ex)
            {
                ToolboxAuditLog.Write(
                    "device-manager",
                    "open-official-console",
                    false,
                    "官方控制台启动失败。");
                return OperationResult.Fail(
                    "无法打开官方控制台：" + ex.Message);
            }
        }

        internal string DefaultDownloadDirectory()
        {
            var userProfile = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile);
            return Path.Combine(
                userProfile,
                "Downloads",
                "KUKA-Diagnostics");
        }

        private Task<DeviceManagerCommandResult> RunAsync(
            IList<string> arguments,
            int timeoutSeconds,
            string operation)
        {
            return Task.Run(() =>
                Run(arguments, timeoutSeconds, operation));
        }

        private DeviceManagerCommandResult Run(
            IList<string> arguments,
            int timeoutSeconds,
            string operation)
        {
            if (!File.Exists(executablePath))
            {
                return Failure(
                    "未找到 KUKA.DeviceManager Console。",
                    -1,
                    false);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = JoinArguments(arguments),
                WorkingDirectory = Path.GetDirectoryName(executablePath),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            try
            {
                using (var process = new Process { StartInfo = startInfo })
                {
                    process.Start();
                    var standardOutput = ReadAllBytesAsync(
                        process.StandardOutput.BaseStream);
                    var standardError = ReadAllBytesAsync(
                        process.StandardError.BaseStream);
                    var completed = process.WaitForExit(
                        Math.Max(1, timeoutSeconds) * 1000);
                    if (!completed)
                    {
                        try
                        {
                            process.Kill();
                        }
                        catch
                        {
                        }
                    }
                    try
                    {
                        Task.WaitAll(
                            new Task[] { standardOutput, standardError },
                            5000);
                    }
                    catch
                    {
                    }

                    var output = CleanOutput(
                        DecodeProcessOutput(
                            SafeTaskResult(standardOutput)) +
                        Environment.NewLine +
                        DecodeProcessOutput(
                            SafeTaskResult(standardError)));
                    var exitCode = completed ? process.ExitCode : -2;
                    var success = completed && exitCode == 0;
                    var result = new DeviceManagerCommandResult
                    {
                        Success = success,
                        ExitCode = exitCode,
                        TimedOut = !completed,
                        Output = output,
                        Message = !completed
                            ? "控制台命令执行超时。"
                            : success
                                ? "控制台命令执行完成。"
                                : "控制台命令返回错误，请查看输出。",
                    };
                    ToolboxAuditLog.Write(
                        "device-manager",
                        operation,
                        success,
                        result.Message,
                        null,
                        exitCode);
                    return result;
                }
            }
            catch (Exception ex)
            {
                ToolboxAuditLog.Write(
                    "device-manager",
                    operation,
                    false,
                    "控制台命令启动失败。");
                return Failure(
                    "控制台命令启动失败：" + ex.Message,
                    -1,
                    false);
            }
        }

        private static DeviceManagerCommandResult Failure(
            string message,
            int exitCode,
            bool timedOut)
        {
            return new DeviceManagerCommandResult
            {
                Success = false,
                ExitCode = exitCode,
                TimedOut = timedOut,
                Output = string.Empty,
                Message = message,
            };
        }

        private static async Task<byte[]> ReadAllBytesAsync(Stream stream)
        {
            using (var buffer = new MemoryStream())
            {
                await stream.CopyToAsync(buffer);
                return buffer.ToArray();
            }
        }

        private static string DecodeProcessOutput(byte[] value)
        {
            var bytes = value ?? new byte[0];
            if (bytes.Length == 0)
            {
                return string.Empty;
            }
            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.Default.GetString(bytes);
            }
        }

        private static void AppendConnection(
            ICollection<string> arguments,
            DeviceManagerConnection connection)
        {
            var target = connection ?? new DeviceManagerConnection();
            AppendOption(arguments, "-address", target.EffectiveAddress);
            AppendOption(arguments, "-username", target.Username);
            AppendExactOption(arguments, "-password", target.Password);
        }

        private static void AppendOption(
            ICollection<string> arguments,
            string name,
            string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }
            arguments.Add(name + "=" + value.Trim());
        }

        private static void AppendExactOption(
            ICollection<string> arguments,
            string name,
            string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }
            arguments.Add(name + "=" + value);
        }

        private static string JoinArguments(IEnumerable<string> arguments)
        {
            return string.Join(
                " ",
                (arguments ?? Enumerable.Empty<string>())
                    .Select(QuoteArgument));
        }

        private static string QuoteArgument(string value)
        {
            var argument = value ?? string.Empty;
            if (argument != "*" &&
                argument.Length > 0 &&
                argument.All(character =>
                    !char.IsWhiteSpace(character) &&
                    character != '"'))
            {
                return argument;
            }

            var result = new StringBuilder();
            result.Append('"');
            var backslashes = 0;
            foreach (var character in argument)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (character == '"')
                {
                    result.Append('\\', backslashes * 2 + 1);
                    result.Append('"');
                    backslashes = 0;
                    continue;
                }
                result.Append('\\', backslashes);
                backslashes = 0;
                result.Append(character);
            }
            result.Append('\\', backslashes * 2);
            result.Append('"');
            return result.ToString();
        }

        private static string LocateControllerManagerWorkspace()
        {
            var overridePath = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_CONTROLLER_MANAGER_WORKSPACE");
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                try
                {
                    return Path.GetFullPath(overridePath.Trim());
                }
                catch
                {
                }
            }

            return Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData),
                "KUKA",
                "iiQWorks.Cockpit.ControllerManager",
                "Workspace.json");
        }

        private static string NormalizeControllerCliAddress(
            DeviceManagerHost host)
        {
            if (host == null)
            {
                throw new ArgumentNullException("host");
            }
            var value = (host.CliAddress ?? string.Empty).Trim();
            if (string.Equals(value, "*", StringComparison.Ordinal))
            {
                return value;
            }

            var match = Regex.Match(
                value,
                @"^(?:\[(?<ipv6>[^\]]+)\]|(?<host>[^:]+)):(?<port>\d{1,5})$",
                RegexOptions.CultureInvariant);
            int port;
            if (!match.Success || !int.TryParse(
                match.Groups["port"].Value,
                out port))
            {
                throw new ArgumentException(
                    "Controller Manager host is invalid.",
                    "host");
            }

            var address = match.Groups["ipv6"].Success
                ? match.Groups["ipv6"].Value
                : match.Groups["host"].Value;
            var validated = CreateWorkspaceHost(address, port);
            if (validated == null || !string.Equals(
                validated.CliAddress,
                value,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Controller Manager host is invalid.",
                    "host");
            }
            return validated.CliAddress;
        }

        private static void ValidateSelectedControllerInstance(
            DeviceManagerControllerInstance instance)
        {
            if (instance == null)
            {
                throw new ArgumentNullException("instance");
            }
            if (string.IsNullOrWhiteSpace(instance.Identifier))
            {
                throw new ArgumentException(
                    "The selected controller instance is invalid.",
                    "instance");
            }
            NormalizeControllerCliAddress(instance.Host);
        }

        private static void ValidateUserQueryCredentials(
            DeviceManagerConnection connection)
        {
            if (connection == null)
            {
                throw new ArgumentNullException("connection");
            }
            var username = (connection.Username ?? string.Empty).Trim();
            if (username.Length == 0 ||
                username.Length > 256 ||
                username.Any(char.IsControl))
            {
                throw new ArgumentException(
                    "The device username is invalid.",
                    "connection");
            }
            var password = connection.Password ?? string.Empty;
            if (password.Length == 0 ||
                password.Length > 1024 ||
                password.Any(char.IsControl))
            {
                throw new ArgumentException(
                    "The device password is invalid.",
                    "connection");
            }
        }

        private static IList<string> SplitTableCells(string line)
        {
            var value = line ?? string.Empty;
            var delimiter = value.IndexOf('│') >= 0 ? '│' : '|';
            if (value.IndexOf(delimiter) < 0)
            {
                return null;
            }
            var parts = value.Split(delimiter);
            if (parts.Length < 3)
            {
                return null;
            }
            return parts
                .Skip(1)
                .Take(parts.Length - 2)
                .Select(cell => cell.Trim())
                .ToList();
        }

        private static int FindControllerColumn(
            IList<string> cells,
            params string[] names)
        {
            for (var index = 0; index < (cells == null ? 0 : cells.Count);
                index++)
            {
                var normalized = Regex.Replace(
                        cells[index] ?? string.Empty,
                        @"\s+",
                        string.Empty)
                    .ToLowerInvariant();
                if ((names ?? new string[0]).Contains(
                    normalized,
                    StringComparer.OrdinalIgnoreCase))
                {
                    return index;
                }
            }
            return -1;
        }

        private static bool IsTableBottom(string line)
        {
            var value = (line ?? string.Empty).Trim();
            return value.StartsWith("└", StringComparison.Ordinal) ||
                (value.StartsWith("+", StringComparison.Ordinal) &&
                 value.EndsWith("+", StringComparison.Ordinal) &&
                 value.IndexOf('-') >= 0);
        }

        private static string ReadControllerCell(
            IList<string> cells,
            int index)
        {
            return cells != null && index >= 0 && index < cells.Count
                ? (cells[index] ?? string.Empty).Trim()
                : string.Empty;
        }

        private static bool IsControllerRecordStart(
            DeviceManagerControllerInstance current,
            string name,
            string container,
            string identifier,
            string state,
            string ipAddress)
        {
            if (string.IsNullOrWhiteSpace(identifier))
            {
                return false;
            }
            if (!string.IsNullOrWhiteSpace(state))
            {
                return true;
            }

            Guid completedIdentifier;
            return current != null &&
                Guid.TryParse(
                    current.Identifier,
                    out completedIdentifier) &&
                !string.IsNullOrWhiteSpace(name) &&
                !string.IsNullOrWhiteSpace(container) &&
                !string.IsNullOrWhiteSpace(ipAddress);
        }

        private static string AppendWrappedCell(
            string current,
            string continuation)
        {
            var value = (continuation ?? string.Empty).Trim();
            if (value.Length == 0)
            {
                return current ?? string.Empty;
            }
            return (current ?? string.Empty) + value;
        }

        private static void AddParsedController(
            ICollection<DeviceManagerControllerInstance> values,
            DeviceManagerControllerInstance instance)
        {
            if (values == null || instance == null)
            {
                return;
            }
            instance.Identifier = (instance.Identifier ?? string.Empty).Trim();
            if (instance.Identifier.Length == 0)
            {
                return;
            }
            instance.DisplayName = string.IsNullOrWhiteSpace(
                    instance.DisplayName)
                ? "未命名实例"
                : instance.DisplayName.Trim();
            instance.Container = (instance.Container ?? string.Empty).Trim();
            instance.State = (instance.State ?? string.Empty).Trim();
            instance.IpAddress = (instance.IpAddress ?? string.Empty).Trim();
            values.Add(instance);
        }

        private static string ReadWorkspaceString(
            IDictionary<string, object> values,
            string name)
        {
            object value;
            return values != null &&
                values.TryGetValue(name, out value) &&
                value != null
                ? Convert.ToString(value)
                : string.Empty;
        }

        private static int ReadWorkspacePort(
            IDictionary<string, object> values)
        {
            object value;
            if (values == null || !values.TryGetValue("Port", out value))
            {
                return 5018;
            }
            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return 0;
            }
        }

        private static DeviceManagerHost CreateWorkspaceHost(
            string address,
            int port)
        {
            var value = (address ?? string.Empty).Trim();
            if (port < 1 || port > 65535 ||
                string.IsNullOrWhiteSpace(value) ||
                value.Any(char.IsWhiteSpace) ||
                value.IndexOf('/') >= 0 ||
                value.IndexOf('\\') >= 0)
            {
                return null;
            }

            IPAddress parsedAddress;
            if (IPAddress.TryParse(value, out parsedAddress))
            {
                if (IPAddress.IsLoopback(parsedAddress))
                {
                    return null;
                }
                var bytes = parsedAddress.GetAddressBytes();
                if (bytes.Length == 4 &&
                    (bytes[0] == 0 ||
                     bytes[0] >= 224 ||
                     (bytes[0] == 169 && bytes[1] == 254) ||
                     bytes[3] == 0 ||
                     bytes[3] == 255))
                {
                    return null;
                }
                if (bytes.Length == 16 &&
                    (parsedAddress.Equals(IPAddress.IPv6Any) ||
                     parsedAddress.Equals(IPAddress.IPv6None) ||
                     parsedAddress.IsIPv6LinkLocal ||
                     parsedAddress.IsIPv6Multicast))
                {
                    return null;
                }
            }
            else
            {
                if (string.Equals(
                        value,
                        "localhost",
                        StringComparison.OrdinalIgnoreCase) ||
                    Uri.CheckHostName(value) != UriHostNameType.Dns)
                {
                    return null;
                }
            }

            var displayHost = parsedAddress != null &&
                parsedAddress.AddressFamily ==
                    System.Net.Sockets.AddressFamily.InterNetworkV6
                ? "[" + parsedAddress + "]"
                : value;
            var displayAddress = displayHost + ":" + port;
            return new DeviceManagerHost
            {
                DisplayAddress = displayAddress,
                CliAddress = displayAddress,
                IsLocal = false,
            };
        }

        private static byte[] SafeTaskResult(Task<byte[]> task)
        {
            if (task == null ||
                task.Status != TaskStatus.RanToCompletion)
            {
                return new byte[0];
            }
            return task.Result ?? new byte[0];
        }

        private static string CleanOutput(string value)
        {
            var clean = AnsiEscape.Replace(value ?? string.Empty, string.Empty);
            clean = clean.Replace("\0", string.Empty);
            return clean.Trim();
        }

        private static string LocateExecutable()
        {
            var overridePath = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_KDMC_PATH");
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                try
                {
                    return Path.GetFullPath(overridePath);
                }
                catch
                {
                }
            }

            var roots = new[]
            {
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFilesX86),
            };
            foreach (var root in roots.Where(value =>
                !string.IsNullOrWhiteSpace(value)))
            {
                var candidate = Path.Combine(
                    root,
                    "KUKA",
                    "KUKA.DeviceManager",
                    "kdmc.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            return Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.ProgramFiles),
                "KUKA",
                "KUKA.DeviceManager",
                "kdmc.exe");
        }

        private bool IsTrayProcessRunning()
        {
            try
            {
                return Process.GetProcesses().Any(process =>
                {
                    try
                    {
                        return string.Equals(
                                process.ProcessName,
                                "Kuka.DeviceManager",
                                StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(
                                process.ProcessName,
                                "KUKA.DeviceManager.TrayApplication",
                                StringComparison.OrdinalIgnoreCase);
                    }
                    finally
                    {
                        process.Dispose();
                    }
                });
            }
            catch
            {
                return false;
            }
        }

        private string ReadDefaultStorage()
        {
            if (!File.Exists(executablePath))
            {
                return "KUKA-DATA";
            }
            try
            {
                var path = Path.Combine(
                    Path.GetDirectoryName(executablePath),
                    "kdmc.settings.json");
                if (!File.Exists(path))
                {
                    return "KUKA-DATA";
                }
                var content = File.ReadAllText(path, Encoding.UTF8);
                var match = Regex.Match(
                    content,
                    "\"defaultStorage\"\\s*:\\s*\"(?<value>[^\"]+)\"",
                    RegexOptions.IgnoreCase);
                return match.Success
                    ? match.Groups["value"].Value
                    : "KUKA-DATA";
            }
            catch
            {
                return "KUKA-DATA";
            }
        }
    }
}
