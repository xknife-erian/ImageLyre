# M1 冒烟脚本：无界面清单与桌面 Feature 注册
#
# 用法：pwsh -File scripts/qa/smoke-m1.ps1 [-Configuration Debug]
# 前置：先 dotnet build src/ImageLyre.slnx；脚本不负责构建。
# 判据：五条各输出 PASS（无界面过滤、扫描路线、关于注册、插件面板注册、Feature 数量），任一失败以退出码 1 结束，失败原因打印到 stderr。
# 菜单展开与中英切换由 tests/UnitTest.ImageLyre.UI.Headless 的 headless 测试覆盖，不在本脚本重复。

param(
    [string]$Configuration = 'Debug'
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$app = Join-Path $repoRoot "src/App/ImageLyre.App/bin/$Configuration/net10.0/ImageLyre.App.exe"

if (-not (Test-Path $app)) {
    [Console]::Error.WriteLine("找不到 $app；先运行 dotnet build src/ImageLyre.slnx。")
    exit 1
}

function Invoke-App {
    param(
        [string[]]$Arguments,
        [hashtable]$Environment
    )

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new()
    $startInfo.FileName = $app
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $startInfo.StandardErrorEncoding = [System.Text.Encoding]::UTF8

    foreach ($argument in $Arguments) {
        $startInfo.ArgumentList.Add($argument)
    }

    if ($Environment) {
        foreach ($key in $Environment.Keys) {
            $startInfo.Environment[$key] = [string]$Environment[$key]
        }
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()

    return [pscustomobject]@{
        ExitCode = $process.ExitCode
        StdOut   = $stdout
        StdErr   = $stderr
    }
}

$failures = [System.Collections.Generic.List[string]]::new()
$passed = 0

function Assert-Contains {
    param(
        [string]$Name,
        [string]$Text,
        [string]$Expected
    )

    if ($Text.Contains($Expected, [System.StringComparison]::Ordinal)) {
        Write-Host "PASS $Name：$Expected"
        $script:passed++
        return
    }

    $failures.Add("$Name 缺少「$Expected」")
    Write-Host "FAIL $Name：缺少「$Expected」"
}

# 1. 无界面宿主：Feature 被过滤，stdout 只有清单，退出码 0。
$headless = Invoke-App -Arguments @('--plugins') -Environment @{}
if ($headless.ExitCode -ne 0) {
    $failures.Add("无界面 --plugins 退出码为 $($headless.ExitCode)，应为 0")
}
Assert-Contains -Name '无界面 Feature 过滤' -Text $headless.StdOut -Expected 'Feature 0 个'
Assert-Contains -Name '无界面扫描路线' -Text $headless.StdErr -Expected 'HasUiRoute=False'

# 2. 桌面启动：窗口打开后自动关闭，检查 Feature 注册日志。
$desktop = Invoke-App -Arguments @('--dev') -Environment @{
    LYRE_SMOKE_CLOSE_MS = '2500'
}
if ($desktop.ExitCode -ne 0) {
    $failures.Add("桌面冒烟退出码为 $($desktop.ExitCode)，应为 0")
}
Assert-Contains -Name '关于功能注册' -Text $desktop.StdErr -Expected '关于 Feature 已启动，帮助菜单已注册。'
Assert-Contains -Name '插件面板注册' -Text $desktop.StdErr -Expected '插件面板 Feature 已启动，插件菜单已注册。'
Assert-Contains -Name '桌面 Feature 数量' -Text $desktop.StdErr -Expected 'Feature 附着注册完毕，共 3 个已启动 Feature'

if ($failures.Count -gt 0) {
    Write-Host ''
    Write-Host "结果：$($failures.Count) 项失败。"
    foreach ($failure in $failures) {
        [Console]::Error.WriteLine($failure)
    }

    exit 1
}

Write-Host ''
Write-Host "结果：$passed 项全部 PASS。"
exit 0
