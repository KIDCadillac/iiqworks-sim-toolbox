using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace IiqWorksToolbox
{
    internal static class ToolboxAuditLog
    {
        private static readonly object SyncRoot = new object();

        internal static string LogDirectory
        {
            get
            {
                var overrideRoot = Environment.GetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_LOG_ROOT");
                if (!string.IsNullOrWhiteSpace(overrideRoot))
                {
                    return Path.GetFullPath(overrideRoot);
                }
                return Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "IiqWorksToolbox",
                    "Logs");
            }
        }

        internal static string CurrentLogPath
        {
            get
            {
                return Path.Combine(
                    LogDirectory,
                    "toolbox-audit-" +
                    DateTime.Now.ToString("yyyyMMdd") +
                    ".jsonl");
            }
        }

        internal static OperationResult Record(
            string category,
            string operation,
            OperationResult result,
            int? exitCode)
        {
            var safeResult = result ??
                OperationResult.Fail("操作未返回结果。");
            Write(
                category,
                operation,
                safeResult.Success,
                safeResult.Message,
                safeResult.BackupPath,
                exitCode);
            return safeResult;
        }

        internal static void Write(
            string category,
            string operation,
            bool success,
            string message,
            string backupPath,
            int? exitCode)
        {
            try
            {
                var record = new Dictionary<string, object>
                {
                    { "timestampLocal", DateTime.Now.ToString("o") },
                    { "timestampUtc", DateTime.UtcNow.ToString("o") },
                    { "user", UserFingerprint() },
                    { "version", ProductVersion() },
                    { "category", SanitizeLabel(category) },
                    { "operation", SanitizeLabel(operation) },
                    { "success", success },
                    { "message", SanitizeMessage(message) },
                    {
                        "backup",
                        string.IsNullOrWhiteSpace(backupPath)
                            ? null
                            : Path.GetFileName(backupPath)
                    },
                    { "exitCode", exitCode },
                };
                var line = new JavaScriptSerializer().Serialize(record) +
                    Environment.NewLine;
                lock (SyncRoot)
                {
                    Directory.CreateDirectory(LogDirectory);
                    File.AppendAllText(
                        CurrentLogPath,
                        line,
                        new UTF8Encoding(false));
                }
            }
            catch
            {
                // Audit logging must never block the engineering operation.
            }
        }

        internal static void Write(
            string category,
            string operation,
            bool success,
            string message)
        {
            Write(
                category,
                operation,
                success,
                message,
                null,
                null);
        }

        private static string ProductVersion()
        {
            try
            {
                return Assembly.GetExecutingAssembly()
                    .GetName()
                    .Version
                    .ToString();
            }
            catch
            {
                return "unknown";
            }
        }

        private static string UserFingerprint()
        {
            try
            {
                using (var sha = SHA256.Create())
                {
                    var value = Environment.UserDomainName + "\\" +
                        Environment.UserName;
                    var hash = sha.ComputeHash(
                        Encoding.UTF8.GetBytes(value));
                    return BitConverter.ToString(hash)
                        .Replace("-", string.Empty)
                        .Substring(0, 12);
                }
            }
            catch
            {
                return "unknown";
            }
        }

        private static string SanitizeLabel(string value)
        {
            var safe = value ?? string.Empty;
            safe = Regex.Replace(
                safe,
                @"[^A-Za-z0-9_.\-/\u4e00-\u9fff ]",
                "_");
            return safe.Length <= 100
                ? safe
                : safe.Substring(0, 100);
        }

        private static string SanitizeMessage(string value)
        {
            var safe = value ?? string.Empty;
            safe = Regex.Replace(
                safe,
                @"(?i)\b[\w.+-]+@[\w.-]+\.[A-Z]{2,}\b",
                "[account]");
            safe = Regex.Replace(
                safe,
                @"(?i)\b(?:\d{1,3}\.){3}\d{1,3}(?::\d{1,5})?\b",
                "[server]");
            safe = Regex.Replace(
                safe,
                @"(?i)\b[A-Za-z0-9._-]+:\d{1,5}\b",
                "[server]");
            safe = Regex.Replace(
                safe,
                @"(?i)\b[A-Za-z0-9]{4,}(?:-[A-Za-z0-9]{4,}){2,}\b",
                "[product-key]");
            safe = Regex.Replace(
                safe,
                @"(?i)\b[A-Z]:\\[^\r\n;]+",
                "[local-path]");
            safe = safe.Replace("\r", " ").Replace("\n", " ").Trim();
            return safe.Length <= 2000
                ? safe
                : safe.Substring(0, 2000);
        }
    }
}
