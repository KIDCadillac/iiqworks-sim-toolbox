# TODO

Last updated: 2026-08-03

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

- [ ] Merge the `1.14.0.0` V2 UI candidate after GitHub CI passes.
- [ ] Publish tag `v1.14.0.0` as a non-prerelease GitHub Latest Release only
      after its downloaded ZIP passes exact size/hash, identity, isolated
      install/uninstall and update-rollback smoke verification.
- [ ] Promote the verified public asset metadata only to
      `update/v2-preview.json`; keep `update/latest.json` byte-identical for V1.
- [ ] Run the public `1.13.0.0` V2 executable with `--check-update` and confirm
      it reports public `1.14.0.0` as available on channel `preview`. Also
      confirm the `1.14.0.0` executable reports itself up to date.
- [ ] Have one colleague install the GitHub Latest ZIP with
      `Install-V2-Preview.ps1` and report only launch/update success or a
      sanitized failure message; do not share local paths, profiles or KDM
      identifiers.
- [ ] Confirm V2 opens directly on `配置切换` and the horizontal configuration
      workbench keeps visible selection/current markers after refresh.
- [ ] Visually confirm one dependency-bearing install shows the prerequisite
      order, an active indeterminate Cockpit stage and `100%` only after
      profile read-back. The service-level install/remove loop already passed;
      do not repeat it unless the visible UI is under test.
- [ ] Cancel one styled add/remove confirmation and verify zero changes.
- [ ] While Cockpit is logged in, optionally verify one small package through
      download -> explicit local import -> refresh -> drag into configuration.

## P1 - Diagnostics Reports

- [ ] After the KDM credential gate passes, validate the report-list command
      with sanitized output.
- [ ] Implement and test report creation/download as one separate reversible
      slice; keep credentials memory-only and raw vendor output out of logs/UI.

## P2 - Deferred Hardening

- [ ] Bind VC UAC authorization and target ownership to the requesting user's
      SID so alternate-credential elevation fails with an explicit category.
