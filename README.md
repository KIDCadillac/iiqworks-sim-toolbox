# iiQWorks.Sim Plugin Toolbox

面向 iiQWorks.Sim 的本地桌面工具箱，用于管理 KOP 软件包配置、检查软件包兼容性、读取许可证状态和辅助访问 Cockpit 软件仓库。

> 本项目是独立工程辅助工具，不是 KUKA 官方产品，也不会绕过官方登录、许可证或软件包授权机制。

## 主要功能

- 自动识别本机 iiQWorks.Sim 1.2、1.3 及其完整产品小版本。
- 查看和快速切换彼此隔离的 KOP 配置。
- 打开配置目录，安装或从当前配置移除 `.kop` 软件包。
- 读取软件包精确版本、SHA-256、KRC 与 iiQWorks.Sim 依赖范围。
- 统一管理本地软件包仓库，并显示配置引用关系。
- 读取 Cockpit 官方在线目录，按名称与类型筛选，查看可选精确版本、介绍、发行说明、文档和依赖项。
- 批量请求 Cockpit 下载并校验落盘文件；不会自动安装下载内容。
- 读取许可证状态，辅助切换独立密钥、网络服务器、账号凭据和借用状态。
- 许可证高风险操作具有 5 秒警示、口令确认、审计日志、缓存备份与回滚。
- 从 GitHub Release 检查新版本，校验 ZIP 和程序 SHA-256 后安装；失败时保留并重启上一版本。

## Cockpit 在线目录为什么需要后台服务

浏览器登录只完成 KUKA 账号授权。在线目录和下载由本机 `iiQWorks.Cockpit` 的官方后台服务提供认证 API，因此：

- Cockpit 可以不显示主窗口，但其后台服务必须运行。
- 未登录或服务不可用时，工具箱会优先读取 Cockpit 官方索引缓存。
- 缓存通常只有名称、类型、版本、标签和校验值；完整介绍、依赖与下载仍需要官方后台服务和有效登录。
- 工具箱不会复制浏览器 Cookie、绕过登录或直接调用未授权下载地址。

## 安装

1. 在 [Releases](https://github.com/KIDCadillac/iiqworks-sim-toolbox/releases) 下载最新的 `IiqWorksToolbox-*-portable.zip`。
2. 解压到普通文件夹。
3. 运行 `Install.cmd`。
4. 从桌面快捷方式打开“iiQWorks 插件工具箱”。

运行环境：

- Windows 10 或更高版本
- .NET Framework 4.8
- 对应版本的 iiQWorks.Sim（未安装时仍可打开工具箱并手动设置路径）

## 安全说明

- 工具启动时只读取状态，不会自动切换配置或修改许可证。
- 重要许可证操作需要阅读风险提示、等待 5 秒并输入操作确认口令 `kuka`。
- 该口令用于防误触，不是安全边界；Windows 管理员权限仍由系统 UAC 控制。
- 许可证缓存压缩包可能包含登录会话信息，应存放在受控目录，不应上传到 GitHub 或发送给无关人员。
- 审计日志不会记录产品密钥、操作口令或完整本机路径。

更多边界见 [SECURITY.md](SECURITY.md) 与 [PRIVACY.md](PRIVACY.md)。

## 从源码构建

需要 Visual Studio 2022（含 .NET Framework 4.8 开发工具）和 Python 3。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
python .\tests\test_toolbox.py -v
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1 -SkipBuild
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\smoke_package.ps1
```

生成发布材料：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\release.ps1
```

该脚本会执行构建、自动测试、便携包安装/卸载冒烟测试，并生成：

- `dist/IiqWorksToolbox-<version>-portable.zip`
- `dist/SHA256SUMS.txt`
- `update/latest.json`

## 项目结构

- `src/IiqWorksToolbox/`：WinForms 主程序。
- `packaging/IiqWorksToolbox.Portable/`：便携安装与卸载脚本。
- `scripts/`：构建、打包、安装和发布脚本。
- `tests/`：命令行集成测试与隔离安装冒烟测试。
- `update/latest.json`：稳定通道更新清单。

## 维护与支持

梁晁旭 · chaoxu.liang@kuka.com

## 许可

本仓库当前未授予开源许可证。除非仓库后续明确添加许可证，否则保留所有权利。
