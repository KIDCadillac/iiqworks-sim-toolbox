# TODO

Last updated: 2026-08-02

Only unfinished work is listed here.

## P0 - V2 First Slice

- [ ] Create a V2 application shell with left navigation and semantic routes.
- [ ] Introduce an immutable read-only `WorkspaceContext`.
- [ ] Host the existing V1 pages without changing their business logic.
- [ ] Add deterministic shell/navigation rendering checks and stop.

## P1 - V1 Live and Publication Gates

- [ ] Perform one user-confirmed real VC Engine stop after the project is saved.
- [ ] Log in to Cockpit and run one small live batch download.
- [ ] Push the freeze branch and complete review/CI without directly changing
      public `main`.
- [ ] Publish the exact tagged GitHub asset and verify its downloaded hash/size.
- [ ] Only then update stable `update/latest.json` to `1.12.1.0`.

## P2 - Deferred Diagnostics

- [ ] Resolve the official KDM authentication bootstrap.
- [ ] Implement authenticated realtime reads for the selected bound target.
- [ ] Implement report creation, listing and download with sanitized fixtures.
- [ ] Keep credentials memory-only and keep raw vendor output out of logs/UI.
