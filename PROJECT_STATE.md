# Project State

Last updated: 2026-08-02

## Current Position

- Repository: `KIDCadillac/iiqworks-sim-toolbox`
- Freeze branch: `codex/v1-freeze`
- Pre-freeze parent: `cac0cb2a2d6e9cc90a039af59ab7a6778aecca01`
- V1 freeze candidate: `1.12.1.0`
- Public stable release remains `v1.10.0.0` until the V1 candidate passes the
  remaining user-confirmed live gates and is published with matching assets.
- The tracked stable update manifest has been restored locally to the real
  public `v1.10.0.0` ZIP size and SHA-256. This correction is not public until
  the branch is reviewed and merged.
- This branch is the source boundary between the functional-validation V1 and
  the planned product-architecture V2. No V2 UI implementation is present.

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
  Sim executable path, session and nonzero start-time fingerprint.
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

The exact freeze commit, milestone tag and final candidate artifact hashes are
recorded after the clean-commit release pass.

## Known Limitations and Manual Gates

- KDM authenticated user bootstrap, realtime reads and report workflows are
  incomplete and remain disabled.
- A successful authenticated Cockpit live batch still requires the user to log
  in and approve a small download.
- The VC cleanup safety boundary is deterministic-tested, but a real stop must
  remain a separate user-confirmed action after the project is saved.
- Overall UI visual QA and the product-oriented V2 navigation are not part of
  this V1 freeze.

## Privacy Boundary

- Never commit controller/customer addresses, instance identifiers, usernames,
  passwords, product keys, serial numbers, screenshots, diagnostic archives,
  Cockpit sessions or machine-specific absolute paths.
- Sanitized fixtures, the public anti-misclick password and the explicitly
  approved KUKA work support email are allowed.
