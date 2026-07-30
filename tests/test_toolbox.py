from __future__ import annotations

import json
import hashlib
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import threading
import unittest
from urllib.parse import parse_qs, urlparse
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


class _CockpitRepositoryHandler(BaseHTTPRequestHandler):
    def log_message(self, format: str, *args: object) -> None:
        return

    def _send_json(self, payload: object, status: int = 200) -> None:
        body = json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self) -> None:
        parsed = urlparse(self.path)
        if parsed.path == "/api/Login/loggedin":
            self._send_json({"isLoggedIn": self.server.logged_in})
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
        if parsed.path == "/api/SoftwareRepoItem/DownloadPackage":
            self.server.download_requests.append(body)
            item = body["itemsToDownload"][0]
            version = item["version"]
            target = Path(self.server.download_files[version])
            self._send_json(
                [
                    {
                        "targetFilePath": str(target),
                        "sha256": hashlib.sha256(
                            target.read_bytes()
                        ).hexdigest(),
                        "id": item["id"],
                        "name": item["name"],
                        "version": version,
                        "itemType": item["itemType"],
                    }
                ]
            )
            return
        if parsed.path == "/api/SoftwareRepoItem/Cancel":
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
        self.httpd.downloaded_items = []
        self.httpd.index_requests = 0
        self.httpd.detail_requests = []
        self.httpd.download_requests = []
        self.thread = threading.Thread(
            target=self.httpd.serve_forever,
            daemon=True,
        )

    @property
    def cockpit_base(self) -> str:
        host, port = self.httpd.server_address
        return f"http://{host}:{port}/api/SoftwareRepoItem"

    def __enter__(self) -> "_CockpitRepositoryServer":
        self.thread.start()
        return self

    def __exit__(self, *args: object) -> None:
        self.httpd.shutdown()
        self.httpd.server_close()
        self.thread.join(timeout=5)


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
    ) -> None:
        self.httpd = ThreadingHTTPServer(
            ("127.0.0.1", 0),
            _UpdateHandler,
        )
        host, port = self.httpd.server_address
        self.httpd.package_bytes = package_bytes
        self.httpd.manifest = {
            "schemaVersion": 1,
            "channel": "stable",
            "version": version,
            "publishedAtUtc": "2026-07-30T00:00:00Z",
            "releaseUrl": "https://example.invalid/release",
            "notes": ["Automated updater test"],
            "package": {
                "fileName": f"IiqWorksToolbox-{version}-portable.zip",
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


def _profile_xml(packages: list[tuple[str, tuple[int, int, int, int]]]) -> str:
    root = ET.Element("OptionProfileConfiguration")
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
      <IgnoreDependencyInSimOptionManagement>false</IgnoreDependencyInSimOptionManagement>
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
            _profile_xml([("RAP.TeachTabProbe", (1, 0, 0, 54))]),
            encoding="utf-8",
        )
        (profiles_dir / "Beta.profile").write_text(
            _profile_xml([("PipelineSimulator", (0, 5, 1, 0))]),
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

    def _run(
        self,
        *arguments: str,
        environment: dict[str, str] | None = None,
    ) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [str(self.exe), *arguments, "--sim-root", str(self.sim_root)],
            text=True,
            encoding="utf-8",
            capture_output=True,
            check=False,
            env=environment,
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
        version: str = "99.0.0.0",
    ) -> bytes:
        executable = self.exe.read_bytes()
        executable_hash = hashlib.sha256(executable).hexdigest()
        archive_path = self.temp_dir / "update-package.zip"
        root = f"IiqWorksToolbox-{version}-portable"
        with zipfile.ZipFile(
            archive_path,
            mode="w",
            compression=zipfile.ZIP_DEFLATED,
        ) as archive:
            archive.writestr(
                f"{root}/manifest.json",
                json.dumps(
                    {
                        "product": "iiQWorks.Sim Plugin Toolbox",
                        "version": version,
                        "targetFramework": ".NET Framework 4.8",
                        "executableSha256": executable_hash,
                    }
                ),
            )
            archive.writestr(
                f"{root}/IiqWorksToolbox.exe",
                executable,
            )
            archive.writestr(
                f"{root}/Install.ps1",
                "param([string] $InstallRootOverride)\n",
            )
        return archive_path.read_bytes()

    def test_update_check_reports_new_version(self) -> None:
        package = self._build_update_package()
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(package, package_hash) as server:
            environment = os.environ.copy()
            environment["IIQWORKS_TOOLBOX_UPDATE_MANIFEST_URL"] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_UPDATE_ROOT"] = str(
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

    def test_update_download_validates_and_extracts_portable_package(
        self,
    ) -> None:
        package = self._build_update_package()
        package_hash = hashlib.sha256(package).hexdigest()
        with _UpdateServer(package, package_hash) as server:
            environment = os.environ.copy()
            environment["IIQWORKS_TOOLBOX_UPDATE_MANIFEST_URL"] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_UPDATE_ROOT"] = str(
                self.temp_dir / "Updates"
            )
            result = self._run(
                "--download-update",
                environment=environment,
            )
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["success"])
        self.assertEqual(payload["version"], "99.0.0.0")
        self.assertTrue(Path(payload["packagePath"]).is_file())
        self.assertTrue(Path(payload["executablePath"]).is_file())
        self.assertTrue(Path(payload["installerPath"]).is_file())

    def test_update_download_rejects_bad_outer_hash(self) -> None:
        package = self._build_update_package()
        with _UpdateServer(package, "0" * 64) as server:
            environment = os.environ.copy()
            environment["IIQWORKS_TOOLBOX_UPDATE_MANIFEST_URL"] = (
                server.manifest_url
            )
            environment["IIQWORKS_TOOLBOX_UPDATE_ROOT"] = str(
                self.temp_dir / "Updates"
            )
            result = self._run(
                "--download-update",
                environment=environment,
            )
        self.assertEqual(result.returncode, 12, result.stderr)
        payload = json.loads(result.stdout)
        self.assertFalse(payload["success"])
        self.assertIn("SHA-256", payload["message"])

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
        for version, krc_range in (
            ("2.1.0", "[9.3.0;9.4.0)"),
            ("2.0.0", "[9.2.0;9.3.0)"),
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
                (*version_tuple, 0),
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
                "Description": (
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
                        "Author": "KUKA",
                        "ArticleNumber": "0000-TEST",
                        "DocumentationUrl": (
                            "https://example.invalid/iiqka-ai-vision"
                        ),
                        "ReleaseNotes": "Test fixture release notes.",
                        "ChecksumSha256Hex": hashlib.sha256(
                            target.read_bytes()
                        ).hexdigest(),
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

    def test_license_guard_accepts_only_exact_lowercase_password(self) -> None:
        result = self._run("--self-test-license-guard")
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        self.assertTrue(payload["exactPasswordAccepted"])
        self.assertTrue(payload["uppercaseRejected"])
        self.assertTrue(payload["whitespaceRejected"])

    def test_license_page_warns_on_entry_and_mutations_keep_password_guard(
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
        self.assertIn("LicenseWorkspaceNoticeDialog", guard)
        self.assertIn("状态查看与刷新是只读操作", guard)
        self.assertIn("RequestAuthorization", guard)
        self.assertIn("remainingSeconds = 5", guard)
        self.assertIn('RequiredPassword = "kuka"', guard)
        self.assertIn("ShowLicenseWorkspaceNotice", main_form)
        self.assertNotIn("licenseWorkspaceNoticeShown", main_form)
        self.assertIn("previewCaptureMode", main_form)
        self.assertIn("rightTabs.SelectedIndex == 3", main_form)
        self.assertGreaterEqual(panel.count("Authorize("), 10)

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
        self.assertIn('NewButton("启动并登录"', panel)
        self.assertIn("await Task.Run(() =>", panel)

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
                _profile_xml([]),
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
            _profile_xml([]),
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
            _profile_xml([]),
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
                _profile_xml([("Shared.Package", (1, 0, 0, 0))]),
                encoding="utf-8",
            )
            (profiles_root / f"Only{version.replace('.', '')}.profile").write_text(
                _profile_xml([]),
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
            _profile_xml([]),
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


if __name__ == "__main__":
    unittest.main()
