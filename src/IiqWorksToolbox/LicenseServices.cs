using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace IiqWorksToolbox
{
    internal sealed class LicenseKeyInfo
    {
        internal string ProductKey { get; set; }
        internal string ProductName { get; set; }
        internal string State { get; set; }

        public override string ToString()
        {
            var name = string.IsNullOrWhiteSpace(ProductName)
                ? "许可证"
                : ProductName;
            return name + " · " + LicenseStatusInfo.MaskProductKey(ProductKey) +
                (string.IsNullOrWhiteSpace(State) ? string.Empty : " · " + State);
        }
    }

    internal sealed class CommuterLicenseInfo
    {
        internal int Index { get; set; }
        internal string ProductName { get; set; }
        internal string Expiration { get; set; }

        public override string ToString()
        {
            return Index.ToString(CultureInfo.InvariantCulture) + " · " +
                (string.IsNullOrWhiteSpace(ProductName)
                    ? "已借用许可证"
                    : ProductName) +
                (string.IsNullOrWhiteSpace(Expiration)
                    ? string.Empty
                    : " · 到期 " + Expiration);
        }
    }

    internal sealed class LicenseStatusInfo
    {
        private static readonly Regex ProductKeyPattern = new Regex(
            @"(?i)\b[A-Z0-9]{4,5}(?:-[A-Z0-9]{4,5}){2}-[A-Z0-9]{1,5}\b",
            RegexOptions.Compiled);

        internal bool ActivatorFound { get; set; }
        internal int ExitCode { get; set; }
        internal string Summary { get; set; }
        internal string DiagnosticSummary { get; set; }
        internal string SanitizedDetails { get; set; }
        internal int ActivatedProductKeyCount { get; set; }
        internal bool? NetworkServerEnabled { get; set; }
        internal string NetworkServerHost { get; set; }
        internal List<LicenseKeyInfo> ProductKeys { get; private set; }
        internal List<CommuterLicenseInfo> CommuterLicenses { get; private set; }

        internal LicenseStatusInfo()
        {
            ProductKeys = new List<LicenseKeyInfo>();
            CommuterLicenses = new List<CommuterLicenseInfo>();
        }

        internal static string Sanitize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            return ProductKeyPattern.Replace(
                value,
                match => MaskProductKey(match.Value));
        }

        internal static string MaskProductKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length < 9)
            {
                return "****";
            }

            var parts = value.Split('-');
            return parts.Length == 4
                ? parts[0] + "-****-****-" + parts[3]
                : "****" + value.Substring(value.Length - 4);
        }

        internal static IEnumerable<string> ExtractProductKeys(string value)
        {
            return ProductKeyPattern.Matches(value ?? string.Empty)
                .Cast<Match>()
                .Select(match => match.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase);
        }

        internal static bool IsActivatedState(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var state = value.Trim();
            return string.Equals(
                    state,
                    "Activated",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    state,
                    "Active",
                    StringComparison.OrdinalIgnoreCase) ||
                state.IndexOf("已激活", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    internal sealed partial class ToolboxService
    {
        internal LicenseStatusInfo ReadLicenseStatus()
        {
            var status = new LicenseStatusInfo
            {
                ActivatorFound = File.Exists(paths.ActivatorPath),
            };
            if (!status.ActivatorFound)
            {
                status.ExitCode = -1;
                status.Summary = "未安装/未找到许可证工具，可在“路径设置”中指定。";
                status.SanitizedDetails = "VcActivatorCmd.exe 未找到：\r\n" +
                    paths.ActivatorPath;
                return status;
            }

            string output;
            status.ExitCode = RunActivatorCapture(
                "-Q -k -c -s -a",
                out output);
            ParseLicenseStatus(output, status);
            FinalizeLicenseStatus(output, status);
            status.Summary = status.ExitCode == 0
                ? "已读取 " + status.ProductKeys.Count +
                    " 条产品密钥记录（已激活 " +
                    status.ActivatedProductKeyCount + " 条），" +
                    status.CommuterLicenses.Count + " 个借用记录。"
                : "许可证状态读取失败，退出码：" +
                    status.ExitCode.ToString(CultureInfo.InvariantCulture);
            return status;
        }

        internal static LicenseStatusInfo AnalyzeLicenseStatusOutput(
            string output)
        {
            var status = new LicenseStatusInfo
            {
                ActivatorFound = true,
                ExitCode = 0,
            };
            ParseLicenseStatus(output, status);
            FinalizeLicenseStatus(output, status);
            status.Summary = "已读取 " + status.ProductKeys.Count +
                " 条产品密钥记录（已激活 " +
                status.ActivatedProductKeyCount + " 条），" +
                status.CommuterLicenses.Count + " 个借用记录。";
            return status;
        }

        internal OperationResult SynchronizeLicenses()
        {
            return RunLicenseOperation(
                "同步许可证状态",
                "-Y -o -z",
                true);
        }

        internal OperationResult RenewLicenses()
        {
            return RunLicenseOperation(
                "续期许可证",
                "-N all -o -z",
                true);
        }

        internal OperationResult DeactivateLicense(string productKey)
        {
            if (!IsSafeLicenseToken(productKey))
            {
                return OperationResult.Fail("未选择有效的产品密钥。");
            }

            return RunLicenseOperation(
                "停用许可证",
                "-D " + QuoteArgument(productKey) + " -o -z",
                true);
        }

        internal OperationResult RemoveLicense(string productKey)
        {
            if (!IsSafeLicenseToken(productKey))
            {
                return OperationResult.Fail("未选择有效的产品密钥。");
            }

            return RunLicenseOperation(
                "移除已停用许可证",
                "-R " + QuoteArgument(productKey) + " -z",
                true);
        }

        internal OperationResult ReplaceLicense(
            string currentProductKey,
            string newProductKey)
        {
            if (!IsSafeLicenseToken(currentProductKey) ||
                !IsSafeLicenseToken(newProductKey))
            {
                return OperationResult.Fail("当前密钥或新密钥格式无效。");
            }

            var blockers = GetBlockingProcesses();
            if (blockers.Count > 0)
            {
                return OperationResult.Fail(
                    "检测到仿真相关进程，未更换许可证：" +
                    string.Join("、", blockers));
            }

            string ignored;
            var validation = RunActivatorCapture(
                "-V " + QuoteArgument(newProductKey.Trim()) + " -o -z",
                out ignored);
            ignored = null;
            if (validation != 0)
            {
                return OperationResult.Fail(
                    "新密钥在线验证失败，当前许可证未改变。退出码：" +
                    validation.ToString(CultureInfo.InvariantCulture));
            }

            var deactivation = RunActivatorCapture(
                "-D " + QuoteArgument(currentProductKey.Trim()) + " -o -z",
                out ignored);
            ignored = null;
            if (deactivation != 0)
            {
                return OperationResult.Fail(
                    "当前许可证停用失败，新密钥未激活。退出码：" +
                    deactivation.ToString(CultureInfo.InvariantCulture));
            }

            var activation = RunActivatorCapture(
                "-A " + QuoteArgument(newProductKey.Trim()) + " -o -z",
                out ignored);
            ignored = null;
            if (activation == 0)
            {
                return OperationResult.Ok("许可证更换成功。", null);
            }

            var rollback = RunActivatorCapture(
                "-A " + QuoteArgument(currentProductKey.Trim()) + " -o -z",
                out ignored);
            ignored = null;
            return OperationResult.Fail(
                "新许可证激活失败；" +
                (rollback == 0
                    ? "原许可证已自动恢复。"
                    : "原许可证自动恢复也失败，请立即联系许可证管理员。") +
                " 新密钥激活退出码：" +
                activation.ToString(CultureInfo.InvariantCulture));
        }

        internal OperationResult ConfigureNetworkLicenseServer(
            string serverSpecification)
        {
            var value = (serverSpecification ?? string.Empty).Trim();
            if (value != "-" &&
                !Regex.IsMatch(value, @"^[A-Za-z0-9._-]+:\d{1,5}$"))
            {
                return OperationResult.Fail(
                    "服务器格式应为 host:port；输入 - 可停用网络许可证服务器。");
            }

            return RunLicenseOperation(
                value == "-" ? "停用网络许可证服务器" : "保存网络许可证服务器",
                "-S " + QuoteArgument(value),
                true);
        }

        internal OperationResult BorrowLicense(
            string productOrKey,
            int days)
        {
            var target = (productOrKey ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(target) ||
                target.IndexOfAny(new[] { '\r', '\n', '"' }) >= 0)
            {
                return OperationResult.Fail("请输入产品名称或选择网络产品密钥。");
            }
            if (days < 1 || days > 365)
            {
                return OperationResult.Fail("借用天数必须在 1 到 365 之间。");
            }

            return RunLicenseOperation(
                "借用许可证",
                "-O " + QuoteArgument(target) + " -d " +
                    days.ToString(CultureInfo.InvariantCulture) + " -z",
                true);
        }

        internal OperationResult ReturnBorrowedLicense(int index)
        {
            if (index < 1)
            {
                return OperationResult.Fail("请选择有效的借用记录。");
            }

            return RunLicenseOperation(
                "归还借用许可证",
                "-I " + index.ToString(CultureInfo.InvariantCulture) + " -z",
                true);
        }

        internal OperationResult ReturnAllBorrowedLicenses()
        {
            return RunLicenseOperation(
                "归还全部借用许可证",
                "-I all -z",
                true);
        }

        private OperationResult RunLicenseOperation(
            string operation,
            string arguments,
            bool requireSimClosed)
        {
            if (!File.Exists(paths.ActivatorPath))
            {
                return OperationResult.Fail(
                    "未安装/未找到许可证工具。请在“路径设置”中指定 VcActivatorCmd.exe。");
            }
            if (requireSimClosed)
            {
                var blockers = GetBlockingProcesses();
                if (blockers.Count > 0)
                {
                    return OperationResult.Fail(
                        "检测到仿真相关进程，未执行" + operation + "：" +
                        string.Join("、", blockers));
                }
            }

            string output;
            var exitCode = RunActivatorCapture(arguments, out output);
            var safe = LicenseStatusInfo.Sanitize(output).Trim();
            output = null;
            return exitCode == 0
                ? OperationResult.Ok(
                    operation + "成功。" +
                    (string.IsNullOrWhiteSpace(safe) ? string.Empty : " " + safe),
                    null)
                : OperationResult.Fail(
                    operation + "失败，退出码：" +
                    exitCode.ToString(CultureInfo.InvariantCulture) +
                    (string.IsNullOrWhiteSpace(safe) ? string.Empty : "。" + safe));
        }

        private int RunActivatorCapture(string arguments, out string output)
        {
            output = string.Empty;
            if (!File.Exists(paths.ActivatorPath))
            {
                return -1;
            }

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

                var stdout = process.StandardOutput.ReadToEnd();
                var stderr = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(120000))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                    }
                    output = "许可证工具执行超时。";
                    return -2;
                }

                output = (stdout + Environment.NewLine + stderr).Trim();
                return process.ExitCode;
            }
        }

        private static bool IsSafeLicenseToken(string value)
        {
            return !string.IsNullOrWhiteSpace(value) &&
                Regex.IsMatch(value.Trim(), @"^[A-Za-z0-9-]{8,80}$");
        }

        private static void ParseLicenseStatus(
            string output,
            LicenseStatusInfo status)
        {
            var lines = (output ?? string.Empty)
                .Replace("\r\n", "\n")
                .Split('\n');
            foreach (var key in LicenseStatusInfo.ExtractProductKeys(output))
            {
                var info = new LicenseKeyInfo { ProductKey = key };
                var keyLine = Array.FindIndex(
                    lines,
                    line => line.IndexOf(
                        key,
                        StringComparison.OrdinalIgnoreCase) >= 0);
                if (keyLine >= 0)
                {
                    for (var offset = 1;
                        offset <= 8 && keyLine + offset < lines.Length;
                        offset++)
                    {
                        var line = lines[keyLine + offset].Trim();
                        if (LicenseStatusInfo
                            .ExtractProductKeys(line)
                            .Any())
                        {
                            break;
                        }
                        if (line.StartsWith(
                            "Product:",
                            StringComparison.OrdinalIgnoreCase) ||
                            line.StartsWith(
                                "Product name:",
                                StringComparison.OrdinalIgnoreCase))
                        {
                            info.ProductName =
                                line.Substring(line.IndexOf(':') + 1).Trim();
                        }
                        if (line.StartsWith(
                            "State:",
                            StringComparison.OrdinalIgnoreCase))
                        {
                            info.State =
                                line.Substring(line.IndexOf(':') + 1).Trim();
                        }
                        if (!string.IsNullOrWhiteSpace(info.ProductName) &&
                            !string.IsNullOrWhiteSpace(info.State))
                        {
                            break;
                        }
                    }
                }
                status.ProductKeys.Add(info);
            }

            var commuterPattern = new Regex(
                @"(?i)Commuter\s+code\s+(\d+)");
            for (var index = 0; index < lines.Length; index++)
            {
                var match = commuterPattern.Match(lines[index]);
                int commuterIndex;
                if (!match.Success ||
                    !int.TryParse(match.Groups[1].Value, out commuterIndex))
                {
                    continue;
                }

                var commuter = new CommuterLicenseInfo
                {
                    Index = commuterIndex,
                };
                for (var offset = 1;
                    offset <= 8 && index + offset < lines.Length;
                    offset++)
                {
                    var line = lines[index + offset].Trim();
                    if (line.StartsWith(
                        "Product:",
                        StringComparison.OrdinalIgnoreCase))
                    {
                        commuter.ProductName =
                            line.Substring(line.IndexOf(':') + 1).Trim();
                    }
                    if (line.StartsWith(
                        "Expiration",
                        StringComparison.OrdinalIgnoreCase) &&
                        line.Contains(":"))
                    {
                        commuter.Expiration =
                            line.Substring(line.IndexOf(':') + 1).Trim();
                    }
                }
                status.CommuterLicenses.Add(commuter);
            }

            status.NetworkServerEnabled = ReadOptionalBooleanSetting(
                lines,
                "Use network server",
                "Network server enabled");
            status.NetworkServerHost = NormalizeOptionalSetting(
                ReadSetting(
                    lines,
                    "Server host",
                    "Network server host",
                    "License server host"));
        }

        private static void FinalizeLicenseStatus(
            string output,
            LicenseStatusInfo status)
        {
            status.SanitizedDetails =
                LicenseStatusInfo.Sanitize(output).Trim();
            status.ActivatedProductKeyCount = status.ProductKeys.Count(
                item => LicenseStatusInfo.IsActivatedState(item.State));
            status.DiagnosticSummary = BuildLicenseDiagnosticSummary(status);
        }

        private static string BuildLicenseDiagnosticSummary(
            LicenseStatusInfo status)
        {
            var lines = new List<string>
            {
                "许可证诊断：",
                "• 网络许可证开关：" +
                    (status.NetworkServerEnabled.HasValue
                        ? status.NetworkServerEnabled.Value
                            ? "已开启"
                            : "已关闭"
                        : "激活工具未报告，按未知处理"),
                "• 产品密钥记录：" + status.ProductKeys.Count +
                    " 条（已激活 " + status.ActivatedProductKeyCount +
                    " 条，其他状态 " +
                    (status.ProductKeys.Count -
                     status.ActivatedProductKeyCount) + " 条）",
            };

            var duplicateGroups = status.ProductKeys
                .Where(item => !string.IsNullOrWhiteSpace(item.ProductName))
                .GroupBy(
                    item => item.ProductName.Trim(),
                    StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1)
                .ToArray();
            if (duplicateGroups.Length == 0)
            {
                lines.Add("• 未发现同名产品的多条许可证记录。");
                return string.Join(Environment.NewLine, lines);
            }

            var multipleActive = false;
            foreach (var group in duplicateGroups)
            {
                var active = group.Count(
                    item => LicenseStatusInfo.IsActivatedState(item.State));
                var other = group.Count() - active;
                lines.Add(
                    "• 同名产品记录：" + group.Key + " 共 " +
                    group.Count() + " 条（已激活 " + active +
                    " 条，其他状态 " + other + " 条）");
                multipleActive = multipleActive || active > 1;
            }
            lines.Add(
                multipleActive
                    ? "• 检测到同名产品存在多条已激活记录，建议联系许可证管理员核查是否重复占用。"
                    : "• 同名记录中最多只有一条已激活；当前没有重复激活的证据。");
            return string.Join(Environment.NewLine, lines);
        }

        private static bool? ReadOptionalBooleanSetting(
            IEnumerable<string> lines,
            params string[] names)
        {
            var value = ReadSetting(lines, names);
            bool parsed;
            if (bool.TryParse(value, out parsed))
            {
                return parsed;
            }
            if (string.Equals(value, "1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "on", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(value, "0", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "no", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(value, "off", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return null;
        }

        private static string ReadSetting(
            IEnumerable<string> lines,
            params string[] names)
        {
            foreach (var rawLine in lines ?? Enumerable.Empty<string>())
            {
                var line = (rawLine ?? string.Empty).Trim();
                foreach (var name in names ?? new string[0])
                {
                    var prefix = name + ":";
                    if (line.StartsWith(
                        prefix,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return line.Substring(prefix.Length).Trim();
                    }
                }
            }
            return null;
        }

        private static string NormalizeOptionalSetting(string value)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                string.Equals(
                    value,
                    "not configured",
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    value,
                    "none",
                    StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            return value.Trim();
        }
    }
}
