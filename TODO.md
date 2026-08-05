# TODO

Last updated: 2026-08-05

Only unfinished work is listed here.

## P0 - KDM Local Credential Gate

- [ ] Open the installed desktop V2, choose a Controller Manager host, read
      instances and explicitly select one instance.
- [ ] For the current group-user setup, select `administrator` for the
      displayed `管理员` role, enter the real group password locally and click
      `验证登录`. Do not use `Administrator`, a localized role label or a
      Cockpit online account. Do not send, log or store the password.
- [ ] Confirm either authenticated success or record only the sanitized
      failure category. Lack of user-list permission must not be treated as
      failed login. Do not capture raw KDM output, addresses, instance
      identifiers or usernames.
- [ ] If exact credentials still fail, stop repeated attempts and check for a
      throttled/locked login before using Controller Manager's Identity Manager
      recovery flow as a separate user-authorized task.
- [ ] After successful validation, run one realtime read for the same bound
      instance. Keep report creation/download as a separate bounded task.

## P0 - Sim Startup User Gate

- [ ] Launch iiQWorks.Sim once with the restored normal profile.
- [ ] If it does not reach the main window, record only the exact visible
      stage/message and stop; do not mutate another profile first.
- [ ] After Sim starts, save and close it normally before any further V2 write.

## P0 - VC Hotfix User Gate

- [ ] Confirm the different-session zero-window VC process object is not
      offered as an actionable blocker.
- [ ] When a genuinely active Engine remains after the project is saved and
      closed, perform one explicit user-confirmed stop from the toolbox.

## P1 - V2 Desktop Acceptance

- [x] After V2 was closed, install the verified UI/KDM candidate silently with
      a rollback copy. The installed fake-CLI, workbench and shell probes pass;
      no window was launched or foregrounded.
- [ ] Visually check the lower-left current-configuration card, online queue
      button, settings labels and diagnostic report page at normal and minimum
      window sizes.
- [ ] Launch V2 normally, minimize it, click the same desktop shortcut again
      and confirm the original window restores/activates while Task Manager
      shows only one V2 GUI process. Repeat once while maximized and confirm it
      stays maximized. The cross-process no-window probe already passes.
- [x] Restore move/resize behavior for the borderless main window: header/title
      dragging, maximized restore-drag, and a capture-based eight-direction
      resize loop with minimum/maximum clamping are covered by the V2 shell
      probe. Do not regress to hit testing without actual bound updates.
- [x] Remove the native bright frame and rebalance header/navigation/table
      typography. Default/minimum header geometry, full resource types and
      overflow-only dialog scrolling are locally verified.
- [x] Merge the `1.14.0.0` V2 UI candidate after GitHub CI passes.
- [x] Publish tag `v1.14.0.0` as a non-prerelease GitHub Latest Release only
      after its downloaded ZIP passes exact size/hash, identity, isolated
      install/uninstall and update-rollback smoke verification.
- [x] Promote the verified public asset metadata only to
      `update/v2-preview.json`; keep `update/latest.json` byte-identical for V1.
- [x] Run the public `1.13.0.0` V2 executable with `--check-update` and confirm
      it reports public `1.14.0.0` as available on channel `preview`. Also
      confirm the `1.14.0.0` executable reports itself up to date.
- [ ] Have one colleague install the GitHub Latest ZIP with
      `Install-V2-Preview.ps1` and report only launch/update success or a
      sanitized failure message; do not share local paths, profiles or KDM
      identifiers.
- [ ] After the local icon-first slice is explicitly published, have one
      colleague confirm the five-route navigation, icon-only routine controls,
      visible middle trash target, official system glyphs and equal labeled
      `本地` / `在线` source controls.
- [ ] In that acceptance pass, download one non-KOP resource (for example OS
      or VCMX) and confirm it remains downloadable but is not offered as a KOP
      configuration import.
- [ ] Confirm the installed local source shows all real resource types, groups
      multiple versions under one resource, switches the exact version, shows
      the cached description, opens the selected folder and enables
      configuration install only for verified KOP records. Confirm both local
      and online filters show the bilingual type labels.
- [ ] Confirm V2 opens directly on `配置切换` and the horizontal configuration
      workbench keeps visible selection/current markers after refresh.
- [ ] Visually confirm one dependency-bearing install shows the prerequisite
      order, an active indeterminate Cockpit stage and `100%` only after
      profile read-back. The service-level install/remove loop already passed;
      do not repeat it unless the visible UI is under test.
- [ ] Cancel one styled add/remove confirmation and verify zero changes.
- [ ] While Cockpit is logged in, drag one small online KOP at an explicitly
      selected version directly into a disposable configuration. Confirm the
      guarded download -> validation -> central import -> prerequisite plan ->
      themed confirmation -> bind/install chain and then remove it normally.
- [ ] Ctrl/Shift-select at least two online resources with explicit versions,
      click the new adjacent queue button, open the existing batch manager and
      confirm both exact versions appear once. Then run one batch download and
      confirm each exact version appears in the refreshed local catalog.
      Include one non-KOP resource and confirm it is downloadable but cannot be
      dragged into a KOP configuration.

## P1 - Diagnostics Reports

- [ ] After the KDM credential gate passes, validate the real report-list
      command with sanitized output. Combined `name=value` transport is already
      covered by an isolated cross-process regression.
- [ ] Against a disposable/approved instance, create one diagnostic package
      using its real Storage ID (normally the configured `KUKA-DATA`). Confirm
      the corrected `-target_instances=<id1;id2>` transport passes vendor
      parsing, then download one named report. Confirm the selected destination
      contains the expected file; keep credentials memory-only and raw vendor
      output out of notes/logs.

## P2 - Deferred Hardening

- [ ] Bind VC UAC authorization and target ownership to the requesting user's
      SID so alternate-credential elevation fails with an explicit category.
