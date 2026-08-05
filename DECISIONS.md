# Decisions

Last updated: 2026-08-05

## Active Technical Decisions

### Responsive text and workspace summaries

- Build the lower-left current-configuration summary with nested table layout,
  one existing system-library folder icon and three short metadata lines.
  Keep status in the header and remove redundant “workspace” prose.
  - Reason: this component repeats on every page and must remain scannable at
    the fixed rail width without overlapping or hiding the active profile.
- At minimum window size, preserve actionable controls before large log/output
  regions. DeviceManager may reduce header/connection row heights, but report
  list/create/download/clear actions must remain visible.
- Shorten redundant field labels (`Sim 安装目录`, `Cockpit <version> 服务`) and
  stale instructional copy before relying on wrapping. Use single-line
  ellipsis only for paths, identifiers and status output where full content is
  still available through the underlying control.
- Keep a deterministic offscreen `--minimum-window` screenshot mode and shell
  geometry probes for every responsive layout change. It must not participate
  in normal GUI single-instance activation or touch the user's visible window.

### V2 icon-first configuration surface

- Remove `repository` from visible top-level navigation while retaining its
  semantic ID only as a compatibility redirect into configuration management.
  - Reason: repository provenance is part of editing a configuration, not a
    separate user task.
- Use compact icon-only geometry for routine commands. Use equal-width
  icon-plus-text segmented buttons for the two repository sources so `本地` and
  `在线` remain immediately distinguishable without hovering.
- Keep direct download and add-to-queue as adjacent but separate actions in the
  online exact-version row. The queue action forwards all selected families and
  their current exact versions into the existing batch manager; it must not
  start a download or maintain a second queue.
  - Reason: operators need to choose between immediate execution and composing
    a larger batch without losing multi-selection or version intent.
- Source all routine glyphs from the Windows `Segoe MDL2 Assets` icon library;
  do not return to individually hand-drawn line icons. Keep selected and
  unselected source states at identical dimensions and 1 px borders.
- Do not replace decision-critical text with ambiguous icons. Resource data,
  progress, errors and destructive/safety confirmations remain readable text.
- Keep all Cockpit resource types in the configuration catalog and batch
  download flow. Restrict only the KOP import/bind capability, not discovery or
  download of Application, Bundle, Device Description, KIP, OS, Script, SWU or
  VCMX resources.
- Resolve exact-version details when the catalog lacks a filename for the
  chosen version. Never reuse a latest-version filename for an older version.
- Treat "local resources" and "installable KOP repository" as different
  concepts. Build the local view offline from all Cockpit `Downloads` trees
  plus the central `OptionPackages` repository, using the official Cockpit
  index cache for type/name metadata and conservative extension inference only
  when no cached entry matches.
  - Reason: users need one inventory for Application, OS, KIP, SWU, VCMX and
    KOP files even when Cockpit is closed; only the central verified KOP subset
    is valid input to the Sim configuration transaction.
- Group local rows by resource family and make the selected exact version an
  explicit control. Keep a File Explorer affordance for the selected artifact.
  Do not represent every version as an unrelated row or hide non-KOP files.

### Borderless main-window interaction

- Preserve the borderless visual shell without adding the native Windows
  thick-frame style. Resolve all eight edge/corner hit targets in `WM_NCHITTEST`
  with a logical 10 px grip scaled by the current monitor DPI, then run an
  application-owned mouse-capture resize loop that updates `Bounds` and clamps
  against `MinimumSize`/`MaximumSize`.
- Register both the compact title strip and non-interactive header surfaces as
  native caption drag targets; interactive buttons and selectors remain normal
  child controls. Restore a maximized window beneath the pointer before the
  native move loop starts.
  - Reason: a visually borderless window must still support ordinary Windows
    move and resize behavior at 150% scaling. `WS_THICKFRAME` introduces a
    bright non-client strip, while `WM_NCHITTEST` without that style does not
    start the Windows sizing loop on the target machine.
- Size the default-width header from the right edge and use a compact geometry
  below 1350 px. Keep profile/version/type identifiers readable before adding
  decorative text, and show native scrollbars only for actual overflow.

### V1 freeze and V2 boundary

- Freeze the functional-validation V1 at candidate file version `1.12.1.0`.
  - Reason: multiple private builds already used `1.12.0.0`; a new version is
    required so those installations can detect a future published update.
- Use `codex/v1-freeze` as the source-freeze branch and
  `v1-milestone-1.12.1.0` as the annotated local milestone tag. Do not use the
  stable release tag `v1.12.1.0` until review, publication and downloaded-asset
  verification complete.
- Keep public stable `update/latest.json` pointed to the latest real release.
  Release generation writes a candidate manifest under ignored `dist/` and
  must never advertise an asset before its public URL and hash are verified.
- Treat V1 as an immutable behavior baseline for V2. V1 may receive only
  security, corruption-prevention or release-chain fixes after the freeze.
- Keep the frozen `1.12.1.0` source commit/tag unchanged. Deliver the VC cleanup
  correction as `1.12.2.0` because it fixes a false rejection and false blocker
  in the destructive safety boundary; it does not redefine the V1 milestone.
- Start V2 with an application shell and immutable workspace context while
  hosting existing panels unchanged. Do not combine navigation redesign with
  a backend rewrite.
- Keep download, repository import and Profile binding as distinct resource
  lifecycle states. Only resources with an explicit capability may be bound to
  a configuration.

### V2 Preview release and update isolation

- Publish V2 as a GitHub Prerelease on a dedicated `preview` channel. Keep V1
  on `update/latest.json`; V2 reads `update/v2-preview.json`.
- Use separate cache/install roots, a fixed preview executable name and a
  dedicated preview installer. The V2 updater must reject stable-channel,
  wrong-product and V1-installer artifacts and must never invoke V1
  `Install.ps1`.
  - Reason: V1 is frozen and may coexist with V2. A shared fallback root or
    installer could overwrite the stable executable or leave stale shortcuts.
- Use file version `1.13.0.0` for the first public V2 preview. Every later
  preview release must increase the four-part file version in addition to its
  `preview.N` tag suffix.
  - Reason: update availability uses `System.Version`; a new tag suffix alone
    cannot make an equal file version appear newer.
- Generate public update metadata only as an ignored candidate first. Promote
  it into `update/v2-preview.json` only after the GitHub Prerelease ZIP has
  been downloaded back and its size, SHA-256, internal identity and isolated
  install/uninstall smoke have passed.
- The first immutable public V2 artifact is `v1.13.0.0-preview.1`: ZIP size
  `287722`, SHA-256
  `245C3F1BB62FFCE17ACCDFD1AE496A22A7A451937BE225D4993C7B52BF5E8750`.
  Publish exactly that metadata on the preview manifest; never point V2 at a
  mutable branch artifact and never move the release tag.

### V2 GitHub Latest compatibility bridge

- Publish `1.14.0.0` as a non-prerelease GitHub Latest Release with tag
  `v1.14.0.0`, while retaining `channel=preview`, the V2 Preview product ID,
  executable name, installer name and isolated install/cache roots inside the
  package and update manifest.
  - Reason: GitHub should present the current V2 product first, but already
    installed `1.13.0.0` V2 Preview clients must continue through their proven
    updater identity rather than being stranded or redirected into V1.
- Treat GitHub's Latest flag as presentation metadata, not as the updater
  channel. V2 discovers releases only through `update/v2-preview.json`; V1
  remains pinned to byte-identical `update/latest.json`.
- Release publication and manifest promotion remain separate transactions.
  Publish initially as a draft, download and verify the immutable public asset,
  then expose the Release as Latest; only afterward may a second reviewed PR
  promote its exact URL, size and SHA-256 into the V2 manifest.
- Treat the V2 `.exe.config` as an authenticated delivery artifact: list its
  exact identity and SHA-256 in the package, install/uninstall it with the EXE,
  and replace or roll back both files as one update transaction.
- Retain an earliest-entry Per-Monitor V2 compatibility call in the EXE.
  - Reason: the already-published `1.13` updater is immutable and copies only
    the EXE on its first update to `1.14`; the sidecar becomes transactional for
    fresh installs and every update performed by `1.14` or later.
- The immutable public compatibility artifact is `v1.14.0.0`: ZIP size
  `295055`, SHA-256
  `815A045B900108AFA8DD928ED56744F0DD1ED6EAF6286D532775D70B79C8FFC1`.
  Promote exactly these verified values to `update/v2-preview.json`; do not
  derive manifest data from a local rebuild after publication.

### Project memory and context

- Treat `PROJECT_STATE.md`, `HANDOFF.md`, `TODO.md`, and `DECISIONS.md` as the
  canonical cross-session memory.
- Resume from those files and targeted source only; previous chat history,
  screenshots, large diffs, and raw logs are evidence inputs, not durable
  project state.
- Keep work sliced into the smallest independently testable task and update
  project memory after each slice.
  - Reason: the project is long-running, and durable file-based state prevents
    context compaction from causing repeated work or stale architectural
    assumptions.

### V2 application shell

- Use six stable route IDs: `configuration-switch`, `configuration`,
  `repository`, `diagnostics`, `licensing` and `settings`. Route identity is
  semantic and must not depend on tab order or translated display text.
- Treat local and online repositories as child sources of one repository route.
  - Reason: source is a filter/provenance property, not a top-level user task.
- Keep the original six V1 `TabPage` implementations and hide only their legacy
  top headers. Later V2 pages may rehost proven controls in an additional
  semantic page, but all selection remains by object identity rather than
  `SelectedIndex`.
  - Reason: this provides the new information architecture without combining
    the migration with a rewrite of tested business panels.
- Derive the active left-navigation state from the page actually selected.
  Never highlight a requested route before a guarded selection succeeds.
  - Reason: the license page can cancel selection pending explicit warning.
- `WorkspaceContext` is a detached immutable snapshot of strings, scalars and
  read-only copied collections. It must not retain live service, path, status,
  profile or package objects.
  - Reason: UI navigation and later asynchronous resource work need a stable
    render input that cannot mutate behind the view.
- Keep normal online repository navigation on the existing refresh lifecycle,
  but force test/preview navigation offline before simulating a click.
- Keep the legacy left-side controls instantiated but hidden during this first
  slice because existing V1 update paths still reference them. Removing those
  controls is a later cleanup after all dependencies are explicitly migrated.
- Maintain a deterministic `--self-test-v2-shell` path that creates the real
  WinForms handle offscreen, clicks the real navigation controls and emits only
  sanitized invariant results.
- Keep local V1 and V2 preview executables in separate install roots and expose
  clearly labelled desktop shortcuts. Never overwrite the V1 target when
  handing over an uncommitted V2 preview.
- Treat this as binary/channel separation only, not data isolation. Both builds
  continue to use the real Sim, Cockpit, repository and toolbox settings, so
  concurrent write operations are unsupported.

### V2 horizontal configuration workbench

- Use a 44/56 horizontal layout with `我的配置` on the left and one resource
  catalog on the right. Local/online is a source toggle inside that catalog.
  - Reason: the main task is moving a resource into an engineering
    configuration, and the source should remain visible beside the target.
- Permit drag-in only from a validated local catalog snapshot to the current
  profile. Online resources must follow download, explicit repository import,
  local refresh and then profile binding.
  - Reason: every state transition remains observable and independently
    recoverable; download success is not installation or configuration proof.
- Keep non-current profiles read-only and forbid deleting the current profile.
  Require explicit switching before add/remove work.
- Do not replace another installed version during drag-in. The operator removes
  the old version, refreshes the snapshot and adds the new exact version.
  - Reason: silent replacement hides dependency and compatibility changes.
- Represent drag data with only an opaque resource ID and revision. Bind that
  revision to the workbench generation, selected profile, exact business
  identity and checksum; re-resolve all data after confirmation.
  - Reason: a stale drag must not authorize a write after profile, catalog or
    file content changes, and UI-normalized text must not alter KOP identity.
- Split `ImportKopToRepository` from `BindRepositoryPackageToProfile`.
  Validate embedded KOP name, compatible exact version and SHA-256 at import;
  validate current profile and the dragged repository SHA-256 at bind.
- Hold source KOPs read-only across the Cockpit request, reject ambiguous
  multi-KOP version directories, and preserve the last-known-good local catalog
  when refresh fails.
- Keep the legacy repository panel read-only in V2. All V2 configuration writes
  pass through the workbench lifecycle and its busy-state gates.
- Block Sim-version switching, navigation away and user-close while a
  workbench operation is active.
  - Reason: configuration context must not change during a confirmed write.

### V2 profile package-action interaction

- Keep non-current profiles read-only at the service and policy layers, but do
  not disable the operator's route forward. A valid non-current add/remove
  button or drop gesture opens a switch-first confirmation; the package action
  must be repeated after the current marker updates.
  - Reason: Cockpit only mutates the current profile, while a disabled
    `set current first` control creates an unexplained dead end.
- Reselect the result after create, clone or rename, but never silently switch
  it to current.
  - Reason: the operator should immediately see the object just created while
    retaining explicit control over the global Sim profile pointer.
- Carry the exact profile name through workbench clone, rename and delete
  callbacks. The hidden legacy profile grid is a synchronized view, not an
  authority for the V2 mutation target.
- Use `ToolboxMessageDialog` for workbench information and confirmation. The
  safe/cancel path owns initial focus and Enter/Escape/close; destructive
  profile deletion requires an explicit click.
- Wire drop events to both a drop panel and its full-size instruction label.
  - Reason: every pixel that visually advertises a drop target must behave as
    that target.
- Re-read the active profile immediately before the first package-removal
  backup/write and fail closed if it changed during confirmation.
  - Reason: add and remove must have equivalent protection against a stale
    current-profile decision.

### V2 configuration-switch separation

- Give whole-profile switching its own `configuration-switch` route as the
  first navigation item and default startup page. Place the horizontal
  configuration workbench directly below it.
  - Reason: field work needs a fast, low-cognitive-load way to choose an entire
    proven package combination without entering resource-editing mode.
- Rehost the existing V1 profile grid and its `SwitchProfile` action instead of
  reimplementing profile selection or switching semantics.
  - Reason: the old page already provides exact current/available state,
    package summaries and the tested Sim/VC blocker boundary.
- Keep profile create, copy, rename, recoverable delete, location and
  `恢复上一次` controls on the switch page, but hide direct `.kop` install and
  package removal there.
- Provide `编辑配置内容` as the explicit transition back to the horizontal
  workbench.
  - Reason: profile-level management and whole-profile switching belong on the
    quick page, while package download/import/bind/remove must retain one
    guarded writer lifecycle.
- Treat the switch page as a navigation peer, not a repository source or a
  modal dialog. It remains unavailable while the workbench busy gate is active.
- Do not persist a last-opened route over this default; every normal launch
  starts at fast switching so an operator can choose the intended package
  combination before editing resources.

### Platform

- Keep the application on .NET Framework 4.8 WinForms.
  - Reason: it matches the existing codebase and the Windows industrial engineering PCs where iiQWorks.Sim, Cockpit, and KUKA.DeviceManager run.

### Interaction boundary

- Use filesystem, process, documented cache, and official CLI/API integration only.
  - Reason: the toolbox must not interfere with the user's open engineering projects or take over the screen.
- No mouse/keyboard/screen automation for Sim, Cockpit, licensing, or KDM workflows.

### Visual Components Engine cleanup

- Integrate the behavior natively; do not package or invoke the desktop CMD/PowerShell wrapper and never carry over a fixed PID.
- Only `VisualComponents.Engine` is eligible for forced termination. Launcher, Headless, SimScriptRunner, lookalikes, arbitrary names, process trees, and `taskkill` remain outside the destructive allowlist.
- Require a default-No warning for a single target. When multiple targets exist, require an explicit default-unselected checklist before the final default-No warning.
- Permit an explicitly selected same-user Engine from another Windows session because disconnected sessions can retain the leaking Engine process. Label it as `可能仍在使用`; do not infer that a different session is stale.
- Immediately before `Kill()`, reopen the PID and require: same Windows user SID as the helper, exact process name, exact executable under an approved root, recorded session, and an exact nonzero start-time fingerprint. Fail closed when any value is missing or unreadable.
- Approved roots include detected/bound Sim roots plus top-level product
  directories under Program Files whose names identify iiQWorks.Sim,
  KUKA.Sim or Visual Components and whose direct child file is exactly
  `VisualComponents.Engine.exe`. Do not recurse, accept arbitrary roots or
  follow product-directory reparse points.
- Treat a process snapshot with zero execution threads as already terminated:
  do not offer it as a stop target and do not keep configuration switching
  locked because of that OS process object.
- Return fixed rejection categories and aggregate counts only. Map elevated
  helper exit codes to truthful UI explanations and preserve the result across
  the following status refresh; do not log PID, SID or full path.
- Keep authorization bound to the current helper identity for this hotfix.
  Requester-SID binding for alternate-credential UAC is a separate hardening
  task because the observed field failure reached final target validation and
  was not an authorization-identity failure.
- Prefer a same-privilege stop only for one confirmed target. Fall back to a one-time UAC helper when strict local validation cannot complete; bind its authorization to targets, requesting session, and Sim install root, then atomically consume it.
- Bound destructive work to eight targets, five seconds per process wait, a 70-second helper budget, and a 90-second parent wait. Keep the main UI responsive and prevent user-driven window close until the result is refreshed.
- Audit only fixed operation names and count/stage summaries. PID, title, path, command line, token, and raw exception text stay out of audit records.
  - Reason: the field need is to remove a saved-and-closed but leaking Engine without turning a convenience button into an unrestricted process killer.

### Version and profile isolation

- Detect the installed product version from the installation itself, including minor/build values.
  - Reason: user-entered labels are not reliable compatibility evidence.
- Keep Sim 1.2 and Sim 1.3 profiles, repositories, and status isolated.
  - Reason: packages can be shared physically while remaining incompatible or configured differently by product version.
- Show exact package versions and declared KRC/iiQWorks.Sim dependency ranges.

### KOP profile safety

- Block profile switching while iiQWorks.Sim is running.
- Create a restore point before a profile mutation.
- Use recoverable profile deletion and preserve central repository source packages.
  - Reason: profile operations must be reversible and must not silently destroy package artifacts.

### Cockpit integration

- Cockpit remains the owner of authentication, session tokens, and official downloads.
- The toolbox reads the official Cockpit index/cache, coordinates selections, and validates downloaded files without storing credentials.
- Cached metadata remains browseable when Cockpit's visible UI is closed.
  - Reason: duplicating private authentication or scraping the user's browser would be brittle and unsafe.
- Cockpit detection/version gating is independent from Sim detection.
- Treat the catalog snapshot as invalid while a refresh is running, then use
  the shared `SetDownloadRunning(false)` state calculation after every refresh
  outcome. Do not hand-enable only selected buttons in `RefreshAsync()`.
  - Reason: the batch button depends on both Cockpit availability and the new
    logged-in snapshot; partial state updates left it permanently disabled.
- Show batch start feedback before the first HTTP request and show cancel
  intent immediately. Queue cancellation off the UI thread, post Cockpit's
  official `/Cancel?id=<downloadId>` first, then abort local SSE/POST requests.
  - Reason: the UI must remain responsive without abandoning a server-side
    download or claiming cancellation before Cockpit has been notified.
- For a same-version local hotfix, preserve and verify the complete previous
  installation before overwrite, then verify the installed executable hash,
  both shortcut targets, and a hidden installed-binary smoke probe.
  - Reason: the version number alone cannot distinguish the old and fixed
    binaries, so rollback and post-install identity must be proven explicitly.
- Preserve version precision during Cockpit validation. A requested
  `major.minor.build` version accepts any embedded revision with the same first
  three components; a request that explicitly includes a revision compares all
  four components.
  - Reason: Cockpit catalog versions can omit the package's build revision;
    converting an omitted revision to `.0` falsely marks valid downloads as
    failures.
- Treat `DownloadPackage` as submission, not proof that the target file is
  complete. Track `/DownloadProgress/{downloadId}` before submitting and wait
  for completion before validating the file, with bounded timeout and
  cancellation handling.
  - Reason: this is the official Cockpit client lifecycle, and immediate file
    inspection races background writes even when the download ultimately
    succeeds.
- Use one generated download ID for both endpoints. Initiate the SSE GET before
  signaling readiness, then POST the exact official item shape. Accept numeric
  `data:` values with comma or dot and treat `>= 0.999999` as complete.
  - Reason: Cockpit correlates the progress stream and download request by ID;
    matching the official client contract avoids timing-dependent behavior.
- Separate the long Cockpit request timeout from the short post-response
  finalization window. Default the network request boundary to 30 minutes and
  the progress finalization boundary to 10 seconds; after a valid target path,
  an SSE failure may fall back to a bounded stable-file check.
  - Reason: large packages must not be cut off after 10 seconds, while a dead
    progress stream must not leave the UI waiting indefinitely after POST.
- Audit each batch item with a deterministic 12-hex SHA-256 fingerprint of the
  normalized identifier and requested version plus stage/boolean outcomes.
  Never write the plaintext identifier, target path, URL, download ID, token,
  response body, or credential.
  - Reason: failures must be correlatable without turning diagnostics into a
    repository of package/session data.

### License safety

- Reading license status is safe; mutations require a warning, a five-second countdown, and password `kuka`.
- Show the warning on every entry to the license page.
- Back up cache data before mutation and support explicit import/restore.
- Redact product keys, passwords, and sensitive full paths from logs.
  - Reason: repeated activation, cache deletion, or incorrect mode changes can prevent startup or make a borrowed license impossible to return.

### KUKA.DeviceManager diagnostics

- Use the official `kdmc.exe` interface; never emulate the console with keystrokes.
- Discover Controller Manager hosts only from the official Cockpit workspace plus the local host.
- Display the local host as `localhost:5018`, while mapping it to CLI address `*`.
- Treat a missing, unreadable, or malformed Controller Manager workspace as a local-only state; do not fall back to ARP, NIC, subnet, or cached network discovery.
- Accept remote hosts only when they are explicitly registered and valid in the official workspace; deduplicate them without logging their address values.
- Treat a controller/VRC instance as the diagnostic target and bind reports to its identifier.
- Bind each `DeviceManagerControllerInstance` directly to the selected `DeviceManagerHost` object instead of copying or re-deriving a host address.
- Build the controller query as exactly four canonical tokens: `-controllers`, `-show`, `-address=<host>`, and `-timeout=20`; do not attach username/password to instance discovery.
- Parse the first `Instances` table by column names, merge wrapped physical rows, retain the first occurrence of a case-insensitive identifier, and sort by display name then identifier with ordinal case-insensitive comparers.
- Use controller state as the primary row-start marker; for a state-less row, start a new record only after the previous identifier is a complete GUID and the new row has the expected name/container/identifier/IP anchors.
- Capture `kdmc.exe` stdout/stderr as bytes. Decode with strict UTF-8 first and fall back to the Windows system encoding because the vendor console changes encoding behavior with its parent console context.
- Keep fixture parsing separate from process execution. The fixture CLI is read-only and uses only synthetic data; the live smoke CLI resolves its host from official discovery and emits only status/count/invariant fields.
- Remove unsupported `-format human` from realtime scaffolding while retaining `-getrealtimeinstance` for the later selected-user/password flow.
- Use non-editable selectors for host and controller/VRC instance. Keep the
  username field editable because KDM requires credentials before it will
  enumerate users on the current machine. Do not auto-select the first
  instance or silently assume a username.
- Give every instance selector item a stable ordinal plus name/container/state. Never display an identifier as the fallback label; use `未命名实例` when the vendor name is absent.
- Bind selection state by object reference across host -> instance -> user. Clear all downstream selections, password, and target-bound output when an upstream object changes, and reject async results whose captured host/instance is no longer current.
- Retain the four-token unauthenticated user query only as a sanitized
  capability probe. The interactive flow builds six canonical combined
  tokens: `-users`, `-show`, `-address=<selected-instance-host>`,
  `-username=<entered-user>`, `-password=<current-secret>` and `-timeout=20`.
  The selected instance owns the address; a credential object cannot redirect
  the query to a different host. Do not invent an instance-ID option.
- Treat the vendor user query as host-scoped while binding each parsed `DeviceManagerInstanceUser` to the explicitly selected instance in application memory.
- Parse the confirmed `### USERS ###` / `USER: <value>` line format, not a table. Ignore `<unknown>`, allow non-control Unicode values, deduplicate case-insensitively, and sort deterministically.
- Do not expose raw user-query output in the result model, UI, smoke output, or audit log.
- After an instance is selected, accept a known site username before enabling
  password entry, then authenticate and enumerate users in one command. Clear
  the command object's secret in `finally`; never persist or audit it. A
  failed authentication clears the visible password but preserves the typed
  username for correction.
- `Administrator` and `Operator` may be shown only as convenient candidates.
  Official Controller Manager evidence defines them as default roles while an
  initial user must be created separately, so they are not guaranteed login
  names.
- Keep realtime and report actions disabled until the authenticated user query
  succeeds for the selected instance and the current username/password have
  not changed. Changing either invalidates the authenticated binding.
- Detect and version-gate KUKA.DeviceManager independently.
  - Reason: ARP addresses and network adapters do not identify KDM-managed controller instances.

### UI system

- Use one KUKA-inspired dark palette across the main window and dialogs.
- Reserve orange for primary actions, active navigation, and small accents.
- Avoid heavy orange outer borders, mixed blue/bright themes, flattened text controls, and inconsistent panel shades.
- Use compact icon-only directory buttons where the icon is self-explanatory.
- Contact-copy actions are buttons and provide a short “已复制”提示 instead of exposing editable text fields.
  - Reason: the toolbox should look coherent and behave like one engineering product.

### Updates and delivery

- Use GitHub release metadata in `update/latest.json` for update checks.
- `update/latest.json` must describe the exact artifact that was built, tested, tagged, and published.
- Assembly/version declarations alone are not evidence of a stable release.
- Publish tested work to the feature branch and a draft pull request first; create stable tags and update stable release metadata only after review and artifact verification.
- Build and publish only after bounded tests pass; repair CI after core P0 behavior is correct.
- Never commit local/customer evidence or credentials.

### iiQWorks.Sim profile schema safety

- Treat `OptionProfileConfiguration` as the fixed root of every KUKA Sim
  `.profile` file.
- Treat the direct `<Name>` child, not the XML root name, as the profile
  identity; it must match the filename exactly.
- Require one direct `<Name>` and one direct `<OptionPackages>` before a profile
  can be read as healthy, selected, mutated or restored as active.
- Empty creation writes the complete minimum vendor structure. Clone and rename
  update only the direct `<Name>` while preserving the fixed root, root
  attributes and package subtree.
- Revalidate a switch target immediately before changing `app.config`. A backup
  restore must validate its referenced profile before and after pointer change.
- During rename rollback, restore and validate the old file and old active
  pointer before deleting the new copy. If rollback is incomplete, retain the
  new valid copy so the active pointer cannot be left dangling.
- Treat any profile read-back error after package removal as a failed mutation
  and restore the backup.
  - Reason: KUKA rejects profiles with a missing or inconsistent direct
    `<Name>`, which can leave Sim indefinitely waiting during startup.

### V2 profile refresh and Cockpit write readiness

- Treat a successful profile write and a refreshed UI state as two separate
  events. Register the target with a monotonic refresh ticket and apply its
  selection/current marker only from an equal-or-newer healthy snapshot.
- Never infer switch failure from the workbench's cached active-profile value
  immediately after the write. Return the real `OperationResult`, then confirm
  the target through read-back.
- Allow only one pending profile UI action. If read-back temporarily fails,
  keep it pending and let refresh confirm it without repeating the write.
  - Reason: status reads are asynchronous and an older in-flight snapshot can
    otherwise overwrite or falsely reject a successful create/switch.
- Local KOP import, repository binding and profile installation depend on the
  Cockpit background service, not on the Cockpit desktop UI being open.
- Start only the exact KUKA service executable after filename and vendor/product
  metadata validation. Use hidden, no-shell, no-window startup and serialize
  concurrent starts.
- Probe the dynamic loopback endpoint before and after startup, wait a bounded
  20 seconds, and fail closed before POST on timeout or start failure. Repeat
  the readiness gate at the final POST boundary and bypass the system proxy for
  loopback traffic.
- Keep all dry-run exits before service readiness so deterministic checks never
  start a process or access live Cockpit endpoints.
  - Reason: profile/package CRUD must work when Cockpit is closed while still
    preventing writes to an unready, stale-port or untrusted service.

## Rejected or Deprecated Approaches

- ARP/NIC/subnet discovery for KDM hosts.
  - Rejected because it surfaces gateways, broadcasts, link-local addresses, and unrelated devices.
- Treating every detected IP as a controller or diagnostic-report target.
- Manual free-form instance identifiers as the main user flow.
- Editable host fallbacks and automatic first-instance/first-user selection.
- Treating localized Controller Manager role labels or title-cased English
  labels as CLI usernames.
- Inventing an instance identifier option for `kdmc.exe -users -show`; the vendor command is host-scoped.
- Treating `users show` output as a table or displaying its raw process output in the diagnostics panel.
- Falling back from a missing instance display name to its sensitive identifier.
- Split `kdmc.exe` option/value tokens when the CLI expects canonical combined arguments such as `-address=*`.
- Adding unsupported `-format human` to realtime queries.
- Reading redirected `kdmc.exe` output through a forced UTF-8 `StreamReader`; this corrupts box borders when the child uses the Windows system encoding.
- Treating each physical console-table line as a separate controller instance.
- Requiring the Cockpit UI process to remain open for cached catalog browsing.
- Reimplementing or capturing Cockpit authentication credentials inside the toolbox.
- Screen control of Cockpit, Sim, licensing dialogs, or KDM console.
- Showing the license warning only once per application run.
- Editable text-box presentation for copy-only contact information.
- Mixed bright/blue UI variants and orange outlines around every window or panel.
- Treating an assembly/version declaration as proof that the corresponding stable version exists.
- Updating the stable update manifest before a matching verified release artifact exists.
- Fixing GitHub Actions repeatedly while critical local functionality is still incomplete.
- Calling the desktop VC stop script or embedding its one-time PID.
- Reusing the broader Sim blocker list as a forced-termination allowlist.
- Automatically selecting or ending every detected VC Engine instance.
- Numeric tab indexes as application route identities.
- Rebuilding V1 panels during the first V2 shell migration.
- A vertical or stacked configuration/catalog flow that hides the drag source.
- Treating online download as permission to bind directly into a profile.
- Implicit same-name version replacement during drag-in.
- Allowing the legacy repository panel to retain V2 add/remove writers.
- Using a catalog identifier as the expected embedded KOP name.
- Resource-only drag revisions that survive profile or catalog-generation
  changes.
- Selecting an arbitrary first KOP from an ambiguous repository directory.
- Duplicating package install/remove writers on the fast configuration-switch
  page.
- Forcing whole-profile switching to remain embedded inside the resource drag
  workbench when operators need a dedicated fast-switch view.
- Disabling a control whose label says `set current first`; the control must
  either perform that guarded transition or point to an adjacent action.
- Resolving V2 profile CRUD targets from a hidden legacy-grid selection.
- Native Windows `MessageBox` prompts inside the V2 configuration workbench.
- Treating the text inside a visible drop target as an inert child control.
- Using a profile name as the `.profile` XML root; the vendor root is fixed and
  the direct `<Name>` carries the identity.
- Accepting a parseable profile as healthy without validating its direct
  `<Name>` and `<OptionPackages>` contract.
- Reading the workbench's cached active-profile value synchronously after a
  successful profile switch.
- Requiring the user to open the Cockpit UI before local KOP import, bind or
  install operations.
- Starting the Cockpit UI as a side effect of a local repository/profile write.
- Allowing a Cockpit POST before the hidden background service readiness probe
  succeeds.

## V2 KOP Dependency and Progress Decisions

### Resolve prerequisites only from official KOP metadata

- Treat `MetaData.xml` as the source of truth for package prerequisites.
- Install only supported `Option` dependencies whose
  `IgnoreDependencyInSimOptionManagement` flag is not true.
- Keep `Application` dependencies as KRC/KSS/iiQWorks.Sim compatibility
  evidence; never search for or install them as KOPs.
  - Reason: this matches the vendor contract and prevents platform ranges from
    becoming false missing-package errors.

### Fail closed instead of guessing dependency replacements

- Resolve recursively, choose the highest local version satisfying the
  declared range and emit prerequisites before dependents.
- A compatible installed package satisfies the requirement. An incompatible
  installed version, missing candidate, malformed range, cycle or conflicting
  transitive requirement stops before Cockpit is called.
- Never remove, upgrade or downgrade an existing package implicitly.
  - Reason: package replacement is a separate reversible operator decision,
    while dependency discovery must remain deterministic and non-destructive.

### Use one ordered Cockpit batch and targeted repository reads

- Read and hash only the selected package families, hold every selected KOP
  read-only across the request, submit one ordered `InstallIntoSim` payload,
  and verify every resulting profile entry.
- Do not rescan/hash all unrelated repository packages for a single install.
  - Reason: the old whole-repository path caused avoidable delay and multiple
    Cockpit submissions would create partial-order failure states.

### Do not fabricate Cockpit install percentages

- Show determinate progress for local dependency planning, service readiness
  and profile verification.
- Show a continuously animated indeterminate bar while the synchronous
  Cockpit install request is outstanding, then continue deterministically to
  `100%` only after profile read-back succeeds.
- Expand the themed confirmation dialog to show the actual prerequisite list
  and order without clipping.
  - Reason: there is no proven official install progress stream. An honest
    activity indicator is more useful than a false numeric percentage.

## KDM Group-Identity Decisions

### Use exact official group login names

- In Controller Manager group-identity mode, use the exact lowercase usernames
  returned by the official product model: `operator`, `user`, `expert`,
  `safety-maintenance-technician`, `administrator`, `it-configurator` and
  `identity-manager`.
- Keep the username control editable because an installation may instead use
  individual identities returned only after authenticated access.
  - Reason: localized role labels and title-cased approximations fail CLI
    authentication, while hard-coding group identities as the only possible
    accounts would break individual-user deployments.

### Keep Cockpit and KDM authentication separate

- Never reuse or suggest the Cockpit online-repository account/email as a KDM
  controller username.
- Never guess, publish or embed a default group password. Clear a failed secret
  from the UI and keep all connection secrets memory-only.
  - Reason: these are separate identity systems, and repeated guessed logins
    can trigger throttling or lockout without providing diagnostic value.

### Do not use user enumeration as the login gate

- Validate the supplied KDM credentials with the read-only
  `controllers getrealtimeinstance` command first.
- Treat `users show` as a best-effort authorization-dependent follow-up. A
  permission denial or list-endpoint failure after successful authentication
  must not invalidate the session or disable diagnostic actions.
  - Reason: KUKA separates user-management rights from normal administrator,
    operator and diagnostic capabilities. Authentication and authorization are
    different outcomes.

### Test secrets across a real child-process boundary

- Use a compiled fake `kdmc.exe` in an isolated test directory to verify exact
  argument transport, result sequencing, secret clearing and output/audit
  redaction.
- Include whitespace, quotes, Unicode and backslash characters in the
  synthetic password, and cover success, permission denial, invalid
  credentials, throttling and unreachable targets.
  - Reason: inspecting an argument-builder array cannot prove Windows process
    quoting or prove that secrets stay out of subprocess results and logs.

### V2-only maintenance boundary

- Freeze V1. Future fixes, deployment and publication work target V2 only
  unless the user explicitly reverses this decision.

## V2 Unified Resource Interaction Decisions

### Make online KOP drag a complete guarded workflow

- Dragging an online KOP into a configuration resolves the selected exact
  version, downloads and validates it, imports it into the central repository,
  plans prerequisites, obtains themed confirmation and binds it to the profile.
- Reuse an exact local KOP when available. Keep verified downloaded/imported
  artifacts after cancellation or a later failure so the operator can retry.
- Non-KOP resource classes stay downloadable but cannot enter the KOP profile
  lifecycle.
  - Reason: users act on a resource, not on the implementation boundary between
    Cockpit Downloads and the central KOP repository; safety still requires
    exact identity checks and an explicit install confirmation.

### Preserve exact-version state during online multi-selection

- Use normal Ctrl/Shift row selection and batch-download every selected family
  at its own currently selected exact version.
- Refresh the local catalog after a successful download stage, including when
  a subsequent optional import/install step does not complete.
  - Reason: row selection must not collapse resource families back to latest,
    and completed downloads are real local state that should become visible.

### Keep catalog detail informative but offline-safe

- Both sources expose a visible `Version / 版本` selector and a compact
  `Description / 简介` card. Enrich local descriptions only from official
  Cockpit index/detail caches already present on disk.
- Use bilingual labels in both type filters while keeping canonical short type
  names inside grid cells.
  - Reason: the operator needs version control and package purpose before an
    action, while local browsing must remain usable with Cockpit closed and
    table columns must stay readable at the minimum window size.

## KDM Reporting Argument Decisions

### Follow the vendor's combined-option grammar

- Pass every `kdmc` reporting value as one argument in `-name=value` form,
  including Storage ID, controller instance identifiers, flags, destination,
  report names, connection fields and timeout.
- Encode report instance lists only as
  `-target_instances=<id1;id2>`. Do not use
  `-instance_identifiers=<id>` even though it appears beside historical aliases
  in vendor help; that path is bound as `System.String[]` and rejects a normal
  GUID string in KUKA.DeviceManager `1.3.0.4708`.
  - Reason: `target_instances` is the vendor's explicit semicolon-delimited
    string-list adapter and accepts both one and multiple selected instances.
- Keep the canonical option names shown by the installed command help; aliases
  in examples are evidence, not a reason to mix grammars.
  - Reason: the old two-token form leaves a bare `-storageid` and the official
    parser reports that its value was not specified. Fixing only Storage ID
    would merely move the same failure to the next split option.

### Preserve secrets and reject incomplete report requests locally

- Do not trim a KDM password when constructing a report command. Continue to
  quote it with the existing Windows argument transport and never expose it in
  command results or audit logs.
- Reject missing create-report Storage ID, selected instance or destination,
  and missing download-report name/destination before starting `kdmc.exe`.
  - Reason: whitespace may be part of a real password, while required report
    target fields are product state and should produce a clear themed error
    without invoking the vendor CLI or creating a destination directory.

## V2 Single-Instance Startup Decisions

### Redirect duplicate GUI launches to the primary window

- Use a product-level, session-local named mutex to allow exactly one normal V2
  GUI process. A secondary launch signals the primary and exits before creating
  another main form.
- Tag the primary Win32 window with a private property and use a named automatic
  reset event as the startup-race fallback. Restore only minimized windows,
  preserve maximized state and request foreground activation.
  - Reason: process-name or title matching can select the wrong build/window,
    while the mutex alone prevents duplication but cannot return the operator
    to the existing window.

### Keep automation and probes outside the GUI mutex

- Screenshot rendering, update commands, deterministic self-tests and other
  non-interactive command modes remain independently runnable.
- Validate the mutex/event lifecycle through a unique-key cross-process probe,
  including ownership release and reacquisition, without displaying a form.
  - Reason: one interactive window prevents state/write conflicts, but blocking
    isolated command workers would break CI, updater and diagnostic validation.
