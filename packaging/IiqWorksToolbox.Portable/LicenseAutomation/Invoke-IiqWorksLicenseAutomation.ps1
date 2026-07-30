[CmdletBinding()]
param(
    [ValidateSet(
        'Menu',
        'Status',
        'SingleMachine',
        'OnlineAccount',
        'NetworkServer',
        'DisableNetworkServer',
        'BorrowOffline',
        'ReturnOffline',
        'Synchronize',
        'Renew',
        'ResetCacheAndOpen',
        'ImportCacheAndOpen',
        'OpenLicensePage'
    )]
    [string] $Operation = 'Menu',
    [string] $Server,
    [string] $Product,
    [string] $ArchivePath,
    [ValidateRange(1, 365)]
    [int] $Days = 30,
    [string] $ToolboxPath,
    [switch] $NoOpenPage,
    [switch] $Elevated
)

$ErrorActionPreference = 'Stop'

function Get-ToolboxExecutable {
    param([string] $ExplicitPath)

    if (-not [string]::IsNullOrWhiteSpace($ExplicitPath)) {
        $resolved = [IO.Path]::GetFullPath($ExplicitPath)
        if (-not (Test-Path -LiteralPath $resolved -PathType Leaf)) {
            throw "未找到工具箱程序：$resolved"
        }
        return $resolved
    }

    $candidateRoots = @(
        $PSScriptRoot
        (Split-Path -Parent $PSScriptRoot)
        (Join-Path (
            [Environment]::GetFolderPath('LocalApplicationData')
        ) 'Programs\IiqWorksToolbox')
    ) | Select-Object -Unique
    $candidates = @()
    foreach ($root in $candidateRoots) {
        if (-not (Test-Path -LiteralPath $root -PathType Container)) {
            continue
        }
        $portable = Join-Path $root 'IiqWorksToolbox.exe'
        if (Test-Path -LiteralPath $portable -PathType Leaf) {
            $candidates += Get-Item -LiteralPath $portable
        }
        $candidates += @(
            Get-ChildItem -LiteralPath $root -File `
                -Filter 'IiqWorksToolbox-*.exe' `
                -ErrorAction SilentlyContinue
        )
    }

    $selected = $candidates |
        Sort-Object {
            try {
                [version] $_.VersionInfo.FileVersion
            } catch {
                [version] '0.0.0.0'
            }
        } -Descending |
        Select-Object -First 1
    if (-not $selected) {
        throw '未下载/未安装 iiQWorks.Sim 插件工具箱。'
    }
    return $selected.FullName
}

function ConvertTo-QuotedArgument {
    param([string] $Value)

    if ($null -eq $Value) {
        return '""'
    }
    return '"' + $Value.Replace('"', '\"') + '"'
}

function Test-IsAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator
    )
}

function Start-ElevatedAutomation {
    param(
        [string] $SelectedOperation,
        [string] $Executable
    )

    $arguments = @(
        '-NoProfile'
        '-ExecutionPolicy'
        'Bypass'
        '-File'
        (ConvertTo-QuotedArgument $PSCommandPath)
        '-Operation'
        $SelectedOperation
        '-Days'
        $Days.ToString([Globalization.CultureInfo]::InvariantCulture)
        '-ToolboxPath'
        (ConvertTo-QuotedArgument $Executable)
        '-Elevated'
    )
    if (-not [string]::IsNullOrWhiteSpace($Server)) {
        $arguments += @('-Server', (ConvertTo-QuotedArgument $Server))
    }
    if (-not [string]::IsNullOrWhiteSpace($Product)) {
        $arguments += @('-Product', (ConvertTo-QuotedArgument $Product))
    }
    if (-not [string]::IsNullOrWhiteSpace($ArchivePath)) {
        $arguments += @('-ArchivePath', (ConvertTo-QuotedArgument $ArchivePath))
    }
    if ($NoOpenPage) {
        $arguments += '-NoOpenPage'
    }

    $process = Start-Process -FilePath 'powershell.exe' `
        -ArgumentList ($arguments -join ' ') `
        -Verb RunAs `
        -Wait `
        -PassThru
    return $process.ExitCode
}

function Invoke-ToolboxReadOnly {
    param(
        [string] $Executable,
        [string] $Arguments
    )

    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $Executable
    $startInfo.Arguments = $Arguments
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $startInfo
    [void] $process.Start()
    $output = $process.StandardOutput.ReadToEnd()
    $errorOutput = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    return [pscustomobject] @{
        ExitCode = $process.ExitCode
        Output = $output
        Error = $errorOutput
    }
}

function Invoke-ProtectedOperation {
    param(
        [string] $Executable,
        [string] $AutomationOperation
    )

    $requestRoot = Join-Path ([IO.Path]::GetTempPath()) 'IiqWorksToolbox'
    New-Item -ItemType Directory -Path $requestRoot -Force | Out-Null
    $requestPath = Join-Path $requestRoot (
        'license-request-' + [guid]::NewGuid().ToString('N') + '.json'
    )
    $request = [ordered] @{
        Operation = $AutomationOperation
        Server = $Server
        Product = $Product
        ArchivePath = $ArchivePath
        Days = $Days
    }
    [IO.File]::WriteAllText(
        $requestPath,
        ($request | ConvertTo-Json -Depth 3),
        (New-Object Text.UTF8Encoding($false))
    )

    $securePassword = Read-Host `
        '请输入许可证操作密码（完全小写 kuka）' `
        -AsSecureString
    $passwordPointer = [IntPtr]::Zero
    $plainPassword = $null
    try {
        $passwordPointer = [Runtime.InteropServices.Marshal]::
            SecureStringToBSTR($securePassword)
        $plainPassword = [Runtime.InteropServices.Marshal]::
            PtrToStringBSTR($passwordPointer)

        $startInfo = New-Object Diagnostics.ProcessStartInfo
        $startInfo.FileName = $Executable
        $startInfo.Arguments =
            '--license-automation ' +
            (ConvertTo-QuotedArgument $requestPath)
        $startInfo.UseShellExecute = $false
        $startInfo.CreateNoWindow = $true
        $startInfo.RedirectStandardInput = $true
        $startInfo.RedirectStandardOutput = $true
        $startInfo.RedirectStandardError = $true
        $process = New-Object Diagnostics.Process
        $process.StartInfo = $startInfo
        [void] $process.Start()
        $process.StandardInput.WriteLine($plainPassword)
        $process.StandardInput.Close()
        $plainPassword = $null
        $output = $process.StandardOutput.ReadToEnd()
        $errorOutput = $process.StandardError.ReadToEnd()
        $process.WaitForExit()
        return [pscustomobject] @{
            ExitCode = $process.ExitCode
            Output = $output
            Error = $errorOutput
        }
    } finally {
        $plainPassword = $null
        if ($passwordPointer -ne [IntPtr]::Zero) {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR(
                $passwordPointer
            )
        }
        if (Test-Path -LiteralPath $requestPath -PathType Leaf) {
            Remove-Item -LiteralPath $requestPath -Force
        }
    }
}

function Show-LicenseRiskWarning {
    param([string] $ActionName)

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing

    $form = New-Object Windows.Forms.Form
    $form.Text = '许可证操作安全确认'
    $form.ClientSize = New-Object Drawing.Size(620, 380)
    $form.StartPosition = 'CenterScreen'
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $false
    $form.BackColor = [Drawing.Color]::FromArgb(15, 20, 27)
    $form.ForeColor = [Drawing.Color]::FromArgb(232, 239, 246)

    $title = New-Object Windows.Forms.Label
    $title.Location = New-Object Drawing.Point(24, 20)
    $title.Size = New-Object Drawing.Size(570, 34)
    $title.Font = New-Object Drawing.Font(
        'Microsoft YaHei UI',
        13,
        [Drawing.FontStyle]::Bold
    )
    $title.ForeColor = [Drawing.Color]::FromArgb(245, 190, 67)
    $title.Text = '即将执行：' + $ActionName
    $form.Controls.Add($title)

    $body = New-Object Windows.Forms.Label
    $body.Location = New-Object Drawing.Point(24, 68)
    $body.Size = New-Object Drawing.Size(570, 192)
    $body.Font = New-Object Drawing.Font('Microsoft YaHei UI', 9.5)
    $body.Text = @'
许可证属于高风险配置。随意切换、删除或导入错误缓存，可能造成：

• iiQWorks.Sim 或许可证界面无法启动；
• 借用的许可证无法正常归还，占用许可证席位；
• 在线、离线、单机模式状态不一致。

继续前请关闭 iiQWorks.Sim、Visual Components Engine 和许可证窗口。
本工具不会删除 AppLicense 或 Cockpit 登录数据；缓存 ZIP 可能含登录会话，请妥善保管。
'@
    $form.Controls.Add($body)

    $confirm = New-Object Windows.Forms.CheckBox
    $confirm.Location = New-Object Drawing.Point(27, 274)
    $confirm.Size = New-Object Drawing.Size(560, 28)
    $confirm.Text = '我已阅读并确认本次操作，且知道如何使用备份恢复'
    $confirm.ForeColor = $form.ForeColor
    $confirm.BackColor = $form.BackColor
    $form.Controls.Add($confirm)

    $continue = New-Object Windows.Forms.Button
    $continue.Location = New-Object Drawing.Point(354, 318)
    $continue.Size = New-Object Drawing.Size(116, 38)
    $continue.Enabled = $false
    $continue.DialogResult = [Windows.Forms.DialogResult]::OK
    $form.Controls.Add($continue)

    $cancel = New-Object Windows.Forms.Button
    $cancel.Location = New-Object Drawing.Point(478, 318)
    $cancel.Size = New-Object Drawing.Size(116, 38)
    $cancel.Text = '取消'
    $cancel.DialogResult = [Windows.Forms.DialogResult]::Cancel
    $form.Controls.Add($cancel)
    $form.CancelButton = $cancel
    $form.AcceptButton = $continue

    $remaining = 5
    $continue.Text = '请阅读（5）'
    $timer = New-Object Windows.Forms.Timer
    $timer.Interval = 1000
    $timer.Add_Tick({
        $remaining--
        if ($remaining -le 0) {
            $timer.Stop()
            $continue.Text = '继续'
            $continue.Enabled = $confirm.Checked
        } else {
            $continue.Text = '请阅读（' + $remaining + '）'
        }
    })
    $confirm.Add_CheckedChanged({
        if ($remaining -le 0) {
            $continue.Enabled = $confirm.Checked
        }
    })
    $form.Add_Shown({ $timer.Start() })

    try {
        return $form.ShowDialog() -eq [Windows.Forms.DialogResult]::OK
    } finally {
        $timer.Stop()
        $timer.Dispose()
        $form.Dispose()
    }
}

function Select-LicenseCacheArchive {
    param(
        [ValidateSet('Save', 'Open')]
        [string] $Mode
    )

    Add-Type -AssemblyName System.Windows.Forms
    if ($Mode -eq 'Save') {
        $dialog = New-Object Windows.Forms.SaveFileDialog
        $dialog.Title = '保存许可证界面缓存备份'
        $dialog.Filter = 'ZIP 备份 (*.zip)|*.zip'
        $dialog.AddExtension = $true
        $dialog.DefaultExt = 'zip'
        $dialog.FileName = (
            'iiQWorks-LicenseCache-' +
            (Get-Date -Format 'yyyyMMdd-HHmmss') +
            '.zip'
        )
        $dialog.OverwritePrompt = $true
    } else {
        $dialog = New-Object Windows.Forms.OpenFileDialog
        $dialog.Title = '选择许可证界面缓存备份'
        $dialog.Filter = 'iiQWorks 缓存 ZIP (*.zip)|*.zip'
        $dialog.CheckFileExists = $true
        $dialog.Multiselect = $false
    }
    try {
        if ($dialog.ShowDialog() -ne [Windows.Forms.DialogResult]::OK) {
            return $null
        }
        return [IO.Path]::GetFullPath($dialog.FileName)
    } finally {
        $dialog.Dispose()
    }
}

function Open-LicensePage {
    param(
        [string] $Executable,
        [string] $PageArgument = '--license-page'
    )

    Start-Process -FilePath $Executable `
        -ArgumentList $PageArgument `
        -WorkingDirectory (Split-Path -Parent $Executable) | Out-Null
}

function Select-Operation {
    Write-Host ''
    Write-Host 'iiQWorks.Sim 许可证自动化' -ForegroundColor Cyan
    Write-Host '----------------------------------------'
    Write-Host ' 1  查看当前许可证模式'
    Write-Host ' 2  切换到单机产品密钥'
    Write-Host ' 3  切换到在线账号 / 订阅'
    Write-Host ' 4  切换到网络许可证服务器'
    Write-Host ' 5  停用网络许可证服务器'
    Write-Host ' 6  借用离线许可证'
    Write-Host ' 7  归还全部离线借用'
    Write-Host ' 8  在线同步许可证'
    Write-Host ' 9  在线续期许可证'
    Write-Host '10  备份清理许可证界面缓存并重新打开'
    Write-Host '11  导入许可证界面缓存 ZIP 并重新打开'
    Write-Host '12  直接打开许可证页面'
    Write-Host ' 0  退出'
    Write-Host ''
    $choice = Read-Host '请选择'
    $map = @{
        '1' = 'Status'
        '2' = 'SingleMachine'
        '3' = 'OnlineAccount'
        '4' = 'NetworkServer'
        '5' = 'DisableNetworkServer'
        '6' = 'BorrowOffline'
        '7' = 'ReturnOffline'
        '8' = 'Synchronize'
        '9' = 'Renew'
        '10' = 'ResetCacheAndOpen'
        '11' = 'ImportCacheAndOpen'
        '12' = 'OpenLicensePage'
        '0' = 'Exit'
    }
    if (-not $map.ContainsKey($choice)) {
        throw '选择无效。'
    }
    return $map[$choice]
}

try {
    $toolbox = Get-ToolboxExecutable -ExplicitPath $ToolboxPath
    if ($Operation -eq 'Menu') {
        $Operation = Select-Operation
    }
    if ($Operation -eq 'Exit') {
        exit 0
    }

    if ($Operation -eq 'NetworkServer' -and
        [string]::IsNullOrWhiteSpace($Server)) {
        $Server = Read-Host '请输入网络许可证服务器（host:port）'
    }
    if ($Operation -eq 'BorrowOffline') {
        if ([string]::IsNullOrWhiteSpace($Product)) {
            $Product = Read-Host '请输入要借用的产品名称或产品密钥'
        }
        $dayText = Read-Host "借用天数（1-365，默认 $Days）"
        if (-not [string]::IsNullOrWhiteSpace($dayText)) {
            $parsedDays = 0
            if (-not [int]::TryParse($dayText, [ref] $parsedDays) -or
                $parsedDays -lt 1 -or
                $parsedDays -gt 365) {
                throw '借用天数必须是 1 到 365 的整数。'
            }
            $Days = $parsedDays
        }
    }
    if ($Operation -eq 'ResetCacheAndOpen' -and
        [string]::IsNullOrWhiteSpace($ArchivePath)) {
        $ArchivePath = Select-LicenseCacheArchive -Mode Save
        if ([string]::IsNullOrWhiteSpace($ArchivePath)) {
            Write-Host '已取消，未修改任何文件。' -ForegroundColor Yellow
            exit 0
        }
    }
    if ($Operation -eq 'ImportCacheAndOpen' -and
        [string]::IsNullOrWhiteSpace($ArchivePath)) {
        $ArchivePath = Select-LicenseCacheArchive -Mode Open
        if ([string]::IsNullOrWhiteSpace($ArchivePath)) {
            Write-Host '已取消，未修改任何文件。' -ForegroundColor Yellow
            exit 0
        }
    }

    if ($Operation -eq 'Status') {
        $statusResult = Invoke-ToolboxReadOnly `
            -Executable $toolbox `
            -Arguments '--license-modes'
        if ($statusResult.ExitCode -ne 0) {
            throw (
                '读取许可证模式失败：' +
                $statusResult.Error.Trim()
            )
        }
        $status = $statusResult.Output | ConvertFrom-Json
        Write-Host ''
        Write-Host ('当前模式：' + $status.current) -ForegroundColor Green
        foreach ($mode in $status.modes) {
            Write-Host (
                '{0,-18} {1}' -f $mode.name, $mode.state
            )
        }
        if ($status.borrowedLicenses.Count -gt 0) {
            Write-Host ''
            Write-Host '离线借用：'
            foreach ($borrowed in $status.borrowedLicenses) {
                Write-Host (
                    '  #{0}  {1}  到期 {2}' -f
                    $borrowed.index,
                    $borrowed.productName,
                    $borrowed.expiration
                )
            }
        }
        exit 0
    }

    if ($Operation -eq 'OpenLicensePage') {
        Open-LicensePage -Executable $toolbox
        exit 0
    }

    $operationMap = @{
        SingleMachine = 'single-machine'
        OnlineAccount = 'online-account'
        NetworkServer = 'network-server'
        DisableNetworkServer = 'disable-network-server'
        BorrowOffline = 'borrow-offline'
        ReturnOffline = 'return-offline'
        Synchronize = 'synchronize'
        Renew = 'renew'
        ResetCacheAndOpen = 'reset-cache'
        ImportCacheAndOpen = 'import-cache'
    }
    $requiresElevation = $Operation -notin @(
        'ResetCacheAndOpen',
        'ImportCacheAndOpen'
    )
    if ($requiresElevation -and
        -not $Elevated -and
        -not (Test-IsAdministrator)) {
        $elevatedExit = Start-ElevatedAutomation `
            -SelectedOperation $Operation `
            -Executable $toolbox
        exit $elevatedExit
    }

    $actionNames = @{
        SingleMachine = '切换到单机产品密钥模式'
        OnlineAccount = '切换到在线账号 / 订阅模式'
        NetworkServer = '切换到网络许可证服务器'
        DisableNetworkServer = '停用网络许可证服务器'
        BorrowOffline = '借用离线许可证'
        ReturnOffline = '归还全部离线借用许可证'
        Synchronize = '同步许可证'
        Renew = '续期许可证'
        ResetCacheAndOpen = '备份并重置许可证界面缓存'
        ImportCacheAndOpen = '导入许可证界面缓存 ZIP'
    }
    if (-not (Show-LicenseRiskWarning -ActionName $actionNames[$Operation])) {
        Write-Host '已取消，未修改许可证配置。' -ForegroundColor Yellow
        exit 0
    }

    $result = Invoke-ProtectedOperation `
        -Executable $toolbox `
        -AutomationOperation $operationMap[$Operation]
    if ([string]::IsNullOrWhiteSpace($result.Output)) {
        throw (
            '许可证操作没有返回结果。' +
            $(if ($result.Error) { ' ' + $result.Error.Trim() } else { '' })
        )
    }
    $payload = $result.Output | ConvertFrom-Json
    if (-not $payload.success) {
        Write-Host ''
        Write-Host $payload.message -ForegroundColor Red
        exit $(if ($result.ExitCode -eq 0) { 9 } else { $result.ExitCode })
    }

    Write-Host ''
    Write-Host $payload.message -ForegroundColor Green
    if (-not [string]::IsNullOrWhiteSpace($payload.backupPath)) {
        Write-Host ('可恢复备份：' + $payload.backupPath)
    }

    if (-not $NoOpenPage) {
        $page = if ($Operation -in @(
            'NetworkServer',
            'DisableNetworkServer',
            'BorrowOffline',
            'ReturnOffline'
        )) {
            '--license-network-page'
        } elseif ($Operation -in @(
            'ResetCacheAndOpen',
            'ImportCacheAndOpen'
        )) {
            '--license-maintenance-page'
        } else {
            '--license-page'
        }
        Open-LicensePage -Executable $toolbox -PageArgument $page
    }
    exit 0
} catch {
    Write-Host ''
    Write-Host ('操作失败：' + $_.Exception.Message) -ForegroundColor Red
    exit 10
}
