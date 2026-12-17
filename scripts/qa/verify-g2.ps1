<#
.SYNOPSIS
    G2 只读治理的静态检查脚本。

.DESCRIPTION
    在完整树上检查六类约束：治理契约纯度、治理工程依赖、四份 schema、发行清单、命令 Id 唯一性与插件中心 Feature 边界。
    每项打印 PASS/FAIL 及一行原因；任一项失败时退出码为 1。脚本只读，不修改任何文件。

.NOTES
    运行方式：pwsh scripts/qa/verify-g2.ps1
    退出码：0 表示六项全部 PASS；1 表示至少一项 FAIL。
    新增检查项时同步更新本注释、本脚本与 scripts/qa/README.md。
    ponytail：命令 Id 用正则近似扫描源码字面量，不做编译期命令表分析。
#>

#Requires -Version 7.0

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function New-CheckResult {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][bool]$Pass,
        [Parameter(Mandatory)][string]$Reason,
        [string[]]$Details = @()
    )

    [pscustomobject]@{
        Name = $Name
        Pass = $Pass
        Reason = $Reason
        Details = $Details
    }
}

function Get-RepoRelativePath {
    param([Parameter(Mandatory)][string]$Path)

    [System.IO.Path]::GetRelativePath($script:repoRoot, $Path).Replace('\', '/')
}

function Get-ProjectReferenceIncludes {
    param([Parameter(Mandatory)][string]$ProjectPath)

    if (-not (Test-Path -LiteralPath $ProjectPath)) {
        return @()
    }

    $text = Get-Content -LiteralPath $ProjectPath -Raw
    $matches = [regex]::Matches(
        $text,
        '<ProjectReference\b[^>]*\bInclude\s*=\s*"([^"]+)"',
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

    return @($matches | ForEach-Object { $_.Groups[1].Value })
}

function Get-PackageReferenceIncludes {
    param([Parameter(Mandatory)][string]$ProjectPath)

    if (-not (Test-Path -LiteralPath $ProjectPath)) {
        return @()
    }

    $text = Get-Content -LiteralPath $ProjectPath -Raw
    $matches = [regex]::Matches(
        $text,
        '<PackageReference\b[^>]*\bInclude\s*=\s*"([^"]+)"',
        [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

    return @($matches | ForEach-Object { $_.Groups[1].Value })
}

function Test-ContractPurity {
    $details = [System.Collections.Generic.List[string]]::new()
    $root = Join-Path $script:repoRoot 'src\Infrastructure\Contracts\ImageLyre.Contracts\Governance'
    $project = Join-Path $script:repoRoot 'src\Infrastructure\Contracts\ImageLyre.Contracts\ImageLyre.Contracts.csproj'

    if (-not (Test-Path -LiteralPath $root)) {
        return New-CheckResult -Name '1. 治理契约纯度' -Pass $false -Reason '未找到 Contracts/Governance 目录。'
    }

    $files = @(Get-ChildItem -LiteralPath $root -Recurse -Filter '*.cs' -File |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' })
    if ($files.Count -eq 0) {
        return New-CheckResult -Name '1. 治理契约纯度' -Pass $false -Reason 'Governance 下没有 .cs 文件。'
    }

    foreach ($file in $files) {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        if ($text -match '(?i)Avalonia|AtomUI|Cangming\.') {
            $details.Add("$(Get-RepoRelativePath $file.FullName) 命中 UI 或 cangming 命名空间。")
        }
    }

    if (-not (Test-Path -LiteralPath $project)) {
        $details.Add('未找到 ImageLyre.Contracts.csproj。')
    }
    else {
        $packages = @(Get-PackageReferenceIncludes -ProjectPath $project)
        foreach ($package in $packages) {
            $details.Add("ImageLyre.Contracts.csproj 存在 PackageReference：$package")
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '1. 治理契约纯度' -Pass $false `
            -Reason '治理契约引用了 UI/cangming，或 Contracts 工程出现 PackageReference。' -Details @($details)
    }

    return New-CheckResult -Name '1. 治理契约纯度' -Pass $true `
        -Reason 'Governance 契约无 Avalonia/AtomUI/Cangming 命名空间，Contracts 工程无 PackageReference。'
}

function Test-GovernanceDependencies {
    $project = Join-Path $script:repoRoot 'src\Infrastructure\ImageLyre.Governance\ImageLyre.Governance.csproj'
    if (-not (Test-Path -LiteralPath $project)) {
        return New-CheckResult -Name '2. 治理工程依赖' -Pass $false -Reason '未找到 ImageLyre.Governance.csproj。'
    }

    $details = [System.Collections.Generic.List[string]]::new()
    $references = @(Get-ProjectReferenceIncludes -ProjectPath $project)
    $packages = @(Get-PackageReferenceIncludes -ProjectPath $project)

    if ($references.Count -ne 1 -or $references[0] -notmatch '(?i)ImageLyre\.Contracts\.csproj$') {
        $details.Add("ProjectReference 预期恰为 Contracts：$($references -join '; ')")
    }

    # 日志抽象只服务记录型工厂（ILoggerFactory/ILogger），不引 UI 也不引机制实现；除此之外的包一律报错。
    $allowedPackages = @('Cangming.PicoPlugins', 'Microsoft.Extensions.Logging.Abstractions')
    $unexpectedPackages = @($packages | Where-Object { $allowedPackages -notcontains $_ })

    if ($unexpectedPackages.Count -gt 0 -or $packages -notcontains 'Cangming.PicoPlugins') {
        $details.Add("PackageReference 只允许 Cangming.PicoPlugins 与 Microsoft.Extensions.Logging.Abstractions：$($packages -join '; ')")
    }

    foreach ($reference in $references) {
        if ($reference -match '(?i)Avalonia|AtomUI|Shell\.Attachments|ImageLyre\.(Module|Feature)\.') {
            $details.Add("禁止的 ProjectReference：$reference")
        }
    }

    foreach ($package in $packages) {
        if ($package -match '(?i)Avalonia|AtomUI|Shell\.Attachments|ImageLyre\.(Module|Feature)\.' -or
            $allowedPackages -notcontains $package) {
            $details.Add("禁止或额外的 PackageReference：$package")
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '2. 治理工程依赖' -Pass $false `
            -Reason '治理工程不是只依赖 Contracts、机制包与日志抽象。' -Details @($details)
    }

    return New-CheckResult -Name '2. 治理工程依赖' -Pass $true `
        -Reason '治理工程只引用 Contracts、机制包与日志抽象，未引 UI、Shell.Attachments 或任何插件。'
}

function Test-Schemas {
    $schemaDir = Join-Path $script:repoRoot 'docs\spec\cli\schemas'
    $schemas = @(
        [pscustomobject]@{
            File = 'lyre.plugins.v1.schema.json'
            ExpectedId = 'lyre.plugins/v1'
        },
        [pscustomobject]@{
            File = 'lyre.platform.v1.schema.json'
            ExpectedId = 'lyre.platform/v1'
        },
        [pscustomobject]@{
            File = 'lyre.release-manifest.v2.schema.json'
            ExpectedId = 'lyre.release-manifest/v2'
        },
        [pscustomobject]@{
            File = 'lyre.selfcheck.v1.schema.json'
            ExpectedId = 'lyre.selfcheck/v1'
        })

    $details = [System.Collections.Generic.List[string]]::new()
    foreach ($schema in $schemas) {
        $path = Join-Path $schemaDir $schema.File
        if (-not (Test-Path -LiteralPath $path)) {
            $details.Add("缺失：docs/spec/cli/schemas/$($schema.File)")
            continue
        }

        try {
            $json = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        }
        catch {
            $details.Add("无法解析：$($schema.File)：$($_.Exception.Message)")
            continue
        }

        if ($json.'$id' -ne $schema.ExpectedId) {
            $details.Add("$($schema.File) 的 `$id 为 '$($json.'$id')'，预期 '$($schema.ExpectedId)'。")
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '3. schema 存在且可解析' -Pass $false `
            -Reason '四份 schema 缺失、不可解析或 $id 不匹配。' -Details @($details)
    }

    return New-CheckResult -Name '3. schema 存在且可解析' -Pass $true `
        -Reason 'lyre.plugins、lyre.platform、lyre.release-manifest/v2 与 lyre.selfcheck/v1 四份 schema 均存在、可解析且 $id 匹配。'
}

function Test-ReleaseManifest {
    $manifestPath = Join-Path $script:repoRoot 'src\App\ImageLyre.App\release.manifest.json'
    $appProject = Join-Path $script:repoRoot 'src\App\ImageLyre.App\ImageLyre.App.csproj'
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        return New-CheckResult -Name '4. 发行清单' -Pass $false -Reason '未找到 release.manifest.json。'
    }

    $details = [System.Collections.Generic.List[string]]::new()
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    }
    catch {
        return New-CheckResult -Name '4. 发行清单' -Pass $false `
            -Reason "release.manifest.json 无法解析：$($_.Exception.Message)"
    }

    if ($manifest.schema -ne 'lyre.release-manifest/v2') {
        $details.Add("schema 为 '$($manifest.schema)'，预期 'lyre.release-manifest/v2'。")
    }

    $required = @($manifest.requiredContracts)
    if ($required.Count -eq 0) {
        $details.Add('requiredContracts 为空。')
    }

    foreach ($item in $required) {
        if ([string]::IsNullOrWhiteSpace([string]$item.contract)) {
            $details.Add('requiredContracts 中存在缺少 contract 的条目。')
        }
        if ([string]::IsNullOrWhiteSpace([string]$item.reason)) {
            $details.Add('requiredContracts 中存在缺少 reason 的条目。')
        }
    }

    foreach ($collection in @('officialPlugins', 'protectedPlugins', 'criticalPlugins')) {
        $items = @($manifest.$collection)
        if ($items.Count -eq 0) {
            $details.Add("$collection 为空。")
            continue
        }

        $nonEmpty = @($items | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
        if ($nonEmpty.Count -ne $items.Count) {
            $details.Add("$collection 中存在空白插件 Id。")
        }

        $duplicates = @($items | Group-Object | Where-Object { $_.Count -gt 1 })
        foreach ($duplicate in $duplicates) {
            $details.Add("$collection 存在重复插件 Id：$($duplicate.Name)。")
        }
    }

    $protected = @($manifest.protectedPlugins)
    $critical = @($manifest.criticalPlugins)
    if ($protected.Count -ne 13) {
        $details.Add("protectedPlugins 为 $($protected.Count) 项，预期 13 项。")
    }
    if ($critical.Count -ne 3) {
        $details.Add("criticalPlugins 为 $($critical.Count) 项，预期 3 项。")
    }
    foreach ($criticalId in $critical) {
        if ($protected -notcontains $criticalId) {
            $details.Add("criticalPlugins 中的 $criticalId 不在 protectedPlugins 内。")
        }
    }

    if (-not (Test-Path -LiteralPath $appProject)) {
        $details.Add('未找到 ImageLyre.App.csproj。')
    }
    else {
        $appText = Get-Content -LiteralPath $appProject -Raw
        if ($appText -notmatch '<Content\b[^>]*Include\s*=\s*"release\.manifest\.json"') {
            $details.Add('ImageLyre.App.csproj 缺少 release.manifest.json 的 Content 分发项。')
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '4. 发行清单' -Pass $false `
            -Reason '发行清单字段不完整或缺少 csproj 分发项。' -Details @($details)
    }

    return New-CheckResult -Name '4. 发行清单' -Pass $true `
        -Reason "发行清单 schema 为 v2，$($required.Count) 条 requiredContracts 均有 contract/reason，13 个 protected、3 个 critical 且 critical 均为 protected，csproj 有 Content 分发。"
}

function Test-CommandIds {
    $srcRoot = Join-Path $script:repoRoot 'src'
    $files = @(Get-ChildItem -LiteralPath $srcRoot -Recurse -Filter '*.cs' -File |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' })

    $details = [System.Collections.Generic.List[string]]::new()
    $ids = [System.Collections.Generic.List[string]]::new()

    foreach ($file in $files) {
        $text = Get-Content -LiteralPath $file.FullName -Raw
        foreach ($match in [regex]::Matches($text, 'CommandId\s*[:=]\s*"([^"]+)"')) {
            $ids.Add($match.Groups[1].Value)
        }
    }

    foreach ($group in @($ids | Group-Object | Where-Object { $_.Count -gt 1 })) {
        $details.Add("重复 CommandId：$($group.Name)（$($group.Count) 次）")
    }

    if ($ids -contains 'lyre.plugins.refresh') {
        $details.Add('已退役 CommandId 仍存在：lyre.plugins.refresh')
    }

    foreach ($required in @('lyre.plugins.center', 'lyre.help.about')) {
        if ($ids -notcontains $required) {
            $details.Add("缺少 CommandId：$required")
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '5. 命令 Id 唯一' -Pass $false `
        -Reason '命令 Id 有重复、缺少 lyre.plugins.center/lyre.help.about 或仍登记已退役的 lyre.plugins.refresh。' -Details @($details)
    }

    return New-CheckResult -Name '5. 命令 Id 唯一' -Pass $true `
        -Reason "扫描到 $($ids.Count) 个 CommandId，无重复，包含 lyre.plugins.center 与 lyre.help.about，且不存在 lyre.plugins.refresh。"
}

function Test-PanelBoundary {
    $projectDir = Join-Path $script:repoRoot 'src\Plugins\Features\ImageLyre.Feature.Plugins'
    $project = Join-Path $projectDir 'ImageLyre.Feature.Plugins.csproj'
    $details = [System.Collections.Generic.List[string]]::new()

    if (-not (Test-Path -LiteralPath (Join-Path $projectDir 'README.md'))) {
        $details.Add('ImageLyre.Feature.Plugins 缺少 README.md。')
    }

    if (-not (Test-Path -LiteralPath $project)) {
        $details.Add('未找到 ImageLyre.Feature.Plugins.csproj。')
    }
    else {
        foreach ($reference in @(Get-ProjectReferenceIncludes -ProjectPath $project)) {
            if ($reference -match '(?i)ImageLyre\.Module\.') {
                $details.Add("面板工程引用了 Module：$reference")
            }
        }
    }

    if ($details.Count -gt 0) {
        return New-CheckResult -Name '6. 插件中心 Feature 边界' -Pass $false `
            -Reason '插件中心 Feature 缺 README 或引用了 Module。' -Details @($details)
    }

    return New-CheckResult -Name '6. 插件中心 Feature 边界' -Pass $true `
        -Reason '插件中心 Feature 有 README，且未引用任何 ImageLyre.Module.* 工程。'
}

try {
    $checks = @(
        (Test-ContractPurity),
        (Test-GovernanceDependencies),
        (Test-Schemas),
        (Test-ReleaseManifest),
        (Test-CommandIds),
        (Test-PanelBoundary))
}
catch {
    Write-Host "FAIL 脚本执行异常：$($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

$failed = 0
foreach ($check in $checks) {
    if ($check.Pass) {
        Write-Host "PASS $($check.Name)：$($check.Reason)" -ForegroundColor Green
    }
    else {
        $failed++
        Write-Host "FAIL $($check.Name)：$($check.Reason)" -ForegroundColor Red
        foreach ($detail in @($check.Details)) {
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
