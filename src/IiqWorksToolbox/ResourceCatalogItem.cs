using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace IiqWorksToolbox
{
    internal enum ResourceCatalogSource
    {
        Local,
        Online,
    }

    internal enum ResourceLifecycleState
    {
        OnlineOnly,
        Downloading,
        DownloadedVerified,
        Importing,
        LocalReady,
        BoundToActiveConfiguration,
        Error,
    }

    internal sealed class ResourceDependencySnapshot
    {
        internal ResourceDependencySnapshot(
            string identifier,
            string resourceType,
            string versionRange,
            bool isSupported)
        {
            Identifier = ResourceCatalogItem.CleanDisplayText(
                identifier,
                256);
            ResourceType = ResourceCatalogItem.CleanDisplayText(
                resourceType,
                64);
            VersionRange = ResourceCatalogItem.CleanDisplayText(
                versionRange,
                128);
            IsSupported = isSupported;
        }

        internal string Identifier { get; private set; }
        internal string ResourceType { get; private set; }
        internal string VersionRange { get; private set; }
        internal bool IsSupported { get; private set; }
    }

    /// <summary>
    /// Detached resource projection for the V2 workbench. It deliberately
    /// carries no service, mutable vendor model, file path, or raw error text.
    /// </summary>
    internal sealed class ResourceCatalogItem
    {
        private const string KopResourceType = "kop";

        private ResourceCatalogItem(
            ResourceCatalogSource source,
            ResourceLifecycleState lifecycle,
            string resourceType,
            string identifier,
            string displayName,
            string version,
            string checksumSha256,
            string description,
            string author,
            string controllerCompatibility,
            string simCompatibility,
            bool isBoundToActiveConfiguration,
            bool canBindToConfiguration,
            string errorCode,
            IEnumerable<string> availableVersions,
            IEnumerable<string> tags,
            IEnumerable<string> referencedConfigurations,
            IEnumerable<ResourceDependencySnapshot> dependencies)
        {
            Source = source;
            Lifecycle = lifecycle;
            ResourceType = CleanDisplayText(resourceType, 64).ToLowerInvariant();
            Identifier = NormalizeIdentity(identifier, 256);
            DisplayName = CleanDisplayText(displayName, 256);
            Version = NormalizeIdentity(version, 64);
            ChecksumSha256 = NormalizeSha256(checksumSha256);
            Description = CleanDisplayText(description, 4096);
            Author = CleanDisplayText(author, 256);
            ControllerCompatibility = CleanDisplayText(
                controllerCompatibility,
                512);
            SimCompatibility = CleanDisplayText(simCompatibility, 512);
            IsBoundToActiveConfiguration =
                isBoundToActiveConfiguration;
            CanBindToConfiguration = canBindToConfiguration;
            ErrorCode = CleanCode(errorCode);
            AvailableVersions = CopyStrings(availableVersions, 64);
            Tags = CopyStrings(tags, 128);
            ReferencedConfigurations = CopyStrings(
                referencedConfigurations,
                256);
            Dependencies = new ReadOnlyCollection<ResourceDependencySnapshot>(
                (dependencies ?? Enumerable.Empty<ResourceDependencySnapshot>())
                    .Where(item => item != null)
                    .ToList());

            ResourceFamilyId = BuildStableId(
                "family",
                ResourceType,
                Identifier,
                string.Empty);
            ResourceId = BuildStableId(
                "resource",
                ResourceType,
                Identifier,
                Version);
            Revision = BuildRevision();
        }

        internal string ResourceId { get; private set; }
        internal string ResourceFamilyId { get; private set; }
        internal string Revision { get; private set; }
        internal ResourceCatalogSource Source { get; private set; }
        internal ResourceLifecycleState Lifecycle { get; private set; }
        internal string ResourceType { get; private set; }
        internal string Identifier { get; private set; }
        internal string DisplayName { get; private set; }
        internal string Version { get; private set; }
        internal string ChecksumSha256 { get; private set; }
        internal string Description { get; private set; }
        internal string Author { get; private set; }
        internal string ControllerCompatibility { get; private set; }
        internal string SimCompatibility { get; private set; }
        internal bool IsBoundToActiveConfiguration { get; private set; }
        internal bool CanBindToConfiguration { get; private set; }
        internal string ErrorCode { get; private set; }
        internal ReadOnlyCollection<string> AvailableVersions
        {
            get;
            private set;
        }
        internal ReadOnlyCollection<string> Tags { get; private set; }
        internal ReadOnlyCollection<string> ReferencedConfigurations
        {
            get;
            private set;
        }
        internal ReadOnlyCollection<ResourceDependencySnapshot> Dependencies
        {
            get;
            private set;
        }

        internal bool HasError
        {
            get
            {
                return Lifecycle == ResourceLifecycleState.Error ||
                    !string.IsNullOrEmpty(ErrorCode);
            }
        }

        internal bool IsLocalReady
        {
            get
            {
                return Source == ResourceCatalogSource.Local &&
                    !HasError &&
                    (Lifecycle == ResourceLifecycleState.LocalReady ||
                     Lifecycle ==
                        ResourceLifecycleState.BoundToActiveConfiguration);
            }
        }

        internal static ResourceCatalogItem FromLocalRepository(
            RepositoryPackageInfo source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            var identifier = NormalizeIdentity(source.Name, 256);
            var version = NormalizeIdentity(source.Version, 64);
            var invalidIdentity = string.IsNullOrEmpty(identifier) ||
                string.IsNullOrEmpty(version);
            var sourceError = !string.IsNullOrWhiteSpace(source.Error);
            var errorCode = invalidIdentity
                ? "catalog.identity-invalid"
                : sourceError
                    ? "catalog.local-record-error"
                    : string.Empty;
            var lifecycle = !string.IsNullOrEmpty(errorCode)
                ? ResourceLifecycleState.Error
                : source.IsLoadedByActiveProfile
                    ? ResourceLifecycleState.BoundToActiveConfiguration
                    : ResourceLifecycleState.LocalReady;

            return new ResourceCatalogItem(
                ResourceCatalogSource.Local,
                lifecycle,
                KopResourceType,
                identifier,
                identifier,
                version,
                source.Sha256,
                string.Empty,
                string.Empty,
                source.ControllerCompatibility,
                source.SimCompatibility,
                source.IsLoadedByActiveProfile,
                string.IsNullOrEmpty(errorCode),
                errorCode,
                new[] { version },
                null,
                source.ReferencedProfiles,
                null);
        }

        internal static ResourceCatalogItem FromLocalResource(
            LocalResourceInfo source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            var identifier = NormalizeIdentity(source.Identifier, 256);
            var version = NormalizeIdentity(source.Version, 64);
            var resourceType = CleanDisplayText(
                source.ResourceType,
                64);
            if (string.IsNullOrEmpty(resourceType))
            {
                resourceType = "unknown";
            }
            var displayName = CleanDisplayText(source.DisplayName, 256);
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = identifier;
            }
            var invalidIdentity = string.IsNullOrEmpty(identifier) ||
                string.IsNullOrEmpty(version);
            var sourceError = !string.IsNullOrWhiteSpace(source.Error);
            var errorCode = invalidIdentity
                ? "catalog.identity-invalid"
                : sourceError
                    ? "catalog.local-record-error"
                    : string.Empty;
            var lifecycle = !string.IsNullOrEmpty(errorCode)
                ? ResourceLifecycleState.Error
                : source.IsLoadedByActiveProfile
                    ? ResourceLifecycleState.BoundToActiveConfiguration
                    : ResourceLifecycleState.LocalReady;
            var canBind = source.IsInstallableKop &&
                string.Equals(
                    resourceType,
                    KopResourceType,
                    StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrEmpty(errorCode);

            return new ResourceCatalogItem(
                ResourceCatalogSource.Local,
                lifecycle,
                resourceType,
                identifier,
                displayName,
                version,
                source.Sha256,
                source.Description,
                source.Author,
                source.ControllerCompatibility,
                source.SimCompatibility,
                source.IsLoadedByActiveProfile,
                canBind,
                errorCode,
                new[] { version },
                null,
                source.ReferencedProfiles,
                null);
        }

        internal static ResourceCatalogItem FromOnlineCatalog(
            CockpitCatalogItem source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            return FromOnlineCatalog(
                source,
                source.Version,
                ResourceLifecycleState.OnlineOnly);
        }

        internal static ResourceCatalogItem FromOnlineCatalog(
            CockpitCatalogItem source,
            string exactVersion,
            ResourceLifecycleState lifecycle)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }
            if (lifecycle == ResourceLifecycleState.LocalReady ||
                lifecycle ==
                    ResourceLifecycleState.BoundToActiveConfiguration)
            {
                throw new ArgumentOutOfRangeException(
                    "lifecycle",
                    "Online snapshots cannot claim local availability.");
            }

            var displayName = CleanDisplayText(source.DisplayName, 256);
            var identifier = NormalizeIdentity(source.Identifier, 256);
            if (string.IsNullOrEmpty(identifier))
            {
                identifier = displayName;
            }
            if (string.IsNullOrEmpty(displayName))
            {
                displayName = identifier;
            }
            var version = NormalizeIdentity(exactVersion, 64);
            var invalidIdentity = string.IsNullOrEmpty(identifier) ||
                string.IsNullOrEmpty(version);
            var effectiveLifecycle = invalidIdentity
                ? ResourceLifecycleState.Error
                : lifecycle;
            var errorCode = invalidIdentity
                ? "catalog.identity-invalid"
                : lifecycle == ResourceLifecycleState.Error
                    ? "catalog.online-record-error"
                    : string.Empty;
            var resourceType = CleanDisplayText(source.Type, 64);
            if (string.IsNullOrEmpty(resourceType))
            {
                resourceType = "unknown";
            }

            var versions = (source.Versions ?? new string[0]).ToList();
            versions.Insert(0, version);
            var checksum = string.Equals(
                    version,
                    CleanDisplayText(source.Version, 64),
                    StringComparison.OrdinalIgnoreCase)
                ? source.ChecksumSha256
                : string.Empty;
            var dependencies = (source.Dependencies ??
                new List<CockpitDependencyInfo>())
                .Where(item => item != null)
                .Select(item => new ResourceDependencySnapshot(
                    item.Identifier,
                    item.Type,
                    item.VersionRange,
                    item.IsSupported))
                .ToList();

            return new ResourceCatalogItem(
                ResourceCatalogSource.Online,
                effectiveLifecycle,
                resourceType,
                identifier,
                displayName,
                version,
                checksum,
                source.Description,
                source.Author,
                string.Empty,
                string.Empty,
                false,
                false,
                errorCode,
                versions,
                source.Tags,
                null,
                dependencies);
        }

        internal static string BuildResourceId(
            string resourceType,
            string identifier,
            string version)
        {
            return BuildStableId(
                "resource",
                resourceType,
                identifier,
                version);
        }

        internal static string CleanDisplayText(string value, int maximum)
        {
            if (string.IsNullOrWhiteSpace(value) || maximum <= 0)
            {
                return string.Empty;
            }

            var builder = new StringBuilder(
                Math.Min(value.Length, maximum));
            var pendingSpace = false;
            foreach (var character in value.Trim())
            {
                if (char.IsControl(character) || char.IsWhiteSpace(character))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }
                if (pendingSpace && builder.Length < maximum)
                {
                    builder.Append(' ');
                }
                pendingSpace = false;
                if (builder.Length >= maximum)
                {
                    break;
                }
                builder.Append(character);
            }
            return builder.ToString();
        }

        internal static string NormalizeIdentity(string value, int maximum)
        {
            if (string.IsNullOrEmpty(value) ||
                maximum <= 0 ||
                value.Length > maximum ||
                !string.Equals(value, value.Trim(), StringComparison.Ordinal) ||
                value.Any(char.IsControl))
            {
                return string.Empty;
            }
            return value;
        }

        private string BuildRevision()
        {
            var fields = new List<string>
            {
                Source.ToString(),
                Lifecycle.ToString(),
                ResourceType,
                Identifier,
                DisplayName,
                Version,
                ChecksumSha256,
                Description,
                Author,
                ControllerCompatibility,
                SimCompatibility,
                IsBoundToActiveConfiguration ? "1" : "0",
                CanBindToConfiguration ? "1" : "0",
                ErrorCode,
                string.Join("\u001e", AvailableVersions),
                string.Join("\u001e", Tags),
                string.Join("\u001e", ReferencedConfigurations),
            };
            fields.AddRange(Dependencies.Select(item => string.Join(
                "\u001d",
                item.ResourceType,
                item.Identifier,
                item.VersionRange,
                item.IsSupported ? "1" : "0")));
            return "revision-" + HashKey(string.Join("\u001f", fields));
        }

        private static string BuildStableId(
            string prefix,
            string resourceType,
            string identifier,
            string version)
        {
            var key = string.Join(
                "\u001f",
                CleanDisplayText(resourceType, 64).ToLowerInvariant(),
                NormalizeIdentity(identifier, 256).ToLowerInvariant(),
                NormalizeIdentity(version, 64).ToLowerInvariant());
            return prefix + "-" + HashKey(key);
        }

        private static string HashKey(string value)
        {
            using (var algorithm = SHA256.Create())
            {
                var bytes = algorithm.ComputeHash(
                    Encoding.UTF8.GetBytes(value ?? string.Empty));
                var result = new StringBuilder(24);
                for (var index = 0; index < 12; index++)
                {
                    result.Append(bytes[index].ToString("x2"));
                }
                return result.ToString();
            }
        }

        private static ReadOnlyCollection<string> CopyStrings(
            IEnumerable<string> values,
            int maximum)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in values ?? Enumerable.Empty<string>())
            {
                var clean = CleanDisplayText(value, maximum);
                if (!string.IsNullOrEmpty(clean) && seen.Add(clean))
                {
                    result.Add(clean);
                }
            }
            return new ReadOnlyCollection<string>(result);
        }

        private static string NormalizeSha256(string value)
        {
            var candidate = CleanDisplayText(value, 64)
                .Replace("-", string.Empty)
                .ToUpperInvariant();
            if (candidate.Length != 64 ||
                candidate.Any(character =>
                    !(character >= '0' && character <= '9') &&
                    !(character >= 'A' && character <= 'F')))
            {
                return string.Empty;
            }
            return candidate;
        }

        private static string CleanCode(string value)
        {
            var candidate = CleanDisplayText(value, 96).ToLowerInvariant();
            return candidate.All(character =>
                    char.IsLetterOrDigit(character) ||
                    character == '.' ||
                    character == '-' ||
                    character == '_')
                ? candidate
                : string.Empty;
        }
    }
}
