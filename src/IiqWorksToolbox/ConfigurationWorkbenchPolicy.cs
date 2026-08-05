using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace IiqWorksToolbox
{
    internal static class ConfigurationWorkbenchDecisionCodes
    {
        internal const string LocalReady = "local-ready";
        internal const string OnlineReady = "online-ready";
        internal const string OnlineOnly = "online-only";
        internal const string AlreadyBound = "already-bound";
        internal const string Stale = "stale";
        internal const string ReplaceRequired = "replace-required";
        internal const string RemoveConfirmation = "remove-confirmation";
        internal const string Disabled = "disabled";
        internal const string LocalNotReady = "local-not-ready";
        internal const string LocalViewOnly = "local-view-only";
        internal const string NotBound = "not-bound";
    }

    /// <summary>
    /// Serializable-in-memory drag identity. No path, display metadata, or
    /// mutable model is trusted across the drag boundary.
    /// </summary>
    internal sealed class ConfigurationResourceDragToken
    {
        internal ConfigurationResourceDragToken(
            string resourceId,
            string revision)
        {
            ResourceId = NormalizeRequired(resourceId, "resourceId");
            Revision = NormalizeRequired(revision, "revision");
        }

        internal string ResourceId { get; private set; }
        internal string Revision { get; private set; }

        internal static ConfigurationResourceDragToken FromResource(
            ResourceCatalogItem resource)
        {
            if (resource == null)
            {
                throw new ArgumentNullException("resource");
            }
            return new ConfigurationResourceDragToken(
                resource.ResourceId,
                resource.Revision);
        }

        internal static ConfigurationResourceDragToken FromSnapshot(
            ConfigurationWorkbenchSnapshot snapshot,
            ResourceCatalogItem resource)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException("snapshot");
            }
            if (resource == null)
            {
                throw new ArgumentNullException("resource");
            }
            return new ConfigurationResourceDragToken(
                resource.ResourceId,
                snapshot.TokenRevision(resource));
        }

        private static string NormalizeRequired(
            string value,
            string parameterName)
        {
            var normalized = (value ?? string.Empty).Trim();
            if (normalized.Length == 0 || normalized.Length > 128)
            {
                throw new ArgumentException(
                    "Drag token identity is missing or invalid.",
                    parameterName);
            }
            return normalized;
        }
    }

    /// <summary>
    /// Detached authoritative view used at drop time. Resource items are
    /// immutable, and the collection is copied so later list edits cannot
    /// change a decision in flight.
    /// </summary>
    internal sealed class ConfigurationWorkbenchSnapshot
    {
        internal ConfigurationWorkbenchSnapshot(
            IEnumerable<ResourceCatalogItem> resources,
            bool mutationsEnabled)
            : this(resources, mutationsEnabled, string.Empty)
        {
        }

        internal ConfigurationWorkbenchSnapshot(
            IEnumerable<ResourceCatalogItem> resources,
            bool mutationsEnabled,
            string contextRevision)
        {
            Resources = new ReadOnlyCollection<ResourceCatalogItem>(
                (resources ?? Enumerable.Empty<ResourceCatalogItem>())
                    .Where(item => item != null)
                    .ToList());
            MutationsEnabled = mutationsEnabled;
            ContextRevision = (contextRevision ?? string.Empty).Trim();
        }

        internal ReadOnlyCollection<ResourceCatalogItem> Resources
        {
            get;
            private set;
        }
        internal bool MutationsEnabled { get; private set; }
        internal string ContextRevision { get; private set; }

        internal string TokenRevision(ResourceCatalogItem resource)
        {
            if (resource == null)
            {
                return string.Empty;
            }
            return string.IsNullOrEmpty(ContextRevision)
                ? resource.Revision
                : resource.Revision + ".context-" + ContextRevision;
        }
    }

    internal sealed class ConfigurationWorkbenchDecision
    {
        internal ConfigurationWorkbenchDecision(
            string code,
            bool allowed,
            bool requiresConfirmation,
            string resourceId,
            string relatedResourceId)
        {
            Code = code;
            Allowed = allowed;
            RequiresConfirmation = requiresConfirmation;
            ResourceId = resourceId ?? string.Empty;
            RelatedResourceId = relatedResourceId ?? string.Empty;
        }

        internal string Code { get; private set; }
        internal bool Allowed { get; private set; }
        internal bool RequiresConfirmation { get; private set; }
        internal string ResourceId { get; private set; }
        internal string RelatedResourceId { get; private set; }
    }

    internal static class ConfigurationWorkbenchPolicy
    {
        internal static ConfigurationWorkbenchDecision EvaluateAdd(
            ConfigurationWorkbenchSnapshot snapshot,
            ConfigurationResourceDragToken token)
        {
            if (snapshot == null || !snapshot.MutationsEnabled)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.Disabled,
                    false,
                    false,
                    token,
                    null);
            }

            var resource = FindCurrent(snapshot, token);
            if (resource == null)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.Stale,
                    false,
                    false,
                    token,
                    null);
            }
            if (resource.Source == ResourceCatalogSource.Online)
            {
                if (!string.Equals(
                        resource.ResourceType,
                        "kop",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return Decision(
                        ConfigurationWorkbenchDecisionCodes.OnlineOnly,
                        false,
                        false,
                        token,
                        null);
                }
                var boundExact = snapshot.Resources.FirstOrDefault(item =>
                    item.Source == ResourceCatalogSource.Local &&
                    item.IsBoundToActiveConfiguration &&
                    string.Equals(
                        item.ResourceFamilyId,
                        resource.ResourceFamilyId,
                        StringComparison.Ordinal) &&
                    string.Equals(
                        item.Version,
                        resource.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (boundExact != null)
                {
                    return Decision(
                        ConfigurationWorkbenchDecisionCodes.AlreadyBound,
                        false,
                        false,
                        token,
                        boundExact.ResourceId);
                }
                var onlineReplacement = snapshot.Resources.FirstOrDefault(item =>
                    item.Source == ResourceCatalogSource.Local &&
                    item.IsBoundToActiveConfiguration &&
                    string.Equals(
                        item.ResourceFamilyId,
                        resource.ResourceFamilyId,
                        StringComparison.Ordinal) &&
                    !string.Equals(
                        item.Version,
                        resource.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (onlineReplacement != null)
                {
                    return Decision(
                        ConfigurationWorkbenchDecisionCodes.ReplaceRequired,
                        true,
                        true,
                        token,
                        onlineReplacement.ResourceId);
                }
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.OnlineReady,
                    true,
                    true,
                    token,
                    null);
            }
            if (!resource.IsLocalReady)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.LocalNotReady,
                    false,
                    false,
                    token,
                    null);
            }
            if (resource.IsBoundToActiveConfiguration)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.AlreadyBound,
                    false,
                    false,
                    token,
                    null);
            }
            if (!resource.CanBindToConfiguration)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.LocalViewOnly,
                    false,
                    false,
                    token,
                    null);
            }

            var replacement = snapshot.Resources.FirstOrDefault(item =>
                item.IsBoundToActiveConfiguration &&
                item.IsLocalReady &&
                string.Equals(
                    item.ResourceFamilyId,
                    resource.ResourceFamilyId,
                    StringComparison.Ordinal) &&
                !string.Equals(
                    item.ResourceId,
                    resource.ResourceId,
                    StringComparison.Ordinal));
            if (replacement != null)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.ReplaceRequired,
                    true,
                    true,
                    token,
                    replacement.ResourceId);
            }

            return Decision(
                ConfigurationWorkbenchDecisionCodes.LocalReady,
                true,
                true,
                token,
                null);
        }

        internal static ConfigurationWorkbenchDecision EvaluateRemove(
            ConfigurationWorkbenchSnapshot snapshot,
            ConfigurationResourceDragToken token)
        {
            if (snapshot == null || !snapshot.MutationsEnabled)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.Disabled,
                    false,
                    false,
                    token,
                    null);
            }

            var resource = FindCurrent(snapshot, token);
            if (resource == null)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.Stale,
                    false,
                    false,
                    token,
                    null);
            }
            if (resource.Source == ResourceCatalogSource.Online)
            {
                return Decision(
                    ConfigurationWorkbenchDecisionCodes.OnlineOnly,
                    false,
                    false,
                    token,
                    null);
            }
            if (!resource.IsBoundToActiveConfiguration)
            {
                return Decision(
                    resource.IsLocalReady
                        ? ConfigurationWorkbenchDecisionCodes.NotBound
                        : ConfigurationWorkbenchDecisionCodes.LocalNotReady,
                    false,
                    false,
                    token,
                    null);
            }

            return Decision(
                ConfigurationWorkbenchDecisionCodes.RemoveConfirmation,
                true,
                true,
                token,
                null);
        }

        private static ResourceCatalogItem FindCurrent(
            ConfigurationWorkbenchSnapshot snapshot,
            ConfigurationResourceDragToken token)
        {
            if (snapshot == null || token == null)
            {
                return null;
            }
            return snapshot.Resources.FirstOrDefault(item =>
                string.Equals(
                    item.ResourceId,
                    token.ResourceId,
                    StringComparison.Ordinal) &&
                string.Equals(
                    snapshot.TokenRevision(item),
                    token.Revision,
                    StringComparison.Ordinal));
        }

        private static ConfigurationWorkbenchDecision Decision(
            string code,
            bool allowed,
            bool requiresConfirmation,
            ConfigurationResourceDragToken token,
            string relatedResourceId)
        {
            return new ConfigurationWorkbenchDecision(
                code,
                allowed,
                requiresConfirmation,
                token == null ? string.Empty : token.ResourceId,
                relatedResourceId);
        }
    }
}
