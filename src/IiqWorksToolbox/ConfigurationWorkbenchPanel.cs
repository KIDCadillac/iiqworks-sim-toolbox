using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    /// <summary>
    /// Horizontal V2 configuration workbench. Business mutations continue to
    /// live in ToolboxService; this control only coordinates explicit user
    /// intent, confirmation, background execution, and refreshed snapshots.
    /// </summary>
    internal sealed class ConfigurationWorkbenchPanel : UserControl
    {
        private sealed class CatalogTypeOption
        {
            internal string Value { get; set; }
            internal string Label { get; set; }

            public override string ToString()
            {
                return Label ?? string.Empty;
            }
        }

        private const string CatalogDragFormat =
            "IiqWorksToolbox.CatalogResourceDragToken/1";
        private const string BoundPackageDragFormat =
            "IiqWorksToolbox.BoundPackageDragToken/1";
        private const int ActionRailWidth = 76;

        private readonly ToolboxService service;
        private readonly Action requestRepositoryRefresh;
        private readonly Action<string, bool> reportStatus;
        private readonly Action<string> selectLegacyProfile;
        private readonly Action createProfile;
        private readonly Action<string> cloneProfile;
        private readonly Action<string> renameProfile;
        private readonly Action<string> deleteProfile;
        private readonly Func<string, OperationResult> switchProfile;
        private readonly Action showFullOnlineRepository;
        private readonly Func<IEnumerable<CockpitDownloadSelection>, int>
            enqueueOnlineDownloads;
        private readonly Action<bool> setExternalBusy;

        private readonly TableLayoutPanel workspaceLayout;
        private readonly Control configurationPane;
        private readonly Control removalPane;
        private readonly Control repositoryPane;
        private readonly ComboBox profileBox;
        private readonly Label activeProfileMarker;
        private readonly Label profileSummary;
        private readonly Button switchProfileButton;
        private readonly Button createProfileButton;
        private readonly Button cloneProfileButton;
        private readonly Button renameProfileButton;
        private readonly Button deleteProfileButton;
        private readonly DataGridView packageGrid;
        private readonly Panel addDropZone;
        private readonly Label addDropLabel;
        private readonly Panel removeDropZone;
        private readonly Label removeDropLabel;
        private readonly Button removePackageButton;
        private readonly Panel installProgressHost;
        private readonly Label installProgressText;
        private readonly Panel installProgressTrack;
        private readonly Panel installProgressFill;
        private readonly System.Windows.Forms.Timer installProgressTimer;
        private readonly ToolTip workbenchToolTip;

        private readonly Button localSourceButton;
        private readonly Button onlineSourceButton;
        private readonly Panel localPage;
        private readonly Panel onlinePage;
        private readonly TextBox localSearchBox;
        private readonly Label localState;
        private readonly Button localRefreshButton;
        private readonly DarkComboBox localTypeFilterBox;
        private readonly DataGridView localGrid;
        private readonly Label localDescription;
        private readonly ComboBox localVersionBox;
        private readonly Button localFolderButton;
        private readonly Button addLocalButton;

        private readonly Label onlineState;
        private readonly Button onlineLoginButton;
        private readonly Button onlineRefreshButton;
        private readonly Button fullOnlineButton;
        private readonly TextBox onlineSearchBox;
        private readonly DarkComboBox onlineTypeFilterBox;
        private readonly DataGridView onlineGrid;
        private readonly Label onlineDescription;
        private readonly ComboBox onlineVersionBox;
        private readonly Button onlineDownloadButton;
        private readonly Button onlineQueueButton;
        private readonly Button importDownloadedButton;

        private List<KopProfileInfo> profiles = new List<KopProfileInfo>();
        private List<RepositoryPackageInfo> localRepositoryRecords =
            new List<RepositoryPackageInfo>();
        private List<LocalResourceInfo> localCatalogRecords =
            new List<LocalResourceInfo>();
        private List<ResourceCatalogItem> localResources =
            new List<ResourceCatalogItem>();
        private List<CockpitCatalogItem> onlineItems =
            new List<CockpitCatalogItem>();
        private List<ResourceCatalogItem> onlineResources =
            new List<ResourceCatalogItem>();
        private ConfigurationWorkbenchSnapshot interactionSnapshot =
            new ConfigurationWorkbenchSnapshot(
                new ResourceCatalogItem[0],
                false);
        private readonly Dictionary<string, string> onlineExactVersions =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> localExactVersions =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> localResourceLocations =
            new Dictionary<string, string>(StringComparer.Ordinal);

        private string activeProfileName;
        private string selectedProfileName;
        private int blockingProcessCount;
        private bool suppressProfileEvents;
        private bool suppressLocalEvents;
        private bool suppressOnlineEvents;
        private bool operationRunning;
        private bool previewMode;
        private bool onlineLoggedIn;
        private long refreshRevision;
        private long interactionGeneration;
        private int networkCallCount;
        private int mutationCallCount;
        private int previewOnlineDirectInstallCount;
        private CockpitDownloadItemResult lastDownloadedItem;
        private CancellationTokenSource onlineDownloadCancellation;
        private ResourceCatalogSource selectedSource =
            ResourceCatalogSource.Local;
        private bool installProgressIndeterminate;
        private int installProgressPercent;
        private int installProgressOffset;
        private Control dragCandidateOwner;
        private ResourceCatalogItem dragCandidateResource;
        private DragDropEffects dragCandidateEffects;
        private string dragCandidateFormat;
        private Point dragCandidateStart;

        internal ConfigurationWorkbenchPanel(
            ToolboxService service,
            Action requestRepositoryRefresh,
            Action<string, bool> reportStatus,
            Action<string> selectLegacyProfile,
            Action createProfile,
            Action<string> cloneProfile,
            Action<string> renameProfile,
            Action<string> deleteProfile,
            Func<string, OperationResult> switchProfile,
            Action showFullOnlineRepository,
            Func<IEnumerable<CockpitDownloadSelection>, int>
                enqueueOnlineDownloads,
            Action<bool> setExternalBusy)
        {
            if (service == null)
            {
                throw new ArgumentNullException("service");
            }

            this.service = service;
            this.requestRepositoryRefresh = requestRepositoryRefresh;
            this.reportStatus = reportStatus;
            this.selectLegacyProfile = selectLegacyProfile;
            this.createProfile = createProfile;
            this.cloneProfile = cloneProfile;
            this.renameProfile = renameProfile;
            this.deleteProfile = deleteProfile;
            this.switchProfile = switchProfile;
            this.showFullOnlineRepository = showFullOnlineRepository;
            this.enqueueOnlineDownloads = enqueueOnlineDownloads;
            this.setExternalBusy = setExternalBusy;

            Size = new Size(1000, 680);
            Dock = DockStyle.Fill;
            BackColor = ToolboxTheme.Window;
            Font = new Font(
                "Microsoft YaHei UI",
                8.5F,
                FontStyle.Regular);
            workbenchToolTip = new ToolTip
            {
                AutomaticDelay = 250,
                AutoPopDelay = 7000,
                InitialDelay = 250,
                ReshowDelay = 80,
                ShowAlways = true,
            };

            workspaceLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                Size = new Size(1000, 680),
                BackColor = ToolboxTheme.Window,
            };
            workspaceLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 44F));
            workspaceLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, ActionRailWidth));
            workspaceLayout.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 56F));
            workspaceLayout.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            Controls.Add(workspaceLayout);

            configurationPane = BuildConfigurationPane(
                out profileBox,
                out activeProfileMarker,
                out profileSummary,
                out switchProfileButton,
                out createProfileButton,
                out cloneProfileButton,
                out renameProfileButton,
                out deleteProfileButton,
                out packageGrid,
                out addDropZone,
                out addDropLabel,
                out installProgressHost,
                out installProgressText,
                out installProgressTrack,
                out installProgressFill);
            configurationPane.Margin = new Padding(0, 0, 4, 0);
            workspaceLayout.Controls.Add(configurationPane, 0, 0);

            removalPane = BuildRemovalPane(
                out removeDropZone,
                out removeDropLabel,
                out removePackageButton);
            removalPane.Margin = new Padding(4, 0, 4, 0);
            workspaceLayout.Controls.Add(removalPane, 1, 0);

            installProgressTimer = new System.Windows.Forms.Timer
            {
                Interval = 45,
            };
            installProgressTimer.Tick += delegate
            {
                AnimateInstallProgress();
            };
            installProgressTrack.Resize += delegate
            {
                LayoutInstallProgress();
            };

            repositoryPane = BuildRepositoryPane(
                out localSourceButton,
                out onlineSourceButton,
                out localPage,
                out onlinePage,
                out localSearchBox,
                out localState,
                out localRefreshButton,
                out localTypeFilterBox,
                out localGrid,
                out localDescription,
                out localVersionBox,
                out localFolderButton,
                out addLocalButton,
                out onlineState,
                out onlineLoginButton,
                out onlineRefreshButton,
                out fullOnlineButton,
                out onlineSearchBox,
                out onlineTypeFilterBox,
                out onlineGrid,
                out onlineDescription,
                out onlineVersionBox,
                out onlineDownloadButton,
                out onlineQueueButton,
                out importDownloadedButton);
            repositoryPane.Margin = new Padding(4, 0, 0, 0);
            workspaceLayout.Controls.Add(repositoryPane, 2, 0);

            RefreshLocalTypeFilter();
            RefreshOnlineTypeFilter();
            WireEvents();
            SelectSource(ResourceCatalogSource.Local);
            UpdateControlState();
        }

        internal void RefreshData(
            ToolboxStatus status,
            bool repositoryRefreshed)
        {
            if (status == null)
            {
                throw new ArgumentNullException("status");
            }

            previewMode = false;
            activeProfileName = Clean(status.ActiveProfile);
            blockingProcessCount = status.BlockingProcesses == null
                ? 0
                : status.BlockingProcesses.Count;
            profiles = (status.Profiles ?? new List<KopProfileInfo>())
                .Where(item => item != null)
                .Select(CloneProfile)
                .ToList();
            var repositoryRefreshSucceeded = repositoryRefreshed &&
                string.IsNullOrWhiteSpace(status.RepositoryError);
            if (repositoryRefreshSucceeded)
            {
                localRepositoryRecords = (status.RepositoryPackages ??
                    new List<RepositoryPackageInfo>())
                    .Where(item => item != null)
                    .Select(CloneRepositoryRecord)
                    .ToList();
                localCatalogRecords = (status.LocalResources ??
                    new List<LocalResourceInfo>())
                    .Where(item => item != null)
                    .Select(CloneLocalResource)
                    .ToList();
            }

            refreshRevision++;
            PopulateProfiles(selectedProfileName);
            RebuildResourceSnapshot();
            PopulatePackageGrid();
            RefreshLocalTypeFilter();
            PopulateLocalGrid();
            UpdateProfileState();
            localState.Text = repositoryRefreshed &&
                !repositoryRefreshSucceeded
                ? localCatalogRecords.Count == 0
                    ? "本地仓库更新失败；尚无可用快照。"
                    : string.Format(
                        "本地仓库更新失败 · 保留上次成功读取的 {0} 个精确版本",
                        localCatalogRecords.Count)
                : repositoryRefreshSucceeded
                ? string.Format(
                    "本地资源已刷新 · {0} 个精确版本",
                    localCatalogRecords.Count)
                : localCatalogRecords.Count == 0
                    ? "本地仓库尚未读取；点击“更新本地资源”。"
                    : string.Format(
                        "沿用已加载目录 · {0} 个精确版本",
                        localCatalogRecords.Count);
            UpdateControlState();
        }

        internal void PrepareForVersionSwitch()
        {
            CancelOnlineDownload();
            profiles.Clear();
            localRepositoryRecords.Clear();
            localCatalogRecords.Clear();
            localResources.Clear();
            localResourceLocations.Clear();
            localExactVersions.Clear();
            onlineResources.Clear();
            interactionSnapshot = new ConfigurationWorkbenchSnapshot(
                new ResourceCatalogItem[0],
                false);
            activeProfileName = null;
            selectedProfileName = null;
            lastDownloadedItem = null;
            refreshRevision++;

            suppressProfileEvents = true;
            profileBox.Items.Clear();
            suppressProfileEvents = false;
            packageGrid.Rows.Clear();
            localGrid.Rows.Clear();
            localVersionBox.Items.Clear();
            profileSummary.Text = "正在切换 Sim 版本并重新读取配置……";
            activeProfileMarker.Text = "切换中";
            localState.Text = "等待新版本的本地仓库快照。";
            UpdateControlState();
        }

        internal void LoadPreviewData()
        {
            CancelOnlineDownload();
            previewMode = true;
            operationRunning = false;
            networkCallCount = 0;
            mutationCallCount = 0;
            previewOnlineDirectInstallCount = 0;
            onlineLoggedIn = true;
            activeProfileName = "pipeline-simulator";
            blockingProcessCount = 0;

            var active = new KopProfileInfo
            {
                Name = "pipeline-simulator",
                FilePath = "preview.profile",
            };
            active.Packages.Add(new OptionPackageInfo
            {
                Name = "iiQKA.Base",
                Version = "1.2.0",
            });
            profiles = new List<KopProfileInfo>
            {
                active,
                new KopProfileInfo
                {
                    Name = "commissioning-cell",
                    FilePath = "preview-secondary.profile",
                },
            };
            localRepositoryRecords = new List<RepositoryPackageInfo>
            {
                new RepositoryPackageInfo
                {
                    Name = "iiQKA.Base",
                    Version = "1.2.0",
                    Sha256 = new string('A', 64),
                    ControllerCompatibility = "KSS 9.x",
                    SimCompatibility = "iiQWorks.Sim 1.3",
                    IsLoadedByActiveProfile = true,
                },
                new RepositoryPackageInfo
                {
                    Name = "iiQKA.Vision",
                    Version = "2.1.0",
                    Sha256 = new string('B', 64),
                    ControllerCompatibility = "KSS 9.x",
                    SimCompatibility = "iiQWorks.Sim 1.3",
                },
                new RepositoryPackageInfo
                {
                    Name = "iiQKA.Vision",
                    Version = "2.0.0",
                    Sha256 = new string('D', 64),
                    ControllerCompatibility = "KSS 9.x",
                    SimCompatibility = "iiQWorks.Sim 1.3",
                },
                new RepositoryPackageInfo
                {
                    Name = "GripperControl",
                    Version = "1.4.2",
                    Sha256 = new string('C', 64),
                    ControllerCompatibility = "KSS 9.x",
                    SimCompatibility = "iiQWorks.Sim 1.3",
                },
            };
            localCatalogRecords = localRepositoryRecords
                .Select(record => NewPreviewLocalResource(
                    "kop",
                    record.Name,
                    record.Name,
                    record.Version,
                    true,
                    record.Sha256,
                    record.IsLoadedByActiveProfile))
                .Concat(new[]
                {
                    NewPreviewLocalResource(
                        "application",
                        "preview-runtime",
                        "iiQWorks Runtime",
                        "1.1.0",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "bundle",
                        "preview-bundle",
                        "KUKA Engineering Bundle",
                        "3.2.0",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "devicedescription",
                        "preview-device-description",
                        "PROFINET Device Description",
                        "3.0.1",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "kip",
                        "preview-reporting",
                        "KUKA Reporting",
                        "1.1.1",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "os",
                        "preview-controller-image",
                        "KUKA System Image",
                        "9.2.0",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "script",
                        "preview-commissioning-script",
                        "Commissioning Script",
                        "1.0.0",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "swu",
                        "preview-base-system",
                        "iiQKA Base System",
                        "2.1.5",
                        false,
                        string.Empty,
                        false),
                    NewPreviewLocalResource(
                        "vcmx",
                        "preview-visual-component",
                        "KUKA Visual Component",
                        "4.10.0",
                        false,
                        string.Empty,
                        false),
                })
                .ToList();

            onlineItems = new List<CockpitCatalogItem>
            {
                NewPreviewOnlineItem(
                    "preview-vision",
                    "iiQKA.AI Vision",
                    "KOP",
                    new[] { "2.1.0", "2.0.2" }),
                NewPreviewOnlineItem(
                    "preview-apptech",
                    "iiQKA.AppTech",
                    "KOP",
                    new[] { "2.0.2.18", "2.0.1" }),
                NewPreviewOnlineItem(
                    "preview-runtime",
                    "iiQWorks Runtime",
                    "Application",
                    new[] { "1.1.0" }),
                NewPreviewOnlineItem(
                    "preview-controller-image",
                    "KUKA System Image",
                    "OS",
                    new[] { "9.2.0" }),
                NewPreviewOnlineItem(
                    "preview-device-description",
                    "PROFINET Device Description",
                    "DeviceDescription",
                    new[] { "3.0.1" }),
                NewPreviewOnlineItem(
                    "preview-visual-component",
                    "KUKA Visual Component",
                    "VCMX",
                    new[] { "4.10.0" }),
            };
            onlineExactVersions.Clear();
            localExactVersions.Clear();
            lastDownloadedItem = null;
            refreshRevision++;

            PopulateProfiles(activeProfileName);
            RebuildResourceSnapshot();
            PopulatePackageGrid();
            RefreshLocalTypeFilter();
            PopulateLocalGrid();
            RefreshOnlineTypeFilter();
            PopulateOnlineGrid();
            UpdateProfileState();
            localState.Text = "预览数据 · 本地资源不会写入真实配置";
            onlineState.Text = "预览模式 · 零网络、零下载、零写入";
            SelectSource(ResourceCatalogSource.Local);
            UpdateControlState();
        }

        internal bool SelectProfileForPreview(string name)
        {
            return SelectProfile(name);
        }

        internal bool SelectProfile(string name)
        {
            var requested = Clean(name);
            if (string.IsNullOrEmpty(requested))
            {
                return false;
            }

            for (var index = 0; index < profileBox.Items.Count; index++)
            {
                if (string.Equals(
                        Convert.ToString(profileBox.Items[index]),
                        requested,
                        StringComparison.OrdinalIgnoreCase))
                {
                    profileBox.SelectedIndex = index;
                    return true;
                }
            }
            return false;
        }

        internal bool HorizontalLayoutReadyForProbe
        {
            get
            {
                return workspaceLayout.ColumnCount == 3 &&
                    configurationPane.Visible &&
                    removalPane.Visible &&
                    repositoryPane.Visible &&
                    configurationPane.Width > 0 &&
                    removalPane.Width > 0 &&
                    repositoryPane.Width > 0;
            }
        }

        internal int LeftPanePercentForProbe
        {
            get
            {
                var available = Math.Max(
                    1,
                    configurationPane.Width + repositoryPane.Width);
                return (int)Math.Round(
                    configurationPane.Width * 100D / available);
            }
        }

        internal bool SplitLayoutFollowsPolicyForProbe
        {
            get
            {
                if (!HorizontalLayoutReadyForProbe)
                {
                    return false;
                }
                var available = configurationPane.Width +
                    repositoryPane.Width;
                var expected = (int)Math.Round(available * 0.44D);
                return Math.Abs(configurationPane.Width - expected) <= 2 &&
                    removalPane.Width == ActionRailWidth -
                        removalPane.Margin.Horizontal;
            }
        }

        internal bool TrashBetweenPanesForProbe
        {
            get
            {
                return configurationPane.Right <= removalPane.Left &&
                    removalPane.Right <= repositoryPane.Left;
            }
        }

        internal bool SourceButtonsEqualForProbe
        {
            get
            {
                var sourceSwitch = localSourceButton.Parent as TableLayoutPanel;
                var expectedGap = ScaleLogical(sourceSwitch, 8);
                return sourceSwitch != null &&
                    object.ReferenceEquals(
                        onlineSourceButton.Parent,
                        sourceSwitch) &&
                    localSourceButton.Width == onlineSourceButton.Width &&
                    localSourceButton.Height == onlineSourceButton.Height &&
                    localSourceButton.Top == onlineSourceButton.Top &&
                    onlineSourceButton.Left - localSourceButton.Right ==
                        expectedGap &&
                    localSourceButton.Margin == onlineSourceButton.Margin &&
                    localSourceButton.Padding == onlineSourceButton.Padding &&
                    localSourceButton.FlatAppearance.BorderSize ==
                        onlineSourceButton.FlatAppearance.BorderSize &&
                    localSourceButton.FlatAppearance.BorderSize == 1 &&
                    localSourceButton.Font.Equals(onlineSourceButton.Font) &&
                    localSourceButton.TextAlign ==
                        onlineSourceButton.TextAlign &&
                    localSourceButton.TextImageRelation ==
                        TextImageRelation.ImageBeforeText &&
                    onlineSourceButton.TextImageRelation ==
                        TextImageRelation.ImageBeforeText &&
                    localSourceButton.Image != null &&
                    onlineSourceButton.Image != null;
            }
        }

        internal bool SourceButtonsLabeledForProbe
        {
            get
            {
                return string.Equals(
                        localSourceButton.Text,
                        "本地",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        onlineSourceButton.Text,
                        "在线",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        localSourceButton.AccessibleName,
                        "本地仓库",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        onlineSourceButton.AccessibleName,
                        "在线仓库",
                        StringComparison.Ordinal);
            }
        }

        internal bool SourceButtonsCompactForProbe
        {
            get
            {
                var sourceSwitch = localSourceButton.Parent;
                var minimumWidth = ScaleLogical(sourceSwitch, 96);
                var maximumWidth = ScaleLogical(sourceSwitch, 108);
                var minimumHeight = ScaleLogical(sourceSwitch, 32);
                return localSourceButton.Width >= minimumWidth &&
                    localSourceButton.Width <= maximumWidth &&
                    onlineSourceButton.Width >= minimumWidth &&
                    onlineSourceButton.Width <= maximumWidth &&
                    localSourceButton.Height >= minimumHeight &&
                    localSourceButton.Width >=
                        localSourceButton.Height * 2;
            }
        }

        internal int SourceButtonWidthForProbe
        {
            get { return localSourceButton.Width; }
        }

        internal int SourceButtonHeightForProbe
        {
            get { return localSourceButton.Height; }
        }

        internal int SourceButtonGapForProbe
        {
            get
            {
                return onlineSourceButton.Left - localSourceButton.Right;
            }
        }

        internal string SourceButtonGeometryForProbe
        {
            get
            {
                return string.Format(
                    "{0},{1},{2},{3}|{4},{5},{6},{7}",
                    localSourceButton.Left,
                    localSourceButton.Top,
                    localSourceButton.Width,
                    localSourceButton.Height,
                    onlineSourceButton.Left,
                    onlineSourceButton.Top,
                    onlineSourceButton.Width,
                    onlineSourceButton.Height);
            }
        }

        internal bool IconGuidanceForProbe
        {
            get
            {
                var actionButtons = new[]
                {
                    switchProfileButton,
                    createProfileButton,
                    cloneProfileButton,
                    renameProfileButton,
                    deleteProfileButton,
                    removePackageButton,
                    localRefreshButton,
                    localFolderButton,
                    addLocalButton,
                    onlineLoginButton,
                    onlineRefreshButton,
                    fullOnlineButton,
                    onlineDownloadButton,
                    onlineQueueButton,
                    importDownloadedButton,
                };
                return actionButtons.All(button =>
                        button != null &&
                        string.IsNullOrEmpty(button.Text) &&
                        button.Image != null &&
                        !string.IsNullOrWhiteSpace(button.AccessibleName)) &&
                    SourceButtonsLabeledForProbe &&
                    localSourceButton.Image != null &&
                    onlineSourceButton.Image != null &&
                    string.IsNullOrEmpty(addDropLabel.Text) &&
                    string.IsNullOrEmpty(removeDropLabel.Text) &&
                    !string.IsNullOrWhiteSpace(
                        addDropZone.AccessibleDescription) &&
                    !string.IsNullOrWhiteSpace(
                        removeDropZone.AccessibleDescription);
            }
        }

        internal bool OnlineQueueButtonAdjacentForProbe
        {
            get
            {
                var layout = onlineDownloadButton.Parent as TableLayoutPanel;
                return layout != null &&
                    object.ReferenceEquals(layout, onlineQueueButton.Parent) &&
                    object.ReferenceEquals(
                        layout,
                        importDownloadedButton.Parent) &&
                    layout.GetColumn(onlineDownloadButton) == 2 &&
                    layout.GetColumn(onlineQueueButton) == 3 &&
                    layout.GetColumn(importDownloadedButton) == 4 &&
                    string.Equals(
                        onlineQueueButton.AccessibleName,
                        "添加到下载队列",
                        StringComparison.Ordinal) &&
                    onlineQueueButton.Image != null;
            }
        }

        internal bool DragThresholdConfiguredForProbe
        {
            get
            {
                return localGrid != null && packageGrid != null &&
                    !string.Equals(
                        CatalogDragFormat,
                        BoundPackageDragFormat,
                        StringComparison.Ordinal);
            }
        }

        internal bool TrashAcceptsBoundPackageForProbe
        {
            get
            {
                var resource = interactionSnapshot.Resources.FirstOrDefault(
                    item => item.IsBoundToActiveConfiguration);
                return EvaluateTrashFormatForProbe(
                    resource,
                    BoundPackageDragFormat,
                    false) == DragDropEffects.Move;
            }
        }

        internal bool TrashRejectsCatalogResourceForProbe
        {
            get
            {
                var resource = interactionSnapshot.Resources.FirstOrDefault(
                    item => item.IsBoundToActiveConfiguration);
                return EvaluateTrashFormatForProbe(
                    resource,
                    CatalogDragFormat,
                    false) == DragDropEffects.None;
            }
        }

        internal bool TrashRejectsStalePackageForProbe
        {
            get
            {
                var resource = interactionSnapshot.Resources.FirstOrDefault(
                    item => item.IsBoundToActiveConfiguration);
                return EvaluateTrashFormatForProbe(
                    resource,
                    BoundPackageDragFormat,
                    true) == DragDropEffects.None;
            }
        }

        internal string SelectedProfileNameForProbe
        {
            get { return Convert.ToString(profileBox.SelectedItem); }
        }

        internal bool DropTargetsConfiguredForProbe
        {
            get
            {
                return addDropZone.AllowDrop &&
                    addDropLabel.AllowDrop &&
                    packageGrid.AllowDrop &&
                    removeDropZone.AllowDrop &&
                    removeDropLabel.AllowDrop &&
                    removePackageButton.AllowDrop;
            }
        }

        internal ResourceCatalogSource SelectedSourceForProbe
        {
            get { return selectedSource; }
        }

        internal bool PreviewModeForProbe
        {
            get { return previewMode; }
        }

        internal int NetworkCallCountForProbe
        {
            get { return networkCallCount; }
        }

        internal int MutationCallCountForProbe
        {
            get { return mutationCallCount; }
        }

        internal long RefreshRevisionForProbe
        {
            get { return refreshRevision; }
        }

        internal string[] LocalResourceIdsForProbe
        {
            get
            {
                return localResources
                    .Select(item => item.ResourceId)
                    .ToArray();
            }
        }

        internal bool SelectSourceForPreview(ResourceCatalogSource source)
        {
            if (!previewMode)
            {
                return false;
            }
            SelectSource(source);
            return selectedSource == source;
        }

        internal void ShowRepositorySource(ResourceCatalogSource source)
        {
            SelectSource(source);
        }

        internal bool OnlineAllTypesAvailableForProbe
        {
            get
            {
                var required = new[]
                {
                    "application",
                    "bundle",
                    "devicedescription",
                    "kop",
                    "kip",
                    "os",
                    "script",
                    "swu",
                    "vcmx",
                };
                var available = onlineTypeFilterBox.Items
                    .Cast<object>()
                    .Select(item => item as CatalogTypeOption)
                    .Where(item => item != null)
                    .Select(item => NormalizeCatalogType(item.Value))
                    .ToArray();
                return required.All(type => available.Contains(
                    type,
                    StringComparer.OrdinalIgnoreCase));
            }
        }

        internal bool LocalAllTypesAvailableForProbe
        {
            get
            {
                var required = new[]
                {
                    "application",
                    "bundle",
                    "devicedescription",
                    "kop",
                    "kip",
                    "os",
                    "script",
                    "swu",
                    "vcmx",
                };
                var available = localTypeFilterBox.Items
                    .Cast<object>()
                    .Select(item => item as CatalogTypeOption)
                    .Where(item => item != null)
                    .Select(item => NormalizeCatalogType(item.Value))
                    .ToArray();
                return required.All(type => available.Contains(
                    type,
                    StringComparer.OrdinalIgnoreCase));
            }
        }

        internal bool TypeFiltersBilingualForProbe
        {
            get
            {
                return TypeFilterIsBilingual(localTypeFilterBox) &&
                    TypeFilterIsBilingual(onlineTypeFilterBox);
            }
        }

        internal bool ResourceDetailsAndVersionsVisibleForProbe
        {
            get
            {
                return localDescription.Visible &&
                    onlineDescription.Text.Contains("简介 / Description") &&
                    localDescription.Text.Contains("简介 / Description") &&
                    localVersionBox.Items.Count > 0 &&
                    onlineVersionBox.Items.Count > 0 &&
                    string.Equals(
                        localVersionBox.AccessibleName,
                        "本地资源精确版本 / Local exact version",
                        StringComparison.Ordinal) &&
                    string.Equals(
                        onlineVersionBox.AccessibleName,
                        "在线资源精确版本 / Online exact version",
                        StringComparison.Ordinal);
            }
        }

        internal bool OnlineDirectInstallReadyForProbe
        {
            get
            {
                var resource = onlineResources.FirstOrDefault(item =>
                    IsKop(item.ResourceType));
                if (resource == null)
                {
                    return false;
                }
                var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                    interactionSnapshot,
                    ConfigurationResourceDragToken.FromSnapshot(
                        interactionSnapshot,
                        resource));
                return decision.Allowed && string.Equals(
                    decision.Code,
                    ConfigurationWorkbenchDecisionCodes.OnlineReady,
                    StringComparison.Ordinal);
            }
        }

        internal bool ExerciseOnlineMultiSelectForPreview()
        {
            if (!previewMode || !onlineGrid.MultiSelect ||
                onlineGrid.Rows.Count < 2)
            {
                return false;
            }
            onlineGrid.ClearSelection();
            onlineGrid.CurrentCell = onlineGrid.Rows[0].Cells[0];
            onlineGrid.Rows[0].Selected = true;
            onlineGrid.Rows[1].Selected = true;
            var selected = SelectedOnlineItems();
            if (selected.Count != 2 || selected.Any(item =>
                    string.IsNullOrWhiteSpace(SelectedOnlineVersion(item))))
            {
                return false;
            }
            var networkBefore = networkCallCount;
            var mutationsBefore = mutationCallCount;
            DownloadSelectedOnlineAsync().GetAwaiter().GetResult();
            return networkCallCount == networkBefore &&
                mutationCallCount == mutationsBefore &&
                lastDownloadedItem != null &&
                lastDownloadedItem.Success;
        }

        internal bool ExerciseOnlineQueueForPreview()
        {
            if (!previewMode || enqueueOnlineDownloads == null ||
                !onlineGrid.MultiSelect || onlineGrid.Rows.Count < 2)
            {
                return false;
            }
            var sourceBefore = selectedSource;
            try
            {
                SelectSource(ResourceCatalogSource.Online);
                onlineGrid.ClearSelection();
                onlineGrid.CurrentCell = onlineGrid.Rows[0].Cells[0];
                onlineGrid.Rows[0].Selected = true;
                onlineGrid.Rows[1].Selected = true;
                PopulateOnlineVersions();
                var networkBefore = networkCallCount;
                var mutationsBefore = mutationCallCount;
                UpdateControlState();
                if (!onlineQueueButton.Enabled ||
                    !onlineQueueButton.Visible)
                {
                    return false;
                }
                onlineQueueButton.PerformClick();
                var duplicateAdded = QueueSelectedOnlineDownloads();
                return duplicateAdded == 0 &&
                    networkCallCount == networkBefore &&
                    mutationCallCount == mutationsBefore;
            }
            finally
            {
                SelectSource(sourceBefore);
            }
        }

        internal bool ExerciseOnlineDirectInstallForPreview()
        {
            if (!previewMode)
            {
                return false;
            }
            var resource = onlineResources.FirstOrDefault(item =>
                IsKop(item.ResourceType));
            if (resource == null)
            {
                return false;
            }
            var networkBefore = networkCallCount;
            var mutationsBefore = mutationCallCount;
            var completedBefore = previewOnlineDirectInstallCount;
            BindByTokenAsync(ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource))
                .GetAwaiter()
                .GetResult();
            return previewOnlineDirectInstallCount == completedBefore + 1 &&
                networkCallCount == networkBefore &&
                mutationCallCount == mutationsBefore;
        }

        internal bool LocalOnlyKopInstallableForProbe
        {
            get
            {
                return localResources.Any(item =>
                        item.CanBindToConfiguration) &&
                    localResources.Any(item =>
                        !string.Equals(
                            NormalizeCatalogType(item.ResourceType),
                            "kop",
                            StringComparison.OrdinalIgnoreCase)) &&
                    localResources
                        .Where(item => item.CanBindToConfiguration)
                        .All(item => string.Equals(
                            NormalizeCatalogType(item.ResourceType),
                            "kop",
                            StringComparison.OrdinalIgnoreCase));
            }
        }

        internal bool LocalFolderGuidanceForProbe
        {
            get
            {
                return localFolderButton != null &&
                    localFolderButton.Image != null &&
                    string.Equals(
                        localFolderButton.AccessibleName,
                        "打开所选资源所在文件夹",
                        StringComparison.Ordinal) &&
                    localResources.All(item =>
                        localResourceLocations.ContainsKey(item.ResourceId) ||
                        item.IsBoundToActiveConfiguration);
            }
        }

        internal bool ExerciseLocalVersionSelectionForPreview()
        {
            if (!previewMode || !SelectLocalTypeForPreview("kop"))
            {
                return false;
            }
            var familyId = ResourceCatalogItem.BuildResourceId(
                "kop",
                "iiQKA.Vision",
                string.Empty).Replace("resource-", "family-");
            var row = localGrid.Rows.Cast<DataGridViewRow>()
                .FirstOrDefault(candidate =>
                {
                    var resource = candidate.Tag as ResourceCatalogItem;
                    return resource != null && string.Equals(
                        resource.ResourceFamilyId,
                        familyId,
                        StringComparison.Ordinal);
                });
            if (row == null)
            {
                return false;
            }
            localGrid.ClearSelection();
            row.Selected = true;
            localGrid.CurrentCell = row.Cells[0];
            PopulateLocalVersions();
            var olderIndex = localVersionBox.Items.IndexOf("2.0.0");
            if (olderIndex < 0 || localVersionBox.Items.Count != 2)
            {
                return false;
            }
            localVersionBox.SelectedIndex = olderIndex;
            ApplySelectedLocalVersionToRow();
            var selected = SelectedGridResource(localGrid);
            return selected != null &&
                string.Equals(selected.Version, "2.0.0",
                    StringComparison.OrdinalIgnoreCase) &&
                selected.CanBindToConfiguration &&
                string.Equals(
                    Convert.ToString(row.Cells["Version"].Value),
                    "2.0.0",
                    StringComparison.OrdinalIgnoreCase);
        }

        internal bool LocalNonKopRejectedForPreview()
        {
            var resource = localResources.FirstOrDefault(item =>
                !string.Equals(
                    NormalizeCatalogType(item.ResourceType),
                    "kop",
                    StringComparison.OrdinalIgnoreCase));
            if (!previewMode || resource == null)
            {
                return false;
            }
            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource));
            return !decision.Allowed &&
                string.Equals(
                    decision.Code,
                    ConfigurationWorkbenchDecisionCodes.LocalViewOnly,
                    StringComparison.Ordinal);
        }

        private bool SelectLocalTypeForPreview(string type)
        {
            var normalized = NormalizeCatalogType(type);
            for (var index = 0;
                index < localTypeFilterBox.Items.Count;
                index++)
            {
                var option = localTypeFilterBox.Items[index]
                    as CatalogTypeOption;
                if (option != null && string.Equals(
                        NormalizeCatalogType(option.Value),
                        normalized,
                        StringComparison.OrdinalIgnoreCase))
                {
                    localTypeFilterBox.SelectedIndex = index;
                    PopulateLocalGrid();
                    return localGrid.Rows.Cast<DataGridViewRow>()
                        .All(row =>
                        {
                            var item = row.Tag as ResourceCatalogItem;
                            return item != null && string.Equals(
                                NormalizeCatalogType(item.ResourceType),
                                normalized,
                                StringComparison.OrdinalIgnoreCase);
                        });
                }
            }
            return false;
        }

        internal bool OnlineNonKopFilesRemainNonKopForProbe
        {
            get
            {
                return onlineItems
                    .Where(item => !IsKop(item.Type))
                    .SelectMany(item =>
                        (item.Versions ?? new string[0])
                            .Select(version => new
                            {
                                Item = item,
                                Version = version,
                            }))
                    .All(pair => !string.Equals(
                        Path.GetExtension(
                            OnlineFileName(pair.Item, pair.Version)),
                        ".kop",
                        StringComparison.OrdinalIgnoreCase));
            }
        }

        internal bool ExerciseOnlineTypeDownloadForPreview(
            string type,
            bool expectKopImport)
        {
            if (!previewMode || !SelectOnlineTypeForPreview(type) ||
                onlineGrid.Rows.Count == 0)
            {
                return false;
            }
            onlineGrid.ClearSelection();
            onlineGrid.Rows[0].Selected = true;
            onlineGrid.CurrentCell = onlineGrid.Rows[0].Cells[0];
            PopulateOnlineVersions();
            if (onlineVersionBox.Items.Count == 0)
            {
                return false;
            }
            onlineVersionBox.SelectedIndex = 0;
            DownloadSelectedOnlineAsync().GetAwaiter().GetResult();
            var downloadedKop = lastDownloadedItem != null &&
                IsKop(lastDownloadedItem.Type) &&
                string.Equals(
                    Path.GetExtension(lastDownloadedItem.TargetFilePath),
                    ".kop",
                    StringComparison.OrdinalIgnoreCase);
            return lastDownloadedItem != null &&
                lastDownloadedItem.Success &&
                downloadedKop == expectKopImport &&
                importDownloadedButton.Enabled == expectKopImport;
        }

        private bool SelectOnlineTypeForPreview(string type)
        {
            var normalized = NormalizeCatalogType(type);
            for (var index = 0;
                index < onlineTypeFilterBox.Items.Count;
                index++)
            {
                var option = onlineTypeFilterBox.Items[index]
                    as CatalogTypeOption;
                if (option != null && string.Equals(
                        NormalizeCatalogType(option.Value),
                        normalized,
                        StringComparison.OrdinalIgnoreCase))
                {
                    onlineTypeFilterBox.SelectedIndex = index;
                    PopulateOnlineGrid();
                    return onlineGrid.Rows.Cast<DataGridViewRow>()
                        .All(row =>
                        {
                            var item = row.Tag as CockpitCatalogItem;
                            return item != null && string.Equals(
                                NormalizeCatalogType(item.Type),
                                normalized,
                                StringComparison.OrdinalIgnoreCase);
                        });
                }
            }
            return false;
        }

        private DragDropEffects EvaluateTrashFormatForProbe(
            ResourceCatalogItem resource,
            string format,
            bool stale)
        {
            if (resource == null)
            {
                return DragDropEffects.None;
            }
            var token = ConfigurationResourceDragToken.FromSnapshot(
                interactionSnapshot,
                resource);
            if (stale)
            {
                token = new ConfigurationResourceDragToken(
                    token.ResourceId,
                    token.Revision + "-stale");
            }
            var data = new DataObject();
            data.SetData(format, false, token);
            var parsed = ReadDragToken(data, BoundPackageDragFormat);
            var decision = ConfigurationWorkbenchPolicy.EvaluateRemove(
                interactionSnapshot,
                parsed);
            return decision.Allowed
                ? DragDropEffects.Move
                : DragDropEffects.None;
        }

        internal ConfigurationResourceDragToken CreateDragTokenForPreview(
            string resourceId)
        {
            var resource = interactionSnapshot.Resources.FirstOrDefault(item =>
                string.Equals(
                    item.ResourceId,
                    resourceId,
                    StringComparison.Ordinal));
            return resource == null
                ? null
                : ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource);
        }

        internal ConfigurationResourceDragToken CreateOnlineDragTokenForPreview(
            string resourceId)
        {
            var resource = interactionSnapshot.Resources.FirstOrDefault(item =>
                item.Source == ResourceCatalogSource.Online &&
                string.Equals(
                    item.ResourceId,
                    resourceId,
                    StringComparison.Ordinal));
            return resource == null
                ? null
                : ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource);
        }

        internal ConfigurationWorkbenchDecision EvaluateAddForPreview(
            string resourceId,
            string revision)
        {
            ConfigurationResourceDragToken token;
            try
            {
                token = new ConfigurationResourceDragToken(
                    resourceId,
                    revision);
            }
            catch (ArgumentException)
            {
                return ConfigurationWorkbenchPolicy.EvaluateAdd(
                    interactionSnapshot,
                    null);
            }
            return ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
        }

        internal ConfigurationWorkbenchDecision EvaluateRemoveForPreview(
            string resourceId,
            string revision)
        {
            ConfigurationResourceDragToken token;
            try
            {
                token = new ConfigurationResourceDragToken(
                    resourceId,
                    revision);
            }
            catch (ArgumentException)
            {
                return ConfigurationWorkbenchPolicy.EvaluateRemove(
                    interactionSnapshot,
                    null);
            }
            return ConfigurationWorkbenchPolicy.EvaluateRemove(
                interactionSnapshot,
                token);
        }

        internal bool ResolvesDragTokenForPreview(
            string resourceId,
            string revision)
        {
            try
            {
                return ResolveCurrentResource(
                    new ConfigurationResourceDragToken(
                        resourceId,
                        revision)) != null;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelOnlineDownload();
                installProgressTimer.Stop();
                installProgressTimer.Dispose();
                workbenchToolTip.Dispose();
            }
            base.Dispose(disposing);
        }

        private Control BuildConfigurationPane(
            out ComboBox profileSelector,
            out Label activeMarker,
            out Label summary,
            out Button switchButton,
            out Button createButton,
            out Button cloneButton,
            out Button renameButton,
            out Button deleteButton,
            out DataGridView packages,
            out Panel addZone,
            out Label addLabel,
            out Panel progressHost,
            out Label progressText,
            out Panel progressTrack,
            out Panel progressFill)
        {
            var root = NewCard();
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = Color.Transparent,
                Padding = new Padding(16, 14, 16, 14),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            root.Controls.Add(layout);

            var heading = NewHeading(
                "我的配置",
                string.Empty,
                out summary);
            layout.Controls.Add(heading, 0, 0);

            var selectorRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 4, 0, 6),
            };
            selectorRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            selectorRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 80F));
            selectorRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 40F));
            layout.Controls.Add(selectorRow, 0, 1);

            profileSelector = NewComboBox();
            profileSelector.Dock = DockStyle.Fill;
            profileSelector.Margin = new Padding(0, 10, 8, 10);
            selectorRow.Controls.Add(profileSelector, 0, 0);

            activeMarker = NewBadge("未读取");
            activeMarker.Dock = DockStyle.Fill;
            activeMarker.Margin = new Padding(0, 10, 8, 10);
            selectorRow.Controls.Add(activeMarker, 1, 0);

            switchButton = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                switchButton,
                ToolboxIconKind.Activate,
                "设为当前配置");
            switchButton.Dock = DockStyle.Fill;
            switchButton.Margin = new Padding(0, 10, 0, 10);
            workbenchToolTip.SetToolTip(switchButton, "设为当前配置");
            selectorRow.Controls.Add(switchButton, 2, 0);

            var crud = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
            };
            for (var index = 0; index < 4; index++)
            {
                crud.ColumnStyles.Add(
                    new ColumnStyle(SizeType.Absolute, 42F));
            }
            crud.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            crud.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.Controls.Add(crud, 0, 2);
            createButton = NewButton(string.Empty, false);
            cloneButton = NewButton(string.Empty, false);
            renameButton = NewButton(string.Empty, false);
            deleteButton = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                createButton,
                ToolboxIconKind.Add,
                "新建配置");
            ToolboxTheme.ApplyCompactIconButton(
                cloneButton,
                ToolboxIconKind.Copy,
                "复制配置");
            ToolboxTheme.ApplyCompactIconButton(
                renameButton,
                ToolboxIconKind.Edit,
                "重命名配置");
            ToolboxTheme.ApplyCompactIconButton(
                deleteButton,
                ToolboxIconKind.Trash,
                "删除配置");
            workbenchToolTip.SetToolTip(createButton, "新建配置");
            workbenchToolTip.SetToolTip(cloneButton, "复制配置");
            workbenchToolTip.SetToolTip(renameButton, "重命名配置");
            workbenchToolTip.SetToolTip(deleteButton, "删除配置");
            var crudButtons = new[]
            {
                createButton,
                cloneButton,
                renameButton,
                deleteButton,
            };
            for (var index = 0; index < crudButtons.Length; index++)
            {
                crudButtons[index].Dock = DockStyle.Fill;
                crudButtons[index].Margin = new Padding(
                    index == 0 ? 0 : 2,
                    3,
                    2,
                    3);
                crud.Controls.Add(crudButtons[index], index, 0);
            }

            addZone = NewDropZone(
                string.Empty,
                ToolboxTheme.Border,
                out addLabel);
            addZone.AccessibleName = "添加软件包拖放区";
            addLabel.AccessibleName = "将本地软件包拖入配置";
            var addZoneControl = addZone;
            var addLabelControl = addLabel;
            addLabelControl.Paint += delegate(object sender, PaintEventArgs e)
            {
                ToolboxTheme.PaintLineIcon(
                    e.Graphics,
                    ToolboxTheme.CenterSquare(
                        addLabelControl.ClientRectangle,
                        24),
                    ToolboxIconKind.Import,
                    DropHintColor(addZoneControl));
            };
            SetDropHint(
                addZone,
                addLabel,
                "从右侧本地仓库拖入软件包");
            addZone.Margin = new Padding(0, 4, 0, 6);
            layout.Controls.Add(addZone, 0, 3);

            packages = NewGrid();
            packages.Margin = new Padding(0);
            var packageNameColumn = NewFillColumn("Name", "软件包");
            var packageVersionColumn = NewTextColumn(
                "Version",
                "精确版本",
                96);
            var packageStateColumn = NewTextColumn(
                "State",
                "状态",
                64);
            packageVersionColumn.DefaultCellStyle.Padding =
                new Padding(2, 0, 2, 0);
            packageStateColumn.DefaultCellStyle.Padding =
                new Padding(2, 0, 2, 0);
            packages.Columns.Add(packageNameColumn);
            packages.Columns.Add(packageVersionColumn);
            packages.Columns.Add(packageStateColumn);
            layout.Controls.Add(packages, 0, 4);

            progressHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 7, 0, 3),
                Visible = false,
            };
            progressText = new Label
            {
                Dock = DockStyle.Top,
                Height = 25,
                AutoEllipsis = true,
                Text = "安装进度 · 等待操作",
                ForeColor = ToolboxTheme.Muted,
                TextAlign = ContentAlignment.MiddleLeft,
            };
            progressTrack = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 8,
                BackColor = Color.FromArgb(48, 53, 60),
            };
            progressFill = new Panel
            {
                BackColor = ToolboxTheme.Accent,
                Location = Point.Empty,
                Size = new Size(0, 8),
            };
            progressTrack.Controls.Add(progressFill);
            progressHost.Controls.Add(progressText);
            progressHost.Controls.Add(progressTrack);
            layout.Controls.Add(progressHost, 0, 5);
            return root;
        }

        private Control BuildRemovalPane(
            out Panel removeZone,
            out Label removeLabel,
            out Button removeButton)
        {
            var root = NewCard();
            root.AccessibleName = "配置软件包移除区";
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 1,
                BackColor = Color.Transparent,
                Padding = new Padding(8),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(layout);

            var zone = new Panel
            {
                Dock = DockStyle.Fill,
                AllowDrop = true,
                BackColor = ToolboxTheme.Surface,
                Margin = new Padding(0),
                AccessibleName = "垃圾桶移除配置软件包",
                AccessibleDescription =
                    "拖入配置中的软件包以解除绑定，本地仓库文件保留。",
                Cursor = Cursors.Hand,
                BorderStyle = BorderStyle.FixedSingle,
            };
            layout.Controls.Add(zone, 0, 0);

            var label = new Label
            {
                Dock = DockStyle.Fill,
                Text = string.Empty,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = Color.Transparent,
                AllowDrop = true,
                AccessibleName = "拖入此处移除软件包",
                AccessibleRole = AccessibleRole.PushButton,
            };
            zone.Controls.Add(label);

            label.Paint += delegate(object sender, PaintEventArgs e)
            {
                ToolboxTheme.PaintLineIcon(
                    e.Graphics,
                    ToolboxTheme.CenterSquare(label.ClientRectangle, 30),
                    ToolboxIconKind.Trash,
                    DropHintColor(zone));
            };

            var button = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                button,
                ToolboxIconKind.Trash,
                "移除所选软件包");
            button.Visible = false;
            button.AccessibleName = "移除所选软件包";

            SetDropHint(
                zone,
                label,
                "拖入或点击垃圾桶移除绑定；仓库文件保留");
            workbenchToolTip.SetToolTip(
                button,
                "移除所选绑定；仓库文件保留");
            removeZone = zone;
            removeLabel = label;
            removeButton = button;
            return root;
        }

        private Control BuildRepositoryPane(
            out Button localSource,
            out Button onlineSource,
            out Panel localContent,
            out Panel onlineContent,
            out TextBox localSearch,
            out Label localStatus,
            out Button localRefresh,
            out DarkComboBox localTypeFilter,
            out DataGridView localPackages,
            out Label localDetails,
            out ComboBox localVersion,
            out Button localFolder,
            out Button addLocal,
            out Label onlineStatus,
            out Button onlineLogin,
            out Button onlineRefresh,
            out Button fullOnline,
            out TextBox onlineSearch,
            out DarkComboBox onlineTypeFilter,
            out DataGridView onlinePackages,
            out Label onlineDetails,
            out ComboBox onlineVersion,
            out Button downloadOnline,
            out Button enqueueOnline,
            out Button importDownloaded)
        {
            var root = NewCard();
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent,
                Padding = new Padding(16, 14, 16, 14),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(layout);

            Label headingSummary;
            var title = NewHeading(
                "资源仓库",
                string.Empty,
                out headingSummary);
            layout.Controls.Add(title, 0, 0);

            var sourceSwitch = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 3, 0, 5),
                Padding = Padding.Empty,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
            };
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 108F));
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 8F));
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 108F));
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            sourceSwitch.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            layout.Controls.Add(sourceSwitch, 0, 1);
            localSource = NewButton(string.Empty, false);
            ToolboxTheme.ApplySegmentedSourceButton(
                localSource,
                ToolboxIconKind.LocalRepository,
                "本地",
                "本地仓库");
            localSource.Dock = DockStyle.Fill;
            localSource.Margin = Padding.Empty;
            sourceSwitch.Controls.Add(localSource, 0, 0);
            onlineSource = NewButton(string.Empty, false);
            ToolboxTheme.ApplySegmentedSourceButton(
                onlineSource,
                ToolboxIconKind.OnlineRepository,
                "在线",
                "在线仓库");
            onlineSource.Dock = DockStyle.Fill;
            onlineSource.Margin = Padding.Empty;
            sourceSwitch.Controls.Add(onlineSource, 2, 0);
            workbenchToolTip.SetToolTip(localSource, "显示本地仓库");
            workbenchToolTip.SetToolTip(onlineSource, "显示在线仓库");
            sourceSwitch.Resize += delegate
            {
                var rowHeight = ScaleLogical(sourceSwitch, 44);
                if (Math.Abs(layout.RowStyles[1].Height - rowHeight) > 0.5F)
                {
                    layout.RowStyles[1].Height = rowHeight;
                }
                LayoutSegmentedSourceSwitch(sourceSwitch);
            };
            LayoutSegmentedSourceSwitch(sourceSwitch);

            var contentHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
            };
            layout.Controls.Add(contentHost, 0, 2);

            localContent = BuildLocalRepositoryPage(
                out localSearch,
                out localStatus,
                out localRefresh,
                out localTypeFilter,
                out localPackages,
                out localDetails,
                out localVersion,
                out localFolder,
                out addLocal);
            onlineContent = BuildOnlineRepositoryPage(
                out onlineStatus,
                out onlineLogin,
                out onlineRefresh,
                out fullOnline,
                out onlineSearch,
                out onlineTypeFilter,
                out onlinePackages,
                out onlineDetails,
                out onlineVersion,
                out downloadOnline,
                out enqueueOnline,
                out importDownloaded);
            contentHost.Controls.Add(localContent);
            contentHost.Controls.Add(onlineContent);
            return root;
        }

        private Panel BuildLocalRepositoryPage(
            out TextBox search,
            out Label state,
            out Button refresh,
            out DarkComboBox typeFilter,
            out DataGridView grid,
            out Label description,
            out ComboBox version,
            out Button folder,
            out Button add)
        {
            var page = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            page.Controls.Add(layout);

            state = NewLabel(
                "本地仓库尚未读取。",
                8.2F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            state.Dock = DockStyle.Fill;
            state.TextAlign = ContentAlignment.MiddleLeft;
            state.Visible = false;
            layout.Controls.Add(state, 0, 0);

            var tools = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                BackColor = Color.Transparent,
            };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56F));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            layout.Controls.Add(tools, 0, 1);
            search = NewTextBox("搜索本地资源");
            search.Dock = DockStyle.Fill;
            search.Margin = new Padding(0, 4, 6, 6);
            tools.Controls.Add(search, 0, 0);

            typeFilter = new DarkComboBox(
                ToolboxTheme.Surface,
                ToolboxTheme.Selection,
                ToolboxTheme.Text,
                ToolboxTheme.Muted)
            {
                Dock = DockStyle.Fill,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.2F,
                    FontStyle.Regular),
                Margin = new Padding(0, 4, 6, 6),
                DropDownWidth = 250,
            };
            tools.Controls.Add(typeFilter, 1, 0);

            refresh = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                refresh,
                ToolboxIconKind.Refresh,
                "更新本地资源");
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0, 4, 0, 6);
            workbenchToolTip.SetToolTip(refresh, "更新本地资源");
            tools.Controls.Add(refresh, 2, 0);

            grid = NewGrid();
            grid.Columns.Add(NewFillColumn("Name", "本地资源"));
            grid.Columns.Add(NewTextColumn("Version", "版本", 82));
            grid.Columns.Add(NewTextColumn("Type", "类型", 92));
            grid.Columns.Add(NewTextColumn("State", "状态", 96));
            layout.Controls.Add(grid, 0, 2);

            description = NewResourceDescriptionLabel();
            layout.Controls.Add(description, 0, 3);

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 6, 0, 0),
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            layout.Controls.Add(bottom, 0, 4);

            var versionCaption = NewLabel(
                "版本 / Version",
                8.1F,
                FontStyle.Bold,
                ToolboxTheme.Muted);
            versionCaption.Dock = DockStyle.Fill;
            versionCaption.TextAlign = ContentAlignment.MiddleLeft;
            versionCaption.Margin = new Padding(0, 4, 8, 4);
            bottom.Controls.Add(versionCaption, 0, 0);

            version = NewComboBox();
            version.Dock = DockStyle.Fill;
            version.Margin = new Padding(0, 4, 8, 4);
            version.AccessibleName = "本地资源精确版本 / Local exact version";
            bottom.Controls.Add(version, 1, 0);

            folder = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                folder,
                ToolboxIconKind.Folder,
                "打开所选资源所在文件夹");
            folder.Dock = DockStyle.Fill;
            folder.Margin = new Padding(0, 4, 4, 4);
            workbenchToolTip.SetToolTip(
                folder,
                "打开所选资源所在文件夹");
            bottom.Controls.Add(folder, 2, 0);

            add = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                add,
                ToolboxIconKind.Import,
                "安装所选 KOP 精确版本到配置");
            add.Dock = DockStyle.Fill;
            add.Margin = new Padding(0, 4, 0, 4);
            workbenchToolTip.SetToolTip(
                add,
                "安装所选 KOP 精确版本到配置");
            bottom.Controls.Add(add, 3, 0);
            return page;
        }

        private Panel BuildOnlineRepositoryPage(
            out Label state,
            out Button login,
            out Button refresh,
            out Button fullOnline,
            out TextBox search,
            out DarkComboBox typeFilter,
            out DataGridView grid,
            out Label description,
            out ComboBox version,
            out Button download,
            out Button enqueue,
            out Button importDownloaded)
        {
            var page = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Visible = false,
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            page.Controls.Add(layout);

            state = NewLabel(
                "在线目录按需读取，不会自动下载。",
                8.2F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            state.Dock = DockStyle.Fill;
            state.TextAlign = ContentAlignment.MiddleLeft;
            state.Visible = false;
            layout.Controls.Add(state, 0, 0);

            var actions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                BackColor = Color.Transparent,
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            layout.Controls.Add(actions, 0, 1);
            login = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                login,
                ToolboxIconKind.Login,
                "登录 Cockpit");
            login.Dock = DockStyle.Fill;
            login.Margin = new Padding(0, 4, 4, 6);
            workbenchToolTip.SetToolTip(login, "登录 Cockpit");
            actions.Controls.Add(login, 1, 0);
            refresh = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                refresh,
                ToolboxIconKind.Refresh,
                "刷新在线目录");
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0, 4, 4, 6);
            workbenchToolTip.SetToolTip(refresh, "刷新在线目录");
            actions.Controls.Add(refresh, 2, 0);
            fullOnline = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                fullOnline,
                ToolboxIconKind.Queue,
                "批量下载");
            fullOnline.Dock = DockStyle.Fill;
            fullOnline.Margin = new Padding(0, 4, 0, 6);
            workbenchToolTip.SetToolTip(fullOnline, "批量下载");
            actions.Controls.Add(fullOnline, 3, 0);

            var filters = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
            };
            filters.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 56F));
            filters.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 44F));
            layout.Controls.Add(filters, 0, 2);

            search = NewTextBox("搜索在线目录");
            search.Dock = DockStyle.Fill;
            search.Margin = new Padding(0, 4, 6, 6);
            filters.Controls.Add(search, 0, 0);
            typeFilter = new DarkComboBox(
                ToolboxTheme.Surface,
                ToolboxTheme.Selection,
                ToolboxTheme.Text,
                ToolboxTheme.Muted)
            {
                Dock = DockStyle.Fill,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.2F,
                    FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 6),
                DropDownWidth = 250,
            };
            filters.Controls.Add(typeFilter, 1, 0);

            grid = NewGrid();
            grid.Columns.Add(NewFillColumn("Name", "在线资源"));
            grid.Columns.Add(NewTextColumn("Latest", "所选版本", 100));
            grid.Columns.Add(NewTextColumn("Type", "类型", 184));
            grid.MultiSelect = true;
            layout.Controls.Add(grid, 0, 3);

            description = NewResourceDescriptionLabel();
            layout.Controls.Add(description, 0, 4);

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 5,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 6, 0, 0),
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44F));
            layout.Controls.Add(bottom, 0, 5);
            var versionCaption = NewLabel(
                "版本 / Version",
                8.1F,
                FontStyle.Bold,
                ToolboxTheme.Muted);
            versionCaption.Dock = DockStyle.Fill;
            versionCaption.TextAlign = ContentAlignment.MiddleLeft;
            versionCaption.Margin = new Padding(0, 4, 8, 4);
            bottom.Controls.Add(versionCaption, 0, 0);
            version = NewComboBox();
            version.Dock = DockStyle.Fill;
            version.Margin = new Padding(0, 4, 8, 4);
            version.AccessibleName = "在线资源精确版本 / Online exact version";
            bottom.Controls.Add(version, 1, 0);
            download = NewButton(string.Empty, true);
            ToolboxTheme.ApplyCompactIconButton(
                download,
                ToolboxIconKind.Download,
                "下载所选精确版本（支持多选）",
                true);
            download.Dock = DockStyle.Fill;
            download.Margin = new Padding(0, 4, 4, 4);
            workbenchToolTip.SetToolTip(
                download,
                "下载所选精确版本（Ctrl/Shift 多选）");
            bottom.Controls.Add(download, 2, 0);
            enqueue = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                enqueue,
                ToolboxIconKind.Queue,
                "添加到下载队列");
            enqueue.Dock = DockStyle.Fill;
            enqueue.Margin = new Padding(0, 4, 4, 4);
            workbenchToolTip.SetToolTip(
                enqueue,
                "添加到下载队列（Ctrl/Shift 多选）");
            bottom.Controls.Add(enqueue, 3, 0);
            importDownloaded = NewButton(string.Empty, false);
            ToolboxTheme.ApplyCompactIconButton(
                importDownloaded,
                ToolboxIconKind.Import,
                "加入本地仓库");
            importDownloaded.Dock = DockStyle.Fill;
            importDownloaded.Margin = new Padding(0, 4, 0, 4);
            workbenchToolTip.SetToolTip(
                importDownloaded,
                "将已下载 KOP 加入本地仓库");
            bottom.Controls.Add(importDownloaded, 4, 0);
            return page;
        }

        private void WireEvents()
        {
            profileBox.SelectedIndexChanged += delegate
            {
                if (!suppressProfileEvents)
                {
                    selectedProfileName = Clean(
                        Convert.ToString(profileBox.SelectedItem));
                    if (selectLegacyProfile != null &&
                        !string.IsNullOrEmpty(selectedProfileName))
                    {
                        selectLegacyProfile(selectedProfileName);
                    }
                    RebuildResourceSnapshot();
                    PopulatePackageGrid();
                    PopulateLocalGrid();
                    UpdateProfileState();
                    UpdateControlState();
                }
            };
            switchProfileButton.Click += delegate { SwitchSelectedProfile(); };
            createProfileButton.Click += delegate { InvokeCreateProfileAction(); };
            cloneProfileButton.Click += delegate
            {
                InvokeProfileAction(cloneProfile);
            };
            renameProfileButton.Click += delegate
            {
                InvokeProfileAction(renameProfile);
            };
            deleteProfileButton.Click += delegate { DeleteSelectedProfile(); };

            localSourceButton.Click += delegate
            {
                SelectSource(ResourceCatalogSource.Local);
            };
            onlineSourceButton.Click += delegate
            {
                SelectSource(ResourceCatalogSource.Online);
            };
            localSearchBox.TextChanged += delegate { PopulateLocalGrid(); };
            localTypeFilterBox.SelectedIndexChanged += delegate
            {
                if (!suppressLocalEvents)
                {
                    PopulateLocalGrid();
                }
            };
            localVersionBox.SelectedIndexChanged += delegate
            {
                if (!suppressLocalEvents)
                {
                    StoreSelectedLocalVersion();
                    ApplySelectedLocalVersionToRow();
                    UpdateControlState();
                }
            };
            onlineSearchBox.TextChanged += delegate { PopulateOnlineGrid(); };
            onlineTypeFilterBox.SelectedIndexChanged += delegate
            {
                if (!suppressOnlineEvents)
                {
                    PopulateOnlineGrid();
                }
            };
            localRefreshButton.Click += delegate { RequestLocalRepositoryRefresh(); };
            localFolderButton.Click += delegate { OpenSelectedLocalLocation(); };
            addLocalButton.Click += async delegate
            {
                await BindSelectedLocalAsync();
            };
            removePackageButton.Click += async delegate
            {
                await RemoveSelectedPackageAsync();
            };
            removeDropZone.Click += async delegate
            {
                if (removePackageButton.Enabled)
                {
                    await RemoveSelectedPackageAsync();
                }
            };
            removeDropLabel.Click += async delegate
            {
                if (removePackageButton.Enabled)
                {
                    await RemoveSelectedPackageAsync();
                }
            };

            localGrid.SelectionChanged += delegate
            {
                if (!suppressLocalEvents)
                {
                    PopulateLocalVersions();
                    UpdateControlState();
                }
            };
            packageGrid.SelectionChanged += delegate { UpdateControlState(); };
            onlineGrid.SelectionChanged += delegate
            {
                if (!suppressOnlineEvents)
                {
                    PopulateOnlineVersions();
                    RebuildResourceSnapshot();
                    UpdateControlState();
                }
            };
            onlineVersionBox.SelectedIndexChanged += delegate
            {
                if (!suppressOnlineEvents)
                {
                    StoreSelectedOnlineVersion();
                    ApplySelectedOnlineVersionToRow();
                    RebuildResourceSnapshot();
                    UpdateOnlineDetails();
                    UpdateControlState();
                }
            };
            onlineLoginButton.Click += async delegate
            {
                await LoginOnlineAsync();
            };
            onlineRefreshButton.Click += async delegate
            {
                await RefreshOnlineCatalogAsync();
            };
            onlineDownloadButton.Click += async delegate
            {
                await DownloadSelectedOnlineAsync();
            };
            onlineQueueButton.Click += delegate
            {
                QueueSelectedOnlineDownloads();
            };
            importDownloadedButton.Click += async delegate
            {
                await ImportLastDownloadAsync();
            };
            fullOnlineButton.Click += delegate
            {
                if (previewMode)
                {
                    Report(
                        "预览模式不会打开真实在线仓库或连接 Cockpit。",
                        true);
                    return;
                }
                if (showFullOnlineRepository != null)
                {
                    showFullOnlineRepository();
                }
            };

            localGrid.MouseDown += ArmLocalDrag;
            localGrid.MouseMove += ContinueArmedDrag;
            localGrid.MouseUp += CancelArmedDrag;
            onlineGrid.MouseDown += ArmOnlineDrag;
            onlineGrid.MouseMove += ContinueArmedDrag;
            onlineGrid.MouseUp += CancelArmedDrag;
            packageGrid.MouseDown += ArmBoundPackageDrag;
            packageGrid.MouseMove += ContinueArmedDrag;
            packageGrid.MouseUp += CancelArmedDrag;
            WireAddDropTarget(addDropZone);
            WireAddDropTarget(addDropLabel);
            WireAddDropTarget(packageGrid);
            WireRemoveDropTarget(removeDropZone);
            WireRemoveDropTarget(removeDropLabel);
            WireRemoveDropTarget(removePackageButton);
        }

        private void WireAddDropTarget(Control target)
        {
            target.AllowDrop = true;
            target.DragEnter += AddDropTargetDragEnter;
            target.DragLeave += delegate
            {
                addDropZone.BackColor = ToolboxTheme.Surface;
                ResetDropHints();
            };
            target.DragDrop += async delegate(object sender, DragEventArgs e)
            {
                addDropZone.BackColor = ToolboxTheme.Surface;
                ResetDropHints();
                var token = ReadDragToken(e.Data, CatalogDragFormat);
                await BindByTokenAsync(token);
            };
        }

        private void WireRemoveDropTarget(Control target)
        {
            target.AllowDrop = true;
            target.DragEnter += RemoveDropTargetDragEnter;
            target.DragLeave += delegate
            {
                removeDropZone.BackColor = ToolboxTheme.Surface;
                ResetDropHints();
            };
            target.DragDrop += async delegate(object sender, DragEventArgs e)
            {
                removeDropZone.BackColor = ToolboxTheme.Surface;
                ResetDropHints();
                var token = ReadDragToken(e.Data, BoundPackageDragFormat);
                await RemoveByTokenAsync(token);
            };
        }

        private void AddDropTargetDragEnter(object sender, DragEventArgs e)
        {
            var token = ReadDragToken(e.Data, CatalogDragFormat);
            var draggedResource = ResolveCurrentResource(token);
            if (draggedResource != null &&
                draggedResource.Source == ResourceCatalogSource.Online)
            {
                if (!IsKop(draggedResource.ResourceType))
                {
                    e.Effect = DragDropEffects.None;
                    addDropZone.BackColor = Color.FromArgb(68, 47, 34);
                    SetDropHint(
                        addDropZone,
                        addDropLabel,
                        "只有在线 KOP 可直接拖入配置");
                    return;
                }
                if (!previewMode && !onlineLoggedIn)
                {
                    e.Effect = DragDropEffects.None;
                    addDropZone.BackColor = Color.FromArgb(84, 67, 33);
                    SetDropHint(
                        addDropZone,
                        addDropLabel,
                        "请先登录 Cockpit，再直接拖入安装");
                    return;
                }
            }
            if (draggedResource != null &&
                draggedResource.Source == ResourceCatalogSource.Local &&
                !draggedResource.CanBindToConfiguration)
            {
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(68, 47, 34);
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "仅可拖入可安装仓库中的 KOP");
                return;
            }
            if (draggedResource != null && CanPromptProfileActivation())
            {
                e.Effect = DragDropEffects.Copy;
                addDropZone.BackColor = Color.FromArgb(84, 67, 33);
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "松开后先将配置设为当前");
                return;
            }
            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            if (decision.Code == ConfigurationWorkbenchDecisionCodes.OnlineOnly)
            {
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(68, 47, 34);
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "该在线类型只支持下载，不支持配置安装");
                return;
            }
            if (decision.Code ==
                ConfigurationWorkbenchDecisionCodes.ReplaceRequired)
            {
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(84, 67, 33);
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "请先移除同名旧版本");
                return;
            }

            e.Effect = decision.Allowed
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            addDropZone.BackColor = decision.Allowed
                ? Color.FromArgb(31, 83, 65)
                : ToolboxTheme.Surface;
            SetDropHint(
                addDropZone,
                addDropLabel,
                AddDecisionText(decision));
        }

        private void RemoveDropTargetDragEnter(object sender, DragEventArgs e)
        {
            var token = ReadDragToken(e.Data, BoundPackageDragFormat);
            if (ResolveCurrentResource(token) != null &&
                CanPromptProfileActivation())
            {
                e.Effect = DragDropEffects.Move;
                removeDropZone.BackColor = Color.FromArgb(84, 67, 33);
                SetDropHint(
                    removeDropZone,
                    removeDropLabel,
                    "先将配置设为当前再移除");
                return;
            }
            var decision = ConfigurationWorkbenchPolicy.EvaluateRemove(
                interactionSnapshot,
                token);
            e.Effect = decision.Allowed
                ? DragDropEffects.Move
                : DragDropEffects.None;
            removeDropZone.BackColor = decision.Allowed
                ? Color.FromArgb(92, 50, 38)
                : ToolboxTheme.Surface;
            SetDropHint(
                removeDropZone,
                removeDropLabel,
                decision.Allowed
                    ? "松开后确认移除绑定；仓库文件保留"
                    : "不能移除：" + RemoveRailDecisionText(decision));
        }

        private void ArmLocalDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || operationRunning)
            {
                return;
            }
            var resource = ResourceAt(localGrid, e.Location);
            if (resource == null || !resource.CanBindToConfiguration)
            {
                CancelArmedDrag();
                return;
            }
            ArmResourceDrag(
                localGrid,
                resource,
                DragDropEffects.Copy,
                CatalogDragFormat,
                e.Location);
        }

        private void ArmOnlineDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || operationRunning)
            {
                return;
            }
            var resource = OnlineResourceAt(e.Location);
            if (resource == null || !IsKop(resource.ResourceType))
            {
                CancelArmedDrag();
                return;
            }
            ArmResourceDrag(
                onlineGrid,
                resource,
                DragDropEffects.Copy,
                CatalogDragFormat,
                e.Location);
        }

        private void ArmBoundPackageDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || operationRunning)
            {
                return;
            }
            var resource = ResourceAt(packageGrid, e.Location);
            ArmResourceDrag(
                packageGrid,
                resource,
                DragDropEffects.Move,
                BoundPackageDragFormat,
                e.Location);
        }

        private void ArmResourceDrag(
            Control owner,
            ResourceCatalogItem resource,
            DragDropEffects effects,
            string format,
            Point start)
        {
            CancelArmedDrag();
            if (owner == null || resource == null ||
                string.IsNullOrEmpty(format))
            {
                return;
            }
            dragCandidateOwner = owner;
            dragCandidateResource = resource;
            dragCandidateEffects = effects;
            dragCandidateFormat = format;
            dragCandidateStart = start;
        }

        private void ContinueArmedDrag(object sender, MouseEventArgs e)
        {
            if (dragCandidateOwner == null ||
                dragCandidateResource == null ||
                !ReferenceEquals(sender, dragCandidateOwner))
            {
                return;
            }
            if ((e.Button & MouseButtons.Left) == 0 || operationRunning)
            {
                CancelArmedDrag();
                return;
            }

            var dragSize = SystemInformation.DragSize;
            var threshold = new Rectangle(
                dragCandidateStart.X - dragSize.Width / 2,
                dragCandidateStart.Y - dragSize.Height / 2,
                dragSize.Width,
                dragSize.Height);
            if (threshold.Contains(e.Location))
            {
                return;
            }

            var owner = dragCandidateOwner;
            var resource = dragCandidateResource;
            var effects = dragCandidateEffects;
            var format = dragCandidateFormat;
            CancelArmedDrag();
            var token = ConfigurationResourceDragToken.FromSnapshot(
                interactionSnapshot,
                resource);
            var data = new DataObject();
            data.SetData(format, false, token);
            owner.DoDragDrop(data, effects);
        }

        private void CancelArmedDrag(object sender, MouseEventArgs e)
        {
            CancelArmedDrag();
        }

        private void CancelArmedDrag()
        {
            dragCandidateOwner = null;
            dragCandidateResource = null;
            dragCandidateEffects = DragDropEffects.None;
            dragCandidateFormat = null;
            dragCandidateStart = Point.Empty;
        }

        private static ConfigurationResourceDragToken ReadDragToken(
            IDataObject data,
            string format)
        {
            if (data == null || string.IsNullOrEmpty(format) ||
                !data.GetDataPresent(format, false))
            {
                return null;
            }
            return data.GetData(format, false) as
                ConfigurationResourceDragToken;
        }

        private async Task BindSelectedLocalAsync()
        {
            var resource = SelectedGridResource(localGrid);
            if (resource == null)
            {
                Report("请先选择本地仓库中的一个精确版本。", false);
                return;
            }
            await BindByTokenAsync(
                ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource));
        }

        private async Task BindByTokenAsync(
            ConfigurationResourceDragToken token)
        {
            var resource = ResolveCurrentResource(token);
            if (resource == null)
            {
                Report("资源选择已过期，请刷新后重试。", false);
                return;
            }
            if (resource.Source == ResourceCatalogSource.Online)
            {
                await BindOnlineByTokenAsync(token, resource);
                return;
            }
            if (!resource.CanBindToConfiguration)
            {
                Report(
                    string.Equals(
                        NormalizeCatalogType(resource.ResourceType),
                        "kop",
                        StringComparison.OrdinalIgnoreCase)
                        ? "该 KOP 目前只存在于 Cockpit Downloads；" +
                          "请先加入可安装仓库。"
                        : "该本地资源仅供查看；只有 KOP 可以安装到配置。",
                    false);
                return;
            }
            if (!SelectedProfileIsActive())
            {
                PromptActivateSelectedProfile("添加软件包");
                return;
            }
            var targetProfile = selectedProfileName;
            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            if (decision.Code == ConfigurationWorkbenchDecisionCodes.OnlineOnly)
            {
                Report(
                    "该在线资源类型只支持下载，不能安装到配置。",
                    false);
                return;
            }
            if (decision.Code == ConfigurationWorkbenchDecisionCodes.ReplaceRequired)
            {
                var message =
                    "所选配置已包含同名的其他版本。工具不会自动执行版本事务；" +
                    "请先从左侧移除旧版本，刷新后再添加这个精确版本。";
                Report(message, false);
                if (!previewMode)
                {
                    ToolboxMessageDialog.ShowInformation(
                        this,
                        "需要先移除旧版本",
                        message);
                }
                return;
            }
            if (!decision.Allowed || resource == null)
            {
                Report(AddDecisionText(decision), false);
                return;
            }
            if (!IsSha256(resource.ChecksumSha256))
            {
                Report(
                    "本地仓库资源缺少有效 SHA-256；请先更新本地资源后重试。",
                    false);
                return;
            }
            if (previewMode)
            {
                Report(
                    "预览确认：本地精确版本可拖入配置；未执行任何写入。",
                    true);
                return;
            }

            var packageName = resource.Identifier;
            var packageVersion = resource.Version;
            var packageSha256 = resource.ChecksumSha256;
            KopInstallPlan installPlan = null;
            SetBusy(true, "正在检查前置软件包和安装顺序……");
            ShowInstallProgress(new PackageInstallProgress
            {
                Stage = PackageInstallProgressStage.ResolvingDependencies,
                Percent = 5,
                Message = "正在检查 KOP 清单中的前置软件包……",
            });
            try
            {
                installPlan = await Task.Run(() =>
                    service.PlanRepositoryPackageInstall(
                        packageName,
                        packageVersion,
                        targetProfile,
                        packageSha256));
            }
            catch (Exception ex)
            {
                ShowInstallFailure("前置检查失败：" + ex.Message);
                Report("前置检查失败：" + ex.Message, false);
                return;
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
            if (!CanUpdateUi())
            {
                return;
            }
            if (installPlan == null || !installPlan.Success)
            {
                var planError = installPlan == null
                    ? "未生成安装计划。"
                    : installPlan.Error;
                ShowInstallFailure("前置检查未通过：" + planError);
                Report("前置检查未通过：" + planError, false);
                return;
            }

            resource = FindCurrentLocalResource(
                packageName,
                packageVersion,
                packageSha256);
            token = resource == null
                ? null
                : ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource);
            decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            if (!SelectedProfileIsActive() ||
                !string.Equals(
                    selectedProfileName,
                    targetProfile,
                    StringComparison.OrdinalIgnoreCase) ||
                resource == null ||
                decision.Code !=
                    ConfigurationWorkbenchDecisionCodes.LocalReady)
            {
                ShowInstallFailure("配置或仓库状态已变化，请刷新后重试。");
                Report(
                    "前置检查期间配置或仓库状态已变化，未执行添加；请刷新后重试。",
                    false);
                return;
            }
            ShowInstallProgress(new PackageInstallProgress
            {
                Stage = PackageInstallProgressStage.ResolvingDependencies,
                Percent = 15,
                Message = installPlan.DependenciesToInstall.Any()
                    ? "前置检查完成 · 等待确认安装顺序"
                    : "前置检查完成 · 所有前置条件均已满足",
                TotalItems = installPlan.Items.Count,
            });
            if (!Confirm(
                    "确认添加软件包",
                    BuildInstallConfirmation(
                        targetProfile,
                        resource,
                        installPlan)))
            {
                ResetInstallProgress("安装进度 · 已取消，配置未修改");
                Report("已取消添加，配置未修改。", false);
                return;
            }

            var confirmedDecision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            var confirmedResource = ResolveCurrentResource(token);
            if (!SelectedProfileIsActive() ||
                !string.Equals(
                    selectedProfileName,
                    targetProfile,
                    StringComparison.OrdinalIgnoreCase) ||
                confirmedResource == null ||
                confirmedDecision.Code !=
                    ConfigurationWorkbenchDecisionCodes.LocalReady)
            {
                Report(
                    "确认期间配置或仓库状态已变化，未执行添加；请刷新后重试。",
                    false);
                return;
            }
            resource = confirmedResource;

            SetBusy(true, "正在绑定本地精确版本……");
            try
            {
                mutationCallCount++;
                var installProgress =
                    new Progress<PackageInstallProgress>(ShowInstallProgress);
                var result = await Task.Run(() =>
                    service.BindRepositoryPackageToProfile(
                        resource.Identifier,
                        resource.Version,
                        targetProfile,
                        resource.ChecksumSha256,
                        false,
                        installProgress));
                if (!CanUpdateUi())
                {
                    return;
                }
                if (!result.Success)
                {
                    ShowInstallFailure(result.Message);
                }
                Report(result.Message, result.Success);
                RequestRepositoryRefresh();
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    ShowInstallFailure("安装失败：" + ex.Message);
                    Report("添加软件包失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
        }

        private async Task BindOnlineByTokenAsync(
            ConfigurationResourceDragToken token,
            ResourceCatalogItem resource)
        {
            if (resource == null ||
                resource.Source != ResourceCatalogSource.Online ||
                !IsKop(resource.ResourceType))
            {
                Report(
                    "该在线资源类型只支持下载，不能安装到配置。",
                    false);
                return;
            }
            if (!SelectedProfileIsActive())
            {
                PromptActivateSelectedProfile("在线安装软件包");
                return;
            }

            var localExact = localResources.FirstOrDefault(candidate =>
                candidate != null &&
                candidate.CanBindToConfiguration &&
                string.Equals(
                    candidate.ResourceFamilyId,
                    resource.ResourceFamilyId,
                    StringComparison.Ordinal) &&
                string.Equals(
                    candidate.Version,
                    resource.Version,
                    StringComparison.OrdinalIgnoreCase));
            if (localExact != null)
            {
                await BindByTokenAsync(
                    ConfigurationResourceDragToken.FromSnapshot(
                        interactionSnapshot,
                        localExact));
                return;
            }

            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            if (decision.Code ==
                ConfigurationWorkbenchDecisionCodes.ReplaceRequired)
            {
                Report(
                    "当前配置已包含同名的其他版本；请先拖到垃圾桶移除旧版本。",
                    false);
                return;
            }
            if (!decision.Allowed || decision.Code !=
                ConfigurationWorkbenchDecisionCodes.OnlineReady)
            {
                Report(AddDecisionText(decision), false);
                return;
            }
            if (previewMode)
            {
                previewOnlineDirectInstallCount++;
                Report(
                    "预览确认：在线 KOP 可直接拖入，正式流程会自动完成下载、" +
                    "校验、入库、前置检查和安装；本次零网络、零写入。",
                    true);
                return;
            }
            if (!onlineLoggedIn)
            {
                Report("请先登录 Cockpit，再直接拖入在线 KOP。", false);
                return;
            }

            var item = FindOnlineItem(resource);
            if (item == null)
            {
                Report("在线资源已变化，请刷新在线目录后重试。", false);
                return;
            }

            var targetProfile = selectedProfileName;
            var refreshRepository = false;
            onlineDownloadCancellation = new CancellationTokenSource();
            SetBusy(true, "正在准备在线 KOP 精确版本……");
            ResetInstallProgress(null);
            ShowInstallProgress(new PackageInstallProgress
            {
                Stage = PackageInstallProgressStage.ResolvingDependencies,
                Percent = 5,
                Message = "正在确认在线精确版本……",
            });
            try
            {
                var selection = await ResolveOnlineDownloadSelectionAsync(
                    item,
                    resource.Version);
                ShowInstallProgress(new PackageInstallProgress
                {
                    Stage = PackageInstallProgressStage.ResolvingDependencies,
                    Percent = 10,
                    Message = "正在下载并校验在线 KOP……",
                });
                networkCallCount++;
                var cancellation = onlineDownloadCancellation;
                var downloadResult = await Task.Run(() =>
                    service.DownloadCockpitPackages(
                        new[] { selection },
                        delegate(
                            CockpitDownloadItemResult current,
                            int completed,
                            int total)
                        {
                            ShowInstallProgress(new PackageInstallProgress
                            {
                                Stage = PackageInstallProgressStage
                                    .ResolvingDependencies,
                                Percent = total <= 0
                                    ? 30
                                    : 10 + (20 * completed / total),
                                CompletedItems = completed,
                                TotalItems = total,
                                Message = "在线下载与校验 " + completed +
                                    "/" + Math.Max(1, total),
                            });
                        },
                        cancellation.Token));
                if (!CanUpdateUi())
                {
                    return;
                }
                var downloaded = downloadResult.Items.FirstOrDefault(result =>
                    result != null &&
                    result.Success &&
                    string.Equals(
                        result.Identifier,
                        selection.Identifier,
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        result.Version,
                        selection.Version,
                        StringComparison.OrdinalIgnoreCase));
                if (!IsVerifiedKopDownload(downloaded))
                {
                    var message = downloaded == null ||
                        string.IsNullOrWhiteSpace(downloaded.Message)
                            ? "在线下载或 KOP 校验失败。"
                            : downloaded.Message;
                    ShowInstallFailure(message);
                    Report(message, false);
                    return;
                }
                lastDownloadedItem = downloaded;
                refreshRepository = true;
                RebuildResourceSnapshot();

                var profile = SelectedProfile();
                var sameName = profile == null
                    ? null
                    : profile.Packages.FirstOrDefault(package =>
                        string.Equals(
                            package.Name,
                            downloaded.EmbeddedName,
                            StringComparison.OrdinalIgnoreCase));
                if (sameName != null && !string.Equals(
                        sameName.Version,
                        downloaded.Version,
                        StringComparison.OrdinalIgnoreCase))
                {
                    var conflict = "当前配置已包含 " + sameName.Name + " " +
                        sameName.Version + "；请先移除旧版本。下载文件已保留。";
                    ShowInstallFailure(conflict);
                    Report(conflict, false);
                    return;
                }
                if (sameName != null)
                {
                    Report("该精确版本已经在当前配置中。", true);
                    return;
                }

                ShowInstallProgress(new PackageInstallProgress
                {
                    Stage = PackageInstallProgressStage.ResolvingDependencies,
                    Percent = 35,
                    Message = "下载校验完成，正在加入本地仓库……",
                });
                mutationCallCount++;
                var importResult = await Task.Run(() =>
                    service.ImportKopToRepository(
                        downloaded.TargetFilePath,
                        downloaded.EmbeddedName,
                        downloaded.Version,
                        downloaded.Sha256,
                        false));
                if (!CanUpdateUi())
                {
                    return;
                }
                if (!importResult.Success)
                {
                    ShowInstallFailure(importResult.Message);
                    Report(importResult.Message, false);
                    return;
                }
                ShowInstallProgress(new PackageInstallProgress
                {
                    Stage = PackageInstallProgressStage.ResolvingDependencies,
                    Percent = 45,
                    Message = "已加入本地仓库，正在检查前置软件包……",
                });
                var installPlan = await Task.Run(() =>
                    service.PlanRepositoryPackageInstall(
                        downloaded.EmbeddedName,
                        downloaded.Version,
                        targetProfile,
                        downloaded.Sha256));
                if (!CanUpdateUi())
                {
                    return;
                }
                if (installPlan == null || !installPlan.Success)
                {
                    var planError = installPlan == null
                        ? "未生成安装计划。"
                        : installPlan.Error;
                    var message = "KOP 已下载并加入本地仓库，但前置检查未通过：" +
                        planError;
                    ShowInstallFailure(message);
                    Report(message, false);
                    return;
                }
                if (!string.Equals(
                        selectedProfileName,
                        targetProfile,
                        StringComparison.OrdinalIgnoreCase) ||
                    !SelectedProfileIsActive())
                {
                    ShowInstallFailure(
                        "当前配置已变化；KOP 已留在本地仓库，未执行安装。");
                    return;
                }
                if (!Confirm(
                        "确认在线安装",
                        "在线 KOP 已完成下载、校验并加入本地仓库。\r\n\r\n" +
                        BuildInstallConfirmation(
                            targetProfile,
                            resource,
                            installPlan)))
                {
                    ResetInstallProgress(
                        "安装进度 · 已下载并入库，当前配置未修改");
                    Report(
                        "已取消配置安装；下载文件和本地仓库资源已保留。",
                        false);
                    return;
                }

                mutationCallCount++;
                var installProgress =
                    new Progress<PackageInstallProgress>(ShowInstallProgress);
                var installResult = await Task.Run(() =>
                    service.BindRepositoryPackageToProfile(
                        downloaded.EmbeddedName,
                        downloaded.Version,
                        targetProfile,
                        downloaded.Sha256,
                        false,
                        installProgress));
                if (!CanUpdateUi())
                {
                    return;
                }
                if (!installResult.Success)
                {
                    ShowInstallFailure(installResult.Message);
                }
                Report(installResult.Message, installResult.Success);
            }
            catch (OperationCanceledException)
            {
                if (CanUpdateUi())
                {
                    ShowInstallFailure("在线安装已取消，当前配置未修改。");
                    Report("在线安装已取消。", false);
                }
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    ShowInstallFailure("在线安装失败：" + ex.Message);
                    Report("在线安装失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (onlineDownloadCancellation != null)
                {
                    onlineDownloadCancellation.Dispose();
                    onlineDownloadCancellation = null;
                }
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                    if (refreshRepository)
                    {
                        RequestRepositoryRefresh();
                    }
                }
            }
        }

        private CockpitCatalogItem FindOnlineItem(ResourceCatalogItem resource)
        {
            if (resource == null)
            {
                return null;
            }
            return onlineItems.FirstOrDefault(item =>
                item != null &&
                string.Equals(
                    NormalizeCatalogType(item.Type),
                    NormalizeCatalogType(resource.ResourceType),
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    Clean(item.Identifier),
                    resource.Identifier,
                    StringComparison.OrdinalIgnoreCase) &&
                (item.Versions ?? new string[0])
                    .Concat(new[] { item.Version })
                    .Any(version => string.Equals(
                        Clean(version),
                        resource.Version,
                        StringComparison.OrdinalIgnoreCase)));
        }

        private async Task<CockpitDownloadSelection>
            ResolveOnlineDownloadSelectionAsync(
                CockpitCatalogItem item,
                string version)
        {
            if (item == null || string.IsNullOrWhiteSpace(version))
            {
                throw new InvalidOperationException(
                    "在线资源或精确版本无效。");
            }
            var exactFileName = OnlineFileName(item, version);
            if (string.IsNullOrWhiteSpace(exactFileName))
            {
                networkCallCount++;
                var details = await Task.Run(() =>
                    service.ReadCockpitPackageDetails(item, version));
                MergeOnlineDetails(item, details);
                exactFileName = OnlineFileName(details, version);
            }
            if (string.IsNullOrWhiteSpace(exactFileName))
            {
                throw new InvalidOperationException(
                    "官方详情未返回该精确版本的文件名。");
            }
            return new CockpitDownloadSelection
            {
                Identifier = item.Identifier,
                DisplayName = item.DisplayName,
                Version = version,
                Type = item.Type,
                FileName = exactFileName,
                Tags = item.Tags == null
                    ? new string[0]
                    : item.Tags.ToArray(),
            };
        }

        private void MergeOnlineDetails(
            CockpitCatalogItem target,
            CockpitCatalogItem source)
        {
            if (target == null || source == null)
            {
                return;
            }
            if (!string.IsNullOrWhiteSpace(source.Description))
            {
                target.Description = source.Description;
            }
            if (!string.IsNullOrWhiteSpace(source.Author))
            {
                target.Author = source.Author;
            }
            if (!string.IsNullOrWhiteSpace(source.FileName))
            {
                target.FileName = source.FileName;
            }
            foreach (var pair in source.FileNamesByVersion)
            {
                target.FileNamesByVersion[pair.Key] = pair.Value;
            }
            UpdateOnlineDetails();
        }

        private static bool IsVerifiedKopDownload(
            CockpitDownloadItemResult item)
        {
            return item != null &&
                item.Success &&
                item.FileExists &&
                item.HashVerified &&
                item.EmbeddedVersionVerified &&
                IsKop(item.Type) &&
                string.Equals(
                    Path.GetExtension(item.TargetFilePath),
                    ".kop",
                    StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.EmbeddedName) &&
                !string.IsNullOrWhiteSpace(item.Version) &&
                IsSha256(item.Sha256) &&
                File.Exists(item.TargetFilePath);
        }

        private async Task RemoveSelectedPackageAsync()
        {
            var resource = SelectedGridResource(packageGrid);
            if (resource == null)
            {
                Report("请先选择配置中的一个软件包。", false);
                return;
            }
            await RemoveByTokenAsync(
                ConfigurationResourceDragToken.FromSnapshot(
                    interactionSnapshot,
                    resource));
        }

        private async Task RemoveByTokenAsync(
            ConfigurationResourceDragToken token)
        {
            if (!SelectedProfileIsActive())
            {
                PromptActivateSelectedProfile("移除软件包");
                return;
            }
            var targetProfile = selectedProfileName;
            var decision = ConfigurationWorkbenchPolicy.EvaluateRemove(
                interactionSnapshot,
                token);
            var resource = ResolveCurrentResource(token);
            if (!decision.Allowed || resource == null)
            {
                Report(RemoveDecisionText(decision), false);
                return;
            }
            if (previewMode)
            {
                Report(
                    "预览确认：拖出后必须再次确认；未执行移除或写入。",
                    true);
                return;
            }
            if (!Confirm(
                    "确认移除软件包",
                    "当前配置：" + targetProfile + "\r\n" +
                    "软件包：" + resource.DisplayName + " " +
                    resource.Version + "\r\n\r\n" +
                    "只解除配置绑定；本地仓库文件会保留。继续吗？"))
            {
                Report("已取消移除，配置未修改。", false);
                return;
            }

            var confirmedDecision =
                ConfigurationWorkbenchPolicy.EvaluateRemove(
                    interactionSnapshot,
                    token);
            var confirmedResource = ResolveCurrentResource(token);
            if (!SelectedProfileIsActive() ||
                !string.Equals(
                    selectedProfileName,
                    targetProfile,
                    StringComparison.OrdinalIgnoreCase) ||
                confirmedResource == null ||
                confirmedDecision.Code !=
                    ConfigurationWorkbenchDecisionCodes.RemoveConfirmation)
            {
                Report(
                    "确认期间配置或仓库状态已变化，未执行移除；请刷新后重试。",
                    false);
                return;
            }
            resource = confirmedResource;

            SetBusy(true, "正在备份并移除配置绑定……");
            try
            {
                mutationCallCount++;
                var package = new OptionPackageInfo
                {
                    Name = resource.Identifier,
                    Version = resource.Version,
                };
                var result = await Task.Run(() =>
                    service.RemovePackageFromActiveProfile(
                        targetProfile,
                        package,
                        false));
                if (!CanUpdateUi())
                {
                    return;
                }
                Report(result.Message, result.Success);
                RequestRepositoryRefresh();
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    Report("移除软件包失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
        }

        private async Task LoginOnlineAsync()
        {
            if (previewMode)
            {
                Report("预览模式不会启动 Cockpit 或浏览器登录。", true);
                return;
            }
            if (operationRunning)
            {
                return;
            }

            SetBusy(true, "正在启动 Cockpit 登录……");
            var shouldRefresh = false;
            try
            {
                networkCallCount++;
                var result = await Task.Run(() => service.OpenCockpitLogin());
                if (!CanUpdateUi())
                {
                    return;
                }
                Report(result.Message, result.Success);
                shouldRefresh = result.Success;
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    Report("Cockpit 登录启动失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
            if (shouldRefresh && CanUpdateUi())
            {
                await RefreshOnlineCatalogAsync();
            }
        }

        private async Task RefreshOnlineCatalogAsync()
        {
            if (previewMode)
            {
                Report("预览模式使用脱敏目录，不会发起在线请求。", true);
                return;
            }
            if (operationRunning)
            {
                return;
            }

            SetBusy(true, "正在读取 Cockpit 在线目录……");
            try
            {
                networkCallCount++;
                var snapshot = await Task.Run(() =>
                    service.ReadCockpitCatalog());
                if (!CanUpdateUi())
                {
                    return;
                }
                onlineLoggedIn = snapshot.LoggedIn;
                onlineItems = (snapshot.Items ??
                    new List<CockpitCatalogItem>())
                    .Where(item => item != null)
                    .Select(CloneOnlineItem)
                    .ToList();
                onlineExactVersions.Clear();
                lastDownloadedItem = null;
                refreshRevision++;
                RefreshOnlineTypeFilter();
                PopulateOnlineGrid();
                RebuildResourceSnapshot();
                onlineState.Text = snapshot.Message;
                Report(snapshot.Message, snapshot.CatalogAvailable);
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    onlineState.Text =
                        "在线目录读取失败：" + ex.Message;
                    Report(onlineState.Text, false);
                }
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
        }

        private int QueueSelectedOnlineDownloads()
        {
            var selectedItems = SelectedOnlineItems();
            if (selectedItems.Count == 0)
            {
                Report("请选择一个或多个在线资源。", false);
                return 0;
            }
            if (enqueueOnlineDownloads == null)
            {
                Report("下载队列暂不可用。", false);
                return 0;
            }

            var selections = selectedItems
                .Select(item =>
                {
                    var exactVersion = SelectedOnlineVersion(item);
                    return new CockpitDownloadSelection
                    {
                        Identifier = item.Identifier,
                        DisplayName = item.DisplayName,
                        Version = exactVersion,
                        Type = item.Type,
                        FileName = OnlineFileName(item, exactVersion),
                        Tags = item.Tags == null
                            ? new string[0]
                            : item.Tags.ToArray(),
                    };
                })
                .Where(selection =>
                    !string.IsNullOrWhiteSpace(selection.Identifier) &&
                    !string.IsNullOrWhiteSpace(selection.Version))
                .ToList();
            try
            {
                var added = enqueueOnlineDownloads(selections);
                Report(
                    added > 0
                        ? "已加入下载队列：" + added + " 项。"
                        : "所选精确版本已在下载队列中。",
                    true);
                return added;
            }
            catch (Exception ex)
            {
                Report("加入下载队列失败：" + ex.Message, false);
                return 0;
            }
        }

        private async Task DownloadSelectedOnlineAsync()
        {
            var selectedItems = SelectedOnlineItems();
            if (selectedItems.Count == 0)
            {
                Report("请选择一个或多个在线资源。", false);
                return;
            }
            if (previewMode)
            {
                var simulated = selectedItems.Select(item =>
                {
                    var version = SelectedOnlineVersion(item);
                    return new CockpitDownloadItemResult
                    {
                        Identifier = item.Identifier,
                        DisplayName = item.DisplayName,
                        Version = version,
                        Type = item.Type,
                        TargetFilePath = "preview://downloads/" +
                            OnlineFileName(item, version),
                        EmbeddedName = item.DisplayName,
                        Success = true,
                        FileExists = true,
                        HashVerified = true,
                        EmbeddedVersionVerified = true,
                    };
                }).ToList();
                lastDownloadedItem = simulated.LastOrDefault(item =>
                    IsKop(item.Type)) ?? simulated.LastOrDefault();
                RebuildResourceSnapshot();
                Report(
                    "预览批量下载已模拟完成：" + simulated.Count +
                    " 项；未连接网络，也未创建文件。",
                    true);
                UpdateControlState();
                return;
            }
            if (!onlineLoggedIn)
            {
                Report("请先登录 Cockpit 并刷新在线目录。", false);
                return;
            }
            if (operationRunning)
            {
                return;
            }

            var refreshLocal = false;
            onlineDownloadCancellation = new CancellationTokenSource();
            SetBusy(
                true,
                selectedItems.Count == 1
                    ? "正在由 Cockpit 下载并校验精确版本……"
                    : "正在批量下载并逐项校验 " + selectedItems.Count +
                      " 个精确版本……");
            ResetInstallProgress(null);
            ShowInstallProgress(new PackageInstallProgress
            {
                Stage = PackageInstallProgressStage.ResolvingDependencies,
                Percent = 5,
                Message = "正在确认所选资源的精确版本……",
            });
            try
            {
                var selections = new List<CockpitDownloadSelection>();
                foreach (var item in selectedItems)
                {
                    selections.Add(await ResolveOnlineDownloadSelectionAsync(
                        item,
                        SelectedOnlineVersion(item)));
                }
                networkCallCount++;
                var cancellation = onlineDownloadCancellation;
                var result = await Task.Run(() =>
                    service.DownloadCockpitPackages(
                        selections,
                        delegate(
                            CockpitDownloadItemResult current,
                            int completed,
                            int total)
                        {
                            ShowInstallProgress(new PackageInstallProgress
                            {
                                Stage = PackageInstallProgressStage
                                    .InstallingPackages,
                                Percent = total <= 0
                                    ? 95
                                    : 5 + (90 * completed / total),
                                CompletedItems = completed,
                                TotalItems = total,
                                Message = "下载并校验 " + completed + "/" +
                                    Math.Max(1, total),
                            });
                        },
                        cancellation.Token));
                if (!CanUpdateUi())
                {
                    return;
                }
                var successful = result.Items.Where(itemResult =>
                        itemResult != null && itemResult.Success)
                    .ToList();
                lastDownloadedItem = successful.LastOrDefault(itemResult =>
                    IsKop(itemResult.Type)) ?? successful.LastOrDefault();
                RebuildResourceSnapshot();
                refreshLocal = successful.Count > 0;
                if (result.Success)
                {
                    ShowInstallProgress(new PackageInstallProgress
                    {
                        Stage = PackageInstallProgressStage.Completed,
                        Percent = 100,
                        Message = "下载完成并已逐项校验",
                        CompletedItems = successful.Count,
                        TotalItems = selections.Count,
                    });
                }
                var message = result.Success
                    ? "已下载并校验 " + successful.Count + " 项；" +
                      "本地仓库将自动刷新。"
                    : result.Cancelled
                        ? "批量下载已取消：成功 " + successful.Count +
                          " 项，失败 " + result.Failed + " 项。"
                        : "批量下载完成：成功 " + successful.Count +
                          " 项，失败 " + result.Failed + " 项。";
                Report(message, result.Success);
            }
            catch (OperationCanceledException)
            {
                if (CanUpdateUi())
                {
                    Report("下载已取消；未加入本地仓库。", false);
                }
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    Report("在线下载失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (onlineDownloadCancellation != null)
                {
                    onlineDownloadCancellation.Dispose();
                    onlineDownloadCancellation = null;
                }
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                    if (refreshLocal)
                    {
                        RequestRepositoryRefresh();
                    }
                }
            }
        }

        private async Task ImportLastDownloadAsync()
        {
            if (lastDownloadedItem == null ||
                !lastDownloadedItem.Success ||
                string.IsNullOrWhiteSpace(lastDownloadedItem.TargetFilePath))
            {
                Report("请先下载并校验一个精确的 KOP 版本。", false);
                return;
            }
            if (!IsKop(lastDownloadedItem.Type) ||
                !string.Equals(
                    Path.GetExtension(lastDownloadedItem.TargetFilePath),
                    ".kop",
                    StringComparison.OrdinalIgnoreCase))
            {
                Report(
                    "当前下载不是 KOP，不能通过此入口加入软件包仓库。",
                    false);
                return;
            }
            if (previewMode)
            {
                Report(
                    "预览确认：下载与入库保持分离；未调用入库服务。",
                    true);
                return;
            }
            if (!lastDownloadedItem.FileExists ||
                !lastDownloadedItem.HashVerified ||
                !lastDownloadedItem.EmbeddedVersionVerified ||
                string.IsNullOrWhiteSpace(lastDownloadedItem.EmbeddedName) ||
                string.IsNullOrWhiteSpace(lastDownloadedItem.Version) ||
                !IsSha256(lastDownloadedItem.Sha256))
            {
                Report(
                    "下载记录缺少完整的名称、版本或 SHA-256 校验，不能入库。",
                    false);
                return;
            }
            if (!File.Exists(lastDownloadedItem.TargetFilePath))
            {
                Report("下载文件已不存在，请重新下载。", false);
                return;
            }
            if (!Confirm(
                    "确认加入本地仓库",
                    "文件：" + Path.GetFileName(
                        lastDownloadedItem.TargetFilePath) + "\r\n" +
                    "精确版本：" + lastDownloadedItem.Version +
                    "\r\n\r\n" +
                    "只导入中央仓库，不会自动绑定任何配置。继续吗？"))
            {
                Report("已取消入库；下载文件保持不变。", false);
                return;
            }

            var path = lastDownloadedItem.TargetFilePath;
            var expectedName = lastDownloadedItem.EmbeddedName;
            var expectedVersion = lastDownloadedItem.Version;
            var expectedSha256 = lastDownloadedItem.Sha256;
            SetBusy(true, "正在将已校验 KOP 加入本地仓库……");
            try
            {
                mutationCallCount++;
                var result = await Task.Run(() =>
                    service.ImportKopToRepository(
                        path,
                        expectedName,
                        expectedVersion,
                        expectedSha256,
                        false));
                if (!CanUpdateUi())
                {
                    return;
                }
                Report(result.Message, result.Success);
                RequestRepositoryRefresh();
            }
            catch (Exception ex)
            {
                if (CanUpdateUi())
                {
                    Report("加入本地仓库失败：" + ex.Message, false);
                }
            }
            finally
            {
                if (CanUpdateUi())
                {
                    SetBusy(false, null);
                }
            }
        }

        private void SwitchSelectedProfile()
        {
            if (string.IsNullOrEmpty(selectedProfileName) ||
                string.Equals(
                    selectedProfileName,
                    activeProfileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (previewMode)
            {
                Report("预览模式不会切换真实配置。", true);
                return;
            }
            PromptActivateSelectedProfile("编辑配置内容");
        }

        private void PromptActivateSelectedProfile(string intendedAction)
        {
            var profile = SelectedProfile();
            if (profile == null)
            {
                Report("请先选择一个配置。", false);
                return;
            }
            if (SelectedProfileIsActive())
            {
                return;
            }
            if (previewMode)
            {
                Report("预览模式不会切换真实配置。", true);
                return;
            }
            if (operationRunning || blockingProcessCount > 0)
            {
                Report(
                    "iiQWorks.Sim 或 VC 相关进程仍在运行，暂时不能切换当前配置。",
                    false);
                return;
            }
            if (switchProfile == null)
            {
                Report("当前无法切换配置，请刷新状态后重试。", false);
                return;
            }

            var action = Clean(intendedAction);
            var message =
                "“" + profile.Name + "”目前不是当前配置，因此只能查看。\r\n\r\n" +
                "Cockpit 只允许修改当前配置。先将它设为当前配置，" +
                (string.IsNullOrEmpty(action)
                    ? "再继续编辑。"
                    : "再继续“" + action + "”。") +
                "\r\n本次切换不会自动添加或删除软件包。";
            if (!ToolboxMessageDialog.Confirm(
                    this,
                    "需要切换当前配置",
                    message,
                    "设为当前",
                    "暂不切换"))
            {
                Report("已取消配置切换，配置内容未修改。", false);
                return;
            }

            var requestedProfile = profile.Name;
            var result = switchProfile(requestedProfile);
            if (result != null && result.Success)
            {
                Report(
                    "配置切换已写入，正在刷新“" + requestedProfile +
                    "”的当前状态；刷新完成后再继续" +
                    (string.IsNullOrEmpty(action) ? "编辑。" : action + "。"),
                    true);
                return;
            }
            Report(
                result == null
                    ? "配置切换没有返回结果，请刷新状态后重试。"
                    : result.Message,
                false);
        }

        private void InvokeCreateProfileAction()
        {
            if (previewMode)
            {
                Report("预览模式不会创建、复制、重命名或删除配置。", true);
                return;
            }
            if (operationRunning || createProfile == null)
            {
                return;
            }
            createProfile();
        }

        private void InvokeProfileAction(Action<string> action)
        {
            if (previewMode)
            {
                Report("预览模式不会创建、复制、重命名或删除配置。", true);
                return;
            }
            var targetProfile = SelectedProfile();
            if (operationRunning || action == null || targetProfile == null)
            {
                return;
            }
            action(targetProfile.Name);
        }

        private void DeleteSelectedProfile()
        {
            if (SelectedProfileIsActive())
            {
                Report(
                    "当前配置不能删除；请先将其他配置设为当前。",
                    false);
                return;
            }
            InvokeProfileAction(deleteProfile);
        }

        private void RequestLocalRepositoryRefresh()
        {
            if (previewMode)
            {
                Report("预览模式不会扫描真实本地仓库。", true);
                return;
            }
            localState.Text = "正在请求刷新本地仓库……";
            RequestRepositoryRefresh();
        }

        private void OpenSelectedLocalLocation()
        {
            if (previewMode)
            {
                Report("预览确认：文件夹入口已连接，未打开真实目录。", true);
                return;
            }

            var resource = SelectedGridResource(localGrid);
            string location = null;
            if (resource != null)
            {
                localResourceLocations.TryGetValue(
                    resource.ResourceId,
                    out location);
            }
            if (string.IsNullOrWhiteSpace(location))
            {
                location = service.PreferredLocalResourceFolder();
            }

            try
            {
                var fullPath = Path.GetFullPath(location ?? string.Empty);
                if (File.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = "/select,\"" + fullPath + "\"",
                        UseShellExecute = true,
                    });
                    return;
                }
                if (Directory.Exists(fullPath))
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = fullPath,
                        UseShellExecute = true,
                    });
                    return;
                }
                Report("本地资源目录不存在，请先刷新本地资源。", false);
            }
            catch (Exception ex)
            {
                Report("无法打开本地资源目录：" + ex.Message, false);
            }
        }

        private void RequestRepositoryRefresh()
        {
            if (requestRepositoryRefresh != null)
            {
                requestRepositoryRefresh();
            }
        }

        private void PopulateProfiles(string preferred)
        {
            var requested = Clean(preferred);
            if (!profiles.Any(item => string.Equals(
                    item.Name,
                    requested,
                    StringComparison.OrdinalIgnoreCase)))
            {
                requested = profiles.Any(item => string.Equals(
                        item.Name,
                        activeProfileName,
                        StringComparison.OrdinalIgnoreCase))
                    ? activeProfileName
                    : profiles.Select(item => item.Name).FirstOrDefault();
            }

            suppressProfileEvents = true;
            profileBox.Items.Clear();
            foreach (var profile in profiles)
            {
                profileBox.Items.Add(profile.Name);
            }
            if (!string.IsNullOrEmpty(requested))
            {
                for (var index = 0; index < profileBox.Items.Count; index++)
                {
                    if (string.Equals(
                            Convert.ToString(profileBox.Items[index]),
                            requested,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        profileBox.SelectedIndex = index;
                        break;
                    }
                }
            }
            suppressProfileEvents = false;
            selectedProfileName = Clean(Convert.ToString(
                profileBox.SelectedItem));
        }

        private void PopulatePackageGrid()
        {
            var selectedId = SelectedResourceId(packageGrid);
            packageGrid.Rows.Clear();
            var profile = SelectedProfile();
            if (profile == null)
            {
                return;
            }
            foreach (var package in profile.Packages)
            {
                var resourceId = ResourceCatalogItem.BuildResourceId(
                    "kop",
                    package.Name,
                    package.Version);
                var resource = interactionSnapshot.Resources.FirstOrDefault(item =>
                    string.Equals(
                        item.ResourceId,
                        resourceId,
                        StringComparison.Ordinal));
                var index = packageGrid.Rows.Add(
                    package.Name,
                    package.Version,
                    string.Equals(
                        profile.Name,
                        activeProfileName,
                        StringComparison.OrdinalIgnoreCase)
                        ? "当前"
                        : "已绑定");
                packageGrid.Rows[index].Tag = resource;
                RestoreSelection(packageGrid, index, resource, selectedId);
            }
        }

        private void PopulateLocalGrid()
        {
            var selectedResource = SelectedGridResource(localGrid);
            var selectedFamilyId = selectedResource == null
                ? null
                : selectedResource.ResourceFamilyId;
            var filter = Clean(localSearchBox.Text);
            var selectedType = NormalizeCatalogType(SelectedLocalType());
            suppressLocalEvents = true;
            localGrid.Rows.Clear();
            foreach (var family in localResources
                .GroupBy(item => item.ResourceFamilyId, StringComparer.Ordinal)
                .Where(group =>
                    (string.IsNullOrEmpty(selectedType) ||
                     group.Any(item => string.Equals(
                         NormalizeCatalogType(item.ResourceType),
                         selectedType,
                         StringComparison.OrdinalIgnoreCase))) &&
                    (string.IsNullOrEmpty(filter) ||
                     group.Any(item =>
                         ContainsIgnoreCase(item.DisplayName, filter) ||
                         ContainsIgnoreCase(item.Identifier, filter) ||
                         ContainsIgnoreCase(item.Version, filter) ||
                         ContainsIgnoreCase(item.ResourceType, filter))))
                .OrderBy(group => group.First().DisplayName,
                    StringComparer.OrdinalIgnoreCase))
            {
                var resource = SelectedLocalFamilyVersion(family);
                var index = localGrid.Rows.Add(
                    resource.DisplayName,
                    resource.Version,
                    FormatLocalType(resource.ResourceType),
                    LocalResourceState(resource));
                localGrid.Rows[index].Tag = resource;
                if (resource.IsBoundToActiveConfiguration)
                {
                    localGrid.Rows[index].DefaultCellStyle.BackColor =
                        Color.FromArgb(28, 78, 61);
                }
                if (string.Equals(
                        resource.ResourceFamilyId,
                        selectedFamilyId,
                        StringComparison.Ordinal))
                {
                    localGrid.Rows[index].Selected = true;
                }
            }
            if (localGrid.SelectedRows.Count == 0 &&
                localGrid.Rows.Count > 0)
            {
                localGrid.Rows[0].Selected = true;
            }
            suppressLocalEvents = false;
            PopulateLocalVersions();
            UpdateControlState();
        }

        private void RefreshLocalTypeFilter()
        {
            var selectedType = SelectedLocalType();
            var canonicalTypes = new[]
            {
                "application",
                "bundle",
                "devicedescription",
                "kop",
                "kip",
                "os",
                "script",
                "swu",
                "vcmx",
            };
            var availableTypes = canonicalTypes
                .Concat(localResources.Select(item => item.ResourceType))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .GroupBy(
                    NormalizeCatalogType,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(OnlineTypeSortOrder)
                .ThenBy(
                    FormatOnlineType,
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            suppressLocalEvents = true;
            try
            {
                localTypeFilterBox.Items.Clear();
                localTypeFilterBox.Items.Add(new CatalogTypeOption
                {
                    Value = string.Empty,
                    Label = "全部类型 / All",
                });
                foreach (var type in availableTypes)
                {
                    localTypeFilterBox.Items.Add(new CatalogTypeOption
                    {
                        Value = type,
                        Label = FormatTypeFilterLabel(type),
                    });
                }
                var selectedIndex = 0;
                for (var index = 1;
                    index < localTypeFilterBox.Items.Count;
                    index++)
                {
                    var option = localTypeFilterBox.Items[index]
                        as CatalogTypeOption;
                    if (option != null && string.Equals(
                            NormalizeCatalogType(option.Value),
                            NormalizeCatalogType(selectedType),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                        break;
                    }
                }
                localTypeFilterBox.SelectedIndex = selectedIndex;
            }
            finally
            {
                suppressLocalEvents = false;
            }
        }

        private string SelectedLocalType()
        {
            var option = localTypeFilterBox.SelectedItem as CatalogTypeOption;
            return option == null ? string.Empty : option.Value;
        }

        private static bool TypeFilterIsBilingual(ComboBox filter)
        {
            if (filter == null || filter.Items.Count == 0)
            {
                return false;
            }
            var options = filter.Items.Cast<object>()
                .Select(item => item as CatalogTypeOption)
                .Where(item => item != null)
                .ToArray();
            return options.Length == filter.Items.Count &&
                options.Any(item => string.IsNullOrEmpty(item.Value) &&
                    string.Equals(
                        item.Label,
                        "全部类型 / All",
                        StringComparison.Ordinal)) &&
                options.All(item =>
                    !string.IsNullOrWhiteSpace(item.Label) &&
                    item.Label.Contains(" / "));
        }

        private void PopulateLocalVersions()
        {
            var resource = SelectedGridResource(localGrid);
            suppressLocalEvents = true;
            localVersionBox.Items.Clear();
            if (resource != null)
            {
                var versions = localResources
                    .Where(item => string.Equals(
                        item.ResourceFamilyId,
                        resource.ResourceFamilyId,
                        StringComparison.Ordinal))
                    .Select(item => item.Version)
                    .Where(value => !string.IsNullOrEmpty(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(ParsedVersion)
                    .ThenByDescending(value => value,
                        StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var candidate in versions)
                {
                    localVersionBox.Items.Add(candidate);
                }
                string preferred;
                if (!localExactVersions.TryGetValue(
                        resource.ResourceFamilyId,
                        out preferred))
                {
                    preferred = versions.FirstOrDefault();
                }
                var selected = versions.FindIndex(value => string.Equals(
                    value,
                    preferred,
                    StringComparison.OrdinalIgnoreCase));
                localVersionBox.SelectedIndex = selected >= 0
                    ? selected
                    : versions.Count > 0 ? 0 : -1;
                StoreSelectedLocalVersion();
            }
            suppressLocalEvents = false;
            ApplySelectedLocalVersionToRow();
        }

        private void StoreSelectedLocalVersion()
        {
            var resource = SelectedGridResource(localGrid);
            var version = Clean(Convert.ToString(
                localVersionBox.SelectedItem));
            if (resource != null && !string.IsNullOrEmpty(version))
            {
                localExactVersions[resource.ResourceFamilyId] = version;
            }
        }

        private void ApplySelectedLocalVersionToRow()
        {
            if (localGrid.SelectedRows.Count == 0)
            {
                UpdateLocalDetails();
                return;
            }
            var row = localGrid.SelectedRows[0];
            var current = row.Tag as ResourceCatalogItem;
            var version = Clean(Convert.ToString(
                localVersionBox.SelectedItem));
            if (current == null || string.IsNullOrEmpty(version))
            {
                UpdateLocalDetails();
                return;
            }
            var selected = localResources.FirstOrDefault(item =>
                string.Equals(
                    item.ResourceFamilyId,
                    current.ResourceFamilyId,
                    StringComparison.Ordinal) &&
                string.Equals(
                    item.Version,
                    version,
                    StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                UpdateLocalDetails();
                return;
            }
            row.Tag = selected;
            row.Cells["Version"].Value = selected.Version;
            row.Cells["Type"].Value =
                FormatLocalType(selected.ResourceType);
            row.Cells["State"].Value = LocalResourceState(selected);
            row.DefaultCellStyle.BackColor =
                selected.IsBoundToActiveConfiguration
                    ? Color.FromArgb(28, 78, 61)
                    : ToolboxTheme.Surface;
            UpdateLocalDetails();
        }

        private void UpdateLocalDetails()
        {
            var resource = SelectedGridResource(localGrid);
            SetResourceDescription(
                localDescription,
                resource == null ? null : resource.Description,
                resource == null ? null : resource.Author);
        }

        private ResourceCatalogItem SelectedLocalFamilyVersion(
            IEnumerable<ResourceCatalogItem> family)
        {
            var versions = (family ?? Enumerable.Empty<ResourceCatalogItem>())
                .OrderByDescending(item => ParsedVersion(item.Version))
                .ThenByDescending(item => item.Version,
                    StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (versions.Count == 0)
            {
                return null;
            }
            string selected;
            if (localExactVersions.TryGetValue(
                    versions[0].ResourceFamilyId,
                    out selected))
            {
                var exact = versions.FirstOrDefault(item => string.Equals(
                    item.Version,
                    selected,
                    StringComparison.OrdinalIgnoreCase));
                if (exact != null)
                {
                    return exact;
                }
            }
            return versions[0];
        }

        private static string LocalResourceState(ResourceCatalogItem resource)
        {
            if (resource == null || resource.HasError)
            {
                return "不可用";
            }
            if (resource.IsBoundToActiveConfiguration)
            {
                return "已在配置";
            }
            if (resource.CanBindToConfiguration)
            {
                return "可安装";
            }
            return string.Equals(
                    NormalizeCatalogType(resource.ResourceType),
                    "kop",
                    StringComparison.OrdinalIgnoreCase)
                ? "已下载"
                : "本地";
        }

        private static string FormatLocalType(string value)
        {
            switch (NormalizeCatalogType(value))
            {
                case "application": return "应用";
                case "bundle": return "资源包";
                case "devicedescription": return "设备描述";
                case "kop": return "KOP";
                case "kip": return "KIP";
                case "os": return "系统";
                case "script": return "脚本";
                case "swu": return "SWU";
                case "vcmx": return "VCMX";
                default:
                    return string.IsNullOrWhiteSpace(value)
                        ? "未知"
                        : value.Trim();
            }
        }

        private static string FormatTypeFilterLabel(string value)
        {
            switch (NormalizeCatalogType(value))
            {
                case "application": return "应用 / Application";
                case "bundle": return "资源包 / Bundle";
                case "devicedescription":
                    return "设备描述 / Device Description";
                case "kop": return "软件包 / KOP";
                case "kip": return "安装包 / KIP";
                case "os": return "系统 / OS";
                case "script": return "脚本 / Script";
                case "swu": return "软件更新 / SWU";
                case "vcmx": return "可视化组件 / VCMX";
                default:
                    return string.IsNullOrWhiteSpace(value)
                        ? "未知 / Unknown"
                        : value.Trim();
            }
        }

        private void RefreshOnlineTypeFilter()
        {
            var selectedType = SelectedOnlineType();
            var canonicalTypes = new[]
            {
                "application",
                "bundle",
                "devicedescription",
                "kop",
                "kip",
                "os",
                "script",
                "swu",
                "vcmx",
            };
            var availableTypes = canonicalTypes
                .Concat(onlineItems.Select(item => item.Type))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .GroupBy(
                    NormalizeCatalogType,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .OrderBy(OnlineTypeSortOrder)
                .ThenBy(
                    FormatOnlineType,
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            suppressOnlineEvents = true;
            try
            {
                onlineTypeFilterBox.Items.Clear();
                onlineTypeFilterBox.Items.Add(new CatalogTypeOption
                {
                    Value = string.Empty,
                    Label = "全部类型 / All",
                });
                foreach (var type in availableTypes)
                {
                    onlineTypeFilterBox.Items.Add(new CatalogTypeOption
                    {
                        Value = type,
                        Label = FormatTypeFilterLabel(type),
                    });
                }
                var selectedIndex = 0;
                for (var index = 1;
                    index < onlineTypeFilterBox.Items.Count;
                    index++)
                {
                    var option = onlineTypeFilterBox.Items[index]
                        as CatalogTypeOption;
                    if (option != null && string.Equals(
                            NormalizeCatalogType(option.Value),
                            NormalizeCatalogType(selectedType),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                        break;
                    }
                }
                onlineTypeFilterBox.SelectedIndex = selectedIndex;
            }
            finally
            {
                suppressOnlineEvents = false;
            }
        }

        private string SelectedOnlineType()
        {
            var option = onlineTypeFilterBox.SelectedItem as CatalogTypeOption;
            return option == null ? string.Empty : option.Value;
        }

        private static string NormalizeCatalogType(string value)
        {
            return (value ?? string.Empty)
                .Trim()
                .Replace("_", string.Empty)
                .Replace("-", string.Empty)
                .Replace(" ", string.Empty)
                .ToLowerInvariant();
        }

        private static int OnlineTypeSortOrder(string value)
        {
            switch (NormalizeCatalogType(value))
            {
                case "application": return 0;
                case "bundle": return 1;
                case "devicedescription": return 2;
                case "kop": return 3;
                case "kip": return 4;
                case "os": return 5;
                case "script": return 6;
                case "swu": return 7;
                case "vcmx": return 8;
                default: return 100;
            }
        }

        private static string FormatOnlineType(string value)
        {
            switch (NormalizeCatalogType(value))
            {
                case "application": return "Application";
                case "bundle": return "Bundle";
                case "devicedescription": return "Device Description";
                case "kop": return "KOP";
                case "kip": return "KIP";
                case "os": return "OS";
                case "script": return "Script";
                case "swu": return "SWU";
                case "vcmx": return "VCMX";
                default:
                    return string.IsNullOrWhiteSpace(value)
                        ? "未知"
                        : value.Trim();
            }
        }

        private void PopulateOnlineGrid()
        {
            var selectedIdentifier = SelectedOnlineItem() == null
                ? null
                : SelectedOnlineItem().Identifier;
            var filter = Clean(onlineSearchBox.Text);
            var selectedType = NormalizeCatalogType(SelectedOnlineType());
            suppressOnlineEvents = true;
            onlineGrid.Rows.Clear();
            foreach (var item in onlineItems
                .Where(candidate =>
                    (string.IsNullOrEmpty(selectedType) ||
                     string.Equals(
                         NormalizeCatalogType(candidate.Type),
                         selectedType,
                         StringComparison.OrdinalIgnoreCase)) &&
                    (string.IsNullOrEmpty(filter) ||
                     ContainsIgnoreCase(candidate.DisplayName, filter) ||
                     ContainsIgnoreCase(candidate.Identifier, filter) ||
                     ContainsIgnoreCase(candidate.Version, filter) ||
                     ContainsIgnoreCase(candidate.Type, filter)))
                .OrderBy(candidate => candidate.DisplayName,
                    StringComparer.OrdinalIgnoreCase))
            {
                var index = onlineGrid.Rows.Add(
                    string.IsNullOrWhiteSpace(item.DisplayName)
                        ? item.Identifier
                        : item.DisplayName,
                    FirstOnlineVersion(item),
                    FormatOnlineType(item.Type));
                onlineGrid.Rows[index].Tag = item;
                if (string.Equals(
                        item.Identifier,
                        selectedIdentifier,
                        StringComparison.OrdinalIgnoreCase))
                {
                    onlineGrid.Rows[index].Selected = true;
                }
            }
            if (onlineGrid.SelectedRows.Count == 0 &&
                onlineGrid.Rows.Count > 0)
            {
                onlineGrid.Rows[0].Selected = true;
            }
            suppressOnlineEvents = false;
            PopulateOnlineVersions();
            RebuildResourceSnapshot();
            UpdateControlState();
        }

        private void PopulateOnlineVersions()
        {
            var item = SelectedOnlineItem();
            suppressOnlineEvents = true;
            onlineVersionBox.Items.Clear();
            if (item != null)
            {
                var versions = (item.Versions ?? new string[0])
                    .Concat(new[] { item.Version })
                    .Select(Clean)
                    .Where(value => !string.IsNullOrEmpty(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(ParsedVersion)
                    .ThenByDescending(value => value,
                        StringComparer.OrdinalIgnoreCase)
                    .ToList();
                foreach (var candidate in versions)
                {
                    onlineVersionBox.Items.Add(candidate);
                }
                string preferred;
                if (!onlineExactVersions.TryGetValue(
                        OnlineFamilyKey(item),
                        out preferred))
                {
                    preferred = versions.FirstOrDefault();
                }
                var selected = versions.FindIndex(value => string.Equals(
                    value,
                    preferred,
                    StringComparison.OrdinalIgnoreCase));
                onlineVersionBox.SelectedIndex = selected >= 0
                    ? selected
                    : versions.Count > 0 ? 0 : -1;
                StoreSelectedOnlineVersion();
            }
            suppressOnlineEvents = false;
            ApplySelectedOnlineVersionToRow();
            UpdateOnlineDetails();
        }

        private void ApplySelectedOnlineVersionToRow()
        {
            var item = SelectedOnlineItem();
            if (item == null || onlineGrid.CurrentRow == null)
            {
                return;
            }
            var version = SelectedOnlineVersion(item);
            if (!string.IsNullOrEmpty(version) &&
                onlineGrid.CurrentRow.Cells["Latest"] != null)
            {
                onlineGrid.CurrentRow.Cells["Latest"].Value = version;
            }
        }

        private void UpdateOnlineDetails()
        {
            var item = SelectedOnlineItem();
            SetResourceDescription(
                onlineDescription,
                item == null ? null : item.Description,
                item == null ? null : item.Author);
        }

        private void SetResourceDescription(
            Label target,
            string description,
            string author)
        {
            if (target == null)
            {
                return;
            }
            var cleanDescription = CompactDescription(description);
            var cleanAuthor = CompactDescription(author);
            if (string.IsNullOrEmpty(cleanDescription))
            {
                cleanDescription = "暂无介绍 / No description available";
            }
            var body = string.IsNullOrEmpty(cleanAuthor)
                ? cleanDescription
                : cleanDescription + "  ·  " + cleanAuthor;
            target.Text = "简介 / Description\r\n" + body;
            workbenchToolTip.SetToolTip(target, body);
        }

        private static string CompactDescription(string value)
        {
            var parts = (value ?? string.Empty)
                .Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var result = string.Join(" ", parts);
            return result.Length <= 520
                ? result
                : result.Substring(0, 517) + "…";
        }

        private void StoreSelectedOnlineVersion()
        {
            var item = SelectedOnlineItem();
            var version = Clean(Convert.ToString(
                onlineVersionBox.SelectedItem));
            if (item != null && !string.IsNullOrEmpty(version))
            {
                onlineExactVersions[OnlineFamilyKey(item)] = version;
            }
        }

        private void RebuildResourceSnapshot()
        {
            var profile = SelectedProfile();
            var packages = profile == null
                ? new List<OptionPackageInfo>()
                : profile.Packages;
            var boundKeys = new HashSet<string>(
                packages.Select(item => PackageKey(item.Name, item.Version)),
                StringComparer.OrdinalIgnoreCase);

            var catalogRecords = localCatalogRecords.Count > 0
                ? localCatalogRecords.Select(CloneLocalResource).ToList()
                : localRepositoryRecords.Select(record =>
                {
                    var fallback = new LocalResourceInfo
                    {
                        ResourceType = "kop",
                        Identifier = record.Name,
                        DisplayName = record.Name,
                        Version = record.Version,
                        LocalPath = record.KopPath,
                        Sha256 = record.Sha256,
                        ControllerCompatibility =
                            record.ControllerCompatibility,
                        SimCompatibility = record.SimCompatibility,
                        Source = "option-packages",
                        IsInstallableKop =
                            string.IsNullOrWhiteSpace(record.Error) &&
                            !string.IsNullOrWhiteSpace(record.Sha256),
                        Error = record.Error,
                    };
                    fallback.ReferencedProfiles.AddRange(
                        record.ReferencedProfiles ?? new List<string>());
                    return fallback;
                }).ToList();
            localResourceLocations.Clear();
            localResources = catalogRecords
                .Select(record =>
                {
                    record.IsLoadedByActiveProfile =
                        string.Equals(
                            NormalizeCatalogType(record.ResourceType),
                            "kop",
                            StringComparison.OrdinalIgnoreCase) &&
                        boundKeys.Contains(PackageKey(
                            record.Identifier,
                            record.Version));
                    var resource =
                        ResourceCatalogItem.FromLocalResource(record);
                    if (!string.IsNullOrWhiteSpace(record.LocalPath))
                    {
                        localResourceLocations[resource.ResourceId] =
                            record.LocalPath;
                    }
                    return resource;
                })
                .GroupBy(item => item.ResourceId, StringComparer.Ordinal)
                .Select(group => group
                    .OrderByDescending(item => item.CanBindToConfiguration)
                    .First())
                .ToList();
            foreach (var package in packages)
            {
                var id = ResourceCatalogItem.BuildResourceId(
                    "kop",
                    package.Name,
                    package.Version);
                if (localResources.Any(item => string.Equals(
                        item.ResourceId,
                        id,
                        StringComparison.Ordinal)))
                {
                    continue;
                }
                localResources.Add(ResourceCatalogItem.FromLocalRepository(
                    new RepositoryPackageInfo
                    {
                        Name = package.Name,
                        Version = package.Version,
                        IsLoadedByActiveProfile = true,
                    }));
            }

            onlineResources = onlineItems
                .Select(item => ResourceCatalogItem.FromOnlineCatalog(
                    item,
                    SelectedOnlineVersion(item),
                    IsDownloaded(item, SelectedOnlineVersion(item))
                        ? ResourceLifecycleState.DownloadedVerified
                        : ResourceLifecycleState.OnlineOnly))
                .ToList();
            var mutationsEnabled = !operationRunning &&
                blockingProcessCount == 0 &&
                SelectedProfileIsActive();
            interactionSnapshot = new ConfigurationWorkbenchSnapshot(
                localResources.Concat(onlineResources),
                mutationsEnabled,
                (++interactionGeneration).ToString(
                    System.Globalization.CultureInfo.InvariantCulture));
        }

        private void UpdateProfileState()
        {
            var profile = SelectedProfile();
            if (profile == null)
            {
                activeProfileMarker.Text = "未选择";
                profileSummary.Text = "没有可用配置。";
                ResetDropHints();
                return;
            }
            var isActive = string.Equals(
                profile.Name,
                activeProfileName,
                StringComparison.OrdinalIgnoreCase);
            activeProfileMarker.Text = isActive ? "● 当前" : "非当前";
            activeProfileMarker.BackColor = isActive
                ? Color.FromArgb(31, 83, 65)
                : Color.FromArgb(84, 67, 33);
            activeProfileMarker.ForeColor = isActive
                ? Color.FromArgb(48, 185, 139)
                : Color.FromArgb(245, 190, 67);
            profileSummary.Text = string.Format(
                "{0} · {1} 个软件包{2}{3}",
                profile.Name,
                profile.Packages.Count,
                string.IsNullOrWhiteSpace(profile.Error)
                    ? string.Empty
                    : " · 配置异常",
                isActive
                    ? string.Empty
                    : " · 只读，请先设为当前");
            ResetDropHints();
        }

        private void UpdateControlState()
        {
            var profile = SelectedProfile();
            var hasProfile = profile != null;
            var profileValid = hasProfile &&
                string.IsNullOrWhiteSpace(profile.Error);
            var isActive = SelectedProfileIsActive();
            var environmentMutable = !operationRunning &&
                !previewMode &&
                blockingProcessCount == 0 &&
                service.Paths.SimInstalled;
            profileBox.Enabled = !operationRunning;
            switchProfileButton.Enabled = environmentMutable &&
                profileValid &&
                !string.Equals(
                    selectedProfileName,
                    activeProfileName,
                    StringComparison.OrdinalIgnoreCase);
            createProfileButton.Enabled = environmentMutable;
            cloneProfileButton.Enabled = environmentMutable && profileValid;
            renameProfileButton.Enabled = environmentMutable && profileValid;
            deleteProfileButton.Enabled = environmentMutable &&
                profileValid &&
                !isActive;
            deleteProfileButton.Text = string.Empty;
            var deleteHint = isActive
                ? "当前配置不能删除"
                : "删除配置";
            deleteProfileButton.AccessibleDescription = deleteHint;
            workbenchToolTip.SetToolTip(deleteProfileButton, deleteHint);
            switchProfileButton.Text = string.Empty;
            var switchHint = isActive
                ? "已是当前"
                : blockingProcessCount > 0
                    ? "关闭 Sim 后切换"
                    : "设为当前";
            switchProfileButton.AccessibleDescription = switchHint;
            workbenchToolTip.SetToolTip(switchProfileButton, switchHint);
            localRefreshButton.Enabled = !operationRunning && !previewMode;
            localSearchBox.Enabled = !operationRunning;
            localTypeFilterBox.Enabled = !operationRunning;
            localGrid.Enabled = !operationRunning;
            localVersionBox.Enabled = !operationRunning &&
                SelectedGridResource(localGrid) != null;
            localFolderButton.Enabled = !operationRunning &&
                (previewMode ||
                 SelectedGridResource(localGrid) != null ||
                 Directory.Exists(service.PreferredLocalResourceFolder()));
            packageGrid.Enabled = !operationRunning;
            var selectedLocalResource = SelectedGridResource(localGrid);
            addLocalButton.Enabled = environmentMutable &&
                profileValid &&
                selectedLocalResource != null &&
                selectedLocalResource.CanBindToConfiguration;
            removePackageButton.Enabled = environmentMutable &&
                profileValid &&
                SelectedGridResource(packageGrid) != null;
            removeDropZone.Enabled = environmentMutable && profileValid;
            removeDropZone.Invalidate();
            addLocalButton.Text = string.Empty;
            var addHint = AddButtonText(
                hasProfile,
                profileValid,
                isActive,
                selectedLocalResource);
            addLocalButton.AccessibleDescription = addHint;
            workbenchToolTip.SetToolTip(addLocalButton, addHint);
            removePackageButton.Text = string.Empty;
            var removeHint = RemoveButtonText(
                hasProfile,
                profileValid,
                isActive);
            removePackageButton.AccessibleDescription = removeHint;
            workbenchToolTip.SetToolTip(removePackageButton, removeHint);

            onlineLoginButton.Enabled = !operationRunning &&
                !previewMode &&
                !onlineLoggedIn;
            onlineRefreshButton.Enabled = !operationRunning && !previewMode;
            fullOnlineButton.Enabled = !operationRunning && !previewMode;
            onlineSearchBox.Enabled = !operationRunning;
            onlineGrid.Enabled = !operationRunning;
            onlineVersionBox.Enabled = !operationRunning;
            var selectedOnlineCount = SelectedOnlineItems().Count;
            onlineDownloadButton.Enabled = !operationRunning &&
                selectedOnlineCount > 0 &&
                onlineVersionBox.SelectedItem != null;
            onlineQueueButton.Enabled = !operationRunning &&
                enqueueOnlineDownloads != null &&
                selectedOnlineCount > 0 &&
                onlineVersionBox.SelectedItem != null;
            workbenchToolTip.SetToolTip(
                onlineDownloadButton,
                selectedOnlineCount > 1
                    ? "批量下载所选 " + selectedOnlineCount +
                      " 个精确版本"
                    : "下载所选精确版本（Ctrl/Shift 多选）");
            workbenchToolTip.SetToolTip(
                onlineQueueButton,
                selectedOnlineCount > 1
                    ? "添加所选 " + selectedOnlineCount +
                      " 个精确版本到下载队列"
                    : "添加到下载队列（Ctrl/Shift 多选）");
            importDownloadedButton.Enabled = !operationRunning &&
                lastDownloadedItem != null &&
                lastDownloadedItem.Success &&
                IsKop(lastDownloadedItem.Type) &&
                string.Equals(
                     Path.GetExtension(lastDownloadedItem.TargetFilePath),
                     ".kop",
                     StringComparison.OrdinalIgnoreCase);
            workbenchToolTip.SetToolTip(
                importDownloadedButton,
                importDownloadedButton.Enabled
                    ? "将已下载 KOP 加入本地仓库"
                    : "仅 KOP 可加入配置仓库");
        }

        private string AddButtonText(
            bool hasProfile,
            bool profileValid,
            bool isActive,
            ResourceCatalogItem selectedResource)
        {
            if (!service.Paths.SimInstalled)
            {
                return "未找到 iiQWorks.Sim";
            }
            if (blockingProcessCount > 0)
            {
                return "关闭 Sim 后再添加";
            }
            if (!hasProfile)
            {
                return "选择配置后添加";
            }
            if (!profileValid)
            {
                return "配置异常，不能添加";
            }
            if (selectedResource == null)
            {
                return "选择一个 KOP 精确版本";
            }
            if (!string.Equals(
                    NormalizeCatalogType(selectedResource.ResourceType),
                    "kop",
                    StringComparison.OrdinalIgnoreCase))
            {
                return "该类型仅供查看；只有 KOP 可安装到配置";
            }
            if (!selectedResource.CanBindToConfiguration)
            {
                return "该 KOP 尚未加入可安装仓库";
            }
            return isActive
                ? "安装所选 KOP 精确版本到配置"
                : "设为当前以添加所选";
        }

        private string RemoveButtonText(
            bool hasProfile,
            bool profileValid,
            bool isActive)
        {
            if (!service.Paths.SimInstalled)
            {
                return "Sim 未就绪";
            }
            if (blockingProcessCount > 0)
            {
                return "关闭 Sim";
            }
            if (!hasProfile)
            {
                return "选择配置";
            }
            if (!profileValid)
            {
                return "配置异常";
            }
            return isActive
                ? "移除"
                : "先设为当前";
        }

        private ResourceCatalogItem FindCurrentLocalResource(
            string packageName,
            string packageVersion,
            string packageSha256)
        {
            return localResources.FirstOrDefault(item =>
                item != null &&
                string.Equals(
                    item.Identifier,
                    packageName,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    item.Version,
                    packageVersion,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    item.ChecksumSha256,
                    packageSha256,
                    StringComparison.OrdinalIgnoreCase));
        }

        private static string BuildInstallConfirmation(
            string targetProfile,
            ResourceCatalogItem resource,
            KopInstallPlan installPlan)
        {
            var dependencies = installPlan.DependenciesToInstall.ToArray();
            var lines = new List<string>
            {
                "目标配置：" + targetProfile,
                "软件包：" + resource.DisplayName + " " + resource.Version,
                string.Empty,
            };
            if (dependencies.Length == 0)
            {
                lines.Add("前置检查：已满足，无需额外安装前置软件包。");
            }
            else
            {
                lines.Add(
                    "检测到 " + dependencies.Length +
                    " 个尚未安装的前置软件包：");
                lines.AddRange(dependencies.Select(item =>
                    "  • " + item.Name + " " + item.Version));
            }
            if (installPlan.AlreadySatisfied.Count > 0)
            {
                lines.Add(
                    "已有 " + installPlan.AlreadySatisfied.Count +
                    " 个相关软件包满足版本要求。 ");
            }
            lines.Add(string.Empty);
            lines.Add("实际安装顺序：");
            lines.Add("  " + installPlan.InstallOrderText);
            lines.Add(string.Empty);
            lines.Add("将通过 Cockpit 后台正式接口一次提交并逐项校验。继续吗？");
            return string.Join("\r\n", lines);
        }

        private void ShowInstallProgress(PackageInstallProgress update)
        {
            if (update == null || !CanUpdateUi())
            {
                return;
            }
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<PackageInstallProgress>(
                        ShowInstallProgress), update);
                }
                catch (InvalidOperationException)
                {
                }
                return;
            }

            installProgressHost.Visible = true;
            installProgressIndeterminate = update.IsIndeterminate;
            installProgressPercent = Math.Max(
                installProgressPercent,
                Math.Max(0, Math.Min(100, update.Percent)));
            installProgressText.ForeColor = ToolboxTheme.Text;
            installProgressFill.BackColor = ToolboxTheme.Accent;
            var message = string.IsNullOrWhiteSpace(update.Message)
                ? "正在安装软件包……"
                : update.Message.Trim();
            installProgressText.Text = update.IsIndeterminate
                ? message
                : message + " · " + installProgressPercent + "%";
            if (installProgressIndeterminate)
            {
                installProgressOffset = 0;
                installProgressTimer.Start();
            }
            else
            {
                installProgressTimer.Stop();
                LayoutInstallProgress();
            }
        }

        private void ShowInstallFailure(string message)
        {
            if (!CanUpdateUi())
            {
                return;
            }
            installProgressTimer.Stop();
            installProgressIndeterminate = false;
            installProgressHost.Visible = true;
            installProgressText.ForeColor = Color.FromArgb(238, 128, 114);
            installProgressFill.BackColor = Color.FromArgb(205, 75, 64);
            installProgressText.Text = string.IsNullOrWhiteSpace(message)
                ? "安装未完成"
                : message.Trim();
            LayoutInstallProgress();
        }

        private void ResetInstallProgress(string message)
        {
            installProgressTimer.Stop();
            installProgressIndeterminate = false;
            installProgressHost.Visible =
                !string.IsNullOrWhiteSpace(message);
            installProgressPercent = 0;
            installProgressOffset = 0;
            installProgressText.ForeColor = ToolboxTheme.Muted;
            installProgressFill.BackColor = ToolboxTheme.Accent;
            installProgressText.Text = string.IsNullOrWhiteSpace(message)
                ? "安装进度 · 等待操作"
                : message;
            LayoutInstallProgress();
        }

        private void AnimateInstallProgress()
        {
            if (!installProgressIndeterminate ||
                installProgressTrack.ClientSize.Width <= 0)
            {
                return;
            }
            var trackWidth = installProgressTrack.ClientSize.Width;
            var segmentWidth = Math.Max(38, trackWidth / 4);
            installProgressOffset += Math.Max(8, trackWidth / 45);
            if (installProgressOffset > trackWidth + segmentWidth)
            {
                installProgressOffset = 0;
            }
            installProgressFill.SetBounds(
                installProgressOffset - segmentWidth,
                0,
                segmentWidth,
                installProgressTrack.ClientSize.Height);
        }

        private void LayoutInstallProgress()
        {
            if (installProgressIndeterminate)
            {
                AnimateInstallProgress();
                return;
            }
            var width = installProgressTrack.ClientSize.Width *
                Math.Max(0, Math.Min(100, installProgressPercent)) / 100;
            installProgressFill.SetBounds(
                0,
                0,
                width,
                installProgressTrack.ClientSize.Height);
        }

        private void SetBusy(bool busy, string message)
        {
            operationRunning = busy;
            if (setExternalBusy != null)
            {
                setExternalBusy(busy);
            }
            RebuildResourceSnapshot();
            if (!string.IsNullOrWhiteSpace(message))
            {
                Report(message, true);
            }
            UpdateControlState();
        }

        private static int ScaleLogical(Control control, int logicalPixels)
        {
            var dpi = control == null || control.DeviceDpi <= 0
                ? 96
                : control.DeviceDpi;
            return Math.Max(
                1,
                (int)Math.Round(logicalPixels * dpi / 96D));
        }

        private static void LayoutSegmentedSourceSwitch(
            TableLayoutPanel sourceSwitch)
        {
            if (sourceSwitch == null ||
                sourceSwitch.ColumnStyles.Count < 4)
            {
                return;
            }

            var gap = ScaleLogical(sourceSwitch, 8);
            var desiredWidth = ScaleLogical(sourceSwitch, 108);
            var available = Math.Max(
                0,
                sourceSwitch.ClientSize.Width -
                    sourceSwitch.Padding.Horizontal);
            var maximumWidth = Math.Max(1, (available - gap) / 2);
            var buttonWidth = Math.Min(desiredWidth, maximumWidth);
            sourceSwitch.ColumnStyles[0].Width = buttonWidth;
            sourceSwitch.ColumnStyles[1].Width = gap;
            sourceSwitch.ColumnStyles[2].Width = buttonWidth;
        }

        private void SelectSource(ResourceCatalogSource source)
        {
            selectedSource = source;
            var local = source == ResourceCatalogSource.Local;
            localPage.Visible = local;
            onlinePage.Visible = !local;
            if (local)
            {
                localPage.BringToFront();
            }
            else
            {
                onlinePage.BringToFront();
            }
            ToolboxTheme.ApplySegmentedSourceState(
                localSourceButton,
                local);
            ToolboxTheme.ApplySegmentedSourceState(
                onlineSourceButton,
                !local);
        }

        private KopProfileInfo SelectedProfile()
        {
            return profiles.FirstOrDefault(item => string.Equals(
                item.Name,
                selectedProfileName,
                StringComparison.OrdinalIgnoreCase));
        }

        private bool SelectedProfileIsActive()
        {
            return SelectedProfile() != null &&
                !string.IsNullOrEmpty(activeProfileName) &&
                string.Equals(
                    selectedProfileName,
                    activeProfileName,
                    StringComparison.OrdinalIgnoreCase);
        }

        private bool CanPromptProfileActivation()
        {
            var profile = SelectedProfile();
            return profile != null &&
                !SelectedProfileIsActive() &&
                string.IsNullOrWhiteSpace(profile.Error) &&
                !operationRunning &&
                !previewMode &&
                blockingProcessCount == 0 &&
                service.Paths.SimInstalled;
        }

        private void SetDropHint(
            Panel zone,
            Label label,
            string hint)
        {
            if (zone == null || label == null)
            {
                return;
            }

            var cleanHint = Clean(hint);
            label.Text = string.Empty;
            label.AccessibleDescription = cleanHint;
            zone.AccessibleDescription = cleanHint;
            workbenchToolTip.SetToolTip(zone, cleanHint);
            workbenchToolTip.SetToolTip(label, cleanHint);
            label.Invalidate();
            zone.Invalidate();
        }

        private static Color DropHintColor(Panel zone)
        {
            if (zone == null || !zone.Enabled)
            {
                return ToolboxTheme.Muted;
            }
            if (zone.BackColor == Color.FromArgb(31, 83, 65))
            {
                return Color.FromArgb(48, 185, 139);
            }
            if (zone.BackColor == Color.FromArgb(84, 67, 33))
            {
                return Color.FromArgb(245, 190, 67);
            }
            if (zone.BackColor == Color.FromArgb(68, 47, 34) ||
                zone.BackColor == Color.FromArgb(92, 50, 38))
            {
                return Color.FromArgb(238, 128, 114);
            }
            return ToolboxTheme.Muted;
        }

        private void ResetDropHints()
        {
            if (SelectedProfile() == null)
            {
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "请先选择配置");
                SetDropHint(
                    removeDropZone,
                    removeDropLabel,
                    "请先选择配置");
                return;
            }
            if (!SelectedProfileIsActive())
            {
                SetDropHint(
                    addDropZone,
                    addDropLabel,
                    "非当前配置只读；请先设为当前");
                SetDropHint(
                    removeDropZone,
                    removeDropLabel,
                    "非当前配置只读；请先设为当前");
                return;
            }
            SetDropHint(
                addDropZone,
                addDropLabel,
                "从右侧本地或在线仓库拖入 KOP");
            SetDropHint(
                removeDropZone,
                removeDropLabel,
                "拖入或点击垃圾桶移除绑定；仓库文件保留");
        }

        private CockpitCatalogItem SelectedOnlineItem()
        {
            if (onlineGrid.CurrentRow != null &&
                onlineGrid.CurrentRow.Selected)
            {
                return onlineGrid.CurrentRow.Tag as CockpitCatalogItem;
            }
            return onlineGrid.SelectedRows.Count == 0
                ? null
                : onlineGrid.SelectedRows.Cast<DataGridViewRow>()
                    .OrderBy(row => row.Index)
                    .Select(row => row.Tag as CockpitCatalogItem)
                    .FirstOrDefault(item => item != null);
        }

        private IList<CockpitCatalogItem> SelectedOnlineItems()
        {
            return onlineGrid.SelectedRows.Cast<DataGridViewRow>()
                .OrderBy(row => row.Index)
                .Select(row => row.Tag as CockpitCatalogItem)
                .Where(item => item != null)
                .GroupBy(
                    OnlineFamilyKey,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        private ResourceCatalogItem SelectedOnlineResource()
        {
            var item = SelectedOnlineItem();
            if (item == null)
            {
                return null;
            }
            var version = SelectedOnlineVersion(item);
            var id = ResourceCatalogItem.BuildResourceId(
                string.IsNullOrWhiteSpace(item.Type) ? "unknown" : item.Type,
                string.IsNullOrWhiteSpace(item.Identifier)
                    ? item.DisplayName
                    : item.Identifier,
                version);
            return interactionSnapshot.Resources.FirstOrDefault(resource =>
                string.Equals(
                    resource.ResourceId,
                    id,
                    StringComparison.Ordinal));
        }

        private ResourceCatalogItem ResolveCurrentResource(
            ConfigurationResourceDragToken token)
        {
            if (token == null)
            {
                return null;
            }
            return interactionSnapshot.Resources.FirstOrDefault(item =>
                string.Equals(
                    item.ResourceId,
                    token.ResourceId,
                    StringComparison.Ordinal) &&
                string.Equals(
                    interactionSnapshot.TokenRevision(item),
                    token.Revision,
                    StringComparison.Ordinal));
        }

        private static ResourceCatalogItem SelectedGridResource(
            DataGridView grid)
        {
            return grid.SelectedRows.Count == 0
                ? null
                : grid.SelectedRows[0].Tag as ResourceCatalogItem;
        }

        private static string SelectedResourceId(DataGridView grid)
        {
            var resource = SelectedGridResource(grid);
            return resource == null ? null : resource.ResourceId;
        }

        private static ResourceCatalogItem ResourceAt(
            DataGridView grid,
            Point location)
        {
            var hit = grid.HitTest(location.X, location.Y);
            if (hit.RowIndex < 0 || hit.RowIndex >= grid.Rows.Count)
            {
                return null;
            }
            grid.ClearSelection();
            grid.Rows[hit.RowIndex].Selected = true;
            return grid.Rows[hit.RowIndex].Tag as ResourceCatalogItem;
        }

        private ResourceCatalogItem OnlineResourceAt(Point location)
        {
            var hit = onlineGrid.HitTest(location.X, location.Y);
            if (hit.RowIndex < 0 || hit.RowIndex >= onlineGrid.Rows.Count)
            {
                return null;
            }
            var item = onlineGrid.Rows[hit.RowIndex].Tag as CockpitCatalogItem;
            if (item == null)
            {
                return null;
            }
            var version = SelectedOnlineVersion(item);
            var resourceId = ResourceCatalogItem.BuildResourceId(
                string.IsNullOrWhiteSpace(item.Type) ? "unknown" : item.Type,
                string.IsNullOrWhiteSpace(item.Identifier)
                    ? item.DisplayName
                    : item.Identifier,
                version);
            return onlineResources.FirstOrDefault(resource => string.Equals(
                resource.ResourceId,
                resourceId,
                StringComparison.Ordinal));
        }

        private static void SelectRowAt(DataGridView grid, Point location)
        {
            var hit = grid.HitTest(location.X, location.Y);
            if (hit.RowIndex >= 0 && hit.RowIndex < grid.Rows.Count)
            {
                grid.ClearSelection();
                grid.Rows[hit.RowIndex].Selected = true;
            }
        }

        private static void RestoreSelection(
            DataGridView grid,
            int rowIndex,
            ResourceCatalogItem resource,
            string selectedId)
        {
            if (resource != null && string.Equals(
                    resource.ResourceId,
                    selectedId,
                    StringComparison.Ordinal))
            {
                grid.Rows[rowIndex].Selected = true;
            }
        }

        private string SelectedOnlineVersion(CockpitCatalogItem item)
        {
            string selected;
            return item != null && onlineExactVersions.TryGetValue(
                    OnlineFamilyKey(item),
                    out selected)
                ? selected
                : FirstOnlineVersion(item);
        }

        private bool IsDownloaded(CockpitCatalogItem item, string version)
        {
            return lastDownloadedItem != null &&
                lastDownloadedItem.Success &&
                string.Equals(
                    lastDownloadedItem.Identifier,
                    item == null ? null : item.Identifier,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    lastDownloadedItem.Version,
                    version,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static string FirstOnlineVersion(CockpitCatalogItem item)
        {
            if (item == null)
            {
                return string.Empty;
            }
            return (item.Versions ?? new string[0])
                .Concat(new[] { item.Version })
                .Select(Clean)
                .Where(value => !string.IsNullOrEmpty(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(ParsedVersion)
                .ThenByDescending(value => value,
                    StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault() ?? string.Empty;
        }

        private static string OnlineFamilyKey(CockpitCatalogItem item)
        {
            return string.Join(
                "|",
                Clean(item == null ? null : item.Type).ToLowerInvariant(),
                Clean(item == null ? null : item.Identifier).ToLowerInvariant());
        }

        private static string OnlineFileName(
            CockpitCatalogItem item,
            string version)
        {
            string result;
            if (item != null &&
                item.FileNamesByVersion != null &&
                item.FileNamesByVersion.TryGetValue(version, out result) &&
                !string.IsNullOrWhiteSpace(result))
            {
                return result;
            }
            if (item == null || string.IsNullOrWhiteSpace(item.FileName))
            {
                return string.Empty;
            }
            if (string.Equals(
                    Clean(item.Version),
                    Clean(version),
                    StringComparison.OrdinalIgnoreCase))
            {
                return item.FileName;
            }
            var knownVersions = (item.Versions ?? new string[0])
                .Concat(new[] { item.Version })
                .Select(Clean)
                .Where(value => !string.IsNullOrEmpty(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return knownVersions.Length <= 1
                ? item.FileName
                : string.Empty;
        }

        private static string AddDecisionText(
            ConfigurationWorkbenchDecision decision)
        {
            var code = decision == null
                ? ConfigurationWorkbenchDecisionCodes.Stale
                : decision.Code;
            switch (code)
            {
                case ConfigurationWorkbenchDecisionCodes.LocalReady:
                    return "可加入：释放后仍需确认。";
                case ConfigurationWorkbenchDecisionCodes.OnlineReady:
                    return "可在线安装：释放后自动下载、校验、入库并检查前置。";
                case ConfigurationWorkbenchDecisionCodes.OnlineOnly:
                    return "该在线类型只支持下载，不支持配置安装。";
                case ConfigurationWorkbenchDecisionCodes.AlreadyBound:
                    return "该精确版本已经在配置中。";
                case ConfigurationWorkbenchDecisionCodes.ReplaceRequired:
                    return "检测到其他版本；请先移除旧版本。";
                case ConfigurationWorkbenchDecisionCodes.Disabled:
                    return "当前状态不允许修改配置。";
                case ConfigurationWorkbenchDecisionCodes.LocalNotReady:
                    return "本地资源不可用或校验失败。";
                case ConfigurationWorkbenchDecisionCodes.LocalViewOnly:
                    return "该本地类型仅供查看；只有可安装仓库中的 KOP 可加入配置。";
                default:
                    return "拖放数据已过期，请刷新后重试。";
            }
        }

        private static string RemoveDecisionText(
            ConfigurationWorkbenchDecision decision)
        {
            var code = decision == null
                ? ConfigurationWorkbenchDecisionCodes.Stale
                : decision.Code;
            switch (code)
            {
                case ConfigurationWorkbenchDecisionCodes.RemoveConfirmation:
                    return "可移除：释放后仍需确认。";
                case ConfigurationWorkbenchDecisionCodes.NotBound:
                    return "该资源未绑定到所选配置。";
                case ConfigurationWorkbenchDecisionCodes.Disabled:
                    return "当前状态不允许修改配置。";
                case ConfigurationWorkbenchDecisionCodes.OnlineOnly:
                    return "在线资源不属于配置内资源。";
                default:
                    return "拖放数据无效或已经过期。";
            }
        }

        private static string RemoveRailDecisionText(
            ConfigurationWorkbenchDecision decision)
        {
            var code = decision == null
                ? ConfigurationWorkbenchDecisionCodes.Stale
                : decision.Code;
            switch (code)
            {
                case ConfigurationWorkbenchDecisionCodes.NotBound:
                    return "不是配置绑定";
                case ConfigurationWorkbenchDecisionCodes.Disabled:
                    return "当前不可修改";
                case ConfigurationWorkbenchDecisionCodes.OnlineOnly:
                    return "在线资源无效";
                default:
                    return "拖放已过期";
            }
        }

        private bool Confirm(string title, string message)
        {
            if (previewMode)
            {
                return false;
            }
            return ToolboxMessageDialog.Confirm(
                this,
                title,
                message,
                "确认继续",
                "取消");
        }

        private void Report(string message, bool success)
        {
            if (reportStatus != null && !string.IsNullOrWhiteSpace(message))
            {
                reportStatus(message, success);
            }
        }

        private bool CanUpdateUi()
        {
            return !IsDisposed && !Disposing;
        }

        private void CancelOnlineDownload()
        {
            if (onlineDownloadCancellation == null)
            {
                return;
            }
            try
            {
                onlineDownloadCancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static KopProfileInfo CloneProfile(KopProfileInfo source)
        {
            var result = new KopProfileInfo
            {
                Name = Clean(source.Name),
                FilePath = source.FilePath,
                Error = source.Error,
            };
            foreach (var package in source.Packages ??
                new List<OptionPackageInfo>())
            {
                if (package != null)
                {
                    result.Packages.Add(new OptionPackageInfo
                    {
                        Name = Clean(package.Name),
                        Version = Clean(package.Version),
                    });
                }
            }
            return result;
        }

        private static RepositoryPackageInfo CloneRepositoryRecord(
            RepositoryPackageInfo source)
        {
            var result = new RepositoryPackageInfo
            {
                Name = Clean(source.Name),
                Version = Clean(source.Version),
                KopPath = source.KopPath,
                VersionRoot = source.VersionRoot,
                Sha256 = source.Sha256,
                SizeBytes = source.SizeBytes,
                SupportedKrcVersion = source.SupportedKrcVersion,
                ControllerCompatibility = source.ControllerCompatibility,
                SimCompatibility = source.SimCompatibility,
                IsLoadedByActiveProfile = source.IsLoadedByActiveProfile,
                Error = source.Error,
            };
            foreach (var profile in source.ReferencedProfiles ??
                new List<string>())
            {
                result.ReferencedProfiles.Add(profile);
            }
            return result;
        }

        private static LocalResourceInfo CloneLocalResource(
            LocalResourceInfo source)
        {
            var result = new LocalResourceInfo
            {
                ResourceType = Clean(source.ResourceType),
                Identifier = Clean(source.Identifier),
                DisplayName = Clean(source.DisplayName),
                Version = Clean(source.Version),
                LocalPath = source.LocalPath,
                Sha256 = source.Sha256,
                Description = source.Description,
                Author = source.Author,
                ControllerCompatibility = source.ControllerCompatibility,
                SimCompatibility = source.SimCompatibility,
                Source = source.Source,
                IsInstallableKop = source.IsInstallableKop,
                IsLoadedByActiveProfile =
                    source.IsLoadedByActiveProfile,
                Error = source.Error,
            };
            foreach (var profile in source.ReferencedProfiles ??
                new List<string>())
            {
                result.ReferencedProfiles.Add(profile);
            }
            return result;
        }

        private static LocalResourceInfo NewPreviewLocalResource(
            string resourceType,
            string identifier,
            string displayName,
            string version,
            bool installableKop,
            string sha256,
            bool bound)
        {
            return new LocalResourceInfo
            {
                ResourceType = resourceType,
                Identifier = identifier,
                DisplayName = displayName,
                Version = version,
                LocalPath = "preview://local/" +
                    identifier + "/" + version,
                Sha256 = sha256,
                Description = "本地 " + FormatLocalType(resourceType) +
                    " 资源；可选择精确版本并查看文件位置。",
                Author = "KUKA",
                Source = installableKop
                    ? "option-packages"
                    : "cockpit-downloads",
                IsInstallableKop = installableKop,
                IsLoadedByActiveProfile = bound,
            };
        }

        private static CockpitCatalogItem CloneOnlineItem(
            CockpitCatalogItem source)
        {
            var result = new CockpitCatalogItem
            {
                Identifier = Clean(source.Identifier),
                DisplayName = Clean(source.DisplayName),
                Version = Clean(source.Version),
                Type = Clean(source.Type),
                FileName = source.FileName,
                UploadedAt = source.UploadedAt,
                Tags = source.Tags == null
                    ? new string[0]
                    : source.Tags.ToArray(),
                Versions = source.Versions == null
                    ? new string[0]
                    : source.Versions.ToArray(),
                Description = source.Description,
                Author = source.Author,
                ArticleNumber = source.ArticleNumber,
                DocumentationUrl = source.DocumentationUrl,
                ReleaseNotes = source.ReleaseNotes,
                ChecksumSha256 = source.ChecksumSha256,
            };
            foreach (var pair in source.FileNamesByVersion)
            {
                result.FileNamesByVersion[pair.Key] = pair.Value;
            }
            foreach (var dependency in source.Dependencies)
            {
                if (dependency != null)
                {
                    result.Dependencies.Add(new CockpitDependencyInfo
                    {
                        Identifier = dependency.Identifier,
                        Type = dependency.Type,
                        VersionRange = dependency.VersionRange,
                        IsSupported = dependency.IsSupported,
                    });
                }
            }
            return result;
        }

        private static CockpitCatalogItem NewPreviewOnlineItem(
            string identifier,
            string displayName,
            string type,
            string[] versions)
        {
            var item = new CockpitCatalogItem
            {
                Identifier = identifier,
                DisplayName = displayName,
                Type = type,
                Version = versions == null || versions.Length == 0
                    ? string.Empty
                    : versions[0],
                Versions = versions ?? new string[0],
                Tags = new[] { "preview", "sanitized" },
                Description = "脱敏预览资源。",
                Author = "KUKA",
            };
            foreach (var version in item.Versions)
            {
                item.FileNamesByVersion[version] =
                    identifier + "_" + version +
                    PreviewExtensionForType(type);
            }
            return item;
        }

        private static string PreviewExtensionForType(string type)
        {
            switch (NormalizeCatalogType(type))
            {
                case "kop": return ".kop";
                case "kip": return ".kip";
                case "vcmx": return ".vcmx";
                case "os": return ".os";
                case "swu": return ".swu";
                default: return ".zip";
            }
        }

        private static Panel NewCard()
        {
            return new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ToolboxTheme.Card,
                Margin = new Padding(0),
            };
        }

        private static Panel NewHeading(
            string title,
            string subtitle,
            out Label subtitleLabel)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
            };
            var titleLabel = NewLabel(
                title,
                10.5F,
                FontStyle.Bold,
                ToolboxTheme.Text);
            titleLabel.Location = new Point(0, 0);
            titleLabel.AutoSize = true;
            panel.Controls.Add(titleLabel);
            subtitleLabel = NewLabel(
                subtitle,
                8F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            subtitleLabel.Location = new Point(1, 28);
            subtitleLabel.AutoEllipsis = true;
            subtitleLabel.Size = new Size(390, 20);
            subtitleLabel.Anchor = AnchorStyles.Top |
                AnchorStyles.Left |
                AnchorStyles.Right;
            panel.Controls.Add(subtitleLabel);
            return panel;
        }

        private static Panel NewDropZone(
            string text,
            Color borderColor,
            out Label label)
        {
            var panel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ToolboxTheme.Surface,
                BorderStyle = BorderStyle.FixedSingle,
                AllowDrop = true,
            };
            label = NewLabel(
                text,
                8.2F,
                FontStyle.Bold,
                borderColor == ToolboxTheme.Border
                    ? ToolboxTheme.Muted
                    : Color.FromArgb(245, 190, 67));
            label.Dock = DockStyle.Fill;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.AllowDrop = false;
            panel.Controls.Add(label);
            return panel;
        }

        private static Label NewBadge(string text)
        {
            return new Label
            {
                Text = text,
                BackColor = Color.FromArgb(84, 67, 33),
                ForeColor = Color.FromArgb(245, 190, 67),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.2F,
                    FontStyle.Bold),
                AutoEllipsis = true,
            };
        }

        private static Label NewLabel(
            string text,
            float size,
            FontStyle style,
            Color color)
        {
            return new Label
            {
                Text = text,
                BackColor = Color.Transparent,
                ForeColor = color,
                Font = new Font("Microsoft YaHei UI", size, style),
            };
        }

        private static Button NewButton(string text, bool primary)
        {
            return ToolboxTheme.CreateButton(text, primary);
        }

        private static Button NewCompactButton(
            string text,
            bool primary,
            int width)
        {
            var button = NewButton(text, primary);
            button.Size = new Size(width, 34);
            button.Margin = new Padding(0, 3, 8, 3);
            return button;
        }

        private static ComboBox NewComboBox()
        {
            return new DarkComboBox(
                ToolboxTheme.Surface,
                ToolboxTheme.Selection,
                ToolboxTheme.Text,
                ToolboxTheme.Muted)
            {
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Regular),
            };
        }

        private static Label NewResourceDescriptionLabel()
        {
            return new Label
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(17, 24, 32),
                ForeColor = ToolboxTheme.Muted,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.15F,
                    FontStyle.Regular),
                Padding = new Padding(10, 7, 10, 7),
                Margin = new Padding(0, 6, 0, 0),
                AutoEllipsis = true,
                UseMnemonic = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Text = "简介 / Description\r\n请选择资源",
                AccessibleName = "资源简介 / Resource description",
            };
        }

        private static TextBox NewTextBox(string cue)
        {
            return new TextBox
            {
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Regular),
                Tag = cue,
            };
        }

        private static DataGridView NewGrid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = ToolboxTheme.Surface,
                BorderStyle = BorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AutoGenerateColumns = false,
                MultiSelect = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                EnableHeadersVisualStyles = false,
                GridColor = ToolboxTheme.Border,
                ColumnHeadersHeight = 30,
                ColumnHeadersHeightSizeMode =
                    DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.2F,
                    FontStyle.Regular),
                AllowDrop = true,
            };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(31, 41, 52),
                ForeColor = ToolboxTheme.Muted,
                SelectionBackColor = Color.FromArgb(31, 41, 52),
                SelectionForeColor = ToolboxTheme.Muted,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8F,
                    FontStyle.Bold),
            };
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                SelectionBackColor = ToolboxTheme.Selection,
                SelectionForeColor = Color.White,
                Padding = new Padding(5, 0, 5, 0),
            };
            grid.RowTemplate.Height = 30;
            return grid;
        }

        private static DataGridViewTextBoxColumn NewTextColumn(
            string name,
            string title,
            int width)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = title,
                Width = width,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            };
        }

        private static DataGridViewTextBoxColumn NewFillColumn(
            string name,
            string title)
        {
            return new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = title,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            };
        }

        private static string PackageKey(string name, string version)
        {
            return Clean(name).ToLowerInvariant() + "|" +
                Clean(version).ToLowerInvariant();
        }

        private static string Clean(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? string.Empty
                : value.Trim();
        }

        private static bool ContainsIgnoreCase(string value, string filter)
        {
            return !string.IsNullOrEmpty(value) &&
                value.IndexOf(
                    filter,
                    StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static Version ParsedVersion(string value)
        {
            Version parsed;
            return Version.TryParse(value, out parsed)
                ? parsed
                : new Version(0, 0);
        }

        private static bool IsKop(string type)
        {
            return string.Equals(
                Clean(type),
                "kop",
                StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSha256(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length != 64)
            {
                return false;
            }
            return value.All(character =>
                (character >= '0' && character <= '9') ||
                (character >= 'a' && character <= 'f') ||
                (character >= 'A' && character <= 'F'));
        }
    }
}
