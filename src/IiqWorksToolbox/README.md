# iiQWorks.Sim Plugin Toolbox

Portable Windows companion utility for the iiQWorks.Sim plugin workflow.

It consolidates nine operator workflows:

1. standalone product-key activation;
2. safe switch between product-key and credential licensing modes;
3. visual KOP option-profile inspection and next-start selection;
4. `.kop` installation and active-profile package removal;
5. central repository inventory with exact package version, declared
   controller/Sim compatibility, SHA-256, size, and profile references;
6. authenticated Cockpit online-catalog browsing, exact-version selection,
   dependency inspection, and sequential multi-version download queues;
7. license status, renewal, deactivation, replacement, network-server,
   floating borrow, and return operations through the vendor command-line
   utility;
8. auto-discovered paths with portable, per-machine manual overrides;
9. direct per-profile access to the matching `OptionProfiles/*.profile`
   location in Windows Explorer.

At startup the toolbox discovers the current user's KUKA data, installed
iiQWorks.Sim versions, the matching `AppConfig`, and the newest Cockpit
`connectioninfo.json`. When multiple Sim versions exist, it selects the
highest valid version. No Windows username, Program Files path, AppConfig
minor version, or Cockpit port is embedded in the release.

The stable profile family (`1.2`, `1.3`, and future families) is kept separate
from the installed product build. The full build is read from KUKA's installed
application metadata and displayed automatically, for example
`1.3.0.7080`. A profile/configuration directory without a real application
binary is labelled `仅配置` and is not reported as installed.

If iiQWorks.Sim, its license utility, user data, or the package repository is
not found, the toolbox reports `not installed/not found` instead of failing.
The Paths page lets the operator select each location. These overrides are
stored only in the current user's local application data and can be reset to
automatic discovery.

The repository manager discovers the active
`KUKA/iiQWorks/OptionPackages` tree under the Windows Public directory or
ProgramData, lists every real package/version directory, ignores quarantine
and backup roots prefixed with `_`, and correlates each version with all local
Sim profiles. Existing repository versions can be installed into a selected
profile through Cockpit. Repository files are never deleted by the toolbox.

The Online Download page uses the local iiQWorks.Cockpit background service,
but does not require the Cockpit main window. When the service is unavailable,
the toolbox discovers and starts the installed vendor
`Service/Kuka.Cockpit.Service.exe` hidden, waits for its dynamic local port, and
then reads the vendor-generated authorization URL from `Login/getLoginUrl`.
Only an HTTPS KUKA-domain URL is opened in the Windows default browser. The
toolbox does not launch `Kuka.Cockpit.exe`, does not use a generic web-login
fallback, and never reads, stores, logs, or forwards KUKA account credentials
or the signed login URL.

Catalog visibility is independent from download authorization. If Cockpit's
live `GetIndex` endpoint is unavailable or the local background service is not
yet logged in, the toolbox reads Cockpit's own newest official
`IndexCache/SoftwareRepositoryIndex_*.json`. This keeps the complete cached
catalog, exact versions, filenames, types, tags, and checksums visible without
opening the Cockpit main UI. It is not a hard-coded or toolbox-maintained
catalog. Downloads remain disabled until `Login/loggedin` reports an
authenticated local service session.

When live access is available, the page reads `GetIndex`, fetches the selected
package version's `ItemDetails`, displays every dependency interval declared by
the vendor, and allows multiple exact versions to be queued. Downloads run
sequentially through `DownloadPackage`, support cancellation, and are accepted
only after the returned file exists, its SHA-256 matches, and an embedded KOP
manifest agrees with the selected name/version. Downloading never installs the
package into a Sim profile automatically.

Package identity comes from the KOP's own `MetaData.xml`, not from its file or
directory name. The repository page preserves the complete package version
such as `7.2.4.7` and the exact declared application dependency intervals such
as `KSS [9.2;10.0)` and `iiQWorks.Sim [1.2;2.0)`. Missing declarations are
shown as `未声明`; a repository folder that disagrees with the embedded
package name or version is treated as an error and cannot be installed.

The profile switcher changes only the `OptionProfile/@ProfileName` pointer in
the discovered `app.config`. It does not edit package directories, KOP
archives, controller payloads, or open iiQWorks.Sim projects.

Each profile row also has a compact orange folder button. It opens the current
Sim version's `OptionProfiles` directory and selects that row's exact
`.profile` file. This read-only navigation remains available while Sim is
running; the path is normalized and must remain inside the discovered profile
root.

Package installation uses Cockpit's `InstallIntoSoftwareRepo` and
`InstallIntoSim` endpoints. Removal is deliberately profile-scoped: the
selected reference is removed only from the active profile, the complete
profile is backed up, and the central repository copy is preserved.

Every mutation:

- refuses to run while `VisualComponents.Engine`,
  `VisualComponents.Engine.Launcher`, `VisualComponents.Engine.Headless`, or
  `SimScriptRunner` is active;
- creates a timestamped backup;
- writes through a same-directory temporary file;
- rereads the result and restores the backup if verification fails.

The only process-termination feature is an explicit, default-cancel cleanup of
residual `VisualComponents.Engine` instances after the engineering project has
been saved and closed. It never targets Launcher, Headless, SimScriptRunner,
lookalikes, or unselected instances, and it revalidates user, exact name,
approved Sim path, session, and start time immediately before termination.
License keys are cleared from the UI
and are never saved or written to the application log. Status output masks
all detected product keys. Every license mutation requires the exact lowercase
operator password `kuka`; elevated helper calls additionally require a
random, single-use authorization file that expires after three minutes.
Entering the license workspace shows a safety notice on each tab entry.
Read-only status inspection and refresh remain password-free; only important
state-changing operations enter the timed warning and password flow.
The UI distinguishes standalone product keys, network servers, account
credentials/subscriptions, and the offline-borrow state. Network mode is
selected only when the vendor output explicitly reports `Use network server:
True` (or a legacy output supplies a non-empty server host); the word `server`
alone is never treated as evidence. Both four-by-four and the current
five-five-five-one product-key shapes are recognized and masked. Duplicate
product names are diagnosed by active versus other state, so an inactive
historical record is not reported as a second active license. Borrow is
explicitly shown as a temporary state rather than a fourth permanent activation
method.

License UI cache maintenance is fail-closed and recoverable. It discovers only
license-specific `EBWebView` directories, never guesses a path, never touches
the real `AppLicense` store, and excludes the Cockpit WebView session so an
operator is not logged out. Selected cache directories are moved to a
timestamped backup and restored automatically if the operation fails.

## Build

The build first regenerates the multi-size orange-and-white application icon,
then embeds it into the executable. The installed desktop shortcut and the
custom title bar both use this embedded icon; no machine-local icon path is
required.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File `
  .\iiqworks_sim_plugin\tools\build_iiqworks_toolbox.ps1
```

## Read-only smoke

```powershell
.\iiqworks_sim_plugin\tools\IiqWorksToolbox\bin\Release\IiqWorksToolbox.exe `
  --smoke
```

## Portable package

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File `
  .\iiqworks_sim_plugin\tools\package_iiqworks_toolbox.ps1
```

The generated ZIP contains the executable, one-click install/uninstall entry
points, a Chinese operator readme, and a SHA-256 manifest. The target computer
does not need this repository, Python, Visual Studio, or the .NET SDK. It needs
Windows x64 and .NET Framework 4.8+. Without iiQWorks.Sim the toolbox opens in
diagnostic mode and allows the operator to configure paths.

## Test-only sandbox switch

The `--sim-root` option redirects all profile reads and writes to a test root.
It is used by the automated tests so the real iiQWorks.Sim configuration is
not modified.
