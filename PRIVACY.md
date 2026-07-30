# 隐私与本地数据

工具箱默认在本机处理数据，不上传工程、许可证或日志。

## 可能读取的数据

- iiQWorks.Sim 安装版本、用户配置路径和 KOP 配置。
- KOP 文件名、版本、依赖、大小和 SHA-256。
- 官方许可工具返回的脱敏状态。
- Cockpit 本地服务提供的在线目录及本地索引缓存。

## 本地写入

- 工具设置：`%LOCALAPPDATA%\IiqWorksToolbox\`
- 更新缓存：`%LOCALAPPDATA%\IiqWorksToolbox\Updates\`
- 审计日志：由工具“日志”按钮打开的本地目录。
- 配置备份：位于对应 iiQWorks.Sim 用户目录内的 `.toolbox-backups\`。

## 不记录的内容

- 产品密钥明文
- 操作确认口令
- 浏览器 Cookie、账号密码或访问令牌
- 未经用户选择的许可证缓存内容

用户导出的许可证缓存 ZIP 可能含登录会话数据，必须按敏感文件管理。
