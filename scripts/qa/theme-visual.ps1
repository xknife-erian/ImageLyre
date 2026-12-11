<#
.SYNOPSIS
    按 theme-sampling.json 采样 Lyre Lab 主窗体截图，并检查颜色与对比度。

.DESCRIPTION
    只消费 theme-capture.ps1 产出的 main-<appearance>.png 或既有同构 PNG，不调用截屏工具。
    对每个 pass/expected-after-t03 采样点按相对坐标取像素，允许 ±channelTolerance 通道误差和
    tolerancePx 邻域；缺失文件/坐标标 not-covered，坏 PNG 是脚本错误。对比度按规则文件里的
    token 组合计算，正文 ≥4.5:1、弱化/大字 ≥3:1。

.NOTES
    运行：pwsh scripts/qa/theme-visual.ps1 -FramesDir artifacts/theme-t07
    退出码：0 全部 pass 或仅 not-covered；1 任一 FAIL；2 参数/采样/规则/坏 PNG 等脚本错误。
    ponytail：默认 ±3/通道与 4.5/3.0 对比度阈值在 theme-visual-rules.json；阈值变化先改规则，
    不改本脚本。采样点只从 theme-sampling.json 读取，本脚本不复制坐标。
#>

#Requires -Version 7.0

param(
    [Parameter(Mandatory)][string]$FramesDir,
    [string]$Sampling = (Join-Path $PSScriptRoot 'theme-sampling.json'),
    [string]$Rules = (Join-Path $PSScriptRoot 'theme-visual-rules.json')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Convert-HexToRgb {
    param([AllowNull()][string]$Hex)

    if ([string]::IsNullOrWhiteSpace($Hex) -or $Hex -notmatch '^#([0-9A-Fa-f]{6})$') {
        return $null
    }

    return @(
        [Convert]::ToInt32($Hex.Substring(1, 2), 16)
        [Convert]::ToInt32($Hex.Substring(3, 2), 16)
        [Convert]::ToInt32($Hex.Substring(5, 2), 16)
    )
}

function Format-Rgb {
    param([Parameter(Mandatory)][System.Drawing.Color]$Color)

    return '#{0:X2}{1:X2}{2:X2}' -f $Color.R, $Color.G, $Color.B
}

function Get-FramePath {
    param(
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string]$Capture,
        [Parameter(Mandatory)][string]$Appearance
    )

    $name = '{0}-{1}.png' -f $Capture, $Appearance.ToLowerInvariant()
    $direct = Join-Path $Root $name
    if (Test-Path -LiteralPath $direct -PathType Leaf) {
        return $direct
    }

    $candidates = @(Get-ChildItem -LiteralPath $Root -Recurse -File -Filter $name)
    if ($candidates.Count -eq 0) {
        return $null
    }

    # 旧证据常同时有 sample-* 与 final-*；优先 final-*，避免把过期样图当终态。
    $preferred = @(
        $candidates |
            Where-Object { $_.Directory.Name -match '^(final|sample)-' } |
            Sort-Object FullName
    )
    if ($preferred.Count -gt 0) {
        return $preferred[0].FullName
    }

    return $candidates[0].FullName
}

function Get-PixelMatch {
    param(
        [Parameter(Mandatory)][System.Drawing.Bitmap]$Bitmap,
        [Parameter(Mandatory)][int]$X,
        [Parameter(Mandatory)][int]$Y,
        [Parameter(Mandatory)][int[]]$ExpectedRgb,
        [Parameter(Mandatory)][int]$TolerancePx,
        [Parameter(Mandatory)][int]$ChannelTolerance
    )

    $best = $null
    $bestDiff = [int]::MaxValue
    for ($dy = -$TolerancePx; $dy -le $TolerancePx; $dy++) {
        for ($dx = -$TolerancePx; $dx -le $TolerancePx; $dx++) {
            $px = $X + $dx
            $py = $Y + $dy
            if ($px -lt 0 -or $py -lt 0 -or $px -ge $Bitmap.Width -or $py -ge $Bitmap.Height) {
                continue
            }

            $color = $Bitmap.GetPixel($px, $py)
            $diff = [Math]::Max(
                [Math]::Abs([int]$color.R - $ExpectedRgb[0]),
                [Math]::Max(
                    [Math]::Abs([int]$color.G - $ExpectedRgb[1]),
                    [Math]::Abs([int]$color.B - $ExpectedRgb[2])))

            if ($diff -lt $bestDiff) {
                $bestDiff = $diff
                $best = $color
            }

            if ($diff -le $ChannelTolerance) {
                return [pscustomobject]@{
                    Matched = $true
                    Color = $color
                    Diff = $diff
                }
            }
        }
    }

    return [pscustomobject]@{
        Matched = $false
        Color = $best
        Diff = $bestDiff
    }
}

function Get-RelativeLuminance {
    param([Parameter(Mandatory)][int[]]$Rgb)

    $channels = @()
    foreach ($value in $Rgb) {
        $normalized = $value / 255.0
        if ($normalized -le 0.03928) {
            $channels += $normalized / 12.92
        }
        else {
            $channels += [Math]::Pow(($normalized + 0.055) / 1.055, 2.4)
        }
    }

    return 0.2126 * $channels[0] + 0.7152 * $channels[1] + 0.0722 * $channels[2]
}

function Get-ContrastRatio {
    param(
        [Parameter(Mandatory)][int[]]$Foreground,
        [Parameter(Mandatory)][int[]]$Background
    )

    $l1 = Get-RelativeLuminance $Foreground
    $l2 = Get-RelativeLuminance $Background
    $lighter = [Math]::Max($l1, $l2)
    $darker = [Math]::Min($l1, $l2)
    return ($lighter + 0.05) / ($darker + 0.05)
}

function Get-JsonFile {
    param([Parameter(Mandatory)][string]$Path, [Parameter(Mandatory)][string]$Label)

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "$Label 不存在：$Path"
    }

    return (Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json)
}

if (-not (Test-Path -LiteralPath $FramesDir -PathType Container)) {
    Write-Host "ERROR 截图目录不存在：$FramesDir"
    exit 2
}

$framesRoot = (Resolve-Path -LiteralPath $FramesDir).Path
$frameCache = @{}
$exitCode = 0

try {
    $samplingDoc = Get-JsonFile -Path $Sampling -Label '采样 JSON'
    $rulesDoc = Get-JsonFile -Path $Rules -Label '规则 JSON'

    $samples = @($samplingDoc.samples)
    if ($samples.Count -eq 0) {
        throw '采样 JSON 没有 samples。'
    }

    $appearances = @($samplingDoc.appearances)
    if ($appearances.Count -eq 0) {
        $appearances = @('light', 'dark')
    }

    $channelTolerance = 3
    if ($null -ne $rulesDoc.PSObject.Properties['channelTolerance']) {
        $channelTolerance = [int]$rulesDoc.channelTolerance
    }
    if ($channelTolerance -lt 0 -or $channelTolerance -gt 255) {
        throw "规则 channelTolerance 超出 0..255：$channelTolerance"
    }

    $bodyMin = 4.5
    $largeMin = 3.0
    $contrastPairs = @()
    if ($null -ne $rulesDoc.PSObject.Properties['contrast']) {
        $contrast = $rulesDoc.contrast
        if ($null -ne $contrast.PSObject.Properties['bodyMin']) {
            $bodyMin = [double]$contrast.bodyMin
        }
        if ($null -ne $contrast.PSObject.Properties['largeMin']) {
            $largeMin = [double]$contrast.largeMin
        }
        if ($null -ne $contrast.PSObject.Properties['pairs']) {
            $contrastPairs = @($contrast.pairs)
        }
    }

    $resultsById = @{}
    if ($null -ne $samplingDoc.PSObject.Properties['results'] -and
        $null -ne $samplingDoc.results.PSObject.Properties['points']) {
        foreach ($point in @($samplingDoc.results.points)) {
            $resultsById[[string]$point.id] = $point
        }
    }

    $surfacesByToken = @{}
    foreach ($surface in @($samplingDoc.surfaces)) {
        $surfacesByToken[[string]$surface.token] = $surface
    }

    $rows = [System.Collections.Generic.List[object]]::new()
    $passCount = 0
    $failCount = 0
    $notCoveredCount = 0

    foreach ($sample in $samples) {
        $sampleId = [string]$sample.id
        $expectedText = [System.Collections.Generic.List[string]]::new()
        $actualText = [System.Collections.Generic.List[string]]::new()
        $statuses = [System.Collections.Generic.List[string]]::new()
        $reasons = [System.Collections.Generic.List[string]]::new()
        $forcedResult = $resultsById[$sampleId]
        $forcedNotCovered = $null -ne $forcedResult -and [string]$forcedResult.status -eq 'not-yet-covered'

        foreach ($appearance in $appearances) {
            $appearanceKey = ([string]$appearance).ToLowerInvariant()
            $expectedHex = ''
            if ($null -ne $sample.PSObject.Properties['expected'] -and
                $null -ne $sample.expected.PSObject.Properties[$appearanceKey]) {
                $expectedHex = [string]$sample.expected.$appearanceKey
            }

            $expectedText.Add(('{0}={1}' -f $appearanceKey, $(if ($expectedHex) { $expectedHex } else { 'missing' })))

            if ($forcedNotCovered) {
                $statuses.Add('not-covered')
                $actualText.Add(('{0}=missing' -f $appearanceKey))
                $reasons.Add("results 标记 not-yet-covered")
                continue
            }

            if (-not $expectedHex) {
                $statuses.Add('not-covered')
                $actualText.Add(('{0}=missing' -f $appearanceKey))
                $reasons.Add("$appearanceKey 缺少 expected")
                continue
            }

            $expectedRgb = Convert-HexToRgb $expectedHex
            if ($null -eq $expectedRgb) {
                $statuses.Add('not-covered')
                $actualText.Add(('{0}=non-color' -f $appearanceKey))
                $reasons.Add("$appearanceKey expected 不是 #RRGGBB")
                continue
            }

            $capture = [string]$sample.capture
            $framePath = Get-FramePath -Root $framesRoot -Capture $capture -Appearance $appearanceKey
            if ($null -eq $framePath) {
                $statuses.Add('not-covered')
                $actualText.Add(('{0}=missing' -f $appearanceKey))
                $reasons.Add("缺少 $capture-$appearanceKey.png")
                continue
            }

            if (-not $frameCache.ContainsKey($framePath)) {
                try {
                    $frameCache[$framePath] = [System.Drawing.Bitmap]::new($framePath)
                }
                catch {
                    throw "坏 PNG 或无法解码：$framePath（$($_.Exception.Message)）"
                }
            }

            $bitmap = $frameCache[$framePath]
            $x = [int][Math]::Floor([double]$sample.x * $bitmap.Width)
            $y = [int][Math]::Floor([double]$sample.y * $bitmap.Height)
            if ($x -lt 0 -or $y -lt 0 -or $x -ge $bitmap.Width -or $y -ge $bitmap.Height) {
                $statuses.Add('not-covered')
                $actualText.Add(('{0}=missing' -f $appearanceKey))
                $reasons.Add("$appearanceKey 坐标超出图像")
                continue
            }

            $tolerancePx = 0
            if ($null -ne $sample.PSObject.Properties['tolerancePx']) {
                $tolerancePx = [int]$sample.tolerancePx
            }

            $match = Get-PixelMatch -Bitmap $bitmap -X $x -Y $y -ExpectedRgb $expectedRgb `
                -TolerancePx $tolerancePx -ChannelTolerance $channelTolerance
            $actualHex = if ($null -ne $match.Color) { Format-Rgb $match.Color } else { 'missing' }
            $actualText.Add(('{0}={1}' -f $appearanceKey, $actualHex))

            if ($match.Matched) {
                $statuses.Add('pass')
            }
            else {
                $statuses.Add('fail')
                $reasons.Add(("{0} 期望 {1} 实际 {2}（邻域 {3}px，通道差 {4}）" -f
                        $appearanceKey, $expectedHex, $actualHex, $tolerancePx, $match.Diff))
            }
        }

        if ($statuses.Count -eq 0) {
            $status = 'not-covered'
        }
        elseif ($statuses.Contains('fail')) {
            $status = 'fail'
        }
        elseif ($statuses.Contains('not-covered')) {
            $status = 'not-covered'
        }
        else {
            $status = 'pass'
        }

        if ($status -eq 'pass') { $passCount++ }
        elseif ($status -eq 'fail') { $failCount++ }
        else { $notCoveredCount++ }

        $reason = ($reasons | Select-Object -Unique) -join '；'
        $row = [pscustomobject]@{
            Id = $sampleId
            Kind = [string]$sample.kind
            Expected = $expectedText -join ' '
            Actual = $actualText -join ' '
            Status = $status
            Reason = $reason
        }
        $rows.Add($row)

        $prefix = switch ($status) {
            'pass' { 'PASS' }
            'fail' { 'FAIL' }
            default { 'NOT-COVERED' }
        }
        $suffix = if ($reason) { "（$reason）" } else { '' }
        Write-Host "$prefix $sampleId expected[$($row.Expected)] actual[$($row.Actual)]$suffix"
    }

    $contrastFail = 0
    $contrastNotCovered = 0
    $contrastPass = 0
    foreach ($pair in $contrastPairs) {
        $pairSampleId = [string]$pair.sample
        $sample = @($samples | Where-Object { [string]$_.id -eq $pairSampleId }) | Select-Object -First 1
        if ($null -eq $sample) {
            Write-Host "NOT-COVERED contrast $pairSampleId（采样点不存在）"
            $contrastNotCovered++
            continue
        }

        $row = @($rows | Where-Object { $_.Id -eq $pairSampleId }) | Select-Object -First 1
        if ($null -eq $row -or $row.Status -eq 'not-covered') {
            Write-Host "NOT-COVERED contrast $pairSampleId（采样点未覆盖）"
            $contrastNotCovered++
            continue
        }

        $backgroundToken = [string]$pair.background
        $surface = $surfacesByToken[$backgroundToken]
        if ($null -eq $surface) {
            Write-Host "NOT-COVERED contrast $pairSampleId（背景 token $backgroundToken 不在 surfaces）"
            $contrastNotCovered++
            continue
        }

        $kind = [string]$pair.kind
        $min = if ($kind -eq 'large') { $largeMin } else { $bodyMin }
        $ratios = [System.Collections.Generic.List[string]]::new()
        $pairFailed = $false
        $pairMissing = $false

        foreach ($appearance in $appearances) {
            $appearanceKey = ([string]$appearance).ToLowerInvariant()
            $foregroundHex = [string]$sample.expected.$appearanceKey
            $backgroundHex = [string]$surface.expected.$appearanceKey
            $foreground = Convert-HexToRgb $foregroundHex
            $background = Convert-HexToRgb $backgroundHex
            if ($null -eq $foreground -or $null -eq $background) {
                $pairMissing = $true
                $ratios.Add(('{0}=missing' -f $appearanceKey))
                continue
            }

            $ratio = Get-ContrastRatio -Foreground $foreground -Background $background
            $ratios.Add(('{0}={1:F2}:1' -f $appearanceKey, $ratio))
            if ($ratio -lt $min) {
                $pairFailed = $true
            }
        }

        if ($pairMissing) {
            Write-Host "NOT-COVERED contrast $pairSampleId background=$backgroundToken $($ratios -join ' ')"
            $contrastNotCovered++
        }
        elseif ($pairFailed) {
            Write-Host "FAIL contrast $pairSampleId kind=$kind min=${min}:1 $($ratios -join ' ')"
            $contrastFail++
        }
        else {
            Write-Host "PASS contrast $pairSampleId kind=$kind min=${min}:1 $($ratios -join ' ')"
            $contrastPass++
        }
    }

    Write-Host ('汇总：PASS {0}，FAIL {1}，NOT-COVERED {2}（共 {3} 点）' -f
        $passCount, $failCount, $notCoveredCount, $rows.Count)
    Write-Host ('对比度：PASS {0}，FAIL {1}，NOT-COVERED {2}' -f
        $contrastPass, $contrastFail, $contrastNotCovered)

    if ($failCount -gt 0 -or $contrastFail -gt 0) {
        $exitCode = 1
        Write-Host '结果：FAIL。'
    }
    else {
        $exitCode = 0
        Write-Host '结果：PASS（无失败；not-covered 点不伪装通过）。'
    }
}
catch {
    Write-Host "ERROR 主题视觉检查失败：$($_.Exception.Message)"
    $exitCode = 2
}
finally {
    foreach ($bitmap in $frameCache.Values) {
        $bitmap.Dispose()
    }
}

exit $exitCode
