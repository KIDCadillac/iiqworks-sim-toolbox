using System;
using System.Collections.Generic;
using System.Linq;

namespace IiqWorksToolbox
{
    internal sealed class WorkspaceContext
    {
        private WorkspaceContext(
            string activeProfile,
            string simVersion,
            string simVersionDisplay,
            bool simInstalled,
            bool simUserDataAvailable,
            bool repositoryAvailable,
            bool cockpitAvailable,
            bool activatorAvailable,
            int availableSimVersionCount,
            int profileCount,
            int activeProfileResourceCount,
            int repositoryPackageCount,
            IEnumerable<string> blockingProcesses,
            int visualComponentsEngineProcessCount,
            string error,
            string repositoryError)
        {
            ActiveProfile = activeProfile;
            SimVersion = simVersion;
            SimVersionDisplay = simVersionDisplay;
            SimInstalled = simInstalled;
            SimUserDataAvailable = simUserDataAvailable;
            RepositoryAvailable = repositoryAvailable;
            CockpitAvailable = cockpitAvailable;
            ActivatorAvailable = activatorAvailable;
            AvailableSimVersionCount = availableSimVersionCount;
            ProfileCount = profileCount;
            ActiveProfileResourceCount = activeProfileResourceCount;
            RepositoryPackageCount = repositoryPackageCount;

            var blockers = (blockingProcesses ?? Enumerable.Empty<string>())
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .ToArray();
            BlockingProcesses = Array.AsReadOnly(blockers);
            VisualComponentsEngineProcessCount =
                Math.Max(0, visualComponentsEngineProcessCount);
            Error = error;
            RepositoryError = repositoryError;
        }

        internal string ActiveProfile { get; private set; }
        internal string SimVersion { get; private set; }
        internal string SimVersionDisplay { get; private set; }
        internal bool SimInstalled { get; private set; }
        internal bool SimUserDataAvailable { get; private set; }
        internal bool RepositoryAvailable { get; private set; }
        internal bool CockpitAvailable { get; private set; }
        internal bool ActivatorAvailable { get; private set; }
        internal int AvailableSimVersionCount { get; private set; }
        internal int ProfileCount { get; private set; }
        internal int ActiveProfileResourceCount { get; private set; }
        internal int RepositoryPackageCount { get; private set; }
        internal IReadOnlyList<string> BlockingProcesses { get; private set; }
        internal int VisualComponentsEngineProcessCount { get; private set; }
        internal string Error { get; private set; }
        internal string RepositoryError { get; private set; }

        internal bool HasBlockingProcesses
        {
            get { return BlockingProcesses.Count > 0; }
        }

        internal int BlockingProcessCount
        {
            get { return BlockingProcesses.Count; }
        }

        internal bool HasError
        {
            get
            {
                return !string.IsNullOrWhiteSpace(Error) ||
                    !string.IsNullOrWhiteSpace(RepositoryError);
            }
        }

        internal bool CanModifyWorkspace
        {
            get
            {
                return SimInstalled &&
                    !HasBlockingProcesses &&
                    string.IsNullOrWhiteSpace(Error);
            }
        }

        internal static WorkspaceContext Create(
            ToolboxPaths paths,
            ToolboxStatus status)
        {
            if (paths == null)
            {
                throw new ArgumentNullException("paths");
            }
            if (status == null)
            {
                throw new ArgumentNullException("status");
            }

            var activeProfile = status.Profiles == null
                ? null
                : status.Profiles.FirstOrDefault(item =>
                    item != null &&
                    string.Equals(
                        item.Name,
                        status.ActiveProfile,
                        StringComparison.OrdinalIgnoreCase));

            return new WorkspaceContext(
                status.ActiveProfile,
                paths.SimVersion,
                paths.SimVersionDisplay,
                paths.SimInstalled,
                paths.SimUserDataFound,
                paths.RepositoryFound,
                paths.CockpitFeatureAvailable,
                paths.ActivatorFound,
                paths.AvailableSimVersions == null
                    ? 0
                    : paths.AvailableSimVersions.Count,
                status.Profiles == null ? 0 : status.Profiles.Count,
                activeProfile == null || activeProfile.Packages == null
                    ? 0
                    : activeProfile.Packages.Count,
                status.RepositoryPackages == null
                    ? 0
                    : status.RepositoryPackages.Count,
                status.BlockingProcesses,
                status.VisualComponentsEngineProcessCount,
                status.Error,
                status.RepositoryError);
        }
    }
}
