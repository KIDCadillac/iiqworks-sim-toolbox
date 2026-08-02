# Handoff

Last updated: 2026-08-02

## Repository Snapshot

- Repository: `KIDCadillac/iiqworks-sim-toolbox`
- Freeze branch: `codex/v1-freeze`
- Pre-freeze parent: `cac0cb2a2d6e9cc90a039af59ab7a6778aecca01`
- Candidate file version: `1.12.1.0`
- Last public stable release: `v1.10.0.0`
- V1 is the functional-validation milestone; V2 is the product/UI architecture
  phase and has not started.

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

After the freeze is recorded, start V2 with one bounded task only:

1. Add a new application shell with semantic route IDs, left navigation and a
   read-only `WorkspaceContext`.
2. Host the existing V1 panels unchanged behind the new shell.
3. Do not yet merge local/online repository data or change write operations.
4. Prove the same V1 status can render through the new shell, then stop.

Do not resume the old KDM authentication task automatically; it remains a
separate V1 limitation unless the user explicitly prioritizes it.

## V2 Architecture Guardrails

- Keep .NET Framework 4.8 and WinForms for this migration.
- Do not rewrite tested business services while changing navigation.
- Introduce an immutable workspace snapshot before allowing asynchronous tasks
  and Sim-version switching to coexist.
- Configuration Profile, license state and KDM targets are not generic
  repository resources.
- Keep download, central-repository import and profile binding as three explicit
  lifecycle stages.
- Never run V1 and V2 write implementations against the same target.

## Remaining Release Gates

- User-confirmed real VC stop after saving the project.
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
