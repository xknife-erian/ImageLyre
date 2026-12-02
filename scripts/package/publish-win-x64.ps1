<#
.SYNOPSIS
    发布 win-x64 的 App + Welcome 可运行目录（框架依赖 + R2R）。

.DESCRIPTION
    分别发布 ImageLyre.App 与 ImageLyre.Welcome，合并到同一个 OutDir；再从插件 Release 输出补齐
    dotnet publish 未带入的插件依赖（例如 Cangming.PicoPlugins.Avalonias）。脚本不修改任何工程文件，
    也不依赖 App 的 ProjectReference 或 CopyWelcomeOutput target。

.NOTES
    运行：pwsh scripts/release/publish-win-x64.ps1 [-Configuration Release] [-Runtime win-x64] [-OutDir <dir>]
    默认输出：artifacts/publish/win-x64。
#>

#Requires -Version 7.0

param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$OutDir = 'artifacts/publish/win-x64'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$outRoot = if ([System.IO.Path]::IsPathRooted($OutDir)) {
    [System.IO.Path]::GetFullPath($OutDir)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutDir))
}

if ($outRoot -eq $repoRoot) {
    throw "OutDir 不能是仓库根：$outRoot"
}

$appProject = Join-Path $repoRoot 'src\App\ImageLyre.App\ImageLyre.App.csproj'
$welcomeProject = Join-Path $repoRoot 'src\App\ImageLyre.Welcome\ImageLyre.Welcome.csproj'
$appStage = Join-Path $outRoot 'app'
$welcomeStage = Join-Path $outRoot 'welcome'

if (Test-Path $outRoot) {
    Remove-Item -LiteralPath $outRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $outRoot, $appStage, $welcomeStage -Force | Out-Null

function Invoke-Publish {
    param([string]$Project, [string]$Output)
    $arguments = @(
        'publish', $Project,
        '-c', $Configuration,
        '-r', $Runtime,
        '--self-contained', 'false',
        '-p:PublishReadyToRun=true',
        '-o', $Output)
    Write-Host "dotnet $($arguments -join ' ')"
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish 失败：$Project，退出码 $LASTEXITCODE"
    }
}

Invoke-Publish -Project $appProject -Output $appStage
Invoke-Publish -Project $welcomeProject -Output $welcomeStage

# 先铺 App，再用 Welcome 覆盖到同一层；两者现在互不引用。
Get-ChildItem -LiteralPath $appStage -Force | ForEach-Object {
    if ($_.PSIsContainer) { Copy-Item $_.FullName -Destination $outRoot -Recurse -Force }
    else { Copy-Item $_.FullName -Destination $outRoot -Force }
}
Get-ChildItem -LiteralPath $welcomeStage -Force | ForEach-Object {
    if ($_.PSIsContainer) { Copy-Item $_.FullName -Destination $outRoot -Recurse -Force }
    else { Copy-Item $_.FullName -Destination $outRoot -Force }
}

# dotnet publish 只带插件主程序集，未带插件自己的传递依赖；按 PluginOutputMerge 的口径从插件 Release 输出补齐。
$pluginBinRoot = Join-Path $repoRoot "src\Plugins"
$pluginFiles = @(
    Get-ChildItem -LiteralPath $pluginBinRoot -Recurse -File -ErrorAction SilentlyContinue |
        Where-Object {
            $_.FullName -match "[\\/]bin[\\/]$([regex]::Escape($Configuration))[\\/]" -and
            $_.FullName -notmatch '[\\/]ref[\\/]' -and
            $_.FullName -notmatch '[\\/]refint[\\/]' -and
            # 故障样本只随 Debug 构建，Release 发布必须显式排除；它不是产品插件。
            $_.Name -ne 'ImageLyre.Module.Broken.dll'
        })
foreach ($file in $pluginFiles) {
    $destination = Join-Path $outRoot $file.Name
    # 只补 publish 漏掉的依赖，绝不覆盖 App/Welcome 已发布的 RID 原生库与运行时文件。
    if (-not (Test-Path -LiteralPath $destination)) {
        Copy-Item -LiteralPath $file.FullName -Destination $destination
    }
}

Remove-Item -LiteralPath $appStage, $welcomeStage -Recurse -Force

# App 的通配插件引用会把所有插件的构建产物带进发布目录（含只该随 Debug 的故障样本）；
# 发布前显式删掉它，保证 Release 产物里没有故障样本。
$brokenPlugin = Join-Path $outRoot 'ImageLyre.Module.Broken.dll'
if (Test-Path -LiteralPath $brokenPlugin) {
    Remove-Item -LiteralPath $brokenPlugin -Force
}

$appExe = Join-Path $outRoot 'ImageLyre.App.exe'
$welcomeExe = Join-Path $outRoot 'ImageLyre.Welcome.exe'
if (-not (Test-Path $appExe)) { throw "发布根缺少 ImageLyre.App.exe：$outRoot" }
if (-not (Test-Path $welcomeExe)) { throw "发布根缺少 ImageLyre.Welcome.exe：$outRoot" }

$pluginDlls = @(
    Get-ChildItem -LiteralPath $outRoot -Filter 'ImageLyre.*.dll' -File |
        Where-Object { $_.Name -like 'ImageLyre.Module.*' -or $_.Name -like 'ImageLyre.Feature.*' })
Write-Host "插件主 DLL 数：$($pluginDlls.Count)"
Write-Host '插件主 DLL：'
$pluginDlls | ForEach-Object { Write-Host "  $($_.Name)" }

$previousEncoding = [Console]::OutputEncoding
$pluginStdout = Join-Path $outRoot '.plugins.stdout'
$pluginStderr = Join-Path $outRoot '.plugins.stderr'
try {
    [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
    $pluginProcess = Start-Process -FilePath $appExe -ArgumentList '--plugins' `
        -RedirectStandardOutput $pluginStdout -RedirectStandardError $pluginStderr -PassThru -Wait
    $pluginExit = $pluginProcess.ExitCode
    $pluginOutput = (Get-Content -LiteralPath $pluginStdout -Raw -Encoding utf8) + "`n" +
                    (Get-Content -LiteralPath $pluginStderr -Raw -Encoding utf8)
}
finally {
    [Console]::OutputEncoding = $previousEncoding
    Remove-Item -LiteralPath $pluginStdout, $pluginStderr -Force -ErrorAction SilentlyContinue
}

$pluginCount = $null
$pluginMatch = [regex]::Match(($pluginOutput -join "`n"), '共 ([0-9]+) 个插件')
if ($pluginMatch.Success) { $pluginCount = [int]$pluginMatch.Groups[1].Value }

Write-Host "App.exe：$appExe"
Write-Host "Welcome.exe：$welcomeExe"
Write-Host "发布目录：$outRoot"
Write-Host "--plugins 退出码：$pluginExit；插件数：$(if ($null -eq $pluginCount) { '未识别' } else { $pluginCount })"

if ($pluginExit -ne 0 -or $null -eq $pluginCount -or $pluginCount -le 0) {
    Write-Error '发布验证失败：--plugins 未列出插件。'
    exit 1
}

if ($pluginCount -eq 3) {
    Write-Host 'Release 插件数 3：Broken 故障样本不在 Release 输出，符合预期。'
}
else {
    Write-Error "发布验证失败：Release 插件数应为 3（壳、Platform、Performance），实际 $pluginCount。故障样本或调试插件混入了发布目录。"
    exit 1
}

exit 0
