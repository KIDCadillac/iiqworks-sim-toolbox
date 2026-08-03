# Project State

Last updated: 2026-08-03

## Current Position

- Repository: `KIDCadillac/iiqworks-sim-toolbox`
- Current working branch: `main`
- Frozen V1 branch: `codex/v1-freeze`
- Pre-freeze parent: `cac0cb2a2d6e9cc90a039af59ab7a6778aecca01`
- Frozen V1 milestone: `1.12.1.0`
- Post-freeze VC cleanup baseline: `1.12.2.0`
- GitHub Latest is now V2 `v1.14.0.0`. V1 itself stays frozen and its tracked
  update manifest remains byte-identical at public `v1.10.0.0`.
- The tracked stable update manifest matches the real public `v1.10.0.0` ZIP
  size and SHA-256 and is intentionally unchanged by the V2 release.
- The V2 shell and product workflow changes are merged into `main` through
  PR #2. The frozen V1 commit and milestone tag remain unchanged.
- V2 Preview release isolation is merged through PR #3. GitHub CI run
  `30814630920` passed before merge.
- Configuration and resource management now share one horizontal workbench
  with explicit lifecycle boundaries; this V2 work is included in merged PR #2.
- The third bounded V2 slice is complete locally: the legacy fast profile
  switcher is restored as a separate `配置切换` route while package writes
  remain exclusively in `配置管理`. A follow-up makes `配置切换` the first rail
  item and the default startup page.
- The fourth bounded V2 slice is complete locally: newly created profiles are
  selected after refresh, inactive-profile package actions now lead into an
  explicit switch-first flow, and workbench confirmations use the shared dark
  toolbox dialog instead of native Windows message boxes.
- V2 Preview `v1.13.0.0-preview.1` is public as a GitHub Prerelease. Its ZIP
  was downloaded back from the draft release and passed exact size/hash,
  checksum-file and isolated package smoke verification before publication.
- At the user's request, a test copy is installed separately as `V2 Preview`;
  it does not overwrite the existing V1 executable or shortcut target.

## Published V2 1.14 Latest

- V2 file version is `1.14.0.0`. The package keeps the existing Preview
  product, channel, executable and installer identities so public `1.13.0.0`
  clients can upgrade without crossing into the frozen V1 update chain.
- The configuration workbench is now a three-column horizontal flow: selected
  configuration on the left, guarded trash/remove action in the middle, and an
  equal-width local/online repository selector on the right.
- All custom top-level windows use the 96-DPI baseline and Per-Monitor V2
  scaling. Configuration, repository, diagnostics, licensing and shared
  confirmation dialogs have been checked by deterministic offscreen rendering.
- Release build completed with zero warnings and zero errors. The final
  deterministic suite is `133/133`; V2 isolated install, config/shortcut,
  uninstall, update-apply and forced EXE+config rollback package smoke all
  passed without controlling the real desktop.
- The DPI sidecar is now covered by package identity, installation, uninstall,
  online-update staging and paired rollback. A startup-level Per-Monitor V2
  compatibility call covers the first public `1.13` -> `1.14` upgrade because
  the immutable `1.13` updater replaces only the executable.
- Source PR #5 and both GitHub CI runs passed before merge. Tag `v1.14.0.0` is
  published as a non-prerelease GitHub Latest Release.
- Public ZIP: `IiqWorksToolbox-V2-Preview-1.14.0.0.zip`, `295055` bytes,
  SHA-256 `815A045B900108AFA8DD928ED56744F0DD1ED6EAF6286D532775D70B79C8FFC1`.
  GitHub asset digest, checksum file, anonymous public download and the repeated
  isolated package smoke all match.
- Manifest PR #6 passed CI and is merged. The public Raw V2 manifest returns
  `1.14.0.0`, while the V1 manifest SHA-256 remains
  `BE36C2D8219659B53EDF0E997AB4FF7231008C58F11F61F72DBE09011F32E153`.
- The immutable public `1.13.0.0` executable reported
  `updateAvailable=true`, downloaded and validated the public `1.14.0.0` ZIP
  inside an isolated cache. The public `1.14.0.0` executable reports itself up
  to date. No installed application, Sim or Cockpit process was launched.

## Published V2 Preview

- V2 now reads only `update/v2-preview.json`; V1 continues to read the frozen
  stable `update/latest.json` entry for public `v1.10.0.0`.
- Preview cache, install root, executable and installer names are all separate:
  `%LOCALAPPDATA%\IiqWorksToolbox-V2-Preview\Updates`,
  `%LOCALAPPDATA%\Programs\IiqWorksToolbox-V2-Preview`,
  `IiqWorksToolbox-V2-Preview.exe` and `Install-V2-Preview.ps1`.
- Manifest and package identity checks reject stable-channel or wrong-product
  artifacts. The generated self-update script copies the verified V2
  executable/config pair into the fixed preview root and never invokes V1
  `Install.ps1`.
- The embedded executable's real Windows file version must exactly match the
  preview manifest version; a renamed or stale executable cannot masquerade as
  a newer release.
- The executable SHA-256 verified at download time is carried into installation
  and rechecked before replacement. Each update uses unique staged/rollback
  files, restores only its own verified backup, verifies rollback read-back and
  does not restart when rollback fails.
- The first public preview uses file version `1.13.0.0` so existing local
  `1.12.2.0` preview builds can detect it. Later preview iterations must also
  raise the four-part file version; changing only the tag suffix is invisible
  to `System.Version`.
- Public release: `v1.13.0.0-preview.1`.
  - ZIP: `IiqWorksToolbox-V2-Preview-1.13.0.0.zip`;
  - size: `287722` bytes;
  - SHA-256: `245C3F1BB62FFCE17ACCDFD1AE496A22A7A451937BE225D4993C7B52BF5E8750`;
  - executable SHA-256: `434DBC2B1AC3444C8EE126AD12038DE86D79F523C39912B83089849A0C401529`.
- Internal verification before publication: Release build `0` warnings and
  `0` errors, deterministic suite `129/129`, V1 portable install/uninstall
  smoke passed, the real V2 ZIP was consumed by the updater, and V2 isolated
  install/shortcut/uninstall plus injected post-replacement rollback passed.
  The synthetic V1 file/shortcut hash snapshot remained unchanged.
- The preview package/release manifest was generated only from a clean tree.
  The release script requires explicit `preview`, exact clean `main` parity
  with `origin/main`, and rejects local/origin duplicate tags. The verified
  asset metadata is now promoted only to `update/v2-preview.json`; the V1
  `update/latest.json` file remains unchanged.

## V1 Implemented Scope

### Configuration and local repository

- Detect installed iiQWorks.Sim versions and isolate 1.2/1.3 profile data.
- Read, switch, create, copy, rename and recoverably delete KOP profiles.
- Block unsafe profile/package mutations while Sim/VC blockers are active.
- Read exact KOP versions, hashes, dependencies, compatibility and references.
- Install a repository KOP into a selected profile through Cockpit and remove
  only the active-profile binding while preserving the central repository.

### Cockpit online repository

- Read the official online catalog or official index cache without storing
  login credentials.
- Cache previously read package details for offline browsing.
- Queue multiple exact versions and use Cockpit's official same-ID progress
  stream, download submission and cancellation lifecycle.
- Validate completed files, SHA-256 and embedded version. Three-part catalog
  versions accept a matching revision; explicit four-part versions are strict.
- Downloading does not automatically install or bind a package.

### License management

- Read standalone, network, account/subscription and borrowed states.
- Require a five-second warning and exact lowercase anti-misclick password
  `kuka` for mutations. The password is public by design and is not a security
  boundary; UAC remains the privilege boundary.
- Back up, reset and import only allowlisted license UI caches while excluding
  the real AppLicense store and Cockpit login data.
- Redact product keys, credentials, addresses and local paths from audit logs.

### KUKA.DeviceManager diagnostics

- Discover hosts only from the official Cockpit Controller Manager Workspace
  plus local `localhost:5018`, mapped internally to CLI address `*`.
- Parse controller instances and instance users using sanitized deterministic
  fixtures and explicit host -> instance -> user object binding.
- Do not auto-select an instance/user or expose identifiers, addresses,
  credentials or raw vendor output.
- Authentication bootstrap remains unresolved on the current machine. Realtime
  and report actions stay disabled until authenticated discovery is proven.

### Visual Components Engine cleanup

- Offer an explicit cleanup action only for exact `VisualComponents.Engine`
  targets after the user has saved and closed the engineering project.
- Default to No; multi-instance selection starts empty.
- Immediately before termination, revalidate user SID, exact name, approved
  executable path, session and nonzero start-time fingerprint.
- Accept only direct Engine executables under detected/bound Sim roots or
  top-level official iiQWorks.Sim, KUKA.Sim and Visual Components product
  directories beneath Program Files. Arbitrary and nested paths remain denied.
- Exclude already-terminated zero-thread process objects from the cleanup list
  and blocker count; they have no executable work left for `Kill()` to stop.
- Return stable non-sensitive rejection categories from the elevated helper and
  preserve the corresponding explanation after the UI status refresh.
- Never target Launcher, Headless, SimScriptRunner, lookalikes, process trees
  or unselected instances.

### Updates and packaging

- Check GitHub release metadata, validate outer ZIP and executable hashes, and
  retain rollback behavior.
- Release generation now requires a clean worktree and complete tests.
- A candidate manifest is written under ignored `dist/`; release generation no
  longer overwrites tracked stable `update/latest.json` before assets exist.
- Isolated uninstall checks only the selected install root, so a different
  installed toolbox instance can remain open during package smoke.

## Verification Before Source Freeze Commit

- Release build: `0` warnings, `0` errors.
- Deterministic integration suite: `81/81` passed.
- Portable package smoke: isolated install, UTF-8 script check, shortcut
  targets, executable hash and isolated uninstall all passed.
- No real Visual Components process was ended and the user's current toolbox
  installation was not overwritten.

## Local `1.12.2.0` VC Cleanup Hotfix

- Release build: `0` warnings, `0` errors.
- Deterministic integration suite: `82/82` passed.
- Official-root and process-snapshot policy probe: `14/14` checks passed.
- Installed executable hash matches the final Release build; the desktop
  shortcut targets `1.12.2.0`, and obsolete `1.12.0.0` was removed.
- Installed hidden smoke reports no status error and no active blocker for the
  already-terminated zero-thread VC process object.
- Installed executable SHA-256:
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`
- No real VC process was ended during diagnosis, tests, installation or smoke.
- The hotfix is not committed, pushed, tagged or published. The frozen source
  commit and milestone tag below remain unchanged.

## V2 First Shell Slice

- The first shell slice added five stable semantic routes. The later dedicated
  configuration-switch slice added `configuration-switch` as the sixth route
  without changing the original route IDs.
- Added a persistent left navigation rail. Local and online repositories are
  child sources of the single `repository` route, not separate top-level
  product areas.
- Kept all six existing V1 `TabPage` instances and their panels as the content
  host. Navigation now selects pages by object identity instead of numeric tab
  indexes; no V1 download, KOP, license, KDM or path business service was
  rewritten.
- Kept the license workspace warning in the selection path. Navigation state
  is synchronized from the page that was actually selected, so a cancelled
  guarded selection cannot leave a false active highlight.
- Added an immutable `WorkspaceContext` snapshot containing only display and
  availability values. It retains no live `ToolboxService`, `ToolboxPaths`,
  `ToolboxStatus`, profile or package object.
- Added the offline `--self-test-v2-shell` probe. It verifies the route catalog,
  detached context, read-only blocker list, unknown-route rejection, offline
  online-source navigation and a real offscreen diagnostic navigation click
  into the existing V1 page.
- Final Release build: `0` warnings, `0` errors.
- Deterministic integration suite: `86/86` passed.
- Six final offscreen renders passed for configuration, local repository,
  online repository, diagnostics, licensing and settings. Screenshots remain
  ignored local smoke evidence and must not be committed.
- Desktop testing is split into `iiQWorks 插件工具箱 V1` and
  `iiQWorks 插件工具箱 V2 预览`. The V2 executable lives in its own
  `%LOCALAPPDATA%\Programs\IiqWorksToolbox-V2-Preview` directory and passed the
  installed-copy offline shell probe (`13/13` invariants). Its internal file
  version remains `1.12.2.0`; `V2 Preview` is a local channel label, not a
  published version.

## V2 Horizontal Configuration Workbench

- The configuration page is now a real 44/56 horizontal workbench:
  - left: `我的配置`, profile CRUD, active-profile marker, bound package list,
    add drop target and explicit remove drop target;
  - right: one resource catalog with `本地` / `在线` source switching, search,
    exact versions and button fallbacks for users who do not use drag/drop.
- Non-active profiles are read-only. A profile must be made current before a
  package can be added or removed, and the current profile cannot be deleted.
- The lifecycle is explicit and cannot be bypassed:
  `online download -> verified file -> explicit local-repository import ->
  refreshed local snapshot -> drag into current profile`.
- Online resources cannot be dragged directly into a profile. A different
  version is not replaced implicitly; remove the old version first, refresh,
  then drag the new exact version.
- Drag tokens contain only a resource ID and revision. The revision is bound
  to the current workbench generation, selected profile and immutable resource
  checksum, so refresh/profile changes invalidate an in-flight drag.
- Package identity now preserves exact internal whitespace for service calls;
  display cleanup no longer changes the business identifier.
- Central-repository import and profile binding are separate service methods.
  Import validates the downloaded KOP's embedded name, compatible exact
  version and SHA-256 before and after the Cockpit call, rejects ambiguous
  version directories, and never binds a profile. Binding re-resolves the
  exact repository package, enforces the current profile, checks the dragged
  SHA-256 and never performs an implicit version replacement.
- Source KOP files are held read-only across the Cockpit request. A file or
  active-profile change during confirmation fails closed.
- A failed repository refresh preserves the last successful local snapshot
  instead of replacing it with an empty list.
- The legacy repository route remains available for full browsing but is
  read-only in V2; add/remove writes must go through the workbench. Sim-version
  switching, navigation away and user window close are gated while a
  workbench operation is active.
- Final verification:
  - Release build: `0` warnings, `0` errors;
  - deterministic integration suite: `99/99` passed;
  - offline V2 shell and workbench probes passed from both the Release build
    and installed V2 copy;
  - final local/online workbench renders passed at the normal window size and
    the minimum-size layout invariant passed;
  - preview probes performed `0` network calls and `0` mutations.
- At the end of this slice, the desktop V2 preview size was `632320` bytes and
  SHA-256 was
  `014502F5C3FC2193B131F497694F8572055EB4EF8014D6FB34CE69B51031137B`.
  That exact workbench-only build is now retained as
  `IiqWorksToolbox-V2-Preview.before-quick-switch.exe` for rollback.
- The V1 shortcut and executable remain unchanged; V1 SHA-256 is still
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, GitHub release or public update-manifest change was
  performed.

## V2 Separate Configuration Switch

- Added a sixth semantic route, `configuration-switch`, displayed as the first
  rail item. `配置管理` is directly below it, and normal V2 startup opens the
  switch page immediately.
- The route reuses the proven V1 profile grid and its exact one-click
  `切换到此配置` behavior. It shows the current profile, all available profiles,
  Sim version, package summary, profile location and the selected profile's
  package list.
- Profile create, copy, rename, recoverable delete and `恢复上一次` remain on the
  switch page. The current profile remains visually distinct and cannot be
  switched to again.
- Direct `.kop` install and package removal controls are hidden on this page.
  `编辑配置内容` returns to the horizontal workbench, so package download,
  repository import, binding and removal still use one guarded lifecycle. The
  selected switch-page profile is handed to the workbench during navigation.
- The workbench busy gate also prevents entering the switch page during a
  resource write. Normal profile switching retains the original Sim/VC blocker
  checks and service implementation.
- Added deterministic route/host/read-only assertions and a sanitized
  `--configuration-switch-preview` render path.
- Final verification:
  - Release build: `0` warnings, `0` errors;
  - deterministic integration suite: `100/100` passed;
  - installed shell, workbench and configuration-switch probes all exited `0`;
  - the shell probe verifies configuration switching is the startup page;
  - final configuration-switch render passed with three sanitized profiles.
- The separate installed V2 preview is now `638976` bytes with SHA-256
  `E9C998CACA7162B0A794E856DCF21C8CFB9BBD2CA31599D56E6BE9876545127D`.
- The build before the startup-page reorder remains as
  `IiqWorksToolbox-V2-Preview.before-switch-home.exe` for rollback.
- The V1 shortcut target and executable remain unchanged; V1 SHA-256 is still
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, GitHub release or public update-manifest change was
  performed.

## V2 Profile Package Actions and Dialogs

- Root cause of the field failure: a newly created profile is intentionally
  non-current, while Cockpit can only mutate the current profile. The old UI
  labelled the add/remove buttons as switch-first actions but disabled those
  same buttons, so the operator had no actionable continuation.
- Create, clone and rename now reselect the resulting profile after refresh.
  They do not silently make it current. The non-current marker and switch
  requirement remain explicit.
- With a valid non-current profile selected, add/remove buttons and the drop
  labels now offer a guarded `set current first` action. Switching never
  implicitly adds or removes a package; the operator repeats the package
  action and receives its own confirmation after the current marker updates.
- Workbench add, remove, import, version-conflict and switch prompts now use a
  reusable KUKA-inspired dark dialog. Confirmation dialogs focus Cancel and
  treat Enter, Escape and close as the safe path. Profile deletion also no
  longer accepts Enter as destructive confirmation.
- Workbench clone, rename and delete callbacks carry the exact profile name.
  They no longer depend on a hidden legacy grid retaining the same selection.
- Drop handling is wired to both the visible drop panel and its full-size text
  label, so releasing over the instruction text is not an inert target.
- Package removal rechecks the active profile immediately before the first
  backup/write, matching the bind flow's fail-closed confirmation boundary.
- Final verification:
  - Release rebuild: `0` warnings, `0` errors;
  - deterministic integration suite: `104/104` passed;
  - installed V2 workbench and shell probes both exited `0` with empty stderr;
  - installed inactive-profile and styled-dialog renders passed visual review;
  - installed V2 size: `645120` bytes;
  - installed V2 SHA-256:
    `727E13AAE6201C80FF5F3DBBA83648F8C7B1917BA510F9E68F5E9EDA143AE8FD`.
- The previous installed V2 executable is retained as
  `IiqWorksToolbox-V2-Preview.before-profile-package-actions.exe`.
- V1 remains unchanged; its SHA-256 is still
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
- No commit, push, tag, GitHub release or public update-manifest change was
  performed.

## V2 KUKA Profile Schema Recovery

- The Sim startup failure was traced to the toolbox-created
  `New_Profile.profile`: it used the correct fixed root but omitted the required
  direct `<Name>` element. The malformed profile is already isolated and is no
  longer present in the active OptionProfiles directory.
- The confirmed vendor contract is now enforced consistently:
  - the root is exactly `OptionProfileConfiguration`;
  - there is exactly one direct `<Name>` equal to the profile filename;
  - there is exactly one direct `<OptionPackages>` container.
- Empty creation now emits that complete structure. Clone and rename preserve
  the fixed root and package subtree while updating the direct `<Name>` to the
  target filename.
- Read, switch, package bind/install/remove and backup restore fail closed when
  profile identity is missing or inconsistent. Switch revalidates immediately
  before changing the pointer; remove rolls back when its read-back has an
  error; rename restores the old file and pointer before deleting the new copy.
- Read-only live verification reports active profile `pipeline-simulator`, five
  valid profiles, zero profile errors and zero actionable Sim blockers. The
  remaining zero-thread Engine object is already terminated and is not killed
  again.
- Final verification:
  - Release rebuild: `0` warnings, `0` errors;
  - focused schema/recovery suite: `12/12` passed;
  - deterministic integration suite: `108/108` passed;
  - installed V2 smoke: five profiles, zero profile errors, zero blockers and
    no overall error.
- The separate V2 preview was updated to `647168` bytes with SHA-256
  `97BD98AAD61C74D0E3336183A3348AB4A3E171D1F22661636ABFE2017844DB4A`.
  Its previous copy is retained as
  `IiqWorksToolbox-V2-Preview.before-profile-schema-fix.20260803-122047.exe`.
- V1 remains unchanged. No commit, push, tag, GitHub release or public update
  manifest change was performed.

## V2 Profile Refresh and Cockpit Background Service Fix

- Profile create, clone and rename no longer try to select their result from a
  stale status snapshot. Each write now registers a refresh ticket and the UI
  applies the pending selection only after an equal-or-newer snapshot contains
  the exact healthy profile.
- Profile switching now returns the real write result to the workbench and is
  confirmed only after the refreshed active-profile value matches the target.
  An in-flight older snapshot cannot consume or falsely fail the pending
  switch, and a second profile write is blocked until confirmation completes.
- Local KOP import, repository binding and direct install now ensure the exact
  signed KUKA `Kuka.Cockpit.Service.exe` is ready before the first POST. The
  service starts hidden with no shell and no window; the toolbox never starts
  the Cockpit UI for these writes.
- Readiness is fail-closed: it probes the dynamic local endpoint, serializes
  concurrent starts, waits up to 20 seconds, rejects a wrong executable or
  vendor identity, and prevents POST on start failure or timeout. Local REST
  requests bypass the system proxy. Dry-run exits before service startup.
- Deterministic probes cover stale/new refresh ordering and all readiness
  outcomes without real mutations, process starts or network access.
- A real disposable-profile acceptance completed successfully while Cockpit
  was closed: create -> switch -> install `RAP.TeachTabProbe 1.0.0.77` ->
  read-back -> remove -> read-back -> switch to `pipeline-simulator` -> delete.
  The local repository file remained intact, the test profile was removed with
  recoverable backups, and all five original profiles remained healthy.
- Final verification:
  - Release rebuild: `0` warnings, `0` errors;
  - deterministic integration suite: `111/111` passed;
  - installed V2 smoke: active `pipeline-simulator`, five profiles, zero
    profile errors, zero blockers and no repository/global error;
  - installed V2 size: `662528` bytes;
  - installed V2 SHA-256:
    `3DCF36634AC7F7BF749ED0323C8CFA62F55836D5B52072D05A401D10E35FA56A`.
- The previous V2 executable is retained as
  `IiqWorksToolbox-V2-Preview.before-crud-cockpit-fix.20260803-142354.exe`.
- V1 remains unchanged with SHA-256
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
  No commit, push, tag, GitHub release or update-manifest change was performed.

## Frozen Source and Candidate Artifacts

- Frozen source commit:
  `df05fd0501d013d084f27750bd7366df47d7b522`
- Local annotated milestone tag: `v1-milestone-1.12.1.0`
- Release executable:
  - size: `513024` bytes
  - SHA-256: `701043798A09690631463B416FB09B443541E72744343C3B91C9B9AEE4E1E77B`
- Portable ZIP:
  - size: `228662` bytes
  - SHA-256: `DDA87FB4CB71148591DA9521FC098DBDDCDB20CA921CEC5B7C79A075498FFAE6`
- Portable folder manifest SHA-256:
  `E0BB47F4FC85B1E327A97FFB44B02A2D99400F187F98F47CEBD18371D4895E71`
- Candidate update manifest SHA-256:
  `DCBF88220B6523BE8339E9585BA81E194DEE038F53AA4C58E1DC95F2E76D5D36`
- The release script generated all of these from the clean frozen commit and
  completed build, `81/81` tests and isolated package smoke in one pass.
- The tag and branch remain local in this freeze slice; no push, pull request
  update, stable tag or GitHub Release publication was performed.

## Known Limitations and Manual Gates

- KDM authentication bootstrap is implemented in V2: a known site username is
  entered before the password, then one authenticated query validates the
  binding and reads the user list. A real credential is still required for the
  final local user gate; realtime/report actions remain disabled until that
  validation succeeds in the current window.
- A successful authenticated Cockpit live batch still requires the user to log
  in and approve a small download.
- The VC cleanup safety boundary is deterministic-tested, but a real stop must
  remain a separate user-confirmed action after the project is saved.
- A zero-thread process object can remain visible to Windows after the process
  has already terminated. It cannot be killed again; removal of that OS object
  may require the holding session to end or Windows to restart.
- The V2 workbench now has deterministic refresh coverage and a successful
  real service-level CRUD loop. A short desktop UI acceptance is still useful
  to confirm the visible selection/current marker and styled prompts.
- The restored configuration-switch route has been exercised through the real
  profile service; only its desktop interaction presentation remains a user
  acceptance item.
- V1 and V2 still share real Sim/Cockpit/profile/settings data. Do not run write
  operations from both executables at the same time.

## Privacy Boundary

- Never commit controller/customer addresses, instance identifiers, usernames,
  passwords, product keys, serial numbers, screenshots, diagnostic archives,
  Cockpit sessions or machine-specific absolute paths.
- Sanitized fixtures, the public anti-misclick password and the explicitly
  approved KUKA work support email are allowed.

## V2 Dependency-Aware Install and Progress

- V2 now reads package prerequisites from each KOP's official
  `MetaData.xml`. Only supported `Option` dependencies that are not marked
  `IgnoreDependencyInSimOptionManagement` participate in installation;
  `Application` entries remain compatibility declarations and are never
  treated as installable packages.
- Dependency resolution is recursive and deterministic. It selects the
  highest compatible local version, orders prerequisites before dependents,
  skips compatible packages already present in the profile, and fails closed
  on a missing package, invalid range, dependency cycle or installed version
  conflict. It never performs an implicit version replacement.
- The real local repository contains eight active `Option` dependency records:
  EthernetKRL -> CommonApplicationMessage, GripperControl -> UserTech,
  PLC UNI Runtime -> UI Creator, and three UI Creator versions -> UI. All
  eight explicitly participate in Sim option management.
- Profile binding now scans and hashes only the selected package families
  instead of the complete repository. The resolved prerequisite chain is sent
  to Cockpit once as one topologically ordered batch, then every package and
  the profile read-back are verified.
- The V2 workbench preflights the dependency plan before confirmation and
  displays the exact prerequisite list and install order. A KUKA-orange custom
  progress bar shows determinate preparation/verification stages and an honest
  indeterminate animation while Cockpit's synchronous install endpoint is
  blocking. No unsupported percentage is invented. The themed confirmation
  dialog expands vertically for dependency details.
- Final local verification:
  - Release rebuild: `0` warnings, `0` errors;
  - deterministic integration suite: `119/119` passed;
  - dependency, version-conflict, missing-package, cycle, ignored-in-Sim and
    monotonic-progress paths passed;
  - horizontal V2 render passed visual review;
  - portable package completed isolated install/uninstall smoke.
- The verified candidate is staged, not active, at
  `%LOCALAPPDATA%\Programs\IiqWorksToolbox-V2-Preview\IiqWorksToolbox-V2-Preview.pending.exe`:
  size `697344` bytes, SHA-256
  `41E02240CF93D70B333649F1EBAFC48545693618EB76F5094F1B412C0A927894`.
  The active V2 executable remains the prior `662528`-byte build with SHA-256
  `3DCF36634AC7F7BF749ED0323C8CFA62F55836D5B52072D05A401D10E35FA56A`
  because both V2 and iiQWorks.Sim were open at the deployment boundary.
- Read-only live status at that boundary showed one active local profile, five
  healthy profiles, an available repository and a real iiQWorks.Sim blocker.
  No profile, Cockpit package, active configuration or process was mutated.
- V1 remains unchanged with SHA-256
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
  Nothing was committed, pushed, tagged, published or added to the public
  update manifest.

## Installed V2 Dependency Acceptance and KDM Authentication Bootstrap

- The dependency-aware candidate is now the active separate desktop V2
  preview. The previous V2 executable is retained as
  `IiqWorksToolbox-V2-Preview.before-kdm-auth-flow.20260803-163952.exe`.
- A real disposable-profile loop passed while Cockpit's desktop UI was closed:
  create -> switch -> install the declared prerequisite followed by the target
  package -> verify both profile bindings -> remove target -> remove
  prerequisite -> restore the original profile -> delete the disposable
  profile. The complete guarded loop took about 92 seconds and left no test
  profile or package binding behind.
- KDM live evidence on the installed copy:
  - local controller discovery succeeded and returned six host-bound instances;
  - an unauthenticated user query was rejected immediately, did not time out
    and emitted no raw vendor output through the smoke interface;
  - official Controller Manager resources identify `Administrator` and
    `Operator` as roles, not guaranteed login usernames.
- The V2 diagnostics UI no longer waits for an unauthenticated user list before
  enabling password entry. After selecting an instance, the operator may type
  a site username or choose a candidate, enter the password locally, and use
  `验证并读取用户`. Successful validation binds the typed user to that exact
  instance and enables realtime/report commands; changing username/password
  invalidates the binding. Passwords are never stored or logged, and the
  command connection secret is cleared in `finally`.
- Final verification:
  - Release rebuild: `0` warnings, `0` errors;
  - deterministic integration suite: `119/119` passed;
  - installed shell, workbench, dependency-planning, progress,
    profile-refresh and Cockpit-readiness probes all passed;
  - installed diagnostics render passed visual review;
  - active V2 size: `702976` bytes;
  - active V2 SHA-256:
    `156953030A30D267CA48835C880DE64724B1B89CC7EA4CAFD98F0A36ECC7E299`.
- V1 remains unchanged with SHA-256
  `27E40EA7D39F8E04A3FC5E4E7DCAA3745E106ABEF40218EF95DB1B79ADD52F52`.
  No commit, push, tag, GitHub release or public update-manifest change was
  performed.

## Installed V2 KDM Group-Identity Correction

- The installed Controller Manager is currently presenting the seven official
  group identities. Its localized role labels are display text; the exact CLI
  login names are lowercase: `operator`, `user`, `expert`,
  `safety-maintenance-technician`, `administrator`, `it-configurator` and
  `identity-manager`.
- The prior title-cased candidates `Administrator` and `Operator` were wrong
  for group-identity login. V2 now offers all seven exact lowercase names and
  still permits manual entry for installations configured for individual
  users.
- A Cockpit online-repository account/email is a separate authentication
  system and must not be offered as a KDM controller identity. No password was
  read, inferred, persisted, logged or placed in project memory.
- Invalid authentication clears the password field and explains the username
  format without exposing raw vendor output. Successful validation remains
  bound to the explicitly selected host and instance for the current window.
- Final verification:
  - Release rebuild: `0` warnings, `0` errors;
  - focused credential-flow checks: `4/4` passed;
  - deterministic integration suite: `119/119` passed;
  - all six installed V2 offline probes passed;
  - installed diagnostics render passed visual review;
  - active V2 size: `702976` bytes;
  - active V2 SHA-256:
    `84085B1CCB085D978F84753D5E06C25013D0043DE5188E6BFA127D79F8606D51`;
  - rollback copy:
    `IiqWorksToolbox-V2-Preview.before-kdm-group-users.20260803-171151.exe`.
- V1 remains unchanged. Nothing was committed, pushed, tagged, published or
  added to the public update manifest.

## V2 KDM Authentication/Authorization Separation Candidate

- The previous real attempt still failed after correcting the group username.
  The installed V2 had incorrectly used privileged `users show` as the login
  gate, so a valid identity without user-management permission could be
  reported as an invalid username/password.
- V2 now validates credentials first with the official read-only
  `controllers getrealtimeinstance` command. Only after that succeeds does it
  attempt `users show`; denial or temporary failure of the user-list command
  no longer invalidates the authenticated diagnostic session.
- Authentication failures are sanitized into separate categories: invalid
  credentials, throttled/locked login, permission denied, unreachable target,
  timeout and unclassified command failure. Raw vendor output and secrets are
  never placed in UI, smoke output or audit records.
- A compiled fake `kdmc.exe` plus reflection harness now exercises the real
  child-process boundary. It proves that a synthetic password containing
  leading/trailing spaces, quotes, Unicode and a backslash arrives byte-for-
  character intact, is cleared afterwards and never appears in output or
  audit logs. Success, user-list denial, invalid credentials, throttling and
  unreachable-target paths are deterministic-tested.
- Final internal verification:
  - Release rebuild: `0` warnings, `0` errors;
  - focused process/authentication checks: `4/4` passed;
  - deterministic integration suite: `120/120` passed;
  - all six V2 offline probes passed;
  - offscreen diagnostics render passed as part of the full suite;
  - candidate size: `708608` bytes;
  - candidate SHA-256:
    `31042BD7CFF1A5A493576866046527A80006C3A5726CED698326F685A6CD7B08`.
- After the user closed V2 normally, the verified candidate replaced the
  active V2 without GUI control or process termination. The rollback copy is
  `IiqWorksToolbox-V2-Preview.before-kdm-auth-separation.20260803-174644.exe`.
- All six probes passed again against the installed executable. A portable V2
  Preview colleague-test ZIP also passed isolated install, shortcut, hash and
  uninstall verification:
  - file: `iiQWorks-Sim-Toolbox-V2-Preview-20260803-175439.zip`;
  - size: `298691` bytes;
  - SHA-256:
    `D29882BEBA28ABBEDDCAEFF01A81ABE388B22C6F9C7560A7F9177109670C98A4`;
  - archive file count: `19`; sensitive/local evidence entries: `0`.
- V1 is frozen and out of scope. It was not built, copied, replaced or added
  to the update plan. The V2 branch and colleague-test package are approved
  for GitHub/test distribution; the stable update manifest remains unchanged.
