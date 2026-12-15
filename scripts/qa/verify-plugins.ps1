<#
.SYNOPSIS
    插件形态统一（PLAN-0009 T03）的只读门禁骨架。

.DESCRIPTION
    在后续 T04–T07 之前先立 warning 基线，四项检查：
    1. ISupportUsingIoC/ISupportUsingPlugin 白名单：实现类型 + Resolve<T> 目标 + 文件/调用点，
       目标必须在宿主基础设施固定例外清单内；新增未登记实现、目标或扫描点即 FAIL；
    2. 产品 Module 的 Build 覆盖：当前 3 处登记为已知债务，输出 warning；未登记 Build 覆盖 FAIL；
    3. context/属性形态：模块契约属性返回 T 与 Module 无 context 登记为已知债务；
       新增未登记偏差 FAIL；
    4. 产品插件 README 必备节（DESIGN-0005 §6 既有四节 + 插件补充节并集）：当前缺节登记为债务，
       新增或未登记插件缺节 FAIL。

    不检查：插件间引用方向（verify-m1 已有）、动态生命周期（T04–T07 测试负责）、
    槽位与本地化源移除（cangming v1 限制）、OnStop/OnDispose 是否存在。

    白名单、债务与 README 字段是 scripts/qa/verify-plugins-rules.json 的可执行数据；
    设计或计划变化时同步 JSON、本脚本与 scripts/qa/README.md。

.NOTES
    运行方式：pwsh scripts/qa/verify-plugins.ps1
              pwsh scripts/qa/verify-plugins.ps1 -Strict
              pwsh scripts/qa/verify-plugins.ps1 -SelfTest
    退出码：0 无 FAIL 且（非 -Strict 或债务为 0）；1 有 FAIL 或 -Strict 下债务非 0；
            2 脚本自身错误、缺配置或自测失败。
    -Strict 是 T08 的升级开关：当前已登记债务非 0，默认非 Strict 只报 warning，-Strict 退出 1。
    脚本从 $PSScriptRoot 反推仓库根，不依赖当前工作目录。

    ponytail：正则/符号扫描会剥离 C# 注释但不解析字符串与类体边界，按当前插件源码结构取最小实现；
    出现歧义或大量误报时再引入 Roslyn，而不是继续堆正则。忽略 src/Plugins 下的 bin/obj；
    Module.Broken 与 tests 夹具由 excludedPlugins/扫描范围排除，不当作产品模板违规。
#>

#Requires -Version 7.0

param(
    [switch]$SelfTest,
    [switch]$Strict
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

function New-PluginCheckResult {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][bool]$Pass,
        [Parameter(Mandatory)][string]$Reason,
        [string[]]$Details = @(),
        [string[]]$Warnings = @(),
        [int]$DebtCount = 0
    )

    [pscustomobject]@{
        Name      = $Name
        Pass      = $Pass
        Reason    = $Reason
        Details   = $Details
        Warnings  = $Warnings
        DebtCount = $DebtCount
    }
}

function Get-ArrayItems {
    param([AllowNull()]$Value)

    return @($Value | Where-Object { $null -ne $_ })
}

function Normalize-RepoRelativePath {
    param([AllowNull()][string]$Path)

    if ([string]::IsNullOrWhiteSpace($Path)) {
        return ''
    }

    $value = $Path.Replace('\', '/')
    while ($value.StartsWith('./')) {
        $value = $value.Substring(2)
    }

    return $value.TrimEnd('/')
}

function Get-RepoRelativePath {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$Path
    )

    return [System.IO.Path]::GetRelativePath($RepoRoot, $Path).Replace('\', '/')
}

function Get-LineNumber {
    param(
        [Parameter(Mandatory)][string]$Text,
        [Parameter(Mandatory)][int]$Index
    )

    if ($Index -le 0) {
        return 1
    }

    return $Text.Substring(0, $Index).Split("`n").Count
}

function Remove-CSharpComments {
    param([AllowNull()][string]$Text)

    if ($null -eq $Text) {
        return ''
    }

    $builder = [System.Text.StringBuilder]::new($Text.Length)
    $i = 0
    $state = 'Normal'

    while ($i -lt $Text.Length) {
        $ch = $Text[$i]
        $next = if ($i + 1 -lt $Text.Length) { $Text[$i + 1] } else { [char]0 }

        if ($state -eq 'Normal') {
            if ($ch -eq '/' -and $next -eq '/') {
                [void]$builder.Append('  ')
                $i += 2
                $state = 'LineComment'
                continue
            }
            if ($ch -eq '/' -and $next -eq '*') {
                [void]$builder.Append('  ')
                $i += 2
                $state = 'BlockComment'
                continue
            }
            if ($ch -eq '@' -and $next -eq '"') {
                [void]$builder.Append('@"')
                $i += 2
                $state = 'VerbatimString'
                continue
            }
            if ($ch -eq '"') {
                [void]$builder.Append('"')
                $i++
                $state = 'String'
                continue
            }
            if ($ch -eq "'") {
                [void]$builder.Append("'")
                $i++
                $state = 'Char'
                continue
            }

            [void]$builder.Append($ch)
            $i++
            continue
        }

        if ($state -eq 'LineComment') {
            if ($ch -eq "`r" -or $ch -eq "`n") {
                [void]$builder.Append($ch)
                $state = 'Normal'
            }
            else {
                [void]$builder.Append(' ')
            }

            $i++
            continue
        }

        if ($state -eq 'BlockComment') {
            if ($ch -eq '*' -and $next -eq '/') {
                [void]$builder.Append('  ')
                $i += 2
                $state = 'Normal'
                continue
            }

            if ($ch -eq "`r" -or $ch -eq "`n") {
                [void]$builder.Append($ch)
            }
            else {
                [void]$builder.Append(' ')
            }

            $i++
            continue
        }

        if ($state -eq 'String') {
            [void]$builder.Append($ch)

            if ($ch -eq '\') {
                if ($i + 1 -lt $Text.Length) {
                    [void]$builder.Append($Text[$i + 1])
                    $i += 2
                    continue
                }
            }

            if ($ch -eq '"') {
                $state = 'Normal'
            }

            $i++
            continue
        }

        if ($state -eq 'VerbatimString') {
            [void]$builder.Append($ch)

            if ($ch -eq '"' -and $next -eq '"') {
                [void]$builder.Append($next)
                $i += 2
                continue
            }

            if ($ch -eq '"') {
                $state = 'Normal'
            }

            $i++
            continue
        }

        if ($state -eq 'Char') {
            [void]$builder.Append($ch)

            if ($ch -eq '\') {
                if ($i + 1 -lt $Text.Length) {
                    [void]$builder.Append($Text[$i + 1])
                    $i += 2
                    continue
                }
            }

            if ($ch -eq "'") {
                $state = 'Normal'
            }

            $i++
        }
    }

    return $builder.ToString()
}

function Test-ExcludedSourcePath {
    param(
        [Parameter(Mandatory)][string]$RelativePath,
        [string[]]$ExcludedProjects = @()
    )

    $normalized = Normalize-RepoRelativePath $RelativePath
    foreach ($project in @($ExcludedProjects)) {
        $prefix = Normalize-RepoRelativePath $project
        if ($prefix.Length -eq 0) {
            continue
        }

        if ($normalized -ieq $prefix -or
            $normalized.StartsWith($prefix + '/', [System.StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }
    }

    return $false
}

function Assert-PluginRuleFields {
    param(
        [AllowNull()]$Entry,
        [Parameter(Mandatory)][string[]]$Fields,
        [Parameter(Mandatory)][string]$Context
    )

    if ($null -eq $Entry) {
        throw "插件形态规则 $Context 含空项。"
    }

    foreach ($field in $Fields) {
        if ($null -eq $Entry.PSObject.Properties[$field]) {
            throw "插件形态规则 $Context 缺少字段：$field"
        }
    }
}

function Read-PluginRules {
    param([Parameter(Mandatory)][string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "插件形态规则文件不存在：$Path"
    }

    $rules = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    foreach ($property in @('source', 'hostServices', 'excludedPlugins', 'ioc', 'pluginScans',
            'buildDebt', 'contextDebt', 'readme')) {
        if ($null -eq $rules.PSObject.Properties[$property]) {
            throw "插件形态规则缺少字段：$property"
        }
    }
    foreach ($property in @('implementations', 'calls')) {
        if ($null -eq $rules.ioc.PSObject.Properties[$property]) {
            throw "插件形态规则缺少字段：ioc.$property"
        }
    }
    foreach ($property in @('requiredSections', 'debt')) {
        if ($null -eq $rules.readme.PSObject.Properties[$property]) {
            throw "插件形态规则缺少字段：readme.$property"
        }
    }

    foreach ($entry in (Get-ArrayItems $rules.excludedPlugins)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('type', 'project', 'reason', 'task') `
            -Context 'excludedPlugins'
    }
    foreach ($entry in (Get-ArrayItems $rules.ioc.implementations)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('type', 'file', 'reason', 'task') `
            -Context 'ioc.implementations'
    }
    foreach ($entry in (Get-ArrayItems $rules.ioc.calls)) {
        Assert-PluginRuleFields -Entry $entry `
            -Fields @('implementation', 'target', 'file', 'callSite', 'reason', 'task') -Context 'ioc.calls'
    }
    foreach ($entry in (Get-ArrayItems $rules.pluginScans)) {
        Assert-PluginRuleFields -Entry $entry `
            -Fields @('implementation', 'file', 'member', 'callSite', 'reason', 'task') -Context 'pluginScans'
    }
    foreach ($entry in (Get-ArrayItems $rules.buildDebt)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('type', 'file', 'reason', 'task') `
            -Context 'buildDebt'
    }
    foreach ($entry in (Get-ArrayItems $rules.contextDebt)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('type', 'file', 'issue', 'reason', 'task') `
            -Context 'contextDebt'
    }
    foreach ($entry in (Get-ArrayItems $rules.readme.requiredSections)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('id', 'pattern') -Context 'readme.requiredSections'
    }
    foreach ($entry in (Get-ArrayItems $rules.readme.debt)) {
        Assert-PluginRuleFields -Entry $entry -Fields @('plugin', 'readme', 'missingSections', 'reason', 'task') `
            -Context 'readme.debt'
    }

    return $rules
}

function Get-PluginSources {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)]$Rules
    )

    $pluginsRoot = Join-Path $RepoRoot 'src/Plugins'
    if (-not (Test-Path -LiteralPath $pluginsRoot -PathType Container)) {
        throw "插件源码目录不存在：$pluginsRoot"
    }

    $excluded = @(Get-ArrayItems $Rules.excludedPlugins | ForEach-Object { [string]$_.project })
    $sources = [System.Collections.Generic.List[object]]::new()
    $files = @(
        Get-ChildItem -LiteralPath $pluginsRoot -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
    )
    foreach ($file in $files) {
        $relative = Get-RepoRelativePath -RepoRoot $RepoRoot -Path $file.FullName
        if (Test-ExcludedSourcePath -RelativePath $relative -ExcludedProjects $excluded) {
            continue
        }

        $raw = Get-Content -LiteralPath $file.FullName -Raw
        $sources.Add([pscustomobject]@{
            Relative = $relative
            Raw      = $raw
            Text     = (Remove-CSharpComments $raw)
        })
    }

    return $sources.ToArray()
}

function Get-PluginClasses {
    param([AllowEmptyCollection()][object[]]$Sources = @())

    $classes = [System.Collections.Generic.List[object]]::new()
    $classPattern = [regex]'(?s)\bclass\s+([A-Za-z_][A-Za-z0-9_]*)\s*(?:<[^>{}]*>)?\s*([^{;]*?)\{'
    foreach ($source in $Sources) {
        $text = [string]$source.Text
        foreach ($match in $classPattern.Matches($text)) {
            $tail = $match.Groups[2].Value
            $baseList = ''
            $colon = $tail.IndexOf(':')
            if ($colon -ge 0) {
                $baseList = $tail.Substring($colon + 1)
            }
            $where = $baseList.IndexOf(' where ')
            if ($where -ge 0) {
                $baseList = $baseList.Substring(0, $where)
            }

            $classes.Add([pscustomobject]@{
                Type  = $match.Groups[1].Value
                Bases = $baseList
                File  = [string]$source.Relative
                Line  = (Get-LineNumber -Text $text -Index $match.Index)
                Index = $match.Index
            })
        }
    }

    return $classes.ToArray()
}

function Get-PluginProjects {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)]$Rules
    )

    $pluginsRoot = Join-Path $RepoRoot 'src/Plugins'
    $excluded = @(Get-ArrayItems $Rules.excludedPlugins | ForEach-Object { [string]$_.project })
    $projects = [System.Collections.Generic.List[object]]::new()
    $projectFiles = @(
        Get-ChildItem -LiteralPath $pluginsRoot -Recurse -File -Filter '*.csproj' |
            Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' }
    )
    foreach ($file in $projectFiles) {
        $projectDirectory = $file.Directory.FullName
        $relative = Get-RepoRelativePath -RepoRoot $RepoRoot -Path $projectDirectory
        if (Test-ExcludedSourcePath -RelativePath $relative -ExcludedProjects $excluded) {
            continue
        }

        $projects.Add([pscustomobject]@{
            Name           = $file.Directory.Name
            Relative       = $relative
            ReadmeRelative = (Normalize-RepoRelativePath (Join-Path $relative 'README.md'))
            ReadmePath     = (Join-Path $projectDirectory 'README.md')
        })
    }

    return $projects.ToArray()
}

function Get-RuleEntryCapacity {
    param([Parameter(Mandatory)]$Entry)

    if ($null -ne $Entry.PSObject.Properties['count'] -and $null -ne $Entry.count) {
        return [int]$Entry.count
    }

    return 1
}

function Invoke-IoCPluginWhitelistCheck {
    param(
        [AllowEmptyCollection()][object[]]$Sources = @(),
        [AllowEmptyCollection()][object[]]$Classes = @(),
        [Parameter(Mandatory)]$Rules
    )

    $details = [System.Collections.Generic.List[string]]::new()
    $hostServices = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($service in (Get-ArrayItems $Rules.hostServices)) {
        if (-not [string]::IsNullOrWhiteSpace([string]$service)) {
            [void]$hostServices.Add([string]$service)
        }
    }

    $iocImplementationEntries = @(Get-ArrayItems $Rules.ioc.implementations)
    $iocCallEntries = @(Get-ArrayItems $Rules.ioc.calls)
    $pluginScanEntries = @(Get-ArrayItems $Rules.pluginScans)

    $actualIocImplementations = @($Classes | Where-Object { $_.Bases -match '\bISupportUsingIoC\b' })
    foreach ($implementation in $actualIocImplementations) {
        $matched = $false
        foreach ($entry in $iocImplementationEntries) {
            if ([string]$entry.type -eq $implementation.Type -and
                (Normalize-RepoRelativePath ([string]$entry.file)) -ieq $implementation.File) {
                $matched = $true
                break
            }
        }
        if (-not $matched) {
            $details.Add("$($implementation.File):$($implementation.Line) ISupportUsingIoC 实现 $($implementation.Type) 未登记")
        }
    }

    $actualResolveCalls = [System.Collections.Generic.List[object]]::new()
    foreach ($source in $Sources) {
        $text = [string]$source.Text
        foreach ($match in [regex]::Matches($text, '\bResolve\s*<\s*([A-Za-z_][A-Za-z0-9_\.]*)\s*>')) {
            $actualResolveCalls.Add([pscustomobject]@{
                File   = [string]$source.Relative
                Target = $match.Groups[1].Value
                Line   = (Get-LineNumber -Text $text -Index $match.Index)
            })
        }
    }

    $remainingCalls = @(
        $iocCallEntries | ForEach-Object {
            [pscustomobject]@{ Entry = $_; Remaining = (Get-RuleEntryCapacity $_) }
        }
    )
    foreach ($call in $actualResolveCalls) {
        if (-not $hostServices.Contains($call.Target)) {
            $details.Add("$($call.File):$($call.Line) Resolve<$($call.Target)> 目标不在宿主基础设施例外清单")
            continue
        }

        $matched = $null
        foreach ($candidate in $remainingCalls) {
            if ($candidate.Remaining -le 0) {
                continue
            }
            $entry = $candidate.Entry
            if ([string]$entry.target -eq $call.Target -and
                (Normalize-RepoRelativePath ([string]$entry.file)) -ieq $call.File) {
                $matched = $candidate
                break
            }
        }
        if ($null -eq $matched) {
            $details.Add("$($call.File):$($call.Line) Resolve<$($call.Target)> 未登记（实现类型/目标/文件/调用点）")
        }
        else {
            $matched.Remaining = $matched.Remaining - 1
        }
    }

    $actualPluginImplementations = @($Classes | Where-Object { $_.Bases -match '\bISupportUsingPlugin\b' })
    foreach ($implementation in $actualPluginImplementations) {
        $matched = $false
        foreach ($entry in $pluginScanEntries) {
            if ([string]$entry.implementation -eq $implementation.Type -and
                (Normalize-RepoRelativePath ([string]$entry.file)) -ieq $implementation.File) {
                $matched = $true
                break
            }
        }
        if (-not $matched) {
            $details.Add("$($implementation.File):$($implementation.Line) ISupportUsingPlugin 实现 $($implementation.Type) 未登记")
        }
    }

    $scanPoints = [System.Collections.Generic.List[object]]::new()
    foreach ($source in $Sources) {
        $text = [string]$source.Text
        if ($text -notmatch '\bIPluginManager\b') {
            continue
        }

        $lines = $text -split "`n"
        for ($i = 0; $i -lt $lines.Count; $i++) {
            $line = $lines[$i]
            if ($line -match '^\s*(?:using|namespace)\b') {
                continue
            }
            foreach ($match in [regex]::Matches($line, '\.\s*Plugins\b')) {
                $scanPoints.Add([pscustomobject]@{
                    File = [string]$source.Relative
                    Line = $i + 1
                })
            }
        }
    }

    $remainingScans = @(
        $pluginScanEntries | ForEach-Object {
            [pscustomobject]@{ Entry = $_; Remaining = (Get-RuleEntryCapacity $_) }
        }
    )
    foreach ($scanPoint in $scanPoints) {
        $matched = $null
        foreach ($candidate in $remainingScans) {
            if ($candidate.Remaining -le 0) {
                continue
            }
            if ((Normalize-RepoRelativePath ([string]$candidate.Entry.file)) -ieq $scanPoint.File) {
                $matched = $candidate
                break
            }
        }
        if ($null -eq $matched) {
            $details.Add("$($scanPoint.File):$($scanPoint.Line) 插件清单扫描点 .Plugins 未登记")
        }
        else {
            $matched.Remaining = $matched.Remaining - 1
        }
    }

    if ($details.Count -gt 0) {
        return (New-PluginCheckResult -Name '1. IoC/Plugin 白名单' -Pass $false `
                -Reason "发现 $($details.Count) 处未登记的 IoC/Plugin 用法。" -Details $details.ToArray())
    }

    return (New-PluginCheckResult -Name '1. IoC/Plugin 白名单' -Pass $true `
            -Reason "扫描 $($actualResolveCalls.Count) 处 Resolve、$($actualIocImplementations.Count) 个 ISupportUsingIoC 实现、$($actualPluginImplementations.Count) 个 ISupportUsingPlugin 实现与 $($scanPoints.Count) 个清单扫描点，全部在登记基线内。")
}

function Invoke-BuildDebtCheck {
    param(
        [AllowEmptyCollection()][object[]]$Sources = @(),
        [AllowEmptyCollection()][object[]]$Classes = @(),
        [Parameter(Mandatory)]$Rules
    )

    $details = [System.Collections.Generic.List[string]]::new()
    $warnings = [System.Collections.Generic.List[string]]::new()
    $debtCount = 0
    $sourceByFile = @{}
    foreach ($source in $Sources) {
        $sourceByFile[$source.Relative] = $source
    }

    $remainingDebt = @(
        Get-ArrayItems $Rules.buildDebt | ForEach-Object {
            [pscustomobject]@{ Entry = $_; Remaining = (Get-RuleEntryCapacity $_) }
        }
    )
    $moduleClasses = @($Classes | Where-Object { $_.Bases -match '\bBasePicoModule\b' })
    $moduleFiles = @($moduleClasses | ForEach-Object { $_.File } | Select-Object -Unique)
    $actualBuilds = [System.Collections.Generic.List[object]]::new()
    foreach ($file in $moduleFiles) {
        $source = $sourceByFile[$file]
        if ($null -eq $source) {
            continue
        }

        $text = [string]$source.Text
        $fileModules = @($moduleClasses | Where-Object { $_.File -ieq $file })
        foreach ($match in [regex]::Matches($text, '\boverride\s+[^;{]*?\bBuild\s*\([^)]*\)')) {
            $owner = $null
            foreach ($candidate in $fileModules) {
                if ($candidate.Index -lt $match.Index -and
                    ($null -eq $owner -or $candidate.Index -gt $owner.Index)) {
                    $owner = $candidate
                }
            }
            if ($null -eq $owner) {
                continue
            }

            $actualBuilds.Add([pscustomobject]@{
                Type = $owner.Type
                File = $owner.File
                Line = (Get-LineNumber -Text $text -Index $match.Index)
            })
        }
    }

    foreach ($actual in $actualBuilds) {
        $matched = $null
        foreach ($candidate in $remainingDebt) {
            if ($candidate.Remaining -le 0) {
                continue
            }
            $entry = $candidate.Entry
            if ([string]$entry.type -eq $actual.Type -and
                (Normalize-RepoRelativePath ([string]$entry.file)) -ieq $actual.File) {
                $matched = $candidate
                break
            }
        }
        if ($null -eq $matched) {
            $details.Add("$($actual.File):$($actual.Line) $($actual.Type) 出现未登记 Build 覆盖")
        }
        else {
            $matched.Remaining = $matched.Remaining - 1
            $warnings.Add("Build 覆盖 $($actual.Type)（$($actual.File)）归属 $($matched.Entry.task)：$($matched.Entry.reason)")
            $debtCount++
        }
    }

    if ($details.Count -gt 0) {
        return (New-PluginCheckResult -Name '2. Build 覆盖/债务' -Pass $false `
                -Reason "发现 $($details.Count) 处未登记 Build 覆盖（已登记债务 $debtCount 处）。" `
                -Details $details.ToArray() -Warnings $warnings.ToArray() -DebtCount $debtCount)
    }

    $reason = if ($debtCount -gt 0) {
        "发现 $debtCount 处已登记 Build 覆盖债务（warning，不作为 FAIL）。"
    }
    else {
        '未发现 Build 覆盖债务。'
    }

    return (New-PluginCheckResult -Name '2. Build 覆盖/债务' -Pass $true -Reason $reason `
            -Warnings $warnings.ToArray() -DebtCount $debtCount)
}

function Invoke-ContextDebtCheck {
    param(
        [AllowEmptyCollection()][object[]]$Sources = @(),
        [AllowEmptyCollection()][object[]]$Classes = @(),
        [Parameter(Mandatory)]$Rules
    )

    $details = [System.Collections.Generic.List[string]]::new()
    $warnings = [System.Collections.Generic.List[string]]::new()
    $debtCount = 0
    $sourceByFile = @{}
    foreach ($source in $Sources) {
        $sourceByFile[$source.Relative] = $source
    }

    $actualDeviations = [System.Collections.Generic.List[object]]::new()
    $contextClasses = @($Classes | Where-Object { $_.Bases -match '\bBase(?:Feature|Module)Context\b' })
    $contextFiles = @($contextClasses | ForEach-Object { $_.File } | Select-Object -Unique)
    foreach ($file in $contextFiles) {
        $source = $sourceByFile[$file]
        if ($null -eq $source) {
            continue
        }

        $text = [string]$source.Text
        $fileContexts = @($contextClasses | Where-Object { $_.File -ieq $file })
        foreach ($match in [regex]::Matches($text,
                '\bUse(?:Optional)?\s*<\s*([A-Za-z_][A-Za-z0-9_\.]*)\s*>\s*\(\s*\)\s*\??\.\s*Value')) {
            $owner = $null
            foreach ($candidate in $fileContexts) {
                if ($candidate.Index -lt $match.Index -and
                    ($null -eq $owner -or $candidate.Index -gt $owner.Index)) {
                    $owner = $candidate
                }
            }
            $actualDeviations.Add([pscustomobject]@{
                Type     = if ($null -ne $owner) { $owner.Type } else { '' }
                File     = [string]$source.Relative
                Line     = (Get-LineNumber -Text $text -Index $match.Index)
                Issue    = 'module-property-returns-T'
                Contract = $match.Groups[1].Value
            })
        }
    }

    $moduleClasses = @($Classes | Where-Object { $_.Bases -match '\bBasePicoModule\b' })
    foreach ($moduleClass in $moduleClasses) {
        $source = $sourceByFile[$moduleClass.File]
        if ($null -eq $source) {
            continue
        }
        if ([string]$source.Text -match '\bUseContext\s*\(') {
            continue
        }

        $actualDeviations.Add([pscustomobject]@{
            Type     = $moduleClass.Type
            File     = $moduleClass.File
            Line     = $moduleClass.Line
            Issue    = 'module-without-context'
            Contract = ''
        })
    }

    $remainingDebt = @(
        Get-ArrayItems $Rules.contextDebt | ForEach-Object {
            [pscustomobject]@{ Entry = $_; Remaining = (Get-RuleEntryCapacity $_) }
        }
    )
    foreach ($actual in $actualDeviations) {
        $matched = $null
        foreach ($candidate in $remainingDebt) {
            if ($candidate.Remaining -le 0) {
                continue
            }
            $entry = $candidate.Entry
            if ([string]$entry.type -ne $actual.Type -or
                (Normalize-RepoRelativePath ([string]$entry.file)) -ine $actual.File -or
                [string]$entry.issue -ne $actual.Issue) {
                continue
            }
            if ($actual.Issue -eq 'module-property-returns-T') {
                $entryContract = ''
                if ($null -ne $entry.PSObject.Properties['contract']) {
                    $entryContract = [string]$entry.contract
                }
                if ($entryContract -ne $actual.Contract) {
                    continue
                }
            }
            $matched = $candidate
            break
        }

        $description = if ($actual.Issue -eq 'module-property-returns-T') {
            "$($actual.Type) 的模块契约属性返回 T（$($actual.Contract)）"
        }
        else {
            "$($actual.Type) 无专用 context"
        }
        if ($null -eq $matched) {
            $details.Add("$($actual.File):$($actual.Line) $description 未登记")
        }
        else {
            $matched.Remaining = $matched.Remaining - 1
            $warnings.Add("上下文/属性债务：$description（$($actual.File)）归属 $($matched.Entry.task)：$($matched.Entry.reason)")
            $debtCount++
        }
    }

    if ($details.Count -gt 0) {
        return (New-PluginCheckResult -Name '3. 上下文/属性形态' -Pass $false `
                -Reason "发现 $($details.Count) 处未登记的上下文/属性偏差（已登记债务 $debtCount 处）。" `
                -Details $details.ToArray() -Warnings $warnings.ToArray() -DebtCount $debtCount)
    }

    $reason = if ($debtCount -gt 0) {
        "发现 $debtCount 处已登记上下文/属性债务（warning，不作为 FAIL）。"
    }
    else {
        '未发现上下文/属性债务。'
    }

    return (New-PluginCheckResult -Name '3. 上下文/属性形态' -Pass $true -Reason $reason `
            -Warnings $warnings.ToArray() -DebtCount $debtCount)
}

function Invoke-ReadmeCheck {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)]$Rules
    )

    $details = [System.Collections.Generic.List[string]]::new()
    $warnings = [System.Collections.Generic.List[string]]::new()
    $debtCount = 0
    $projects = @(Get-PluginProjects -RepoRoot $RepoRoot -Rules $Rules)
    $requiredSections = @(Get-ArrayItems $Rules.readme.requiredSections)
    $debtEntries = @(Get-ArrayItems $Rules.readme.debt)

    foreach ($project in $projects) {
        $readmeRelative = [string]$project.ReadmeRelative
        $matchingDebts = @(
            $debtEntries | Where-Object {
                (Normalize-RepoRelativePath ([string]$_.readme)) -ieq $readmeRelative
            }
        )

        if (-not (Test-Path -LiteralPath $project.ReadmePath -PathType Leaf)) {
            $details.Add("$readmeRelative 不存在（插件 $($project.Name) 的 README 缺失）")
            continue
        }

        $content = Get-Content -LiteralPath $project.ReadmePath -Raw
        $headings = @(
            [regex]::Matches($content, '(?m)^#{2,6}\s+(.+?)\s*$') |
                ForEach-Object { $_.Groups[1].Value.Trim() }
        )
        $missingSections = [System.Collections.Generic.List[string]]::new()
        foreach ($section in $requiredSections) {
            $pattern = [string]$section.pattern
            $found = $false
            foreach ($heading in $headings) {
                if ([regex]::IsMatch($heading, $pattern)) {
                    $found = $true
                    break
                }
            }
            if (-not $found) {
                $missingSections.Add([string]$section.id)
            }
        }

        if ($missingSections.Count -eq 0) {
            continue
        }

        if ($matchingDebts.Count -gt 0) {
            $registeredMissing = [System.Collections.Generic.List[string]]::new()
            foreach ($sectionId in $missingSections) {
                $isRegistered = $false
                foreach ($debt in $matchingDebts) {
                    foreach ($baselineSection in (Get-ArrayItems $debt.missingSections)) {
                        if ([string]$baselineSection -eq $sectionId) {
                            $isRegistered = $true
                            break
                        }
                    }
                    if ($isRegistered) {
                        break
                    }
                }
                if ($isRegistered) {
                    $registeredMissing.Add($sectionId)
                }
                else {
                    $details.Add("$readmeRelative 缺少未登记必备节「$sectionId」")
                }
            }

            if ($registeredMissing.Count -gt 0) {
                $tasks = @($matchingDebts | ForEach-Object { [string]$_.task } | Select-Object -Unique) -join '/'
                $warnings.Add("README $($project.Name) 缺节：$($registeredMissing -join '、')（归属 $tasks）")
                $debtCount += $registeredMissing.Count
            }
        }
        else {
            foreach ($sectionId in $missingSections) {
                $details.Add("$readmeRelative 缺少必备节「$sectionId」（新增或未登记插件）")
            }
        }
    }

    if ($details.Count -gt 0) {
        return (New-PluginCheckResult -Name '4. README 必备节' -Pass $false `
                -Reason "发现 $($details.Count) 处未登记的 README 缺节（已登记债务 $debtCount 个缺节）。" `
                -Details $details.ToArray() -Warnings $warnings.ToArray() -DebtCount $debtCount)
    }

    $reason = if ($debtCount -gt 0) {
        "$($projects.Count) 个产品插件 README 共 $debtCount 个缺节为已登记债务（warning，不作为 FAIL）。"
    }
    else {
        "$($projects.Count) 个产品插件 README 必备节齐全。"
    }

    return (New-PluginCheckResult -Name '4. README 必备节' -Pass $true -Reason $reason `
            -Warnings $warnings.ToArray() -DebtCount $debtCount)
}

function Invoke-PluginShapeChecks {
    param(
        [Parameter(Mandatory)][string]$RepoRoot,
        [Parameter(Mandatory)][string]$RulesPath
    )

    $rules = Read-PluginRules -Path $RulesPath
    $sources = @(Get-PluginSources -RepoRoot $RepoRoot -Rules $rules)
    $classes = @(Get-PluginClasses -Sources $sources)
    $results = @(
        Invoke-IoCPluginWhitelistCheck -Sources $sources -Classes $classes -Rules $rules
        Invoke-BuildDebtCheck -Sources $sources -Classes $classes -Rules $rules
        Invoke-ContextDebtCheck -Sources $sources -Classes $classes -Rules $rules
        Invoke-ReadmeCheck -RepoRoot $RepoRoot -Rules $rules
    )

    $debtCount = 0
    foreach ($result in $results) {
        $debtCount += [int]$result.DebtCount
    }

    return [pscustomobject]@{
        Results   = $results
        DebtCount = $debtCount
    }
}

function Test-PluginGateFailure {
    param(
        [Parameter(Mandatory)]$Outcome,
        [bool]$Strict
    )

    $failed = @($Outcome.Results | Where-Object { -not $_.Pass })
    if ($failed.Count -gt 0) {
        return $true
    }

    if ($Strict -and $Outcome.DebtCount -gt 0) {
        return $true
    }

    return $false
}

function Set-SelfTestFile {
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$RelativePath,
        [Parameter(Mandatory)][string]$Content
    )

    $normalized = $RelativePath.Replace('/', [System.IO.Path]::DirectorySeparatorChar)
    $fullPath = Join-Path $Root $normalized
    $directory = Split-Path -Parent $fullPath
    if (-not (Test-Path -LiteralPath $directory -PathType Container)) {
        New-Item -ItemType Directory -Path $directory -Force | Out-Null
    }
    Set-Content -LiteralPath $fullPath -Value $Content -Encoding utf8
}

function Write-SelfTestRules {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)]$Rules
    )

    $Rules | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath $Path -Encoding utf8
}

function Get-SelfTestRequiredSections {
    return @(
        [ordered]@{ id = '意义'; pattern = '^意义$'; kind = 'existing' }
        [ordered]@{ id = '边界'; pattern = '^边界(?:（[^）]*）)?$'; kind = 'existing' }
        [ordered]@{ id = '依赖方向'; pattern = '^依赖方向'; kind = 'existing' }
        [ordered]@{ id = '边界变化'; pattern = '^边界变化'; kind = 'existing' }
        [ordered]@{ id = '提供什么'; pattern = '^提供什么'; kind = 'supplement' }
        [ordered]@{ id = '宿主基础设施例外'; pattern = '^宿主基础设施'; kind = 'supplement' }
        [ordered]@{ id = '释放什么'; pattern = '^释放什么'; kind = 'supplement' }
        [ordered]@{ id = '测试接缝'; pattern = '^测试接缝'; kind = 'supplement' }
        [ordered]@{ id = '已知缺口'; pattern = '^已知缺口'; kind = 'supplement' }
    )
}

function New-SelfTestRules {
    return [ordered]@{
        source          = 'selftest'
        hostServices    = @('ILocalizationService', 'IMenuRegistry', 'IPluginGovernance', 'IThemeService')
        excludedPlugins = @(
            [ordered]@{
                type    = 'BrokenModule'
                project = 'src/Plugins/Modules/ImageLyre.Module.Broken'
                reason  = '故障样本'
                task    = 'T01'
            }
        )
        ioc             = [ordered]@{
            implementations = @(
                [ordered]@{
                    type   = 'SampleModule'
                    file   = 'src/Plugins/Modules/ImageLyre.Module.Sample/SampleModule.cs'
                    reason = 'selftest'
                    task   = 'T04'
                }
            )
            calls           = @(
                [ordered]@{
                    implementation = 'SampleModule'
                    target         = 'ILocalizationService'
                    file           = 'src/Plugins/Modules/ImageLyre.Module.Sample/SampleModuleContext.cs'
                    callSite       = 'SampleModuleContext.Localization'
                    reason         = 'selftest'
                    task           = 'T04'
                }
            )
        }
        pluginScans     = @(
            [ordered]@{
                implementation = 'SampleModule'
                file           = 'src/Plugins/Modules/ImageLyre.Module.Sample/SampleModule.cs'
                member         = 'IPluginManager.Plugins'
                callSite       = 'SampleModule.Scan'
                reason         = 'selftest'
                task           = 'T05'
            }
        )
        buildDebt       = @()
        contextDebt     = @()
        readme          = [ordered]@{
            requiredSections = (Get-SelfTestRequiredSections)
            debt             = @()
        }
    }
}

function New-SelfTestRepo {
    param([Parameter(Mandatory)][string]$Root)

    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/ImageLyre.Module.Sample.csproj' `
        -Content '<Project Sdk="Microsoft.NET.Sdk"></Project>'
    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/SampleModule.cs' -Content @'
using Cangming.PicoPlugins.Core.Modules;

namespace ImageLyre.Module.Sample;

public sealed class SampleModule : BasePicoModule<ISampleService>, ISupportUsingIoC, ISupportUsingPlugin
{
    private readonly SampleModuleContext _context;

    public SampleModule() : base()
    {
        _context = new SampleModuleContext();
        UseContext(_context);
    }

    public void Scan(IPluginManager manager)
    {
        _ = manager.Plugins;
    }
}
'@
    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/SampleModuleContext.cs' -Content @'
using Cangming.PicoPlugins.Core.Modules;

namespace ImageLyre.Module.Sample;

internal sealed class SampleModuleContext : BaseModuleContext
{
    private Lazy<IIoCManager>? _ioc;

    public ILocalizationService Localization => _ioc?.Value.Resolve<ILocalizationService>()
        ?? throw new System.InvalidOperationException();
}
'@
    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/README.md' -Content @'
# ImageLyre.Module.Sample

## 意义

selftest。

## 边界

selftest。

## 依赖方向

selftest。

## 边界变化时改哪份文档

selftest。

## 提供什么

selftest。

## 宿主基础设施例外

selftest。

## 释放什么

selftest。

## 测试接缝

selftest。

## 已知缺口

selftest。
'@

    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Broken/ImageLyre.Module.Broken.csproj' `
        -Content '<Project Sdk="Microsoft.NET.Sdk"></Project>'
    Set-SelfTestFile -Root $Root `
        -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Broken/BrokenModule.cs' -Content @'
namespace ImageLyre.Module.Broken;

public sealed class BrokenModule : BasePicoModule
{
    public BrokenModule() : base()
    {
        throw new System.InvalidOperationException("故障样本");
    }
}
'@

    Set-SelfTestFile -Root $Root `
        -RelativePath 'tests/fixtures/ImageLyre.Module.TestInstall/TestInstallModule.cs' -Content @'
namespace ImageLyre.Module.TestInstall;

public sealed class TestInstallModule : BasePicoModule<ITestService>
{
    public override Lazy<ITestService> Build(params object[] args) =>
        throw new System.NotSupportedException();

    public static void ResolveProbe(IIoCManager ioc)
    {
        _ = ioc.Resolve<IPreferencesService>();
    }
}
'@
}

function Invoke-SelfTest {
    $tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
        'ImageLyre.VerifyPlugins.' + [guid]::NewGuid().ToString('N'))
    try {
        New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

        $legalRoot = Join-Path $tempRoot 'legal'
        New-SelfTestRepo -Root $legalRoot
        $legalRulesPath = Join-Path $tempRoot 'legal-rules.json'
        Write-SelfTestRules -Path $legalRulesPath -Rules (New-SelfTestRules)
        $legalOutcome = Invoke-PluginShapeChecks -RepoRoot $legalRoot -RulesPath $legalRulesPath
        $legalFailed = @($legalOutcome.Results | Where-Object { -not $_.Pass })
        if ($legalFailed.Count -gt 0) {
            Write-Host "SELFTEST FAIL 合法样本被误报：$((($legalFailed | ForEach-Object { "$($_.Name) $($_.Reason)" }) -join '；'))"
            return $false
        }
        if ($legalOutcome.DebtCount -ne 0) {
            Write-Host "SELFTEST FAIL 合法样本债务数应为 0，实际为 $($legalOutcome.DebtCount)。"
            return $false
        }
        if (Test-PluginGateFailure -Outcome $legalOutcome -Strict $true) {
            Write-Host 'SELFTEST FAIL 无债务的合法样本在 -Strict 下不应失败。'
            return $false
        }
        Write-Host 'SELFTEST PASS 合法样本：已登记 IoC/清单扫描通过，Module.Broken 与 tests 夹具不误报。'

        $iocTargetRoot = Join-Path $tempRoot 'ioc-target'
        New-SelfTestRepo -Root $iocTargetRoot
        Set-SelfTestFile -Root $iocTargetRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/IocProbe.cs' -Content @'
namespace ImageLyre.Module.Sample;

internal static class IocProbe
{
    public static void Check(IIoCManager ioc)
    {
        _ = ioc.Resolve<IPreferencesService>();
    }
}
'@
        $iocTargetRulesPath = Join-Path $tempRoot 'ioc-target-rules.json'
        Write-SelfTestRules -Path $iocTargetRulesPath -Rules (New-SelfTestRules)
        $iocTargetOutcome = Invoke-PluginShapeChecks -RepoRoot $iocTargetRoot -RulesPath $iocTargetRulesPath
        $iocTargetResult = $iocTargetOutcome.Results[0]
        if ($iocTargetResult.Pass -or -not ($iocTargetResult.Details -match 'IPreferencesService')) {
            Write-Host 'SELFTEST FAIL 已登记插件新增 Resolve<IPreferencesService> 未被报为未登记目标。'
            return $false
        }
        Write-Host 'SELFTEST PASS IoC 目标：已登记插件内新增 Resolve<IPreferencesService> 被报。'

        $iocImplRoot = Join-Path $tempRoot 'ioc-impl'
        New-SelfTestRepo -Root $iocImplRoot
        Set-SelfTestFile -Root $iocImplRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/IoCFeatureProbe.cs' -Content @'
namespace ImageLyre.Module.Sample;

internal sealed class IoCFeatureProbe : BasePicoFeatures, ISupportUsingIoC
{
}
'@
        $iocImplRulesPath = Join-Path $tempRoot 'ioc-impl-rules.json'
        Write-SelfTestRules -Path $iocImplRulesPath -Rules (New-SelfTestRules)
        $iocImplOutcome = Invoke-PluginShapeChecks -RepoRoot $iocImplRoot -RulesPath $iocImplRulesPath
        $iocImplResult = $iocImplOutcome.Results[0]
        if ($iocImplResult.Pass -or -not ($iocImplResult.Details -match 'IoCFeatureProbe')) {
            Write-Host 'SELFTEST FAIL 新增 ISupportUsingIoC 实现未被报为未登记。'
            return $false
        }
        Write-Host 'SELFTEST PASS IoC 实现：新增未登记 ISupportUsingIoC 实现被报。'

        $buildRoot = Join-Path $tempRoot 'build'
        New-SelfTestRepo -Root $buildRoot
        Set-SelfTestFile -Root $buildRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/BuildProbeModule.cs' -Content @'
namespace ImageLyre.Module.Sample;

public sealed class BuildProbeModule : BasePicoModule<IBuildProbeService>
{
    public BuildProbeModule() : base()
    {
        UseContext(new BuildProbeContext());
    }

    public override Lazy<IBuildProbeService> Build(params object[] args) =>
        throw new System.NotSupportedException();
}

internal sealed class BuildProbeContext : BaseModuleContext
{
}
'@
        $buildRulesPath = Join-Path $tempRoot 'build-rules.json'
        Write-SelfTestRules -Path $buildRulesPath -Rules (New-SelfTestRules)
        $buildOutcome = Invoke-PluginShapeChecks -RepoRoot $buildRoot -RulesPath $buildRulesPath
        $buildResult = $buildOutcome.Results[1]
        if ($buildResult.Pass -or -not ($buildResult.Details -match 'BuildProbeModule')) {
            Write-Host 'SELFTEST FAIL 未登记 Build(params object[]) 覆盖被漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS Build：未登记 Build(params object[]) 覆盖被报。'

        $contextRoot = Join-Path $tempRoot 'context'
        New-SelfTestRepo -Root $contextRoot
        Set-SelfTestFile -Root $contextRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/ContextProbe.cs' -Content @'
namespace ImageLyre.Module.Sample;

internal sealed class ContextProbeContext : BaseModuleContext
{
    public ISampleContract Contract => Use<ISampleContract>().Value;
}
'@
        Set-SelfTestFile -Root $contextRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/NoContextModule.cs' -Content @'
namespace ImageLyre.Module.Sample;

public sealed class NoContextModule : BasePicoModule<INoContextService>
{
}
'@
        $contextRulesPath = Join-Path $tempRoot 'context-rules.json'
        Write-SelfTestRules -Path $contextRulesPath -Rules (New-SelfTestRules)
        $contextOutcome = Invoke-PluginShapeChecks -RepoRoot $contextRoot -RulesPath $contextRulesPath
        $contextResult = $contextOutcome.Results[2]
        if ($contextResult.Pass -or
            -not ($contextResult.Details -match 'ContextProbeContext') -or
            -not ($contextResult.Details -match 'NoContextModule')) {
            Write-Host 'SELFTEST FAIL 未登记上下文属性返回 T 或无 context Module 被漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS 上下文：未登记属性返回 T 与无 context Module 被报。'

        $readmeRoot = Join-Path $tempRoot 'readme'
        New-SelfTestRepo -Root $readmeRoot
        Set-SelfTestFile -Root $readmeRoot `
            -RelativePath 'src/Plugins/Features/ImageLyre.Feature.NewThing/ImageLyre.Feature.NewThing.csproj' `
            -Content '<Project Sdk="Microsoft.NET.Sdk"></Project>'
        Set-SelfTestFile -Root $readmeRoot `
            -RelativePath 'src/Plugins/Features/ImageLyre.Feature.NewThing/NewThingFeature.cs' -Content @'
namespace ImageLyre.Feature.NewThing;

public sealed class NewThingFeature : BasePicoFeatures
{
}
'@
        Set-SelfTestFile -Root $readmeRoot `
            -RelativePath 'src/Plugins/Features/ImageLyre.Feature.NewThing/README.md' -Content @'
# ImageLyre.Feature.NewThing

## 意义

selftest。

## 边界

selftest。

## 依赖方向

selftest。

## 边界变化时改哪份文档

selftest。
'@
        $readmeRulesPath = Join-Path $tempRoot 'readme-rules.json'
        Write-SelfTestRules -Path $readmeRulesPath -Rules (New-SelfTestRules)
        $readmeOutcome = Invoke-PluginShapeChecks -RepoRoot $readmeRoot -RulesPath $readmeRulesPath
        $readmeResult = $readmeOutcome.Results[3]
        if ($readmeResult.Pass -or -not ($readmeResult.Details -match 'ImageLyre.Feature.NewThing')) {
            Write-Host 'SELFTEST FAIL 新增插件 README 缺节被漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS README：新增插件缺补充节被报。'

        $debtRoot = Join-Path $tempRoot 'debt'
        New-SelfTestRepo -Root $debtRoot
        Set-SelfTestFile -Root $debtRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/BuildProbeModule.cs' -Content @'
namespace ImageLyre.Module.Sample;

public sealed class BuildProbeModule : BasePicoModule<IBuildProbeService>
{
    public BuildProbeModule() : base()
    {
        UseContext(new BuildProbeContext());
    }

    public override Lazy<IBuildProbeService> Build(params object[] args) =>
        throw new System.NotSupportedException();
}

internal sealed class BuildProbeContext : BaseModuleContext
{
}
'@
        Set-SelfTestFile -Root $debtRoot `
            -RelativePath 'src/Plugins/Modules/ImageLyre.Module.Sample/ContextProbe.cs' -Content @'
namespace ImageLyre.Module.Sample;

internal sealed class ContextProbeContext : BaseModuleContext
{
    public ISampleContract Contract => Use<ISampleContract>().Value;
}
'@
        $debtReadmePath = Join-Path $debtRoot (
            'src\Plugins\Modules\ImageLyre.Module.Sample\README.md')
        $debtReadme = Get-Content -LiteralPath $debtReadmePath -Raw
        $debtReadme = [regex]::Replace($debtReadme, '(?ms)^## 测试接缝\r?\n.*?(?=^## 已知缺口)', '')
        Set-Content -LiteralPath $debtReadmePath -Value $debtReadme -Encoding utf8
        $debtRules = New-SelfTestRules
        $debtRules.buildDebt = @(
            [ordered]@{
                type   = 'BuildProbeModule'
                file   = 'src/Plugins/Modules/ImageLyre.Module.Sample/BuildProbeModule.cs'
                reason = 'selftest'
                task   = 'T04'
            }
        )
        $debtRules.contextDebt = @(
            [ordered]@{
                type     = 'ContextProbeContext'
                file     = 'src/Plugins/Modules/ImageLyre.Module.Sample/ContextProbe.cs'
                issue    = 'module-property-returns-T'
                contract = 'ISampleContract'
                reason   = 'selftest'
                task     = 'T04'
            }
        )
        $debtRules.readme.debt = @(
            [ordered]@{
                plugin          = 'ImageLyre.Module.Sample'
                readme          = 'src/Plugins/Modules/ImageLyre.Module.Sample/README.md'
                missingSections = @('测试接缝')
                reason          = 'selftest'
                task            = 'T04'
            }
        )
        $debtRulesPath = Join-Path $tempRoot 'debt-rules.json'
        Write-SelfTestRules -Path $debtRulesPath -Rules $debtRules
        $debtOutcome = Invoke-PluginShapeChecks -RepoRoot $debtRoot -RulesPath $debtRulesPath
        $debtFailed = @($debtOutcome.Results | Where-Object { -not $_.Pass })
        if ($debtFailed.Count -gt 0) {
            Write-Host "SELFTEST FAIL 已登记债务样本被报 FAIL：$((($debtFailed | ForEach-Object { "$($_.Name) $($_.Reason)" }) -join '；'))"
            return $false
        }
        if ($debtOutcome.DebtCount -ne 3) {
            Write-Host "SELFTEST FAIL 债务样本应输出 3 处债务，实际为 $($debtOutcome.DebtCount)。"
            return $false
        }
        if (Test-PluginGateFailure -Outcome $debtOutcome -Strict $false) {
            Write-Host 'SELFTEST FAIL 债务样本在默认（非 Strict）下不应失败。'
            return $false
        }
        if (-not (Test-PluginGateFailure -Outcome $debtOutcome -Strict $true)) {
            Write-Host 'SELFTEST FAIL 债务样本在 -Strict 下应失败。'
            return $false
        }
        Write-Host 'SELFTEST PASS 债务与 -Strict：已登记债务只报 warning，-Strict 下升级为失败。'

        return $true
    }
    finally {
        if (Test-Path -LiteralPath $tempRoot) {
            Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}

if ($SelfTest) {
    try {
        $selfTestPassed = Invoke-SelfTest
    }
    catch {
        Write-Host "ERROR 插件形态门禁自测执行失败：$($_.Exception.Message)"
        exit 2
    }

    if (-not $selfTestPassed) {
        exit 2
    }

    Write-Host 'SELFTEST 结果：PASS。'
    exit 0
}

try {
    $outcome = Invoke-PluginShapeChecks `
        -RepoRoot $script:repoRoot `
        -RulesPath (Join-Path $PSScriptRoot 'verify-plugins-rules.json')
}
catch {
    Write-Host "ERROR 插件形态门禁执行失败：$($_.Exception.Message)"
    exit 2
}

$failed = @($outcome.Results | Where-Object { -not $_.Pass })
foreach ($result in $outcome.Results) {
    if ($result.Pass) {
        Write-Host "PASS $($result.Name)：$($result.Reason)"
    }
    else {
        Write-Host "FAIL $($result.Name)：$($result.Reason)"
        foreach ($detail in @($result.Details | Select-Object -First 30)) {
            Write-Host "  - $detail"
        }
    }
    foreach ($warning in @($result.Warnings)) {
        Write-Host "  WARN $warning"
    }
}

$debtParts = @(
    $outcome.Results | Where-Object { $_.DebtCount -gt 0 } |
        ForEach-Object { "$($_.Name)=$($_.DebtCount)" }
)
$debtBreakdown = if ($debtParts.Count -gt 0) { $debtParts -join '，' } else { '无' }
Write-Host "warning 债务总数：$($outcome.DebtCount)（$debtBreakdown）"

if ($failed.Count -gt 0) {
    Write-Host "结果：$($failed.Count) 项 FAIL。"
    exit 1
}

if ($Strict -and $outcome.DebtCount -gt 0) {
    Write-Host "结果：-Strict 下仍有 $($outcome.DebtCount) 项已登记债务，退出 1。"
    exit 1
}

if ($Strict) {
    Write-Host '结果：4 项全部 PASS 且无债务（-Strict）。'
    exit 0
}

Write-Host '结果：4 项检查无未登记偏差（PASS）；已登记债务以 warning 输出。'
exit 0
