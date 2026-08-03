using System;
using System.Collections.Generic;
using System.Linq;

namespace IiqWorksToolbox
{
    internal enum PackageInstallProgressStage
    {
        ResolvingDependencies,
        StartingCockpitService,
        InstallingPackages,
        VerifyingProfile,
        Completed,
    }

    internal sealed class PackageInstallProgress
    {
        internal PackageInstallProgressStage Stage { get; set; }
        internal int Percent { get; set; }
        internal bool IsIndeterminate { get; set; }
        internal int CompletedItems { get; set; }
        internal int TotalItems { get; set; }
        internal string Message { get; set; }
    }

    internal sealed class PackageInstallProgressReporter
    {
        private readonly IProgress<PackageInstallProgress> progress;
        private int lastPercent;

        internal PackageInstallProgressReporter(
            IProgress<PackageInstallProgress> progress)
        {
            this.progress = progress;
        }

        internal void Report(
            PackageInstallProgressStage stage,
            int percent,
            bool isIndeterminate,
            string message,
            int completedItems = 0,
            int totalItems = 0)
        {
            if (progress == null)
            {
                return;
            }
            var normalizedPercent = Math.Max(
                lastPercent,
                Math.Max(0, Math.Min(100, percent)));
            lastPercent = normalizedPercent;
            progress.Report(new PackageInstallProgress
            {
                Stage = stage,
                Percent = normalizedPercent,
                IsIndeterminate = isIndeterminate,
                CompletedItems = Math.Max(0, completedItems),
                TotalItems = Math.Max(0, totalItems),
                Message = message,
            });
        }
    }

    internal sealed class KopInstallCandidate
    {
        internal KopPackageManifest Manifest { get; set; }
        internal string Sha256 { get; set; }

        internal string Name
        {
            get { return Manifest == null ? null : Manifest.Name; }
        }

        internal string Version
        {
            get { return Manifest == null ? null : Manifest.Version; }
        }

        internal string KopPath
        {
            get { return Manifest == null ? null : Manifest.FilePath; }
        }
    }

    internal sealed class KopInstallPlan
    {
        internal bool Success { get; set; }
        internal string Error { get; set; }
        internal string RequestedName { get; set; }
        internal string RequestedVersion { get; set; }
        internal List<KopInstallCandidate> Items { get; private set; }
        internal List<OptionPackageInfo> AlreadySatisfied { get; private set; }

        internal KopInstallPlan()
        {
            Items = new List<KopInstallCandidate>();
            AlreadySatisfied = new List<OptionPackageInfo>();
        }

        internal IEnumerable<KopInstallCandidate> DependenciesToInstall
        {
            get
            {
                return Items.Where(item => !string.Equals(
                    item.Name,
                    RequestedName,
                    StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(
                        item.Version,
                        RequestedVersion,
                        StringComparison.OrdinalIgnoreCase));
            }
        }

        internal string InstallOrderText
        {
            get
            {
                return string.Join(
                    " → ",
                    Items.Select(item => item.Name + " " + item.Version));
            }
        }

        internal static KopInstallPlan Fail(
            string requestedName,
            string requestedVersion,
            string error)
        {
            return new KopInstallPlan
            {
                RequestedName = requestedName,
                RequestedVersion = requestedVersion,
                Error = error,
            };
        }
    }

    internal static class KopInstallPlanner
    {
        internal static KopInstallPlan Build(
            KopInstallCandidate requested,
            IEnumerable<OptionPackageInfo> installedPackages,
            Func<string, IEnumerable<KopInstallCandidate>> candidateProvider)
        {
            var requestedName = requested == null ? null : requested.Name;
            var requestedVersion = requested == null ? null : requested.Version;
            if (!IsUsableCandidate(requested))
            {
                return KopInstallPlan.Fail(
                    requestedName,
                    requestedVersion,
                    "请求的软件包候选无效。");
            }
            if (candidateProvider == null)
            {
                throw new ArgumentNullException("candidateProvider");
            }

            var resolver = new Resolver(
                requested,
                installedPackages,
                candidateProvider);
            return resolver.Resolve();
        }

        internal static bool VersionSatisfies(
            string version,
            string versionRange)
        {
            Version value;
            Version lower;
            Version upper;
            bool lowerInclusive;
            bool upperInclusive;
            if (!TryParseVersion(version, out value) ||
                !TryParseRange(
                    versionRange,
                    out lower,
                    out lowerInclusive,
                    out upper,
                    out upperInclusive))
            {
                return false;
            }
            if (lower != null)
            {
                var comparison = value.CompareTo(lower);
                if (comparison < 0 || (comparison == 0 && !lowerInclusive))
                {
                    return false;
                }
            }
            if (upper != null)
            {
                var comparison = value.CompareTo(upper);
                if (comparison > 0 || (comparison == 0 && !upperInclusive))
                {
                    return false;
                }
            }
            return true;
        }

        internal static bool IsValidVersionRange(string versionRange)
        {
            Version lower;
            Version upper;
            bool lowerInclusive;
            bool upperInclusive;
            return TryParseRange(
                versionRange,
                out lower,
                out lowerInclusive,
                out upper,
                out upperInclusive);
        }

        private static bool TryParseRange(
            string versionRange,
            out Version lower,
            out bool lowerInclusive,
            out Version upper,
            out bool upperInclusive)
        {
            lower = null;
            upper = null;
            lowerInclusive = true;
            upperInclusive = true;
            var text = (versionRange ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text) || text == "*")
            {
                return true;
            }

            if ((text[0] == '[' || text[0] == '(') &&
                (text[text.Length - 1] == ']' ||
                 text[text.Length - 1] == ')'))
            {
                lowerInclusive = text[0] == '[';
                upperInclusive = text[text.Length - 1] == ']';
                var bounds = text.Substring(1, text.Length - 2)
                    .Split(new[] { ';' }, StringSplitOptions.None);
                if (bounds.Length != 2)
                {
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(bounds[0]) &&
                    !TryParseVersion(bounds[0], out lower))
                {
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(bounds[1]) &&
                    !TryParseVersion(bounds[1], out upper))
                {
                    return false;
                }
                return lower == null || upper == null ||
                    lower.CompareTo(upper) <= 0;
            }

            Version exact;
            if (!TryParseVersion(text, out exact))
            {
                return false;
            }
            lower = exact;
            upper = exact;
            return true;
        }

        private static bool TryParseVersion(string value, out Version version)
        {
            version = null;
            var parts = (value ?? string.Empty).Trim().Split('.');
            if (parts.Length < 1 || parts.Length > 4)
            {
                return false;
            }
            var normalized = new int[4];
            for (var index = 0; index < parts.Length; index++)
            {
                int component;
                if (!int.TryParse(parts[index], out component) ||
                    component < 0)
                {
                    return false;
                }
                normalized[index] = component;
            }
            version = new Version(
                normalized[0],
                normalized[1],
                normalized[2],
                normalized[3]);
            return true;
        }

        private static bool IsUsableCandidate(KopInstallCandidate candidate)
        {
            Version ignored;
            return candidate != null &&
                candidate.Manifest != null &&
                !string.IsNullOrWhiteSpace(candidate.Name) &&
                TryParseVersion(candidate.Version, out ignored) &&
                !string.IsNullOrWhiteSpace(candidate.KopPath) &&
                !string.IsNullOrWhiteSpace(candidate.Sha256);
        }

        private static int CompareCandidates(
            KopInstallCandidate left,
            KopInstallCandidate right)
        {
            Version leftVersion;
            Version rightVersion;
            TryParseVersion(left.Version, out leftVersion);
            TryParseVersion(right.Version, out rightVersion);
            var byVersion = rightVersion.CompareTo(leftVersion);
            return byVersion != 0
                ? byVersion
                : string.Compare(
                    left.KopPath,
                    right.KopPath,
                    StringComparison.OrdinalIgnoreCase);
        }

        private sealed class Resolver
        {
            private readonly KopInstallCandidate requested;
            private readonly List<OptionPackageInfo> installed;
            private readonly Func<string, IEnumerable<KopInstallCandidate>>
                candidateProvider;
            private readonly Dictionary<string, KopInstallCandidate> selected =
                new Dictionary<string, KopInstallCandidate>(
                    StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> visiting = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> visited = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            private readonly KopInstallPlan plan;

            internal Resolver(
                KopInstallCandidate requested,
                IEnumerable<OptionPackageInfo> installedPackages,
                Func<string, IEnumerable<KopInstallCandidate>> candidateProvider)
            {
                this.requested = requested;
                installed = (installedPackages ??
                        new OptionPackageInfo[0])
                    .Where(item => item != null)
                    .ToList();
                this.candidateProvider = candidateProvider;
                plan = new KopInstallPlan
                {
                    RequestedName = requested.Name,
                    RequestedVersion = requested.Version,
                };
                selected[requested.Name] = requested;
            }

            internal KopInstallPlan Resolve()
            {
                string error;
                if (!ResolveCandidate(requested, out error))
                {
                    plan.Error = error;
                    return plan;
                }
                plan.Success = true;
                return plan;
            }

            private bool ResolveCandidate(
                KopInstallCandidate candidate,
                out string error)
            {
                error = null;
                var key = candidate.Name + "\n" + candidate.Version;
                if (visited.Contains(key))
                {
                    return true;
                }
                if (!visiting.Add(key))
                {
                    error = "检测到软件包前置依赖循环：" +
                        candidate.Name + " " + candidate.Version + "。";
                    return false;
                }

                var optionGroups = candidate.Manifest.Dependencies
                    .Where(item => item != null && string.Equals(
                        item.DependencyType,
                        "Option",
                        StringComparison.OrdinalIgnoreCase) &&
                        item.IgnoreDependencyInSimOptionManagement != true)
                    .GroupBy(
                        item => item.Identifier ?? string.Empty,
                        StringComparer.OrdinalIgnoreCase)
                    .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                foreach (var group in optionGroups)
                {
                    if (string.IsNullOrWhiteSpace(group.Key))
                    {
                        error = candidate.Name + " " + candidate.Version +
                            " 声明了没有标识的前置软件包。";
                        visiting.Remove(key);
                        return false;
                    }
                    var ranges = group
                        .Where(item => item.IsSupported == true)
                        .Select(item => item.VersionRange)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    if (ranges.Length == 0 ||
                        ranges.Any(range => !IsValidVersionRange(range)))
                    {
                        error = candidate.Name + " " + candidate.Version +
                            " 的前置软件包 " + group.Key +
                            " 缺少可解析的支持版本范围。";
                        visiting.Remove(key);
                        return false;
                    }
                    if (!ResolveRequirement(
                            candidate,
                            group.Key,
                            ranges,
                            out error))
                    {
                        visiting.Remove(key);
                        return false;
                    }
                }

                visiting.Remove(key);
                visited.Add(key);
                var installedExact = installed.Any(item =>
                    string.Equals(
                        item.Name,
                        candidate.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        item.Version,
                        candidate.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (installedExact)
                {
                    AddSatisfied(candidate.Name, candidate.Version);
                }
                else
                {
                    var conflicting = installed.FirstOrDefault(item =>
                        string.Equals(
                            item.Name,
                            candidate.Name,
                            StringComparison.OrdinalIgnoreCase));
                    if (conflicting != null)
                    {
                        error = "配置已包含 " + conflicting +
                            "，不会隐式替换版本为 " + candidate.Name + " " +
                            candidate.Version + "。请先明确移除旧版本。";
                        return false;
                    }
                    plan.Items.Add(candidate);
                }
                return true;
            }

            private bool ResolveRequirement(
                KopInstallCandidate parent,
                string dependencyName,
                string[] ranges,
                out string error)
            {
                error = null;
                var installedMatches = installed
                    .Where(item => string.Equals(
                        item.Name,
                        dependencyName,
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                var satisfyingInstalled = installedMatches
                    .Where(item => RangesContain(item.Version, ranges))
                    .OrderByDescending(item => VersionKey(item.Version))
                    .FirstOrDefault();
                if (satisfyingInstalled != null)
                {
                    var source = (candidateProvider(dependencyName) ??
                            new KopInstallCandidate[0])
                        .Where(IsUsableCandidate)
                        .FirstOrDefault(item => string.Equals(
                            item.Version,
                            satisfyingInstalled.Version,
                            StringComparison.OrdinalIgnoreCase));
                    if (source != null)
                    {
                        return ResolveCandidate(source, out error);
                    }
                    AddSatisfied(
                        satisfyingInstalled.Name,
                        satisfyingInstalled.Version);
                    return true;
                }
                if (installedMatches.Length > 0)
                {
                    error = parent.Name + " " + parent.Version +
                        " 需要前置软件包 " + dependencyName + " " +
                        string.Join(" 或 ", ranges) + "，但配置已有 " +
                        string.Join(
                            "、",
                            installedMatches.Select(item => item.Version)) +
                        "。工具不会隐式替换版本。";
                    return false;
                }

                KopInstallCandidate existingSelection;
                if (selected.TryGetValue(
                        dependencyName,
                        out existingSelection))
                {
                    if (!RangesContain(existingSelection.Version, ranges))
                    {
                        error = "前置软件包 " + dependencyName +
                            " 存在互相冲突的版本要求；已选择 " +
                            existingSelection.Version + "，但 " +
                            parent.Name + " " + parent.Version + " 要求 " +
                            string.Join(" 或 ", ranges) + "。";
                        return false;
                    }
                    return ResolveCandidate(existingSelection, out error);
                }

                var candidates = (candidateProvider(dependencyName) ??
                        new KopInstallCandidate[0])
                    .Where(IsUsableCandidate)
                    .Where(item => RangesContain(item.Version, ranges))
                    .ToList();
                candidates.Sort(CompareCandidates);
                if (candidates.Count == 0)
                {
                    error = parent.Name + " " + parent.Version +
                        " 需要前置软件包 " + dependencyName + " " +
                        string.Join(" 或 ", ranges) +
                        "，但本地仓库没有满足范围的版本。";
                    return false;
                }
                var selectedCandidate = candidates[0];
                selected[dependencyName] = selectedCandidate;
                return ResolveCandidate(selectedCandidate, out error);
            }

            private void AddSatisfied(string name, string version)
            {
                if (plan.AlreadySatisfied.Any(item =>
                    string.Equals(
                        item.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        item.Version,
                        version,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }
                plan.AlreadySatisfied.Add(new OptionPackageInfo
                {
                    Name = name,
                    Version = version,
                });
            }

            private static bool RangesContain(
                string version,
                IEnumerable<string> ranges)
            {
                return ranges.Any(range => VersionSatisfies(version, range));
            }

            private static Version VersionKey(string value)
            {
                Version result;
                return TryParseVersion(value, out result)
                    ? result
                    : new Version(0, 0, 0, 0);
            }
        }
    }
}
