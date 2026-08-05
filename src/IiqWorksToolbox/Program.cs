using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal static class Program
    {
        private static readonly IntPtr PerMonitorAwareV2 = new IntPtr(-4);
        private static bool dpiCompatibilityAttempted;
        private static bool dpiCompatibilityEnabled;

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetProcessDpiAwarenessContext(
            IntPtr dpiContext);

        [STAThread]
        private static int Main(string[] args)
        {
            TryEnablePerMonitorV2Dpi();
            ConfigureConsoleEncoding();
            try
            {
                return MainCore(args);
            }
            catch (Exception ex)
            {
                ToolboxAuditLog.Write(
                    "application",
                    "unhandled-error",
                    false,
                    ex.GetType().Name + ": " + ex.Message);
                Console.Error.WriteLine(ex.ToString());
                return 10;
            }
        }

        private static void TryEnablePerMonitorV2Dpi()
        {
            dpiCompatibilityAttempted = true;
            try
            {
                dpiCompatibilityEnabled = SetProcessDpiAwarenessContext(
                    PerMonitorAwareV2);
            }
            catch (Exception)
            {
                // App.config remains the primary .NET Framework DPI policy.
                // This compatibility call must never block startup on systems
                // where the Windows 10 API is unavailable or already fixed.
                dpiCompatibilityEnabled = false;
            }
        }

        private static void ConfigureConsoleEncoding()
        {
            try
            {
                var utf8 = new UTF8Encoding(false);
                Console.SetOut(new StreamWriter(
                    Console.OpenStandardOutput(),
                    utf8)
                {
                    AutoFlush = true,
                });
                Console.SetError(new StreamWriter(
                    Console.OpenStandardError(),
                    utf8)
                {
                    AutoFlush = true,
                });
            }
            catch (IOException)
            {
            }
        }

        private static int MainCore(string[] args)
        {
            var options = ParseArguments(args);
            if (options.ContainsKey("self-test-dpi-compatibility"))
            {
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    attempted = dpiCompatibilityAttempted,
                    enabled = dpiCompatibilityEnabled,
                    safeFallback = true,
                    context = "PerMonitorV2",
                }));
                return dpiCompatibilityAttempted ? 0 : 1;
            }
            if (options.ContainsKey("single-instance-probe-secondary"))
            {
                return RunSingleInstanceSecondaryProbe(
                    GetOption(options, "single-instance-probe-secondary"));
            }
            if (options.ContainsKey("self-test-single-instance"))
            {
                return RunSingleInstanceProbe();
            }
            if (options.ContainsKey("self-test-v2-workbench"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return RunV2WorkbenchProbe();
            }
            if (options.ContainsKey("configuration-switch-preview"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return RunV2ConfigurationSwitchPreviewScreenshot(
                    GetOption(options, "screenshot"));
            }
            if (options.ContainsKey("message-dialog-preview"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return RunMessageDialogPreviewScreenshot(
                    GetOption(options, "screenshot"));
            }
            if (options.ContainsKey("workbench-preview"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return RunV2WorkbenchPreviewScreenshot(
                    GetOption(options, "screenshot"),
                    string.Equals(
                        GetOption(options, "workbench-source"),
                        "online",
                        StringComparison.OrdinalIgnoreCase),
                    string.Equals(
                        GetOption(options, "workbench-profile"),
                        "inactive",
                        StringComparison.OrdinalIgnoreCase));
            }
            if (options.ContainsKey("self-test-v2-shell"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                return RunV2ShellProbe();
            }
            if (options.ContainsKey("self-test-update-channel-isolation"))
            {
                var stableCacheRoot =
                    ToolboxUpdateService.DefaultStableUpdateRoot;
                var previewCacheRoot =
                    ToolboxUpdateService.DefaultPreviewUpdateRoot;
                var stableInstallRoot =
                    ToolboxUpdateService.DefaultStableInstallRoot;
                var previewInstallRoot =
                    ToolboxUpdateService.DefaultPreviewInstallRoot;
                var stableTargetExecutable = Path.Combine(
                    stableInstallRoot,
                    "IiqWorksToolbox-" +
                        new ToolboxUpdateService().CurrentVersion +
                        ".exe");
                var previewTargetExecutable =
                    ToolboxUpdateService.DefaultPreviewTargetExecutable;
                var manifestUrlsDistinct = !string.Equals(
                    ToolboxUpdateService.StableManifestUrl,
                    ToolboxUpdateService.DefaultManifestUrl,
                    StringComparison.OrdinalIgnoreCase);
                var cacheRootsDistinct = !string.Equals(
                    stableCacheRoot,
                    previewCacheRoot,
                    StringComparison.OrdinalIgnoreCase);
                var installRootsDistinct = !string.Equals(
                    stableInstallRoot,
                    previewInstallRoot,
                    StringComparison.OrdinalIgnoreCase);
                var targetExecutablesDistinct = !string.Equals(
                    stableTargetExecutable,
                    previewTargetExecutable,
                    StringComparison.OrdinalIgnoreCase);
                var previewUsesDedicatedInstaller = string.Equals(
                    ToolboxUpdateService.PreviewInstallerName,
                    "Install-V2-Preview.ps1",
                    StringComparison.Ordinal);
                var stableInstallerNotInvoked =
                    !ToolboxUpdateService
                        .PreviewApplyScriptInvokesStableInstaller;
                var success = manifestUrlsDistinct &&
                    cacheRootsDistinct &&
                    installRootsDistinct &&
                    targetExecutablesDistinct &&
                    previewUsesDedicatedInstaller &&
                    stableInstallerNotInvoked;
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    stableManifestUrl = ToolboxUpdateService
                        .StableManifestUrl,
                    previewManifestUrl = ToolboxUpdateService
                        .DefaultManifestUrl,
                    stableCacheRoot,
                    previewCacheRoot,
                    stableInstallRoot,
                    previewInstallRoot,
                    stableTargetExecutable,
                    previewTargetExecutable,
                    manifestUrlsDistinct,
                    cacheRootsDistinct,
                    installRootsDistinct,
                    targetExecutablesDistinct,
                    previewUsesDedicatedInstaller,
                    stableInstallerNotInvoked,
                    v1WriteCount = 0,
                    realProcessStartCount = 0,
                    success,
                }));
                return success ? 0 : 13;
            }
            if (options.ContainsKey("self-test-cockpit-version-match"))
            {
                var matches = ToolboxService.CockpitVersionEquals(
                    GetOption(options, "embedded-version"),
                    GetOption(options, "requested-version"));
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        matches,
                }));
                return 0;
            }
            if (options.ContainsKey("self-test-kop-install-planning"))
            {
                return RunKopInstallPlanningSelfTest();
            }
            if (options.ContainsKey("self-test-kop-install-progress"))
            {
                return RunKopInstallProgressSelfTest();
            }
            if (options.ContainsKey("self-test-profile-refresh-sequencing"))
            {
                return RunProfileRefreshSequencingSelfTest();
            }
            if (options.ContainsKey("self-test-cockpit-service-readiness"))
            {
                return RunCockpitServiceReadinessSelfTest();
            }
            if (options.ContainsKey("self-test-vc-engine-policy"))
            {
                var allowedRoot = Path.Combine(
                    Path.GetTempPath(),
                    "iiqworks-vc-policy",
                    "iiQWorks.Sim 1.3");
                var executablePath = Path.Combine(
                    allowedRoot,
                    "VisualComponents.Engine.exe");
                const int expectedSession = 7;
                const long expectedStartTime = 638900000000000000L;
                var roots = new[] { allowedRoot };
                var fixtureRoot = Path.Combine(
                    Path.GetTempPath(),
                    "iiqworks-vc-policy-" + Guid.NewGuid().ToString("N"));
                var kukaParent = Path.Combine(fixtureRoot, "KUKA");
                var visualComponentsParent = Path.Combine(
                    fixtureRoot,
                    "Visual Components");
                var officialIiqWorks = Path.Combine(
                    kukaParent,
                    "iiQWorks.Sim 1.3");
                var officialKukaSim = Path.Combine(
                    kukaParent,
                    "KUKA.Sim 4.10");
                var officialVisualComponents = Path.Combine(
                    visualComponentsParent,
                    "Visual Components Premium OLP 4.10");
                var unrelatedProduct = Path.Combine(
                    kukaParent,
                    "Unrelated Product 1.0");
                var nestedEngineRoot = Path.Combine(
                    kukaParent,
                    "KUKA.Sim Nested Test");
                try
                {
                    foreach (var root in new[]
                    {
                        officialIiqWorks,
                        officialKukaSim,
                        officialVisualComponents,
                        unrelatedProduct,
                        Path.Combine(nestedEngineRoot, "bin"),
                    })
                    {
                        Directory.CreateDirectory(root);
                    }
                    foreach (var root in new[]
                    {
                        officialIiqWorks,
                        officialKukaSim,
                        officialVisualComponents,
                        unrelatedProduct,
                        Path.Combine(nestedEngineRoot, "bin"),
                    })
                    {
                        File.WriteAllBytes(
                            Path.Combine(
                                root,
                                "VisualComponents.Engine.exe"),
                            new byte[0]);
                    }

                    var officialRoots = VisualComponentsProcessControl
                        .FindOfficialVisualComponentsInstallRoots(new[]
                        {
                            kukaParent,
                            visualComponentsParent,
                            Path.Combine(fixtureRoot, "Other"),
                        });
                    Console.WriteLine(new JavaScriptSerializer().Serialize(new
                    {
                        exactAccepted = VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine",
                                executablePath,
                                expectedSession,
                                expectedStartTime,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        similarNameRejected = !VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine.Launcher",
                                executablePath,
                                expectedSession,
                                expectedStartTime,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        wrongSessionRejected = !VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine",
                                executablePath,
                                expectedSession + 1,
                                expectedStartTime,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        startTimeMismatchRejected = !VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine",
                                executablePath,
                                expectedSession,
                                expectedStartTime + 1,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        outsideInstallRejected = !VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine",
                                Path.Combine(
                                    Path.GetTempPath(),
                                    "outside",
                                    "VisualComponents.Engine.exe"),
                                expectedSession,
                                expectedStartTime,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        prefixTrapRejected = !VisualComponentsProcessControl
                            .IsEligibleVisualComponentsEngineTarget(
                                "VisualComponents.Engine",
                                Path.Combine(
                                    allowedRoot + "-old",
                                    "VisualComponents.Engine.exe"),
                                expectedSession,
                                expectedStartTime,
                                expectedSession,
                                expectedStartTime,
                                roots),
                        officialIiqWorksAccepted = officialRoots.Contains(
                            officialIiqWorks,
                            StringComparer.OrdinalIgnoreCase),
                        officialKukaSimAccepted = officialRoots.Contains(
                            officialKukaSim,
                            StringComparer.OrdinalIgnoreCase),
                        officialVisualComponentsAccepted = officialRoots.Contains(
                            officialVisualComponents,
                            StringComparer.OrdinalIgnoreCase),
                        unrelatedProductRejected = !officialRoots.Contains(
                            unrelatedProduct,
                            StringComparer.OrdinalIgnoreCase),
                        nestedEngineRejected = !officialRoots.Contains(
                            nestedEngineRoot,
                            StringComparer.OrdinalIgnoreCase),
                        terminatedSnapshotRejected = !VisualComponentsProcessControl
                            .ShouldOfferProcessForTermination(true, 1),
                        zeroThreadSnapshotRejected = !VisualComponentsProcessControl
                            .ShouldOfferProcessForTermination(false, 0),
                        activeSnapshotAccepted = VisualComponentsProcessControl
                            .ShouldOfferProcessForTermination(false, 1),
                    }));
                    return 0;
                }
                finally
                {
                    try
                    {
                        Directory.Delete(fixtureRoot, true);
                    }
                    catch
                    {
                    }
                }
            }
            if (options.ContainsKey("check-update") ||
                options.ContainsKey("download-update") ||
                options.ContainsKey("validate-update-package"))
            {
                var updateService = new ToolboxUpdateService();
                var check = updateService.CheckAsync(
                    System.Threading.CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                if (options.ContainsKey("check-update") ||
                    !check.Success ||
                    (!check.UpdateAvailable &&
                     !options.ContainsKey("validate-update-package")))
                {
                    Console.WriteLine(SerializeUpdateCheck(check));
                    return check.Success ? 0 : 11;
                }

                var download = updateService.DownloadAsync(
                    check.Manifest,
                    null,
                    System.Threading.CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                Console.WriteLine(SerializeUpdateDownload(check, download));
                return download.Success ? 0 : 12;
            }

            var paths = ToolboxPaths.Create(
                GetOption(options, "sim-root"),
                GetOption(options, "sim-install-root"),
                GetOption(options, "engine-config"),
                GetOption(options, "activator-path"),
                GetOption(options, "cockpit-base"),
                GetOption(options, "repository-root"),
                GetOption(options, "sim-version"));
            var service = new ToolboxService(paths);

            if (options.ContainsKey("vc-engine-stop-helper"))
            {
                var targetSpecification = GetOption(
                    options,
                    "vc-engine-targets");
                var expectedSessionText = GetOption(
                    options,
                    "vc-engine-session");
                var authorizationPath = GetOption(
                    options,
                    "vc-engine-auth");
                if (!VisualComponentsEngineStopAuthorization
                    .ValidateAndConsume(
                        authorizationPath,
                        targetSpecification,
                        expectedSessionText,
                        paths.SimInstallRoot))
                {
                    var unauthorized = OperationResult.Fail(
                        "缺少、无效或已过期的一次性 VC 进程操作授权。");
                    ToolboxAuditLog.Record(
                        "process",
                        "force-stop-vc-engine",
                        unauthorized,
                        8);
                    Console.WriteLine(SerializeResult(unauthorized));
                    return 8;
                }

                int expectedSessionId;
                IList<VisualComponentsEngineProcessInfo> targets;
                if (!int.TryParse(
                        expectedSessionText,
                        out expectedSessionId) ||
                    !VisualComponentsProcessControl
                        .TryParseTargetSpecification(
                            targetSpecification,
                            out targets))
                {
                    var invalid = OperationResult.Fail(
                        "VC 进程目标参数无效，未执行结束操作。");
                    ToolboxAuditLog.Record(
                        "process",
                        "force-stop-vc-engine",
                        invalid,
                        8);
                    Console.WriteLine(SerializeResult(invalid));
                    return 8;
                }

                var stopResult = service
                    .ForceStopVisualComponentsEngineProcesses(
                        targets,
                        expectedSessionId);
                var operationResult = stopResult.ToOperationResult();
                ToolboxAuditLog.Record(
                    "process",
                    "force-stop-vc-engine",
                    operationResult,
                    null);
                Console.WriteLine(SerializeResult(operationResult));
                return stopResult.GetHelperExitCode();
            }

            if (options.ContainsKey("self-test-device-selection-state"))
            {
                var firstHost = new DeviceManagerHost
                {
                    DisplayAddress = "localhost:5018",
                    CliAddress = "*",
                    IsLocal = true,
                };
                var secondHost = new DeviceManagerHost
                {
                    DisplayAddress = "controller.example.invalid:5019",
                    CliAddress = "controller.example.invalid:5019",
                };
                var firstInstance = new DeviceManagerControllerInstance
                {
                    Host = firstHost,
                    Identifier = "synthetic-instance-a",
                };
                var secondInstance = new DeviceManagerControllerInstance
                {
                    Host = secondHost,
                    Identifier = "synthetic-instance-b",
                };
                var firstUser = new DeviceManagerInstanceUser
                {
                    Instance = firstInstance,
                    Name = "synthetic-user-a",
                };
                var secondUser = new DeviceManagerInstanceUser
                {
                    Instance = secondInstance,
                    Name = "synthetic-user-b",
                };
                var selection = new DeviceManagerSelectionState();
                selection.SelectHost(firstHost);
                var selectedFirstInstance = selection.SelectInstance(
                    firstInstance);
                var selectedFirstUser = selection.SelectUser(firstUser);
                var passwordEnabledBeforeHostChange =
                    selection.CanEnterPassword;
                selection.SelectHost(secondHost);
                var downstreamClearedOnHostChange =
                    selection.Instance == null &&
                    selection.User == null &&
                    !selection.CanEnterPassword;
                var staleInstanceRejected =
                    !selection.SelectInstance(firstInstance);
                var selectedSecondInstance = selection.SelectInstance(
                    secondInstance);
                var staleUserRejected = !selection.SelectUser(firstUser);
                var selectedSecondUser = selection.SelectUser(secondUser);
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        selectedFirstInstance,
                        selectedFirstUser,
                        passwordEnabledBeforeHostChange,
                        downstreamClearedOnHostChange,
                        staleInstanceRejected,
                        selectedSecondInstance,
                        staleUserRejected,
                        selectedSecondUser,
                        passwordEnabledAfterExplicitUserSelection =
                            selection.CanEnterPassword,
                    }));
                return 0;
            }

            if (options.ContainsKey("device-user-fixture"))
            {
                var deviceService = new DeviceManagerService();
                var host = CreateDeviceManagerHost(options);
                var controllerOutput = File.ReadAllText(
                    Path.GetFullPath(
                        GetOption(options, "device-controller-fixture")),
                    new UTF8Encoding(false, true));
                var requestedInstanceIdentifier = GetOption(
                    options,
                    "device-instance-identifier");
                var instance = deviceService.ParseControllerInstances(
                        host,
                        controllerOutput)
                    .FirstOrDefault(candidate => string.Equals(
                        candidate.Identifier,
                        requestedInstanceIdentifier,
                        StringComparison.OrdinalIgnoreCase));
                if (instance == null)
                {
                    Console.Error.WriteLine(
                        "The synthetic selected instance was not found.");
                    return 15;
                }
                var userOutput = File.ReadAllText(
                    Path.GetFullPath(
                        GetOption(options, "device-user-fixture")),
                    new UTF8Encoding(false, true));
                var users = deviceService.ParseInstanceUsers(
                    instance,
                    userOutput);
                var fixtureConnection = new DeviceManagerConnection
                {
                    Address = "ignored.example.invalid:5999",
                    Username = "fixture-user",
                    Password = "fixture-secret",
                };
                var authenticatedArguments = deviceService
                    .BuildAuthenticatedUserQueryArguments(
                        instance,
                        fixtureConnection)
                    .ToArray();
                var authenticationProbeArguments = deviceService
                    .BuildAuthenticationProbeArguments(
                        instance,
                        fixtureConnection)
                    .ToArray();
                var authenticationProbeCredentialsCombined =
                    authenticationProbeArguments.Any(value =>
                        value.StartsWith(
                            "-username=",
                            StringComparison.Ordinal)) &&
                    authenticationProbeArguments.Any(value =>
                        value.StartsWith(
                            "-password=",
                            StringComparison.Ordinal));
                var authenticationProbeUsesRealtime =
                    authenticationProbeArguments.Contains(
                        "-controllers") &&
                    authenticationProbeArguments.Contains(
                        "-getrealtimeinstance");
                var authenticationProbeSelectedHostEnforced =
                    authenticationProbeArguments.Contains(
                        "-address=" + instance.Host.CliAddress) &&
                    !authenticationProbeArguments.Any(value => value.Contains(
                        "ignored.example.invalid"));
                var credentialOptionsCombined =
                    authenticatedArguments.Any(value =>
                        value.StartsWith(
                            "-username=",
                            StringComparison.Ordinal)) &&
                    authenticatedArguments.Any(value =>
                        value.StartsWith(
                            "-password=",
                            StringComparison.Ordinal));
                var selectedHostEnforced = authenticatedArguments.Contains(
                    "-address=" + instance.Host.CliAddress) &&
                    !authenticatedArguments.Any(value => value.Contains(
                        "ignored.example.invalid"));
                fixtureConnection.ClearSecret();
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        selectedInstanceBoundToHost =
                            object.ReferenceEquals(instance.Host, host),
                        userQueryArguments = deviceService
                            .BuildUserQueryArguments(instance)
                            .ToArray(),
                        authenticatedQueryArgumentCount =
                            authenticatedArguments.Length,
                        authenticationProbeArgumentCount =
                            authenticationProbeArguments.Length,
                        authenticationProbeCredentialsCombined,
                        authenticationProbeUsesRealtime,
                        authenticationProbeSelectedHostEnforced,
                        credentialOptionsCombined,
                        selectedHostEnforced,
                        secretClearedAfterProbe =
                            fixtureConnection.Password == null,
                        allUsersBoundToSelectedInstance = users.All(user =>
                            object.ReferenceEquals(user.Instance, instance)),
                        users = users.Select(user => user.Name).ToArray(),
                    }));
                return 0;
            }

            if (options.ContainsKey("device-controller-fixture"))
            {
                var deviceService = new DeviceManagerService();
                var host = CreateDeviceManagerHost(options);
                var fixturePath = Path.GetFullPath(
                    GetOption(options, "device-controller-fixture"));
                var output = File.ReadAllText(
                    fixturePath,
                    new UTF8Encoding(false, true));
                var controllers = deviceService.ParseControllerInstances(
                    host,
                    output);
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        queryArguments = deviceService
                            .BuildControllerQueryArguments(host)
                            .ToArray(),
                        sameHostBinding = controllers.All(controller =>
                            object.ReferenceEquals(controller.Host, host)),
                        controllers = controllers.Select(controller => new
                        {
                            displayName = controller.DisplayName,
                            container = controller.Container,
                            identifier = controller.Identifier,
                            state = controller.State,
                            ipAddress = controller.IpAddress,
                        }).ToArray(),
                    }));
                return 0;
            }

            if (options.ContainsKey("device-controller-smoke"))
            {
                var deviceService = new DeviceManagerService();
                var host = ResolveRegisteredDeviceManagerHost(
                    options,
                    deviceService);
                var result = deviceService
                    .QueryControllerInstancesAsync(host)
                    .GetAwaiter()
                    .GetResult();
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        success = result.Success,
                        exitCode = result.ExitCode,
                        timedOut = result.TimedOut,
                        instanceCount = result.Instances.Count,
                        sameHostBinding = result.Instances.All(instance =>
                            object.ReferenceEquals(instance.Host, host)),
                        allHaveIdentifier = result.Instances.All(instance =>
                            !string.IsNullOrWhiteSpace(instance.Identifier)),
                    }));
                return result.Success ? 0 : 13;
            }

            if (options.ContainsKey("device-user-smoke"))
            {
                var deviceService = new DeviceManagerService();
                var host = ResolveRegisteredDeviceManagerHost(
                    options,
                    deviceService);
                var controllerResult = deviceService
                    .QueryControllerInstancesAsync(host)
                    .GetAwaiter()
                    .GetResult();
                if (!controllerResult.Success ||
                    controllerResult.Instances.Count == 0)
                {
                    Console.WriteLine(
                        new JavaScriptSerializer().Serialize(new
                        {
                            controllerQuerySuccess =
                                controllerResult.Success,
                            instanceAvailable = false,
                            userQueryAttempted = false,
                            rawOutputIncluded = false,
                        }));
                    return 13;
                }

                var selectedInstance = controllerResult.Instances.First();
                var userResult = deviceService
                    .QueryInstanceUsersAsync(selectedInstance)
                    .GetAwaiter()
                    .GetResult();
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        controllerQuerySuccess = true,
                        instanceAvailable = true,
                        userQueryAttempted = true,
                        userQuerySuccess = userResult.Success,
                        userExitCode = userResult.ExitCode,
                        userTimedOut = userResult.TimedOut,
                        parsedUserCount = userResult.Users.Count,
                        allUsersBoundToSelectedInstance =
                            userResult.Users.All(user =>
                                object.ReferenceEquals(
                                    user.Instance,
                                    selectedInstance)),
                        rawOutputIncluded = false,
                    }));
                return userResult.Success ? 0 : 14;
            }

            if (options.ContainsKey("device-hosts"))
            {
                var deviceService = new DeviceManagerService();
                var hosts = deviceService.DiscoverControllerHosts();
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        hosts = hosts.Select(host => new
                        {
                            displayAddress = host.DisplayAddress,
                            cliAddress = host.CliAddress,
                            isLocal = host.IsLocal,
                        }).ToArray(),
                    }));
                return 0;
            }

            if (options.ContainsKey("smoke"))
            {
                Console.WriteLine(SerializeStatus(
                    service.ReadStatus(), service.Paths));
                return 0;
            }

            if (options.ContainsKey("license-status"))
            {
                var status = service.ReadLicenseStatus();
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        activatorFound = status.ActivatorFound,
                        exitCode = status.ExitCode,
                        summary = status.Summary,
                        diagnosticSummary = status.DiagnosticSummary,
                        details = status.SanitizedDetails,
                        activatedProductKeyCount =
                            status.ActivatedProductKeyCount,
                        networkServerEnabled = status.NetworkServerEnabled,
                        networkServerHostConfigured =
                            !string.IsNullOrWhiteSpace(status.NetworkServerHost),
                        productKeys = status.ProductKeys.Select(item => new
                        {
                            display = item.ToString(),
                            productName = item.ProductName,
                            state = item.State,
                        }).ToArray(),
                        borrowedLicenses =
                            status.CommuterLicenses.Select(item => new
                            {
                                index = item.Index,
                                productName = item.ProductName,
                                expiration = item.Expiration,
                            }).ToArray(),
                    }));
                return status.ActivatorFound && status.ExitCode == 0 ? 0 : 6;
            }

            if (options.ContainsKey("license-modes"))
            {
                var status = service.ReadLicenseStatus();
                var modes = service.ReadLicenseModes(status);
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        current = modes
                            .Where(item => item.IsCurrent)
                            .Select(item => item.Name)
                            .FirstOrDefault(),
                        credentialLicensingEnabled =
                            service.ReadCredentialLicensingMode(),
                        networkServerEnabled = status.NetworkServerEnabled,
                        networkServerHostConfigured =
                            !string.IsNullOrWhiteSpace(status.NetworkServerHost),
                        activatorFound = status.ActivatorFound,
                        modes = modes.Select(item => new
                        {
                            kind = item.Kind.ToString(),
                            name = item.Name,
                            state = item.State,
                            description = item.Description,
                            current = item.IsCurrent,
                        }).ToArray(),
                        borrowedLicenses =
                            status.CommuterLicenses.Select(item => new
                            {
                                index = item.Index,
                                productName = item.ProductName,
                                expiration = item.Expiration,
                            }).ToArray(),
                    }));
                return 0;
            }

            if (options.ContainsKey("cockpit-catalog"))
            {
                var snapshot = service.ReadCockpitCatalog();
                Console.WriteLine(SerializeCockpitCatalog(snapshot));
                return 0;
            }

            if (options.ContainsKey("cockpit-package-details"))
            {
                var identifier = GetOption(
                    options,
                    "cockpit-package-details");
                var displayName = GetOption(options, "display-name");
                var version = GetOption(options, "version");
                var type = GetOption(options, "type");
                var item = new CockpitCatalogItem
                {
                    Identifier = identifier,
                    DisplayName = string.IsNullOrWhiteSpace(displayName)
                        ? identifier
                        : displayName,
                    Version = version,
                    Versions = string.IsNullOrWhiteSpace(version)
                        ? new string[0]
                        : new[] { version },
                    Type = type,
                };
                var details = service.ReadCockpitPackageDetails(
                    item,
                    version);
                Console.WriteLine(
                    SerializeCockpitPackageDetails(details));
                return 0;
            }

            if (options.ContainsKey("cockpit-download-batch"))
            {
                var requestPath = Path.GetFullPath(
                    GetOption(options, "cockpit-download-batch"));
                var request = new JavaScriptSerializer().DeserializeObject(
                    File.ReadAllText(requestPath, Encoding.UTF8)) as
                    IDictionary<string, object>;
                object itemsValue;
                var items = request != null &&
                    request.TryGetValue("items", out itemsValue)
                    ? ((object[])itemsValue)
                    : new object[0];
                var selections = items
                    .Select(value => value as IDictionary<string, object>)
                    .Where(value => value != null)
                    .Select(value => new CockpitDownloadSelection
                    {
                        Identifier = ReadJsonString(
                            value,
                            "identifier",
                            "id"),
                        DisplayName = ReadJsonString(
                            value,
                            "displayName",
                            "name"),
                        Version = ReadJsonString(value, "version"),
                        Type = ReadJsonString(value, "type", "itemType"),
                        FileName = ReadJsonString(value, "fileName"),
                        Tags = ReadJsonStrings(value, "tags"),
                    })
                    .ToArray();
                var cancellation =
                    new System.Threading.CancellationTokenSource();
                try
                {
                    int cancelAfterMilliseconds;
                    if (int.TryParse(
                            GetOption(
                                options,
                                "cockpit-cancel-after-ms"),
                            out cancelAfterMilliseconds) &&
                        cancelAfterMilliseconds > 0)
                    {
                        cancellation.CancelAfter(cancelAfterMilliseconds);
                    }
                    var result = service.DownloadCockpitPackages(
                        selections,
                        null,
                        cancellation.Token);
                    Console.WriteLine(SerializeCockpitBatch(result));
                    return result.Success
                        ? 0
                        : result.Cancelled ? 8 : 7;
                }
                finally
                {
                    cancellation.Dispose();
                }
            }

            if (options.ContainsKey("create-profile"))
            {
                var result = service.CreateProfile(
                    GetOption(options, "create-profile"),
                    GetOption(options, "source-profile"),
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 2;
            }

            if (options.ContainsKey("rename-profile"))
            {
                var newName = GetOption(options, "new-name");
                if (string.IsNullOrWhiteSpace(newName))
                {
                    var missingName = OperationResult.Fail(
                        "重命名配置时必须提供 --new-name。");
                    Console.WriteLine(SerializeResult(missingName));
                    return 2;
                }
                var result = service.RenameProfile(
                    GetOption(options, "rename-profile"),
                    newName,
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 2;
            }

            if (options.ContainsKey("delete-profile"))
            {
                var result = service.DeleteProfile(
                    GetOption(options, "delete-profile"),
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 2;
            }

            if (options.ContainsKey("switch-profile"))
            {
                var result = service.SwitchProfile(
                    GetOption(options, "switch-profile"),
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 2;
            }

            if (options.ContainsKey("restore-profile"))
            {
                var result = service.RestoreLatestProfileBackup();
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 2;
            }

            if (options.ContainsKey("inspect-kop"))
            {
                var manifest = service.ReadKopManifest(
                    GetOption(options, "inspect-kop"));
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    name = manifest.Name,
                    displayName = manifest.DisplayName,
                    version = manifest.Version,
                    filePath = manifest.FilePath,
                    supportedKrcVersion = manifest.SupportedKrcVersion,
                    controllerCompatibility =
                        manifest.ControllerCompatibility,
                    simCompatibility = manifest.SimCompatibility,
                    dependencies = manifest.Dependencies.Select(item => new
                    {
                        dependencyType = item.DependencyType,
                        identifier = item.Identifier,
                        versionRange = item.VersionRange,
                        isSupported = item.IsSupported,
                        ignoreDependencyInSimOptionManagement =
                            item.IgnoreDependencyInSimOptionManagement,
                    }).ToArray(),
                }));
                return 0;
            }

            if (options.ContainsKey("install-kop"))
            {
                var result = service.InstallKop(
                    GetOption(options, "install-kop"),
                    GetOption(options, "profile"),
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 4;
            }

            if (options.ContainsKey("remove-package"))
            {
                var result = service.RemovePackageFromActiveProfile(
                    GetOption(options, "profile"),
                    new OptionPackageInfo
                    {
                        Name = GetOption(options, "remove-package"),
                        Version = GetOption(options, "version"),
                    },
                    options.ContainsKey("dry-run"));
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 5;
            }

            if (options.ContainsKey("set-product-key-mode"))
            {
                if (!LicenseOperationGuard
                    .ValidateAndConsumeElevationAuthorization(
                        GetOption(options, "license-auth")))
                {
                    Console.WriteLine(SerializeResult(OperationResult.Fail(
                        "缺少或无效的一次性许可证操作授权。")));
                    return 8;
                }
                var result = service.SetProductKeyMode();
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 3;
            }

            if (options.ContainsKey("set-license-mode"))
            {
                if (!LicenseOperationGuard
                    .ValidateAndConsumeElevationAuthorization(
                        GetOption(options, "license-auth")))
                {
                    Console.WriteLine(SerializeResult(OperationResult.Fail(
                        "缺少或无效的一次性许可证操作授权。")));
                    return 8;
                }
                var mode = GetOption(options, "set-license-mode");
                var result = string.Equals(
                        mode,
                        "credential",
                        StringComparison.OrdinalIgnoreCase)
                    ? service.SetCredentialLicensingMode(true)
                    : string.Equals(
                        mode,
                        "product-key",
                        StringComparison.OrdinalIgnoreCase)
                        ? service.SetCredentialLicensingMode(false)
                        : OperationResult.Fail(
                            "许可证模式必须是 credential 或 product-key。");
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 3;
            }

            if (options.ContainsKey("self-test-license-guard"))
            {
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    exactPasswordAccepted =
                        LicenseOperationGuard.IsAuthorizedPassword("kuka"),
                    uppercaseRejected =
                        !LicenseOperationGuard.IsAuthorizedPassword("KUKA"),
                    whitespaceRejected =
                        !LicenseOperationGuard.IsAuthorizedPassword("kuka "),
                }));
                return 0;
            }

            if (options.ContainsKey("self-test-license-parser"))
            {
                const string nodeLockedSample =
                    "ABCDE-FGHIJ-KLMNO-P\r\n" +
                    "  Type: Stand-alone\r\n" +
                    "  Product: iiQWorks.Sim Advanced Full 1.0.0\r\n" +
                    "  State: Activated\r\n" +
                    "PQRST-UVWXY-Z1234-9\r\n" +
                    "  Type: Stand-alone\r\n" +
                    "  Product: iiQWorks.Sim Advanced Full 1.0.0\r\n" +
                    "  State: Not activated\r\n" +
                    "Use network server: False\r\n" +
                    "Server host:\r\n" +
                    "Server port: 5093";
                var nodeLocked =
                    ToolboxService.AnalyzeLicenseStatusOutput(nodeLockedSample);
                var network = ToolboxService.AnalyzeLicenseStatusOutput(
                    nodeLockedSample
                        .Replace(
                            "Use network server: False",
                            "Use network server: True")
                        .Replace(
                            "Server host:",
                            "Server host: license.example.invalid"));
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    productKeyCount = nodeLocked.ProductKeys.Count,
                    activatedProductKeyCount =
                        nodeLocked.ActivatedProductKeyCount,
                    keysSanitized =
                        !nodeLocked.SanitizedDetails.Contains(
                            "ABCDE-FGHIJ-KLMNO-P") &&
                        !nodeLocked.SanitizedDetails.Contains(
                            "PQRST-UVWXY-Z1234-9"),
                    duplicateDiagnosis =
                        nodeLocked.DiagnosticSummary.Contains(
                            "当前没有重复激活的证据"),
                    networkServerEnabledWhenFalse =
                        nodeLocked.NetworkServerEnabled,
                    networkServerEnabledWhenTrue =
                        network.NetworkServerEnabled,
                    modeWhenNetworkFalse =
                        ToolboxService.DetermineCurrentLicenseMode(
                            false,
                            nodeLocked).ToString(),
                    modeWhenNetworkTrue =
                        ToolboxService.DetermineCurrentLicenseMode(
                            false,
                            network).ToString(),
                }));
                return 0;
            }

            if (options.ContainsKey("license-cache-preview"))
            {
                var caches = service.DiscoverLicenseUiCaches();
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    count = caches.Count,
                    items = caches.Select(item => new
                    {
                        path = item.Path,
                        sizeBytes = item.SizeBytes,
                        reason = item.Reason,
                    }).ToArray(),
                }));
                return 0;
            }

            if (options.ContainsKey("license-automation"))
            {
                var requestPath = Path.GetFullPath(
                    GetOption(options, "license-automation"));
                if (!File.Exists(requestPath))
                {
                    var missingRequest = OperationResult.Fail(
                        "许可证自动化请求文件不存在。");
                    ToolboxAuditLog.Record(
                        "license",
                        "automation-request",
                        missingRequest,
                        8);
                    Console.WriteLine(SerializeResult(missingRequest));
                    return 8;
                }

                var password = Console.In.ReadLine();
                if (!LicenseOperationGuard.IsAuthorizedPassword(password))
                {
                    var rejected = OperationResult.Fail(
                        "许可证操作密码错误；必须是完全小写的 kuka。");
                    ToolboxAuditLog.Record(
                        "license",
                        "automation-password",
                        rejected,
                        8);
                    Console.WriteLine(SerializeResult(rejected));
                    return 8;
                }
                password = null;

                var request = new JavaScriptSerializer()
                    .Deserialize<LicenseAutomationRequest>(
                        File.ReadAllText(requestPath, Encoding.UTF8));
                var result = LicenseAutomation.Run(service, request);
                ToolboxAuditLog.Record(
                    "license",
                    request == null
                        ? "automation-unknown"
                        : request.Operation,
                    result,
                    null);
                Console.WriteLine(SerializeResult(result));
                return result.Success ? 0 : 9;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (options.ContainsKey("self-test-online-refresh"))
            {
                return RunOnlineRefreshProbe(service);
            }

            SingleInstanceCoordinator singleInstance = null;
            if (!options.ContainsKey("screenshot"))
            {
                singleInstance = SingleInstanceCoordinator.Acquire();
                if (!singleInstance.IsPrimary)
                {
                    var redirected = singleInstance.RedirectToPrimary();
                    ToolboxAuditLog.Write(
                        "application",
                        "redirect-secondary-launch",
                        redirected,
                        redirected
                            ? "已将重复启动请求转交给现有窗口。"
                            : "检测到现有实例；未创建第二个窗口。");
                    singleInstance.Dispose();
                    return 0;
                }
            }

            try
            {
                using (var form = new MainForm(service))
                {
                    if (singleInstance != null)
                    {
                        singleInstance.Attach(form);
                    }
                    if (options.ContainsKey("screenshot"))
                    {
                        var screenshotPath = Path.GetFullPath(
                            GetOption(options, "screenshot"));
                        if (options.ContainsKey("license-notice-dialog"))
                        {
                            using (var dialog =
                                new LicenseWorkspaceNoticeDialog())
                            {
                                CaptureFormOffscreen(dialog, screenshotPath);
                            }
                            return 0;
                        }
                        if (options.ContainsKey("about-dialog"))
                        {
                            using (var dialog = new AboutDialog())
                            {
                                CaptureFormOffscreen(dialog, screenshotPath);
                            }
                            return 0;
                        }

                        form.LoadStatusForPreview(
                            options.ContainsKey("repository-page"));
                        if (options.ContainsKey("repository-page"))
                        {
                            form.ShowRepositoryPage();
                        }
                        else if (options.ContainsKey("online-page"))
                        {
                            form.ShowOnlineRepositoryPage(
                                options.ContainsKey("preview-online"));
                        }
                        else if (options.ContainsKey("license-page"))
                        {
                            form.ShowLicensePage(0);
                        }
                        else if (options.ContainsKey("license-keys-page"))
                        {
                            form.ShowLicensePage(1);
                        }
                        else if (options.ContainsKey("license-network-page"))
                        {
                            form.ShowLicensePage(2);
                        }
                        else if (options.ContainsKey("license-maintenance-page"))
                        {
                            form.ShowLicensePage(3);
                        }
                        else if (options.ContainsKey("device-manager-page"))
                        {
                            form.ShowDeviceManagerPage(0);
                        }
                        else if (options.ContainsKey("device-reports-page"))
                        {
                            form.ShowDeviceManagerPage(1);
                        }
                        else if (options.ContainsKey("device-capabilities-page"))
                        {
                            form.ShowDeviceManagerPage(2);
                        }
                        else if (options.ContainsKey("paths-page"))
                        {
                            form.ShowPathSettingsPage();
                        }
                        if (options.ContainsKey("minimum-window"))
                        {
                            form.Size = form.MinimumSize;
                        }
                        form.StartPosition = FormStartPosition.Manual;
                        form.Location = new Point(-32000, -32000);
                        form.ShowInTaskbar = false;
                        form.Show();
                        Application.DoEvents();
                        if (options.ContainsKey("online-type"))
                        {
                            form.SelectOnlinePackageTypeForPreview(
                                GetOption(options, "online-type"));
                            Application.DoEvents();
                        }
                        if (options.ContainsKey("select-profile"))
                        {
                            form.SelectProfileForPreview(
                                GetOption(options, "select-profile"));
                            Application.DoEvents();
                        }
                        form.PerformLayout();
                        using (var bitmap = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(
                                bitmap,
                                new Rectangle(0, 0, form.Width, form.Height));
                            Directory.CreateDirectory(
                                Path.GetDirectoryName(screenshotPath));
                            bitmap.Save(screenshotPath);
                        }

                        form.Hide();
                        return 0;
                    }

                    if (options.ContainsKey("license-page"))
                    {
                        form.ShowLicensePage(0);
                    }
                    else if (options.ContainsKey("license-keys-page"))
                    {
                        form.ShowLicensePage(1);
                    }
                    else if (options.ContainsKey("license-network-page"))
                    {
                        form.ShowLicensePage(2);
                    }
                    else if (options.ContainsKey("license-maintenance-page"))
                    {
                        form.ShowLicensePage(3);
                    }
                    else if (options.ContainsKey("device-manager-page"))
                    {
                        form.ShowDeviceManagerPage(0);
                    }
                    else if (options.ContainsKey("device-reports-page"))
                    {
                        form.ShowDeviceManagerPage(1);
                    }
                    else if (options.ContainsKey("device-capabilities-page"))
                    {
                        form.ShowDeviceManagerPage(2);
                    }

                    Application.Run(form);
                }
                return 0;
            }
            finally
            {
                if (singleInstance != null)
                {
                    singleInstance.Dispose();
                }
            }
        }

        private static int RunSingleInstanceSecondaryProbe(string probeKey)
        {
            if (string.IsNullOrWhiteSpace(probeKey))
            {
                return 1;
            }
            using (var instance =
                SingleInstanceCoordinator.AcquireForProbe(probeKey))
            {
                var secondaryDetected = !instance.IsPrimary;
                var redirected = secondaryDetected &&
                    instance.RedirectToPrimary();
                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    secondaryDetected,
                    redirected,
                }));
                return secondaryDetected && redirected ? 0 : 1;
            }
        }

        private static int RunSingleInstanceProbe()
        {
            var probeKey = Guid.NewGuid().ToString("N");
            var activationCount = 0;
            var activationReceived = false;
            var primaryOwned = false;
            var childCompleted = false;
            var childExitCode = -1;
            var secondaryDetected = false;
            var secondaryRedirected = false;

            using (var activated = new System.Threading.ManualResetEvent(false))
            using (var primary =
                SingleInstanceCoordinator.AcquireForProbe(probeKey))
            {
                primaryOwned = primary.IsPrimary;
                if (primaryOwned)
                {
                    primary.StartListening(delegate
                    {
                        System.Threading.Interlocked.Increment(
                            ref activationCount);
                        activated.Set();
                    });
                }

                var startInfo = new ProcessStartInfo
                {
                    FileName = Application.ExecutablePath,
                    Arguments = "--single-instance-probe-secondary " +
                        probeKey,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using (var child = Process.Start(startInfo))
                {
                    if (child != null)
                    {
                        childCompleted = child.WaitForExit(5000);
                        if (!childCompleted)
                        {
                            try
                            {
                                child.Kill();
                            }
                            catch
                            {
                            }
                            child.WaitForExit(2000);
                        }
                        var childOutput = child.StandardOutput.ReadToEnd();
                        child.StandardError.ReadToEnd();
                        childExitCode = child.HasExited
                            ? child.ExitCode
                            : -1;
                        if (childCompleted &&
                            !string.IsNullOrWhiteSpace(childOutput))
                        {
                            try
                            {
                                var values = new JavaScriptSerializer()
                                    .Deserialize<Dictionary<string, object>>(
                                        childOutput.Trim());
                                object value;
                                secondaryDetected = values.TryGetValue(
                                        "secondaryDetected",
                                        out value) &&
                                    Convert.ToBoolean(value);
                                secondaryRedirected = values.TryGetValue(
                                        "redirected",
                                        out value) &&
                                    Convert.ToBoolean(value);
                            }
                            catch
                            {
                            }
                        }
                    }
                }
                activationReceived = activated.WaitOne(2000);
            }

            var replacementOwned = false;
            using (var replacement =
                SingleInstanceCoordinator.AcquireForProbe(probeKey))
            {
                replacementOwned = replacement.IsPrimary;
            }

            var success = primaryOwned &&
                childCompleted &&
                childExitCode == 0 &&
                secondaryDetected &&
                secondaryRedirected &&
                activationReceived &&
                activationCount == 1 &&
                replacementOwned;
            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                primaryOwned,
                childCompleted,
                childExitCode,
                secondaryDetected,
                secondaryRedirected,
                activationReceived,
                activationCount,
                replacementOwned,
                commandProbeBypassedGuiGate = true,
                success,
            }));
            return success ? 0 : 1;
        }

        internal static string SerializeStatus(
            ToolboxStatus status,
            ToolboxPaths paths)
        {
            var serializer = new JavaScriptSerializer();
            return serializer.Serialize(new
            {
                activeProfile = status.ActiveProfile,
                simVersion = paths.SimVersion,
                simProductVersion = paths.SimProductVersion,
                simVersionDisplay = paths.SimVersionDisplay,
                availableSimVersions = paths.AvailableSimVersions.Select(
                    item => new
                    {
                        version = item.Version,
                        productVersion = item.ProductVersion,
                        productVersionSource = item.ProductVersionSource,
                        displayVersion = item.DisplayVersion,
                        userRoot = item.UserRoot,
                        installRoot = item.InstallRoot,
                        appConfigPath = item.AppConfigPath,
                        profilesRoot = item.ProfilesRoot,
                        installed = item.Installed,
                        userDataFound = item.UserDataFound,
                    }).ToArray(),
                simRoot = paths.SimRoot,
                appConfigPath = paths.AppConfigPath,
                cockpitRestBase = paths.CockpitRestBase,
                cockpitResolvedRestBase = paths.ResolveCockpitRestBase(),
                cockpitInstallRoot = paths.CockpitInstallRoot,
                cockpitExecutablePath = paths.CockpitExecutablePath,
                cockpitProductVersion = paths.CockpitProductVersion,
                cockpitInstalled = paths.CockpitInstalled,
                cockpitFeatureAvailable = paths.CockpitFeatureAvailable,
                cockpitServicePath = paths.CockpitServicePath,
                cockpitServiceFound = paths.CockpitServiceFound,
                repositoryRoot = paths.RepositoryRoot,
                simInstallRoot = paths.SimInstallRoot,
                engineConfigPath = paths.EngineConfigPath,
                activatorPath = paths.ActivatorPath,
                simInstalled = paths.SimInstalled,
                simUserDataFound = paths.SimUserDataFound,
                activatorFound = paths.ActivatorFound,
                repositoryFound = paths.RepositoryFound,
                profileCount = status.Profiles.Count,
                profiles = status.Profiles.Select(profile => new
                {
                    name = profile.Name,
                    filePath = profile.FilePath,
                    packageCount = profile.Packages.Count,
                    packages = profile.Packages.Select(package => new
                    {
                        name = package.Name,
                        version = package.Version,
                    }).ToArray(),
                    error = profile.Error,
                }).ToArray(),
                repositoryPackageCount = status.RepositoryPackages.Count,
                localResourceCount = status.LocalResources.Count,
                localResourceTypes = status.LocalResources
                    .Select(item => item.ResourceType)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(item => item, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                localInstallableKopCount = status.LocalResources.Count(
                    item => item.IsInstallableKop),
                repositoryPackages = status.RepositoryPackages.Select(
                    package => new
                    {
                        name = package.Name,
                        version = package.Version,
                        kopPath = package.KopPath,
                        sha256 = package.Sha256,
                        sizeBytes = package.SizeBytes,
                        supportedKrcVersion =
                            package.SupportedKrcVersion,
                        controllerCompatibility =
                            package.ControllerCompatibility,
                        simCompatibility =
                            package.SimCompatibility,
                        referencedProfiles =
                            package.ReferencedProfiles.ToArray(),
                        isLoadedByActiveProfile =
                            package.IsLoadedByActiveProfile,
                        error = package.Error,
                    }).ToArray(),
                blockingProcesses = status.BlockingProcesses.ToArray(),
                credentialLicensingEnabled = status.CredentialLicensingEnabled,
                repositoryError = status.RepositoryError,
                error = status.Error,
            });
        }

        internal static string SerializeResult(OperationResult result)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                success = result.Success,
                message = result.Message,
                backupPath = result.BackupPath,
            });
        }

        internal static string SerializeUpdateCheck(
            ToolboxUpdateCheckResult result)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                success = result.Success,
                updateAvailable = result.UpdateAvailable,
                currentVersion = result.CurrentVersion,
                latestVersion = result.LatestVersion,
                message = result.Message,
                manifest = result.Manifest == null
                    ? null
                    : new
                    {
                        schemaVersion = result.Manifest.SchemaVersion,
                        channel = result.Manifest.Channel,
                        version = result.Manifest.Version,
                        publishedAtUtc = result.Manifest.PublishedAtUtc,
                        releaseUrl = result.Manifest.ReleaseUrl,
                        notes = result.Manifest.Notes,
                        package = result.Manifest.Package == null
                            ? null
                            : new
                            {
                                fileName =
                                    result.Manifest.Package.FileName,
                                url = result.Manifest.Package.Url,
                                sha256 =
                                    result.Manifest.Package.Sha256,
                                size = result.Manifest.Package.Size,
                            },
                    },
            });
        }

        internal static string SerializeUpdateDownload(
            ToolboxUpdateCheckResult check,
            ToolboxUpdateDownloadResult download)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                success = download.Success,
                updateAvailable = check.UpdateAvailable,
                currentVersion = check.CurrentVersion,
                latestVersion = check.LatestVersion,
                message = download.Message,
                version = download.Version,
                packagePath = download.PackagePath,
                packageRoot = download.PackageRoot,
                executablePath = download.ExecutablePath,
                executableSha256 = download.ExecutableSha256,
                configurationPath = download.ConfigurationPath,
                configurationSha256 = download.ConfigurationSha256,
                installerPath = download.InstallerPath,
            });
        }

        internal static string SerializeCockpitCatalog(
            CockpitCatalogSnapshot snapshot)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                serviceAvailable = snapshot.ServiceAvailable,
                loggedIn = snapshot.LoggedIn,
                catalogAvailable = snapshot.CatalogAvailable,
                usedCachedIndex = snapshot.UsedCachedIndex,
                catalogSource = snapshot.CatalogSource,
                catalogUpdatedAt = snapshot.CatalogUpdatedAt,
                message = snapshot.Message,
                items = snapshot.Items.Select(item => new
                {
                    identifier = item.Identifier,
                    displayName = item.DisplayName,
                    version = item.Version,
                    versions = item.Versions,
                    fileNamesByVersion = item.FileNamesByVersion,
                    type = item.Type,
                    fileName = item.FileName,
                    uploadedAt = item.UploadedAt,
                    tags = item.Tags,
                    description = item.Description,
                    author = item.Author,
                    articleNumber = item.ArticleNumber,
                    documentationUrl = item.DocumentationUrl,
                    releaseNotes = item.ReleaseNotes,
                    checksumSha256 = item.ChecksumSha256,
                    dependencies = item.Dependencies.Select(dependency => new
                    {
                        identifier = dependency.Identifier,
                        type = dependency.Type,
                        versionRange = dependency.VersionRange,
                        isSupported = dependency.IsSupported,
                    }).ToArray(),
                }).ToArray(),
                downloadedItems = snapshot.DownloadedItems.Select(item => new
                {
                    identifier = item.Identifier,
                    name = item.Name,
                    version = item.Version,
                    targetFilePath = item.TargetFilePath,
                    sha256 = item.Sha256,
                }).ToArray(),
            });
        }

        internal static string SerializeCockpitPackageDetails(
            CockpitCatalogItem item)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                identifier = item.Identifier,
                displayName = item.DisplayName,
                version = item.Version,
                versions = item.Versions,
                fileNamesByVersion = item.FileNamesByVersion,
                type = item.Type,
                fileName = item.FileName,
                uploadedAt = item.UploadedAt,
                tags = item.Tags,
                description = item.Description,
                author = item.Author,
                articleNumber = item.ArticleNumber,
                documentationUrl = item.DocumentationUrl,
                releaseNotes = item.ReleaseNotes,
                checksumSha256 = item.ChecksumSha256,
                dependencies = item.Dependencies.Select(dependency => new
                {
                    identifier = dependency.Identifier,
                    type = dependency.Type,
                    versionRange = dependency.VersionRange,
                    isSupported = dependency.IsSupported,
                }).ToArray(),
            });
        }

        internal static string SerializeCockpitBatch(
            CockpitBatchDownloadResult result)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                success = result.Success,
                cancelled = result.Cancelled,
                completed = result.Completed,
                failed = result.Failed,
                items = result.Items.Select(item => new
                {
                    identifier = item.Identifier,
                    displayName = item.DisplayName,
                    version = item.Version,
                    type = item.Type,
                    targetFilePath = item.TargetFilePath,
                    sha256 = item.Sha256,
                    success = item.Success,
                    fileExists = item.FileExists,
                    hashVerified = item.HashVerified,
                    embeddedVersionVerified =
                        item.EmbeddedVersionVerified,
                    progressCompleted = item.ProgressCompleted,
                    progressFallbackUsed = item.ProgressFallbackUsed,
                    cancelled = item.Cancelled,
                    failureStage = item.FailureStage,
                    message = item.Message,
                }).ToArray(),
            });
        }

        internal static ProcessStartInfo CreateElevatedModeSwitchStartInfo(
            ToolboxPaths paths,
            string authorizationPath)
        {
            return CreateElevatedLicenseModeSwitchStartInfo(
                paths,
                false,
                authorizationPath);
        }

        internal static ProcessStartInfo
            CreateElevatedVisualComponentsStopStartInfo(
                ToolboxPaths paths,
                IEnumerable<VisualComponentsEngineProcessInfo> targets,
                int expectedSessionId,
                string authorizationPath)
        {
            var executable = Process.GetCurrentProcess().MainModule.FileName;
            var arguments = new StringBuilder();
            arguments.Append("--vc-engine-stop-helper");
            arguments.Append(" --vc-engine-targets ");
            arguments.Append(Quote(
                VisualComponentsProcessControl.SerializeTargetSpecification(
                    targets)));
            arguments.Append(" --vc-engine-session ");
            arguments.Append(expectedSessionId.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
            arguments.Append(" --vc-engine-auth ");
            arguments.Append(Quote(authorizationPath));
            arguments.Append(" --sim-install-root ");
            arguments.Append(Quote(paths.SimInstallRoot));
            if (!string.IsNullOrWhiteSpace(paths.SimVersion))
            {
                arguments.Append(" --sim-version ");
                arguments.Append(Quote(paths.SimVersion));
            }

            return new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments.ToString(),
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(executable),
                WindowStyle = ProcessWindowStyle.Hidden,
            };
        }

        internal static ProcessStartInfo CreateElevatedLicenseModeSwitchStartInfo(
            ToolboxPaths paths,
            bool credentialMode,
            string authorizationPath)
        {
            var executable = Process.GetCurrentProcess().MainModule.FileName;
            var arguments = new StringBuilder();
            arguments.Append("--set-license-mode ");
            arguments.Append(credentialMode ? "credential" : "product-key");
            arguments.Append(" --license-auth ");
            arguments.Append(Quote(authorizationPath));
            arguments.Append(" --sim-root ");
            arguments.Append(Quote(paths.SimRoot));
            arguments.Append(" --sim-install-root ");
            arguments.Append(Quote(paths.SimInstallRoot));
            arguments.Append(" --engine-config ");
            arguments.Append(Quote(paths.EngineConfigPath));
            arguments.Append(" --activator-path ");
            arguments.Append(Quote(paths.ActivatorPath));
            arguments.Append(" --repository-root ");
            arguments.Append(Quote(paths.RepositoryRoot));

            return new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments.ToString(),
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(executable),
            };
        }

        private static int RunProfileRefreshSequencingSelfTest()
        {
            var createSelectedAfterRefresh =
                VerifyProfileSelectionAfterRefresh("Created_Profile");
            var cloneSelectedAfterRefresh =
                VerifyProfileSelectionAfterRefresh("Cloned_Profile");
            var renameSelectedAfterRefresh =
                VerifyProfileSelectionAfterRefresh("Renamed_Profile");

            var switchSequencer = new ProfileRefreshSequencer();
            var staleTicket = switchSequencer.NextTicket();
            var switchTicket = switchSequencer.NextTicket();
            switchSequencer.Register(
                PendingProfileUiActionKind.ConfirmSwitch,
                "Target_Profile",
                switchTicket,
                "switch confirmed");

            var staleStatus = CreateProfileRefreshFixture(
                "Original_Profile",
                "Original_Profile",
                "Target_Profile");
            var staleAction = switchSequencer.PendingFor(staleTicket);
            var currentAction = switchSequencer.PendingFor(switchTicket);
            var staleStateIgnored = staleAction == null &&
                currentAction != null &&
                !currentAction.Matches(staleStatus) &&
                switchSequencer.HasPendingAction;

            var refreshedStatus = CreateProfileRefreshFixture(
                "Target_Profile",
                "Original_Profile",
                "Target_Profile");
            var switchResultReadAfterRefresh = currentAction != null &&
                currentAction.Matches(refreshedStatus);
            if (switchResultReadAfterRefresh)
            {
                switchSequencer.Complete(currentAction);
            }
            switchResultReadAfterRefresh = switchResultReadAfterRefresh &&
                !switchSequencer.HasPendingAction;
            var staleStateNeverReportedAsSwitchFailure =
                staleStateIgnored && switchResultReadAfterRefresh;

            var success = createSelectedAfterRefresh &&
                cloneSelectedAfterRefresh &&
                renameSelectedAfterRefresh &&
                switchResultReadAfterRefresh &&
                staleStateNeverReportedAsSwitchFailure;
            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                createSelectedAfterRefresh,
                cloneSelectedAfterRefresh,
                renameSelectedAfterRefresh,
                switchResultReadAfterRefresh,
                staleStateNeverReportedAsSwitchFailure,
                realMutationCallCount = 0,
                success,
            }));
            return success ? 0 : 1;
        }

        private static bool VerifyProfileSelectionAfterRefresh(
            string targetProfileName)
        {
            var sequencer = new ProfileRefreshSequencer();
            var staleTicket = sequencer.NextTicket();
            var mutationTicket = sequencer.NextTicket();
            sequencer.Register(
                PendingProfileUiActionKind.SelectProfile,
                targetProfileName,
                mutationTicket,
                "selected");

            if (sequencer.PendingFor(staleTicket) != null)
            {
                return false;
            }
            var action = sequencer.PendingFor(mutationTicket);
            var refreshed = CreateProfileRefreshFixture(
                "Original_Profile",
                "Original_Profile",
                targetProfileName);
            if (action == null || !action.Matches(refreshed))
            {
                return false;
            }
            sequencer.Complete(action);
            return !sequencer.HasPendingAction;
        }

        private static ToolboxStatus CreateProfileRefreshFixture(
            string activeProfile,
            params string[] profileNames)
        {
            var status = new ToolboxStatus
            {
                ActiveProfile = activeProfile,
            };
            foreach (var profileName in profileNames ?? new string[0])
            {
                status.Profiles.Add(new KopProfileInfo
                {
                    Name = profileName,
                });
            }
            return status;
        }

        private static int RunCockpitServiceReadinessSelfTest()
        {
            var alreadyReadyStartCount = 0;
            var alreadyReady = CockpitServiceReadinessPolicy.Ensure(
                delegate { return true; },
                delegate
                {
                    alreadyReadyStartCount++;
                    return CockpitServiceStartAttempt.ReadyToWait(
                        true,
                        true,
                        false);
                },
                delegate { },
                2,
                "timeout");
            var alreadyReadySucceeded = alreadyReady.Ready &&
                alreadyReady.PostAllowed &&
                alreadyReadyStartCount == 0;

            var timeout = CockpitServiceReadinessPolicy.Ensure(
                delegate { return false; },
                delegate
                {
                    return CockpitServiceStartAttempt.ReadyToWait(
                        true,
                        true,
                        false);
                },
                delegate { },
                2,
                "deterministic timeout");
            var timeoutRejected = !timeout.Ready &&
                !timeout.PostAllowed &&
                string.Equals(
                    timeout.Error,
                    "deterministic timeout",
                    StringComparison.Ordinal);

            var startFailure = CockpitServiceReadinessPolicy.Ensure(
                delegate { return false; },
                delegate
                {
                    return CockpitServiceStartAttempt.Fail(
                        "deterministic start failure");
                },
                delegate { },
                2,
                "timeout");
            var startFailureRejected = !startFailure.Ready &&
                !startFailure.PostAllowed &&
                string.Equals(
                    startFailure.Error,
                    "deterministic start failure",
                    StringComparison.Ordinal);

            var fakeServiceReady = false;
            var hiddenStart = CockpitServiceReadinessPolicy.Ensure(
                delegate { return fakeServiceReady; },
                delegate
                {
                    fakeServiceReady = true;
                    return CockpitServiceStartAttempt.ReadyToWait(
                        true,
                        true,
                        false);
                },
                delegate { },
                2,
                "timeout");
            var hiddenServiceStart = hiddenStart.Ready &&
                hiddenStart.ServiceStarted &&
                hiddenStart.HiddenStart &&
                hiddenStart.PostAllowed;
            var noCockpitUiStarted =
                !hiddenStart.CockpitUiStarted &&
                !timeout.CockpitUiStarted &&
                !startFailure.CockpitUiStarted;
            var noPostBeforeReady =
                !timeout.PostAllowed &&
                !startFailure.PostAllowed;

            var success = alreadyReadySucceeded &&
                timeoutRejected &&
                startFailureRejected &&
                hiddenServiceStart &&
                noCockpitUiStarted &&
                noPostBeforeReady;
            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                alreadyReadySucceeded,
                timeoutRejected,
                startFailureRejected,
                hiddenServiceStart,
                noCockpitUiStarted,
                noPostBeforeReady,
                realProcessStartCount = 0,
                realNetworkCallCount = 0,
                success,
            }));
            return success ? 0 : 1;
        }

        private static int RunOnlineRefreshProbe(ToolboxService service)
        {
            var refreshCompleted = false;
            var downloadButtonEnabled = false;
            string errorType = null;
            using (var host = new Form
            {
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                ShowInTaskbar = false,
                Width = 1200,
                Height = 800,
            })
            {
                var panel = new OnlineRepositoryPanel(
                    service,
                    delegate { });
                panel.Dock = DockStyle.Fill;
                host.Controls.Add(panel);
                host.Shown += async delegate
                {
                    try
                    {
                        await panel.RefreshAsync();
                        refreshCompleted = true;
                        downloadButtonEnabled =
                            panel.IsBatchDownloadEnabledForTesting;
                    }
                    catch (Exception ex)
                    {
                        errorType = ex.GetType().Name;
                    }
                    finally
                    {
                        host.Close();
                    }
                };
                Application.Run(host);
            }

            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                refreshCompleted,
                downloadButtonEnabled,
                errorType,
            }));
            return refreshCompleted && downloadButtonEnabled ? 0 : 13;
        }

        private static int RunV2WorkbenchProbe()
        {
            var fixtureRoot = Path.Combine(
                Path.GetTempPath(),
                "iiqworks-v2-workbench-self-test-" +
                    Guid.NewGuid().ToString("N"));
            var previousEnvironment = CaptureWorkbenchEnvironment();
            try
            {
                ApplyWorkbenchFixtureEnvironment(fixtureRoot);
                var paths = CreateWorkbenchFixturePaths(fixtureRoot);
                var service = new ToolboxService(paths);
                var offlineLocalCatalog = service.ReadLocalResources(
                    new[]
                    {
                        new RepositoryPackageInfo
                        {
                            Name = "Fixture.KOP",
                            Version = "1.2.0",
                            KopPath = Path.Combine(
                                fixtureRoot,
                                "repository",
                                "Fixture.KOP",
                                "1.2.0",
                                "Fixture.KOP.kop"),
                            Sha256 = new string('F', 64),
                        },
                    });
                var offlineLocalCatalogAllTypes = new[]
                {
                    "application",
                    "os",
                    "kop",
                }.All(type => offlineLocalCatalog.Any(item => string.Equals(
                    item.ResourceType,
                    type,
                    StringComparison.OrdinalIgnoreCase)));
                var offlineLocalCatalogVersioned = offlineLocalCatalog.Count(
                    item => string.Equals(
                        item.Identifier,
                        "fixture.application",
                        StringComparison.OrdinalIgnoreCase)) == 2;
                var offlineLocalCatalogKopOnlyInstallable =
                    offlineLocalCatalog
                        .Where(item => item.IsInstallableKop)
                        .All(item => string.Equals(
                            item.ResourceType,
                            "kop",
                            StringComparison.OrdinalIgnoreCase)) &&
                    offlineLocalCatalog.Any(item => item.IsInstallableKop);
                var offlineLocalCatalogDescriptions =
                    offlineLocalCatalog
                        .Where(item => string.Equals(
                            item.Identifier,
                            "fixture.application",
                            StringComparison.OrdinalIgnoreCase))
                        .All(item => string.Equals(
                            item.Description,
                            "Fixture application description.",
                            StringComparison.Ordinal) &&
                            string.Equals(
                                item.Author,
                                "KUKA",
                                StringComparison.Ordinal));

                var configurationLeft = false;
                var catalogRight = false;
                var leftPanePercent = 0;
                var leftPaneRatioWithinTolerance = false;
                var dropTargetsConfigured = false;
                var trashBetweenPanes = false;
                var sourceButtonsEqual = false;
                var sourceButtonsLabeled = false;
                var sourceButtonsCompact = false;
                var sourceButtonGeometryStable = false;
                var sourceButtonWidthScanStable = false;
                var iconGuidance = false;
                var onlineQueueButtonAdjacent = false;
                var systemIconLibrary = false;
                var sourceButtonWidth = 0;
                var sourceButtonHeight = 0;
                var sourceButtonGap = 0;
                var onlineAllTypesAvailable = false;
                var onlineNonKopFilesRemainNonKop = false;
                var onlineNonKopPreviewDownload = false;
                var onlineKopPreviewDownload = false;
                var localAllTypesAvailable = false;
                var typeFiltersBilingual = false;
                var resourceDetailsAndVersionsVisible = false;
                var onlineDirectInstallReady = false;
                var onlineDirectInstallPreview = false;
                var onlineMultiSelectDownload = false;
                var onlineMultiSelectQueue = false;
                var localOnlyKopInstallable = false;
                var localVersionSelection = false;
                var localFolderGuidance = false;
                var localNonKopRejected = false;
                var dragThresholdConfigured = false;
                var trashAcceptsBoundPackage = false;
                var trashRejectsCatalogResource = false;
                var trashRejectsStalePackage = false;
                var previewMode = false;
                var defaultSource = string.Empty;
                var sourceSwitchToOnline = false;
                var sourceReturnsLocal = false;
                var resourceTokenCreated = false;
                var currentTokenResolves = false;
                var dragTokenMinimal = false;
                var localReadyCode = string.Empty;
                var onlineReadyCode = string.Empty;
                var onlineOnlyCode = string.Empty;
                var alreadyBoundCode = string.Empty;
                var staleCode = string.Empty;
                var replaceRequiredCode = string.Empty;
                var removeConfirmationCode = string.Empty;
                var inactiveProfileDisabledCode = string.Empty;
                var contextSwitchStaleCode = string.Empty;
                var replaceRelatedResourceStable = false;
                var identityWhitespaceDistinct = false;
                var repositoryNavigationRemoved = false;
                var configurationSwitchRouteStable = false;
                var legacyConfigurationRouteStable = false;
                var networkCallCount = -1;
                var mutationCallCount = -1;
                var localResourceCount = 0;
                var simVersionLockedDuringOperation = false;
                var minimumWindowLayoutStable = false;

                using (var form = new MainForm(service))
                {
                    form.LoadConfigurationWorkbenchPreview();
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-32000, -32000);
                    form.ShowInTaskbar = false;
                    form.Show();
                    Application.DoEvents();
                    try
                    {
                        configurationLeft =
                            form.WorkbenchConfigurationLeftForProbe;
                        catalogRight = form.WorkbenchCatalogRightForProbe;
                        leftPanePercent =
                            form.WorkbenchLeftPanePercentForProbe;
                        leftPaneRatioWithinTolerance =
                            form.WorkbenchSplitLayoutFollowsPolicyForProbe;
                        dropTargetsConfigured =
                            form.WorkbenchDropTargetsConfiguredForProbe;
                        trashBetweenPanes =
                            form.WorkbenchTrashBetweenPanesForProbe;
                        sourceButtonsEqual =
                            form.WorkbenchSourceButtonsEqualForProbe;
                        sourceButtonsLabeled =
                            form.WorkbenchSourceButtonsLabeledForProbe;
                        sourceButtonsCompact =
                            form.WorkbenchSourceButtonsCompactForProbe;
                        iconGuidance =
                            form.WorkbenchIconGuidanceForProbe;
                        onlineQueueButtonAdjacent =
                            form.WorkbenchOnlineQueueButtonAdjacentForProbe;
                        systemIconLibrary =
                            form.WorkbenchSystemIconLibraryForProbe;
                        sourceButtonWidth =
                            form.WorkbenchSourceButtonWidthForProbe;
                        sourceButtonHeight =
                            form.WorkbenchSourceButtonHeightForProbe;
                        sourceButtonGap =
                            form.WorkbenchSourceButtonGapForProbe;
                        onlineAllTypesAvailable =
                            form.WorkbenchOnlineAllTypesAvailableForProbe;
                        onlineNonKopFilesRemainNonKop =
                            form.WorkbenchOnlineNonKopFilesRemainNonKopForProbe;
                        localAllTypesAvailable =
                            form.WorkbenchLocalAllTypesAvailableForProbe;
                        typeFiltersBilingual =
                            form.WorkbenchTypeFiltersBilingualForProbe;
                        resourceDetailsAndVersionsVisible =
                            form.WorkbenchResourceDetailsAndVersionsVisibleForProbe;
                        onlineDirectInstallReady =
                            form.WorkbenchOnlineDirectInstallReadyForProbe;
                        onlineDirectInstallPreview =
                            form.ExerciseWorkbenchOnlineDirectInstallForPreview();
                        onlineMultiSelectDownload =
                            form.ExerciseWorkbenchOnlineMultiSelectForPreview();
                        onlineMultiSelectQueue =
                            form.ExerciseWorkbenchOnlineQueueForPreview();
                        localOnlyKopInstallable =
                            form.WorkbenchLocalOnlyKopInstallableForProbe;
                        localFolderGuidance =
                            form.WorkbenchLocalFolderGuidanceForProbe;
                        localNonKopRejected =
                            form.WorkbenchLocalNonKopRejectedForPreview;
                        localVersionSelection =
                            form.ExerciseWorkbenchLocalVersionSelectionForPreview();
                        var sourceGeometryBeforeToggle =
                            form.WorkbenchSourceButtonGeometryForProbe;
                        dragThresholdConfigured =
                            form.WorkbenchDragThresholdConfiguredForProbe;
                        trashAcceptsBoundPackage =
                            form.WorkbenchTrashAcceptsBoundPackageForProbe;
                        trashRejectsCatalogResource =
                            form.WorkbenchTrashRejectsCatalogResourceForProbe;
                        trashRejectsStalePackage =
                            form.WorkbenchTrashRejectsStalePackageForProbe;
                        previewMode = form.WorkbenchPreviewModeForProbe;
                        defaultSource = form.WorkbenchSelectedSourceForProbe
                            .ToString()
                            .ToLowerInvariant();
                        onlineNonKopPreviewDownload =
                            form.ExerciseWorkbenchOnlineTypeDownloadForPreview(
                                "os",
                                false);
                        onlineKopPreviewDownload =
                            form.ExerciseWorkbenchOnlineTypeDownloadForPreview(
                                "kop",
                                true);

                        var localIds =
                            form.WorkbenchLocalResourceIdsForProbe;
                        localResourceCount = localIds.Length;
                        var localReadyId =
                            ResourceCatalogItem.BuildResourceId(
                                "kop",
                                "iiQKA.Vision",
                                "2.1.0");
                        var boundId = ResourceCatalogItem.BuildResourceId(
                            "kop",
                            "iiQKA.Base",
                            "1.2.0");
                        var onlineId = ResourceCatalogItem.BuildResourceId(
                            "kop",
                            "preview-vision",
                            "2.1.0");
                        var onlineViewOnlyId =
                            ResourceCatalogItem.BuildResourceId(
                                "os",
                                "preview-controller-image",
                                "9.2.0");

                        var localToken =
                            form.CreateWorkbenchDragTokenForPreview(
                                localReadyId);
                        var boundToken =
                            form.CreateWorkbenchDragTokenForPreview(boundId);
                        var onlineToken =
                            form.CreateWorkbenchOnlineDragTokenForPreview(
                                onlineId);
                        var onlineViewOnlyToken =
                            form.CreateWorkbenchOnlineDragTokenForPreview(
                                onlineViewOnlyId);
                        resourceTokenCreated =
                            localToken != null &&
                            boundToken != null &&
                            onlineToken != null &&
                            localIds.Contains(
                                localReadyId,
                                StringComparer.Ordinal) &&
                            localIds.Contains(
                                boundId,
                                StringComparer.Ordinal);

                        var tokenProperties = typeof(
                                ConfigurationResourceDragToken)
                            .GetProperties(
                                System.Reflection.BindingFlags.Instance |
                                System.Reflection.BindingFlags.Public |
                                System.Reflection.BindingFlags.NonPublic)
                            .Select(property => property.Name)
                            .OrderBy(name => name, StringComparer.Ordinal)
                            .ToArray();
                        dragTokenMinimal = tokenProperties.SequenceEqual(
                            new[] { "ResourceId", "Revision" });

                        if (localToken != null)
                        {
                            var decision =
                                form.EvaluateWorkbenchAddForPreview(
                                    localToken.ResourceId,
                                    localToken.Revision);
                            localReadyCode = decision.Code;
                            resourceTokenCreated =
                                resourceTokenCreated &&
                                decision.Allowed &&
                                decision.RequiresConfirmation;
                            currentTokenResolves =
                                form.WorkbenchTokenResolvesForPreview(
                                    localToken.ResourceId,
                                    localToken.Revision);

                            var staleDecision =
                                form.EvaluateWorkbenchAddForPreview(
                                localToken.ResourceId,
                                localToken.Revision + "-stale");
                            staleCode = staleDecision.Code;
                        }
                        if (onlineToken != null)
                        {
                            onlineReadyCode =
                                form.EvaluateWorkbenchAddForPreview(
                                    onlineToken.ResourceId,
                                    onlineToken.Revision).Code;
                        }
                        if (onlineViewOnlyToken != null)
                        {
                            onlineOnlyCode =
                                form.EvaluateWorkbenchAddForPreview(
                                    onlineViewOnlyToken.ResourceId,
                                    onlineViewOnlyToken.Revision).Code;
                        }
                        if (boundToken != null)
                        {
                            alreadyBoundCode =
                                form.EvaluateWorkbenchAddForPreview(
                                    boundToken.ResourceId,
                                    boundToken.Revision).Code;
                            removeConfirmationCode =
                                form.EvaluateWorkbenchRemoveForPreview(
                                    boundToken.ResourceId,
                                    boundToken.Revision).Code;
                        }

                        sourceSwitchToOnline =
                            form.SelectWorkbenchSourceForPreview(
                                ResourceCatalogSource.Online) &&
                            form.WorkbenchSelectedSourceForProbe ==
                                ResourceCatalogSource.Online;
                        var sourceGeometryAfterOnline =
                            form.WorkbenchSourceButtonGeometryForProbe;
                        sourceReturnsLocal =
                            form.SelectWorkbenchSourceForPreview(
                                ResourceCatalogSource.Local) &&
                            form.WorkbenchSelectedSourceForProbe ==
                                ResourceCatalogSource.Local;
                        var sourceGeometryAfterLocal =
                            form.WorkbenchSourceButtonGeometryForProbe;
                        sourceButtonGeometryStable = string.Equals(
                                sourceGeometryBeforeToggle,
                                sourceGeometryAfterOnline,
                                StringComparison.Ordinal) &&
                            string.Equals(
                                sourceGeometryBeforeToggle,
                                sourceGeometryAfterLocal,
                                StringComparison.Ordinal);

                        sourceButtonWidthScanStable = true;
                        foreach (var width in new[]
                        {
                            1160,
                            1161,
                            1279,
                            1280,
                            1281,
                            1600,
                        })
                        {
                            form.Size = new Size(width, 800);
                            Application.DoEvents();
                            form.PerformLayout();
                            sourceButtonWidthScanStable =
                                sourceButtonWidthScanStable &&
                                form.WorkbenchSourceButtonsEqualForProbe &&
                                form.WorkbenchSourceButtonsLabeledForProbe &&
                                form.WorkbenchSourceButtonsCompactForProbe;
                        }

                        var inactiveSelected =
                            form.SelectWorkbenchProfileForPreview(
                                "commissioning-cell");
                        Application.DoEvents();
                        var inactiveToken =
                            form.CreateWorkbenchDragTokenForPreview(
                                localReadyId);
                        if (inactiveSelected && inactiveToken != null)
                        {
                            inactiveProfileDisabledCode =
                                form.EvaluateWorkbenchAddForPreview(
                                    inactiveToken.ResourceId,
                                    inactiveToken.Revision).Code;
                        }
                        form.SelectWorkbenchProfileForPreview(
                            "pipeline-simulator");
                        Application.DoEvents();
                        if (localToken != null)
                        {
                            contextSwitchStaleCode =
                                form.EvaluateWorkbenchAddForPreview(
                                    localToken.ResourceId,
                                    localToken.Revision).Code;
                        }

                        var routeBeforeRepositoryClick = form.ActiveRouteId;
                        repositoryNavigationRemoved =
                            !form.PerformV2RouteClickForPreview(
                                AppRoute.RepositoryId,
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                routeBeforeRepositoryClick,
                                StringComparison.Ordinal) &&
                            form.NavigationSelectionMatchesCurrentPage;
                        configurationSwitchRouteStable =
                            form.PerformV2RouteClickForPreview(
                                AppRoute.ConfigurationSwitchId,
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                AppRoute.ConfigurationSwitchId,
                                StringComparison.Ordinal) &&
                            form.ActiveRouteHostsExpectedV1Page &&
                            form.NavigationSelectionMatchesCurrentPage &&
                            form.ConfigurationSwitchPageReadyForProbe &&
                            form.ConfigurationSwitchPackagesReadOnlyForProbe;
                        legacyConfigurationRouteStable =
                            form.PerformV2RouteClickForPreview(
                                AppRoute.ConfigurationId,
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                AppRoute.ConfigurationId,
                                StringComparison.Ordinal) &&
                            form.ActiveRouteHostsExpectedV1Page &&
                            form.NavigationSelectionMatchesCurrentPage &&
                            form.WorkbenchConfigurationLeftForProbe;

                        networkCallCount =
                            form.WorkbenchNetworkCallCountForProbe;
                        mutationCallCount =
                            form.WorkbenchMutationCallCountForProbe;
                        simVersionLockedDuringOperation =
                            form.ExerciseWorkbenchBusyGateForProbe();

                        form.Size = form.MinimumSize;
                        Application.DoEvents();
                        form.PerformLayout();
                        minimumWindowLayoutStable =
                            form.WorkbenchConfigurationLeftForProbe &&
                            form.WorkbenchCatalogRightForProbe &&
                            form.WorkbenchSplitLayoutFollowsPolicyForProbe &&
                            form.WorkbenchTrashBetweenPanesForProbe &&
                            form.WorkbenchSourceButtonsEqualForProbe &&
                            form.WorkbenchSourceButtonsLabeledForProbe &&
                            form.WorkbenchSourceButtonsCompactForProbe &&
                            form.WorkbenchOnlineQueueButtonAdjacentForProbe &&
                            form.WorkbenchIconGuidanceForProbe &&
                            form.WorkbenchSystemIconLibraryForProbe;
                    }
                    finally
                    {
                        form.Hide();
                    }
                }

                var oldVersion =
                    ResourceCatalogItem.FromLocalRepository(
                        new RepositoryPackageInfo
                        {
                            Name = "replace-fixture",
                            Version = "1.0.0",
                            Sha256 = new string('D', 64),
                            IsLoadedByActiveProfile = true,
                        });
                var newVersion =
                    ResourceCatalogItem.FromLocalRepository(
                        new RepositoryPackageInfo
                        {
                            Name = "replace-fixture",
                            Version = "2.0.0",
                            Sha256 = new string('E', 64),
                        });
                var replaceDecision =
                    ConfigurationWorkbenchPolicy.EvaluateAdd(
                        new ConfigurationWorkbenchSnapshot(
                            new[] { oldVersion, newVersion },
                            true),
                        ConfigurationResourceDragToken.FromResource(
                            newVersion));
                replaceRequiredCode = replaceDecision.Code;
                replaceRelatedResourceStable =
                    replaceDecision.Allowed &&
                    replaceDecision.RequiresConfirmation &&
                    string.Equals(
                        replaceDecision.RelatedResourceId,
                        oldVersion.ResourceId,
                        StringComparison.Ordinal);

                var singleSpaceIdentity =
                    ResourceCatalogItem.FromLocalRepository(
                        new RepositoryPackageInfo
                        {
                            Name = "Fixture Package",
                            Version = "1.0.0",
                            Sha256 = new string('A', 64),
                        });
                var doubleSpaceIdentity =
                    ResourceCatalogItem.FromLocalRepository(
                        new RepositoryPackageInfo
                        {
                            Name = "Fixture  Package",
                            Version = "1.0.0",
                            Sha256 = new string('B', 64),
                        });
                identityWhitespaceDistinct =
                    !string.Equals(
                        singleSpaceIdentity.Identifier,
                        doubleSpaceIdentity.Identifier,
                        StringComparison.Ordinal) &&
                    !string.Equals(
                        singleSpaceIdentity.ResourceId,
                        doubleSpaceIdentity.ResourceId,
                        StringComparison.Ordinal);

                var localReady = string.Equals(
                    localReadyCode,
                    ConfigurationWorkbenchDecisionCodes.LocalReady,
                    StringComparison.Ordinal);
                var onlineReady = string.Equals(
                    onlineReadyCode,
                    ConfigurationWorkbenchDecisionCodes.OnlineReady,
                    StringComparison.Ordinal);
                var onlineOnly = string.Equals(
                    onlineOnlyCode,
                    ConfigurationWorkbenchDecisionCodes.OnlineOnly,
                    StringComparison.Ordinal);
                var alreadyBound = string.Equals(
                    alreadyBoundCode,
                    ConfigurationWorkbenchDecisionCodes.AlreadyBound,
                    StringComparison.Ordinal);
                var stale = string.Equals(
                    staleCode,
                    ConfigurationWorkbenchDecisionCodes.Stale,
                    StringComparison.Ordinal);
                var replaceRequired = string.Equals(
                    replaceRequiredCode,
                    ConfigurationWorkbenchDecisionCodes.ReplaceRequired,
                    StringComparison.Ordinal);
                var removeConfirmation = string.Equals(
                    removeConfirmationCode,
                    ConfigurationWorkbenchDecisionCodes.RemoveConfirmation,
                    StringComparison.Ordinal);
                var inactiveProfileDisabled = string.Equals(
                    inactiveProfileDisabledCode,
                    ConfigurationWorkbenchDecisionCodes.Disabled,
                    StringComparison.Ordinal);
                var contextSwitchStale = string.Equals(
                    contextSwitchStaleCode,
                    ConfigurationWorkbenchDecisionCodes.Stale,
                    StringComparison.Ordinal);
                var success = configurationLeft &&
                    catalogRight &&
                    leftPaneRatioWithinTolerance &&
                    dropTargetsConfigured &&
                    trashBetweenPanes &&
                    sourceButtonsEqual &&
                    sourceButtonsLabeled &&
                    sourceButtonsCompact &&
                    sourceButtonGeometryStable &&
                    sourceButtonWidthScanStable &&
                    iconGuidance &&
                    onlineQueueButtonAdjacent &&
                    systemIconLibrary &&
                    onlineAllTypesAvailable &&
                    typeFiltersBilingual &&
                    resourceDetailsAndVersionsVisible &&
                    onlineDirectInstallReady &&
                    onlineDirectInstallPreview &&
                    onlineMultiSelectDownload &&
                    onlineMultiSelectQueue &&
                    onlineNonKopFilesRemainNonKop &&
                    onlineNonKopPreviewDownload &&
                    onlineKopPreviewDownload &&
                    localAllTypesAvailable &&
                    localOnlyKopInstallable &&
                    localVersionSelection &&
                    localFolderGuidance &&
                    localNonKopRejected &&
                    offlineLocalCatalogAllTypes &&
                    offlineLocalCatalogVersioned &&
                    offlineLocalCatalogKopOnlyInstallable &&
                    offlineLocalCatalogDescriptions &&
                    dragThresholdConfigured &&
                    trashAcceptsBoundPackage &&
                    trashRejectsCatalogResource &&
                    trashRejectsStalePackage &&
                    previewMode &&
                    string.Equals(
                        defaultSource,
                        "local",
                        StringComparison.Ordinal) &&
                    sourceSwitchToOnline &&
                    sourceReturnsLocal &&
                    localResourceCount == 12 &&
                    resourceTokenCreated &&
                    currentTokenResolves &&
                    dragTokenMinimal &&
                    localReady &&
                    onlineReady &&
                    onlineOnly &&
                    alreadyBound &&
                    stale &&
                    replaceRequired &&
                    replaceRelatedResourceStable &&
                    removeConfirmation &&
                    inactiveProfileDisabled &&
                    contextSwitchStale &&
                    identityWhitespaceDistinct &&
                    networkCallCount == 0 &&
                    mutationCallCount == 0 &&
                    simVersionLockedDuringOperation &&
                    minimumWindowLayoutStable &&
                    repositoryNavigationRemoved &&
                    configurationSwitchRouteStable &&
                    legacyConfigurationRouteStable;

                Console.WriteLine(new JavaScriptSerializer().Serialize(new
                {
                    horizontalLayout = configurationLeft &&
                        trashBetweenPanes && catalogRight,
                    threePaneLayout = configurationLeft &&
                        trashBetweenPanes && catalogRight,
                    configurationLeft,
                    catalogRight,
                    leftPanePercent,
                    leftPaneRatioWithinTolerance,
                    dropTargetsConfigured,
                    trashBetweenPanes,
                    sourceButtonsEqual,
                    sourceButtonsLabeled,
                    sourceButtonsCompact,
                    sourceButtonGeometryStable,
                    sourceButtonWidthScanStable,
                    iconGuidance,
                    onlineQueueButtonAdjacent,
                    systemIconLibrary,
                    sourceButtonWidth,
                    sourceButtonHeight,
                    sourceButtonGap,
                    onlineAllTypesAvailable,
                    typeFiltersBilingual,
                    resourceDetailsAndVersionsVisible,
                    onlineDirectInstallReady,
                    onlineDirectInstallPreview,
                    onlineMultiSelectDownload,
                    onlineMultiSelectQueue,
                    onlineNonKopFilesRemainNonKop,
                    onlineNonKopPreviewDownload,
                    onlineKopPreviewDownload,
                    localAllTypesAvailable,
                    localOnlyKopInstallable,
                    localVersionSelection,
                    localFolderGuidance,
                    localNonKopRejected,
                    offlineLocalCatalogAllTypes,
                    offlineLocalCatalogVersioned,
                    offlineLocalCatalogKopOnlyInstallable,
                    offlineLocalCatalogDescriptions,
                    dragThresholdConfigured,
                    trashAcceptsBoundPackage,
                    trashRejectsCatalogResource,
                    trashRejectsStalePackage,
                    previewMode,
                    defaultSource,
                    sourceSwitchToOnline,
                    sourceReturnsLocal,
                    localResourceCount,
                    resourceTokenCreated,
                    currentTokenResolves,
                    dragTokenMinimal,
                    localReadyCode,
                    onlineReadyCode,
                    onlineOnlyCode,
                    alreadyBoundCode,
                    staleCode,
                    replaceRequiredCode,
                    replaceRelatedResourceStable,
                    removeConfirmationCode,
                    inactiveProfileDisabledCode,
                    contextSwitchStaleCode,
                    identityWhitespaceDistinct,
                    networkCallCount,
                    mutationCallCount,
                    simVersionLockedDuringOperation,
                    minimumWindowLayoutStable,
                    repositoryNavigationRemoved,
                    configurationSwitchRouteStable,
                    legacyConfigurationRouteStable,
                    success,
                }));
                return success ? 0 : 17;
            }
            finally
            {
                RestoreWorkbenchEnvironment(previousEnvironment);
                TryDeleteFixtureDirectory(fixtureRoot);
            }
        }

        private static int RunV2ConfigurationSwitchPreviewScreenshot(
            string screenshotPath)
        {
            if (string.IsNullOrWhiteSpace(screenshotPath))
            {
                Console.Error.WriteLine(
                    "--configuration-switch-preview requires " +
                    "--screenshot <path>.");
                return 19;
            }

            var fixtureRoot = Path.Combine(
                Path.GetTempPath(),
                "iiqworks-v2-configuration-switch-preview-" +
                    Guid.NewGuid().ToString("N"));
            var previousEnvironment = CaptureWorkbenchEnvironment();
            try
            {
                ApplyWorkbenchFixtureEnvironment(fixtureRoot);
                var service = new ToolboxService(
                    CreateWorkbenchFixturePaths(fixtureRoot));
                using (var form = new MainForm(service))
                {
                    form.LoadConfigurationSwitchPreview();
                    CaptureFormOffscreen(
                        form,
                        Path.GetFullPath(screenshotPath));
                    return form.ConfigurationSwitchPageReadyForProbe &&
                        form.ConfigurationSwitchPackagesReadOnlyForProbe &&
                        form.ConfigurationSwitchProfileCountForProbe == 3
                            ? 0
                            : 19;
                }
            }
            finally
            {
                RestoreWorkbenchEnvironment(previousEnvironment);
                TryDeleteFixtureDirectory(fixtureRoot);
            }
        }

        private static int RunV2WorkbenchPreviewScreenshot(
            string screenshotPath,
            bool showOnlineSource,
            bool showInactiveProfile)
        {
            if (string.IsNullOrWhiteSpace(screenshotPath))
            {
                Console.Error.WriteLine(
                    "--workbench-preview requires --screenshot <path>.");
                return 18;
            }

            var fixtureRoot = Path.Combine(
                Path.GetTempPath(),
                "iiqworks-v2-workbench-preview-" +
                    Guid.NewGuid().ToString("N"));
            var previousEnvironment = CaptureWorkbenchEnvironment();
            try
            {
                ApplyWorkbenchFixtureEnvironment(fixtureRoot);
                var service = new ToolboxService(
                    CreateWorkbenchFixturePaths(fixtureRoot));
                using (var form = new MainForm(service))
                {
                    form.LoadConfigurationWorkbenchPreview();
                    if (showInactiveProfile)
                    {
                        form.SelectWorkbenchProfileForPreview(
                            "commissioning-cell");
                    }
                    if (showOnlineSource)
                    {
                        form.SelectWorkbenchSourceForPreview(
                            ResourceCatalogSource.Online);
                    }
                    CaptureFormOffscreen(
                        form,
                        Path.GetFullPath(screenshotPath));
                }
                return 0;
            }
            finally
            {
                RestoreWorkbenchEnvironment(previousEnvironment);
                TryDeleteFixtureDirectory(fixtureRoot);
            }
        }

        private static int RunMessageDialogPreviewScreenshot(
            string screenshotPath)
        {
            if (string.IsNullOrWhiteSpace(screenshotPath))
            {
                Console.Error.WriteLine(
                    "--message-dialog-preview requires --screenshot <path>.");
                return 20;
            }

            using (var dialog =
                ToolboxMessageDialog.CreateConfirmationPreview())
            {
                CaptureFormOffscreen(
                    dialog,
                    Path.GetFullPath(screenshotPath));
            }
            return 0;
        }

        private static ToolboxPaths CreateWorkbenchFixturePaths(
            string fixtureRoot)
        {
            return ToolboxPaths.Create(
                Path.Combine(fixtureRoot, "user", "iiQWorks.Sim 1.3"),
                Path.Combine(fixtureRoot, "install", "iiQWorks.Sim 1.3"),
                Path.Combine(fixtureRoot, "engine.config"),
                Path.Combine(fixtureRoot, "VcActivatorCmd.exe"),
                "http://127.0.0.1:1/",
                Path.Combine(fixtureRoot, "repository"),
                "1.3");
        }

        private static Dictionary<string, string>
            CaptureWorkbenchEnvironment()
        {
            var result = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var name in WorkbenchEnvironmentNames())
            {
                result[name] = Environment.GetEnvironmentVariable(name);
            }
            return result;
        }

        private static void ApplyWorkbenchFixtureEnvironment(
            string fixtureRoot)
        {
            var syntheticInstallRoot = Path.Combine(
                fixtureRoot,
                "install",
                "iiQWorks.Sim 1.3");
            Directory.CreateDirectory(syntheticInstallRoot);
            File.WriteAllBytes(
                Path.Combine(
                    syntheticInstallRoot,
                    "UX.Kuka.Sim.ApplicationCore.dll"),
                new byte[] { 0 });
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_LOCALAPPDATA",
                Path.Combine(fixtureRoot, "local-app-data"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_PROGRAMFILES",
                Path.Combine(fixtureRoot, "program-files"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COMMONAPPDATA",
                Path.Combine(fixtureRoot, "common-app-data"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_PUBLIC",
                Path.Combine(fixtureRoot, "public"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_SERVICE",
                Path.Combine(fixtureRoot, "cockpit-service.exe"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_LOG_ROOT",
                Path.Combine(fixtureRoot, "audit"));
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_SANDBOX_DISCOVER_ALL",
                "0");

            var downloadsRoot = Path.Combine(
                fixtureRoot,
                "local-app-data",
                "KUKA",
                "iiQWorks.Cockpit 1.4",
                "Downloads");
            var localFixtureItems = new[]
            {
                new
                {
                    Type = "application",
                    Identifier = "fixture.application",
                    Version = "2.0.0",
                    FileName = "fixture-application-2.0.0.zip",
                    DisplayName = "Fixture Application",
                    Description = "Fixture application description.",
                    Author = "KUKA",
                },
                new
                {
                    Type = "application",
                    Identifier = "fixture.application",
                    Version = "1.0.0",
                    FileName = "fixture-application-1.0.0.zip",
                    DisplayName = "Fixture Application",
                    Description = "Fixture application description.",
                    Author = "KUKA",
                },
                new
                {
                    Type = "os",
                    Identifier = "fixture.os",
                    Version = "9.3.0",
                    FileName = "fixture-os-9.3.0.zip",
                    DisplayName = "Fixture OS",
                    Description = "Fixture operating system description.",
                    Author = "KUKA",
                },
            };
            foreach (var item in localFixtureItems)
            {
                var versionRoot = Path.Combine(
                    downloadsRoot,
                    item.Identifier,
                    item.Version);
                Directory.CreateDirectory(versionRoot);
                File.WriteAllBytes(
                    Path.Combine(versionRoot, item.FileName),
                    new byte[] { 1, 2, 3 });
            }
            var indexPath = Path.Combine(
                fixtureRoot,
                "cockpit-index.json");
            File.WriteAllText(
                indexPath,
                new JavaScriptSerializer().Serialize(localFixtureItems),
                Encoding.UTF8);
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_DOWNLOADS",
                downloadsRoot);
            Environment.SetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE",
                indexPath);
        }

        private static void RestoreWorkbenchEnvironment(
            IDictionary<string, string> values)
        {
            foreach (var item in values)
            {
                Environment.SetEnvironmentVariable(item.Key, item.Value);
            }
        }

        private static string[] WorkbenchEnvironmentNames()
        {
            return new[]
            {
                "IIQWORKS_TOOLBOX_LOCALAPPDATA",
                "IIQWORKS_TOOLBOX_PROGRAMFILES",
                "IIQWORKS_TOOLBOX_COMMONAPPDATA",
                "IIQWORKS_TOOLBOX_PUBLIC",
                "IIQWORKS_TOOLBOX_COCKPIT_SERVICE",
                "IIQWORKS_TOOLBOX_LOG_ROOT",
                "IIQWORKS_TOOLBOX_SANDBOX_DISCOVER_ALL",
                "IIQWORKS_TOOLBOX_COCKPIT_DOWNLOADS",
                "IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE",
            };
        }

        private static void TryDeleteFixtureDirectory(string fixtureRoot)
        {
            try
            {
                if (Directory.Exists(fixtureRoot))
                {
                    Directory.Delete(fixtureRoot, true);
                }
            }
            catch
            {
            }
        }

        private static int RunV2ShellProbe()
        {
            var expectedRouteIds = new[]
            {
                AppRoute.ConfigurationSwitchId,
                AppRoute.ConfigurationId,
                AppRoute.DiagnosticsId,
                AppRoute.LicensingId,
                AppRoute.SettingsId,
            };
            var routes = AppRoute.All
                .OrderBy(route => route.Order)
                .ToArray();
            var routeIds = routes
                .Select(route => route.Id)
                .ToArray();
            var routesUnique = routeIds.Length == 5 &&
                routeIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() ==
                    routeIds.Length;
            var stableRouteIds = routeIds.SequenceEqual(expectedRouteIds);
            var routeLookupCaseInsensitive = routes.All(route =>
                object.ReferenceEquals(
                    AppRoute.Find(route.Id.ToUpperInvariant()),
                    route));

            var fixtureRoot = Path.Combine(
                Path.GetTempPath(),
                "iiqworks-v2-shell-self-test-" +
                    Guid.NewGuid().ToString("N"));
            var paths = ToolboxPaths.Create(
                Path.Combine(fixtureRoot, "user"),
                Path.Combine(fixtureRoot, "install"),
                Path.Combine(fixtureRoot, "engine.config"),
                Path.Combine(fixtureRoot, "VcActivatorCmd.exe"),
                "http://127.0.0.1:1/",
                Path.Combine(fixtureRoot, "repository"),
                "1.3");

            var profile = new KopProfileInfo
            {
                Name = "v2-fixture",
            };
            profile.Packages.Add(new OptionPackageInfo
            {
                Name = "fixture-package",
                Version = "1.0.0",
            });
            var sourceStatus = new ToolboxStatus
            {
                ActiveProfile = profile.Name,
                VisualComponentsEngineProcessCount = 2,
                Error = "fixture-error",
                RepositoryError = "fixture-repository-error",
            };
            sourceStatus.Profiles.Add(profile);
            sourceStatus.RepositoryPackages.Add(new RepositoryPackageInfo
            {
                Name = "fixture-repository-package",
                Version = "2.0.0",
            });
            sourceStatus.BlockingProcesses.Add(" fixture-blocker ");

            var snapshot = WorkspaceContext.Create(paths, sourceStatus);
            sourceStatus.ActiveProfile = "mutated-profile";
            sourceStatus.VisualComponentsEngineProcessCount = 99;
            sourceStatus.Error = "mutated-error";
            sourceStatus.RepositoryError = "mutated-repository-error";
            sourceStatus.Profiles.Clear();
            sourceStatus.RepositoryPackages.Clear();
            sourceStatus.BlockingProcesses.Clear();
            sourceStatus.BlockingProcesses.Add("mutated-blocker");
            profile.Packages.Add(new OptionPackageInfo
            {
                Name = "mutated-package",
                Version = "9.9.9",
            });

            var snapshotStable =
                string.Equals(
                    snapshot.ActiveProfile,
                    "v2-fixture",
                    StringComparison.Ordinal) &&
                snapshot.ProfileCount == 1 &&
                snapshot.ActiveProfileResourceCount == 1 &&
                snapshot.RepositoryPackageCount == 1 &&
                snapshot.VisualComponentsEngineProcessCount == 2 &&
                string.Equals(
                    snapshot.Error,
                    "fixture-error",
                    StringComparison.Ordinal) &&
                string.Equals(
                    snapshot.RepositoryError,
                    "fixture-repository-error",
                    StringComparison.Ordinal);
            var blockerCopyStable = snapshot.BlockingProcesses.Count == 1 &&
                string.Equals(
                    snapshot.BlockingProcesses[0],
                    "fixture-blocker",
                    StringComparison.Ordinal);
            var blockersReadOnly = false;
            var blockers = snapshot.BlockingProcesses as IList<string>;
            if (blockers != null)
            {
                try
                {
                    blockers.Add("not-allowed");
                }
                catch (NotSupportedException)
                {
                    blockersReadOnly = true;
                }
            }

            var shellConfigured = false;
            var windowChromeConfigured = false;
            var windowChromeHitTestsStable = false;
            var windowManualResizeBoundsStable = false;
            var headerLayoutStable = false;
            var navigationContextLayoutStable = false;
            var deviceManagerLayoutStable = false;
            var deviceReportActionsVisible = false;
            var pathSettingsLayoutStable = false;
            var configurationSwitchStartupPage = false;
            var repositoryNavigationRemoved = false;
            var batchManagerUnderConfiguration = false;
            var configurationSwitchClickAccepted = false;
            var configurationSwitchPageHosted = false;
            var configurationSwitchPackagesReadOnly = false;
            var configurationSwitchSelectionHandoff = false;
            var configurationSwitchLegacySelection = string.Empty;
            var configurationSwitchWorkbenchSelection = string.Empty;
            var diagnosticsClickAccepted = false;
            var unknownRouteRejected = false;
            var navigationSelectionMatches = false;
            var existingPageHosted = false;
            var v1StatusPreserved = false;
            var service = new ToolboxService(paths);
            var previousLogRoot = Environment.GetEnvironmentVariable(
                "IIQWORKS_TOOLBOX_LOG_ROOT");
            try
            {
                Environment.SetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_LOG_ROOT",
                    Path.Combine(fixtureRoot, "audit"));
                using (var form = new MainForm(service))
                {
                    form.LoadStatusForPreview(false);
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-32000, -32000);
                    form.ShowInTaskbar = false;
                    form.Show();
                    Application.DoEvents();
                    try
                    {
                        shellConfigured = form.V2ShellConfigured;
                        windowChromeConfigured =
                            form.WindowChromeConfiguredForProbe;
                        windowChromeHitTestsStable =
                            form.WindowChromeHitTestsStableForProbe;
                        windowManualResizeBoundsStable =
                            form.WindowManualResizeBoundsStableForProbe;
                        headerLayoutStable =
                            form.HeaderLayoutStableForProbe;
                        navigationContextLayoutStable =
                            form.NavigationContextLayoutStableForProbe;
                        var defaultClientSize = form.ClientSize;
                        form.ClientSize = new Size(1160, 680);
                        Application.DoEvents();
                        headerLayoutStable = headerLayoutStable &&
                            form.HeaderLayoutStableForProbe;
                        navigationContextLayoutStable =
                            navigationContextLayoutStable &&
                            form.NavigationContextLayoutStableForProbe;
                        form.ClientSize = defaultClientSize;
                        Application.DoEvents();
                        configurationSwitchStartupPage =
                            form.ConfigurationSwitchIsStartupPageForProbe;
                        var routeBeforeUnknownClick = form.ActiveRouteId;
                        unknownRouteRejected =
                            !form.PerformV2RouteClickForPreview(
                                "unknown-route",
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                routeBeforeUnknownClick,
                                StringComparison.Ordinal);
                        var routeBeforeRepositoryClick = form.ActiveRouteId;
                        repositoryNavigationRemoved =
                            !form.PerformV2RouteClickForPreview(
                                AppRoute.RepositoryId,
                                RepositorySource.Online) &&
                            string.Equals(
                                form.ActiveRouteId,
                                routeBeforeRepositoryClick,
                                StringComparison.Ordinal) &&
                            form.NavigationSelectionMatchesCurrentPage;
                        form.ShowOnlineRepositoryPage(true);
                        Application.DoEvents();
                        batchManagerUnderConfiguration = string.Equals(
                                form.ActiveRouteId,
                                AppRoute.ConfigurationId,
                                StringComparison.Ordinal) &&
                            form.NavigationSelectionMatchesCurrentPage &&
                            form.ActiveRouteHostsExpectedV1Page;
                        form.LoadConfigurationSwitchPreview();
                        Application.DoEvents();
                        configurationSwitchClickAccepted =
                            form.PerformV2RouteClickForPreview(
                                AppRoute.ConfigurationId,
                                RepositorySource.Local) &&
                            form.PerformV2RouteClickForPreview(
                                AppRoute.ConfigurationSwitchId,
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                AppRoute.ConfigurationSwitchId,
                                StringComparison.Ordinal) &&
                            form.NavigationSelectionMatchesCurrentPage;
                        configurationSwitchPageHosted =
                            form.ActiveRouteHostsExpectedV1Page &&
                            form.ConfigurationSwitchPageReadyForProbe &&
                            form.ConfigurationSwitchProfileCountForProbe == 3;
                        configurationSwitchPackagesReadOnly =
                            form.ConfigurationSwitchPackagesReadOnlyForProbe;
                        configurationSwitchSelectionHandoff =
                            form.ExerciseConfigurationSwitchSelectionHandoffForProbe(
                                "commissioning-cell");
                        configurationSwitchLegacySelection =
                            form.LegacySelectedProfileNameForProbe;
                        configurationSwitchWorkbenchSelection =
                            form.WorkbenchSelectedProfileNameForProbe;
                        diagnosticsClickAccepted =
                            form.PerformV2RouteClickForPreview(
                                AppRoute.DiagnosticsId,
                                RepositorySource.Local) &&
                            string.Equals(
                                form.ActiveRouteId,
                                AppRoute.DiagnosticsId,
                                StringComparison.Ordinal);
                        navigationSelectionMatches =
                            form.NavigationSelectionMatchesCurrentPage;
                        existingPageHosted =
                            form.ActiveRouteHostsExpectedV1Page;
                        v1StatusPreserved =
                            form.WorkspaceContextMatchesV1Status;
                        form.ClientSize = new Size(1160, 680);
                        form.ShowDeviceManagerPage(1);
                        Application.DoEvents();
                        form.PerformLayout();
                        deviceManagerLayoutStable =
                            form.DeviceManagerLayoutStableForProbe;
                        deviceReportActionsVisible =
                            form.DeviceManagerReportActionsVisibleForProbe;
                        form.ShowPathSettingsPage();
                        Application.DoEvents();
                        form.PerformLayout();
                        pathSettingsLayoutStable =
                            form.PathSettingsLayoutStableForProbe;
                        form.ClientSize = defaultClientSize;
                    }
                    finally
                    {
                        form.Hide();
                    }
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable(
                    "IIQWORKS_TOOLBOX_LOG_ROOT",
                    previousLogRoot);
                try
                {
                    Directory.Delete(fixtureRoot, true);
                }
                catch
                {
                }
            }

            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                routeIds,
                routesUnique,
                routeLookupCaseInsensitive,
                shellConfigured,
                windowChromeConfigured,
                windowChromeHitTestsStable,
                windowManualResizeBoundsStable,
                headerLayoutStable,
                navigationContextLayoutStable,
                deviceManagerLayoutStable,
                deviceReportActionsVisible,
                pathSettingsLayoutStable,
                configurationSwitchStartupPage,
                repositoryNavigationRemoved,
                batchManagerUnderConfiguration,
                configurationSwitchClickAccepted,
                configurationSwitchPageHosted,
                configurationSwitchPackagesReadOnly,
                configurationSwitchSelectionHandoff,
                configurationSwitchLegacySelection,
                configurationSwitchWorkbenchSelection,
                diagnosticsClickAccepted,
                unknownRouteRejected,
                navigationSelectionMatches,
                existingPageHosted,
                v1StatusPreserved,
                snapshotStable,
                blockerCopyStable,
                blockersReadOnly,
            }));

            var success = stableRouteIds &&
                routesUnique &&
                routeLookupCaseInsensitive &&
                shellConfigured &&
                windowChromeConfigured &&
                windowChromeHitTestsStable &&
                windowManualResizeBoundsStable &&
                headerLayoutStable &&
                navigationContextLayoutStable &&
                deviceManagerLayoutStable &&
                deviceReportActionsVisible &&
                pathSettingsLayoutStable &&
                configurationSwitchStartupPage &&
                repositoryNavigationRemoved &&
                batchManagerUnderConfiguration &&
                configurationSwitchClickAccepted &&
                configurationSwitchPageHosted &&
                configurationSwitchPackagesReadOnly &&
                configurationSwitchSelectionHandoff &&
                diagnosticsClickAccepted &&
                unknownRouteRejected &&
                navigationSelectionMatches &&
                existingPageHosted &&
                v1StatusPreserved &&
                snapshotStable &&
                blockerCopyStable &&
                blockersReadOnly;
            return success ? 0 : 16;
        }

        private static void CaptureFormOffscreen(
            Form form,
            string screenshotPath)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            form.PerformLayout();
            using (var bitmap = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(
                    bitmap,
                    new Rectangle(0, 0, form.Width, form.Height));
                var parent = Path.GetDirectoryName(screenshotPath);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    Directory.CreateDirectory(parent);
                }
                bitmap.Save(screenshotPath);
            }
            form.Hide();
        }

        private static int RunKopInstallPlanningSelfTest()
        {
            var compatibleDependency = NewPlanningCandidate(
                "Fixture.Foundation",
                "1.5.0.0");
            var tooNewDependency = NewPlanningCandidate(
                "Fixture.Foundation",
                "2.1.0.0");
            var middle = NewPlanningCandidate(
                "Fixture.Middle",
                "2.0.0.0",
                NewPlanningDependency(
                    "Option",
                    "Fixture.Foundation",
                    "[1.0;2.0)"));
            var root = NewPlanningCandidate(
                "Fixture.Root",
                "3.0.0.0",
                NewPlanningDependency(
                    "Application",
                    "IiQWorksSim",
                    "[1.3;1.4)"),
                NewPlanningDependency(
                    "Option",
                    "Fixture.IgnoredInSim",
                    "[1.0;2.0)",
                    true),
                NewPlanningDependency(
                    "Option",
                    "Fixture.Middle",
                    "[2.0;3.0)"));
            var repository = new Dictionary<
                string,
                IEnumerable<KopInstallCandidate>>(
                    StringComparer.OrdinalIgnoreCase)
            {
                {
                    "Fixture.Foundation",
                    new[] { tooNewDependency, compatibleDependency }
                },
                { "Fixture.Middle", new[] { middle } },
                { "Fixture.Root", new[] { root } },
            };
            Func<string, IEnumerable<KopInstallCandidate>> provider = name =>
            {
                IEnumerable<KopInstallCandidate> candidates;
                return repository.TryGetValue(name, out candidates)
                    ? candidates
                    : new KopInstallCandidate[0];
            };

            var plan = KopInstallPlanner.Build(
                root,
                new OptionPackageInfo[0],
                provider);
            var dependencyOrder = plan.Items
                .Select(item => item.Name + " " + item.Version)
                .ToArray();
            var highestCompatibleSelected = dependencyOrder.Length == 3 &&
                string.Equals(
                    dependencyOrder[0],
                    "Fixture.Foundation 1.5.0.0",
                    StringComparison.Ordinal);
            var prerequisitesFirst = dependencyOrder.SequenceEqual(new[]
            {
                "Fixture.Foundation 1.5.0.0",
                "Fixture.Middle 2.0.0.0",
                "Fixture.Root 3.0.0.0",
            });
            var applicationDependencyIgnored = !dependencyOrder.Any(item =>
                item.StartsWith(
                    "IiQWorksSim ",
                    StringComparison.OrdinalIgnoreCase));
            var ignoredSimDependencyExcluded = !dependencyOrder.Any(item =>
                item.StartsWith(
                    "Fixture.IgnoredInSim ",
                    StringComparison.OrdinalIgnoreCase));

            var alreadyInstalledPlan = KopInstallPlanner.Build(
                root,
                new[]
                {
                    new OptionPackageInfo
                    {
                        Name = "Fixture.Foundation",
                        Version = "1.5.0.0",
                    },
                },
                provider);
            var installedPrerequisiteSkipped =
                alreadyInstalledPlan.Success &&
                alreadyInstalledPlan.Items.Count == 2 &&
                alreadyInstalledPlan.AlreadySatisfied.Any(item =>
                    string.Equals(
                        item.Name,
                        "Fixture.Foundation",
                        StringComparison.OrdinalIgnoreCase));

            var conflictPlan = KopInstallPlanner.Build(
                root,
                new[]
                {
                    new OptionPackageInfo
                    {
                        Name = "Fixture.Foundation",
                        Version = "2.1.0.0",
                    },
                },
                provider);
            var conflictingInstalledVersionRejected =
                !conflictPlan.Success &&
                (conflictPlan.Error ?? string.Empty).Contains(
                    "不会隐式替换版本");

            var missingPlan = KopInstallPlanner.Build(
                root,
                new OptionPackageInfo[0],
                name => string.Equals(
                        name,
                        "Fixture.Middle",
                        StringComparison.OrdinalIgnoreCase)
                    ? new[] { middle }
                    : new KopInstallCandidate[0]);
            var missingDependencyRejected = !missingPlan.Success &&
                (missingPlan.Error ?? string.Empty).Contains(
                    "本地仓库没有满足范围的版本");

            var cycleA = NewPlanningCandidate(
                "Fixture.CycleA",
                "1.0.0.0",
                NewPlanningDependency(
                    "Option",
                    "Fixture.CycleB",
                    "[1.0;2.0)"));
            var cycleB = NewPlanningCandidate(
                "Fixture.CycleB",
                "1.0.0.0",
                NewPlanningDependency(
                    "Option",
                    "Fixture.CycleA",
                    "[1.0;2.0)"));
            var cyclePlan = KopInstallPlanner.Build(
                cycleA,
                new OptionPackageInfo[0],
                name => string.Equals(
                        name,
                        cycleA.Name,
                        StringComparison.OrdinalIgnoreCase)
                    ? new[] { cycleA }
                    : string.Equals(
                            name,
                            cycleB.Name,
                            StringComparison.OrdinalIgnoreCase)
                        ? new[] { cycleB }
                        : new KopInstallCandidate[0]);
            var cycleRejected = !cyclePlan.Success &&
                (cyclePlan.Error ?? string.Empty).Contains("依赖循环");

            var success = plan.Success &&
                highestCompatibleSelected &&
                prerequisitesFirst &&
                applicationDependencyIgnored &&
                ignoredSimDependencyExcluded &&
                installedPrerequisiteSkipped &&
                conflictingInstalledVersionRejected &&
                missingDependencyRejected &&
                cycleRejected;
            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                plan.Success,
                dependencyOrder,
                highestCompatibleSelected,
                prerequisitesFirst,
                applicationDependencyIgnored,
                ignoredSimDependencyExcluded,
                installedPrerequisiteSkipped,
                conflictingInstalledVersionRejected,
                missingDependencyRejected,
                cycleRejected,
                realNetworkCallCount = 0,
                realMutationCallCount = 0,
                success,
            }));
            return success ? 0 : 25;
        }

        private static int RunKopInstallProgressSelfTest()
        {
            var updates = new List<PackageInstallProgress>();
            var reporter = new PackageInstallProgressReporter(
                new InlineProgress<PackageInstallProgress>(updates.Add));
            reporter.Report(
                PackageInstallProgressStage.ResolvingDependencies,
                5,
                false,
                "resolve");
            reporter.Report(
                PackageInstallProgressStage.StartingCockpitService,
                20,
                true,
                "service");
            reporter.Report(
                PackageInstallProgressStage.InstallingPackages,
                35,
                true,
                "install",
                0,
                3);
            reporter.Report(
                PackageInstallProgressStage.VerifyingProfile,
                82,
                false,
                "verify",
                2,
                3);
            reporter.Report(
                PackageInstallProgressStage.Completed,
                100,
                false,
                "complete",
                3,
                3);

            var monotonic = updates
                .Select(item => item.Percent)
                .Zip(
                    updates.Select(item => item.Percent).Skip(1),
                    (left, right) => right >= left)
                .All(value => value);
            var installStageIndeterminate = updates.Any(item =>
                item.Stage == PackageInstallProgressStage.InstallingPackages &&
                item.IsIndeterminate &&
                item.TotalItems == 3);
            var verificationDeterminate = updates.Any(item =>
                item.Stage == PackageInstallProgressStage.VerifyingProfile &&
                !item.IsIndeterminate &&
                item.CompletedItems == 2);
            var completedAt100 = updates.Last().Stage ==
                    PackageInstallProgressStage.Completed &&
                updates.Last().Percent == 100 &&
                !updates.Last().IsIndeterminate;
            var success = updates.Count == 5 &&
                monotonic &&
                installStageIndeterminate &&
                verificationDeterminate &&
                completedAt100;
            Console.WriteLine(new JavaScriptSerializer().Serialize(new
            {
                updateCount = updates.Count,
                percents = updates.Select(item => item.Percent).ToArray(),
                monotonic,
                installStageIndeterminate,
                verificationDeterminate,
                completedAt100,
                realNetworkCallCount = 0,
                realMutationCallCount = 0,
                success,
            }));
            return success ? 0 : 26;
        }

        private static KopInstallCandidate NewPlanningCandidate(
            string name,
            string version,
            params KopDependencyVersionInfo[] dependencies)
        {
            var manifest = new KopPackageManifest
            {
                Name = name,
                DisplayName = name,
                Version = version,
                FilePath = Path.Combine(
                    Path.GetTempPath(),
                    name + "-" + version + ".kop"),
            };
            manifest.Dependencies.AddRange(dependencies ??
                new KopDependencyVersionInfo[0]);
            return new KopInstallCandidate
            {
                Manifest = manifest,
                Sha256 = new string('A', 64),
            };
        }

        private static KopDependencyVersionInfo NewPlanningDependency(
            string dependencyType,
            string identifier,
            string versionRange,
            bool ignoreInSim = false)
        {
            return new KopDependencyVersionInfo
            {
                DependencyType = dependencyType,
                Identifier = identifier,
                VersionRange = versionRange,
                IsSupported = true,
                IgnoreDependencyInSimOptionManagement = ignoreInSim,
            };
        }

        private sealed class InlineProgress<T> : IProgress<T>
        {
            private readonly Action<T> report;

            internal InlineProgress(Action<T> report)
            {
                this.report = report;
            }

            public void Report(T value)
            {
                report(value);
            }
        }

        private static Dictionary<string, string> ParseArguments(string[] args)
        {
            var result = new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < args.Length; index++)
            {
                var token = args[index];
                if (!token.StartsWith("--", StringComparison.Ordinal))
                {
                    continue;
                }

                var key = token.Substring(2);
                var value = "true";
                if (index + 1 < args.Length &&
                    !args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    value = args[++index];
                }

                result[key] = value;
            }

            return result;
        }

        private static string GetOption(
            IDictionary<string, string> options,
            string key)
        {
            string value;
            return options.TryGetValue(key, out value) ? value : null;
        }

        private static DeviceManagerHost CreateDeviceManagerHost(
            IDictionary<string, string> options)
        {
            var cliAddress = GetOption(options, "device-host-cli");
            var displayAddress = GetOption(options, "device-host-display");
            return new DeviceManagerHost
            {
                CliAddress = cliAddress,
                DisplayAddress = string.IsNullOrWhiteSpace(displayAddress)
                    ? cliAddress
                    : displayAddress,
                IsLocal = string.Equals(
                    cliAddress,
                    "*",
                    StringComparison.Ordinal),
            };
        }

        private static DeviceManagerHost ResolveRegisteredDeviceManagerHost(
            IDictionary<string, string> options,
            DeviceManagerService service)
        {
            var requested = GetOption(options, "device-host-cli");
            if (string.IsNullOrWhiteSpace(requested))
            {
                requested = "*";
            }
            var host = service.DiscoverControllerHosts().FirstOrDefault(
                candidate => string.Equals(
                    candidate.CliAddress,
                    requested.Trim(),
                    StringComparison.OrdinalIgnoreCase));
            if (host == null)
            {
                throw new InvalidOperationException(
                    "The selected Controller Manager host is not registered.");
            }
            return host;
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string ReadJsonString(
            IDictionary<string, object> source,
            params string[] names)
        {
            foreach (var name in names)
            {
                object value;
                if (source.TryGetValue(name, out value))
                {
                    return value == null ? null : Convert.ToString(value);
                }
            }
            return null;
        }

        private static string[] ReadJsonStrings(
            IDictionary<string, object> source,
            string name)
        {
            object value;
            var values = source.TryGetValue(name, out value)
                ? value as object[]
                : null;
            return values == null
                ? new string[0]
                : values
                    .Select(Convert.ToString)
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToArray();
        }
    }
}
