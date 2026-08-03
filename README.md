# iiQWorks.Sim Plugin Toolbox

面向 iiQWorks.Sim 的本地桌面工具箱，用于管理 KOP 软件包配置、检查软件包兼容性、读取许可证状态和辅助访问 Cockpit 软件仓库。

> 本项目是独立工程辅助工具，不是 KUKA 官方产品，也不会绕过官方登录、许可证或软件包授权机制。

## 主要功能

- 自动识别本机 iiQWorks.Sim 1.2、1.3 及其完整产品小版本。
- 查看和快速切换彼此隔离的 KOP 配置，并支持新建、复制、重命名和可恢复删除。
- 打开配置目录，安装或从当前配置移除 `.kop` 软件包。
- 读取软件包精确版本、SHA-256、KRC 与 iiQWorks.Sim 依赖范围。
- 统一管理本地软件包仓库，并显示配置引用关系。
- 读取 Cockpit 官方在线目录，按名称与类型筛选，查看可选精确版本、介绍、发行说明、文档和依赖项。
- 批量请求 Cockpit 下载并校验落盘文件；不会自动安装下载内容。
- 读取许可证状态，辅助切换独立密钥、网络服务器、账号凭据和借用状态。
- 每次离开后重新进入许可证页面都会显示 5 秒安全提示；只读刷新不需要操作口令。
- 真正执行高风险许可证操作时会再次显示倒计时确认，并要求输入操作口令。
- 自动识别 KUKA.DeviceManager，并按“Controller Manager 主机 → 控制器实例 → 实例用户”显式绑定诊断目标。
- KDM 主机只来自 Cockpit 官方 Workspace；本机统一显示为 `localhost:5018`。认证引导完成前，实时读取和诊断报告操作保持禁用。
- 可在工程已保存并关闭后，手动结束残留的 `VisualComponents.Engine`；操作默认取消，多实例默认不选，并在结束前复核用户、名称、安装路径、会话和启动时间。
- 分别检测 iiQWorks.Cockpit 与 KUKA.DeviceManager；没有安装对应软件时，相关在线下载或设备诊断功能保持禁用并明确提示。
- 从 GitHub Release 检查新版本，校验 ZIP 和程序 SHA-256 后安装；失败时保留并重启上一版本。

## Cockpit 在线目录为什么需要后台服务

浏览器登录只完成 KUKA 账号授权。在线目录和下载由本机 `iiQWorks.Cockpit` 的官方后台服务提供认证 API，因此：

- Cockpit 可以不显示主窗口，但其后台服务必须运行。
- 未登录或服务不可用时，工具箱会优先读取 Cockpit 官方索引缓存。
- 官方索引缓存可离线提供名称、类型、精确版本、标签和校验值。
- 已经在工具箱中成功读取过的介绍、文档、发行说明、文件名和依赖范围，会写入工具箱自己的只读元数据缓存，Cockpit 关闭后仍可查看。
- 从未读取过的完整详情与实际下载仍需要官方后台服务和有效登录；工具箱的元数据缓存不保存令牌、Cookie 或账号凭据。
- 工具箱不会复制浏览器 Cookie、绕过登录或直接调用未授权下载地址。

## 安装

1. 在 [Releases](https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases) 的 Latest 发布中下载 `IiqWorksToolbox-V2-Preview-*.zip`。
2. 解压到普通文件夹。
3. 在解压目录运行 `Install-V2-Preview.ps1`。
4. 从桌面快捷方式打开“iiQWorks 插件工具箱 V2 预览”。

Latest 包名和快捷方式暂时保留 `Preview` 字样，仅用于兼容已经安装的旧 V2
Preview 在线升级链；GitHub Release 本身可以是非 Prerelease Latest。

运行环境：

- Windows 10 或更高版本
- .NET Framework 4.8
- 对应版本的 iiQWorks.Sim（未安装时仍可打开工具箱并手动设置路径）

## 安全说明

- 工具启动时只读取状态，不会自动切换配置或修改许可证。
- 重要许可证操作需要阅读风险提示、等待 5 秒并输入操作确认口令 `kuka`。
- 该口令用于防误触，不是安全边界；Windows 管理员权限仍由系统 UAC 控制。
- DeviceManager 地址、用户名和密码只保留在当前窗口内，不保存到工具箱设置、审计日志或诊断包元数据。
- DeviceManager 删除实例、修改网络、恢复出厂等高风险能力不会作为无保护的一键操作开放。
- VC Engine 清理不会结束 Launcher、Headless、脚本运行器、名称相似进程或未明确选择的实例。
- 许可证缓存压缩包可能包含登录会话信息，应存放在受控目录，不应上传到 GitHub 或发送给无关人员。
- 审计日志不会记录产品密钥、操作口令或完整本机路径。

更多边界见 [SECURITY.md](SECURITY.md) 与 [PRIVACY.md](PRIVACY.md)。

## 从源码构建

需要 Visual Studio 2022（含 .NET Framework 4.8 开发工具）和 Python 3。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python .\tests\test_toolbox.py -v
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package-v2-preview.ps1 -SkipBuild
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\smoke_v2_preview_package.ps1
```

生成普通 V2 Preview 发布材料：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\release.ps1 `
  -Channel preview -PreviewIteration 1
```

生成准备标记为 GitHub 非 Prerelease、Latest 的 V2 发布材料：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\release.ps1 `
  -Channel preview -LatestRelease
```

`-LatestRelease` 只把候选 Tag 从 `v<version>-preview.<iteration>` 改为
`v<version>`；脚本本身不会发布 Release，也不会更改更新清单。发布者仍须在
GitHub 上明确设置 `prerelease=false` 和 Latest，并在公开附件回下载验证通过后
再提交清单。

当前 `main` 的发布脚本仍只接受显式 `-Channel preview`，并要求干净的
`main` 与 `origin/main` 完全一致。即使使用 `-LatestRelease`，候选清单通道、
ZIP 文件名、包内产品身份、程序名和安装器仍保持 V2 Preview；这是让现有 V2
Preview 客户端发现并安装 `1.14.0.0` 的兼容桥，不代表恢复 V1 稳定发布链。
脚本不会生成 V1 稳定包或 `candidate-latest.json`，也不会写入
`update/latest.json`。V1 只保留在冻结分支和现有稳定发布中。

脚本会运行构建、完整测试，并直接解压、校验和安装/卸载冒烟测试最终 ZIP，
然后生成：

- `dist/IiqWorksToolbox-V2-Preview-<version>.zip`
- `dist/SHA256SUMS.txt`
- `dist/candidate-v2-preview.json`

普通 Preview 命令生成的 `dist/candidate-v2-preview.json` 对应标签
`v<version>-preview.<iteration>`；带 `-LatestRelease` 时对应 `v<version>`。
上传并重新核对公开附件后，才允许将候选内容写入
`update/v2-preview.json`；V1 继续读取且不得改写 `update/latest.json`。
后续 Preview 发布必须同时提高四段文件版本；仅增加 Preview 迭代号而保持
相同文件版本时，`System.Version` 比较不会把它识别为可用更新。

## V1 冻结说明

`1.12.1.0` 是功能验证阶段的 V1 冻结候选。确定性测试覆盖配置、仓库、
Cockpit 下载协议、许可证安全边界、KDM 发现与 VC Engine 清理边界；真实
Cockpit 登录下载、KDM 认证后实时/报告流程和实际结束 VC 进程仍属于人工门禁。

## 项目结构

- `src/IiqWorksToolbox/`：WinForms 主程序。
- `packaging/IiqWorksToolbox.Portable/`：便携安装与卸载脚本。
- `scripts/`：构建、打包、安装和发布脚本。
- `tests/`：命令行集成测试与隔离安装冒烟测试。
- `update/latest.json`：稳定通道更新清单。
- `update/v2-preview.json`：V2 Preview 兼容更新清单（仅在对应公开 Release
  资产回下载验证通过后发布；该 Release 可以是 Prerelease，也可以是兼容桥
  所用的非 Prerelease Latest）。

## 维护与支持

chaoxu.liang@kuka.com

## 许可

本仓库当前未授予开源许可证。除非仓库后续明确添加许可证，否则保留所有权利。
