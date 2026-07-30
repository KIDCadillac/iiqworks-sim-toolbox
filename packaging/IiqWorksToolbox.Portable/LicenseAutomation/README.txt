iiQWorks.Sim 许可证自动化脚本
===============================

可直接双击对应的 .cmd，也可以运行统一入口：

  Invoke-IiqWorksLicenseAutomation.ps1 -Operation <操作>

操作名称：

  Status
  SingleMachine
  OnlineAccount
  NetworkServer
  DisableNetworkServer
  BorrowOffline
  ReturnOffline
  Synchronize
  Renew
  ResetCacheAndOpen
  ImportCacheAndOpen
  OpenLicensePage

示例：

  powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Invoke-IiqWorksLicenseAutomation.ps1 -Operation NetworkServer -Server license-server.example.invalid:8090

安全规则：

- 修改许可证前必须先阅读 5 秒警示、勾选确认，再输入完全小写的密码 kuka。
- 密码通过标准输入传递，不会写入命令行、请求文件或日志。
- 检测到 iiQWorks.Sim、VisualComponents.Engine 等进程时拒绝修改。
- ResetCacheAndOpen 只处理许可证登录/激活界面的 EBWebView 缓存。
- ResetCacheAndOpen 会让用户选择 ZIP 保存位置，然后再执行可恢复重置。
- ImportCacheAndOpen 只接受本工具生成的 ZIP，导入前会保留当前缓存回滚副本。
- 缓存 ZIP 可能含登录会话信息，请妥善保管，不要随意转发。
- 不会删除 AppLicense 实际许可证。
- Cockpit 登录缓存不在清理范围内。
- 模式切换、网络服务器、借用/归还、同步和续期会请求管理员权限。
