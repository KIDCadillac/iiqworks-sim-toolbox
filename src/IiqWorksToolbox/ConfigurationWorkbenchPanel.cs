using System;
using System.Collections.Generic;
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
        private const string CatalogDragFormat =
            "IiqWorksToolbox.CatalogResourceDragToken/1";
        private const string BoundPackageDragFormat =
            "IiqWorksToolbox.BoundPackageDragToken/1";
        private const int ActionRailWidth = 104;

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

        private readonly Button localSourceButton;
        private readonly Button onlineSourceButton;
        private readonly Panel localPage;
        private readonly Panel onlinePage;
        private readonly TextBox localSearchBox;
        private readonly Label localState;
        private readonly Button localRefreshButton;
        private readonly DataGridView localGrid;
        private readonly Button addLocalButton;

        private readonly Label onlineState;
        private readonly Button onlineLoginButton;
        private readonly Button onlineRefreshButton;
        private readonly Button fullOnlineButton;
        private readonly TextBox onlineSearchBox;
        private readonly DataGridView onlineGrid;
        private readonly ComboBox onlineVersionBox;
        private readonly Button onlineDownloadButton;
        private readonly Button importDownloadedButton;

        private List<KopProfileInfo> profiles = new List<KopProfileInfo>();
        private List<RepositoryPackageInfo> localRepositoryRecords =
            new List<RepositoryPackageInfo>();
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

        private string activeProfileName;
        private string selectedProfileName;
        private int blockingProcessCount;
        private bool suppressProfileEvents;
        private bool suppressOnlineEvents;
        private bool operationRunning;
        private bool previewMode;
        private bool onlineLoggedIn;
        private long refreshRevision;
        private long interactionGeneration;
        private int networkCallCount;
        private int mutationCallCount;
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
            this.setExternalBusy = setExternalBusy;

            Size = new Size(1000, 680);
            Dock = DockStyle.Fill;
            BackColor = ToolboxTheme.Window;
            Font = new Font(
                "Microsoft YaHei UI",
                8.5F,
                FontStyle.Regular);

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
                out localGrid,
                out addLocalButton,
                out onlineState,
                out onlineLoginButton,
                out onlineRefreshButton,
                out fullOnlineButton,
                out onlineSearchBox,
                out onlineGrid,
                out onlineVersionBox,
                out onlineDownloadButton,
                out importDownloadedButton);
            repositoryPane.Margin = new Padding(4, 0, 0, 0);
            workspaceLayout.Controls.Add(repositoryPane, 2, 0);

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
            }

            refreshRevision++;
            PopulateProfiles(selectedProfileName);
            RebuildResourceSnapshot();
            PopulatePackageGrid();
            PopulateLocalGrid();
            UpdateProfileState();
            localState.Text = repositoryRefreshed &&
                !repositoryRefreshSucceeded
                ? localRepositoryRecords.Count == 0
                    ? "本地仓库更新失败；尚无可用快照。"
                    : string.Format(
                        "本地仓库更新失败 · 保留上次成功读取的 {0} 个精确版本",
                        localRepositoryRecords.Count)
                : repositoryRefreshSucceeded
                ? string.Format(
                    "本地仓库已刷新 · {0} 个精确版本",
                    localRepositoryRecords.Count)
                : localRepositoryRecords.Count == 0
                    ? "本地仓库尚未读取；点击“更新本地资源”。"
                    : string.Format(
                        "沿用已加载目录 · {0} 个精确版本",
                        localRepositoryRecords.Count);
            UpdateControlState();
        }

        internal void PrepareForVersionSwitch()
        {
            CancelOnlineDownload();
            profiles.Clear();
            localRepositoryRecords.Clear();
            localResources.Clear();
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
                    Name = "GripperControl",
                    Version = "1.4.2",
                    Sha256 = new string('C', 64),
                    ControllerCompatibility = "KSS 9.x",
                    SimCompatibility = "iiQWorks.Sim 1.3",
                },
            };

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
            };
            onlineExactVersions.Clear();
            lastDownloadedItem = null;
            refreshRevision++;

            PopulateProfiles(activeProfileName);
            RebuildResourceSnapshot();
            PopulatePackageGrid();
            PopulateLocalGrid();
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
                return Math.Abs(
                        localSourceButton.Width -
                        onlineSourceButton.Width) <= 1 &&
                    localSourceButton.Height == onlineSourceButton.Height &&
                    localSourceButton.Top == onlineSourceButton.Top;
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
                    removeDropLabel.AllowDrop;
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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            root.Controls.Add(layout);

            var heading = NewHeading(
                "我的配置",
                "配置始终可见；从右侧本地仓库拖入精确版本。",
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
                new ColumnStyle(SizeType.Absolute, 94F));
            selectorRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 102F));
            layout.Controls.Add(selectorRow, 0, 1);

            profileSelector = NewComboBox();
            profileSelector.Dock = DockStyle.Fill;
            profileSelector.Margin = new Padding(0, 10, 8, 10);
            selectorRow.Controls.Add(profileSelector, 0, 0);

            activeMarker = NewBadge("未读取");
            activeMarker.Dock = DockStyle.Fill;
            activeMarker.Margin = new Padding(0, 10, 8, 10);
            selectorRow.Controls.Add(activeMarker, 1, 0);

            switchButton = NewButton("设为当前", false);
            switchButton.Dock = DockStyle.Fill;
            switchButton.Margin = new Padding(0, 10, 0, 10);
            selectorRow.Controls.Add(switchButton, 2, 0);

            var crud = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
            };
            for (var index = 0; index < 4; index++)
            {
                crud.ColumnStyles.Add(
                    new ColumnStyle(SizeType.Percent, 25F));
            }
            crud.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.Controls.Add(crud, 0, 2);
            createButton = NewButton("新建", false);
            cloneButton = NewButton("复制", false);
            renameButton = NewButton("重命名", false);
            deleteButton = NewButton("删除", false);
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
                    index == 0 ? 0 : 3,
                    3,
                    index == crudButtons.Length - 1 ? 0 : 3,
                    3);
                crud.Controls.Add(crudButtons[index], index, 0);
            }

            addZone = NewDropZone(
                "将“本地资源”拖到此处或下方列表以加入配置",
                ToolboxTheme.Border,
                out addLabel);
            addZone.Margin = new Padding(0, 4, 0, 6);
            layout.Controls.Add(addZone, 0, 3);

            packages = NewGrid();
            packages.Margin = new Padding(0);
            packages.Columns.Add(NewTextColumn("Name", "软件包", 170));
            packages.Columns.Add(NewTextColumn("Version", "精确版本", 100));
            packages.Columns.Add(NewFillColumn("State", "状态"));
            layout.Controls.Add(packages, 0, 4);

            progressHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 7, 0, 3),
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
                RowCount = 5,
                BackColor = Color.Transparent,
                Padding = new Padding(8, 14, 8, 14),
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 178F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            root.Controls.Add(layout);

            var heading = new Label
            {
                Dock = DockStyle.Fill,
                Text = "移除",
                TextAlign = ContentAlignment.TopCenter,
                ForeColor = ToolboxTheme.Text,
                Font = new Font(
                    "Microsoft YaHei UI",
                    10F,
                    FontStyle.Bold),
            };
            layout.Controls.Add(heading, 0, 0);

            var zone = new Panel
            {
                Dock = DockStyle.Fill,
                AllowDrop = true,
                BackColor = ToolboxTheme.Surface,
                Margin = new Padding(0),
                AccessibleName = "垃圾桶移除配置软件包",
                Cursor = Cursors.Hand,
            };
            zone.Paint += delegate(object sender, PaintEventArgs e)
            {
                var iconBounds = new Rectangle(
                    Math.Max(0, (zone.ClientSize.Width - 48) / 2),
                    18,
                    Math.Min(48, zone.ClientSize.Width),
                    48);
                ToolboxTheme.PaintTrashIcon(
                    e.Graphics,
                    iconBounds,
                    zone.Enabled
                        ? ToolboxTheme.Accent
                        : ToolboxTheme.Muted);
                using (var pen = new Pen(Color.FromArgb(108, 59, 43)))
                {
                    e.Graphics.DrawRectangle(
                        pen,
                        0,
                        0,
                        Math.Max(0, zone.ClientSize.Width - 1),
                        Math.Max(0, zone.ClientSize.Height - 1));
                }
            };
            layout.Controls.Add(zone, 0, 2);

            var label = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 96,
                Text = "拖到此处\n\n解除绑定\n仓库保留",
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = ToolboxTheme.Muted,
                BackColor = Color.Transparent,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.2F,
                    FontStyle.Bold),
                AllowDrop = true,
                AccessibleName = "垃圾桶说明",
            };
            zone.Controls.Add(label);

            var button = NewButton("移除所选", false);
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(0, 6, 0, 26);
            button.AccessibleName = "移除所选软件包";
            layout.Controls.Add(button, 0, 4);

            var toolTip = new ToolTip();
            toolTip.SetToolTip(
                zone,
                "拖入或点击移除所选绑定；本地仓库文件不会删除。即将执行前仍会确认。");
            toolTip.SetToolTip(label, toolTip.GetToolTip(zone));
            toolTip.SetToolTip(button, toolTip.GetToolTip(zone));
            zone.Click += delegate
            {
                if (button.Enabled)
                {
                    button.PerformClick();
                }
            };
            label.Click += delegate
            {
                if (button.Enabled)
                {
                    button.PerformClick();
                }
            };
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
            out DataGridView localPackages,
            out Button addLocal,
            out Label onlineStatus,
            out Button onlineLogin,
            out Button onlineRefresh,
            out Button fullOnline,
            out TextBox onlineSearch,
            out DataGridView onlinePackages,
            out ComboBox onlineVersion,
            out Button downloadOnline,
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
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(layout);

            Label headingSummary;
            var title = NewHeading(
                "资源仓库",
                "来源切换不会改变当前配置。",
                out headingSummary);
            layout.Controls.Add(title, 0, 0);

            var sourceSwitch = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = ToolboxTheme.Surface,
                Margin = new Padding(0, 3, 0, 5),
                Padding = new Padding(2),
            };
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 50F));
            sourceSwitch.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 50F));
            sourceSwitch.RowStyles.Add(
                new RowStyle(SizeType.Percent, 100F));
            layout.Controls.Add(sourceSwitch, 0, 1);
            localSource = NewButton("本地", true);
            localSource.Dock = DockStyle.Fill;
            localSource.Margin = new Padding(0, 0, 2, 0);
            sourceSwitch.Controls.Add(localSource, 0, 0);
            onlineSource = NewButton("在线", false);
            onlineSource.Dock = DockStyle.Fill;
            onlineSource.Margin = new Padding(2, 0, 0, 0);
            sourceSwitch.Controls.Add(onlineSource, 1, 0);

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
                out localPackages,
                out addLocal);
            onlineContent = BuildOnlineRepositoryPage(
                out onlineStatus,
                out onlineLogin,
                out onlineRefresh,
                out fullOnline,
                out onlineSearch,
                out onlinePackages,
                out onlineVersion,
                out downloadOnline,
                out importDownloaded);
            contentHost.Controls.Add(localContent);
            contentHost.Controls.Add(onlineContent);
            return root;
        }

        private Panel BuildLocalRepositoryPage(
            out TextBox search,
            out Label state,
            out Button refresh,
            out DataGridView grid,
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
                RowCount = 4,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            page.Controls.Add(layout);

            state = NewLabel(
                "本地仓库尚未读取。",
                8.2F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            state.Dock = DockStyle.Fill;
            state.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(state, 0, 0);

            var tools = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                BackColor = Color.Transparent,
            };
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tools.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116F));
            layout.Controls.Add(tools, 0, 1);
            search = NewTextBox("搜索名称或版本");
            search.Dock = DockStyle.Fill;
            search.Margin = new Padding(0, 4, 8, 6);
            tools.Controls.Add(search, 0, 0);
            refresh = NewButton("更新本地资源", false);
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0, 4, 0, 6);
            tools.Controls.Add(refresh, 1, 0);

            grid = NewGrid();
            grid.Columns.Add(NewTextColumn("Name", "资源", 150));
            grid.Columns.Add(NewTextColumn("Version", "版本", 84));
            grid.Columns.Add(NewTextColumn("State", "状态", 94));
            grid.Columns.Add(NewFillColumn("Compatibility", "兼容性"));
            layout.Controls.Add(grid, 0, 2);

            add = NewButton("添加所选精确版本到配置", true);
            add.Dock = DockStyle.Fill;
            add.Margin = new Padding(0, 8, 0, 0);
            layout.Controls.Add(add, 0, 3);
            return page;
        }

        private Panel BuildOnlineRepositoryPage(
            out Label state,
            out Button login,
            out Button refresh,
            out Button fullOnline,
            out TextBox search,
            out DataGridView grid,
            out ComboBox version,
            out Button download,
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
                RowCount = 5,
                BackColor = Color.Transparent,
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            page.Controls.Add(layout);

            state = NewLabel(
                "在线目录按需读取，不会自动下载。",
                8.2F,
                FontStyle.Regular,
                ToolboxTheme.Muted);
            state.Dock = DockStyle.Fill;
            state.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(state, 0, 0);

            var actions = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                BackColor = Color.Transparent,
            };
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104F));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124F));
            layout.Controls.Add(actions, 0, 1);
            login = NewButton("登录 Cockpit", false);
            login.Dock = DockStyle.Fill;
            login.Margin = new Padding(0, 4, 8, 6);
            actions.Controls.Add(login, 0, 0);
            refresh = NewButton("刷新目录", false);
            refresh.Dock = DockStyle.Fill;
            refresh.Margin = new Padding(0, 4, 8, 6);
            actions.Controls.Add(refresh, 1, 0);
            fullOnline = NewButton("完整在线仓库", false);
            fullOnline.Dock = DockStyle.Fill;
            fullOnline.Margin = new Padding(0, 4, 0, 6);
            actions.Controls.Add(fullOnline, 2, 0);

            search = NewTextBox("搜索在线目录");
            search.Dock = DockStyle.Fill;
            search.Margin = new Padding(0, 4, 0, 6);
            layout.Controls.Add(search, 0, 2);

            grid = NewGrid();
            grid.Columns.Add(NewFillColumn("Name", "在线资源"));
            grid.Columns.Add(NewTextColumn("Latest", "最新版本", 100));
            grid.Columns.Add(NewTextColumn("Type", "类型", 82));
            layout.Controls.Add(grid, 0, 3);

            var bottom = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 6, 0, 0),
            };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116F));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136F));
            layout.Controls.Add(bottom, 0, 4);
            version = NewComboBox();
            version.Dock = DockStyle.Fill;
            version.Margin = new Padding(0, 4, 8, 4);
            bottom.Controls.Add(version, 0, 0);
            download = NewButton("下载精确版本", true);
            download.Dock = DockStyle.Fill;
            download.Margin = new Padding(0, 4, 8, 4);
            bottom.Controls.Add(download, 1, 0);
            importDownloaded = NewButton("加入本地仓库", false);
            importDownloaded.Dock = DockStyle.Fill;
            importDownloaded.Margin = new Padding(0, 4, 0, 4);
            bottom.Controls.Add(importDownloaded, 2, 0);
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
            onlineSearchBox.TextChanged += delegate { PopulateOnlineGrid(); };
            localRefreshButton.Click += delegate { RequestLocalRepositoryRefresh(); };
            addLocalButton.Click += async delegate
            {
                await BindSelectedLocalAsync();
            };
            removePackageButton.Click += async delegate
            {
                await RemoveSelectedPackageAsync();
            };

            localGrid.SelectionChanged += delegate { UpdateControlState(); };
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
                    RebuildResourceSnapshot();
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
            packageGrid.MouseDown += ArmBoundPackageDrag;
            packageGrid.MouseMove += ContinueArmedDrag;
            packageGrid.MouseUp += CancelArmedDrag;
            WireAddDropTarget(addDropZone);
            WireAddDropTarget(addDropLabel);
            WireAddDropTarget(packageGrid);
            WireRemoveDropTarget(removeDropZone);
            WireRemoveDropTarget(removeDropLabel);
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
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(68, 47, 34);
                addDropLabel.Text =
                    "在线资源不能直接绑定：请先下载并加入本地仓库。";
                return;
            }
            if (draggedResource != null && CanPromptProfileActivation())
            {
                e.Effect = DragDropEffects.Copy;
                addDropZone.BackColor = Color.FromArgb(84, 67, 33);
                addDropLabel.Text =
                    "松开后先将所选配置设为当前；本次不会立即添加。";
                return;
            }
            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            if (decision.Code == ConfigurationWorkbenchDecisionCodes.OnlineOnly)
            {
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(68, 47, 34);
                addDropLabel.Text =
                    "在线资源不能直接绑定：请先下载并加入本地仓库。";
                return;
            }
            if (decision.Code ==
                ConfigurationWorkbenchDecisionCodes.ReplaceRequired)
            {
                e.Effect = DragDropEffects.None;
                addDropZone.BackColor = Color.FromArgb(84, 67, 33);
                addDropLabel.Text =
                    "同名其他版本已绑定：请先拖出旧版本，再拖入新版本。";
                return;
            }

            e.Effect = decision.Allowed
                ? DragDropEffects.Copy
                : DragDropEffects.None;
            addDropZone.BackColor = decision.Allowed
                ? Color.FromArgb(31, 83, 65)
                : ToolboxTheme.Surface;
            addDropLabel.Text = AddDecisionText(decision);
        }

        private void RemoveDropTargetDragEnter(object sender, DragEventArgs e)
        {
            var token = ReadDragToken(e.Data, BoundPackageDragFormat);
            if (ResolveCurrentResource(token) != null &&
                CanPromptProfileActivation())
            {
                e.Effect = DragDropEffects.Move;
                removeDropZone.BackColor = Color.FromArgb(84, 67, 33);
                removeDropLabel.Text =
                    "先设为当前\n再移除";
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
            removeDropLabel.Text = decision.Allowed
                ? "松开后确认\n移除绑定\n\n仓库文件保留"
                : "不能移除\n" + RemoveRailDecisionText(decision);
        }

        private void ArmLocalDrag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || operationRunning)
            {
                return;
            }
            var resource = ResourceAt(localGrid, e.Location);
            ArmResourceDrag(
                localGrid,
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
            if (!SelectedProfileIsActive())
            {
                PromptActivateSelectedProfile("添加软件包");
                return;
            }
            var targetProfile = selectedProfileName;
            var decision = ConfigurationWorkbenchPolicy.EvaluateAdd(
                interactionSnapshot,
                token);
            var resource = ResolveCurrentResource(token);
            if (decision.Code == ConfigurationWorkbenchDecisionCodes.OnlineOnly)
            {
                Report(
                    "在线资源不能直接加入配置；请先下载并明确“加入本地仓库”。",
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

        private async Task DownloadSelectedOnlineAsync()
        {
            var item = SelectedOnlineItem();
            var version = Clean(Convert.ToString(
                onlineVersionBox.SelectedItem));
            if (item == null || string.IsNullOrEmpty(version))
            {
                Report("请选择在线资源及一个精确版本。", false);
                return;
            }
            if (previewMode)
            {
                lastDownloadedItem = new CockpitDownloadItemResult
                {
                    Identifier = item.Identifier,
                    DisplayName = item.DisplayName,
                    Version = version,
                    Type = item.Type,
                    TargetFilePath = "preview://downloads/package.kop",
                    EmbeddedName = item.DisplayName,
                    Success = true,
                    FileExists = true,
                    HashVerified = true,
                    EmbeddedVersionVerified = true,
                };
                RebuildResourceSnapshot();
                Report(
                    "预览下载已模拟完成；未连接网络，也未创建文件。",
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

            var selection = new CockpitDownloadSelection
            {
                Identifier = item.Identifier,
                DisplayName = item.DisplayName,
                Version = version,
                Type = item.Type,
                FileName = OnlineFileName(item, version),
                Tags = item.Tags == null
                    ? new string[0]
                    : item.Tags.ToArray(),
            };
            onlineDownloadCancellation = new CancellationTokenSource();
            SetBusy(true, "正在由 Cockpit 下载并校验精确版本……");
            try
            {
                networkCallCount++;
                var cancellation = onlineDownloadCancellation;
                var result = await Task.Run(() =>
                    service.DownloadCockpitPackages(
                        new[] { selection },
                        null,
                        cancellation.Token));
                if (!CanUpdateUi())
                {
                    return;
                }
                lastDownloadedItem = result.Items.FirstOrDefault(itemResult =>
                    itemResult != null && itemResult.Success);
                RebuildResourceSnapshot();
                Report(
                    result.Success
                        ? "下载完成并已校验。请明确点击“加入本地仓库”。"
                        : result.Cancelled
                            ? "下载已取消；未自动加入本地仓库。"
                            : "下载失败；未加入本地仓库。",
                    result.Success);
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
            if (!IsKop(lastDownloadedItem.Type) &&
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
                        ? "当前配置已绑定"
                        : "所选配置已绑定");
                packageGrid.Rows[index].Tag = resource;
                RestoreSelection(packageGrid, index, resource, selectedId);
            }
        }

        private void PopulateLocalGrid()
        {
            var selectedId = SelectedResourceId(localGrid);
            var filter = Clean(localSearchBox.Text);
            localGrid.Rows.Clear();
            foreach (var resource in localResources
                .Where(item => string.IsNullOrEmpty(filter) ||
                    ContainsIgnoreCase(item.DisplayName, filter) ||
                    ContainsIgnoreCase(item.Identifier, filter) ||
                    ContainsIgnoreCase(item.Version, filter))
                .OrderBy(item => item.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(item => ParsedVersion(item.Version)))
            {
                var state = resource.HasError
                    ? "不可用"
                    : resource.IsBoundToActiveConfiguration
                        ? "已在配置"
                        : "本地可用";
                var compatibility = string.Join(
                    " · ",
                    new[]
                    {
                        resource.ControllerCompatibility,
                        resource.SimCompatibility,
                    }.Where(item => !string.IsNullOrEmpty(item)));
                var index = localGrid.Rows.Add(
                    resource.DisplayName,
                    resource.Version,
                    state,
                    compatibility);
                localGrid.Rows[index].Tag = resource;
                if (resource.IsBoundToActiveConfiguration)
                {
                    localGrid.Rows[index].DefaultCellStyle.BackColor =
                        Color.FromArgb(28, 78, 61);
                }
                RestoreSelection(localGrid, index, resource, selectedId);
            }
        }

        private void PopulateOnlineGrid()
        {
            var selectedIdentifier = SelectedOnlineItem() == null
                ? null
                : SelectedOnlineItem().Identifier;
            var filter = Clean(onlineSearchBox.Text);
            suppressOnlineEvents = true;
            onlineGrid.Rows.Clear();
            foreach (var item in onlineItems
                .Where(candidate => string.IsNullOrEmpty(filter) ||
                    ContainsIgnoreCase(candidate.DisplayName, filter) ||
                    ContainsIgnoreCase(candidate.Identifier, filter) ||
                    ContainsIgnoreCase(candidate.Version, filter) ||
                    ContainsIgnoreCase(candidate.Type, filter))
                .OrderBy(candidate => candidate.DisplayName,
                    StringComparer.OrdinalIgnoreCase))
            {
                var index = onlineGrid.Rows.Add(
                    string.IsNullOrWhiteSpace(item.DisplayName)
                        ? item.Identifier
                        : item.DisplayName,
                    FirstOnlineVersion(item),
                    item.Type);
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

            localResources = localRepositoryRecords
                .Select(record =>
                {
                    var copy = CloneRepositoryRecord(record);
                    copy.IsLoadedByActiveProfile = boundKeys.Contains(
                        PackageKey(copy.Name, copy.Version));
                    return ResourceCatalogItem.FromLocalRepository(copy);
                })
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
            deleteProfileButton.Text = isActive ? "不可删除" : "删除";
            switchProfileButton.Text = isActive
                ? "已是当前"
                : blockingProcessCount > 0
                    ? "关闭 Sim 后切换"
                    : "设为当前";
            localRefreshButton.Enabled = !operationRunning && !previewMode;
            localSearchBox.Enabled = !operationRunning;
            localGrid.Enabled = !operationRunning;
            packageGrid.Enabled = !operationRunning;
            addLocalButton.Enabled = environmentMutable &&
                profileValid &&
                SelectedGridResource(localGrid) != null;
            removePackageButton.Enabled = environmentMutable &&
                profileValid &&
                SelectedGridResource(packageGrid) != null;
            removeDropZone.Enabled = environmentMutable && profileValid;
            removeDropZone.Invalidate();
            addLocalButton.Text = AddButtonText(
                hasProfile,
                profileValid,
                isActive);
            removePackageButton.Text = RemoveButtonText(
                hasProfile,
                profileValid,
                isActive);

            onlineLoginButton.Enabled = !operationRunning &&
                !previewMode &&
                !onlineLoggedIn;
            onlineRefreshButton.Enabled = !operationRunning && !previewMode;
            fullOnlineButton.Enabled = !operationRunning && !previewMode;
            onlineSearchBox.Enabled = !operationRunning;
            onlineGrid.Enabled = !operationRunning;
            onlineVersionBox.Enabled = !operationRunning;
            onlineDownloadButton.Enabled = !operationRunning &&
                SelectedOnlineItem() != null &&
                onlineVersionBox.SelectedItem != null;
            importDownloadedButton.Enabled = !operationRunning &&
                lastDownloadedItem != null &&
                lastDownloadedItem.Success;
        }

        private string AddButtonText(
            bool hasProfile,
            bool profileValid,
            bool isActive)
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
            return isActive
                ? "添加所选精确版本到配置"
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
            ToolboxTheme.ApplyButton(localSourceButton, local);
            ToolboxTheme.ApplyButton(onlineSourceButton, !local);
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

        private void ResetDropHints()
        {
            if (SelectedProfile() == null)
            {
                addDropLabel.Text = "请先选择一个配置。";
                removeDropLabel.Text = "先选择配置\n再移除";
                return;
            }
            if (!SelectedProfileIsActive())
            {
                addDropLabel.Text = "非当前配置只读 · 请先设为当前再添加";
                removeDropLabel.Text = "非当前配置\n只读";
                return;
            }
            addDropLabel.Text =
                "将“本地资源”拖到此处或下方列表以加入配置";
            removeDropLabel.Text =
                "拖到此处\n\n解除绑定\n仓库保留";
        }

        private CockpitCatalogItem SelectedOnlineItem()
        {
            return onlineGrid.SelectedRows.Count == 0
                ? null
                : onlineGrid.SelectedRows[0].Tag as CockpitCatalogItem;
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
            return item == null ? string.Empty : item.FileName;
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
                case ConfigurationWorkbenchDecisionCodes.OnlineOnly:
                    return "在线资源必须先下载并加入本地仓库。";
                case ConfigurationWorkbenchDecisionCodes.AlreadyBound:
                    return "该精确版本已经在配置中。";
                case ConfigurationWorkbenchDecisionCodes.ReplaceRequired:
                    return "检测到其他版本；请先移除旧版本。";
                case ConfigurationWorkbenchDecisionCodes.Disabled:
                    return "当前状态不允许修改配置。";
                case ConfigurationWorkbenchDecisionCodes.LocalNotReady:
                    return "本地资源不可用或校验失败。";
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
                    identifier + "_" + version + ".kop";
            }
            return item;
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
                11.5F,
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
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = ToolboxTheme.Surface,
                ForeColor = ToolboxTheme.Text,
                Font = new Font(
                    "Microsoft YaHei UI",
                    8.5F,
                    FontStyle.Regular),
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
