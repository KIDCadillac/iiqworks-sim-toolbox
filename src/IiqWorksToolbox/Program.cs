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
                var result = service.DownloadCockpitPackages(
                    selections,
                    null,
                    System.Threading.CancellationToken.None);
                Console.WriteLine(SerializeCockpitBatch(result));
                return result.Success ? 0 : 7;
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
            using (var form = new MainForm(service))
            {
                if (options.ContainsKey("screenshot"))
                {
                    var screenshotPath = Path.GetFullPath(
                        GetOption(options, "screenshot"));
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
                    else if (options.ContainsKey("paths-page"))
                    {
                        form.ShowPathSettingsPage();
                    }
                    form.StartPosition = FormStartPosition.Manual;
                    form.Location = new Point(-32000, -32000);
                    form.ShowInTaskbar = false;
                    form.Show();
                    Application.DoEvents();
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

        internal static string SerializeCockpitBatch(
            CockpitBatchDownloadResult result)
        {
            return new JavaScriptSerializer().Serialize(new
            {
                success = result.Success,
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
