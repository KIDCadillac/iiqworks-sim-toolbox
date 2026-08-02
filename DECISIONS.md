# Decisions

Last updated: 2026-08-02

## Active Technical Decisions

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
- Start V2 with an application shell and immutable workspace context while
  hosting existing panels unchanged. Do not combine navigation redesign with
  a backend rewrite.
- Keep download, repository import and Profile binding as distinct resource
  lifecycle states. Only resources with an explicit capability may be bound to
  a configuration.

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
- Immediately before `Kill()`, reopen the PID and require: same Windows user SID as the helper, exact process name, exact executable under a detected/bound Sim install root, recorded session, and an exact nonzero start-time fingerprint. Fail closed when any value is missing or unreadable.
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
- Use non-editable selectors for host, controller/VRC instance, and instance user. Do not auto-select the first instance/user.
- Give every instance selector item a stable ordinal plus name/container/state. Never display an identifier as the fallback label; use `未命名实例` when the vendor name is absent.
- Bind selection state by object reference across host -> instance -> user. Clear all downstream selections, password, and target-bound output when an upstream object changes, and reject async results whose captured host/instance is no longer current.
- Build user discovery as exactly four canonical tokens: `-users`, `-show`, `-address=<selected-instance-host>`, and `-timeout=20`. Do not invent an instance-ID option and do not attach credentials during the unauthenticated discovery phase.
- Treat the vendor user query as host-scoped while binding each parsed `DeviceManagerInstanceUser` to the explicitly selected instance in application memory.
- Parse the confirmed `### USERS ###` / `USER: <value>` line format, not a table. Ignore `<unknown>`, allow non-control Unicode values, deduplicate case-insensitively, and sort deterministically.
- Do not expose raw user-query output in the result model, UI, smoke output, or audit log.
- Select the instance user before enabling password entry; never persist the password. The local KDM currently rejects unauthenticated enumeration, so resolve the official authentication bootstrap in a separate slice instead of silently restoring manual-user fallback.
- Keep realtime and report actions disabled until authenticated user discovery and target binding are proven.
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

## Rejected or Deprecated Approaches

- ARP/NIC/subnet discovery for KDM hosts.
  - Rejected because it surfaces gateways, broadcasts, link-local addresses, and unrelated devices.
- Treating every detected IP as a controller or diagnostic-report target.
- Manual free-form instance identifiers as the main user flow.
- Editable host/user fallbacks and automatic first-instance/first-user selection.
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
