# Handoff

Last updated: 2026-08-05

## Repository Snapshot

- Repository: `KIDCadillac/iiqworks-sim-toolbox`
- Current working branch: `codex/v2-icon-ui-polish`
- Frozen V1 branch: `codex/v1-freeze`
- Pre-freeze parent: `cac0cb2a2d6e9cc90a039af59ab7a6778aecca01`
- Frozen milestone file version: `1.12.1.0`
- Frozen V1 VC cleanup source baseline: `1.12.2.0`; local V1 installation was
  removed at the user's request.
- Last public stable release: `v1.10.0.0`
- V1 remains the functional-validation milestone. The V2 application shell,
  horizontal configuration workbench and separate fast-switch page are
  merged through PR #2. The isolated preview release/update pipeline is merged
  through PR #3 and public as `v1.13.0.0-preview.1`.

## Current Handoff: V2 1.14 Acceptance

### Current KDM report instance-list fix (included in this branch upload)

- Keep create-report instance transport as one
  `-target_instances=<id1;id2>` argument. The installed vendor help explicitly
  defines semicolon separation for this option.
- Never restore `-instance_identifiers=<id>`: KUKA.DeviceManager `1.3.0.4708`
  attempts to convert that value directly to `System.String[]` and rejects a
  normal single GUID.
- The fake-CLI process test requires two synthetic IDs in one option and
  rejects the obsolete name. Release build is clean, the workbench probe is
  stable across five runs and the full deterministic suite is `136/136`.
- The user-authorized silent replacement completed without launching the GUI.
  Active SHA-256 is
  `827EBC136B813FA06FC32182E18395F6B296D7335A1BD5EF588B353104DA831E`;
  installed KDM fake-CLI, workbench and shell probes pass. The rollback copy is
  `IiqWorksToolbox-V2-Preview.before-kdmc-target-instances.20260805-140912.exe`.
- No controller or report action occurred during verification. This GitHub
  upload is source/PR only: no tag, Release or update-manifest change. The next
  step is one user-driven report retry with only the sanitized result recorded.

### Current online queue shortcut (included in this branch upload)

- In `ConfigurationWorkbenchPanel`, keep the compact queue button immediately
  after direct download and before KOP import. It must preserve each selected
  row's exact version and forward selections through
  `QueueWorkbenchOnlineDownloads` to the single queue owned by
  `OnlineRepositoryPanel`.
- Do not add another queue collection to the workbench. Keep central validation,
  cloning and identifier-plus-version deduplication in
  `OnlineRepositoryPanel.EnqueueSelections`.
- Workbench probe fields `onlineQueueButtonAdjacent` and
  `onlineMultiSelectQueue` are required. Current Release build is clean and the
  deterministic suite is `136/136`.
- The queue shortcut is included in the active local V2. No GUI was launched.
  This GitHub upload changes only the source branch/PR; it does not publish a
  Release or alter either update manifest.

### Current UI layout polish (packaged, not installed or published)

- Resume from the compact navigation summary and responsive layouts in
  `ToolboxNavigationRail.cs`, `PathSettingsPanel.cs`,
  `DeviceManagerPanel.cs`, `ConfigurationWorkbenchPanel.cs` and
  `OnlineRepositoryPanel.cs`. Do not restore absolute-position text in the
  lower-left summary or DeviceManager header.
- `--self-test-v2-shell` now asserts navigation context geometry, settings
  label geometry and DeviceManager report-action visibility at minimum size.
  `--minimum-window --screenshot ...` is a hidden offscreen QA path and must
  remain outside the normal single-instance GUI gate.
- Before/after evidence for all seven main states and three dialogs is local-
  only under `local-analysis/session-context/iiqworks-v2-ui-overlap-audit-20260804`
  in the private engineering workspace.
  Do not commit these screenshots because they contain local machine state.
- Release build is clean; source suite is `135/135`; packaged V2 shell and
  workbench probes pass. ZIP is `330095` bytes with SHA-256
  `876D99017A9F1BAC83666D154BE078B48BFECD6153A1340D31EDC82837CF815E`.
- At that validation point, the user's open installed V2 was deliberately left
  untouched; it was later replaced only after explicit authorization. Do not
  terminate or foreground a user process. No Release or manifest change belongs
  to this source upload.

### Current single-instance startup fix (not published)

- Enforce single-instance only for normal GUI launches. The first V2 process
  owns the session-local mutex and activation listener; later launches signal
  it and exit before a second `MainForm` is created.
- Keep the private window-property lookup plus activation event. The direct
  path grants foreground permission, restores only minimized windows and brings
  the exact tagged V2 window forward; the event path covers startup races.
- Do not use process-name/title matching and do not apply the GUI mutex to
  screenshots, self-tests, updater commands or other command-line probes.
- The cross-process probe proves one primary, one rejected secondary, exactly
  one activation callback and successful ownership after primary disposal. It
  runs without creating a visible form. Full suite is `135/135`.
- Active V2 is `841216` bytes with SHA-256
  `43A61B06ECF2E01127E331B89460B895517FD1DC7A9B2F65492B59C2C088F11C`.
  Local ZIP is `328808` bytes with SHA-256
  `6B5D9F3283B9B2F6DC07877831316E35A551213AA8FEA97BA3045A539F307FEB`.
- Next user acceptance: launch V2, minimize it, click the same shortcut again
  and confirm the original window restores with only one V2 GUI process.
- Source is uncommitted/unpushed; no release or update manifest changed. V1 is
  out of scope.

### Current KDM report fix (not published)

- Official installed `kdmc.exe -reporting ... -help` output proves every report
  option uses a single `name=value` argument. Keep show/create/download report
  storage, instance identifiers, destination, report names, address, username,
  password and timeout in that form; never restore the old split-token builder.
- Preserve the password exactly, including leading/trailing whitespace, while
  keeping it out of output and audit logs. Storage/instance/path/name values may
  be trimmed at their normal UI boundary.
- Create-report must fail locally before child-process launch when Storage ID,
  selected instance or destination is absent. Download-report must do the same
  for report names or destination. Do not create a destination folder before
  these field checks pass.
- The compiled fake-CLI regression exercises all three reporting operations
  across a real Windows process boundary and proves blank Storage ID invokes no
  child process. Source suite is `134/134`; installed regression and existing
  device-selection/workbench probes pass with no real controller/report action.
- Active V2 is `841216` bytes with SHA-256
  `43A61B06ECF2E01127E331B89460B895517FD1DC7A9B2F65492B59C2C088F11C`.
  Local ZIP is `328808` bytes with SHA-256
  `6B5D9F3283B9B2F6DC07877831316E35A551213AA8FEA97BA3045A539F307FEB`.
- The next gate is one user-authorized real report-list/create/download check
  against the already selected Controller Manager instance. Record only the
  sanitized outcome; do not store credentials, addresses or instance IDs.
- Source is uncommitted/unpushed; no release or update manifest changed. V1 is
  not part of this fix.

### Current direct-online candidate (not published)

- Both workbench sources expose the same bilingual type filters, an explicit
  exact-version selector and a compact description card. Local descriptions
  come only from official Cockpit caches already on disk; keep local browsing
  independent of Cockpit service/network availability.
- Online KOP drag is now one guarded user workflow: exact-version download,
  file validation, central-repository import, prerequisite plan, themed
  confirmation and profile bind/install. Reuse an already-local exact version
  instead of redownloading it. Keep non-KOP resources download-only.
- The online table is genuinely multi-select. Ctrl/Shift-selected rows are
  batch-downloaded at their individually selected exact versions, followed by
  a local-catalog refresh. Do not restore the old download-then-manual-import
  gate or silently substitute the latest version.
- If the operator cancels installation, or a later import/install step fails,
  retain any verified downloaded/imported artifact so the operation can be
  retried; never pretend that the whole chain was rolled back.
- Source and installed `--self-test-v2-workbench` probes cover direct online
  preview, two-row multi-download preview, bilingual filters, exact versions,
  descriptions and offline local-cache enrichment with `0` network calls and
  `0` mutations. Release build is `0/0`; full suite is `133/133`.
- Active V2 path:
  `%LOCALAPPDATA%\Programs\IiqWorksToolbox-V2-Preview\IiqWorksToolbox-V2-Preview.exe`.
  Size is `841216` bytes; SHA-256 is
  `43A61B06ECF2E01127E331B89460B895517FD1DC7A9B2F65492B59C2C088F11C`.
- Local handoff ZIP:
  `dist/IiqWorksToolbox-V2-Preview-1.14.0.0.zip`, `328808` bytes, SHA-256
  `6B5D9F3283B9B2F6DC07877831316E35A551213AA8FEA97BA3045A539F307FEB`.
- This slice is included in the current source-branch upload. Do not publish,
  tag or alter update manifests without a new explicit user request. V1 remains
  out of scope.

### Local icon-first candidate (not published)

- Visible navigation has five routes: `配置切换`, `配置管理`, `诊断中心`,
  `许可证`, `设置`. Do not restore the standalone repository route.
- `配置管理` owns both compact local/online sources. The selector uses equal
  horizontal icon-plus-text buttons labeled `本地` and `在线`. Its online
  catalog includes all official resource classes; non-KOP files download to
  Cockpit Downloads but cannot be imported into a KOP configuration.
- The local source now independently scans every installed Cockpit `Downloads`
  tree and merges it with the central `OptionPackages` KOP repository. Keep
  this read strictly offline: do not start Cockpit or query REST merely to show
  local files.
- Keep local resources grouped by type + identifier with one exact-version
  selector. The type filter must expose every canonical resource class and the
  File Explorer icon must resolve the selected local path. Only records marked
  as verified central KOPs may enter the drag/install lifecycle; non-KOP files
  and downloaded-only KOPs remain view-only.
- The hidden full online manager remains reachable from the queue icon as a
  configuration subview and retains exact-version batch queue, progress and
  cancellation.
- Routine controls and grid actions remain icon-only, but source selection must
  remain icon plus visible text. Keep tooltips and accessibility names. Use the
  installed Windows `Segoe MDL2 Assets` glyph library instead of hand-drawn
  line icons.
- Keep the default client size at `1500 x 960`. Do not replace the original
  orange/white-gear desktop icon; the main title bar intentionally uses its
  own reduced version of the same orange-center gear for clear 16 px display.
- Do not add `WS_THICKFRAME` to the borderless main form: it paints a bright
  native strip. `WM_NCHITTEST` alone changes the hit/cursor but does not start
  resizing on this machine. Keep the custom capture-based resize loop, its
  eight-zone DPI hit test and the registered title/header drag surfaces.
- Keep header widths responsive (`1500 x 960` default and `1160 x 680`
  minimum). Preserve the wider quick-switch columns, dark workbench selectors,
  full online type column and overflow-only dialog scrollbar behavior.
- Current verification is Release `0` errors, probes green and `133/133`
  deterministic tests. Offscreen renders are under local `artifacts/ui-review`
  and are not release assets.
- The candidate is installed at the existing V2 Preview target and the existing
  desktop V2 shortcut resolves to it. Installed EXE SHA-256 is
  `43A61B06ECF2E01127E331B89460B895517FD1DC7A9B2F65492B59C2C088F11C`;
  installed workbench and shell probes pass.
- Current real read-only local snapshot: `82` exact versions, `72` verified
  installable KOPs, and Application/KOP/OS types. Release build and all
  `133/133` tests pass; installed/source local-page renders hash-identically.
- V1 install files/shortcuts and old V2 test binaries were sent to the Recycle
  Bin. Shared settings, logs and backups were preserved; the previous active
  V2 executable has one verified rollback backup.
- A local package/manifest was produced for installation, but source remains
  uncommitted and unpushed. No tag, GitHub Release or public manifest changed.
  The next external step requires an explicit user request.

### Published Latest: `1.14.0.0`

- The V2 UI candidate is implemented and locally verified: Release build
  `0/0`, deterministic suite `133/133`, offscreen visual audit P0/P1 `0`, and
  Preview ZIP config install/uninstall plus EXE+config update/rollback smoke
  passed.
- Package/install/update now validate and move the EXE and `.exe.config` as one
  pair, including paired rollback. The startup DPI compatibility call is
  required for the immutable public `1.13` updater's first EXE-only upgrade.
- Source PR #5 and the post-merge `main` CI are green. The draft asset was
  downloaded back, verified, smoke-tested, then published with `draft=false`,
  `prerelease=false` and GitHub Latest enabled.
- Public Release: `https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases/tag/v1.14.0.0`.
- Public ZIP: `IiqWorksToolbox-V2-Preview-1.14.0.0.zip`, `295055` bytes,
  SHA-256 `815A045B900108AFA8DD928ED56744F0DD1ED6EAF6286D532775D70B79C8FFC1`.
- Manifest PR #6 is merged. Public Raw GitHub returns the verified `1.14.0.0`
  metadata on channel `preview`; `update/latest.json` remains byte-identical.
- The real public `1.13.0.0` executable reported `latestVersion=1.14.0.0`,
  `updateAvailable=true`, `channel=preview`, then downloaded and validated the
  exact public ZIP in an isolated cache. The public `1.14.0.0` executable
  reported `updateAvailable=false`.
- Do not launch the real installed application, Sim or Cockpit for these gates;
  the release and updater checks are fully isolated and command-line driven.

### Previous 1.13 preview record

- Public release:
  `https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases/tag/v1.13.0.0-preview.1`.
- Public ZIP: `IiqWorksToolbox-V2-Preview-1.13.0.0.zip`, `287722` bytes,
  SHA-256 `245C3F1BB62FFCE17ACCDFD1AE496A22A7A451937BE225D4993C7B52BF5E8750`.
- The draft asset was downloaded again and passed GitHub digest/size,
  `SHA256SUMS.txt`, internal identity and final ZIP isolation smoke before the
  release was made public.
- The `1.13` metadata was superseded by the verified `1.14` public asset.
  `update/latest.json` remains byte-for-byte unchanged for V1.
- The V2 updater is fail-closed on channel/product mismatch and writes only to
  the preview cache/install roots. Its apply script does not invoke V1
  `Install.ps1`; it also carries the download-time executable hash into apply
  and restores only the current update's hash-verified unique backup. Package
  EXE file version must also exactly match the manifest version.
- Publication baseline: Release `0/0`, full suite `129/129`, GitHub CI green,
  V1 smoke passed,
  the updater consumed the real V2 ZIP, forced post-replacement rollback passed,
  and synthetic V1 assets remained hash-identical.
- Remaining release work is user/colleague visual acceptance only; the public
  cross-version discovery and download validation are complete.
- No GUI automation or real Sim/Cockpit/controller/process mutation is needed
  for publication validation.

## Context Reset Contract

Resume only from `PROJECT_STATE.md`, this file, `TODO.md` and `DECISIONS.md`.
Do not reload old chats, screenshots, broad logs or generated directories.

## Freeze Checkpoint

- Release build is `0` warnings / `0` errors.
- Deterministic tests are `81/81`.
- The `1.12.1.0` portable package completed an isolated install/uninstall smoke
  while another installed toolbox instance remained open.
- The uninstall fix is scoped to the explicit install root; a normal uninstall
  remains fail-closed when a matching target process cannot be inspected.
- The stable update manifest is locally corrected to the actual public
  `v1.10.0.0` asset. Candidate release generation writes only to `dist/`.
- No real VC process, Cockpit session, controller, license state or current
  toolbox installation was modified during the freeze verification.

## Post-freeze VC Hotfix Checkpoint

- Root cause: the old stop allowlist recognized only iiQWorks.Sim roots, while
  the UI promised cleanup of residual VC Engine generally. Legitimate
  KUKA.Sim and standalone Visual Components Engine paths were therefore
  rejected before `Kill()`.
- `1.12.2.0` extends the exact-path allowlist only to top-level official
  iiQWorks.Sim, KUKA.Sim and Visual Components product directories under
  Program Files. Exact name, selected PID, owner, session and start-time checks
  remain mandatory.
- A separately observed VC entry had no execution threads and was already
  terminated. Such process objects are now excluded from both cleanup targets
  and configuration blockers instead of repeatedly offering an impossible
  second kill.
- Elevated-helper failures now use stable non-sensitive categories and the UI
  keeps the explanation through the status refresh.
- Final local verification: Release `0/0`, tests `82/82`, policy `14/14`, final
  build/install hash match, shortcut match and installed hidden smoke success.
- No real process was stopped. The hotfix is uncommitted and not public.

## V2 Shell Checkpoint

- Six semantic top-level routes now drive a persistent left navigation rail:
  configuration management, configuration switching, repository, diagnostics,
  licensing and settings.
- Local and online repositories are two sources under the repository route.
- The original six V1 page implementations remain hosted behind a headerless
  tab control. Later V2 pages rehost proven controls without changing the
  object-identity routing rule.
- `WorkspaceContext` is a detached read-only snapshot; it does not expose live
  service, path, status, profile or package objects.
- License selection still passes through the existing warning guard. Online
  preview navigation is forced offline, while normal user navigation retains
  the original refresh behavior.
- Final local verification: Release `0/0`, tests `86/86`, V2 probe success and
  six complete offscreen page renders with correct route highlighting.
- No commit, push, tag, release or real business mutation was made.
- After verification, the user requested a separate desktop test copy. The
  existing V1 shortcut target is unchanged and is now labelled `V1`; a second
  `V2 预览` shortcut targets a copied executable under the separate
  `%LOCALAPPDATA%\Programs\IiqWorksToolbox-V2-Preview` root. The installed V2
  copy passed all `13` offline shell invariants.
- This is executable separation, not a sandbox: V1 and V2 still point to the
  same real iiQWorks.Sim/Cockpit resources and toolbox settings. Do not perform
  write operations from both programs at the same time.

## V2 Horizontal Workbench Checkpoint

- The configuration route is a 44/56 horizontal workbench: profiles and bound
  packages on the left, one local/online resource catalog on the right.
- Only a local, valid, exact-version KOP can be dragged into the current
  profile. Online items must complete download, explicit repository import and
  local refresh first.
- Non-current profiles are read-only, the current profile cannot be deleted,
  and version replacement is deliberately two-step: remove, refresh, add.
- Drag tokens are bound to the selected profile, workbench generation and
  exact package checksum. Profile/refresh changes invalidate stale drags.
- Repository import and profile binding are separate service calls with
  embedded-name, version and SHA-256 validation. The legacy repository page is
  read-only in V2 so it cannot bypass this lifecycle.
- Failed repository refresh preserves the last successful local snapshot.
  Sim-version switching, navigation and user-close are blocked while a
  workbench operation is active.
- Final local verification: Release `0/0`, tests `99/99`, shell/workbench probes
  passed, normal and minimum-size renders passed, and preview probes made zero
  network calls and zero mutations.
- The separate desktop V2 preview was replaced with the verified executable:
  size `632320` bytes, SHA-256
  `014502F5C3FC2193B131F497694F8572055EB4EF8014D6FB34CE69B51031137B`.
  Its previous preview executable remains beside it for rollback.
- The V1 executable and shortcut target remain unchanged; its SHA-256 is
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, release or public update-manifest change was made.

## V2 Configuration Switch Checkpoint

- `配置切换` is a separate semantic route for whole-profile switching.
- It is now the first navigation item and the default V2 startup page;
  `配置管理` occupies the next row.
- It rehosts the proven V1 profile grid and one-click switch action, including
  current/available state, package summary, location shortcut, selected-profile
  package list, profile CRUD and `恢复上一次`.
- Package install/remove controls are hidden on the switch page. The
  `编辑配置内容` action returns to the horizontal workbench so resource writes
  cannot bypass its download/import/bind/remove lifecycle; the selected profile
  is preserved across that navigation.
- The original profile-switch service and Sim/VC blocker checks were not
  rewritten. Workbench busy state prevents navigation into the switch page
  during a resource operation.
- Final verification: Release `0/0`, tests `100/100`, installed shell/workbench/
  switch-preview probes all exited `0`, and the sanitized switch-page render
  passed.
- Installed V2 preview size is `638976` bytes and SHA-256 is
  `E9C998CACA7162B0A794E856DCF21C8CFB9BBD2CA31599D56E6BE9876545127D`.
  The prior workbench-only V2 build is retained as
  `IiqWorksToolbox-V2-Preview.before-quick-switch.exe`.
  The build immediately before the startup-page reorder is retained as
  `IiqWorksToolbox-V2-Preview.before-switch-home.exe`.
- V1 remains unchanged with SHA-256
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, release or update-manifest change was made.

## V2 Dependency and Progress Handoff

- `KopInstallPlanner` owns all prerequisite resolution. Preserve its safety
  rules: only supported `Option` dependencies with
  `IgnoreDependencyInSimOptionManagement != true`; platform `Application`
  dependencies are compatibility only.
- Keep dependency installation topological and deterministic. Choose the
  highest compatible local version, skip an already compatible profile entry,
  and reject missing packages, invalid ranges, cycles and conflicting installed
  versions. Do not add implicit upgrade/downgrade behavior.
- Keep the performance boundary: resolve only the target/dependency package
  directories, submit one ordered `InstallIntoSim` batch and validate each
  source SHA-256 plus the final profile read-back. Do not restore the old
  whole-repository scan on each add.
- Cockpit exposes no proven install percentage stream. Keep the install phase
  indeterminate and use numeric progress only for local preparation and
  deterministic read-back verification.
- Release build is `0/0`; the full deterministic suite is `119/119`; portable
  install/uninstall smoke and the final horizontal workbench render passed.
- The new candidate is already staged as
  `IiqWorksToolbox-V2-Preview.pending.exe`, size `697344`, SHA-256
  `41E02240CF93D70B333649F1EBAFC48545693618EB76F5094F1B412C0A927894`.
  Do not rebuild it before deployment unless source changes.
- Deployment stopped because the current V2 tool and real iiQWorks.Sim were
  open. After the user closes both, verify the exact processes are gone; do not
  terminate them automatically. Back up the active V2 executable, replace it
  from the pending file, verify the hash, then run installed shell/workbench/
  planning/progress probes.
- For the live prerequisite acceptance, preserve the current profile name
  first, create and switch to a disposable empty profile, install
  `iiQKA.EthernetKRL 6.1.0.32`, and verify
  `iiQKA.CommonApplicationMessage 1.1.2.6` appears before it. Then remove the
  root and prerequisite, switch back to the preserved profile and recoverably
  delete the disposable profile. Stop and report if any step differs; never
  retry a write implicitly.
- V1 must remain untouched. No commit, push, release or stable update-manifest
  action belongs to this deployment/acceptance slice.

## V2 Profile Package Action Checkpoint

- The reported install failure was an interaction dead end, not a relaxation
  candidate: Cockpit only writes the current profile, but the non-current
  profile's `set current first` add/remove buttons were disabled.
- A successful create/clone/rename now reselects its result while preserving
  the current-profile boundary. A valid non-current target exposes an
  actionable switch-first button/drop state; switching does not implicitly
  perform the pending package mutation.
- Workbench confirmations and information prompts use
  `ToolboxMessageDialog`. Cancel owns initial focus and Enter/Escape/close;
  profile deletion also requires an explicit destructive click.
- Clone/rename/delete receive the exact workbench profile name instead of
  relying on the hidden legacy grid. Visible drop labels share their parent's
  drop events.
- Removal rereads the active profile after confirmation and before its first
  backup/write. If the target changed, it fails closed without mutation.
- Final verification: Release `0/0`, tests `104/104`, installed workbench and
  shell probes exited `0`, and the installed inactive-profile/dialog renders
  passed visual review.
- Installed V2 preview size is `645120` bytes and SHA-256 is
  `727E13AAE6201C80FF5F3DBBA83648F8C7B1917BA510F9E68F5E9EDA143AE8FD`.
  The prior copy is retained as
  `IiqWorksToolbox-V2-Preview.before-profile-package-actions.exe`.
- V1 remains unchanged with SHA-256
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, release or update-manifest change was made.

## Frozen Identity

- Source commit: `df05fd0501d013d084f27750bd7366df47d7b522`
- Local milestone tag: `v1-milestone-1.12.1.0`
- EXE SHA-256:
  `701043798A09690631463B416FB09B443541E72744343C3B91C9B9AEE4E1E77B`
- ZIP size: `228662` bytes
- ZIP SHA-256:
  `DDA87FB4CB71148591DA9521FC098DBDDCDB20CA921CEC5B7C79A075498FFAE6`
- The clean-commit release pass repeated the `0/0` build, `81/81` tests and
  complete isolated install/uninstall smoke.
- The branch and milestone tag are local only. Stable `v1.12.1.0` and GitHub
  release publication remain separate reviewed actions.

## Next Development Slice

Stop development at this checkpoint. The real service-level V2 acceptance has
already passed, including hidden Cockpit service startup and the complete
disposable-profile CRUD loop. The next bounded action is only desktop
presentation acceptance:

1. Keep V1 and iiQWorks.Sim closed, then open desktop
   `iiQWorks 插件工具箱 V2`.
2. Create one disposable profile and confirm it becomes visibly selected only
   after refresh, without a false switch failure or structure error.
3. Switch it to current and confirm the visible current marker/top status
   updates after refresh. Cancel one styled package confirmation to verify
   zero changes.
4. Delete the disposable profile after switching back. Record only the exact
   visible status text if selection or the current marker remains stale.
5. Separately launch iiQWorks.Sim once with the restored
   `pipeline-simulator` profile. If startup still stalls, record the exact
   visible stage before any new profile mutation.

The VC user gate and KDM authentication remain separate tasks. Do not resume
either automatically. Do not publish or implement implicit version replacement
as part of acceptance.

## V2 Profile Schema Recovery Handoff

- Vendor schema is fixed root `OptionProfileConfiguration`; the profile/file
  identity lives in the direct `<Name>` child. Do not use the profile name as
  the XML root.
- `New_Profile.profile` is already isolated. Do not restore either malformed
  backup because both omit the required direct `<Name>`.
- Active `pipeline-simulator` and all five live profiles pass strict read-only
  validation. The installed V2 smoke reports zero profile errors and blockers.
- Release build is `0/0`; focused recovery tests are `12/12`; the full suite is
  now `111/111`.
- Installed V2 SHA-256 is
  `3DCF36634AC7F7BF749ED0323C8CFA62F55836D5B52072D05A401D10E35FA56A`;
  rollback copy is
  `IiqWorksToolbox-V2-Preview.before-crud-cockpit-fix.20260803-142354.exe`.
- A real disposable profile was created, switched, given
  `RAP.TeachTabProbe 1.0.0.77`, verified, stripped, switched away from and
  deleted. Cockpit was not open; the toolbox started only its hidden KUKA
  background service. The active profile and original five-profile set were
  restored.
- V1 was not changed. Nothing was committed, pushed or published.

## V2 CRUD and Cockpit Service Handoff

- Do not restore synchronous checks of `activeProfileName` after a switch.
  `ProfileRefreshSequencer` owns one pending selection/switch and only an
  equal-or-newer applied refresh ticket may complete it.
- Keep profile mutation controls locked while that pending action exists. A
  failed read leaves the action pending so a manual refresh can confirm the
  completed write without submitting it again.
- KOP import, bind and install must pass
  `EnsureCockpitBackgroundService` before POST. `PostCockpit` repeats this gate
  as the final defense and bypasses the system proxy for the loopback request.
- Dry-run must remain before the readiness gate. It must never start a process,
  access the live network or write a profile.
- Only the verified `Kuka.Cockpit.Service.exe` may start, hidden and without a
  shell/window. Do not start `Kuka.Cockpit.exe` for local repository/profile
  writes.
- The installed V2 executable is `662528` bytes with SHA-256
  `3DCF36634AC7F7BF749ED0323C8CFA62F55836D5B52072D05A401D10E35FA56A`.

## V2 Architecture Guardrails

- Keep .NET Framework 4.8 and WinForms for this migration.
- Do not rewrite tested business services while changing navigation.
- Introduce an immutable workspace snapshot before allowing asynchronous tasks
  and Sim-version switching to coexist.
- Configuration Profile, license state and KDM targets are not generic
  repository resources.
- Keep download, central-repository import and profile binding as three explicit
  lifecycle stages.
- Keep configuration on the left and the unified local/online catalog on the
  right; source selection is a catalog filter, not another page.
- Keep fast whole-profile switching as a separate route and keep package
  writers out of that page.
- Never run V1 and V2 write implementations against the same target.

## Remaining Release Gates

- User-confirmed real VC stop of a genuinely active residual Engine after
  saving the project.
- Logged-in small Cockpit batch with truthful file/hash/version validation.
- Review/CI on the freeze branch, merge to main, publish the exact release
  asset, verify it after downloading, then update the stable manifest.
- KDM authentication/realtime/report work is not required to preserve the V1
  milestone, but must remain visibly disabled and documented as incomplete.

## Do Not Redo

- ARP/NIC/subnet KDM discovery.
- Sim 1.2/1.3 profile isolation and exact version detection.
- Cockpit official cache parsing or official download lifecycle.
- License cache allowlist, warning and redaction boundaries.
- VC exact-name/path/SID/session/start-time termination checks.
- V1 page redesign during the first V2 shell slice.
- The six V2 route IDs, left navigation shell and detached
  `WorkspaceContext`.
- The horizontal configuration workbench, immutable `ResourceCatalogItem`,
  generation-bound drag tokens and split import/bind service boundary.
- The separate configuration-switch page and its reused V1 row-switch action.

## Current Handoff: Installed Dependency Flow and KDM Credentials

- Desktop `iiQWorks 插件工具箱 V2` now targets the installed `702976`-byte
  build with SHA-256
  `156953030A30D267CA48835C880DE64724B1B89CC7EA4CAFD98F0A36ECC7E299`.
  Roll back only to
  `IiqWorksToolbox-V2-Preview.before-kdm-auth-flow.20260803-163952.exe` if this
  exact build fails. V1 was not changed.
- Do not repeat the service-level dependency CRUD acceptance. It already
  created a disposable profile, installed the prerequisite and target in the
  correct order, verified both, removed both, restored the original active
  profile and deleted the disposable profile. Cockpit's desktop UI remained
  closed and cleanup completed.
- Keep the KDM interaction order as:
  `registered host -> explicit instance -> typed/candidate username -> password
  -> validate and read users`. Do not restore the old unauthenticated-list-first
  gate; the local KDM rejects it and that creates a UI deadlock.
- Localized role labels such as `管理员` and `操作人员`, and title-cased labels
  such as `Administrator`, are not CLI usernames. In group-identity mode the
  exact official login names are lowercase: `operator`, `user`, `expert`,
  `safety-maintenance-technician`, `administrator`, `it-configurator` and
  `identity-manager`. Individual-identity installations still require manual
  entry and must not auto-select a group identity.
- The authenticated user query must bind the address from the selected
  instance, use combined CLI options, keep raw KDM output out of UI/smoke/audit
  data, and clear the command connection's password in `finally`.
- The next smallest user gate is local only: open V2 Diagnostics, read an
  instance, enter the real site username/password without sharing it in chat,
  and click `验证并读取用户`. Record only success/failure category and user
  count. If it succeeds, verify one realtime read; report creation/download is
  still a separate bounded task.
- Verification baseline: Release `0/0`, tests `119/119`, all six installed V2
  offline probes passed, local controller query returned six valid bound
  instances, and the unauthenticated user query failed as expected without
  timing out or exposing raw output.
- Nothing in this slice was committed, pushed, tagged, published or added to
  the stable update manifest.

## Current Handoff: Installed KDM Group-Identity Fix

- Active V2 is `702976` bytes with SHA-256
  `84085B1CCB085D978F84753D5E06C25013D0043DE5188E6BFA127D79F8606D51`;
  rollback copy is
  `IiqWorksToolbox-V2-Preview.before-kdm-group-users.20260803-171151.exe`.
- For the current group-user Controller Manager setup, select
  `administrator` for the displayed `管理员` role. Do not use
  `Administrator`, the Chinese label, or a Cockpit online account/email.
- The password is the controller's real group-identity password. There is no
  assumed public/default password, and the toolbox must not guess one. Enter
  it only in the local V2 window.
- If the exact lowercase name plus the known password still fails, stop
  repeated attempts and distinguish invalid credentials from a throttled or
  locked login. Password recovery belongs to Controller Manager's Identity
  Manager flow and is a separate user-authorized task.
- Verification baseline is Release `0/0`, focused `4/4`, full suite `119/119`,
  six installed probes passed and the diagnostics page passed visual review.
- Nothing was committed, pushed, tagged, published or added to the stable
  update manifest.

## Current Handoff: Installed V2 KDM Auth/Permission Separation

- The user closed V2 normally and explicitly authorized replacement. Active V2
  size is `708608` bytes; SHA-256 is
  `31042BD7CFF1A5A493576866046527A80006C3A5726CED698326F685A6CD7B08`.
- Rollback copy is
  `IiqWorksToolbox-V2-Preview.before-kdm-auth-separation.20260803-174644.exe`.
- Keep login validation separate from user enumeration:
  `getrealtimeinstance` authenticates the connection; `users show` is a
  best-effort follow-up whose permission failure must not clear the successful
  login binding.
- Keep the exact lowercase group candidates, editable individual username and
  memory-only password. The button is now `验证登录`.
- Internal process transport is proven with a compiled fake KDM and complex
  synthetic password. Real controller credentials were not available and must
  still be entered locally by the user after deployment.
- Baseline: Release `0/0`, focused `4/4`, full suite `120/120`, six offline V2
  probes passed before and after installation. No GUI automation may be used
  for the next acceptance.
- Colleague-test package
  `iiQWorks-Sim-Toolbox-V2-Preview-20260803-175439.zip` passed isolated
  install/uninstall smoke; size `298691`, SHA-256
  `D29882BEBA28ABBEDDCAEFF01A81ABE388B22C6F9C7560A7F9177109670C98A4`.
- V1 is frozen and out of scope. Do not update or publish it.
