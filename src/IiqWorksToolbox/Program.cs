using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace IiqWorksToolbox
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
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
                }));
                return 0;
            }
            if (options.ContainsKey("check-update") ||
                options.ContainsKey("download-update"))
            {
                var updateService = new ToolboxUpdateService();
                var check = updateService.CheckAsync(
                    System.Threading.CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
                if (options.ContainsKey("check-update") ||
                    !check.Success ||
                    !check.UpdateAvailable)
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
                return operationResult.Success ? 0 : 2;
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
                Console.WriteLine(
                    new JavaScriptSerializer().Serialize(new
                    {
                        selectedInstanceBoundToHost =
                            object.ReferenceEquals(instance.Host, host),
                        userQueryArguments = deviceService
                            .BuildUserQueryArguments(instance)
                            .ToArray(),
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
            using (var form = new MainForm(service))
            {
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
                        Directory.CreateDirectory(Path.GetDirectoryName(screenshotPath));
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
