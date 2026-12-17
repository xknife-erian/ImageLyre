<#
.SYNOPSIS
    G2 只读治理的 CLI 与受限模式冒烟脚本。

.DESCRIPTION
    按 smoke-m1 的风格运行五项：plugins JSON、platform JSON、plugins --text、治理钩子、受限模式。
    受限模式临时把输出目录里的 Platform.dll 改名为 .bak，finally 恢复；任一项失败也会先恢复再退出。
    脚本会打印每项 PASS/FAIL，并在最后汇总。

.NOTES
    运行方式：pwsh scripts/qa/smoke-g2.ps1 [-Configuration Debug]
    前置：先 dotnet build src/ImageLyre.slnx。
    退出码：0 表示全部 PASS；1 表示至少一项 FAIL。
#>

#Requires -Version 7.0

param(
    [string]$Configuration = 'Debug'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$appDir = Join-Path $script:repoRoot "src\App\ImageLyre.App\bin\$Configuration\net10.0"
$app = Join-Path $appDir 'ImageLyre.App.exe'

$results = [System.Collections.Generic.List[object]]::new()

function Add-Result {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][bool]$Pass,
        [Parameter(Mandatory)][string]$Reason,
        [string[]]$Details = @()
    )

    $results.Add([pscustomobject]@{
        Name = $Name
        Pass = $Pass
        Reason = $Reason
        Details = $Details
    })
}

function Invoke-App {
    param(
        [string[]]$Arguments = @(),
        [hashtable]$Environment = @{}
    )

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new($app)
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $startInfo.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    foreach ($argument in $Arguments) {
        $startInfo.ArgumentList.Add($argument)
    }

    foreach ($key in $Environment.Keys) {
        $startInfo.Environment[$key] = [string]$Environment[$key]
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $stdoutBuffer = [System.IO.MemoryStream]::new()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $stdoutTask = $process.StandardOutput.BaseStream.CopyToAsync($stdoutBuffer)
    [void]$process.WaitForExit()
    [void]$stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $stdoutBytes = $stdoutBuffer.ToArray()
    $stdout = [System.Text.Encoding]::UTF8.GetString($stdoutBytes)

    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        StdOut = $stdout
        StdOutBytes = $stdoutBytes
        StdErr = $stderr
    }
}

if (-not (Test-Path -LiteralPath $app)) {
    Write-Host "FAIL 前置：找不到 $app；先运行 dotnet build src/ImageLyre.slnx。" -ForegroundColor Red
    exit 1
}

# 1. plugins JSON
$plugins = Invoke-App -Arguments @('plugins')
$details = [System.Collections.Generic.List[string]]::new()
try {
    $pluginJson = $plugins.StdOut | ConvertFrom-Json
}
catch {
    $pluginJson = $null
    $details.Add("JSON 解析失败：$($_.Exception.Message)")
}

if ($plugins.ExitCode -ne 0) {
    $details.Add("退出码为 $($plugins.ExitCode)，应为 0。")
}
if ([string]::IsNullOrWhiteSpace($plugins.StdOut)) {
    $details.Add('stdout 为空。')
}
if ($plugins.StdOutBytes.Length -ge 3 -and
    $plugins.StdOutBytes[0] -eq 0xEF -and
    $plugins.StdOutBytes[1] -eq 0xBB -and
    $plugins.StdOutBytes[2] -eq 0xBF) {
    $details.Add('stdout 首字节是 EF BB BF（BOM）。')
}
if ($null -ne $pluginJson) {
    if ($pluginJson.schema -ne 'lyre.cli/v1') {
        $details.Add("schema 为 '$($pluginJson.schema)'，应为 'lyre.cli/v1'。")
    }
    if ($pluginJson.command -ne 'plugins') {
        $details.Add("command 为 '$($pluginJson.command)'，应为 'plugins'。")
    }
    if ($pluginJson.ok -ne $true) {
        $details.Add("ok 为 '$($pluginJson.ok)'，应为 True。")
    }
    if (@($pluginJson.data.plugins).Count -eq 0) {
        $details.Add('data.plugins 为空。')
    }
    if ($pluginJson.data.restricted.isRestricted -ne $false) {
        $details.Add("restricted.isRestricted 为 '$($pluginJson.data.restricted.isRestricted)'，应为 False。")
    }
}

Add-Result -Name '1. plugins JSON' -Pass ($details.Count -eq 0) `
    -Reason 'plugins 信封、插件列表、受限状态与无 BOM 检查。' -Details @($details)

# 2. platform JSON
$platform = Invoke-App -Arguments @('platform')
$details = [System.Collections.Generic.List[string]]::new()
try {
    $platformJson = $platform.StdOut | ConvertFrom-Json
}
catch {
    $platformJson = $null
    $details.Add("JSON 解析失败：$($_.Exception.Message)")
}

if ($platform.ExitCode -ne 0) {
    $details.Add("退出码为 $($platform.ExitCode)，应为 0。")
}
if ($null -ne $platformJson) {
    if ($platformJson.schema -ne 'lyre.cli/v1') {
        $details.Add("schema 为 '$($platformJson.schema)'，应为 'lyre.cli/v1'。")
    }
    if ($platformJson.command -ne 'platform') {
        $details.Add("command 为 '$($platformJson.command)'，应为 'platform'。")
    }
    if ($platformJson.ok -ne $true) {
        $details.Add("ok 为 '$($platformJson.ok)'，应为 True。")
    }
    if ([string]::IsNullOrWhiteSpace([string]$platformJson.data.os)) {
        $details.Add('data.os 为空。')
    }
    if (@($platformJson.data.capabilities).Count -ne 8) {
        $details.Add("capabilities 为 $(@($platformJson.data.capabilities).Count) 项，应为 8 项。")
    }
}

Add-Result -Name '2. platform JSON' -Pass ($details.Count -eq 0) `
    -Reason 'platform 信封、OS、八项能力矩阵检查。' -Details @($details)

# 3. plugins --text
$text = Invoke-App -Arguments @('plugins', '--text')
$details = [System.Collections.Generic.List[string]]::new()
if ($text.ExitCode -ne 0) {
    $details.Add("退出码为 $($text.ExitCode)，应为 0。")
}
if (-not $text.StdOut.Contains('插件治理', [System.StringComparison]::Ordinal)) {
    $details.Add('stdout 缺少「插件治理」。')
}
if (-not $text.StdOut.Contains('lyre.feature.plugins', [System.StringComparison]::Ordinal)) {
    $details.Add('stdout 缺少 lyre.feature.plugins。')
}
if (-not $text.StdOut.Contains('名称: 插件中心', [System.StringComparison]::Ordinal)) {
    $details.Add('stdout 缺少插件中心名称。')
}

Add-Result -Name '3. plugins --text' -Pass ($details.Count -eq 0) `
    -Reason '文本模式输出插件清单与插件中心 Id/名称检查。' -Details @($details)

# 4. governance hook
$hook = Invoke-App -Arguments @('--dev') -Environment @{
    LYRE_SMOKE_GOVERNANCE = '1'
    LYRE_SMOKE_CLOSE_MS = '1800'
}
$details = [System.Collections.Generic.List[string]]::new()
if ($hook.ExitCode -ne 0) {
    $details.Add("退出码为 $($hook.ExitCode)，应为 0。")
}
if (-not $hook.StdErr.Contains('冒烟：治理条目=', [System.StringComparison]::Ordinal)) {
    $details.Add('stderr 缺少治理钩子行。')
}
if (-not $hook.StdErr.Contains('受限=False', [System.StringComparison]::Ordinal)) {
    $details.Add('stderr 缺少「受限=False」。')
}

Add-Result -Name '4. 治理钩子' -Pass ($details.Count -eq 0) `
    -Reason '桌面治理钩子输出条目、受限与诊断数。' -Details @($details)

# 5. restricted mode
$platformOriginal = Join-Path $appDir 'ImageLyre.Module.Platform.dll'
$platformBackup = "$platformOriginal.bak"
$details = [System.Collections.Generic.List[string]]::new()
$restrictedMoved = $false
$restricted = $null

if (-not (Test-Path -LiteralPath $platformOriginal)) {
    $details.Add("找不到 $platformOriginal。")
}
elseif (Test-Path -LiteralPath $platformBackup) {
    $details.Add("备份已存在，拒绝覆盖：$platformBackup")
}
else {
    try {
        Move-Item -LiteralPath $platformOriginal -Destination $platformBackup
        $restrictedMoved = $true
    }
    catch {
        $details.Add("改名 Platform.dll 失败：$($_.Exception.Message)")
    }
}

if ($restrictedMoved) {
    try {
        $restricted = Invoke-App -Arguments @('--dev') -Environment @{
            LYRE_SMOKE_GOVERNANCE = '1'
            LYRE_SMOKE_CLOSE_MS = '1800'
        }
        if ($restricted.ExitCode -ne 0) {
            $details.Add("退出码为 $($restricted.ExitCode)，应为 0。")
        }
        if (-not $restricted.StdErr.Contains('受限=True', [System.StringComparison]::Ordinal)) {
            $details.Add('stderr 缺少「受限=True」。')
        }
        if (-not $restricted.StdErr.Contains('扩展菜单已注册：插件…。', [System.StringComparison]::Ordinal)) {
            $details.Add('stderr 缺少「扩展菜单已注册：插件…。」。')
        }
        if (-not $restricted.StdErr.Contains('Feature 附着注册完毕', [System.StringComparison]::Ordinal)) {
            $details.Add('stderr 缺少「Feature 附着注册完毕」。')
        }
    }
    finally {
        if (Test-Path -LiteralPath $platformBackup) {
            try {
                Move-Item -LiteralPath $platformBackup -Destination $platformOriginal -Force
            }
            catch {
                $details.Add("恢复 Platform.dll 失败：$($_.Exception.Message)")
            }
        }

        if (-not (Test-Path -LiteralPath $platformOriginal)) {
            $details.Add('受限冒烟结束后 Platform.dll 未恢复。')
        }
    }
}

Add-Result -Name '5. 受限模式' -Pass ($details.Count -eq 0) `
    -Reason '移出 Platform.dll 后受限、扩展菜单/Feature 附着与恢复检查。' -Details @($details)

# 6. Platform 恢复后的可见性
$details = [System.Collections.Generic.List[string]]::new()
if (-not (Test-Path -LiteralPath $platformOriginal)) {
    $details.Add('Platform.dll 不存在。')
}
else {
    $afterRestore = Invoke-App -Arguments @('--plugins')
    if ($afterRestore.ExitCode -ne 0) {
        $details.Add("--plugins 退出码为 $($afterRestore.ExitCode)，应为 0。")
    }
    if (-not $afterRestore.StdOut.Contains('lyre.capability.platform', [System.StringComparison]::Ordinal)) {
        $details.Add('--plugins 输出中没有 lyre.capability.platform。')
    }
}

Add-Result -Name '6. Platform 恢复' -Pass ($details.Count -eq 0) `
    -Reason '恢复后 --plugins 仍能看到平台能力插件。' -Details @($details)

$failed = 0
foreach ($result in $results) {
    if ($result.Pass) {
        Write-Host "PASS $($result.Name)：$($result.Reason)" -ForegroundColor Green
    }
    else {
        $failed++
        Write-Host "FAIL $($result.Name)：$($result.Reason)" -ForegroundColor Red
        foreach ($detail in @($result.Details)) {
            Write-Host "     $detail" -ForegroundColor Red
        }
    }
}

if ($failed -gt 0) {
    Write-Host "结果：$failed 项失败。" -ForegroundColor Red
    exit 1
}

Write-Host '结果：6 项全部 PASS。' -ForegroundColor Green
exit 0
