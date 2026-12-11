<#
.SYNOPSIS
    Lyre Lab 主题边界的只读守卫。

.DESCRIPTION
    三项检查：
    1. 主题文件所有 <Token Name> 必须在 DESIGN-0003 §5.1–§5.3 的颜色/字号/形状白名单内，
       并拒绝 canvas.ink/canvas.edge/surface.canvas 与输入底覆盖类 Token；
    2. 壳工程 ImageLyre.Module.Shell 的 *.cs/*.axaml 不出现表外颜色字面量、Color.FromRgb/FromArgb
       构造或具体 Brushes 颜色；
    3. 除 Module.Shell 外的插件不出现 WithInitialTheme/ApplyAsync/ApplyThemeAsync/Inherit=false、
       IAtomUIThemeService 或 IThemeManager 的 Apply* 切换成员；SharedTokenResource、
       ThemeConfigProvider 与 UseAntDesign 取值包提及不受影响。

.NOTES
    运行方式：pwsh scripts/qa/verify-theme.ps1
              pwsh scripts/qa/verify-theme.ps1 -SelfTest
    退出码：0 全部 PASS；1 有违规；2 脚本自身错误或自测失败。
    白名单是 scripts/qa/theme-token-allowlist.json 的可执行数据，与设计表同源；
    设计 §5 的 Token 表变化、输入底策略变化或壳清理范围变化时，同步本脚本、JSON 与本目录 README。
    ponytail：白名单只覆盖当前 T02/T03 实际使用的 Token；新增主题能力先改设计与白名单，再加检查。
#>

#Requires -Version 7.0

param(
    [switch]$SelfTest
)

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

function Remove-XamlComments {
    param([AllowNull()][string]$Text)

    if ($null -eq $Text) {
        return ''
    }

    $evaluator = [System.Text.RegularExpressions.MatchEvaluator] {
        param($match)
        return [regex]::Replace($match.Value, '[^\r\n]', ' ')
    }

    return [regex]::Replace($Text, '(?s)<!--.*?-->', $evaluator)
}

function Read-ThemeAllowlist {
    param([Parameter(Mandatory)][string]$Path)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "主题 Token 白名单不存在：$Path"
    }

    $config = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    foreach ($property in @('allowedTokens', 'forbiddenTokens', 'forbiddenPatterns',
            'forbiddenControlIds', 'forbiddenControlTokenPatterns')) {
        if ($null -eq $config.PSObject.Properties[$property]) {
            throw "主题 Token 白名单缺少字段：$property"
        }
    }

    return $config
}

function Invoke-ThemeTokenCheck {
    param(
        [Parameter(Mandatory)][string]$ThemePath,
        [Parameter(Mandatory)][string]$AllowlistPath
    )

    $details = [System.Collections.Generic.List[string]]::new()
    $config = Read-ThemeAllowlist -Path $AllowlistPath

    if (-not (Test-Path -LiteralPath $ThemePath -PathType Leaf)) {
        throw "主题文件不存在：$ThemePath"
    }

    [xml]$document = Get-Content -LiteralPath $ThemePath -Raw
    $namespace = [System.Xml.XmlNamespaceManager]::new($document.NameTable)
    $namespace.AddNamespace('t', 'https://atomui.net/schemas/theme/v2')
    $tokens = @($document.SelectNodes('//t:Token', $namespace))

    if ($tokens.Count -eq 0) {
        return (New-CheckResult -Name '1. 主题 Token 白名单' -Pass $false `
            -Reason '主题文件没有任何 <Token Name>，白名单守卫无法生效。')
    }

    $allowed = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($name in @($config.allowedTokens)) {
        if (-not [string]::IsNullOrWhiteSpace([string]$name)) {
            [void]$allowed.Add([string]$name)
        }
    }

    $forbidden = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::Ordinal)
    foreach ($name in @($config.forbiddenTokens)) {
        if (-not [string]::IsNullOrWhiteSpace([string]$name)) {
            [void]$forbidden.Add([string]$name)
        }
    }

    $forbiddenPatterns = @(
        @($config.forbiddenPatterns) |
            Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) } |
            ForEach-Object { [regex]::new([string]$_, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) }
    )

    $forbiddenControlIds = [System.Collections.Generic.HashSet[string]]::new(
        [System.StringComparer]::OrdinalIgnoreCase)
    foreach ($id in @($config.forbiddenControlIds)) {
        if (-not [string]::IsNullOrWhiteSpace([string]$id)) {
            [void]$forbiddenControlIds.Add([string]$id)
        }
    }

    $forbiddenControlPatterns = @(
        @($config.forbiddenControlTokenPatterns) |
            Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) } |
            ForEach-Object { [regex]::new([string]$_, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase) }
    )

    foreach ($token in $tokens) {
        $name = [string]$token.GetAttribute('Name')
        $location = Get-RepoRelativePath $ThemePath
        if ([string]::IsNullOrWhiteSpace($name)) {
            $details.Add("${location}: <Token> 缺少 Name")
            continue
        }

        if ($forbidden.Contains($name)) {
            $details.Add("${location}: 禁止 Token $name")
            continue
        }

        $forbiddenByPattern = $false
        foreach ($pattern in $forbiddenPatterns) {
            if ($pattern.IsMatch($name)) {
                $details.Add("${location}: 禁止 Token $name（匹配 $($pattern.ToString())）")
                $forbiddenByPattern = $true
                break
            }
        }
        if ($forbiddenByPattern) {
            continue
        }

        if (-not $allowed.Contains($name)) {
            $details.Add("${location}: 表外 Token $name")
            continue
        }

        $node = $token.ParentNode
        $controlId = ''
        while ($null -ne $node -and $node.NodeType -eq [System.Xml.XmlNodeType]::Element) {
            if ($node.LocalName -eq 'Control') {
                $controlId = [string]$node.GetAttribute('Id')
                break
            }
            $node = $node.ParentNode
        }

        if (-not [string]::IsNullOrWhiteSpace($controlId) -and $forbiddenControlIds.Contains($controlId)) {
            foreach ($pattern in $forbiddenControlPatterns) {
                if ($pattern.IsMatch($name)) {
                    $details.Add("${location}: 控件 $controlId 的输入底覆盖 Token $name")
                    break
                }
            }
        }
    }

    if ($details.Count -gt 0) {
        return (New-CheckResult -Name '1. 主题 Token 白名单' -Pass $false `
            -Reason "发现 $($details.Count) 个表外或禁止 Token。" -Details $details.ToArray())
    }

    return (New-CheckResult -Name '1. 主题 Token 白名单' -Pass $true `
        -Reason "主题文件 $($tokens.Count) 个 Token 均在 §5 白名单内。")
}

function Invoke-ShellColorCheck {
    param([Parameter(Mandatory)][string]$ShellRoot)

    $details = [System.Collections.Generic.List[string]]::new()
    $files = @(
        Get-ChildItem -LiteralPath $ShellRoot -Recurse -File -Include '*.cs', '*.axaml' |
            Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' }
    )

    if ($files.Count -eq 0) {
        return (New-CheckResult -Name '2. 壳颜色字面量' -Pass $false `
            -Reason "未在 $ShellRoot 找到壳的 *.cs/*.axaml。")
    }

    $hexPattern = [regex]'(?<![0-9A-Za-z_])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6})\b'
    $fromRgbPattern = [regex]'\bColor\.FromRgb\s*\('
    $fromArgbPattern = [regex]'\bColor\.FromArgb\b'
    $brushesPattern = [regex]'\bBrushes\.(?!Transparent\b)([A-Za-z_][A-Za-z0-9_]*)'

    foreach ($file in $files) {
        $raw = Get-Content -LiteralPath $file.FullName -Raw
        $text = if ($file.Extension -eq '.axaml') {
            Remove-XamlComments $raw
        }
        else {
            Remove-CSharpComments $raw
        }

        $relative = Get-RepoRelativePath $file.FullName

        foreach ($match in $hexPattern.Matches($text)) {
            $line = Get-LineNumber -Text $text -Index $match.Index
            $details.Add("${relative}:$line 颜色字面量 $($match.Value)")
        }

        foreach ($match in $fromRgbPattern.Matches($text)) {
            $line = Get-LineNumber -Text $text -Index $match.Index
            $details.Add("${relative}:$line Color.FromRgb 构造颜色")
        }

        foreach ($match in $fromArgbPattern.Matches($text)) {
            $start = [Math]::Max(0, $match.Index - 160)
            $length = [Math]::Min(420, $text.Length - $start)
            $context = $text.Substring($start, $length)
            # 画布色由 LyreCanvasPalette 的 uint ARGB 机械转换，不是表外颜色字面量；允许 argb 变量上下文。
            if ($context -notmatch 'LyreCanvasPalette|\bargb\b') {
                $line = Get-LineNumber -Text $text -Index $match.Index
                $details.Add("${relative}:$line Color.FromArgb 构造颜色")
            }
        }

        foreach ($match in $brushesPattern.Matches($text)) {
            $line = Get-LineNumber -Text $text -Index $match.Index
            $details.Add("${relative}:$line Brushes.$($match.Groups[1].Value)")
        }
    }

    if ($details.Count -gt 0) {
        return (New-CheckResult -Name '2. 壳颜色字面量' -Pass $false `
            -Reason "发现 $($details.Count) 个表外颜色写法。" -Details $details.ToArray())
    }

    return (New-CheckResult -Name '2. 壳颜色字面量' -Pass $true `
        -Reason "扫描 $($files.Count) 个壳文件，未发现表外颜色字面量。")
}

function Invoke-PluginThemeApiCheck {
    param([Parameter(Mandatory)][string]$PluginsRoot)

    $details = [System.Collections.Generic.List[string]]::new()
    $files = @(
        Get-ChildItem -LiteralPath $PluginsRoot -Recurse -File -Include '*.cs', '*.axaml' |
            Where-Object {
                $_.FullName -notmatch '[\\/](obj|bin)[\\/]' -and
                $_.FullName -notmatch '[\\/]ImageLyre\.Module\.Shell[\\/]'
            }
    )

    if ($files.Count -eq 0) {
        return (New-CheckResult -Name '3. 插件主题 API 黑名单' -Pass $false `
            -Reason "未在 $PluginsRoot 找到除 Module.Shell 外的插件源码。")
    }

    $patterns = @(
        [pscustomobject]@{ Label = 'WithInitialTheme'; Pattern = '\bWithInitialTheme\b' },
        [pscustomobject]@{ Label = 'ApplyAsync'; Pattern = '\bApplyAsync\s*\(' },
        [pscustomobject]@{ Label = 'ApplyThemeAsync'; Pattern = '\bApplyThemeAsync\s*\(' },
        [pscustomobject]@{ Label = 'IAtomUIThemeService'; Pattern = '\bIAtomUIThemeService\b' },
        [pscustomobject]@{ Label = 'Inherit=false'; Pattern = '\bInherit\s*=\s*false\b' },
        [pscustomobject]@{ Label = 'IThemeManager.Apply*'; Pattern = '\bIThemeManager\b[\s\S]{0,500}?\.\s*Apply(?:Async|ThemeAsync)?\s*\(' }
    ) | ForEach-Object {
        [pscustomobject]@{
            Label = $_.Label
            Regex = [regex]::new($_.Pattern, [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
        }
    }

    foreach ($file in $files) {
        $raw = Get-Content -LiteralPath $file.FullName -Raw
        $text = if ($file.Extension -eq '.axaml') {
            Remove-XamlComments $raw
        }
        else {
            Remove-CSharpComments $raw
        }

        $relative = Get-RepoRelativePath $file.FullName
        foreach ($pattern in $patterns) {
            foreach ($match in $pattern.Regex.Matches($text)) {
                $line = Get-LineNumber -Text $text -Index $match.Index
                $details.Add("${relative}:$line 命中 $($pattern.Label)")
            }
        }
    }

    if ($details.Count -gt 0) {
        return (New-CheckResult -Name '3. 插件主题 API 黑名单' -Pass $false `
            -Reason "插件源码命中 $($details.Count) 处主题切换 API。" -Details $details.ToArray())
    }

    return (New-CheckResult -Name '3. 插件主题 API 黑名单' -Pass $true `
        -Reason "扫描 $($files.Count) 个非壳插件文件，未命中主题切换 API。")
}

function Invoke-SelfTest {
    $tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) (
        'ImageLyre.VerifyTheme.' + [guid]::NewGuid().ToString('N'))
    $themeLegal = Join-Path $tempRoot 'theme-legal.xml'
    $themeIllegal = Join-Path $tempRoot 'theme-illegal.xml'
    $shellLegal = Join-Path $tempRoot 'ShellLegal.cs'
    $shellLegalAxaml = Join-Path $tempRoot 'ShellLegal.axaml'
    $shellIllegal = Join-Path $tempRoot 'ShellIllegal.cs'
    $shellIllegalAxaml = Join-Path $tempRoot 'ShellIllegal.axaml'
    $pluginLegal = Join-Path $tempRoot 'PluginLegal.cs'
    $pluginIllegal = Join-Path $tempRoot 'PluginIllegal.cs'
    try {
        New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

        @'
<?xml version="1.0" encoding="utf-8"?>
<Theme xmlns="https://atomui.net/schemas/theme/v2" Id="Legal" Name="Legal" Language="AntDesign">
  <Tokens>
    <Token Name="ColorPrimary" Value="#B83A24" />
    <Token Name="FontSize" Value="13" />
    <Token Name="BorderRadius" Value="0" />
  </Tokens>
</Theme>
'@ | Set-Content -LiteralPath $themeLegal -Encoding utf8

        @'
<?xml version="1.0" encoding="utf-8"?>
<Theme xmlns="https://atomui.net/schemas/theme/v2" Id="Illegal" Name="Illegal" Language="AntDesign">
  <Tokens>
    <Token Name="canvas.ink" Value="#000000" />
  </Tokens>
</Theme>
'@ | Set-Content -LiteralPath $themeIllegal -Encoding utf8

        @'
using Avalonia.Media;

internal static class ShellLegal
{
    // 注释里的 #FF0000 与 Brushes.LightGray 必须被剥离，不算违规。
    internal static readonly IBrush Transparent = Brushes.Transparent;

    internal static Color FromPalette(uint argb) => Color.FromArgb(
        (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
'@ | Set-Content -LiteralPath $shellLegal -Encoding utf8

        @'
<UserControl xmlns="https://github.com/avaloniaui"
             Background="{DynamicResource ColorBgContainer}">
  <!-- 注释里的 #FF0000 必须被剥离，不算违规。 -->
</UserControl>
'@ | Set-Content -LiteralPath $shellLegalAxaml -Encoding utf8

        @'
using Avalonia.Media;

internal static class ShellIllegal
{
    internal static readonly IBrush Gray = Brushes.LightGray;
    internal static readonly Color Hardcoded = Color.FromArgb(255, 0, 0, 0);
}
'@ | Set-Content -LiteralPath $shellIllegal -Encoding utf8

        @'
<UserControl xmlns="https://github.com/avaloniaui"
             Background="#FF0000" />
'@ | Set-Content -LiteralPath $shellIllegalAxaml -Encoding utf8

        @'
internal static class PluginLegal
{
    internal const string Token = "SharedTokenResource";
    internal const string Provider = "ThemeConfigProvider";
    internal const string Language = "UseAntDesign";
    internal static IThemeManager? Manager;
}
'@ | Set-Content -LiteralPath $pluginLegal -Encoding utf8

        @'
internal static class PluginIllegal
{
    internal static void Switch(object service, IThemeManager manager)
    {
        service.WithInitialTheme();
        manager.ApplyAsync(default!, default);
    }
}
'@ | Set-Content -LiteralPath $pluginIllegal -Encoding utf8

        $allowlist = Join-Path $PSScriptRoot 'theme-token-allowlist.json'

        $legalTheme = Invoke-ThemeTokenCheck -ThemePath $themeLegal -AllowlistPath $allowlist
        if (-not $legalTheme.Pass) {
            Write-Host "SELFTEST FAIL 主题 Token 合法样例被误报：$($legalTheme.Reason)"
            return $false
        }
        $illegalTheme = Invoke-ThemeTokenCheck -ThemePath $themeIllegal -AllowlistPath $allowlist
        if ($illegalTheme.Pass) {
            Write-Host 'SELFTEST FAIL 主题 Token 的 canvas.ink 漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS 主题 Token：违规 canvas.ink 被报，合法 Token 通过。'

        $legalShellRoot = Join-Path $tempRoot 'shell-legal'
        New-Item -ItemType Directory -Path $legalShellRoot -Force | Out-Null
        Copy-Item -LiteralPath $shellLegal -Destination (Join-Path $legalShellRoot 'ShellLegal.cs')
        Copy-Item -LiteralPath $shellLegalAxaml -Destination (Join-Path $legalShellRoot 'ShellLegal.axaml')
        $legalShell = Invoke-ShellColorCheck -ShellRoot $legalShellRoot
        if (-not $legalShell.Pass) {
            Write-Host "SELFTEST FAIL 壳颜色合法样例被误报：$($legalShell.Reason)"
            return $false
        }
        $illegalShellRoot = Join-Path $tempRoot 'shell-illegal'
        New-Item -ItemType Directory -Path $illegalShellRoot -Force | Out-Null
        Copy-Item -LiteralPath $shellIllegal -Destination (Join-Path $illegalShellRoot 'ShellIllegal.cs')
        Copy-Item -LiteralPath $shellIllegalAxaml -Destination (Join-Path $illegalShellRoot 'ShellIllegal.axaml')
        $illegalShell = Invoke-ShellColorCheck -ShellRoot $illegalShellRoot
        if ($illegalShell.Pass) {
            Write-Host 'SELFTEST FAIL 壳颜色 Brushes.LightGray 漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS 壳颜色：违规 Brushes.LightGray 被报，合法 Transparent/调色板转换通过。'

        $legalPluginsRoot = Join-Path $tempRoot 'plugins-legal'
        New-Item -ItemType Directory -Path $legalPluginsRoot -Force | Out-Null
        Copy-Item -LiteralPath $pluginLegal -Destination (Join-Path $legalPluginsRoot 'PluginLegal.cs')
        $legalPlugin = Invoke-PluginThemeApiCheck -PluginsRoot $legalPluginsRoot
        if (-not $legalPlugin.Pass) {
            Write-Host "SELFTEST FAIL 插件合法样例被误报：$($legalPlugin.Reason)"
            return $false
        }
        $illegalPluginsRoot = Join-Path $tempRoot 'plugins-illegal'
        New-Item -ItemType Directory -Path $illegalPluginsRoot -Force | Out-Null
        Copy-Item -LiteralPath $pluginIllegal -Destination (Join-Path $illegalPluginsRoot 'PluginIllegal.cs')
        $illegalPlugin = Invoke-PluginThemeApiCheck -PluginsRoot $illegalPluginsRoot
        if ($illegalPlugin.Pass) {
            Write-Host 'SELFTEST FAIL 插件 Switch 的 WithInitialTheme 漏报。'
            return $false
        }
        Write-Host 'SELFTEST PASS 插件 API：违规 WithInitialTheme 被报，合法 SharedTokenResource/ThemeConfigProvider 通过。'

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
        Write-Host "ERROR 主题守卫自测执行失败：$($_.Exception.Message)"
        exit 2
    }

    if (-not $selfTestPassed) {
        exit 2
    }

    Write-Host 'SELFTEST 结果：3/3 PASS。'
    exit 0
}

try {
    $results = @(
        Invoke-ThemeTokenCheck `
            -ThemePath (Join-Path $script:repoRoot 'src\Infrastructure\ImageLyre.Shell.Theme\Themes\Lyre.theme.xml') `
            -AllowlistPath (Join-Path $PSScriptRoot 'theme-token-allowlist.json')
        Invoke-ShellColorCheck `
            -ShellRoot (Join-Path $script:repoRoot 'src\Plugins\Modules\ImageLyre.Module.Shell')
        Invoke-PluginThemeApiCheck `
            -PluginsRoot (Join-Path $script:repoRoot 'src\Plugins')
    )
}
catch {
    Write-Host "ERROR 主题守卫执行失败：$($_.Exception.Message)"
    exit 2
}

$failed = @($results | Where-Object { -not $_.Pass })
foreach ($result in $results) {
    if ($result.Pass) {
        Write-Host "PASS $($result.Name)：$($result.Reason)"
    }
    else {
        Write-Host "FAIL $($result.Name)：$($result.Reason)"
        foreach ($detail in @($result.Details | Select-Object -First 30)) {
            Write-Host "  - $detail"
        }
    }
}

if ($failed.Count -eq 0) {
    Write-Host '结果：3 项全部 PASS。'
    exit 0
}

exit 1
