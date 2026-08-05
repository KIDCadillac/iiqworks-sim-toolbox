from __future__ import annotations

import json
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import threading
import time
import unittest
from urllib.error import HTTPError
from urllib.parse import parse_qs, unquote, urlparse
from urllib.request import Request, urlopen
import xml.etree.ElementTree as ET
import zipfile


REPO_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_EXE = (
    REPO_ROOT
    / "src"
    / "IiqWorksToolbox"
    / "bin"
    / "Release"
    / "IiqWorksToolbox.exe"
)
ASSEMBLY_INFO = (
    REPO_ROOT
    / "src"
    / "IiqWorksToolbox"
    / "Properties"
    / "AssemblyInfo.cs"
).read_text(encoding="utf-8")
CURRENT_FILE_VERSION_MATCH = re.search(
    r'AssemblyFileVersion\("([0-9]+(?:\.[0-9]+){3})"\)',
    ASSEMBLY_INFO,
)
if CURRENT_FILE_VERSION_MATCH is None:
    raise RuntimeError("AssemblyFileVersion was not found.")
CURRENT_FILE_VERSION = CURRENT_FILE_VERSION_MATCH.group(1)


class _CockpitRepositoryHandler(BaseHTTPRequestHandler):
    def log_message(self, format: str, *args: object) -> None:
        return

    def _progress_handles(
        self,
        download_id: str,
    ) -> tuple[threading.Event, threading.Event]:
        with self.server.progress_lock:
            connected = self.server.progress_connected.setdefault(
                download_id,
                threading.Event(),
            )
            completed = self.server.progress_completed.setdefault(
                download_id,
                threading.Event(),
            )
        return connected, completed

    def _send_json(self, payload: object, status: int = 200) -> None:
        body = json.dumps(payload).encode("utf-8")
        try:
            self.send_response(status)
            self.send_header(
                "Content-Type",
                "application/json; charset=utf-8",
            )
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        except (BrokenPipeError, ConnectionResetError):
            pass

    def do_GET(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path == "/api/Login/loggedin":
            self._send_json({"isLoggedIn": self.server.logged_in})
            return
        progress_prefix = "/api/SoftwareRepoItem/DownloadProgress/"
        if parsed.path.startswith(progress_prefix):
            download_id = unquote(parsed.path[len(progress_prefix) :])
            connected, completed = self._progress_handles(download_id)
            self.server.progress_requests.append(download_id)
            connected.set()
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream")
            self.send_header("Cache-Control", "no-cache")
            self.end_headers()
            while not completed.wait(0.05):
                if self.server.progress_shutdown.is_set():
                    return
            if (
                download_id in self.server.cancelled_ids
                or self.server.progress_shutdown.is_set()
            ):
                return
            try:
                self.wfile.write(b"data: 0.5\n\n")
                self.wfile.flush()
                self.wfile.write(b"data: 1.0\n\n")
                self.wfile.flush()
            except (BrokenPipeError, ConnectionResetError):
                pass
            return
        if parsed.path == "/api/SoftwareRepoItem/GetIndex":
            self.server.index_requests += 1
            self._send_json(
                self.server.catalog,
                status=self.server.index_status,
            )
            return
        if parsed.path == "/api/SoftwareRepoItem/ItemDetails":
            query = parse_qs(parsed.query)
            version = query.get("version", [""])[0]
            self.server.detail_requests.append(query)
            self._send_json(self.server.details[version])
            return
        if parsed.path == "/api/SoftwareRepoItem/GetDownloadedItems":
            self._send_json({"result": self.server.downloaded_items})
            return
        self._send_json({"error": parsed.path}, status=404)

    def do_POST(self) -> None:
        parsed = urlparse(self.path)
        length = int(self.headers.get("Content-Length", "0"))
        body = json.loads(self.rfile.read(length) or b"{}")
        if parsed.path == "/api/SoftwareRepoItem/InstallIntoSoftwareRepo":
            self.server.repository_import_requests.append(body)
            if self.server.repository_root is None or not isinstance(body, list):
                self._send_json(False, status=400)
                return
            for item in body:
                source = Path(item["targetFilePath"])
                target = (
                    self.server.repository_root
                    / item["name"]
                    / item["version"]
                    / f"{item['name']}.kop"
                )
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, target)
            self._send_json(True)
            return
        if parsed.path == "/api/SoftwareRepoItem/InstallIntoSim":
            self.server.profile_bind_requests.append(body)
            if self.server.profiles_root is None or not isinstance(body, dict):
                self._send_json(False, status=400)
                return
            profile_path = (
                self.server.profiles_root / f"{body['simProfile']}.profile"
            )
            root = ET.parse(profile_path).getroot()
            option_packages = root.find("./OptionPackages")
            if option_packages is None:
                option_packages = ET.SubElement(root, "OptionPackages")
            for item in body.get("items", []):
                package = ET.SubElement(
                    option_packages,
                    "OptionPackageConfiguration",
                )
                ET.SubElement(package, "Name").text = item["name"]
                version_node = ET.SubElement(package, "Version")
                components = [
                    int(value) for value in item["version"].split(".")
                ]
                components.extend([0] * (4 - len(components)))
                for label, value in zip(
                    ("Major", "Minor", "Build", "Revision"),
                    components,
                ):
                    ET.SubElement(version_node, label).text = str(value)
            ET.ElementTree(root).write(
                profile_path,
                encoding="utf-8",
                xml_declaration=True,
            )
            self._send_json(True)
            return
        if parsed.path == "/api/SoftwareRepoItem/DownloadPackage":
            items = (
                body.get("itemsToDownload", [])
                if isinstance(body, dict)
                else []
            )
            if not items:
                self._send_json(
                    {"error": "itemsToDownload is required"},
                    status=400,
                )
                return
            query = parse_qs(parsed.query)
            download_id = query.get("downloadId", [""])[0]
            connected, completed = self._progress_handles(download_id)
            self.server.download_ids.append(download_id)
            self.server.progress_connected_before_post_response.append(
                connected.wait(1.0)
            )
            self.server.download_requests.append(body)
            item = items[0]
            version = item["version"]
            target = Path(self.server.download_files[version])
            content = self.server.download_contents[version]
            self.server.target_existed_at_response.append(target.exists())
            self._send_json(
                [
                    {
                        "targetFilePath": str(target),
                        "sha256": hashlib.sha256(content).hexdigest(),
                        "id": item["id"],
                        "name": item["name"],
                        "version": version,
                        "itemType": item["itemType"],
                    }
                ]
            )
            if self.server.complete_progress:
                if self.server.defer_downloads:
                    def finish_download() -> None:
                        time.sleep(self.server.download_delay_seconds)
                        target.parent.mkdir(parents=True, exist_ok=True)
                        target.write_bytes(content)
                        completed.set()

                    worker = threading.Thread(
                        target=finish_download,
                        daemon=True,
                    )
                    self.server.download_workers.append(worker)
                    worker.start()
                else:
                    completed.set()
            return
        if parsed.path == "/api/SoftwareRepoItem/Cancel":
            query = parse_qs(parsed.query)
            download_id = query.get("id", [""])[0]
            _, completed = self._progress_handles(download_id)
            self.server.cancel_requests.append(download_id)
            self.server.cancelled_ids.add(download_id)
            completed.set()
            self._send_json(True)
            return
        self._send_json({"error": parsed.path}, status=404)


class _CockpitRepositoryServer:
    def __init__(
        self,
        *,
        logged_in: bool,
        catalog: list[dict[str, object]],
        details: dict[str, dict[str, object]],
        download_files: dict[str, Path],
        index_status: int = 200,
        defer_downloads: bool = False,
        download_delay_seconds: float = 0.0,
        complete_progress: bool = True,
        repository_root: Path | None = None,
        profiles_root: Path | None = None,
    ) -> None:
        self.httpd = ThreadingHTTPServer(
            ("127.0.0.1", 0),
            _CockpitRepositoryHandler,
        )
        self.httpd.logged_in = logged_in
        self.httpd.catalog = catalog
        self.httpd.index_status = index_status
        self.httpd.details = details
        self.httpd.download_files = download_files
        self.httpd.download_contents = {
            version: Path(path).read_bytes()
            for version, path in download_files.items()
        }
        self.httpd.defer_downloads = defer_downloads
        self.httpd.download_delay_seconds = download_delay_seconds
        self.httpd.complete_progress = complete_progress
        self.httpd.repository_root = repository_root
        self.httpd.profiles_root = profiles_root
        self.httpd.downloaded_items = []
        self.httpd.index_requests = 0
        self.httpd.detail_requests = []
        self.httpd.download_requests = []
        self.httpd.download_ids = []
        self.httpd.progress_requests = []
        self.httpd.progress_connected_before_post_response = []
        self.httpd.target_existed_at_response = []
        self.httpd.cancel_requests = []
        self.httpd.cancelled_ids = set()
        self.httpd.repository_import_requests = []
        self.httpd.profile_bind_requests = []
        self.httpd.progress_lock = threading.Lock()
        self.httpd.progress_connected = {}
        self.httpd.progress_completed = {}
        self.httpd.progress_shutdown = threading.Event()
        self.httpd.download_workers = []
        self.httpd.daemon_threads = True
        self.httpd.block_on_close = False
        self.thread = threading.Thread(
            target=self.httpd.serve_forever,
            daemon=True,
        )

    @property
    def cockpit_base(self) -> str:
        host, port = self.httpd.server_address
        return f"http://{host}:{port}/api/SoftwareRepoItem"

    def __enter__(self) -> "_CockpitRepositoryServer":
        if self.httpd.defer_downloads:
            for path in self.httpd.download_files.values():
                Path(path).unlink(missing_ok=True)
        self.thread.start()
        return self

    def __exit__(self, *args: object) -> None:
        self.httpd.progress_shutdown.set()
        with self.httpd.progress_lock:
            progress_events = list(
                self.httpd.progress_completed.values()
            )
        for event in progress_events:
            event.set()
        self.httpd.shutdown()
        self.httpd.server_close()
        self.thread.join(timeout=5)
        for worker in self.httpd.download_workers:
            worker.join(timeout=5)


class _UpdateHandler(BaseHTTPRequestHandler):
    def log_message(self, format: str, *args: object) -> None:
        return

    def do_GET(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path == "/latest.json":
            body = json.dumps(self.server.manifest).encode("utf-8")
            content_type = "application/json; charset=utf-8"
        elif parsed.path == "/package.zip":
            body = self.server.package_bytes
            content_type = "application/zip"
        else:
            self.send_response(404)
            self.end_headers()
            return
        self.send_response(200)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


class _UpdateServer:
    def __init__(
        self,
        package_bytes: bytes,
        package_sha256: str,
        *,
        version: str = "99.0.0.0",
        channel: str = "preview",
        file_name: str | None = None,
    ) -> None:
        self.httpd = ThreadingHTTPServer(
            ("127.0.0.1", 0),
            _UpdateHandler,
        )
        host, port = self.httpd.server_address
        self.httpd.package_bytes = package_bytes
        self.httpd.manifest = {
            "schemaVersion": 1,
            "channel": channel,
            "version": version,
            "publishedAtUtc": "2026-07-30T00:00:00Z",
            "releaseUrl": "https://example.invalid/release",
            "notes": ["Automated updater test"],
            "package": {
                "fileName": file_name
                or f"IiqWorksToolbox-{version}-portable.zip",
                "url": f"http://{host}:{port}/package.zip",
                "sha256": package_sha256,
                "size": len(package_bytes),
            },
        }
        self.thread = threading.Thread(
            target=self.httpd.serve_forever,
            daemon=True,
        )

    @property
    def manifest_url(self) -> str:
        host, port = self.httpd.server_address
        return f"http://{host}:{port}/latest.json"

    def __enter__(self) -> "_UpdateServer":
        self.thread.start()
        return self

    def __exit__(self, *args: object) -> None:
        self.httpd.shutdown()
        self.httpd.server_close()
        self.thread.join(timeout=5)


def _profile_xml(
    profile_name: str,
    packages: list[tuple[str, tuple[int, int, int, int]]],
    *,
    root_name: str | None = None,
    embedded_name: str | None = None,
    include_name: bool = True,
) -> str:
    root = ET.Element(root_name or "OptionProfileConfiguration")
    if include_name:
        ET.SubElement(root, "Name").text = (
            profile_name if embedded_name is None else embedded_name
        )
    option_packages = ET.SubElement(root, "OptionPackages")
    for name, version in packages:
        package = ET.SubElement(
            option_packages, "OptionPackageConfiguration"
        )
        ET.SubElement(package, "Name").text = name
        version_node = ET.SubElement(package, "Version")
        for label, value in zip(
            ("Major", "Minor", "Build", "Revision"), version
        ):
            ET.SubElement(version_node, label).text = str(value)
    return ET.tostring(root, encoding="unicode")


def _write_kop(
    path: Path,
    name: str,
    version: tuple[int, int, int, int],
    display_name: str | None = None,
    supported_krc_version: str | None = None,
    dependencies: list[tuple[str, str, str, bool]] | None = None,
    ignore_dependency_in_sim: bool = False,
) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    major, minor, build, revision = version
    supported_krc_xml = (
        f"<SupportedKRCVersion>{supported_krc_version}</SupportedKRCVersion>"
        if supported_krc_version
        else ""
    )
    dependencies_xml = ""
    if dependencies:
        dependency_nodes = []
        for dependency_type, identifier, version_range, supported in dependencies:
            dependency_nodes.append(
                f"""
    <Dependency>
      <DependencyType>{dependency_type}</DependencyType>
      <Identifier>{identifier}</Identifier>
      <IgnoreDependencyInSimOptionManagement>{str(ignore_dependency_in_sim).lower()}</IgnoreDependencyInSimOptionManagement>
      <Versions>
        <DependencyVersion>
          <IsSupported>{str(supported).lower()}</IsSupported>
          <Version>{version_range}</Version>
        </DependencyVersion>
      </Versions>
    </Dependency>"""
            )
        dependencies_xml = (
            "\n  <Dependencies>"
            + "".join(dependency_nodes)
            + "\n  </Dependencies>"
        )
    with zipfile.ZipFile(
        path, mode="w", compression=zipfile.ZIP_DEFLATED
    ) as archive:
        archive.writestr(
            "MetaData.xml",
            f"""<?xml version="1.0" encoding="utf-8"?>
<OptionData xmlns="KUKARoboter.Contracts">
  <DisplayName>{display_name or name}</DisplayName>
  <Name>{name}</Name>
  {supported_krc_xml}
  <Version>
    <Build>{build}</Build>
    <Major>{major}</Major>
    <Minor>{minor}</Minor>
    <Revision>{revision}</Revision>
  </Version>{dependencies_xml}
</OptionData>
""",
        )


class IiqWorksToolboxIntegrationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.exe = Path(os.environ.get("IIQWORKS_TOOLBOX_EXE", DEFAULT_EXE))
        if not cls.exe.is_file():
            raise unittest.SkipTest(f"toolbox executable missing: {cls.exe}")

    def setUp(self) -> None:
        self.temp_dir = Path(tempfile.mkdtemp(prefix="iiqworks-toolbox-test-"))
        self.sim_root = self.temp_dir / "iiQWorks.Sim 1.3"
        app_config_dir = self.sim_root / "AppConfig" / "1.3.0"
        profiles_dir = self.sim_root / "OptionProfiles"
        app_config_dir.mkdir(parents=True)
        profiles_dir.mkdir(parents=True)
        (app_config_dir / "app.config").write_text(
            """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="Alpha" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
            encoding="utf-8",
        )
        (profiles_dir / "Alpha.profile").write_text(
            _profile_xml(
                "Alpha",
                [("RAP.TeachTabProbe", (1, 0, 0, 54))],
            ),
            encoding="utf-8",
        )
        (profiles_dir / "Beta.profile").write_text(
            _profile_xml(
                "Beta",
                [("PipelineSimulator", (0, 5, 1, 0))],
            ),
            encoding="utf-8",
        )
        self.sample_kop = self.temp_dir / "Sample.Package.kop"
        _write_kop(
            self.sample_kop,
            "Sample.Package",
            (1, 2, 3, 4),
            "Sample Package",
            supported_krc_version="9.2",
            dependencies=[
                ("Application", "KSS", "[9.2.1;9.3.7)", True),
                (
                    "Application",
                    "IiQWorksSim",
                    "[1.2.0;1.3.9]",
                    True,
                ),
            ],
        )

        repository = self.sim_root / ".software-repository"
        _write_kop(
            repository
            / "RAP.TeachTabProbe"
            / "1.0.0.54"
            / "RAP.TeachTabProbe.kop",
            "RAP.TeachTabProbe",
            (1, 0, 0, 54),
            supported_krc_version="9.2",
            dependencies=[
                ("Application", "KSS", "[9.2.0;9.3.5]", True),
                (
                    "Application",
                    "IiQWorksSim",
                    "[1.2.0;1.3.9]",
                    True,
                ),
            ],
        )
        _write_kop(
            repository
            / "RAP.TeachTabProbe"
            / "1.0.0.53"
            / "RAP.TeachTabProbe.kop",
            "RAP.TeachTabProbe",
            (1, 0, 0, 53),
        )
        _write_kop(
            repository
            / "PipelineSimulator"
            / "0.5.1.0"
            / "PipelineSimulator.kop",
            "PipelineSimulator",
            (0, 5, 1, 0),
        )

    def tearDown(self) -> None:
        shutil.rmtree(self.temp_dir)

    def _assert_same_path(
        self,
        actual: str | Path,
        expected: str | Path,
    ) -> None:
        actual_path = Path(actual)
        expected_path = Path(expected)
        if actual_path.exists() and expected_path.exists():
            self.assertTrue(
                actual_path.samefile(expected_path),
                f"{actual_path!s} != {expected_path!s}",
            )
            return
        self.assertEqual(
            os.path.normcase(os.path.realpath(actual_path)),
            os.path.normcase(os.path.realpath(expected_path)),
        )

    def _assert_profile_schema(
        self,
        profile_path: Path,
        expected_name: str,
    ) -> ET.Element:
        root = ET.parse(profile_path).getroot()
        self.assertEqual(root.tag, "OptionProfileConfiguration")
        self.assertEqual(root.findtext("./Name"), expected_name)
        self.assertIsNotNone(root.find("./OptionPackages"))
        return root

    def _assert_profile_packages_unchanged(
        self,
        actual_root: ET.Element,
        source_bytes: bytes,
    ) -> None:
        source_root = ET.fromstring(source_bytes)
        self.assertEqual(
            ET.tostring(actual_root.find("./OptionPackages")),
            ET.tostring(source_root.find("./OptionPackages")),
        )

    @staticmethod
    def _snapshot_files(root: Path) -> dict[str, bytes]:
        return {
            str(item.relative_to(root)): item.read_bytes()
            for item in root.rglob("*")
            if item.is_file()
        }

    @staticmethod
    def _csharp_type_body(source: str, type_name: str) -> str:
        declaration = re.search(
            rf"\bclass\s+{re.escape(type_name)}\s*:\s*Form\b",
            source,
        )
        if declaration is None:
            raise AssertionError(f"Form type not found: {type_name}")
        opening = source.find("{", declaration.end())
        if opening < 0:
            raise AssertionError(f"Form body not found: {type_name}")
        depth = 0
        for index in range(opening, len(source)):
            if source[index] == "{":
                depth += 1
            elif source[index] == "}":
                depth -= 1
                if depth == 0:
                    return source[opening : index + 1]
        raise AssertionError(f"Unclosed Form body: {type_name}")

    def _set_active_profile(self, profile_name: str) -> None:
        app_config = self.sim_root / "AppConfig/1.3.0/app.config"
        document = ET.parse(app_config)
        option_profile = document.find(
            "./OptionPackageHandlingConfigurationSection/OptionProfile"
        )
        self.assertIsNotNone(option_profile)
        option_profile.attrib["ProfileName"] = profile_name
        document.write(
            app_config,
            encoding="utf-8",
            xml_declaration=True,
        )

    def _run(
        self,
        *arguments: str,
        environment: dict[str, str] | None = None,
        timeout: float | None = None,
    ) -> subprocess.CompletedProcess[str]:
        isolated_environment = (
            os.environ.copy()
            if environment is None
            else environment.copy()
        )
        isolated_environment.setdefault(
            "IIQWORKS_TOOLBOX_LOG_ROOT",
            str(self.temp_dir / "audit-logs"),
        )
        return subprocess.run(
            [str(self.exe), *arguments, "--sim-root", str(self.sim_root)],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=isolated_environment,
            timeout=timeout,
        )

    def _run_package_service_method(
        self,
        operation: str,
        *,
        cockpit_base: str,
        dry_run: bool,
        kop_path: Path | None = None,
        package_name: str = "",
        package_version: str = "",
        profile_name: str = "",
        expected_name: str = "",
        expected_version: str = "",
        expected_sha256: str = "",
    ) -> subprocess.CompletedProcess[str]:
        script = self.temp_dir / "invoke-package-service.ps1"
        script.write_text(
            r'''param(
    [Parameter(Mandatory=$true)][string] $AssemblyPath,
    [Parameter(Mandatory=$true)][string] $SimRoot,
    [Parameter(Mandatory=$true)][string] $RepositoryRoot,
    [Parameter(Mandatory=$true)][string] $CockpitBase,
    [Parameter(Mandatory=$true)][string] $Operation,
    [Parameter(Mandatory=$true)][string] $DryRun,
    [string] $KopPath = '',
    [string] $PackageName = '',
    [string] $PackageVersion = '',
    [string] $ProfileName = '',
    [string] $ExpectedName = '',
    [string] $ExpectedVersion = '',
    [string] $ExpectedSha256 = ''
)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$assembly = [Reflection.Assembly]::LoadFrom(
    [IO.Path]::GetFullPath($AssemblyPath))
$staticFlags = [Reflection.BindingFlags]'Static,Public,NonPublic'
$instanceFlags = [Reflection.BindingFlags]'Instance,Public,NonPublic'
$pathsType = $assembly.GetType('IiqWorksToolbox.ToolboxPaths', $true)
$create = @($pathsType.GetMethods($staticFlags) | Where-Object {
    $_.Name -eq 'Create' -and $_.GetParameters().Count -eq 7
})[0]
$paths = $create.Invoke($null, [object[]]@(
    $SimRoot,
    $null,
    $null,
    $null,
    $CockpitBase,
    $RepositoryRoot,
    $null))
$serviceType = $assembly.GetType('IiqWorksToolbox.ToolboxService', $true)
$constructor = @($serviceType.GetConstructors($instanceFlags) | Where-Object {
    $_.GetParameters().Count -eq 1
})[0]
$service = $constructor.Invoke([object[]]@($paths))
$isDryRun = [bool]::Parse($DryRun)
if ($Operation -eq 'ImportKopToRepository') {
    $arguments = [object[]]@(
        $KopPath,
        $ExpectedName,
        $ExpectedVersion,
        $ExpectedSha256,
        $isDryRun)
}
elseif ($Operation -eq 'BindRepositoryPackageToProfile') {
    $arguments = [object[]]@(
        $PackageName,
        $PackageVersion,
        $ProfileName,
        $ExpectedSha256,
        $isDryRun)
}
else {
    throw "Unsupported fixture operation: $Operation"
}
$method = @($serviceType.GetMethods($instanceFlags) | Where-Object {
    $_.Name -eq $Operation -and
    $_.GetParameters().Count -eq $arguments.Count
})[0]
if ($null -eq $method) {
    throw "Service overload not found: $Operation/$($arguments.Count)"
}
$result = $method.Invoke($service, $arguments)
$resultType = $result.GetType()
$success = $resultType.GetProperty(
    'Success', $instanceFlags).GetValue($result, $null)
$message = $resultType.GetProperty(
    'Message', $instanceFlags).GetValue($result, $null)
[pscustomobject]@{
    success = [bool]$success
    message = [string]$message
} | ConvertTo-Json -Compress
''',
            encoding="ascii",
        )
        environment = os.environ.copy()
        for variable, folder in (
            ("IIQWORKS_TOOLBOX_LOCALAPPDATA", "LocalAppData"),
            ("IIQWORKS_TOOLBOX_PROGRAMFILES", "ProgramFiles"),
            ("IIQWORKS_TOOLBOX_COMMONAPPDATA", "ProgramData"),
            ("IIQWORKS_TOOLBOX_PUBLIC", "Public"),
        ):
            root = self.temp_dir / folder
            root.mkdir(exist_ok=True)
            environment[variable] = str(root)
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(
            self.temp_dir / "audit-logs"
        )
        command = [
            "powershell.exe",
            "-NoProfile",
            "-ExecutionPolicy",
            "Bypass",
            "-File",
            str(script),
            "-AssemblyPath",
            str(self.exe),
            "-SimRoot",
            str(self.sim_root),
            "-RepositoryRoot",
            str(self.sim_root / ".software-repository"),
            "-CockpitBase",
            cockpit_base,
            "-Operation",
            operation,
            "-DryRun",
            str(dry_run).lower(),
        ]
        if kop_path is not None:
            command.extend(("-KopPath", str(kop_path)))
        if package_name:
            command.extend(("-PackageName", package_name))
        if package_version:
            command.extend(("-PackageVersion", package_version))
        if profile_name:
            command.extend(("-ProfileName", profile_name))
        if expected_name:
            command.extend(("-ExpectedName", expected_name))
        if expected_version:
            command.extend(("-ExpectedVersion", expected_version))
        if expected_sha256:
            command.extend(("-ExpectedSha256", expected_sha256))
        return subprocess.run(
            command,
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
            timeout=30,
        )

    def _run_license_automation(
        self,
        request: dict[str, object],
        *,
        password: str = "kuka",
        cache_root: Path | None = None,
    ) -> subprocess.CompletedProcess[str]:
        request_path = self.temp_dir / "license-automation-request.json"
        request_path.write_text(
            json.dumps(request, ensure_ascii=False),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(
            self.temp_dir / "audit-logs"
        )
        if cache_root is not None:
            environment["IIQWORKS_TOOLBOX_LICENSE_CACHE_ROOTS"] = str(
                cache_root
            )
        return subprocess.run(
            [
                str(self.exe),
                "--license-automation",
                str(request_path),
                "--sim-root",
                str(self.sim_root),
            ],
            input=password + "\n",
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )

    def _build_update_package(
        self,
        *,
        version: str | None = None,
        channel: str = "preview",
        package_channel: str | None = None,
    ) -> bytes:
        version = version or CURRENT_FILE_VERSION
        executable = self.exe.read_bytes()
        executable_hash = hashlib.sha256(executable).hexdigest()
        archive_path = self.temp_dir / "update-package.zip"
        root = f"IiqWorksToolbox-{version}-portable"
        embedded_channel = channel if package_channel is None else package_channel
        if embedded_channel == "preview":
            root = f"IiqWorksToolbox-V2-Preview-{version}"
            executable_name = "IiqWorksToolbox-V2-Preview.exe"
            installer_name = "Install-V2-Preview.ps1"
        else:
            executable_name = "IiqWorksToolbox.exe"
            installer_name = "Install.ps1"
        product = (
            "iiQWorks.Sim Plugin Toolbox V2 Preview"
            if channel == "preview"
            else "iiQWorks.Sim Plugin Toolbox"
        )
        config_name = executable_name + ".config"
        config = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "App.config"
        ).read_bytes()
        installer = b"param([string] $InstallRootOverride)\n"
        package_files = {
            executable_name: executable,
            config_name: config,
            installer_name: installer,
        }
        with zipfile.ZipFile(
            archive_path,
            mode="w",
            compression=zipfile.ZIP_DEFLATED,
        ) as archive:
            archive.writestr(
                f"{root}/manifest.json",
                json.dumps(
                    {
                        "schemaVersion": 1,
                        "product": product,
                        "version": version,
                        "channel": embedded_channel,
                        "targetFramework": ".NET Framework 4.8",
                        "executableFileName": executable_name,
                        "executableSha256": executable_hash,
                        "configurationFileName": config_name,
                        "configurationSha256": hashlib.sha256(
                            config
                        ).hexdigest(),
                        "files": [
                            {
                                "name": name,
                                "length": len(content),
                                "sha256": hashlib.sha256(content).hexdigest(),
                            }
                            for name, content in sorted(package_files.items())
                        ],
                    }
                ),
            )
            for name, content in package_files.items():
                archive.writestr(f"{root}/{name}", content)
        return archive_path.read_bytes()

    def test_update_check_reports_new_version(self) -> None:
        package = self._build_update_package(version="99.0.0.0")
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(package, package_hash) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"] = str(
                self.temp_dir / "Updates"
            )
            result = self._run(
                "--check-update",
                environment=environment,
            )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        self.assertTrue(payload["updateAvailable"])
        self.assertEqual(payload["latestVersion"], "99.0.0.0")
        self.assertEqual(payload["manifest"]["channel"], "preview")

    def test_v2_preview_update_rejects_stable_manifest(self) -> None:
        package = self._build_update_package(
            version="99.0.0.0",
            channel="stable",
        )
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(
            package,
            package_hash,
            channel="stable",
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"] = str(
                self.temp_dir / "PreviewUpdates"
            )
            result = self._run(
                "--check-update",
                environment=environment,
            )

        self.assertEqual(result.returncode, 11, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertFalse(payload["updateAvailable"])
        self.assertIsNone(payload["manifest"])

    def test_isolated_uninstall_ignores_other_toolbox_installations(
        self,
    ) -> None:
        script = (
            REPO_ROOT
            / "packaging"
            / "IiqWorksToolbox.Portable"
            / "Uninstall.ps1"
        ).read_text(encoding="utf-8")

        self.assertIn("$installRootPrefix", script)
        self.assertIn("$resolvedProcessPath.StartsWith(", script)
        self.assertIn(
            "return [string]::IsNullOrWhiteSpace($InstallRootOverride)",
            script,
        )

    def test_release_candidate_does_not_replace_stable_manifest(
        self,
    ) -> None:
        script = (REPO_ROOT / "scripts" / "release.ps1").read_text(
            encoding="utf-8"
        )
        package_script = (
            REPO_ROOT / "scripts" / "package-v2-preview.ps1"
        ).read_text(encoding="utf-8")

        self.assertNotIn("dist\\candidate-latest.json", script)
        self.assertIn("dist\\candidate-v2-preview.json", script)
        self.assertIn("[ValidateSet('preview')]", script)
        self.assertIn("[Parameter(Mandatory = $true)]", script)
        self.assertIn("[switch] $LatestRelease", script)
        self.assertIn("channel = $Channel", script)
        self.assertIn("package-v2-preview.ps1", script)
        self.assertNotIn("'package.ps1'", script)
        self.assertIn("-PackageZip $packagePath", script)
        self.assertIn("channel = 'preview'", package_script)
        self.assertIn("Install-V2-Preview.ps1", package_script)
        self.assertIn("IiqWorksToolbox-V2-Preview.exe", package_script)
        self.assertIn("Release must be generated from a clean Git", script)
        self.assertIn("Release must be generated from the main branch", script)
        self.assertIn(
            "Local main must exactly match origin/main before release",
            script,
        )
        self.assertNotIn("[switch] $SkipTests", script)
        self.assertNotIn("update\\latest.json", script)

    def test_latest_release_bridge_keeps_preview_update_identity(
        self,
    ) -> None:
        release = (REPO_ROOT / "scripts" / "release.ps1").read_text(
            encoding="utf-8"
        )
        assembly = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Properties"
            / "AssemblyInfo.cs"
        ).read_text(encoding="utf-8")
        package_script = (
            REPO_ROOT / "scripts" / "package-v2-preview.ps1"
        ).read_text(encoding="utf-8")
        documentation = "\n".join(
            (
                (REPO_ROOT / "README.md").read_text(encoding="utf-8"),
                (REPO_ROOT / "CHANGELOG.md").read_text(encoding="utf-8"),
            )
        )

        self.assertRegex(
            release,
            re.compile(
                r'\$tag\s*=\s*if\s*\(\$LatestRelease\)\s*\{\s*'
                r'"v\$version"\s*\}\s*else\s*\{\s*'
                r'"v\$version-preview\.\$PreviewIteration"\s*\}',
                re.DOTALL,
            ),
        )
        self.assertIn("dist\\candidate-v2-preview.json", release)
        self.assertIn("channel = $Channel", release)
        self.assertNotIn("update\\latest.json", release)
        self.assertIn("channel = 'preview'", package_script)
        self.assertIn(
            "product = 'iiQWorks.Sim Plugin Toolbox V2 Preview'",
            package_script,
        )
        self.assertIn("IiqWorksToolbox-V2-Preview.exe", package_script)
        self.assertIn("Install-V2-Preview.ps1", package_script)
        self.assertIn('AssemblyVersion("1.14.0.0")', assembly)
        self.assertIn('AssemblyFileVersion("1.14.0.0")', assembly)
        self.assertIn("-LatestRelease", documentation)
        self.assertRegex(
            documentation,
            re.compile(
                r"GitHub.{0,80}Latest.{0,500}preview.{0,160}兼容",
                re.IGNORECASE | re.DOTALL,
            ),
        )

    def test_v2_preview_package_identity_matches_updater(self) -> None:
        updater = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "UpdateService.cs"
        ).read_text(encoding="utf-8")
        package_script = (
            REPO_ROOT / "scripts" / "package-v2-preview.ps1"
        ).read_text(encoding="utf-8")

        expected_product = re.search(
            r'ExpectedProduct\s*=\s*"([^"]+)";',
            updater,
        )
        packaged_product = re.search(
            r"product\s*=\s*'([^']+)'",
            package_script,
        )
        self.assertIsNotNone(expected_product)
        self.assertIsNotNone(packaged_product)
        self.assertEqual(
            packaged_product.group(1),
            expected_product.group(1),
        )
        self.assertIn("channel = 'preview'", package_script)

    def test_v2_preview_config_is_handled_by_every_delivery_stage(
        self,
    ) -> None:
        config_name = "IiqWorksToolbox-V2-Preview.exe.config"
        package_script = (
            REPO_ROOT / "scripts" / "package-v2-preview.ps1"
        ).read_text(encoding="utf-8")
        install_script = (
            REPO_ROOT
            / "packaging"
            / "IiqWorksToolbox.V2Preview"
            / "Install-V2-Preview.ps1"
        ).read_text(encoding="utf-8")
        uninstall_script = (
            REPO_ROOT
            / "packaging"
            / "IiqWorksToolbox.V2Preview"
            / "Uninstall-V2-Preview.ps1"
        ).read_text(encoding="utf-8")
        updater = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "UpdateService.cs"
        ).read_text(encoding="utf-8")

        self.assertIn("$sourceExe + '.config'", package_script)
        self.assertIn(config_name, package_script)
        self.assertIn("Copy-Item", package_script)
        self.assertIn(config_name, install_script)
        self.assertIn("Get-FileHash", install_script)
        self.assertIn("Copy-Item", install_script)
        self.assertIn(config_name, uninstall_script)
        self.assertIn("Remove-Item", uninstall_script)
        self.assertIn(config_name, updater)
        for parameter in (
            "SourceConfig",
            "TargetConfig",
            "ExpectedConfigSha256",
        ):
            self.assertIn(parameter, updater)
        self.assertRegex(
            updater,
            re.compile(
                r"\$TargetConfig\s*\+\s*'\.rollback\.'"
                r".{0,1000}\$TargetConfig\s*\+\s*'\.new\.'",
                re.DOTALL,
            ),
        )

    def test_v2_default_update_channel_is_separate_from_v1_stable(
        self,
    ) -> None:
        source = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "UpdateService.cs"
        ).read_text(encoding="utf-8")
        stable_manifest = json.loads(
            (REPO_ROOT / "update" / "latest.json").read_text(
                encoding="utf-8-sig"
            )
        )

        self.assertIn(
            "main/update/v2-preview.json",
            source,
        )
        self.assertIn(
            '"IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"',
            source,
        )
        self.assertIn(
            '"IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"',
            source,
        )
        self.assertNotIn(
            '"IIQWORKS_TOOLBOX_UPDATE_MANIFEST_URL"',
            source,
        )
        self.assertNotIn(
            '"IIQWORKS_TOOLBOX_UPDATE_ROOT"',
            source,
        )
        self.assertEqual(stable_manifest["channel"], "stable")
        self.assertEqual(stable_manifest["version"], "1.10.0.0")

    def test_v2_preview_update_targets_are_fully_isolated_offline(
        self,
    ) -> None:
        program = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "Program.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            'options.ContainsKey("self-test-update-channel-isolation")',
            program,
        )

        result = self._run(
            "--self-test-update-channel-isolation",
            timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        expected_true = {
            "manifestUrlsDistinct",
            "cacheRootsDistinct",
            "installRootsDistinct",
            "targetExecutablesDistinct",
            "previewUsesDedicatedInstaller",
            "stableInstallerNotInvoked",
            "success",
        }
        self.assertTrue(expected_true.issubset(payload), payload)
        self.assertTrue(
            all(payload[field] is True for field in expected_true),
            payload,
        )
        self.assertTrue(
            payload["stableManifestUrl"].endswith("/update/latest.json")
        )
        self.assertTrue(
            payload["previewManifestUrl"].endswith(
                "/update/v2-preview.json"
            )
        )
        self.assertEqual(
            Path(payload["stableCacheRoot"]).name,
            "Updates",
        )
        self.assertEqual(
            Path(payload["previewCacheRoot"]).name,
            "Updates",
        )
        self.assertNotEqual(
            Path(payload["stableCacheRoot"]).parent.name.lower(),
            Path(payload["previewCacheRoot"]).parent.name.lower(),
        )
        self.assertEqual(
            Path(payload["stableInstallRoot"]).name,
            "IiqWorksToolbox",
        )
        self.assertEqual(
            Path(payload["previewInstallRoot"]).name,
            "IiqWorksToolbox-V2-Preview",
        )
        self.assertNotEqual(
            payload["stableTargetExecutable"].lower(),
            payload["previewTargetExecutable"].lower(),
        )
        self.assertEqual(
            Path(payload["previewTargetExecutable"]).name,
            "IiqWorksToolbox-V2-Preview.exe",
        )
        self.assertEqual(payload["v1WriteCount"], 0)
        self.assertEqual(payload["realProcessStartCount"], 0)

    def test_preview_iteration_same_file_version_risk_is_documented(
        self,
    ) -> None:
        release = (REPO_ROOT / "scripts" / "release.ps1").read_text(
            encoding="utf-8"
        )
        updater = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "UpdateService.cs"
        ).read_text(encoding="utf-8")
        documentation = "\n".join(
            (
                (REPO_ROOT / "README.md").read_text(encoding="utf-8"),
                (REPO_ROOT / "DECISIONS.md").read_text(encoding="utf-8"),
            )
        )

        self.assertIn('"v$version-preview.$PreviewIteration"', release)
        self.assertIn("version = $version", release)
        self.assertIn("var available = latest > current;", updater)
        self.assertRegex(
            documentation,
            re.compile(
                r"preview.{0,160}(?:相同|same).{0,100}"
                r"(?:文件版本|file version).{0,220}"
                r"(?:无法|不会|不能|cannot|not).{0,100}"
                r"(?:更新|update)",
                re.IGNORECASE | re.DOTALL,
            ),
        )

    def test_update_download_validates_and_extracts_portable_package(
        self,
    ) -> None:
        package = self._build_update_package()
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(
            package,
            package_hash,
            version=CURRENT_FILE_VERSION,
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"] = str(
                self.temp_dir / "Updates"
            )
            result = self._run(
                "--validate-update-package",
                environment=environment,
            )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        self.assertEqual(payload["version"], CURRENT_FILE_VERSION)
        self.assertTrue(Path(payload["packagePath"]).is_file())
        self.assertTrue(Path(payload["executablePath"]).is_file())
        self.assertTrue(Path(payload["installerPath"]).is_file())
        self.assertEqual(
            payload["executableSha256"].lower(),
            hashlib.sha256(Path(payload["executablePath"]).read_bytes())
            .hexdigest(),
        )
        self.assertEqual(
            Path(payload["installerPath"]).name,
            "Install-V2-Preview.ps1",
        )

    def test_preview_install_uses_download_time_executable_hash_anchor(
        self,
    ) -> None:
        source = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "UpdateService.cs"
        ).read_text(encoding="utf-8")

        self.assertIn(
            "ExecutableSha256 = NormalizeHash(executableHash)",
            source,
        )
        self.assertIn("download.ExecutableSha256", source)
        self.assertIn(
            "已验证的 V2 Preview 缓存程序发生变化",
            source,
        )
        self.assertNotIn(
            "var expectedExecutableHash = ComputeSha256",
            source,
        )

    def test_real_v2_preview_zip_is_consumed_by_updater(self) -> None:
        package_result = subprocess.run(
            [
                "powershell.exe",
                "-NoProfile",
                "-ExecutionPolicy",
                "Bypass",
                "-File",
                str(REPO_ROOT / "scripts" / "package-v2-preview.ps1"),
                "-SkipBuild",
            ],
            cwd=REPO_ROOT,
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=30,
        )
        self.assertEqual(
            package_result.returncode,
            0,
            package_result.stderr,
        )
        package_paths = sorted(
            (REPO_ROOT / "dist").glob(
                "IiqWorksToolbox-V2-Preview-*.zip"
            ),
            key=lambda path: path.stat().st_mtime_ns,
            reverse=True,
        )
        self.assertTrue(package_paths)
        package_path = package_paths[0]
        package_bytes = package_path.read_bytes()
        with zipfile.ZipFile(package_path) as archive:
            manifest_names = [
                name
                for name in archive.namelist()
                if name.endswith("/manifest.json")
            ]
            self.assertEqual(len(manifest_names), 1)
            package_manifest = json.loads(
                archive.read(manifest_names[0]).decode("utf-8-sig")
            )
            package_root = str(Path(manifest_names[0]).parent).replace(
                "\\", "/"
            )
            config_name = "IiqWorksToolbox-V2-Preview.exe.config"
            config_member = f"{package_root}/{config_name}"
            self.assertIn(config_member, archive.namelist())
            config_bytes = archive.read(config_member)
            self.assertEqual(
                package_manifest["configurationFileName"],
                config_name,
            )
            self.assertEqual(
                package_manifest["configurationSha256"].lower(),
                hashlib.sha256(config_bytes).hexdigest(),
            )
            config_entries = [
                entry
                for entry in package_manifest["files"]
                if entry["name"] == config_name
            ]
            self.assertEqual(len(config_entries), 1)
            self.assertEqual(config_entries[0]["length"], len(config_bytes))
            self.assertEqual(
                config_entries[0]["sha256"].lower(),
                hashlib.sha256(config_bytes).hexdigest(),
            )

        package_hash = hashlib.sha256(package_bytes).hexdigest()
        with _UpdateServer(
            package_bytes,
            package_hash,
            version=package_manifest["version"],
            file_name=package_path.name,
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = server.manifest_url
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"
            ] = str(self.temp_dir / "RealPreviewZipUpdates")
            result = self._run(
                "--validate-update-package",
                environment=environment,
                timeout=30,
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"], payload)
        self.assertEqual(
            Path(payload["packagePath"]).read_bytes(),
            package_bytes,
        )
        self.assertEqual(
            Path(payload["executablePath"]).name,
            "IiqWorksToolbox-V2-Preview.exe",
        )
        self.assertEqual(
            Path(payload["installerPath"]).name,
            "Install-V2-Preview.ps1",
        )

    def test_preview_download_rejects_stable_internal_package_channel(
        self,
    ) -> None:
        package = self._build_update_package(
            channel="preview",
            package_channel="stable",
        )
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(
            package,
            package_hash,
            version=CURRENT_FILE_VERSION,
            channel="preview",
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"] = str(
                self.temp_dir / "PreviewUpdates"
            )
            result = self._run(
                "--validate-update-package",
                environment=environment,
            )

        self.assertEqual(result.returncode, 12, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])

    def test_update_download_rejects_bad_outer_hash(self) -> None:
        package = self._build_update_package()
        with _UpdateServer(
            package,
            "0" * 64,
            version=CURRENT_FILE_VERSION,
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"] = str(
                self.temp_dir / "Updates"
            )
            result = self._run(
                "--validate-update-package",
                environment=environment,
            )
        self.assertEqual(result.returncode, 12, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("SHA-256", payload["message"])

    def test_update_download_rejects_executable_file_version_mismatch(
        self,
    ) -> None:
        package = self._build_update_package(version="99.0.0.0")
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(
            package,
            package_hash,
            version="99.0.0.0",
        ) as server:
            environment = os.environ.copy()
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_MANIFEST_URL"
            ] = server.manifest_url
            environment[
                "IIQWORKS_TOOLBOX_V2_PREVIEW_UPDATE_ROOT"
            ] = str(self.temp_dir / "WrongExecutableVersionUpdates")
            result = self._run(
                "--validate-update-package",
                environment=environment,
            )

        self.assertEqual(result.returncode, 12, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("文件版本", payload["message"])

    def _cockpit_fixture(
        self,
    ) -> tuple[
        list[dict[str, object]],
        dict[str, dict[str, object]],
        dict[str, Path],
    ]:
        package_id = "iiqka.ai.vision"
        versions = ["2.1.0", "2.0.0"]
        catalog = [
            {
                "Identifier": package_id,
                "DisplayName": "iiQKA.AI Vision",
                "Version": versions[0],
                "Versions": versions,
                "Type": "kop",
                "FileName": "iiQKA.AI.Vision_2.1.0.kop",
                "Tags": ["vision", "picking"],
                "Author": "KUKA",
            }
        ]
        details: dict[str, dict[str, object]] = {}
        download_files: dict[str, Path] = {}
        for version, krc_range, embedded_revision in (
            ("2.1.0", "[9.3.0;9.4.0)", 26),
            ("2.0.0", "[9.2.0;9.3.0)", 19),
        ):
            target = (
                self.temp_dir
                / "CockpitDownloads"
                / package_id
                / version
                / f"iiQKA.AI.Vision_{version}.kop"
            )
            version_tuple = tuple(int(value) for value in version.split("."))
            _write_kop(
                target,
                "iiQKA.AI Vision",
                (*version_tuple, embedded_revision),
                "iiQKA.AI Vision",
                dependencies=[
                    ("Application", "KRC", krc_range, True),
                    (
                        "Application",
                        "IIQWORKSSIM",
                        "[1.3.0;1.4.0)",
                        True,
                    ),
                ],
            )
            download_files[version] = target
            details[version] = {
                "Id": package_id,
                "AvailableVersions": versions,
                "ProductDescription": (
                    "Visual servo picking and point-cloud tools."
                ),
                "FileName": target.name,
                "Dependencies": [
                    {
                        "Identifier": "KRC",
                        "Type": "application",
                        "Versions": [
                            {
                                "Version": krc_range,
                                "IsSupported": True,
                            }
                        ],
                    },
                    {
                        "Identifier": "IIQWORKSSIM",
                        "Type": "application",
                        "Versions": [
                            {
                                "Version": "[1.3.0;1.4.0)",
                                "IsSupported": True,
                            }
                        ],
                    },
                ],
                "OriginalResult": {
                    "Identifier": package_id,
                    "Type": "kop",
                    "Versions": versions,
                    "Latest": {
                        "Identifier": package_id,
                        "DisplayName": "iiQKA.AI Vision",
                        "Version": version,
                        "Type": "kop",
                        "FileName": target.name,
                        "Tags": ["vision", "picking"],
                        "Publisher": "KUKA",
                        "MaterialNumber": "0000-TEST",
                        "XpertUri": (
                            "https://example.invalid/iiqka-ai-vision"
                        ),
                        "VersionDescription": (
                            "Test fixture release notes."
                        ),
                        "UploadDate": "2026-07-18T09:26:41Z",
                        "ChecksumSha256Hex": hashlib.sha256(
                            target.read_bytes()
                        ).hexdigest(),
                        "Requirements": [
                            {
                                "Identifier": "KRC",
                                "Type": "application",
                                "VersionRange": krc_range,
                            },
                            {
                                "Identifier": "iiQKA.UI Creator",
                                "Type": "kop",
                                "VersionRange": "[1.2.0;1.3.0)",
                            },
                        ],
                    },
                },
            }
        return catalog, details, download_files

    def test_cockpit_catalog_requires_login_without_reading_repository(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        empty_cache = self.temp_dir / "SoftwareRepositoryIndex_empty.json"
        empty_cache.write_text("[]", encoding="utf-8")
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE"] = str(
            empty_cache
        )
        with _CockpitRepositoryServer(
            logged_in=False,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            result = self._run(
                "--cockpit-catalog",
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["serviceAvailable"])
            self.assertFalse(payload["loggedIn"])
            self.assertEqual(payload["items"], [])
            self.assertIn("浏览器授权", payload["message"])
            self.assertEqual(server.httpd.index_requests, 0)

    def test_cockpit_catalog_uses_official_cache_before_login(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        cached_index = self.temp_dir / "SoftwareRepositoryIndex_offline.json"
        cached_index.write_text(
            json.dumps(catalog),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE"] = str(
            cached_index
        )
        with _CockpitRepositoryServer(
            logged_in=False,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            result = self._run(
                "--cockpit-catalog",
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["serviceAvailable"])
            self.assertFalse(payload["loggedIn"])
            self.assertTrue(payload["catalogAvailable"])
            self.assertTrue(payload["usedCachedIndex"])
            self.assertEqual(
                payload["catalogSource"],
                "official-index-cache",
            )
            self.assertEqual(len(payload["items"]), 1)
            self.assertIn("目录可以浏览", payload["message"])
            self.assertIn("浏览器授权", payload["message"])
            self.assertEqual(server.httpd.index_requests, 0)

    def test_cockpit_catalog_reports_background_service_unavailable(
        self,
    ) -> None:
        empty_cache = self.temp_dir / "SoftwareRepositoryIndex_none.json"
        empty_cache.write_text("[]", encoding="utf-8")
        environment = os.environ.copy()
        cockpit_service = (
            self.temp_dir
            / "iiQWorks.Cockpit 1.4"
            / "Service"
            / "Kuka.Cockpit.Service.exe"
        )
        cockpit_service.parent.mkdir(parents=True)
        cockpit_service.write_bytes(b"test-service")
        environment["IIQWORKS_TOOLBOX_COCKPIT_SERVICE"] = str(
            cockpit_service
        )
        environment["IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE"] = str(
            empty_cache
        )
        environment["IIQWORKS_TOOLBOX_DISABLE_COCKPIT_AUTOSTART"] = "1"
        result = self._run(
            "--cockpit-catalog",
            "--cockpit-base",
            "http://127.0.0.1:1/api/SoftwareRepoItem",
            environment=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["serviceAvailable"])
        self.assertFalse(payload["loggedIn"])
        self.assertEqual(payload["items"], [])
        self.assertIn("后台服务", payload["message"])

    def test_cockpit_catalog_reads_exact_versions_and_local_downloads(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            server.httpd.downloaded_items = [
                {
                    "id": "iiqka.ai.vision",
                    "version": "2.0.0",
                    "targetFilePath": str(download_files["2.0.0"]),
                    "sha256": hashlib.sha256(
                        download_files["2.0.0"].read_bytes()
                    ).hexdigest(),
                }
            ]
            result = self._run(
                "--cockpit-catalog",
                "--cockpit-base",
                server.cockpit_base,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["loggedIn"])
            self.assertEqual(len(payload["items"]), 1)
            item = payload["items"][0]
            self.assertEqual(item["identifier"], "iiqka.ai.vision")
            self.assertEqual(item["displayName"], "iiQKA.AI Vision")
            self.assertEqual(item["versions"], ["2.1.0", "2.0.0"])
            self.assertEqual(item["type"], "kop")
            self.assertEqual(
                payload["downloadedItems"][0]["version"],
                "2.0.0",
            )
            self.assertTrue(payload["catalogAvailable"])
            self.assertFalse(payload["usedCachedIndex"])
            self.assertEqual(payload["catalogSource"], "live")

    def test_cockpit_package_details_keep_full_metadata_offline(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        details_cache = self.temp_dir / "CockpitDetailsCache"
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_DETAILS_CACHE_ROOT"] = str(
            details_cache
        )
        arguments = (
            "--cockpit-package-details",
            "iiqka.ai.vision",
            "--display-name",
            "iiQKA.AI Vision",
            "--version",
            "2.1.0",
            "--type",
            "kop",
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            result = self._run(
                *arguments,
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertEqual(len(server.httpd.detail_requests), 1)

        self.assertEqual(payload["identifier"], "iiqka.ai.vision")
        self.assertEqual(payload["displayName"], "iiQKA.AI Vision")
        self.assertEqual(payload["version"], "2.1.0")
        self.assertEqual(payload["type"], "kop")
        self.assertEqual(
            payload["description"],
            "Visual servo picking and point-cloud tools.",
        )
        self.assertEqual(payload["author"], "KUKA")
        self.assertEqual(payload["articleNumber"], "0000-TEST")
        self.assertEqual(
            payload["documentationUrl"],
            "https://example.invalid/iiqka-ai-vision",
        )
        self.assertEqual(
            payload["releaseNotes"],
            "Test fixture release notes.",
        )
        self.assertEqual(
            payload["uploadedAt"],
            "2026-07-18T09:26:41Z",
        )
        dependencies = payload["dependencies"]
        self.assertEqual(
            len(
                [
                    item
                    for item in dependencies
                    if item["identifier"] == "KRC"
                ]
            ),
            1,
        )
        self.assertIn(
            ("KRC", "[9.3.0;9.4.0)"),
            {
                (item["identifier"], item["versionRange"])
                for item in dependencies
            },
        )
        self.assertIn(
            ("IIQWORKSSIM", "[1.3.0;1.4.0)"),
            {
                (item["identifier"], item["versionRange"])
                for item in dependencies
            },
        )
        self.assertIn(
            ("iiQKA.UI Creator", "[1.2.0;1.3.0)"),
            {
                (item["identifier"], item["versionRange"])
                for item in dependencies
            },
        )
        self.assertEqual(len(list(details_cache.glob("*.json"))), 1)

        offline_environment = environment.copy()
        offline_environment[
            "IIQWORKS_TOOLBOX_DISABLE_COCKPIT_AUTOSTART"
        ] = "1"
        offline = self._run(
            *arguments,
            "--cockpit-base",
            "http://127.0.0.1:1/api/SoftwareRepoItem",
            environment=offline_environment,
        )
        self.assertEqual(offline.returncode, 0, offline.stderr)
        cached_payload = json.loads(offline.stdout)
        self.assertEqual(cached_payload, payload)

    def test_online_preview_accepts_real_type_filter_selection(self) -> None:
        screenshot = self.temp_dir / "online-kip-filter.png"
        result = self._run(
            "--screenshot",
            str(screenshot),
            "--online-page",
            "--preview-online",
            "--online-type",
            "KIP",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(screenshot.is_file())
        self.assertGreater(screenshot.stat().st_size, 1000)

    def test_online_refresh_restores_batch_download_button_state(self) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        environment = os.environ.copy()
        cockpit_service = (
            self.temp_dir
            / "iiQWorks.Cockpit 1.4"
            / "Service"
            / "Kuka.Cockpit.Service.exe"
        )
        cockpit_service.parent.mkdir(parents=True)
        cockpit_service.write_bytes(b"test-service")
        environment["IIQWORKS_TOOLBOX_COCKPIT_SERVICE"] = str(
            cockpit_service
        )
        environment["IIQWORKS_TOOLBOX_DISABLE_COCKPIT_AUTOSTART"] = "1"
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            result = self._run(
                "--self-test-online-refresh",
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
            )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["refreshCompleted"])
        self.assertTrue(payload["downloadButtonEnabled"])
        self.assertIsNone(payload["errorType"])

    def test_v2_shell_probe_keeps_routes_context_and_v1_host_stable(
        self,
    ) -> None:
        result = self._run(
            "--self-test-v2-shell",
            timeout=10,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload["routeIds"],
            [
                "configuration-switch",
                "configuration",
                "diagnostics",
                "licensing",
                "settings",
            ],
        )
        expected_true_fields = {
            "routesUnique",
            "routeLookupCaseInsensitive",
            "shellConfigured",
            "windowChromeConfigured",
            "windowChromeHitTestsStable",
            "windowManualResizeBoundsStable",
            "headerLayoutStable",
            "navigationContextLayoutStable",
            "deviceManagerLayoutStable",
            "deviceReportActionsVisible",
            "pathSettingsLayoutStable",
            "configurationSwitchStartupPage",
            "repositoryNavigationRemoved",
            "batchManagerUnderConfiguration",
            "configurationSwitchClickAccepted",
            "configurationSwitchPageHosted",
            "configurationSwitchPackagesReadOnly",
            "configurationSwitchSelectionHandoff",
            "diagnosticsClickAccepted",
            "unknownRouteRejected",
            "navigationSelectionMatches",
            "existingPageHosted",
            "v1StatusPreserved",
            "snapshotStable",
            "blockerCopyStable",
            "blockersReadOnly",
        }
        self.assertTrue(
            expected_true_fields.issubset(payload),
            sorted(set(expected_true_fields) - set(payload)),
        )
        self.assertTrue(
            all(payload[field] is True for field in expected_true_fields),
            payload,
        )

    def test_v2_workbench_probe_rejects_context_stale_tokens_and_keeps_identities_distinct(
        self,
    ) -> None:
        result = self._run(
            "--self-test-v2-workbench",
            timeout=15,
        )
        self.assertEqual(
            result.returncode,
            0,
            result.stderr + "\nprobe: " + result.stdout,
        )
        payload = json.loads(result.stdout)
        expected_true_fields = {
            "horizontalLayout",
            "threePaneLayout",
            "configurationLeft",
            "catalogRight",
            "leftPaneRatioWithinTolerance",
            "dropTargetsConfigured",
            "trashBetweenPanes",
            "sourceButtonsEqual",
            "sourceButtonsLabeled",
            "sourceButtonsCompact",
            "sourceButtonGeometryStable",
            "sourceButtonWidthScanStable",
            "iconGuidance",
            "onlineQueueButtonAdjacent",
            "systemIconLibrary",
            "onlineAllTypesAvailable",
            "typeFiltersBilingual",
            "resourceDetailsAndVersionsVisible",
            "onlineDirectInstallReady",
            "onlineDirectInstallPreview",
            "onlineMultiSelectDownload",
            "onlineMultiSelectQueue",
            "onlineNonKopFilesRemainNonKop",
            "onlineNonKopPreviewDownload",
            "onlineKopPreviewDownload",
            "localAllTypesAvailable",
            "localOnlyKopInstallable",
            "localVersionSelection",
            "localFolderGuidance",
            "localNonKopRejected",
            "offlineLocalCatalogAllTypes",
            "offlineLocalCatalogVersioned",
            "offlineLocalCatalogKopOnlyInstallable",
            "offlineLocalCatalogDescriptions",
            "dragThresholdConfigured",
            "trashAcceptsBoundPackage",
            "trashRejectsCatalogResource",
            "trashRejectsStalePackage",
            "previewMode",
            "sourceSwitchToOnline",
            "sourceReturnsLocal",
            "resourceTokenCreated",
            "currentTokenResolves",
            "dragTokenMinimal",
            "replaceRelatedResourceStable",
            "identityWhitespaceDistinct",
            "simVersionLockedDuringOperation",
            "minimumWindowLayoutStable",
            "repositoryNavigationRemoved",
            "configurationSwitchRouteStable",
            "legacyConfigurationRouteStable",
            "success",
        }
        self.assertTrue(
            expected_true_fields.issubset(payload),
            sorted(set(expected_true_fields) - set(payload)),
        )
        self.assertTrue(
            all(payload[field] is True for field in expected_true_fields),
            payload,
        )
        self.assertEqual(payload["defaultSource"], "local")
        self.assertEqual(payload["localResourceCount"], 12)
        self.assertEqual(payload["localReadyCode"], "local-ready")
        self.assertEqual(payload["onlineReadyCode"], "online-ready")
        self.assertEqual(payload["onlineOnlyCode"], "online-only")
        self.assertEqual(payload["alreadyBoundCode"], "already-bound")
        self.assertEqual(payload["staleCode"], "stale")
        self.assertEqual(payload["replaceRequiredCode"], "replace-required")
        self.assertEqual(
            payload["removeConfirmationCode"],
            "remove-confirmation",
        )
        self.assertEqual(payload["inactiveProfileDisabledCode"], "disabled")
        self.assertEqual(payload["contextSwitchStaleCode"], "stale")
        self.assertEqual(payload["networkCallCount"], 0)
        self.assertEqual(payload["mutationCallCount"], 0)
        self.assertGreater(payload["sourceButtonWidth"], 0)
        self.assertGreater(payload["sourceButtonHeight"], 0)
        self.assertGreaterEqual(
            payload["sourceButtonWidth"],
            payload["sourceButtonHeight"] * 2,
        )
        self.assertGreater(payload["sourceButtonGap"], 0)

    def test_v2_ui_is_per_monitor_dpi_themed_and_renders_offscreen(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        app_config = ET.parse(source_root / "App.config").getroot()
        dpi_entries = app_config.findall(
            "./System.Windows.Forms.ApplicationConfigurationSection/add"
        )
        self.assertEqual(
            [
                entry.attrib.get("value")
                for entry in dpi_entries
                if entry.attrib.get("key") == "DpiAwareness"
            ],
            ["PerMonitorV2"],
        )
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )
        self.assertIn('<None Include="App.config"', project)
        main_form = (source_root / "MainForm.cs").read_text(
            encoding="utf-8"
        )
        self.assertIn("ClientSize = new Size(1500, 960);", main_form)
        icon_loader = main_form.split(
            "private static Icon LoadApplicationIcon()",
            1,
        )[1].split(
            "private static Icon CreateToolboxIcon()",
            1,
        )[0]
        self.assertIn("return CreateToolboxIcon();", icon_loader)
        self.assertNotIn("ExtractAssociatedIcon", icon_loader)
        icon_generator = (
            REPO_ROOT / "scripts" / "generate-icon.ps1"
        ).read_text(encoding="utf-8")
        self.assertIn("$graphics.FillPolygon($gearBrush", icon_generator)
        self.assertIn("$smallFrame = $Size -le 24", icon_generator)

        form_types: set[str] = set()
        native_message_boxes: list[str] = []
        for source_path in sorted(source_root.glob("*.cs")):
            source = source_path.read_text(encoding="utf-8")
            for line_number, line in enumerate(source.splitlines(), 1):
                if "MessageBox.Show(" in line:
                    native_message_boxes.append(
                        f"{source_path.name}:{line_number}"
                    )
            for match in re.finditer(
                r"\binternal\s+sealed\s+class\s+(\w+)\s*:\s*Form\b",
                source,
            ):
                type_name = match.group(1)
                form_types.add(type_name)
                body = self._csharp_type_body(source, type_name)
                self.assertIn(
                    "AutoScaleMode = AutoScaleMode.Dpi;",
                    body,
                    type_name,
                )

        self.assertEqual(
            form_types,
            {
                "AboutDialog",
                "LicensePasswordDialog",
                "LicenseRiskWarningDialog",
                "LicenseWorkspaceNoticeDialog",
                "MainForm",
                "ProfileManagementDialog",
                "ToolboxMessageDialog",
                "VisualComponentsProcessSelectionDialog",
            },
        )
        self.assertEqual(native_message_boxes, [])

        for arguments, file_name in (
            (
                ("--workbench-preview", "--workbench-source", "local"),
                "workbench-local-dpi.png",
            ),
            (("--message-dialog-preview",), "message-dialog-dpi.png"),
        ):
            with self.subTest(file_name=file_name):
                screenshot = self.temp_dir / file_name
                result = self._run(
                    *arguments,
                    "--screenshot",
                    str(screenshot),
                    timeout=15,
                )
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertTrue(screenshot.is_file())
                self.assertGreater(screenshot.stat().st_size, 1000)
                if file_name == "workbench-local-dpi.png":
                    png = screenshot.read_bytes()
                    self.assertEqual(png[:8], b"\x89PNG\r\n\x1a\n")
                    self.assertEqual(
                        (
                            int.from_bytes(png[16:20], "big"),
                            int.from_bytes(png[20:24], "big"),
                        ),
                        (1500, 960),
                    )

    def test_dpi_compatibility_is_enabled_before_winforms_startup(
        self,
    ) -> None:
        program = (
            REPO_ROOT / "src" / "IiqWorksToolbox" / "Program.cs"
        ).read_text(encoding="utf-8")
        self.assertIn("new IntPtr(-4)", program)
        self.assertIn("SetProcessDpiAwarenessContext", program)
        main_start = program.index("private static int Main(string[] args)")
        main_core_start = program.index("private static int MainCore(")
        main_body = program[main_start:main_core_start]
        self.assertLess(
            main_body.index("TryEnablePerMonitorV2Dpi();"),
            main_body.index("ConfigureConsoleEncoding();"),
        )
        compatibility_start = program.index(
            "private static void TryEnablePerMonitorV2Dpi()"
        )
        compatibility_end = program.index(
            "private static void ConfigureConsoleEncoding()",
            compatibility_start,
        )
        compatibility_body = program[
            compatibility_start:compatibility_end
        ]
        self.assertIn("dpiCompatibilityAttempted = true;", compatibility_body)
        self.assertIn("catch (Exception)", compatibility_body)
        self.assertIn("dpiCompatibilityEnabled = false;", compatibility_body)

        result = self._run(
            "--self-test-dpi-compatibility",
            timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["attempted"], payload)
        self.assertTrue(payload["safeFallback"], payload)
        self.assertEqual(payload["context"], "PerMonitorV2")
        self.assertIsInstance(payload["enabled"], bool)

    def test_gui_launch_is_single_instance_and_redirects_to_primary(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        coordinator = (source_root / "SingleInstanceCoordinator.cs").read_text(
            encoding="utf-8"
        )
        program = (source_root / "Program.cs").read_text(encoding="utf-8")
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )
        self.assertIn('Compile Include="SingleInstanceCoordinator.cs"', project)
        self.assertIn("SingleInstanceCoordinator.Acquire()", program)
        self.assertIn("singleInstance.RedirectToPrimary()", program)
        self.assertIn("singleInstance.Attach(form)", program)
        self.assertIn('!options.ContainsKey("screenshot")', program)
        self.assertIn('"redirect-secondary-launch"', program)
        self.assertIn('@"Local\\KIDCadillac.IiqWorksToolbox.V2.Mutex.', coordinator)
        self.assertIn('@"Local\\KIDCadillac.IiqWorksToolbox.V2.Activate.', coordinator)
        self.assertIn("EventResetMode.AutoReset", coordinator)
        self.assertIn("AllowSetForegroundWindow", coordinator)
        self.assertIn("ShowWindowRestore", coordinator)
        self.assertIn("SetForegroundWindow", coordinator)
        self.assertIn("form.BeginInvoke", coordinator)

        result = self._run("--self-test-single-instance", timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        for field in (
            "primaryOwned",
            "childCompleted",
            "secondaryDetected",
            "secondaryRedirected",
            "activationReceived",
            "replacementOwned",
            "commandProbeBypassedGuiGate",
            "success",
        ):
            self.assertTrue(payload[field], payload)
        self.assertEqual(payload["childExitCode"], 0)
        self.assertEqual(payload["activationCount"], 1)

    def test_kop_install_planner_is_deterministic_and_fail_safe(self) -> None:
        result = self._run(
            "--self-test-kop-install-planning",
            timeout=10,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload["dependencyOrder"],
            [
                "Fixture.Foundation 1.5.0.0",
                "Fixture.Middle 2.0.0.0",
                "Fixture.Root 3.0.0.0",
            ],
        )
        for field in (
            "Success",
            "highestCompatibleSelected",
            "prerequisitesFirst",
            "applicationDependencyIgnored",
            "ignoredSimDependencyExcluded",
            "installedPrerequisiteSkipped",
            "conflictingInstalledVersionRejected",
            "missingDependencyRejected",
            "cycleRejected",
            "success",
        ):
            self.assertTrue(payload[field], payload)
        self.assertEqual(payload["realNetworkCallCount"], 0)
        self.assertEqual(payload["realMutationCallCount"], 0)

    def test_kop_install_progress_is_monotonic_and_honest(self) -> None:
        result = self._run(
            "--self-test-kop-install-progress",
            timeout=10,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["percents"], [5, 20, 35, 82, 100])
        for field in (
            "monotonic",
            "installStageIndeterminate",
            "verificationDeterminate",
            "completedAt100",
            "success",
        ):
            self.assertTrue(payload[field], payload)
        self.assertEqual(payload["realNetworkCallCount"], 0)
        self.assertEqual(payload["realMutationCallCount"], 0)

    def test_v2_workbench_preflights_dependencies_and_shows_custom_progress(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        panel = (source_root / "ConfigurationWorkbenchPanel.cs").read_text(
            encoding="utf-8"
        )
        service = (source_root / "ToolboxServices.cs").read_text(
            encoding="utf-8"
        )
        planning = (source_root / "KopInstallPlanning.cs").read_text(
            encoding="utf-8"
        )

        bind_body = panel.split(
            "private async Task BindByTokenAsync(",
            1,
        )[1].split(
            "private async Task RemoveSelectedPackageAsync()",
            1,
        )[0]
        self.assertIn("PlanRepositoryPackageInstall(", bind_body)
        self.assertIn("BuildInstallConfirmation(", bind_body)
        self.assertIn(
            "new Progress<PackageInstallProgress>(ShowInstallProgress)",
            bind_body,
        )
        self.assertIn("installProgressTimer", panel)
        self.assertIn("AnimateInstallProgress()", panel)
        self.assertIn("installProgressTrack", panel)
        self.assertNotIn("new ProgressBar", panel)
        self.assertIn("ReadRepositoryInstallCandidates", service)
        self.assertIn("KopInstallPlanner.Build", service)
        self.assertIn("InstallingPackages", planning)
        self.assertIn("IsIndeterminate", planning)
        self.assertIn("onlineGrid.MouseDown += ArmOnlineDrag;", panel)
        self.assertIn("grid.MultiSelect = true;", panel)
        self.assertIn('"全部类型 / All"', panel)
        self.assertIn('"版本 / Version"', panel)
        self.assertIn('"简介 / Description\\r\\n"', panel)

        online_bind_body = panel.split(
            "private async Task BindOnlineByTokenAsync(",
            1,
        )[1].split(
            "private CockpitCatalogItem FindOnlineItem(",
            1,
        )[0]
        for required_call in (
            "ResolveOnlineDownloadSelectionAsync(",
            "DownloadCockpitPackages(",
            "ImportKopToRepository(",
            "PlanRepositoryPackageInstall(",
            "BindRepositoryPackageToProfile(",
        ):
            self.assertIn(required_call, online_bind_body)

    def test_v2_workbench_adds_exact_online_selection_to_shared_queue(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        panel = (source_root / "ConfigurationWorkbenchPanel.cs").read_text(
            encoding="utf-8"
        )
        online_panel = (source_root / "OnlineRepositoryPanel.cs").read_text(
            encoding="utf-8"
        )
        main_form = (source_root / "MainForm.cs").read_text(encoding="utf-8")

        self.assertIn('"添加到下载队列"', panel)
        self.assertIn(
            "onlineQueueButton.Click += delegate",
            panel,
        )
        queue_body = panel.split(
            "private int QueueSelectedOnlineDownloads()",
            1,
        )[1].split(
            "private async Task DownloadSelectedOnlineAsync()",
            1,
        )[0]
        self.assertIn("SelectedOnlineItems()", queue_body)
        self.assertIn("SelectedOnlineVersion(item)", queue_body)
        self.assertIn("enqueueOnlineDownloads(selections)", queue_body)
        self.assertNotIn("DownloadCockpitPackages(", queue_body)
        self.assertIn("internal int EnqueueSelections(", online_panel)
        self.assertIn("StringComparer.OrdinalIgnoreCase", online_panel)
        self.assertIn("QueueWorkbenchOnlineDownloads", main_form)

    def test_v2_workbench_repository_error_keeps_last_known_good_snapshot(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ConfigurationWorkbenchPanel.cs"
        ).read_text(encoding="utf-8")
        refresh_body = source.split(
            "internal void RefreshData(",
            1,
        )[1].split(
            "internal void PrepareForVersionSwitch()",
            1,
        )[0]
        self.assertIn(
            "var repositoryRefreshSucceeded = repositoryRefreshed &&",
            refresh_body,
        )
        self.assertIn(
            "string.IsNullOrWhiteSpace(status.RepositoryError)",
            refresh_body,
        )
        successful_refresh_block = refresh_body.split(
            "if (repositoryRefreshSucceeded)",
            1,
        )[1].split(
            "refreshRevision++",
            1,
        )[0]
        self.assertIn(
            "localRepositoryRecords =",
            successful_refresh_block,
        )
        self.assertIn(
            "repositoryRefreshed &&\n                !repositoryRefreshSucceeded",
            refresh_body,
        )
        self.assertIn("localCatalogRecords.Count", refresh_body)

    def test_v2_workbench_import_uses_embedded_kop_identity(self) -> None:
        workflow = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "CockpitDownloadWorkflow.cs"
        ).read_text(encoding="utf-8")
        panel = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ConfigurationWorkbenchPanel.cs"
        ).read_text(encoding="utf-8")
        import_body = panel.split(
            "private async Task ImportLastDownloadAsync()",
            1,
        )[1].split(
            "private void SwitchSelectedProfile()",
            1,
        )[0]

        self.assertIn("result.EmbeddedName = manifest.Name;", workflow)
        self.assertIn(
            "var expectedName = lastDownloadedItem.EmbeddedName;",
            import_body,
        )
        self.assertNotIn(
            "var expectedName = lastDownloadedItem.Identifier;",
            import_body,
        )
        self.assertIn("expectedSha256", import_body)

    def test_v2_workbench_uses_themed_fail_safe_message_dialogs(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        panel = (source_root / "ConfigurationWorkbenchPanel.cs").read_text(
            encoding="utf-8"
        )
        profile_dialog = (source_root / "ProfileManagementDialog.cs").read_text(
            encoding="utf-8"
        )
        dialog = (source_root / "ToolboxMessageDialog.cs").read_text(
            encoding="utf-8"
        )
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )

        self.assertIn('Compile Include="ToolboxMessageDialog.cs"', project)
        self.assertNotIn("MessageBox.Show(", panel)
        self.assertNotIn("MessageBox.Show(", profile_dialog)
        self.assertIn("ToolboxMessageDialog.ShowInformation(", panel)
        self.assertIn("ToolboxMessageDialog.Confirm(", panel)
        self.assertIn("FormBorderStyle = FormBorderStyle.None", dialog)
        self.assertIn("BackColor = ToolboxTheme.Window", dialog)
        self.assertIn("dialog.ShowDialog(owner)", dialog)
        self.assertIn("TextRenderer.MeasureText(", dialog)
        self.assertIn("MaximumDialogHeight", dialog)
        self.assertIn("dialogHeight - 56", dialog)

        confirmation_block = dialog.split(
            "if (confirmation)",
            1,
        )[1].split(
            "else\n            {",
            1,
        )[0]
        self.assertIn("DialogResult = DialogResult.Yes", confirmation_block)
        self.assertIn("AcceptButton = cancelButton", confirmation_block)
        self.assertIn("CancelButton = cancelButton", confirmation_block)
        self.assertIn(
            "? DialogResult.No\n                : DialogResult.OK",
            dialog,
        )
        self.assertIn("cancelButton.Focus()", dialog)

    def test_v2_profile_crud_preserves_explicit_targets_and_selects_results(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        panel = (source_root / "ConfigurationWorkbenchPanel.cs").read_text(
            encoding="utf-8"
        )
        main_form = (source_root / "MainForm.cs").read_text(
            encoding="utf-8"
        )

        for callback_name in (
            "cloneProfile",
            "renameProfile",
            "deleteProfile",
        ):
            self.assertRegex(
                panel,
                rf"Action<string>\s+{callback_name}",
            )
        profile_action = panel.split(
            "private void InvokeProfileAction(Action<string> action)",
            1,
        )[1].split(
            "private void DeleteSelectedProfile()",
            1,
        )[0]
        self.assertIn("var targetProfile = SelectedProfile();", profile_action)
        self.assertIn("action(targetProfile.Name);", profile_action)

        create_body = main_form.split(
            "private void CreateProfile(",
            1,
        )[1].split(
            "private void CloneSelectedProfile()",
            1,
        )[0]
        clone_body = main_form.split(
            "private void CloneProfileFromWorkbench(",
            1,
        )[1].split(
            "private void RenameSelectedProfile()",
            1,
        )[0]
        rename_body = main_form.split(
            "private void RenameProfileFromWorkbench(",
            1,
        )[1].split(
            "private void DeleteSelectedProfile()",
            1,
        )[0]
        self.assertRegex(
            create_body,
            r"CompleteProfileMutation\(\s*"
            r"service\.CreateProfile\(profileName, null, false\),\s*"
            r"profileName\);",
        )
        self.assertRegex(
            clone_body,
            r"CompleteProfileMutation\(\s*"
            r"service\.CreateProfile\(profileName, profile\.Name, false\),\s*"
            r"profileName\);",
        )
        self.assertRegex(
            rename_body,
            r"CompleteProfileMutation\(\s*"
            r"service\.RenameProfile\(profile\.Name, profileName, false\),\s*"
            r"profileName\);",
        )

    def test_profile_mutation_refresh_sequencing_is_deterministic(self) -> None:
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            'options.ContainsKey("self-test-profile-refresh-sequencing")',
            program,
        )

        result = self._run(
            "--self-test-profile-refresh-sequencing",
            timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        expected_true = {
            "createSelectedAfterRefresh",
            "cloneSelectedAfterRefresh",
            "renameSelectedAfterRefresh",
            "switchResultReadAfterRefresh",
            "staleStateNeverReportedAsSwitchFailure",
            "success",
        }
        self.assertTrue(expected_true.issubset(payload), payload)
        self.assertTrue(
            all(payload[field] is True for field in expected_true),
            payload,
        )
        self.assertEqual(payload["realMutationCallCount"], 0)

    def test_v2_inactive_profile_actions_guide_switch_and_labels_accept_drop(
        self,
    ) -> None:
        panel = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ConfigurationWorkbenchPanel.cs"
        ).read_text(encoding="utf-8")

        controls = panel.split(
            "private void UpdateControlState()",
            1,
        )[1].split(
            "private void UpdateDropLabels()",
            1,
        )[0]
        add_enabled = controls.split(
            "addLocalButton.Enabled =",
            1,
        )[1].split(";", 1)[0]
        remove_enabled = controls.split(
            "removePackageButton.Enabled =",
            1,
        )[1].split(";", 1)[0]
        self.assertIn("environmentMutable", add_enabled)
        self.assertIn("profileValid", add_enabled)
        self.assertNotIn("isActive", add_enabled)
        self.assertIn("environmentMutable", remove_enabled)
        self.assertIn("profileValid", remove_enabled)
        self.assertNotIn("isActive", remove_enabled)
        self.assertIn("AddButtonText(", controls)
        self.assertIn("RemoveButtonText(", controls)

        bind = panel.split(
            "private async Task BindByTokenAsync(",
            1,
        )[1].split(
            "private async Task RemoveSelectedPackageAsync()",
            1,
        )[0]
        remove = panel.split(
            "private async Task RemoveByTokenAsync(",
            1,
        )[1].split(
            "private async Task DownloadSelectedOnlineAsync()",
            1,
        )[0]
        for method_body in (bind, remove):
            inactive_guard = method_body.index("if (!SelectedProfileIsActive())")
            activation_prompt = method_body.index(
                "PromptActivateSelectedProfile(",
                inactive_guard,
            )
            policy_evaluation = method_body.index(
                "ConfigurationWorkbenchPolicy.Evaluate",
                activation_prompt,
            )
            self.assertLess(inactive_guard, activation_prompt)
            self.assertLess(activation_prompt, policy_evaluation)

        wire_events = panel.split(
            "private void WireEvents()",
            1,
        )[1].split(
            "private void WireAddDropTarget(",
            1,
        )[0]
        self.assertIn("WireAddDropTarget(addDropLabel);", wire_events)
        self.assertIn("WireRemoveDropTarget(removeDropLabel);", wire_events)
        add_wire = panel.split(
            "private void WireAddDropTarget(Control target)",
            1,
        )[1].split(
            "private void WireRemoveDropTarget(Control target)",
            1,
        )[0]
        remove_wire = panel.split(
            "private void WireRemoveDropTarget(Control target)",
            1,
        )[1].split(
            "private void AddDropTargetDragEnter(",
            1,
        )[0]
        self.assertIn("target.AllowDrop = true;", add_wire)
        self.assertIn("target.AllowDrop = true;", remove_wire)

    def test_remove_package_rechecks_active_profile_before_first_write(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ToolboxServices.cs"
        ).read_text(encoding="utf-8")
        remove_body = source.split(
            "internal OperationResult RemovePackageFromActiveProfile(",
            1,
        )[1].split(
            "private OperationResult ValidatePackageMutation(",
            1,
        )[0]

        active_reads = [
            match.start()
            for match in re.finditer(r"ReadActiveProfile\(\)", remove_body)
        ]
        self.assertGreaterEqual(len(active_reads), 2)
        dry_run_guard = remove_body.index("if (dryRun)")
        first_write = min(
            remove_body.index("File.Copy("),
            remove_body.index("target.ParentNode.RemoveChild("),
            remove_body.index("AtomicSave("),
        )
        self.assertLess(active_reads[0], dry_run_guard)
        self.assertGreater(active_reads[1], dry_run_guard)
        self.assertLess(active_reads[1], first_write)
        second_gate = remove_body[active_reads[1] : first_write]
        self.assertIn("StringComparison.OrdinalIgnoreCase", second_gate)
        self.assertIn("profileName", second_gate)

        post_write = remove_body.split(
            "AtomicSave(document, profilePath);",
            1,
        )[1]
        verification_failure = post_write.split(
            "if (verified == null ||",
            1,
        )[1].split(
            "return OperationResult.Ok(",
            1,
        )[0]
        self.assertIn(
            "!string.IsNullOrWhiteSpace(verified.Error)",
            verification_failure,
        )
        self.assertIn(
            "File.Copy(backupPath, profilePath, true);",
            verification_failure,
        )

    def test_v2_route_catalog_is_stable_unique_and_read_only(self) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "AppRoute.cs"
        ).read_text(encoding="utf-8")
        route_ids = re.findall(
            r'internal const string \w+Id = "([^"]+)";',
            source,
        )
        self.assertEqual(
            route_ids,
            [
                "configuration-switch",
                "configuration",
                "repository",
                "diagnostics",
                "licensing",
                "settings",
            ],
        )
        self.assertEqual(len(route_ids), len(set(route_ids)))
        self.assertIn("Array.AsReadOnly", source)
        self.assertIn("StringComparison.OrdinalIgnoreCase", source)
        for route_name in (
            "Configuration",
            "ConfigurationSwitch",
            "Repository",
            "Diagnostics",
            "Licensing",
            "Settings",
        ):
            self.assertIn(
                f"internal static readonly AppRoute {route_name}",
                source,
            )

    def test_v2_workspace_context_is_a_detached_read_only_snapshot(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "WorkspaceContext.cs"
        ).read_text(encoding="utf-8")
        declaration = source.split(
            "internal static WorkspaceContext Create",
            1,
        )[0]
        self.assertNotIn("ToolboxService", source)
        self.assertNotIn("ToolboxPaths", declaration)
        self.assertNotIn("ToolboxStatus", declaration)
        self.assertNotRegex(
            source,
            r"internal\s+(?:ToolboxPaths|ToolboxStatus|ToolboxService)\s+",
        )
        self.assertNotRegex(
            source,
            r"private\s+(?:readonly\s+)?(?:ToolboxPaths|ToolboxStatus|ToolboxService)\s+",
        )
        self.assertIn(".ToArray();", source)
        self.assertIn("Array.AsReadOnly(blockers)", source)
        self.assertIn(
            "internal IReadOnlyList<string> BlockingProcesses "
            "{ get; private set; }",
            source,
        )
        self.assertNotRegex(source, r"\{\s*get;\s*set;\s*\}")

    def test_v2_shell_hosts_v1_pages_through_semantic_page_mapping(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        source = (
            source_root
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        program = (source_root / "Program.cs").read_text(encoding="utf-8")
        expected_pages = (
            "profileTab",
            "profileSwitchTab",
            "repositoryTab",
            "onlineRepositoryTab",
            "licenseTab",
            "deviceManagerTab",
            "pathTab",
        )
        for page in expected_pages:
            self.assertIn(f"private readonly TabPage {page};", source)
        visible_pages = tuple(
            page for page in expected_pages if page != "repositoryTab"
        )
        for page in visible_pages:
            self.assertIn(f"rightTabs.TabPages.Add({page});", source)
        self.assertNotIn(
            "rightTabs.TabPages.Add(repositoryTab);",
            source,
        )

        expected_hosts = {
            "profileTab": "configurationWorkbenchPanel",
            "profileSwitchTab": "profileSwitchCard",
            "repositoryTab": "repositoryPanel",
            "onlineRepositoryTab": "onlineRepositoryPanel",
            "licenseTab": "licensePanel",
            "deviceManagerTab": "deviceManagerPanel",
            "pathTab": "pathSettingsPanel",
        }
        for page, control in expected_hosts.items():
            self.assertIn(f"{page}.Controls.Add({control});", source)

        navigate = source.split(
            "private void NavigateToRoute(",
            1,
        )[1].split(
            "private void SynchronizeNavigationRoute()",
            1,
        )[0]
        synchronize = source.split(
            "private void SynchronizeNavigationRoute()",
            1,
        )[1].split(
            "internal string ActiveRouteId",
            1,
        )[0]
        self.assertNotIn("SelectedIndex", navigate)
        self.assertNotIn("SelectedIndex", synchronize)
        for route_name in (
            "Configuration",
            "ConfigurationSwitch",
            "Diagnostics",
            "Licensing",
            "Settings",
        ):
            self.assertIn(f"AppRoute.{route_name}", synchronize)
        self.assertIn("rightTabs.SelectedTab = profileTab", navigate)
        for page in visible_pages[1:]:
            self.assertIn(page, synchronize)

        for legacy_entry in (
            "ShowConfigurationSwitchPage()",
            "ShowRepositoryPage()",
            "ShowOnlineRepositoryPage(bool preview)",
            "ShowLicensePage(int section)",
            "ShowPathSettingsPage()",
            "ShowDeviceManagerPage(int section)",
        ):
            self.assertIn(legacy_entry, source)
        for preview_option, preview_call in (
            (
                'ContainsKey("configuration-switch-preview")',
                "form.LoadConfigurationSwitchPreview();",
            ),
            ('ContainsKey("repository-page")', "form.ShowRepositoryPage();"),
            (
                'ContainsKey("online-page")',
                "form.ShowOnlineRepositoryPage(",
            ),
            ('ContainsKey("license-page")', "form.ShowLicensePage(0);"),
            (
                'ContainsKey("paths-page")',
                "form.ShowPathSettingsPage();",
            ),
            (
                'ContainsKey("device-manager-page")',
                "form.ShowDeviceManagerPage(0);",
            ),
        ):
            self.assertIn(preview_option, program)
            self.assertIn(preview_call, program)
        self.assertIn("rightTabs.Selecting += RightTabsSelecting", source)
        self.assertIn(
            "object.ReferenceEquals(e.TabPage, licenseTab)",
            source,
        )
        self.assertIn("e.Cancel = true", source)

    def test_v2_configuration_switch_keeps_legacy_fast_switch_as_a_separate_read_only_package_view(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        navigation = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ToolboxNavigationRail.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            'profileSwitchTab = new TabPage("配置切换")',
            source,
        )
        self.assertIn(
            '"配置快速切换"',
            source,
        )
        self.assertIn(
            "profileSwitchTab.Controls.Add(profileSwitchCard);",
            source,
        )
        self.assertLess(
            source.index("rightTabs.TabPages.Add(profileSwitchTab);"),
            source.index("rightTabs.TabPages.Add(profileTab);"),
        )
        self.assertIn(
            "AddRouteButton(layout, AppRoute.ConfigurationSwitch, 2);",
            navigation,
        )
        self.assertIn(
            "AddRouteButton(layout, AppRoute.Configuration, 3);",
            navigation,
        )
        self.assertIn("installPackageButton.Visible = false;", source)
        self.assertIn("removePackageButton.Visible = false;", source)
        self.assertIn(
            "ToolboxIconKind.Activate",
            source,
        )
        self.assertIn(
            "ToolboxTheme.ApplyCompactIconButton(\n"
            "                editProfileContentsButton,",
            source,
        )
        self.assertIn(
            'Name = "Action",\n'
            "                HeaderText = string.Empty,",
            source,
        )
        self.assertIn(
            "configurationWorkbenchPanel.SelectProfile(",
            source,
        )
        action_body = source.split(
            "private void ProfileGridCellContentClick(",
            1,
        )[1].split(
            "private void OpenProfileLocation(",
            1,
        )[0]
        self.assertIn("service.SwitchProfile(profile.Name, false)", action_body)

        screenshot = self.temp_dir / "configuration-switch-preview.png"
        result = self._run(
            "--configuration-switch-preview",
            "--screenshot",
            str(screenshot),
            timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(screenshot.is_file())
        self.assertGreater(screenshot.stat().st_size, 1000)

    def test_cockpit_catalog_uses_official_index_cache_when_live_api_fails(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        cached_index = self.temp_dir / "SoftwareRepositoryIndex_test.json"
        cached_index.write_text(
            json.dumps(
                [
                    {
                        "Type": "kop",
                        "Identifier": "iiqka.ai.vision",
                        "Version": "2.0.0",
                        "FileName": "iiQKA.AIVision_2.0.0.19.kop",
                        "DisplayName": "iiQKA.AI Vision",
                        "Tags": ["kop", "vision"],
                    },
                    {
                        "Type": "kop",
                        "Identifier": "iiqka.ai.vision",
                        "Version": "2.1.0",
                        "FileName": "iiQKA.AIVision_2.1.0.26.kop",
                        "DisplayName": "iiQKA.AI Vision",
                        "Tags": ["kop", "vision"],
                    },
                ]
            ),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_INDEX_CACHE"] = str(
            cached_index
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
            index_status=500,
        ) as server:
            result = self._run(
                "--cockpit-catalog",
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["serviceAvailable"])
            self.assertTrue(payload["loggedIn"])
            self.assertTrue(payload["catalogAvailable"])
            self.assertTrue(payload["usedCachedIndex"])
            self.assertEqual(
                payload["catalogSource"],
                "official-index-cache",
            )
            self.assertEqual(len(payload["items"]), 1)
            item = payload["items"][0]
            self.assertEqual(item["versions"], ["2.1.0", "2.0.0"])
            self.assertEqual(
                item["fileNamesByVersion"]["2.0.0"],
                "iiQKA.AIVision_2.0.0.19.kop",
            )
            self.assertIn("官方索引缓存", payload["message"])
            self.assertNotIn("0 个在线软件包", payload["message"])

    def test_cockpit_batch_downloads_multiple_versions_and_verifies_files(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        request_path = self.temp_dir / "batch-download.json"
        request_path.write_text(
            json.dumps(
                {
                    "items": [
                        {
                            "identifier": "iiqka.ai.vision",
                            "displayName": "iiQKA.AI Vision",
                            "version": version,
                            "type": "kop",
                            "fileName": (
                                f"iiQKA.AI.Vision_{version}.kop"
                            ),
                            "tags": ["vision", "picking"],
                        }
                        for version in ("2.1.0", "2.0.0")
                    ]
                }
            ),
            encoding="utf-8",
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            result = self._run(
                "--cockpit-download-batch",
                str(request_path),
                "--cockpit-base",
                server.cockpit_base,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["success"])
            self.assertEqual(payload["completed"], 2)
            self.assertEqual(payload["failed"], 0)
            self.assertEqual(
                [item["version"] for item in payload["items"]],
                ["2.1.0", "2.0.0"],
            )
            self.assertTrue(all(
                item["fileExists"] and item["hashVerified"]
                for item in payload["items"]
            ))
            self.assertTrue(all(
                item["embeddedVersionVerified"]
                for item in payload["items"]
            ))
            self.assertEqual(len(server.httpd.download_requests), 2)
            self.assertEqual(
                [
                    request["itemsToDownload"][0]["version"]
                    for request in server.httpd.download_requests
                ],
                ["2.1.0", "2.0.0"],
            )
            self.assertTrue(all(
                set(request["itemsToDownload"][0]) == {
                    "fileName",
                    "id",
                    "name",
                    "version",
                    "itemType",
                    "tags",
                }
                for request in server.httpd.download_requests
            ))
            self.assertFalse(payload["cancelled"])
            self.assertTrue(all(
                item["progressCompleted"]
                and not item["progressFallbackUsed"]
                for item in payload["items"]
            ))
            self.assertEqual(
                server.httpd.progress_requests,
                server.httpd.download_ids,
            )
            self.assertTrue(all(
                server.httpd.progress_connected_before_post_response
            ))
            self.assertEqual(server.httpd.cancel_requests, [])

    def test_cockpit_fake_download_rejects_missing_items_cleanly(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
        ) as server:
            request = Request(
                server.cockpit_base
                + "/DownloadPackage?downloadId=missing-items",
                data=b"{}",
                headers={"Content-Type": "application/json"},
                method="POST",
            )
            with self.assertRaises(HTTPError) as raised:
                urlopen(request, timeout=2)
            response = raised.exception
            try:
                payload = json.loads(
                    response.read().decode("utf-8")
                )
            finally:
                response.close()

            self.assertEqual(response.code, 400)
            self.assertEqual(
                payload,
                {"error": "itemsToDownload is required"},
            )
            self.assertEqual(server.httpd.download_ids, [])
            self.assertEqual(server.httpd.progress_requests, [])

    def test_cockpit_progress_request_starts_before_ready_signal_in_source(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "CockpitDownloadWorkflow.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            "private void ObserveCockpitDownloadProgress",
            source,
        )
        self.assertIn(
            "private static void WaitForCockpitDownloadCompletion",
            source,
        )
        method = source.split(
            "private void ObserveCockpitDownloadProgress",
            1,
        )[1].split(
            "private static void WaitForCockpitDownloadCompletion",
            1,
        )[0]
        begin_response = method.find("BeginGetResponse")
        ready_signal = method.find("started.Set();")

        self.assertGreaterEqual(begin_response, 0)
        self.assertGreaterEqual(ready_signal, 0)
        self.assertLess(begin_response, ready_signal)

    def test_online_download_callback_and_dispose_guard_control_lifetime(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "OnlineRepositoryPanel.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            "protected override void Dispose(bool disposing)",
            source,
        )
        self.assertIn("private async Task DownloadQueueAsync()", source)
        dispose = source.split(
            "protected override void Dispose(bool disposing)",
            1,
        )[1].split("private async Task DownloadQueueAsync", 1)[0]
        download = source.split(
            "private async Task DownloadQueueAsync()",
            1,
        )[1].split("private void UpdateQueueResult", 1)[0]
        invoked_callback = download.split(
            "BeginInvoke((Action)delegate",
            1,
        )[1].split("catch (InvalidOperationException)", 1)[0]

        self.assertIn("downloadCancellation.Cancel();", dispose)
        self.assertIn("base.Dispose(disposing);", dispose)
        self.assertIn(
            "IsDisposed || !IsHandleCreated",
            invoked_callback,
        )

    def test_vc_engine_policy_rejects_stale_or_lookalike_targets(
        self,
    ) -> None:
        result = self._run(
            "--self-test-vc-engine-policy",
            timeout=5,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        expected_fields = {
            "activeSnapshotAccepted",
            "exactAccepted",
            "nestedEngineRejected",
            "officialIiqWorksAccepted",
            "officialKukaSimAccepted",
            "officialVisualComponentsAccepted",
            "similarNameRejected",
            "wrongSessionRejected",
            "startTimeMismatchRejected",
            "outsideInstallRejected",
            "prefixTrapRejected",
            "terminatedSnapshotRejected",
            "unrelatedProductRejected",
            "zeroThreadSnapshotRejected",
        }
        self.assertEqual(set(payload), expected_fields)
        self.assertTrue(all(payload[field] for field in expected_fields))

    def test_vc_engine_policy_probe_uses_non_recursive_official_roots(
        self,
    ) -> None:
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")
        control = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessControl.cs"
        ).read_text(encoding="utf-8")

        policy_marker = (
            'if (options.ContainsKey("self-test-vc-engine-policy"))'
        )
        policy_start = program.find(policy_marker)
        self.assertGreaterEqual(policy_start, 0)
        policy_end = program.find(
            "\n            if (",
            policy_start + len(policy_marker),
        )
        self.assertGreater(policy_end, policy_start)
        policy_block = program[policy_start:policy_end]

        self.assertIn(
            "FindOfficialVisualComponentsInstallRoots",
            policy_block,
        )
        self.assertIn("ShouldOfferProcessForTermination", policy_block)
        self.assertNotIn(".Kill(", policy_block)
        self.assertNotIn("ForceStop", policy_block)

        resolver_marker = "FindOfficialVisualComponentsInstallRoots"
        resolver_signature = re.search(
            r"\b(?:internal|private)[^{;]{0,180}\b"
            + resolver_marker
            + r"\s*\(",
            control,
        )
        self.assertIsNotNone(resolver_signature)
        resolver_start = resolver_signature.start()
        body_start = control.find("{", resolver_signature.end())
        self.assertGreater(body_start, resolver_start)
        depth = 0
        body_end = -1
        for index in range(body_start, len(control)):
            if control[index] == "{":
                depth += 1
            elif control[index] == "}":
                depth -= 1
                if depth == 0:
                    body_end = index + 1
                    break
        self.assertGreater(body_end, body_start)
        resolver = control[resolver_start:body_end]

        self.assertRegex(
            resolver,
            r'EngineExecutableName|"VisualComponents\.Engine\.exe"',
        )
        self.assertNotIn("SearchOption.AllDirectories", resolver)
        self.assertNotIn(".Kill(", resolver)
        self.assertNotIn("ForceStop", resolver)

    def test_vc_engine_process_control_has_fail_closed_kill_boundary(
        self,
    ) -> None:
        source_path = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessControl.cs"
        )
        self.assertTrue(source_path.is_file())
        source = source_path.read_text(encoding="utf-8")

        self.assertRegex(
            source,
            r'const\s+string\s+\w+\s*=\s*'
            r'"VisualComponents\.Engine"\s*;',
        )
        self.assertIn("IsSandbox", source)
        self.assertIn("SessionId", source)
        self.assertIn("SimInstallRoot", source)
        self.assertIn("MainModule.FileName", source)
        self.assertIn("StartTime", source)
        self.assertRegex(source, r"\.WaitForExit\s*\(\s*5000\s*\)")
        self.assertNotIn("taskkill", source.lower())
        self.assertNotRegex(source, r"\.Kill\s*\(\s*true\s*\)")

        kill_match = re.search(r"\.Kill\s*\(\s*\)\s*;", source)
        self.assertIsNotNone(kill_match)
        kill_method_start = source.rfind(
            "\n        private ",
            0,
            kill_match.start(),
        )
        self.assertGreaterEqual(kill_method_start, 0)
        kill_method_end = source.find(
            "\n        private ",
            kill_match.end(),
        )
        if kill_method_end < 0:
            kill_method_end = len(source)
        kill_method = source[kill_method_start:kill_method_end]
        resolve_position = kill_method.find("Process.GetProcessById")
        kill_position = kill_method.find(".Kill()")
        self.assertGreaterEqual(resolve_position, 0)
        self.assertGreater(kill_position, resolve_position)
        self.assertRegex(
            kill_method[:kill_position],
            r"(?:Validate|TryResolve|Resolve).*Target",
        )

        sandbox_position = source.find("IsSandbox")
        discovery_position = source.find("Process.GetProcessesByName")
        self.assertGreaterEqual(discovery_position, 0)
        self.assertLess(sandbox_position, discovery_position)

    def test_vc_engine_stop_ui_requires_warning_and_always_refreshes(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")

        button_position = source.find('"结束 VC 后台进程"')
        self.assertGreaterEqual(button_position, 0)
        button_wiring = source[button_position : button_position + 1800]
        self.assertIn(".Click += async delegate", button_wiring)
        self.assertIn("await ", button_wiring)
        self.assertNotIn(".Kill(", source)

        warning_position = source.find("未保存")
        self.assertGreaterEqual(warning_position, 0)
        method_start = source.rfind(
            "\n        private async Task ",
            0,
            warning_position,
        )
        self.assertGreaterEqual(method_start, 0)
        method_end = source.find(
            "\n        private ",
            warning_position,
        )
        if method_end < 0:
            method_end = len(source)
        stop_method = source[method_start:method_end]
        self.assertIn("ToolboxMessageDialog.Confirm", stop_method)
        self.assertIn('"取消"', stop_method)
        self.assertRegex(
            stop_method,
            re.compile(
                r'ToolboxMessageDialog\.Confirm\(.{0,1800}'
                r'"取消",\s*true\)',
                re.DOTALL,
            ),
        )
        self.assertNotIn("MessageBox.Show", stop_method)
        self.assertIn("await Task.Run", stop_method)
        finally_position = stop_method.find("finally")
        self.assertGreaterEqual(finally_position, 0)
        self.assertGreater(
            stop_method.find("RefreshStatus", finally_position),
            finally_position,
        )

    def test_vc_engine_helper_accepts_only_bound_target_arguments(
        self,
    ) -> None:
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")

        policy_marker = (
            'if (options.ContainsKey("self-test-vc-engine-policy"))'
        )
        policy_start = program.find(policy_marker)
        self.assertGreaterEqual(policy_start, 0)
        policy_end = program.find(
            "\n            if (",
            policy_start + len(policy_marker),
        )
        self.assertGreater(policy_end, policy_start)
        policy_block = program[policy_start:policy_end]
        self.assertNotIn(".Kill(", policy_block)
        self.assertNotIn("ForceStop", policy_block)

        helper_marker = (
            'if (options.ContainsKey("vc-engine-stop-helper"))'
        )
        helper_start = program.find(helper_marker)
        self.assertGreaterEqual(helper_start, 0)
        helper_end = program.find(
            "\n            if (",
            helper_start + len(helper_marker),
        )
        self.assertGreater(helper_end, helper_start)
        helper_block = program[helper_start:helper_end]
        helper_options = set(
            re.findall(
                r'GetOption\(\s*options,\s*"([^"]+)"\s*\)',
                helper_block,
            )
        )
        self.assertEqual(
            helper_options,
            {
                "vc-engine-targets",
                "vc-engine-session",
                "vc-engine-auth",
            },
        )
        self.assertIn("ValidateAndConsume", helper_block)
        self.assertNotIn("process-name", helper_block.lower())
        self.assertNotIn("processname", helper_block.lower())
        self.assertNotIn("visualcomponents.engine", helper_block.lower())

    def test_vc_engine_target_parser_and_helper_have_bounded_work(
        self,
    ) -> None:
        control = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessControl.cs"
        ).read_text(encoding="utf-8")
        main_form = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")

        parser = control.split(
            "internal static bool TryParseTargetSpecification",
            1,
        )[1].split(
            "internal static class VisualComponentsEngineStopAuthorization",
            1,
        )[0]
        self.assertIn("startTimeUtcTicks <= 0", parser)
        self.assertIn("parts.Length > MaximumTargetCount", parser)
        self.assertIn(
            "internal const int MaximumTargetCount = 8;",
            control,
        )
        self.assertIn("TimeSpan.FromSeconds(70)", control)
        self.assertIn("WaitForExit(90000)", main_form)

        helper_start = program.find(
            'if (options.ContainsKey("vc-engine-stop-helper"))'
        )
        helper_end = program.find("\n            if (", helper_start + 1)
        helper = program[helper_start:helper_end]
        self.assertIn("TryParseTargetSpecification", helper)
        self.assertIn("ForceStopVisualComponentsEngineProcesses", helper)

    def test_vc_engine_multi_process_selection_is_fail_closed_by_default(
        self,
    ) -> None:
        dialog_path = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessSelectionDialog.cs"
        )
        self.assertTrue(dialog_path.is_file())
        dialog = dialog_path.read_text(encoding="utf-8")
        main_form = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")

        self.assertIn("if (targets.Count > 1)", main_form)
        multi_target = main_form.split(
            "if (targets.Count > 1)",
            1,
        )[1].split(
            "var expectedSessionId",
            1,
        )[0]
        self.assertIn(
            "new VisualComponentsProcessSelectionDialog(targets)",
            multi_target,
        )
        self.assertIn("selection.SelectedTargets", multi_target)
        self.assertRegex(
            dialog,
            r"processList\.Items\.Add\([\s\S]*?\},\s*false\s*\);",
        )
        self.assertIn("continueButton.Enabled = false;", dialog)
        self.assertIn(
            "continueButton.Enabled = checkedCount > 0;",
            dialog,
        )
        self.assertIn("args.NewValue", dialog)
        self.assertNotIn("SetItemChecked", dialog)

    def test_vc_engine_wmi_is_start_time_only_bounded_fallback(
        self,
    ) -> None:
        control = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessControl.cs"
        ).read_text(encoding="utf-8")
        fallback = control.split(
            "private static long ReadProcessStartTimeUtcTicks",
            1,
        )[1].split(
            "private static long ReadDirectProcessStartTimeUtcTicks",
            1,
        )[0]
        direct_position = fallback.find(
            "ReadDirectProcessStartTimeUtcTicks"
        )
        direct_success_position = fallback.find("if (direct > 0)")
        wmi_position = fallback.find("ReadWmiProcessStartTimeUtcTicks")
        self.assertGreaterEqual(direct_position, 0)
        self.assertGreater(direct_success_position, direct_position)
        self.assertGreater(wmi_position, direct_success_position)

        wmi = control.split(
            "private static long ReadWmiProcessStartTimeUtcTicks",
            1,
        )[1].split(
            "private static bool IsOwnedByCurrentWindowsUser",
            1,
        )[0]
        self.assertIn(
            "SELECT CreationDate FROM Win32_Process WHERE ProcessId = ",
            wmi,
        )
        self.assertIn(
            "searcher.Options.Timeout = TimeSpan.FromSeconds(2);",
            wmi,
        )
        self.assertNotIn("ExecutablePath", wmi)
        self.assertNotIn("InvokeMethod", wmi)
        self.assertNotIn("Terminate", wmi)

    def test_vc_engine_authorization_binds_install_root_and_is_consumed(
        self,
    ) -> None:
        control = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "VisualComponentsProcessControl.cs"
        ).read_text(encoding="utf-8")
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")
        authorization = control.split(
            "internal static class VisualComponentsEngineStopAuthorization",
            1,
        )[1].split(
            "internal sealed partial class ToolboxService",
            1,
        )[0]

        self.assertGreaterEqual(authorization.count("simInstallRoot"), 2)
        self.assertIn(
            "var normalizedInstallRoot = "
            "NormalizeInstallRoot(simInstallRoot);",
            authorization,
        )
        self.assertIn("normalizedInstallRoot,", authorization)
        self.assertIn("parts[4]", authorization)
        move_position = authorization.find(
            "File.Move(fullPath, consumedPath);"
        )
        read_position = authorization.find(
            "File.ReadAllText(\n                    consumedPath"
        )
        self.assertGreaterEqual(move_position, 0)
        self.assertGreater(read_position, move_position)

        helper_start = program.find(
            'if (options.ContainsKey("vc-engine-stop-helper"))'
        )
        helper_end = program.find("\n            if (", helper_start + 1)
        helper = program[helper_start:helper_end]
        self.assertIn("paths.SimInstallRoot", helper)
        self.assertIn("ValidateAndConsume", helper)

    def test_vc_engine_ui_sets_busy_state_before_first_await(
        self,
    ) -> None:
        main_form = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        stop_method = main_form.split(
            "private async Task StopVisualComponentsEngineAsync()",
            1,
        )[1].split(
            "private void SetOperationStatus",
            1,
        )[0]
        first_await = stop_method.find("await ")
        self.assertGreaterEqual(first_await, 0)
        before_await = stop_method[:first_await]
        self.assertIn("if (visualComponentsStopRunning)", before_await)
        self.assertIn("visualComponentsStopRunning = true;", before_await)
        self.assertIn(
            "stopVisualComponentsButton.Enabled = false;",
            before_await,
        )
        self.assertIn(
            'stopVisualComponentsButton.Text = "正在检查……";',
            before_await,
        )

    def test_cockpit_version_match_matrix(self) -> None:
        cases = [
            ("1.2.3", "1.2.3", True),
            ("1.2.3.0", "1.2.3", True),
            ("1.2.3.9", "1.2.3", True),
            ("1.2.3", "1.2.3.0", False),
            ("1.2.3.0", "1.2.3.0", True),
            ("1.2.3.9", "1.2.3.9", True),
            ("1.2.3.9", "1.2.3.0", False),
            ("1.2.3", "1.2.3.9", False),
            ("1.2.3.0", "1.2.3.9", False),
            ("2.2.3.9", "1.2.3", False),
            ("1.3.3.9", "1.2.3", False),
            ("1.2.4.9", "1.2.3", False),
            (" 1.2.3.9 ", " 1.2.3 ", True),
            ("1.2", "1.2", False),
            ("1.2.3.4.5", "1.2.3", False),
            ("garbage", "garbage", False),
            ("1.2.3", "garbage", False),
            ("1.2.3", "", False),
            ("1.2.3", "1.2. 3", False),
            ("1.2.3", "1.2.-3", False),
            ("1.2.3", "1.2.3-preview", False),
            ("1.2.3", "999999999999.2.3", False),
            ("", "1.2.3", False),
        ]
        for embedded, requested, expected in cases:
            with self.subTest(
                embedded=embedded,
                requested=requested,
            ):
                result = self._run(
                    "--self-test-cockpit-version-match",
                    "--embedded-version",
                    embedded,
                    "--requested-version",
                    requested,
                )
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertEqual(
                    json.loads(result.stdout)["matches"],
                    expected,
                )
        for arguments in (
            ("--requested-version", "1.2.3"),
            ("--embedded-version", "1.2.3"),
        ):
            result = self._run(
                "--self-test-cockpit-version-match",
                *arguments,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertFalse(json.loads(result.stdout)["matches"])

    def test_cockpit_download_waits_for_progress_before_delayed_file(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        request_path = self.temp_dir / "delayed-download.json"
        request_path.write_text(
            json.dumps(
                {
                    "items": [
                        {
                            "identifier": "iiqka.ai.vision",
                            "displayName": "iiQKA.AI Vision",
                            "version": "2.1.0",
                            "type": "kop",
                            "fileName": "iiQKA.AI.Vision_2.1.0.kop",
                            "tags": ["vision"],
                        }
                    ]
                }
            ),
            encoding="utf-8",
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
            defer_downloads=True,
            download_delay_seconds=0.25,
        ) as server:
            result = self._run(
                "--cockpit-download-batch",
                str(request_path),
                "--cockpit-base",
                server.cockpit_base,
                timeout=10,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            payload = json.loads(result.stdout)
            self.assertTrue(payload["success"])
            self.assertEqual(
                server.httpd.target_existed_at_response,
                [False],
            )
            self.assertEqual(
                server.httpd.progress_requests,
                server.httpd.download_ids,
            )
            self.assertEqual(
                server.httpd.progress_connected_before_post_response,
                [True],
            )
            self.assertTrue(payload["items"][0]["progressCompleted"])
            self.assertFalse(
                payload["items"][0]["progressFallbackUsed"]
            )
            self.assertTrue(payload["items"][0]["fileExists"])
            self.assertTrue(payload["items"][0]["hashVerified"])
            self.assertTrue(
                payload["items"][0]["embeddedVersionVerified"]
            )

    def test_cockpit_download_cancel_calls_official_cancel(self) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        request_path = self.temp_dir / "cancel-download.json"
        request_path.write_text(
            json.dumps(
                {
                    "items": [
                        {
                            "identifier": "iiqka.ai.vision",
                            "displayName": "iiQKA.AI Vision",
                            "version": "2.1.0",
                            "type": "kop",
                            "fileName": "iiQKA.AI.Vision_2.1.0.kop",
                            "tags": ["vision"],
                        }
                    ]
                }
            ),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_DOWNLOAD_WAIT_MS"] = "5000"
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
            defer_downloads=True,
            complete_progress=False,
        ) as server:
            result = self._run(
                "--cockpit-download-batch",
                str(request_path),
                "--cockpit-cancel-after-ms",
                "250",
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
                timeout=10,
            )
            self.assertEqual(result.returncode, 8, result.stderr)
            payload = json.loads(result.stdout)
            self.assertFalse(payload["success"])
            self.assertTrue(payload["cancelled"])
            self.assertEqual(payload["completed"], 0)
            self.assertEqual(payload["failed"], 0)
            self.assertTrue(payload["items"][0]["cancelled"])
            self.assertEqual(
                payload["items"][0]["failureStage"],
                "cancelled",
            )
            self.assertEqual(len(server.httpd.progress_requests), 1)
            self.assertEqual(len(server.httpd.download_ids), 1)
            self.assertEqual(len(server.httpd.cancel_requests), 1)
            self.assertEqual(
                server.httpd.progress_requests,
                server.httpd.download_ids,
            )
            self.assertEqual(
                server.httpd.cancel_requests,
                server.httpd.download_ids,
            )

    def test_cockpit_download_progress_timeout_is_bounded_and_audited(
        self,
    ) -> None:
        catalog, details, download_files = self._cockpit_fixture()
        request_path = self.temp_dir / "timeout-download.json"
        request_path.write_text(
            json.dumps(
                {
                    "items": [
                        {
                            "identifier": "iiqka.ai.vision",
                            "displayName": "iiQKA.AI Vision",
                            "version": "2.1.0",
                            "type": "kop",
                            "fileName": "iiQKA.AI.Vision_2.1.0.kop",
                            "tags": ["vision"],
                        }
                    ]
                }
            ),
            encoding="utf-8",
        )
        audit_root = self.temp_dir / "timeout-audit"
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_COCKPIT_DOWNLOAD_WAIT_MS"] = "300"
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(audit_root)
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=catalog,
            details=details,
            download_files=download_files,
            defer_downloads=True,
            complete_progress=False,
        ) as server:
            started = time.monotonic()
            result = self._run(
                "--cockpit-download-batch",
                str(request_path),
                "--cockpit-base",
                server.cockpit_base,
                environment=environment,
                timeout=10,
            )
            elapsed = time.monotonic() - started
            self.assertEqual(result.returncode, 7, result.stderr)
            self.assertLess(elapsed, 5)
            payload = json.loads(result.stdout)
            self.assertFalse(payload["success"])
            self.assertFalse(payload["cancelled"])
            self.assertEqual(payload["failed"], 1)
            self.assertEqual(
                payload["items"][0]["failureStage"],
                "progress-timeout",
            )
            self.assertTrue(
                payload["items"][0]["progressFallbackUsed"]
            )
            self.assertEqual(
                server.httpd.cancel_requests,
                server.httpd.download_ids,
            )

        audit_records = []
        for log_path in audit_root.glob("toolbox-audit-*.jsonl"):
            audit_records.extend(
                json.loads(line)
                for line in log_path.read_text(encoding="utf-8").splitlines()
                if line.strip()
            )
        download_records = [
            record
            for record in audit_records
            if record["category"] == "cockpit"
            and record["operation"] == "download-package"
        ]
        self.assertEqual(len(download_records), 1)
        self.assertFalse(download_records[0]["success"])
        audit_message = download_records[0]["message"]
        expected_item_key = hashlib.sha256(
            b"iiqka.ai.vision\n2.1.0"
        ).hexdigest()[:12]
        self.assertIn(f"itemKey={expected_item_key}", audit_message)
        self.assertIn("stage=progress-timeout", audit_message)
        self.assertNotIn("iiqka.ai.vision", audit_message.lower())
        self.assertNotIn(str(self.temp_dir), audit_message)
        self.assertNotIn(server.httpd.download_ids[0], audit_message)

    def test_license_guard_accepts_only_exact_lowercase_password(self) -> None:
        result = self._run("--self-test-license-guard")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["exactPasswordAccepted"])
        self.assertTrue(payload["uppercaseRejected"])
        self.assertTrue(payload["whitespaceRejected"])

    def test_license_page_prompts_on_every_entry_and_keeps_guard(
        self,
    ) -> None:
        guard = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "LicenseGuard.cs"
        ).read_text(encoding="utf-8")
        main_form = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        panel = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "LicensePanel.cs"
        ).read_text(encoding="utf-8")
        self.assertIn("RequestAuthorization", guard)
        self.assertIn("remainingSeconds = 5", guard)
        self.assertIn('"确认（" + remainingSeconds + "）"', guard)
        self.assertIn("remainingSeconds == 0", guard)
        self.assertIn("acknowledgement.Checked", guard)
        self.assertIn("ToolboxTheme.Surface", guard)
        self.assertIn("ToolboxTheme.Accent", guard)
        self.assertIn('RequiredPassword = "kuka"', guard)
        self.assertIn("LicenseWorkspaceNoticeDialog", guard)
        self.assertIn("ShowWorkspaceNotice", guard)
        self.assertIn('"我已了解，进入许可证管理"', guard)
        self.assertIn("ToolboxTheme.DisabledButton", guard)
        self.assertIn("countdownTimer.Start()", guard)
        self.assertGreaterEqual(
            guard.count("FormBorderStyle = FormBorderStyle.None"),
            3,
        )
        self.assertIn("ShowLicenseWorkspaceNotice", main_form)
        self.assertIn(
            "LicenseOperationGuard.ShowWorkspaceNotice(this)",
            main_form,
        )
        self.assertIn("licenseWorkspaceNoticeShowing", main_form)
        self.assertIn("allowLicenseTabSelection", main_form)
        self.assertIn("pendingLicenseSection", main_form)
        self.assertIn("QueueLicenseWorkspaceNotice", main_form)
        self.assertIn("rightTabs.Selecting += RightTabsSelecting", main_form)
        self.assertIn("e.Cancel = true", main_form)
        self.assertIn("Shown += async delegate", main_form)
        self.assertIn("formShown = true", main_form)
        self.assertIn("previewCaptureMode", main_form)
        self.assertNotIn(
            "licenseWorkspaceNoticeAcknowledged",
            main_form,
        )
        self.assertNotIn("lastNonLicenseTabIndex", main_form)
        self.assertIn(
            "(ClientSize.Width - confirm.Width) / 2",
            guard,
        )
        self.assertGreaterEqual(panel.count("Authorize("), 10)

    def test_device_manager_console_integration_uses_safe_cli_pages(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        service = (source_root / "DeviceManagerService.cs").read_text(
            encoding="utf-8"
        )
        panel = (source_root / "DeviceManagerPanel.cs").read_text(
            encoding="utf-8"
        )
        main_form = (source_root / "MainForm.cs").read_text(
            encoding="utf-8"
        )
        program = (source_root / "Program.cs").read_text(
            encoding="utf-8"
        )
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )

        self.assertIn('Compile Include="DeviceManagerService.cs"', project)
        self.assertIn('Compile Include="DeviceManagerPanel.cs"', project)
        self.assertIn("IIQWORKS_TOOLBOX_KDMC_PATH", service)
        self.assertIn("CreateNoWindow = true", service)
        self.assertIn("RedirectStandardOutput = true", service)
        self.assertIn("RedirectStandardError = true", service)
        self.assertIn('"-controllers"', service)
        self.assertIn('"-show"', service)
        self.assertIn('"-getrealtimeinstance"', service)
        self.assertNotIn('"-format"', service)
        self.assertNotIn('"human"', service)
        self.assertIn('"-showreportscommand"', service)
        self.assertIn('"-createreportcommand"', service)
        self.assertIn('"-downloadreportscommand"', service)
        self.assertIn('"-target_instances"', service)
        self.assertNotIn('"-instance_identifiers"', service)
        self.assertIn('"-users"', service)
        self.assertIn("QueryInstanceUsersAsync", service)
        self.assertIn("BuildUserQueryArguments", service)
        self.assertIn("ParseInstanceUsers", service)
        self.assertNotIn("QueryUsersAsync", service)
        self.assertIn("QueryControllerInstancesAsync", service)
        self.assertIn("ParseControllerInstances", service)
        self.assertIn("BuildControllerQueryArguments", service)
        self.assertIn("DiscoverControllerHosts", service)
        self.assertIn(
            "IIQWORKS_TOOLBOX_CONTROLLER_MANAGER_WORKSPACE",
            service,
        )
        self.assertNotIn('FileName = "arp.exe"', service)
        self.assertNotIn("NetworkInterface", service)
        self.assertIn("ClearSecret()", service)
        self.assertIn("defaultStorage", service)
        self.assertNotIn("startInfo.Arguments", service)
        self.assertIn('"设备概览"', panel)
        self.assertIn('"诊断报告"', panel)
        self.assertIn('"功能与风险"', panel)
        self.assertIn("连接信息只保留在当前窗口内", panel)
        self.assertIn('"查看全部实例"', panel)
        self.assertIn('"创建并下载报告"', panel)
        self.assertIn('"禁止裸操作"', panel)
        self.assertIn("DiscoverDevices", panel)
        self.assertIn("addressBox.DroppedDown", panel)
        self.assertIn("controllerInstanceBox.DroppedDown", panel)
        self.assertIn("LoadUsersAsync", panel)
        self.assertIn("usernameBox.DroppedDown", panel)
        self.assertIn("EnsureDependencyAvailable", panel)
        self.assertIn("currentStatus.Found", panel)
        self.assertIn("status.ProductVersion", panel)
        self.assertIn(
            "未安装 KUKA.DeviceManager：连接、诊断和报告功能均不可用。",
            panel,
        )
        self.assertIn("new DeviceManagerPanel", main_form)
        self.assertIn('"设备诊断"', main_form)
        self.assertIn("ShowDeviceManagerPage", main_form)
        self.assertIn('"device-manager-page"', program)
        self.assertIn('"device-reports-page"', program)
        self.assertIn('"device-capabilities-page"', program)

    def _run_device_hosts(
        self,
        connections: list[dict[str, object]],
    ) -> subprocess.CompletedProcess[str]:
        workspace = self.temp_dir / "ControllerManager" / "Workspace.json"
        workspace.parent.mkdir(parents=True, exist_ok=True)
        workspace.write_text(
            json.dumps(
                {
                    "LogLevel": "Information",
                    "Connections": connections,
                }
            ),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment[
            "IIQWORKS_TOOLBOX_CONTROLLER_MANAGER_WORKSPACE"
        ] = str(workspace)
        return subprocess.run(
            [str(self.exe), "--device-hosts"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=5,
            env=environment,
        )

    def _run_device_hosts_from_workspace(
        self,
        workspace: Path,
    ) -> subprocess.CompletedProcess[str]:
        environment = os.environ.copy()
        environment[
            "IIQWORKS_TOOLBOX_CONTROLLER_MANAGER_WORKSPACE"
        ] = str(workspace)
        return subprocess.run(
            [str(self.exe), "--device-hosts"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=5,
            env=environment,
        )

    def _run_device_controller_fixture(
        self,
        *,
        display_address: str,
        cli_address: str,
        fixture_name: str = "controllers-show-sanitized.txt",
    ) -> subprocess.CompletedProcess[str]:
        fixture = (
            REPO_ROOT
            / "tests"
            / "fixtures"
            / "kdmc"
            / fixture_name
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_KDMC_PATH"] = str(
            self.temp_dir / "must-not-run" / "kdmc.exe"
        )
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(
            self.temp_dir / "must-not-log"
        )
        return subprocess.run(
            [
                str(self.exe),
                "--device-controller-fixture",
                str(fixture),
                "--device-host-display",
                display_address,
                "--device-host-cli",
                cli_address,
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=5,
            env=environment,
        )

    def _run_device_user_fixture(
        self,
        *,
        display_address: str,
        cli_address: str,
    ) -> subprocess.CompletedProcess[str]:
        controller_fixture = (
            REPO_ROOT
            / "tests"
            / "fixtures"
            / "kdmc"
            / "controllers-show-sanitized.txt"
        )
        user_fixture = (
            REPO_ROOT
            / "tests"
            / "fixtures"
            / "kdmc"
            / "users-show-sanitized.txt"
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_KDMC_PATH"] = str(
            self.temp_dir / "must-not-run" / "kdmc.exe"
        )
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(
            self.temp_dir / "must-not-log"
        )
        return subprocess.run(
            [
                str(self.exe),
                "--device-controller-fixture",
                str(controller_fixture),
                "--device-user-fixture",
                str(user_fixture),
                "--device-host-display",
                display_address,
                "--device-host-cli",
                cli_address,
                "--device-instance-identifier",
                "BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB",
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=5,
            env=environment,
        )

    def _compile_device_auth_transport_fixtures(
        self,
    ) -> tuple[Path, Path]:
        compiler_candidates = [
            Path(os.environ.get("WINDIR", r"C:\Windows"))
            / "Microsoft.NET"
            / "Framework64"
            / "v4.0.30319"
            / "csc.exe",
            Path(
                r"C:\Program Files\Microsoft Visual Studio\2022"
                r"\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
            ),
        ]
        compiler = next(
            (candidate for candidate in compiler_candidates if candidate.is_file()),
            None,
        )
        if compiler is None:
            self.skipTest("C# compiler is unavailable for process transport test")

        fixture_root = self.temp_dir / "device-auth-transport"
        fixture_root.mkdir(parents=True)
        fake_source = fixture_root / "FakeKdmc.cs"
        fake_exe = fixture_root / "kdmc.exe"
        fake_source.write_text(
            r'''
using System;
using System.IO;

internal static class FakeKdmc
{
    private static bool Has(string[] args, string expected)
    {
        foreach (var value in args)
        {
            if (string.Equals(value, expected, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static int Main(string[] args)
    {
        var isAuthentication = Has(args, "-getrealtimeinstance");
        var isUsers = Has(args, "-users") && Has(args, "-show");
        var capture = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_CAPTURE");
        File.AppendAllText(
            capture,
            isAuthentication ? "authentication\n" :
                isUsers ? "users\n" : "unknown\n");

        var secret = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_SECRET") ?? string.Empty;
        var validTransport = args.Length == 6 &&
            Has(args, "-address=*") &&
            Has(args, "-username=fixture-user") &&
            Has(args, "-password=" + secret) &&
            Has(args, "-timeout=20");
        if (!validTransport)
        {
            Console.Error.WriteLine("argument transport mismatch");
            return 7;
        }

        var mode = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_MODE") ?? string.Empty;
        if (isAuthentication)
        {
            if (mode == "invalid")
            {
                Console.Error.WriteLine(
                    "Message: No valid authentication credentials provided");
                return 1;
            }
            if (mode == "throttled")
            {
                Console.Error.WriteLine(
                    "Too many failed login attempts. Login access will resume in 30 seconds.");
                return 1;
            }
            if (mode == "unreachable")
            {
                Console.Error.WriteLine("Connection refused");
                return 1;
            }
            Console.WriteLine("AUTHENTICATION OK");
            return 0;
        }
        if (isUsers)
        {
            if (mode == "user-denied")
            {
                Console.Error.WriteLine("Permission denied");
                return 1;
            }
            Console.WriteLine("USER: SYNTHETIC_ALPHA");
            Console.WriteLine("USER: synthetic_beta");
            return 0;
        }
        return 8;
    }
}
'''.strip(),
            encoding="utf-8",
        )

        harness_source = fixture_root / "DeviceAuthHarness.cs"
        harness_exe = fixture_root / "DeviceAuthHarness.exe"
        harness_source.write_text(
            r'''
using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;

internal static class DeviceAuthHarness
{
    private const BindingFlags InstanceFlags =
        BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Set(object target, string name, object value)
    {
        target.GetType().GetProperty(name, InstanceFlags)
            .SetValue(target, value, null);
    }

    private static object Get(object target, string name)
    {
        return target.GetType().GetProperty(name, InstanceFlags)
            .GetValue(target, null);
    }

    private static int Main(string[] args)
    {
        Environment.SetEnvironmentVariable(
            "IIQWORKS_TOOLBOX_KDMC_PATH", args[1]);
        var assembly = Assembly.LoadFrom(args[0]);
        var serviceType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerService", true);
        var hostType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerHost", true);
        var instanceType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerControllerInstance", true);
        var connectionType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerConnection", true);

        var service = Activator.CreateInstance(serviceType, true);
        var host = Activator.CreateInstance(hostType, true);
        Set(host, "DisplayAddress", "localhost:5018");
        Set(host, "CliAddress", "*");
        Set(host, "IsLocal", true);
        var instance = Activator.CreateInstance(instanceType, true);
        Set(instance, "Host", host);
        Set(instance, "DisplayName", "Synthetic Instance");
        Set(instance, "Identifier", "SYNTHETIC-INSTANCE");
        Set(instance, "State", "Running");
        var connection = Activator.CreateInstance(connectionType, true);
        Set(connection, "Address", "*");
        Set(connection, "Username", "fixture-user");
        Set(
            connection,
            "Password",
            Environment.GetEnvironmentVariable("FAKE_KDMC_SECRET"));

        var method = serviceType.GetMethod(
            "QueryInstanceUsersAsync",
            InstanceFlags,
            null,
            new Type[] { instanceType, connectionType },
            null);
        var task = (Task)method.Invoke(
            service,
            new object[] { instance, connection });
        task.GetAwaiter().GetResult();
        var result = task.GetType().GetProperty("Result")
            .GetValue(task, null);
        var users = (ICollection)Get(result, "Users");

        Console.WriteLine("Success=" + Get(result, "Success"));
        Console.WriteLine(
            "AuthenticationSucceeded=" +
            Get(result, "AuthenticationSucceeded"));
        Console.WriteLine(
            "UserListSucceeded=" + Get(result, "UserListSucceeded"));
        Console.WriteLine("Failure=" + Get(result, "Failure"));
        Console.WriteLine("UserCount=" + users.Count);
        Console.WriteLine(
            "SecretCleared=" + (Get(connection, "Password") == null));
        return 0;
    }
}
'''.strip(),
            encoding="utf-8",
        )

        for source, output in (
            (fake_source, fake_exe),
            (harness_source, harness_exe),
        ):
            compiled = subprocess.run(
                [
                    str(compiler),
                    "/nologo",
                    "/target:exe",
                    f"/out:{output}",
                    str(source),
                ],
                text=True,
                encoding="utf-8",
                capture_output=True,
                check=False,
                timeout=30,
            )
            self.assertEqual(
                compiled.returncode,
                0,
                compiled.stdout + compiled.stderr,
            )
            self.assertTrue(output.is_file())
        return fake_exe, harness_exe

    def _compile_device_report_transport_fixtures(
        self,
    ) -> tuple[Path, Path]:
        compiler_candidates = [
            Path(os.environ.get("WINDIR", r"C:\Windows"))
            / "Microsoft.NET"
            / "Framework64"
            / "v4.0.30319"
            / "csc.exe",
            Path(
                r"C:\Program Files\Microsoft Visual Studio\2022"
                r"\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
            ),
        ]
        compiler = next(
            (candidate for candidate in compiler_candidates if candidate.is_file()),
            None,
        )
        if compiler is None:
            self.skipTest("C# compiler is unavailable for report transport test")

        fixture_root = self.temp_dir / "device-report-transport"
        fixture_root.mkdir(parents=True)
        fake_source = fixture_root / "FakeKdmc.cs"
        fake_exe = fixture_root / "kdmc.exe"
        fake_source.write_text(
            r'''
using System;
using System.IO;

internal static class FakeKdmc
{
    private static bool Has(string[] args, string expected)
    {
        foreach (var value in args)
        {
            if (string.Equals(value, expected, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasBareReportOption(string[] args)
    {
        var names = new[]
        {
            "-storageid",
            "-target_instances",
            "-instance_identifiers",
            "-with_perf_logs",
            "-with_dumps",
            "-reports",
            "-download",
            "-address",
            "-username",
            "-password",
            "-timeout",
        };
        foreach (var name in names)
        {
            if (Has(args, name))
            {
                return true;
            }
        }
        return false;
    }

    private static int Main(string[] args)
    {
        var isShow = Has(args, "-showreportscommand");
        var isCreate = Has(args, "-createreportcommand");
        var isDownload = Has(args, "-downloadreportscommand");
        var operation = isShow ? "show" :
            isCreate ? "create" :
            isDownload ? "download" : "unknown";
        File.AppendAllText(
            Environment.GetEnvironmentVariable("FAKE_KDMC_CAPTURE"),
            operation + "\n");

        var secret = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_SECRET") ?? string.Empty;
        var destination = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_DESTINATION") ?? string.Empty;
        var reports = Environment.GetEnvironmentVariable(
            "FAKE_KDMC_REPORTS") ?? string.Empty;
        var common = Has(args, "-reporting") &&
            Has(args, "-address=*") &&
            Has(args, "-username=fixture-user") &&
            Has(args, "-password=" + secret) &&
            !HasBareReportOption(args);
        var valid = false;
        if (isShow)
        {
            valid = args.Length == 6 && common &&
                Has(args, "-timeout=45");
        }
        else if (isCreate)
        {
            valid = args.Length == 11 && common &&
                Has(args, "-storageid=KUKA-DATA") &&
                Has(
                    args,
                    "-target_instances=" +
                    "SYNTHETIC-INSTANCE;SECOND-INSTANCE") &&
                Has(args, "-with_perf_logs=true") &&
                Has(args, "-with_dumps=true") &&
                Has(args, "-download=" + destination) &&
                Has(args, "-timeout=600");
        }
        else if (isDownload)
        {
            valid = args.Length == 8 && common &&
                Has(args, "-reports=" + reports) &&
                Has(args, "-download=" + destination) &&
                Has(args, "-timeout=300");
        }

        if (!valid)
        {
            Console.Error.WriteLine("report argument transport mismatch");
            return 7;
        }
        Console.WriteLine(operation + " ok");
        return 0;
    }
}
'''.strip(),
            encoding="utf-8",
        )

        harness_source = fixture_root / "DeviceReportHarness.cs"
        harness_exe = fixture_root / "DeviceReportHarness.exe"
        harness_source.write_text(
            r'''
using System;
using System.Reflection;
using System.Threading.Tasks;

internal static class DeviceReportHarness
{
    private const BindingFlags InstanceFlags =
        BindingFlags.Instance | BindingFlags.NonPublic;

    private static void Set(object target, string name, object value)
    {
        target.GetType().GetProperty(name, InstanceFlags)
            .SetValue(target, value, null);
    }

    private static object Get(object target, string name)
    {
        return target.GetType().GetProperty(name, InstanceFlags)
            .GetValue(target, null);
    }

    private static object Invoke(
        object service,
        string name,
        Type argumentType,
        object argument)
    {
        var method = service.GetType().GetMethod(
            name,
            InstanceFlags,
            null,
            new Type[] { argumentType },
            null);
        var task = (Task)method.Invoke(service, new object[] { argument });
        task.GetAwaiter().GetResult();
        return task.GetType().GetProperty("Result")
            .GetValue(task, null);
    }

    private static int Main(string[] args)
    {
        Environment.SetEnvironmentVariable(
            "IIQWORKS_TOOLBOX_KDMC_PATH", args[1]);
        var assembly = Assembly.LoadFrom(args[0]);
        var serviceType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerService", true);
        var connectionType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerConnection", true);
        var requestType = assembly.GetType(
            "IiqWorksToolbox.DeviceManagerReportRequest", true);
        var service = Activator.CreateInstance(serviceType, true);
        var connection = Activator.CreateInstance(connectionType, true);
        Set(connection, "Address", "*");
        Set(connection, "Username", "fixture-user");
        Set(
            connection,
            "Password",
            Environment.GetEnvironmentVariable("FAKE_KDMC_SECRET"));

        var request = Activator.CreateInstance(requestType, true);
        Set(request, "Connection", connection);
        Set(request, "StorageId", "KUKA-DATA");
        Set(
            request,
            "InstanceIdentifiers",
            "SYNTHETIC-INSTANCE;SECOND-INSTANCE");
        Set(
            request,
            "ReportNames",
            Environment.GetEnvironmentVariable("FAKE_KDMC_REPORTS"));
        Set(
            request,
            "Destination",
            Environment.GetEnvironmentVariable("FAKE_KDMC_DESTINATION"));
        Set(request, "IncludePerformanceLogs", true);
        Set(request, "IncludeDumps", true);

        var show = Invoke(
            service,
            "ShowReportsAsync",
            connectionType,
            connection);
        var create = Invoke(
            service,
            "CreateReportAsync",
            requestType,
            request);
        var download = Invoke(
            service,
            "DownloadReportsAsync",
            requestType,
            request);

        var invalidRequest = Activator.CreateInstance(requestType, true);
        Set(invalidRequest, "Connection", connection);
        Set(invalidRequest, "StorageId", "   ");
        Set(
            invalidRequest,
            "InstanceIdentifiers",
            "SYNTHETIC-INSTANCE;SECOND-INSTANCE");
        Set(invalidRequest, "Destination", "ignored");
        var invalid = Invoke(
            service,
            "CreateReportAsync",
            requestType,
            invalidRequest);

        Console.WriteLine("ShowSuccess=" + Get(show, "Success"));
        Console.WriteLine("CreateSuccess=" + Get(create, "Success"));
        Console.WriteLine("DownloadSuccess=" + Get(download, "Success"));
        Console.WriteLine("BlankStorageSuccess=" + Get(invalid, "Success"));
        Console.WriteLine("BlankStorageExitCode=" + Get(invalid, "ExitCode"));
        return 0;
    }
}
'''.strip(),
            encoding="utf-8",
        )

        for source, output in (
            (fake_source, fake_exe),
            (harness_source, harness_exe),
        ):
            compiled = subprocess.run(
                [
                    str(compiler),
                    "/nologo",
                    "/target:exe",
                    f"/out:{output}",
                    str(source),
                ],
                text=True,
                encoding="utf-8",
                capture_output=True,
                check=False,
                timeout=30,
            )
            self.assertEqual(
                compiled.returncode,
                0,
                compiled.stdout + compiled.stderr,
            )
            self.assertTrue(output.is_file())
        return fake_exe, harness_exe

    def _assert_local_device_host_fallback(
        self,
        result: subprocess.CompletedProcess[str],
    ) -> None:
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload["hosts"],
            [
                {
                    "displayAddress": "localhost:5018",
                    "cliAddress": "*",
                    "isLocal": True,
                }
            ],
        )

    def test_device_hosts_use_official_workspace_and_local_cli_mapping(
        self,
    ) -> None:
        result = self._run_device_hosts(
            [
                {
                    "Address": "192.0.2.10",
                    "Port": 5018,
                    "IsFavorite": True,
                },
                {
                    "Address": "192.0.2.10",
                    "Port": 5018,
                    "IsFavorite": False,
                },
                {
                    "Address": "controller-a.example.invalid",
                    "Port": 5019,
                    "IsFavorite": False,
                },
                {
                    "Address": "127.0.0.1",
                    "Port": 5018,
                    "IsFavorite": False,
                },
            ]
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload["hosts"],
            [
                {
                    "displayAddress": "localhost:5018",
                    "cliAddress": "*",
                    "isLocal": True,
                },
                {
                    "displayAddress": "192.0.2.10:5018",
                    "cliAddress": "192.0.2.10:5018",
                    "isLocal": False,
                },
                {
                    "displayAddress": "controller-a.example.invalid:5019",
                    "cliAddress": "controller-a.example.invalid:5019",
                    "isLocal": False,
                },
            ],
        )

    def test_device_hosts_exclude_invalid_network_candidates(
        self,
    ) -> None:
        result = self._run_device_hosts(
            [
                {"Address": "", "Port": 5018},
                {"Address": "0.0.0.0", "Port": 5018},
                {"Address": "169.254.20.30", "Port": 5018},
                {"Address": "224.0.0.1", "Port": 5018},
                {"Address": "255.255.255.255", "Port": 5018},
                {"Address": "192.0.2.255", "Port": 5018},
                {"Address": "not a host", "Port": 5018},
                {"Address": "198.51.100.25", "Port": 0},
                {"Address": "198.51.100.25", "Port": 65536},
                {"Address": "198.51.100.25", "Port": 5018},
            ]
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload["hosts"],
            [
                {
                    "displayAddress": "localhost:5018",
                    "cliAddress": "*",
                    "isLocal": True,
                },
                {
                    "displayAddress": "198.51.100.25:5018",
                    "cliAddress": "198.51.100.25:5018",
                    "isLocal": False,
                },
            ],
        )

    def test_device_hosts_fall_back_to_local_when_workspace_is_missing(
        self,
    ) -> None:
        result = self._run_device_hosts_from_workspace(
            self.temp_dir / "missing" / "Workspace.json"
        )
        self._assert_local_device_host_fallback(result)

    def test_device_hosts_fall_back_to_local_when_workspace_is_corrupt(
        self,
    ) -> None:
        workspace = self.temp_dir / "corrupt" / "Workspace.json"
        workspace.parent.mkdir(parents=True)
        workspace.write_text(
            '{"Connections": [{"Address": "192.0.2.10"}',
            encoding="utf-8",
        )
        result = self._run_device_hosts_from_workspace(workspace)
        self._assert_local_device_host_fallback(result)

    def test_device_controller_query_arguments_use_combined_options(
        self,
    ) -> None:
        cases = [
            (
                "localhost:5018",
                "*",
                [
                    "-controllers",
                    "-show",
                    "-address=*",
                    "-timeout=20",
                ],
            ),
            (
                "controller-a.example.invalid:5019",
                "controller-a.example.invalid:5019",
                [
                    "-controllers",
                    "-show",
                    "-address=controller-a.example.invalid:5019",
                    "-timeout=20",
                ],
            ),
        ]
        for display_address, cli_address, expected in cases:
            with self.subTest(cli_address=cli_address):
                result = self._run_device_controller_fixture(
                    display_address=display_address,
                    cli_address=cli_address,
                )
                self.assertEqual(result.returncode, 0, result.stderr)
                arguments = json.loads(result.stdout)["queryArguments"]
                self.assertEqual(arguments, expected)
                self.assertNotIn("-address", arguments)
                self.assertNotIn("-timeout", arguments)
                self.assertNotIn("-format", arguments)
                self.assertNotIn("human", arguments)
                self.assertNotIn("-getrealtimeinstance", arguments)

    def test_device_selected_instance_user_query_uses_combined_options(
        self,
    ) -> None:
        result = self._run_device_user_fixture(
            display_address="controller-a.example.invalid:5019",
            cli_address="controller-a.example.invalid:5019",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["selectedInstanceBoundToHost"])
        arguments = payload["userQueryArguments"]
        self.assertEqual(
            arguments,
            [
                "-users",
                "-show",
                "-address=controller-a.example.invalid:5019",
                "-timeout=20",
            ],
        )
        for forbidden in (
            "-address",
            "-timeout",
            "-name",
            "-username",
            "-password",
            "-instance",
            "BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB",
            "192.0.2.30",
        ):
            self.assertNotIn(forbidden, arguments)
        self.assertEqual(payload["authenticatedQueryArgumentCount"], 6)
        self.assertEqual(payload["authenticationProbeArgumentCount"], 6)
        self.assertTrue(payload["authenticationProbeCredentialsCombined"])
        self.assertTrue(payload["authenticationProbeUsesRealtime"])
        self.assertTrue(
            payload["authenticationProbeSelectedHostEnforced"]
        )
        self.assertTrue(payload["credentialOptionsCombined"])
        self.assertTrue(payload["selectedHostEnforced"])
        self.assertTrue(payload["secretClearedAfterProbe"])
        self.assertFalse((self.temp_dir / "must-not-log").exists())

    def test_device_authentication_process_transport_and_failure_split(
        self,
    ) -> None:
        fake_kdmc, harness = self._compile_device_auth_transport_fixtures()
        synthetic_secret = ' leading "密码 空格" and slash\\ '
        cases = [
            (
                "success",
                True,
                True,
                "None",
                2,
                ["authentication", "users"],
            ),
            (
                "user-denied",
                True,
                False,
                "PermissionDenied",
                0,
                ["authentication", "users"],
            ),
            (
                "invalid",
                False,
                False,
                "InvalidCredentials",
                0,
                ["authentication"],
            ),
            (
                "throttled",
                False,
                False,
                "Throttled",
                0,
                ["authentication"],
            ),
            (
                "unreachable",
                False,
                False,
                "Unreachable",
                0,
                ["authentication"],
            ),
        ]
        for (
            mode,
            authentication_succeeded,
            user_list_succeeded,
            failure,
            user_count,
            expected_invocations,
        ) in cases:
            with self.subTest(mode=mode):
                capture = self.temp_dir / f"kdmc-{mode}.calls"
                audit_root = self.temp_dir / f"audit-{mode}"
                environment = os.environ.copy()
                environment["FAKE_KDMC_MODE"] = mode
                environment["FAKE_KDMC_SECRET"] = synthetic_secret
                environment["FAKE_KDMC_CAPTURE"] = str(capture)
                environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(audit_root)
                result = subprocess.run(
                    [str(harness), str(self.exe), str(fake_kdmc)],
                    text=True,
                    encoding="utf-8",
                    capture_output=True,
                    check=False,
                    timeout=15,
                    env=environment,
                )
                self.assertEqual(result.returncode, 0, result.stderr)
                values = dict(
                    line.split("=", 1)
                    for line in result.stdout.splitlines()
                    if "=" in line
                )
                self.assertEqual(
                    values["AuthenticationSucceeded"].lower(),
                    str(authentication_succeeded).lower(),
                )
                self.assertEqual(
                    values["Success"].lower(),
                    str(authentication_succeeded).lower(),
                )
                self.assertEqual(
                    values["UserListSucceeded"].lower(),
                    str(user_list_succeeded).lower(),
                )
                self.assertEqual(values["Failure"], failure)
                self.assertEqual(int(values["UserCount"]), user_count)
                self.assertEqual(values["SecretCleared"].lower(), "true")
                self.assertEqual(
                    capture.read_text(encoding="utf-8").splitlines(),
                    expected_invocations,
                )
                combined_output = result.stdout + result.stderr
                self.assertNotIn(synthetic_secret, combined_output)
                audit_text = "\n".join(
                    path.read_text(encoding="utf-8")
                    for path in audit_root.rglob("*")
                    if path.is_file()
                )
                self.assertNotIn(synthetic_secret, audit_text)

    def test_device_report_process_transport_uses_combined_options(
        self,
    ) -> None:
        fake_kdmc, harness = self._compile_device_report_transport_fixtures()
        synthetic_secret = ' report "secret with spaces" slash\\ '
        destination = str(self.temp_dir / "diagnostic output" / "报告")
        report_names = "Report One.zip;诊断二.zip"
        capture = self.temp_dir / "kdmc-report.calls"
        audit_root = self.temp_dir / "report-audit"
        environment = os.environ.copy()
        environment["FAKE_KDMC_SECRET"] = synthetic_secret
        environment["FAKE_KDMC_DESTINATION"] = destination
        environment["FAKE_KDMC_REPORTS"] = report_names
        environment["FAKE_KDMC_CAPTURE"] = str(capture)
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(audit_root)

        result = subprocess.run(
            [str(harness), str(self.exe), str(fake_kdmc)],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=15,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        values = dict(
            line.split("=", 1)
            for line in result.stdout.splitlines()
            if "=" in line
        )
        self.assertEqual(values["ShowSuccess"].lower(), "true")
        self.assertEqual(values["CreateSuccess"].lower(), "true")
        self.assertEqual(values["DownloadSuccess"].lower(), "true")
        self.assertEqual(values["BlankStorageSuccess"].lower(), "false")
        self.assertEqual(values["BlankStorageExitCode"], "-1")
        self.assertEqual(
            capture.read_text(encoding="utf-8").splitlines(),
            ["show", "create", "download"],
        )
        combined_output = result.stdout + result.stderr
        self.assertNotIn(synthetic_secret, combined_output)
        self.assertNotIn(report_names, combined_output)
        self.assertNotIn(destination, combined_output)
        audit_text = "\n".join(
            path.read_text(encoding="utf-8")
            for path in audit_root.rglob("*")
            if path.is_file()
        )
        self.assertNotIn(synthetic_secret, audit_text)
        self.assertNotIn(report_names, audit_text)
        self.assertNotIn(destination, audit_text)

    def test_device_user_fixture_parses_and_binds_sanitized_users(
        self,
    ) -> None:
        fixture = (
            REPO_ROOT
            / "tests"
            / "fixtures"
            / "kdmc"
            / "users-show-sanitized.txt"
        )
        before = fixture.read_bytes()
        result = self._run_device_user_fixture(
            display_address="localhost:5018",
            cli_address="*",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(fixture.read_bytes(), before)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["allUsersBoundToSelectedInstance"])
        self.assertEqual(
            payload["users"],
            [
                "Operator@example.invalid",
                "SYNTHETIC_ALPHA",
                "synthetic_beta",
                "维护工程师甲",
            ],
        )
        serialized = result.stdout.lower()
        self.assertNotIn("<unknown>", serialized)
        self.assertNotIn("rawoutput", serialized)
        self.assertNotIn("password", serialized)

    def test_device_selection_state_clears_and_rejects_stale_objects(
        self,
    ) -> None:
        result = subprocess.run(
            [str(self.exe), "--self-test-device-selection-state"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=5,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(
            payload,
            {
                "selectedFirstInstance": True,
                "selectedFirstUser": True,
                "passwordEnabledBeforeHostChange": True,
                "downstreamClearedOnHostChange": True,
                "staleInstanceRejected": True,
                "selectedSecondInstance": True,
                "staleUserRejected": True,
                "selectedSecondUser": True,
                "passwordEnabledAfterExplicitUserSelection": True,
            },
        )

    def test_device_ui_accepts_known_username_before_authenticated_query(
        self,
    ) -> None:
        panel = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "DeviceManagerPanel.cs"
        ).read_text(encoding="utf-8")
        service = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "DeviceManagerService.cs"
        ).read_text(encoding="utf-8")
        self.assertIn("controllerInstanceBox", panel)
        self.assertIn("ControllerInstanceChoice", panel)
        self.assertIn("BuildControllerChoiceLabel", panel)
        self.assertIn("NewSelectionCombo()", panel)
        self.assertIn("NewUsernameCombo()", panel)
        self.assertIn("ComboBoxStyle.DropDownList", panel)
        self.assertIn("ComboBoxStyle.DropDown", panel)
        self.assertIn("ClearInstancesAndDownstream", panel)
        self.assertIn("ClearUsersAndSecret", panel)
        self.assertIn(
            "QueryInstanceUsersAsync(\n                    requestedInstance,\n"
            "                    connection)",
            panel,
        )
        self.assertIn("selectionState.IsCurrentHost", panel)
        self.assertIn("selectionState.IsCurrentInstance", panel)
        self.assertIn("controllerInstanceBox.SelectedIndex = -1", panel)
        self.assertIn("usernameBox.SelectedIndex = -1", panel)
        self.assertIn(
            "passwordBox.Enabled = interactive && hasUsername",
            panel,
        )
        self.assertIn("loadUsersButton.Enabled = interactive && hasPassword", panel)
        for group_username in (
            "operator",
            "user",
            "expert",
            "safety-maintenance-technician",
            "administrator",
            "it-configurator",
            "identity-manager",
        ):
            self.assertIn(f'"{group_username}"', panel)
        self.assertNotIn('usernameBox.Items.Add("Administrator")', panel)
        self.assertNotIn('usernameBox.Items.Add("Operator")', panel)
        self.assertIn("组账号使用精确小写名", panel)
        self.assertIn("不要填写中文角色名或 Cockpit 在线账号", panel)
        self.assertIn('NewButton("验证登录", false)', panel)
        self.assertIn("result.AuthenticationSucceeded", panel)
        self.assertIn("result.UserListSucceeded", panel)
        self.assertIn("DeviceManagerAuthenticationFailure.Throttled", panel)
        self.assertIn("不能据此断定密码错误", panel)
        self.assertNotIn("用户名或密码未通过验证", panel)
        self.assertIn("selectionState.SelectUser(authenticatedUser)", panel)
        self.assertIn("connection.ClearSecret();", panel)
        self.assertIn("reportInstanceBox.ReadOnly = true", panel)
        self.assertIn("overviewOutput.Text", panel.split(
            "private void ClearInstancesAndDownstream()",
            1,
        )[1].split("private void ClearUsersAndSecret()", 1)[0])
        self.assertNotIn("QueryUsersAsync", panel)
        self.assertNotIn("ParseUserNames", panel)
        self.assertNotIn("NewEditableCombo(", panel)
        self.assertIn("DeviceManagerInstanceUser", service)
        self.assertIn("DeviceManagerUserQueryResult", service)
        self.assertIn("DeviceManagerAuthenticationFailure", service)
        self.assertIn("BuildAuthenticationProbeArguments", service)
        self.assertIn("ClassifyAuthenticationFailure", service)
        self.assertIn('"-getrealtimeinstance"', service)
        self.assertIn('"authenticate-instance"', service)
        self.assertIn('"read-authenticated-instance-users"', service)
        self.assertIn("AuthenticationSucceeded = true", service)
        self.assertIn("UserListSucceeded = userCommand.Success", service)
        self.assertNotIn("internal string Output", service.split(
            "internal sealed class DeviceManagerUserQueryResult",
            1,
        )[1].split("internal sealed class DeviceManagerSelectionState", 1)[0])
        clear_users = panel.split(
            "private void ClearUsersAndSecret()",
            1,
        )[1].split("private void PopulateUsernameCandidates(", 1)[0]
        self.assertIn("passwordBox.Clear();", clear_users)

        authenticated_builder = service.split(
            "BuildAuthenticatedUserQueryArguments(",
            1,
        )[1].split("ParseControllerInstances", 1)[0]
        self.assertIn('"-username=" + connection.Username.Trim()', authenticated_builder)
        self.assertIn('"-password=" + connection.Password', authenticated_builder)
        self.assertIn('"-address=" + NormalizeControllerCliAddress(instance.Host)', authenticated_builder)

    def test_device_selection_ui_renders_offscreen(self) -> None:
        screenshot = self.temp_dir / "device-selection.png"
        fake_kdmc = self.temp_dir / "fake-device-manager" / "kdmc.exe"
        fake_kdmc.parent.mkdir(parents=True)
        fake_kdmc.write_bytes(b"not-executed")
        fake_kdmc_before = fake_kdmc.read_bytes()
        workspace = self.temp_dir / "ControllerManager" / "Workspace.json"
        workspace.parent.mkdir(parents=True)
        workspace.write_text(
            json.dumps(
                {
                    "Connections": [
                        {
                            "Address": "controller.example.invalid",
                            "Port": 5019,
                        }
                    ]
                }
            ),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_KDMC_PATH"] = str(fake_kdmc)
        environment[
            "IIQWORKS_TOOLBOX_CONTROLLER_MANAGER_WORKSPACE"
        ] = str(workspace)
        environment["IIQWORKS_TOOLBOX_LOG_ROOT"] = str(
            self.temp_dir / "isolated-log"
        )
        result = subprocess.run(
            [
                str(self.exe),
                "--screenshot",
                str(screenshot),
                "--device-manager-page",
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            timeout=15,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(screenshot.is_file())
        self.assertGreater(screenshot.stat().st_size, 1000)
        self.assertEqual(fake_kdmc.read_bytes(), fake_kdmc_before)
        audit_text = "\n".join(
            path.read_text(encoding="utf-8")
            for path in (self.temp_dir / "isolated-log").rglob("*")
            if path.is_file()
        )
        self.assertNotIn("read-controller-instances", audit_text)
        self.assertNotIn("read-instance-users", audit_text)

    def test_device_controller_fixture_parses_wrapped_unicode_rows(
        self,
    ) -> None:
        fixture = (
            REPO_ROOT
            / "tests"
            / "fixtures"
            / "kdmc"
            / "controllers-show-sanitized.txt"
        )
        before = fixture.read_bytes()
        result = self._run_device_controller_fixture(
            display_address="controller-a.example.invalid:5019",
            cli_address="controller-a.example.invalid:5019",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(fixture.read_bytes(), before)
        self.assertFalse((self.temp_dir / "must-not-log").exists())

        payload = json.loads(result.stdout)
        self.assertTrue(payload["sameHostBinding"])
        self.assertEqual(
            payload["controllers"],
            [
                {
                    "displayName": "Robot β",
                    "container": "VRC-A",
                    "identifier": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                    "state": "Stopped",
                    "ipAddress": "-",
                },
                {
                    "displayName": "无状态实例",
                    "container": "VRC-C",
                    "identifier": "cccccccc-cccc-cccc-cccc-cccccccccccc",
                    "state": "",
                    "ipAddress": "-",
                },
                {
                    "displayName": "焊装线一号机器人",
                    "container": "VRC-CONT-B",
                    "identifier": "BBBBBBBB-BBBB-BBBB-BBBB-BBBBBBBBBBBB",
                    "state": "Running",
                    "ipAddress": "-",
                },
            ],
        )
        serialized = result.stdout.lower()
        self.assertNotIn("rawoutput", serialized)
        self.assertNotIn("username", serialized)
        self.assertNotIn("password", serialized)

    def test_device_controller_fixture_accepts_ascii_table_borders(
        self,
    ) -> None:
        result = self._run_device_controller_fixture(
            display_address="localhost:5018",
            cli_address="*",
            fixture_name="controllers-show-ascii-sanitized.txt",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["sameHostBinding"])
        self.assertEqual(
            payload["controllers"],
            [
                {
                    "displayName": "ASCII Robot",
                    "container": "VRC-D",
                    "identifier": "dddddddd-dddd-dddd-dddd-dddddddddddd",
                    "state": "Running",
                    "ipAddress": "-",
                },
                {
                    "displayName": "未命名实例",
                    "container": "VRC-E",
                    "identifier": "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee",
                    "state": "Stopped",
                    "ipAddress": "-",
                },
            ],
        )

    def test_about_dialog_uses_theme_and_copy_buttons(
        self,
    ) -> None:
        about = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "AboutDialog.cs"
        ).read_text(encoding="utf-8")
        main_form = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "MainForm.cs"
        ).read_text(encoding="utf-8")
        project = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "IiqWorksToolbox.csproj"
        ).read_text(encoding="utf-8")
        self.assertNotIn("SupportName", about)
        self.assertIn(
            'SupportEmail = "chaoxu.liang@kuka.com"',
            about,
        )
        self.assertIn("FormBorderStyle.None", about)
        self.assertIn("ToolboxTheme.Accent", about)
        self.assertIn('"CopySupportEmailButton"', about)
        self.assertNotIn('"CopySupportNameButton"', about)
        self.assertNotIn('"CopyAllSupportButton"', about)
        self.assertIn("Clipboard.SetText(value)", about)
        self.assertNotIn('"SupportNameTextBox"', about)
        self.assertNotIn('"SupportEmailTextBox"', about)
        self.assertNotIn("CreateSelectableTextBox", about)
        self.assertIn("FileVersionInfo", about)
        self.assertIn("Assembly.GetExecutingAssembly()", about)
        self.assertNotIn("1.9.3.0", about)
        self.assertIn("new AboutDialog()", main_form)
        self.assertIn('Compile Include="AboutDialog.cs"', project)

    def test_desktop_ui_uses_shared_theme_and_system_icon_folder_actions(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        theme = (source_root / "ToolboxTheme.cs").read_text(
            encoding="utf-8"
        )
        main_form = (source_root / "MainForm.cs").read_text(
            encoding="utf-8"
        )
        license_panel = (source_root / "LicensePanel.cs").read_text(
            encoding="utf-8"
        )
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )

        self.assertIn("internal static class ToolboxTheme", theme)
        self.assertIn("ApplyButton", theme)
        self.assertIn("PaintGridActionButton", theme)
        self.assertIn("ToolboxButtonTone.Success", main_form)
        self.assertIn("ToolboxButtonTone.Success", license_panel)
        self.assertIn("PaintModeActionCell", license_panel)
        self.assertIn("HeaderText = string.Empty", main_form)
        self.assertGreaterEqual(main_form.count("Width = 46"), 2)
        self.assertIn(
            'HeaderCell.ToolTipText =\n                "打开配置文件所在目录"',
            main_form,
        )
        self.assertIn("ToolboxTheme.PaintFolderIcon", main_form)
        self.assertIn(
            'private const string SystemIconFontName = "Segoe MDL2 Assets"',
            theme,
        )
        self.assertIn("PaintSystemIcon", theme)
        self.assertIn('"\\uEC50"', theme)
        self.assertNotIn("new Pen(color, 1.7F)", theme)
        self.assertIn("ToolboxTheme.IconHover", main_form)
        self.assertNotIn("folderFill", main_form)
        self.assertIn('Compile Include="ToolboxTheme.cs"', project)

        repository_panel = (source_root / "RepositoryPanel.cs").read_text(
            encoding="utf-8"
        )
        path_panel = (source_root / "PathSettingsPanel.cs").read_text(
            encoding="utf-8"
        )
        self.assertNotIn("panel.Paint +=", repository_panel)
        self.assertNotIn("pathTable.Paint +=", path_panel)

        for panel_name in (
            "RepositoryPanel.cs",
            "OnlineRepositoryPanel.cs",
            "LicensePanel.cs",
            "PathSettingsPanel.cs",
        ):
            panel = (source_root / panel_name).read_text(
                encoding="utf-8"
            )
            self.assertIn("ToolboxTheme.CreateButton", panel)

    def test_optional_dependencies_gate_cockpit_and_device_features(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        models = (source_root / "ToolboxModels.cs").read_text(
            encoding="utf-8"
        )
        online = (source_root / "OnlineRepositoryPanel.cs").read_text(
            encoding="utf-8"
        )
        cockpit = (source_root / "CockpitRepository.cs").read_text(
            encoding="utf-8"
        )
        paths = (source_root / "PathSettingsPanel.cs").read_text(
            encoding="utf-8"
        )
        device = (source_root / "DeviceManagerPanel.cs").read_text(
            encoding="utf-8"
        )

        self.assertIn("get { return CockpitInstalled; }", models)
        self.assertNotIn("CockpitInstalled ||", models)
        self.assertIn("CockpitFeatureAvailable", online)
        self.assertIn("Cockpit 未安装", online)
        self.assertIn(
            "未安装 iiQWorks.Cockpit 1.4，在线目录、登录和批量下载功能不可用。",
            online,
        )
        self.assertIn("CockpitFeatureAvailable", cockpit)
        self.assertIn("未安装 iiQWorks.Cockpit 1.4", cockpit)
        self.assertIn("paths.CockpitInstalled", paths)
        self.assertIn("paths.CockpitProductVersion", paths)
        self.assertIn("currentStatus.Found", device)
        self.assertIn("未安装 KUKA.DeviceManager", device)

    def test_profile_management_ui_is_wired_to_real_crud_services(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        main_form = (source_root / "MainForm.cs").read_text(
            encoding="utf-8"
        )
        dialog = (source_root / "ProfileManagementDialog.cs").read_text(
            encoding="utf-8"
        )
        project = (source_root / "IiqWorksToolbox.csproj").read_text(
            encoding="utf-8"
        )

        self.assertIn('Compile Include="ProfileManagementDialog.cs"', project)
        self.assertIn("FormBorderStyle = FormBorderStyle.None", dialog)
        self.assertIn("ProfileManagementDialog.TryGetName", main_form)
        self.assertIn("ProfileManagementDialog.ConfirmDelete", main_form)
        self.assertIn("service.CreateProfile", main_form)
        self.assertIn("service.RenameProfile", main_form)
        self.assertIn("service.DeleteProfile", main_form)
        self.assertIn("createProfileButton.Click", main_form)
        self.assertIn("renameProfileButton.Click", main_form)
        self.assertIn("deleteProfileButton.Click", main_form)

    def test_license_parser_handles_real_key_shape_and_explicit_network_flag(
        self,
    ) -> None:
        result = self._run("--self-test-license-parser")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["productKeyCount"], 2)
        self.assertEqual(payload["activatedProductKeyCount"], 1)
        self.assertTrue(payload["keysSanitized"])
        self.assertTrue(payload["duplicateDiagnosis"])
        self.assertFalse(payload["networkServerEnabledWhenFalse"])
        self.assertTrue(payload["networkServerEnabledWhenTrue"])
        self.assertEqual(payload["modeWhenNetworkFalse"], "NodeLocked")
        self.assertEqual(payload["modeWhenNetworkTrue"], "NetworkServer")

    def test_cockpit_login_starts_hidden_service_then_opens_official_url(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "CockpitRepository.cs"
        ).read_text(encoding="utf-8")
        panel = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "OnlineRepositoryPanel.cs"
        ).read_text(encoding="utf-8")
        self.assertIn('"Kuka.Cockpit.Service.exe"', source)
        self.assertIn("UseShellExecute = true", source)
        self.assertIn("WindowStyle = ProcessWindowStyle.Hidden", source)
        self.assertIn(
            "IIQWORKS_TOOLBOX_DISABLE_COCKPIT_AUTOSTART",
            source,
        )
        self.assertIn('/Login/getLoginUrl', source)
        self.assertIn('IsTrustedKukaLoginUrl', source)
        self.assertIn('"start-service-and-open-official-login"', source)
        self.assertNotIn("https://my.kuka.com/login", source)
        self.assertNotIn("Kuka.Cockpit.exe", source)
        self.assertIn(
            "loginButton = NewButton(string.Empty, false);",
            panel,
        )
        self.assertIn("ToolboxIconKind.Login", panel)
        self.assertIn('"启动并登录"', panel)
        self.assertIn("await Task.Run(() =>", panel)

    def test_local_kop_writes_require_hidden_cockpit_service_readiness(
        self,
    ) -> None:
        source_root = REPO_ROOT / "src" / "IiqWorksToolbox"
        services = (source_root / "ToolboxServices.cs").read_text(
            encoding="utf-8"
        )
        cockpit = (source_root / "CockpitRepository.cs").read_text(
            encoding="utf-8"
        )
        bind_body = services.split(
            "internal OperationResult BindRepositoryPackageToProfile(",
            2,
        )[2].split(
            "internal OperationResult InstallKop(",
            1,
        )[0]
        install_body = services.split(
            "internal OperationResult InstallKop(",
            1,
        )[1].split(
            "internal OperationResult RemovePackageFromActiveProfile(",
            1,
        )[0]
        for operation_body in (bind_body, install_body):
            self.assertIn(
                "EnsureCockpitBackgroundService(",
                operation_body,
            )
            readiness = operation_body.index(
                "EnsureCockpitBackgroundService("
            )
            post = operation_body.index("PostCockpit(")
            self.assertLess(readiness, post)

        ensure_body = cockpit.split(
            "private bool EnsureCockpitBackgroundService(",
            1,
        )[1].split(
            "private bool TryReadCockpitLoginState(",
            1,
        )[0]
        self.assertIn("UseShellExecute = false", ensure_body)
        self.assertIn("CreateNoWindow = true", ensure_body)
        self.assertIn(
            "WindowStyle = ProcessWindowStyle.Hidden",
            ensure_body,
        )
        self.assertNotIn("Kuka.Cockpit.exe", ensure_body)

    def test_cockpit_service_readiness_probe_covers_all_outcomes_offline(
        self,
    ) -> None:
        program = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "Program.cs"
        ).read_text(encoding="utf-8")
        self.assertIn(
            'options.ContainsKey("self-test-cockpit-service-readiness")',
            program,
        )

        result = self._run(
            "--self-test-cockpit-service-readiness",
            timeout=15,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        expected_true = {
            "alreadyReadySucceeded",
            "timeoutRejected",
            "startFailureRejected",
            "hiddenServiceStart",
            "noCockpitUiStarted",
            "noPostBeforeReady",
            "success",
        }
        self.assertTrue(expected_true.issubset(payload), payload)
        self.assertTrue(
            all(payload[field] is True for field in expected_true),
            payload,
        )
        self.assertEqual(payload["realProcessStartCount"], 0)
        self.assertEqual(payload["realNetworkCallCount"], 0)

    def test_license_mode_cli_rejects_missing_one_time_authorization(
        self,
    ) -> None:
        engine_config = self.temp_dir / "Engine.config"
        original = b"""<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <appSettings>
    <add key="CredentialBasedLicensingEnabled" value="false" />
  </appSettings>
</configuration>
"""
        engine_config.write_bytes(original)
        result = self._run(
            "--set-license-mode",
            "credential",
            "--engine-config",
            str(engine_config),
        )
        self.assertEqual(result.returncode, 8, result.stderr)
        self.assertFalse(json.loads(result.stdout)["success"])
        self.assertEqual(engine_config.read_bytes(), original)

    def test_license_cache_preview_excludes_actual_license_store(self) -> None:
        license_root = self.temp_dir / "KUKA" / "License"
        app_license = license_root / "AppLicense"
        cache = license_root / "EBWebView"
        app_license.mkdir(parents=True)
        cache.mkdir(parents=True)
        (app_license / "real-license.txt").write_text(
            "must-not-be-listed",
            encoding="utf-8",
        )
        (cache / "Cache.bin").write_bytes(b"cache")
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LICENSE_CACHE_ROOTS"] = str(cache)
        result = subprocess.run(
            [
                str(self.exe),
                "--license-cache-preview",
                "--sim-root",
                str(self.sim_root),
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["count"], 1)
        self._assert_same_path(payload["items"][0]["path"], cache)
        self.assertNotIn("AppLicense", json.dumps(payload))

    def test_license_automation_rejects_wrong_password_and_audits(
        self,
    ) -> None:
        result = self._run_license_automation(
            {"Operation": "synchronize"},
            password="NOT_THE_PASSWORD",
        )

        self.assertEqual(result.returncode, 8, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        logs = list((self.temp_dir / "audit-logs").glob("*.jsonl"))
        self.assertEqual(len(logs), 1)
        audit_text = logs[0].read_text(encoding="utf-8")
        self.assertIn("automation-password", audit_text)
        self.assertNotIn("NOT_THE_PASSWORD", audit_text)

    def test_license_cache_zip_backup_reset_and_import_round_trip(
        self,
    ) -> None:
        cache_root = self.temp_dir / "License" / "EBWebView"
        session_file = cache_root / "Sessions" / "session.json"
        session_file.parent.mkdir(parents=True)
        session_file.write_text("original-session", encoding="utf-8")
        app_license = self.temp_dir / "License" / "AppLicense"
        app_license.write_text("real-license-must-remain", encoding="utf-8")
        archive_path = self.temp_dir / "license-cache-backup.zip"

        reset = self._run_license_automation(
            {
                "Operation": "reset-cache",
                "ArchivePath": str(archive_path),
            },
            cache_root=cache_root,
        )
        self.assertEqual(reset.returncode, 0, reset.stderr)
        reset_payload = json.loads(reset.stdout)
        self.assertTrue(reset_payload["success"])
        self.assertTrue(archive_path.is_file())
        self.assertFalse(cache_root.exists())
        self.assertEqual(
            app_license.read_text(encoding="utf-8"),
            "real-license-must-remain",
        )
        with zipfile.ZipFile(archive_path) as archive:
            self.assertIn("manifest.json", archive.namelist())
            self.assertTrue(
                any(
                    name.endswith("Sessions/session.json")
                    for name in archive.namelist()
                )
            )

        cache_root.mkdir(parents=True)
        (cache_root / "replacement.txt").write_text(
            "current-cache-before-import",
            encoding="utf-8",
        )
        imported = self._run_license_automation(
            {
                "Operation": "import-cache",
                "ArchivePath": str(archive_path),
            },
            cache_root=cache_root,
        )
        self.assertEqual(imported.returncode, 0, imported.stderr)
        imported_payload = json.loads(imported.stdout)
        self.assertTrue(imported_payload["success"])
        self.assertEqual(
            session_file.read_text(encoding="utf-8"),
            "original-session",
        )
        self.assertFalse((cache_root / "replacement.txt").exists())
        self.assertEqual(
            app_license.read_text(encoding="utf-8"),
            "real-license-must-remain",
        )
        rollback = Path(imported_payload["backupPath"])
        self.assertTrue(
            (rollback / "00-EBWebView" / "replacement.txt").is_file()
        )

    def test_license_cache_import_rejects_unsafe_manifest(self) -> None:
        cache_root = self.temp_dir / "License" / "EBWebView"
        cache_root.mkdir(parents=True)
        marker = cache_root / "untouched.txt"
        marker.write_text("safe-current-cache", encoding="utf-8")
        unsafe_zip = self.temp_dir / "unsafe-license-cache.zip"
        with zipfile.ZipFile(
            unsafe_zip,
            mode="w",
            compression=zipfile.ZIP_DEFLATED,
        ) as archive:
            archive.writestr(
                "manifest.json",
                json.dumps(
                    {
                        "Format": "IiqWorksToolbox.LicenseCache/1",
                        "CreatedUtc": "2026-07-30T00:00:00Z",
                        "Items": [
                            {
                                "RelativePath": "../Cockpit/EBWebView",
                                "ArchivePrefix": "cache/00/",
                            }
                        ],
                    }
                ),
            )
            archive.writestr("cache/00/session.txt", "untrusted")

        result = self._run_license_automation(
            {
                "Operation": "import-cache",
                "ArchivePath": str(unsafe_zip),
            },
            cache_root=cache_root,
        )
        self.assertEqual(result.returncode, 9, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertEqual(
            marker.read_text(encoding="utf-8"),
            "safe-current-cache",
        )

    def test_smoke_reports_profiles_without_writing(self) -> None:
        before = (self.sim_root / "AppConfig/1.3.0/app.config").read_bytes()
        result = self._run("--smoke")
        self.assertEqual(result.returncode, 0, result.stderr)
        status = json.loads(result.stdout)
        self.assertEqual(status["activeProfile"], "Alpha")
        self.assertEqual(status["profileCount"], 2)
        profiles = {
            profile["name"]: profile
            for profile in status["profiles"]
        }
        self._assert_same_path(
            profiles["Alpha"]["filePath"],
            self.sim_root / "OptionProfiles" / "Alpha.profile",
        )
        packages = {
            profile["name"]: profile["packages"]
            for profile in status["profiles"]
        }
        self.assertEqual(
            packages["Alpha"][0]["version"], "1.0.0.54"
        )
        after = (self.sim_root / "AppConfig/1.3.0/app.config").read_bytes()
        self.assertEqual(after, before)

    def test_smoke_reports_repository_versions_and_profile_references(
        self,
    ) -> None:
        result = self._run("--smoke")
        self.assertEqual(result.returncode, 0, result.stderr)
        status = json.loads(result.stdout)
        self.assertEqual(status["repositoryPackageCount"], 3)
        self._assert_same_path(
            status["repositoryRoot"],
            self.sim_root / ".software-repository",
        )
        packages = {
            (item["name"], item["version"]): item
            for item in status["repositoryPackages"]
        }
        current = packages[("RAP.TeachTabProbe", "1.0.0.54")]
        self.assertEqual(current["version"], "1.0.0.54")
        self.assertEqual(
            current["controllerCompatibility"],
            "KSS [9.2.0;9.3.5]",
        )
        self.assertEqual(
            current["simCompatibility"],
            "iiQWorks.Sim [1.2.0;1.3.9]",
        )
        self.assertEqual(current["referencedProfiles"], ["1.3 / Alpha"])
        self.assertTrue(current["isLoadedByActiveProfile"])
        older = packages[("RAP.TeachTabProbe", "1.0.0.53")]
        self.assertEqual(older["referencedProfiles"], [])
        self.assertFalse(older["isLoadedByActiveProfile"])
        self.assertEqual(len(current["sha256"]), 64)

    def test_dry_run_never_changes_active_profile(self) -> None:
        result = self._run("--switch-profile", "Beta", "--dry-run")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        root = ET.parse(
            self.sim_root / "AppConfig/1.3.0/app.config"
        ).getroot()
        self.assertEqual(
            root.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Alpha",
        )

    def test_switch_updates_only_pointer(self) -> None:
        alpha_before = (self.sim_root / "OptionProfiles/Alpha.profile").read_bytes()
        beta_before = (self.sim_root / "OptionProfiles/Beta.profile").read_bytes()
        result = self._run("--switch-profile", "Beta")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        root = ET.parse(
            self.sim_root / "AppConfig/1.3.0/app.config"
        ).getroot()
        self.assertEqual(
            root.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Beta",
        )
        self.assertEqual(
            (self.sim_root / "OptionProfiles/Alpha.profile").read_bytes(),
            alpha_before,
        )
        self.assertEqual(
            (self.sim_root / "OptionProfiles/Beta.profile").read_bytes(),
            beta_before,
        )

    def test_missing_profile_fails_without_change(self) -> None:
        config = self.sim_root / "AppConfig/1.3.0/app.config"
        before = config.read_bytes()
        result = self._run("--switch-profile", "Missing")
        self.assertNotEqual(result.returncode, 0)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertEqual(config.read_bytes(), before)

    def test_read_profiles_rejects_invalid_profile_identity_shapes(self) -> None:
        profiles_root = self.sim_root / "OptionProfiles"
        invalid_profiles = {
            "MissingName": _profile_xml(
                "MissingName",
                [("Should.Not.Load", (9, 9, 9, 9))],
                include_name=False,
            ),
            "RootMismatch": _profile_xml(
                "RootMismatch",
                [("Should.Not.Load", (9, 9, 9, 9))],
                root_name="UnexpectedRoot",
            ),
            "NameMismatch": _profile_xml(
                "NameMismatch",
                [("Should.Not.Load", (9, 9, 9, 9))],
                embedded_name="UnexpectedName",
            ),
        }
        for profile_name, profile_xml in invalid_profiles.items():
            (profiles_root / f"{profile_name}.profile").write_text(
                profile_xml,
                encoding="utf-8",
            )

        app_config = self.sim_root / "AppConfig/1.3.0/app.config"
        before = app_config.read_bytes()
        result = self._run("--smoke")

        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        profiles = {item["name"]: item for item in payload["profiles"]}
        for profile_name in invalid_profiles:
            with self.subTest(profile_name=profile_name):
                self.assertTrue(profiles[profile_name]["error"])
                self.assertEqual(profiles[profile_name]["packages"], [])
        self.assertEqual(app_config.read_bytes(), before)

    def test_switch_rejects_invalid_profile_identity_without_change(self) -> None:
        profile_name = "BrokenTarget"
        profile_path = self.sim_root / "OptionProfiles/BrokenTarget.profile"
        invalid_profiles = {
            "missing-name": _profile_xml(
                profile_name,
                [],
                include_name=False,
            ),
            "root-mismatch": _profile_xml(
                profile_name,
                [],
                root_name="UnexpectedRoot",
            ),
            "name-mismatch": _profile_xml(
                profile_name,
                [],
                embedded_name="UnexpectedName",
            ),
        }
        app_config = self.sim_root / "AppConfig/1.3.0/app.config"
        before = app_config.read_bytes()

        for case_name, profile_xml in invalid_profiles.items():
            with self.subTest(case_name=case_name):
                app_config.write_bytes(before)
                profile_path.write_text(profile_xml, encoding="utf-8")
                result = self._run("--switch-profile", profile_name)
                self.assertNotEqual(result.returncode, 0, result.stderr)
                self.assertFalse(json.loads(result.stdout)["success"])
                self.assertEqual(app_config.read_bytes(), before)

    def test_clone_rejects_invalid_source_identity_without_change(self) -> None:
        source_name = "BrokenSource"
        source_path = self.sim_root / "OptionProfiles/BrokenSource.profile"
        invalid_profiles = {
            "missing-name": _profile_xml(
                source_name,
                [],
                include_name=False,
            ),
            "root-mismatch": _profile_xml(
                source_name,
                [],
                root_name="UnexpectedRoot",
            ),
            "name-mismatch": _profile_xml(
                source_name,
                [],
                embedded_name="UnexpectedName",
            ),
        }
        app_config = self.sim_root / "AppConfig/1.3.0/app.config"
        before = app_config.read_bytes()

        for case_name, profile_xml in invalid_profiles.items():
            with self.subTest(case_name=case_name):
                target_name = "Clone_" + case_name.replace("-", "_")
                target_path = self.sim_root / "OptionProfiles" / (
                    target_name + ".profile"
                )
                source_path.write_text(profile_xml, encoding="utf-8")
                result = self._run(
                    "--create-profile",
                    target_name,
                    "--source-profile",
                    source_name,
                )
                self.assertNotEqual(result.returncode, 0, result.stderr)
                self.assertFalse(json.loads(result.stdout)["success"])
                self.assertFalse(target_path.exists())
                self.assertEqual(app_config.read_bytes(), before)

    def test_switch_creates_recoverable_backup(self) -> None:
        first = self._run("--switch-profile", "Beta")
        self.assertEqual(first.returncode, 0, first.stderr)
        backup_root = (
            self.sim_root
            / ".toolbox-backups"
            / "KopProfiles"
            / "1.3"
        )
        backups = list(backup_root.glob("app.config.*.bak"))
        self.assertEqual(len(backups), 1)
        backup = ET.parse(backups[0]).getroot()
        self.assertEqual(
            backup.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Alpha",
        )
        restored = self._run("--restore-profile")
        self.assertEqual(restored.returncode, 0, restored.stderr)
        current = ET.parse(
            self.sim_root / "AppConfig/1.3.0/app.config"
        ).getroot()
        self.assertEqual(
            current.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Alpha",
        )

    def test_restore_rejects_backup_pointing_to_invalid_profile_identity(
        self,
    ) -> None:
        profile_name = "BrokenRestore"
        profile_path = (
            self.sim_root / "OptionProfiles/BrokenRestore.profile"
        )
        invalid_profiles = {
            "missing-name": _profile_xml(
                profile_name,
                [],
                include_name=False,
            ),
            "root-mismatch": _profile_xml(
                profile_name,
                [],
                root_name="UnexpectedRoot",
            ),
            "name-mismatch": _profile_xml(
                profile_name,
                [],
                embedded_name="UnexpectedName",
            ),
        }
        app_config = self.sim_root / "AppConfig/1.3.0/app.config"
        before = app_config.read_bytes()
        backup_directory = (
            self.sim_root
            / ".toolbox-backups"
            / "KopProfiles"
            / "1.3"
        )
        backup_directory.mkdir(parents=True)
        backup = backup_directory / "app.config.20260803-120000-000.bak"
        backup_document = ET.parse(app_config)
        backup_pointer = backup_document.find(
            "./OptionPackageHandlingConfigurationSection/OptionProfile"
        )
        self.assertIsNotNone(backup_pointer)
        backup_pointer.attrib["ProfileName"] = profile_name
        backup_document.write(
            backup,
            encoding="utf-8",
            xml_declaration=True,
        )

        for case_name, profile_xml in invalid_profiles.items():
            with self.subTest(case_name=case_name):
                profile_path.write_text(profile_xml, encoding="utf-8")
                result = self._run("--restore-profile")
                self.assertNotEqual(result.returncode, 0, result.stderr)
                self.assertFalse(json.loads(result.stdout)["success"])
                self.assertEqual(app_config.read_bytes(), before)

    def test_create_empty_profile_is_valid_and_isolated(self) -> None:
        alpha_before = (
            self.sim_root / "OptionProfiles/Alpha.profile"
        ).read_bytes()
        result = self._run("--create-profile", "Empty_Test")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        created = self.sim_root / "OptionProfiles/Empty_Test.profile"
        self.assertTrue(created.is_file())
        root = self._assert_profile_schema(created, "Empty_Test")
        self.assertEqual(root.findall("./OptionPackages/*"), [])
        self.assertEqual(
            (self.sim_root / "OptionProfiles/Alpha.profile").read_bytes(),
            alpha_before,
        )

    def test_clone_profile_copies_packages_without_changing_source(self) -> None:
        source = self.sim_root / "OptionProfiles/Alpha.profile"
        source_before = source.read_bytes()
        result = self._run(
            "--create-profile",
            "Alpha_Copy",
            "--source-profile",
            "Alpha",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        clone = self.sim_root / "OptionProfiles/Alpha_Copy.profile"
        self.assertTrue(clone.is_file())
        clone_root = self._assert_profile_schema(clone, "Alpha_Copy")
        self._assert_profile_packages_unchanged(clone_root, source_before)
        self.assertEqual(source.read_bytes(), source_before)

    def test_rename_inactive_profile_preserves_content_and_backup(self) -> None:
        source = self.sim_root / "OptionProfiles/Beta.profile"
        source_before = source.read_bytes()
        result = self._run(
            "--rename-profile",
            "Beta",
            "--new-name",
            "Production_Beta",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        renamed = self.sim_root / "OptionProfiles/Production_Beta.profile"
        self.assertFalse(source.exists())
        renamed_root = self._assert_profile_schema(
            renamed,
            "Production_Beta",
        )
        self._assert_profile_packages_unchanged(renamed_root, source_before)
        backup = Path(payload["backupPath"])
        self.assertTrue(backup.is_file())
        self.assertEqual(backup.read_bytes(), source_before)
        current = ET.parse(
            self.sim_root / "AppConfig/1.3.0/app.config"
        ).getroot()
        self.assertEqual(
            current.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Alpha",
        )

    def test_rename_active_profile_updates_pointer_atomically(self) -> None:
        source = self.sim_root / "OptionProfiles/Alpha.profile"
        source_before = source.read_bytes()
        result = self._run(
            "--rename-profile",
            "Alpha",
            "--new-name",
            "Line_A",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        renamed = self.sim_root / "OptionProfiles/Line_A.profile"
        self.assertFalse(source.exists())
        renamed_root = self._assert_profile_schema(renamed, "Line_A")
        self._assert_profile_packages_unchanged(renamed_root, source_before)
        backup = Path(payload["backupPath"])
        self.assertTrue(backup.is_file())
        self.assertEqual(backup.read_bytes(), source_before)
        current = ET.parse(
            self.sim_root / "AppConfig/1.3.0/app.config"
        ).getroot()
        self.assertEqual(
            current.find(
                "./OptionPackageHandlingConfigurationSection/OptionProfile"
            ).attrib["ProfileName"],
            "Line_A",
        )

    def test_delete_inactive_profile_keeps_recoverable_backup(self) -> None:
        source = self.sim_root / "OptionProfiles/Beta.profile"
        source_before = source.read_bytes()
        result = self._run("--delete-profile", "Beta")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        self.assertFalse(source.exists())
        backup = Path(payload["backupPath"])
        self.assertTrue(backup.is_file())
        self.assertEqual(backup.read_bytes(), source_before)

    def test_delete_active_and_unsafe_profile_names_are_rejected(self) -> None:
        active = self.sim_root / "OptionProfiles/Alpha.profile"
        active_before = active.read_bytes()
        delete_active = self._run("--delete-profile", "Alpha")
        self.assertNotEqual(delete_active.returncode, 0)
        self.assertTrue(active.is_file())
        self.assertEqual(active.read_bytes(), active_before)

        unsafe = self._run("--create-profile", "../Outside")
        self.assertNotEqual(unsafe.returncode, 0)
        self.assertFalse((self.sim_root / "Outside.profile").exists())

    def test_profile_crud_dry_run_does_not_change_files(self) -> None:
        profiles = self.sim_root / "OptionProfiles"
        before = {
            item.name: item.read_bytes()
            for item in profiles.glob("*.profile")
        }
        result = self._run(
            "--rename-profile",
            "Beta",
            "--new-name",
            "Would_Be_Renamed",
            "--dry-run",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        after = {
            item.name: item.read_bytes()
            for item in profiles.glob("*.profile")
        }
        self.assertEqual(after, before)

    def test_kop_manifest_is_read_without_extracting(self) -> None:
        result = self._run("--inspect-kop", str(self.sample_kop))
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["name"], "Sample.Package")
        self.assertEqual(payload["displayName"], "Sample Package")
        self.assertEqual(payload["version"], "1.2.3.4")
        self.assertEqual(
            payload["controllerCompatibility"],
            "KSS [9.2.1;9.3.7)",
        )
        self.assertEqual(
            payload["simCompatibility"],
            "iiQWorks.Sim [1.2.0;1.3.9]",
        )
        self.assertTrue(
            all(
                dependency["ignoreDependencyInSimOptionManagement"]
                is False
                for dependency in payload["dependencies"]
            )
        )

    def test_split_package_service_endpoints_do_not_cross_lifecycle_stages(
        self,
    ) -> None:
        source = (
            REPO_ROOT
            / "src"
            / "IiqWorksToolbox"
            / "ToolboxServices.cs"
        ).read_text(encoding="utf-8")
        import_start = source.index(
            "internal OperationResult ImportKopToRepository("
        )
        bind_start = source.index(
            "internal OperationResult BindRepositoryPackageToProfile("
        )
        legacy_start = source.index(
            "internal OperationResult InstallKop(",
            bind_start,
        )
        import_body = source[import_start:bind_start]
        bind_body = source[bind_start:legacy_start]

        self.assertIn('"InstallIntoSoftwareRepo"', import_body)
        self.assertNotIn('"InstallIntoSim"', import_body)
        self.assertNotIn('"simProfile"', import_body)
        self.assertIn('"InstallIntoSim"', bind_body)
        self.assertNotIn('"InstallIntoSoftwareRepo"', bind_body)
        self.assertNotIn("InstallKop(", bind_body)
        self.assertIn("ReadRepositoryInstallCandidates", bind_body)
        self.assertIn("KopInstallPlanner.Build", bind_body)
        self.assertIn("ValidatePackageMutation(profileName)", bind_body)

    def test_split_package_service_dry_runs_do_not_write_or_call_cockpit(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        repository_before = {
            str(item.relative_to(repository)): item.read_bytes()
            for item in repository.rglob("*")
            if item.is_file()
        }
        profiles_before = {
            item.name: item.read_bytes()
            for item in profiles.glob("*.profile")
        }
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            imported = self._run_package_service_method(
                "ImportKopToRepository",
                cockpit_base=server.cockpit_base,
                dry_run=True,
                kop_path=self.sample_kop,
            )
            bound = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=True,
                package_name="RAP.TeachTabProbe",
                package_version="1.0.0.53",
                profile_name="Beta",
            )

        self.assertEqual(imported.returncode, 0, imported.stderr)
        self.assertEqual(bound.returncode, 0, bound.stderr)
        self.assertTrue(json.loads(imported.stdout)["success"])
        self.assertTrue(json.loads(bound.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual(
            {
                str(item.relative_to(repository)): item.read_bytes()
                for item in repository.rglob("*")
                if item.is_file()
            },
            repository_before,
        )
        self.assertEqual(
            {
                item.name: item.read_bytes()
                for item in profiles.glob("*.profile")
            },
            profiles_before,
        )

    def test_import_kop_to_repository_never_binds_a_profile(self) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        profiles_before = {
            item.name: item.read_bytes()
            for item in profiles.glob("*.profile")
        }
        target = (
            repository
            / "Sample.Package"
            / "1.2.3.4"
            / "Sample.Package.kop"
        )
        self.assertFalse(target.exists())
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "ImportKopToRepository",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                kop_path=self.sample_kop,
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["success"])
        self.assertEqual(target.read_bytes(), self.sample_kop.read_bytes())
        self.assertEqual(len(server.httpd.repository_import_requests), 1)
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual(
            {
                item.name: item.read_bytes()
                for item in profiles.glob("*.profile")
            },
            profiles_before,
        )

    def test_import_kop_rejects_expected_identity_mismatches_without_writes(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        expected_sha256 = hashlib.sha256(
            self.sample_kop.read_bytes()
        ).hexdigest()
        before = self._snapshot_files(self.sim_root)
        mismatches = (
            ("Other.Package", "1.2.3.4", expected_sha256),
            ("Sample.Package", "9.9.9.9", expected_sha256),
            ("Sample.Package", "1.2.3.4", "0" * 64),
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            for expected_name, expected_version, expected_hash in mismatches:
                with self.subTest(
                    expected_name=expected_name,
                    expected_version=expected_version,
                    expected_sha256=expected_hash,
                ):
                    result = self._run_package_service_method(
                        "ImportKopToRepository",
                        cockpit_base=server.cockpit_base,
                        dry_run=False,
                        kop_path=self.sample_kop,
                        expected_name=expected_name,
                        expected_version=expected_version,
                        expected_sha256=expected_hash,
                    )
                    self.assertEqual(result.returncode, 0, result.stderr)
                    self.assertFalse(json.loads(result.stdout)["success"])

        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual(self._snapshot_files(self.sim_root), before)

    def test_import_kop_accepts_matching_legacy_filename_without_reimport(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        version_root = repository / "Sample.Package" / "1.2.3.4"
        version_root.mkdir(parents=True)
        legacy_kop = version_root / "legacy-cache.kop"
        shutil.copy2(self.sample_kop, legacy_kop)
        canonical_kop = version_root / "Sample.Package.kop"
        expected_sha256 = hashlib.sha256(
            self.sample_kop.read_bytes()
        ).hexdigest()
        before = self._snapshot_files(self.sim_root)
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "ImportKopToRepository",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                kop_path=self.sample_kop,
                expected_name="Sample.Package",
                expected_version="1.2.3.4",
                expected_sha256=expected_sha256,
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertFalse(canonical_kop.exists())
        self.assertEqual(self._snapshot_files(self.sim_root), before)

    def test_import_kop_rejects_conflicting_legacy_file_without_reimport(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        version_root = repository / "Sample.Package" / "1.2.3.4"
        version_root.mkdir(parents=True)
        legacy_kop = version_root / "legacy-cache.kop"
        _write_kop(
            legacy_kop,
            "Sample.Package",
            (1, 2, 3, 4),
            display_name="Conflicting Sample Package",
        )
        canonical_kop = version_root / "Sample.Package.kop"
        expected_sha256 = hashlib.sha256(
            self.sample_kop.read_bytes()
        ).hexdigest()
        before = self._snapshot_files(self.sim_root)
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "ImportKopToRepository",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                kop_path=self.sample_kop,
                expected_name="Sample.Package",
                expected_version="1.2.3.4",
                expected_sha256=expected_sha256,
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(json.loads(result.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertFalse(canonical_kop.exists())
        self.assertEqual(self._snapshot_files(self.sim_root), before)

    def test_bind_repository_package_only_updates_the_target_profile(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        repository_before = {
            str(item.relative_to(repository)): item.read_bytes()
            for item in repository.rglob("*")
            if item.is_file()
        }
        alpha_before = (profiles / "Alpha.profile").read_bytes()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="RAP.TeachTabProbe",
                package_version="1.0.0.53",
                profile_name="Beta",
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(len(server.httpd.profile_bind_requests), 1)
        request = server.httpd.profile_bind_requests[0]
        self.assertEqual(request["simProfile"], "Beta")
        self.assertEqual(request["simVersion"], "1.3")
        self._assert_same_path(
            request["items"][0]["targetFilePath"],
            repository
            / "RAP.TeachTabProbe"
            / "1.0.0.53"
            / "RAP.TeachTabProbe.kop",
        )
        beta_packages = {
            (
                item.findtext("Name"),
                tuple(
                    int(item.findtext(f"Version/{label}"))
                    for label in ("Major", "Minor", "Build", "Revision")
                ),
            )
            for item in ET.parse(profiles / "Beta.profile").findall(
                ".//OptionPackageConfiguration"
            )
        }
        self.assertIn(
            ("RAP.TeachTabProbe", (1, 0, 0, 53)),
            beta_packages,
        )
        self.assertEqual((profiles / "Alpha.profile").read_bytes(), alpha_before)
        self.assertEqual(
            {
                str(item.relative_to(repository)): item.read_bytes()
                for item in repository.rglob("*")
                if item.is_file()
            },
            repository_before,
        )

    def test_bind_repository_package_installs_prerequisites_in_order(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        for version in ((1, 5, 0, 0), (2, 1, 0, 0)):
            version_text = ".".join(str(value) for value in version)
            _write_kop(
                repository
                / "Fixture.Prerequisite"
                / version_text
                / "Fixture.Prerequisite.kop",
                "Fixture.Prerequisite",
                version,
            )
        _write_kop(
            repository
            / "Fixture.Root"
            / "3.0.0.0"
            / "Fixture.Root.kop",
            "Fixture.Root",
            (3, 0, 0, 0),
            dependencies=[
                ("Application", "IiQWorksSim", "[1.3;1.4)", True),
                (
                    "Option",
                    "Fixture.Prerequisite",
                    "[1.0;2.0)",
                    True,
                ),
            ],
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="Fixture.Root",
                package_version="3.0.0.0",
                profile_name="Beta",
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"], payload["message"])
        self.assertIn("补齐 1 个前置软件包", payload["message"])
        self.assertEqual(len(server.httpd.profile_bind_requests), 1)
        request_items = server.httpd.profile_bind_requests[0]["items"]
        self.assertEqual(
            [
                (item["name"], item["version"])
                for item in request_items
            ],
            [
                ("Fixture.Prerequisite", "1.5.0.0"),
                ("Fixture.Root", "3.0.0.0"),
            ],
        )
        self._assert_same_path(
            request_items[0]["targetFilePath"],
            repository
            / "Fixture.Prerequisite"
            / "1.5.0.0"
            / "Fixture.Prerequisite.kop",
        )
        beta_items = ET.parse(profiles / "Beta.profile").findall(
            ".//OptionPackageConfiguration"
        )
        self.assertEqual(
            [item.findtext("Name") for item in beta_items[-2:]],
            ["Fixture.Prerequisite", "Fixture.Root"],
        )

    def test_bind_repository_package_skips_satisfied_prerequisite(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        (profiles / "Beta.profile").write_text(
            _profile_xml(
                "Beta",
                [
                    ("PipelineSimulator", (0, 5, 1, 0)),
                    ("Fixture.Prerequisite", (1, 5, 0, 0)),
                ],
            ),
            encoding="utf-8",
        )
        _write_kop(
            repository
            / "Fixture.Prerequisite"
            / "1.5.0.0"
            / "Fixture.Prerequisite.kop",
            "Fixture.Prerequisite",
            (1, 5, 0, 0),
        )
        _write_kop(
            repository
            / "Fixture.Root"
            / "3.0.0.0"
            / "Fixture.Root.kop",
            "Fixture.Root",
            (3, 0, 0, 0),
            dependencies=[
                (
                    "Option",
                    "Fixture.Prerequisite",
                    "[1.0;2.0)",
                    True,
                ),
            ],
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="Fixture.Root",
                package_version="3.0.0.0",
                profile_name="Beta",
            )

        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"], payload["message"])
        self.assertEqual(len(server.httpd.profile_bind_requests), 1)
        self.assertEqual(
            [
                item["name"]
                for item in server.httpd.profile_bind_requests[0]["items"]
            ],
            ["Fixture.Root"],
        )

    def test_bind_repository_package_ignores_dependency_marked_for_sim(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        _write_kop(
            repository
            / "Fixture.Root"
            / "3.0.0.0"
            / "Fixture.Root.kop",
            "Fixture.Root",
            (3, 0, 0, 0),
            dependencies=[
                (
                    "Option",
                    "Fixture.NotRequiredInSim",
                    "[1.0;2.0)",
                    True,
                ),
            ],
            ignore_dependency_in_sim=True,
        )
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="Fixture.Root",
                package_version="3.0.0.0",
                profile_name="Beta",
            )

        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"], payload["message"])
        self.assertEqual(len(server.httpd.profile_bind_requests), 1)
        self.assertEqual(
            [
                item["name"]
                for item in server.httpd.profile_bind_requests[0]["items"]
            ],
            ["Fixture.Root"],
        )

    def test_bind_repository_package_rejects_missing_prerequisite(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        _write_kop(
            repository
            / "Fixture.Root"
            / "3.0.0.0"
            / "Fixture.Root.kop",
            "Fixture.Root",
            (3, 0, 0, 0),
            dependencies=[
                (
                    "Option",
                    "Fixture.Missing",
                    "[1.0;2.0)",
                    True,
                ),
            ],
        )
        before = (profiles / "Beta.profile").read_bytes()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="Fixture.Root",
                package_version="3.0.0.0",
                profile_name="Beta",
            )

        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("本地仓库没有满足范围的版本", payload["message"])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual((profiles / "Beta.profile").read_bytes(), before)

    def test_bind_repository_package_rejects_prerequisite_version_conflict(
        self,
    ) -> None:
        self._set_active_profile("Beta")
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        (profiles / "Beta.profile").write_text(
            _profile_xml(
                "Beta",
                [
                    ("PipelineSimulator", (0, 5, 1, 0)),
                    ("Fixture.Prerequisite", (2, 1, 0, 0)),
                ],
            ),
            encoding="utf-8",
        )
        _write_kop(
            repository
            / "Fixture.Prerequisite"
            / "1.5.0.0"
            / "Fixture.Prerequisite.kop",
            "Fixture.Prerequisite",
            (1, 5, 0, 0),
        )
        _write_kop(
            repository
            / "Fixture.Root"
            / "3.0.0.0"
            / "Fixture.Root.kop",
            "Fixture.Root",
            (3, 0, 0, 0),
            dependencies=[
                (
                    "Option",
                    "Fixture.Prerequisite",
                    "[1.0;2.0)",
                    True,
                ),
            ],
        )
        before = (profiles / "Beta.profile").read_bytes()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="Fixture.Root",
                package_version="3.0.0.0",
                profile_name="Beta",
            )

        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("不会隐式替换版本", payload["message"])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual((profiles / "Beta.profile").read_bytes(), before)

    def test_bind_repository_package_rejects_inactive_profile_without_writes(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        before = self._snapshot_files(self.sim_root)
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="RAP.TeachTabProbe",
                package_version="1.0.0.53",
                profile_name="Beta",
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(json.loads(result.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual(self._snapshot_files(self.sim_root), before)

    def test_bind_repository_package_rejects_expected_sha_mismatch(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        before = self._snapshot_files(self.sim_root)
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="RAP.TeachTabProbe",
                package_version="1.0.0.54",
                profile_name="Alpha",
                expected_sha256="0" * 64,
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(json.loads(result.stdout)["success"])
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])
        self.assertEqual(self._snapshot_files(self.sim_root), before)

    def test_bind_repository_package_rejects_implicit_version_replacement(
        self,
    ) -> None:
        repository = self.sim_root / ".software-repository"
        profiles = self.sim_root / "OptionProfiles"
        alpha = profiles / "Alpha.profile"
        before = alpha.read_bytes()
        with _CockpitRepositoryServer(
            logged_in=True,
            catalog=[],
            details={},
            download_files={},
            repository_root=repository,
            profiles_root=profiles,
        ) as server:
            result = self._run_package_service_method(
                "BindRepositoryPackageToProfile",
                cockpit_base=server.cockpit_base,
                dry_run=False,
                package_name="RAP.TeachTabProbe",
                package_version="1.0.0.53",
                profile_name="Alpha",
            )

        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("不会隐式替换版本", payload["message"])
        self.assertEqual(alpha.read_bytes(), before)
        self.assertEqual(server.httpd.repository_import_requests, [])
        self.assertEqual(server.httpd.profile_bind_requests, [])

    def test_install_dry_run_does_not_change_profile(self) -> None:
        profile = self.sim_root / "OptionProfiles/Alpha.profile"
        before = profile.read_bytes()
        result = self._run(
            "--install-kop",
            str(self.sample_kop),
            "--profile",
            "Alpha",
            "--dry-run",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(json.loads(result.stdout)["success"])
        self.assertEqual(profile.read_bytes(), before)

    def test_remove_package_backs_up_and_keeps_repository_out_of_scope(
        self,
    ) -> None:
        repository_kop = (
            self.sim_root
            / ".software-repository"
            / "RAP.TeachTabProbe"
            / "1.0.0.54"
            / "RAP.TeachTabProbe.kop"
        )
        repository_before = repository_kop.read_bytes()
        result = self._run(
            "--remove-package",
            "RAP.TeachTabProbe",
            "--version",
            "1.0.0.54",
            "--profile",
            "Alpha",
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        packages = ET.parse(
            self.sim_root / "OptionProfiles/Alpha.profile"
        ).findall(".//OptionPackageConfiguration")
        self.assertEqual(packages, [])
        backups = list(
            (
                self.sim_root
                / ".toolbox-backups"
                / "KopPackages"
                / "1.3"
            ).glob("Alpha.*.profile.bak")
        )
        self.assertEqual(len(backups), 1)
        backup_packages = ET.parse(backups[0]).findall(
            ".//OptionPackageConfiguration"
        )
        self.assertEqual(len(backup_packages), 1)
        self.assertEqual(repository_kop.read_bytes(), repository_before)

    def test_remove_from_non_active_profile_is_rejected(self) -> None:
        profile = self.sim_root / "OptionProfiles/Beta.profile"
        before = profile.read_bytes()
        result = self._run(
            "--remove-package",
            "PipelineSimulator",
            "--version",
            "0.5.1.0",
            "--profile",
            "Beta",
        )
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(json.loads(result.stdout)["success"])
        self.assertEqual(profile.read_bytes(), before)

    def test_auto_discovery_uses_highest_sim_and_cockpit_versions(
        self,
    ) -> None:
        fake_local = self.temp_dir / "LocalAppData"
        fake_program_files = self.temp_dir / "ProgramFiles"
        fake_public = self.temp_dir / "Public"
        fake_common = self.temp_dir / "ProgramData"
        kuka_user = fake_local / "KUKA"
        kuka_install = fake_program_files / "KUKA"
        for version in ("1.2", "1.4"):
            root = kuka_user / f"iiQWorks.Sim {version}"
            app_config = root / "AppConfig" / f"{version}.0"
            profiles = root / "OptionProfiles"
            app_config.mkdir(parents=True)
            profiles.mkdir(parents=True)
            (app_config / "app.config").write_text(
                f"""<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="Auto{version.replace('.', '')}" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
                encoding="utf-8",
            )
            (profiles / f"Auto{version.replace('.', '')}.profile").write_text(
                _profile_xml(f"Auto{version.replace('.', '')}", []),
                encoding="utf-8",
            )
            (kuka_install / f"iiQWorks.Sim {version}").mkdir(
                parents=True
            )

        for version, port in (("1.3", 24000), ("1.5", 25000)):
            communication = (
                kuka_user
                / f"iiQWorks.Cockpit {version}"
                / "communication"
            )
            communication.mkdir(parents=True)
            (communication / "connectioninfo.json").write_text(
                json.dumps({"Fingerprint": "TEST", "Port": port}),
                encoding="utf-8",
            )

        cockpit_service = (
            kuka_install
            / "iiQWorks.Cockpit 1.5"
            / "Service"
            / "Kuka.Cockpit.Service.exe"
        )
        cockpit_service.parent.mkdir(parents=True)
        cockpit_service.write_bytes(b"test-service")

        _write_kop(
            fake_public
            / "KUKA"
            / "iiQWorks"
            / "OptionPackages"
            / "Portable.Package"
            / "2.0.0.0"
            / "Portable.Package.kop",
            "Portable.Package",
            (2, 0, 0, 0),
        )

        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(
            fake_program_files
        )
        environment["IIQWORKS_TOOLBOX_PUBLIC"] = str(fake_public)
        environment["IIQWORKS_TOOLBOX_COMMONAPPDATA"] = str(fake_common)
        environment["IIQWORKS_TOOLBOX_SANDBOX_DISCOVER_ALL"] = "1"
        result = subprocess.run(
            [str(self.exe), "--smoke"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["simVersion"], "1.4")
        self.assertEqual(payload["activeProfile"], "Auto14")
        self._assert_same_path(
            payload["simRoot"],
            kuka_user / "iiQWorks.Sim 1.4",
        )
        self.assertEqual(
            payload["cockpitRestBase"],
            "http://127.0.0.1:25001/api/SoftwareRepoItem",
        )
        self.assertEqual(
            payload["cockpitResolvedRestBase"],
            "http://127.0.0.1:25001/api/SoftwareRepoItem",
        )
        self.assertTrue(payload["cockpitServiceFound"])
        self._assert_same_path(payload["cockpitServicePath"], cockpit_service)
        self._assert_same_path(
            payload["repositoryRoot"],
            fake_public / "KUKA" / "iiQWorks" / "OptionPackages",
        )
        self.assertEqual(payload["repositoryPackageCount"], 1)

    def test_detects_full_product_version_from_main_assembly(self) -> None:
        fake_local = self.temp_dir / "VersionMetadataLocal"
        fake_program_files = self.temp_dir / "VersionMetadataPrograms"
        fake_public = self.temp_dir / "VersionMetadataPublic"
        fake_common = self.temp_dir / "VersionMetadataProgramData"
        family_version = "10.0"
        user_root = (
            fake_local
            / "KUKA"
            / f"iiQWorks.Sim {family_version}"
        )
        app_config = (
            user_root
            / "AppConfig"
            / f"{family_version}.0"
        )
        profiles = user_root / "OptionProfiles"
        install_root = (
            fake_program_files
            / "KUKA"
            / f"iiQWorks.Sim {family_version}"
        )
        app_config.mkdir(parents=True)
        profiles.mkdir(parents=True)
        install_root.mkdir(parents=True)
        (app_config / "app.config").write_text(
            """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="Metadata" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
            encoding="utf-8",
        )
        (profiles / "Metadata.profile").write_text(
            _profile_xml("Metadata", []),
            encoding="utf-8",
        )
        versioned_windows_binary = (
            Path(os.environ.get("WINDIR", r"C:\Windows"))
            / "System32"
            / "kernel32.dll"
        )
        self.assertTrue(versioned_windows_binary.is_file())
        shutil.copy2(
            versioned_windows_binary,
            install_root / "UX.Kuka.Sim.ApplicationCore.dll",
        )

        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(
            fake_program_files
        )
        environment["IIQWORKS_TOOLBOX_PUBLIC"] = str(fake_public)
        environment["IIQWORKS_TOOLBOX_COMMONAPPDATA"] = str(fake_common)
        result = subprocess.run(
            [
                str(self.exe),
                "--smoke",
                "--sim-version",
                family_version,
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertEqual(payload["simVersion"], family_version)
        self.assertRegex(
            payload["simProductVersion"],
            r"^10\.0\.\d+\.\d+$",
        )
        self.assertEqual(
            payload["simVersionDisplay"],
            payload["simProductVersion"],
        )
        detected = payload["availableSimVersions"][0]
        self.assertTrue(detected["installed"])
        self.assertEqual(
            detected["productVersion"],
            payload["simProductVersion"],
        )
        self.assertEqual(
            detected["productVersionSource"],
            "UX.Kuka.Sim.ApplicationCore.dll",
        )

    def test_config_only_directory_is_not_reported_as_installed(self) -> None:
        fake_local = self.temp_dir / "ConfigOnlyLocal"
        fake_program_files = self.temp_dir / "ConfigOnlyPrograms"
        fake_public = self.temp_dir / "ConfigOnlyPublic"
        fake_common = self.temp_dir / "ConfigOnlyProgramData"
        family_version = "2.5"
        user_root = (
            fake_local
            / "KUKA"
            / f"iiQWorks.Sim {family_version}"
        )
        config_root = (
            user_root
            / "AppConfig"
            / f"{family_version}.0"
        )
        profiles_root = user_root / "OptionProfiles"
        install_root = (
            fake_program_files
            / "KUKA"
            / f"iiQWorks.Sim {family_version}"
        )
        config_root.mkdir(parents=True)
        profiles_root.mkdir(parents=True)
        (install_root / "Python 2").mkdir(parents=True)
        (config_root / "app.config").write_text(
            """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="ConfigOnly" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
            encoding="utf-8",
        )
        (profiles_root / "ConfigOnly.profile").write_text(
            _profile_xml("ConfigOnly", []),
            encoding="utf-8",
        )

        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(
            fake_program_files
        )
        environment["IIQWORKS_TOOLBOX_PUBLIC"] = str(fake_public)
        environment["IIQWORKS_TOOLBOX_COMMONAPPDATA"] = str(fake_common)
        result = subprocess.run(
            [
                str(self.exe),
                "--smoke",
                "--sim-version",
                family_version,
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["simInstalled"])
        self.assertIsNone(payload["simProductVersion"])
        self.assertEqual(
            payload["simVersionDisplay"],
            family_version + "（仅配置）",
        )
        self.assertFalse(payload["availableSimVersions"][0]["installed"])

    def test_explicit_sim_version_isolates_same_named_profiles(self) -> None:
        fake_local = self.temp_dir / "VersionedLocal"
        fake_program_files = self.temp_dir / "VersionedPrograms"
        fake_public = self.temp_dir / "VersionedPublic"
        fake_common = self.temp_dir / "VersionedProgramData"
        repository = (
            fake_public
            / "KUKA"
            / "iiQWorks"
            / "OptionPackages"
        )
        _write_kop(
            repository
            / "Shared.Package"
            / "1.0.0.0"
            / "Shared.Package.kop",
            "Shared.Package",
            (1, 0, 0, 0),
        )

        for version in ("1.2", "1.3"):
            user_root = (
                fake_local
                / "KUKA"
                / f"iiQWorks.Sim {version}"
            )
            config_root = user_root / "AppConfig" / f"{version}.0"
            profiles_root = user_root / "OptionProfiles"
            config_root.mkdir(parents=True)
            profiles_root.mkdir(parents=True)
            (config_root / "app.config").write_text(
                """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="Common" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
                encoding="utf-8",
            )
            (profiles_root / "Common.profile").write_text(
                _profile_xml(
                    "Common",
                    [("Shared.Package", (1, 0, 0, 0))],
                ),
                encoding="utf-8",
            )
            (profiles_root / f"Only{version.replace('.', '')}.profile").write_text(
                _profile_xml(f"Only{version.replace('.', '')}", []),
                encoding="utf-8",
            )
            (
                fake_program_files
                / "KUKA"
                / f"iiQWorks.Sim {version}"
            ).mkdir(parents=True)

        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(
            fake_program_files
        )
        environment["IIQWORKS_TOOLBOX_PUBLIC"] = str(fake_public)
        environment["IIQWORKS_TOOLBOX_COMMONAPPDATA"] = str(fake_common)
        environment["IIQWORKS_TOOLBOX_SANDBOX_DISCOVER_ALL"] = "1"
        sim_12 = fake_local / "KUKA" / "iiQWorks.Sim 1.2"
        sim_13_config = (
            fake_local
            / "KUKA"
            / "iiQWorks.Sim 1.3"
            / "AppConfig"
            / "1.3.0"
            / "app.config"
        )
        sim_13_before = sim_13_config.read_bytes()

        status_result = subprocess.run(
            [
                str(self.exe),
                "--smoke",
                "--sim-version",
                "1.2",
                "--sim-root",
                str(sim_12),
                "--repository-root",
                str(repository),
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(status_result.returncode, 0, status_result.stderr)
        status = json.loads(status_result.stdout)
        self.assertEqual(status["simVersion"], "1.2")
        self.assertEqual(
            [item["version"] for item in status["availableSimVersions"]],
            ["1.3", "1.2"],
        )
        shared = status["repositoryPackages"][0]
        self.assertEqual(
            shared["referencedProfiles"],
            ["1.3 / Common", "1.2 / Common"],
        )

        switch_result = subprocess.run(
            [
                str(self.exe),
                "--switch-profile",
                "Only12",
                "--sim-version",
                "1.2",
                "--sim-root",
                str(sim_12),
                "--repository-root",
                str(repository),
            ],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(switch_result.returncode, 0, switch_result.stderr)
        selected = ET.parse(
            sim_12 / "AppConfig" / "1.2.0" / "app.config"
        ).getroot().find(
            "./OptionPackageHandlingConfigurationSection/OptionProfile"
        )
        self.assertEqual(selected.attrib["ProfileName"], "Only12")
        self.assertEqual(sim_13_config.read_bytes(), sim_13_before)
        backups = list(
            (
                sim_12
                / ".toolbox-backups"
                / "KopProfiles"
                / "1.2"
            ).glob("app.config.*.bak")
        )
        self.assertEqual(len(backups), 1)

    def test_missing_software_is_reported_without_crashing(self) -> None:
        fake_local = self.temp_dir / "EmptyLocal"
        fake_program_files = self.temp_dir / "EmptyProgramFiles"
        fake_public = self.temp_dir / "EmptyPublic"
        fake_common = self.temp_dir / "EmptyProgramData"
        for path in (
            fake_local,
            fake_program_files,
            fake_public,
            fake_common,
        ):
            path.mkdir(parents=True)

        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(fake_program_files)
        environment["IIQWORKS_TOOLBOX_PUBLIC"] = str(fake_public)
        environment["IIQWORKS_TOOLBOX_COMMONAPPDATA"] = str(fake_common)
        environment["IIQWORKS_TOOLBOX_SETTINGS_PATH"] = str(
            self.temp_dir / "missing-settings.json"
        )
        result = subprocess.run(
            [str(self.exe), "--smoke"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["simInstalled"])
        self.assertFalse(payload["simUserDataFound"])
        self.assertFalse(payload["activatorFound"])
        self.assertFalse(payload["repositoryFound"])

        license_result = subprocess.run(
            [str(self.exe), "--license-status"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(license_result.returncode, 6)
        license_payload = json.loads(license_result.stdout)
        self.assertFalse(license_payload["activatorFound"])
        self.assertIn("未安装/未找到", license_payload["summary"])

    def test_manual_paths_from_local_settings_override_auto_detection(
        self,
    ) -> None:
        fake_local = self.temp_dir / "PortableLocal"
        fake_program_files = self.temp_dir / "PortablePrograms"
        manual_user = self.temp_dir / "ManualUser/iiQWorks.Sim 9.9"
        manual_install = self.temp_dir / "ManualInstall"
        manual_repository = self.temp_dir / "ManualRepository"
        (manual_user / "AppConfig/9.9.0").mkdir(parents=True)
        (manual_user / "OptionProfiles").mkdir(parents=True)
        manual_install.mkdir(parents=True)
        manual_repository.mkdir(parents=True)
        (manual_user / "AppConfig/9.9.0/app.config").write_text(
            """<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <OptionPackageHandlingConfigurationSection SectionVersion="1">
    <OptionProfile ProfileName="Manual" />
  </OptionPackageHandlingConfigurationSection>
</configuration>
""",
            encoding="utf-8",
        )
        (manual_user / "OptionProfiles/Manual.profile").write_text(
            _profile_xml("Manual", []),
            encoding="utf-8",
        )
        engine_config = manual_install / "VisualComponents.Engine.exe.config"
        engine_config.write_text(
            """<?xml version="1.0"?>
<configuration><appSettings>
<add key="CredentialBasedLicensingEnabled" value="false" />
</appSettings></configuration>""",
            encoding="utf-8",
        )
        activator = manual_install / "VcActivatorCmd.exe"
        activator.write_bytes(b"placeholder")
        (manual_install / "VisualComponents.Engine.Launcher.exe").write_bytes(
            b"placeholder"
        )
        settings_path = self.temp_dir / "portable-settings.json"
        settings_path.write_text(
            json.dumps(
                {
                    "SimRoot": str(manual_user),
                    "SimInstallRoot": str(manual_install),
                    "EngineConfigPath": str(engine_config),
                    "ActivatorPath": str(activator),
                    "RepositoryRoot": str(manual_repository),
                }
            ),
            encoding="utf-8",
        )
        environment = os.environ.copy()
        environment["IIQWORKS_TOOLBOX_LOCALAPPDATA"] = str(fake_local)
        environment["IIQWORKS_TOOLBOX_PROGRAMFILES"] = str(
            fake_program_files
        )
        environment["IIQWORKS_TOOLBOX_SETTINGS_PATH"] = str(settings_path)
        result = subprocess.run(
            [str(self.exe), "--smoke"],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self._assert_same_path(payload["simRoot"], manual_user)
        self._assert_same_path(payload["simInstallRoot"], manual_install)
        self._assert_same_path(payload["activatorPath"], activator)
        self._assert_same_path(
            payload["repositoryRoot"],
            manual_repository,
        )
        self.assertTrue(payload["simInstalled"])
        self.assertTrue(payload["simUserDataFound"])
        self.assertTrue(payload["activatorFound"])
        self.assertTrue(payload["repositoryFound"])

    def test_license_page_survives_invalid_manual_config(self) -> None:
        invalid_config = self.temp_dir / "not-an-engine.config"
        invalid_config.write_text("not xml", encoding="utf-8")
        screenshot = self.temp_dir / "license-invalid-config.png"
        result = self._run(
            "--screenshot",
            str(screenshot),
            "--license-page",
            "--engine-config",
            str(invalid_config),
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(screenshot.is_file())
        self.assertGreater(screenshot.stat().st_size, 1000)

    def test_license_notice_and_about_dialogs_render_offscreen(self) -> None:
        for option, file_name in (
            ("--license-notice-dialog", "license-notice.png"),
            ("--about-dialog", "about.png"),
        ):
            screenshot = self.temp_dir / file_name
            result = self._run(
                "--screenshot",
                str(screenshot),
                option,
            )
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertTrue(screenshot.is_file())
            self.assertGreater(screenshot.stat().st_size, 1000)


if __name__ == "__main__":
    unittest.main()
