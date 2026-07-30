using System;

namespace IiqWorksToolbox
{
    internal sealed class LicenseAutomationRequest
    {
        public string Operation { get; set; }
        public string Server { get; set; }
        public string Product { get; set; }
        public string ArchivePath { get; set; }
        public int Days { get; set; }
    }

    internal static class LicenseAutomation
    {
        internal static OperationResult Run(
            ToolboxService service,
            LicenseAutomationRequest request)
        {
            if (service == null)
            {
                return OperationResult.Fail("许可证服务未初始化。");
            }
            if (request == null)
            {
                return OperationResult.Fail("许可证自动化请求为空。");
            }

            var operation = (request.Operation ?? string.Empty)
                .Trim()
                .ToLowerInvariant();
            switch (operation)
            {
                case "single-machine":
                    return SwitchToSingleMachine(service);
                case "online-account":
                    return service.SetCredentialLicensingMode(true);
                case "network-server":
                    return SwitchToNetworkServer(service, request.Server);
                case "disable-network-server":
                    return service.ConfigureNetworkLicenseServer("-");
                case "borrow-offline":
                    return service.BorrowLicense(
                        request.Product,
                        request.Days);
                case "return-offline":
                    return service.ReturnAllBorrowedLicenses();
                case "reset-cache":
                    return service.BackupAndResetLicenseUiCaches(
                        service.DiscoverLicenseUiCaches(),
                        request.ArchivePath);
                case "export-cache":
                    return service.ExportLicenseUiCacheArchive(
                        service.DiscoverLicenseUiCaches(),
                        request.ArchivePath);
                case "import-cache":
                    return service.ImportLicenseUiCacheArchive(
                        request.ArchivePath);
                case "synchronize":
                    return service.SynchronizeLicenses();
                case "renew":
                    return service.RenewLicenses();
                default:
                    return OperationResult.Fail(
                        "未知许可证自动化操作：" + request.Operation);
            }
        }

        private static OperationResult SwitchToSingleMachine(
            ToolboxService service)
        {
            if (!service.ReadCredentialLicensingMode().HasValue)
            {
                return OperationResult.Fail(
                    "未找到有效的许可证模式配置，未停用网络许可证服务器。");
            }

            var network = service.ConfigureNetworkLicenseServer("-");
            if (!network.Success)
            {
                return OperationResult.Fail(
                    "无法停用网络许可证服务器，未切换到单机模式：" +
                    network.Message);
            }

            var mode = service.SetCredentialLicensingMode(false);
            if (!mode.Success)
            {
                return OperationResult.Fail(
                    "网络许可证服务器已停用，但单机模式写入失败：" +
                    mode.Message);
            }
            return OperationResult.Ok(
                "已停用网络许可证服务器并切换到独立产品密钥模式。",
                mode.BackupPath);
        }

        private static OperationResult SwitchToNetworkServer(
            ToolboxService service,
            string server)
        {
            if (!service.ReadCredentialLicensingMode().HasValue)
            {
                return OperationResult.Fail(
                    "未找到有效的许可证模式配置，未写入网络服务器。");
            }

            var network = service.ConfigureNetworkLicenseServer(server);
            if (!network.Success)
            {
                return network;
            }

            var mode = service.SetCredentialLicensingMode(false);
            if (!mode.Success)
            {
                return OperationResult.Fail(
                    "网络服务器已保存，但产品密钥模式写入失败：" +
                    mode.Message);
            }
            return OperationResult.Ok(
                "已切换到网络许可证服务器：" + server,
                mode.BackupPath);
        }
    }
}
