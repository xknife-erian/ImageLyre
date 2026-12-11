<#
.SYNOPSIS
    验证运行中的 ImageLyre 是否跟随 Windows 系统明暗变化。

.DESCRIPTION
    读取并记录 HKCU AppsUseLightTheme 原值，暂存 appearance=system 的 preferences.toml，
    启动 ImageLyre.App --dev，截主窗体 before；把注册表设为相反值并广播
    WM_SETTINGCHANGE/ImmersiveColorSet，等待后截 after；恢复原值并再次广播。
    通过主窗体表面/文字的像素差异与 theme.commit 数量判断是否运行时跟随。

.NOTES
    运行：pwsh scripts/qa/theme-follow.ps1 -OutDir artifacts/theme-t06
    退出码：0 跟随通过；1 应用未跟随/新增 theme.commit；2 启动前置失败；
              3 注册表不可读/不可写/恢复失败或广播失败。
    不改产品代码/主题 XML；只临时切换当前用户系统设置并在 finally 恢复。
#>

#Requires -Version 7.0

param(
    [Parameter(Mandatory)][string]$OutDir,
    [ValidateRange(1, 10)][int]$WaitSeconds = 3
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$script:appExe = Join-Path $script:repoRoot 'src\App\ImageLyre.App\bin\Debug\net10.0\ImageLyre.App.exe'
$registryPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$registryName = 'AppsUseLightTheme'

Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class LyreFollowNative
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint message, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    public static void MakeDpiAware() { }

    public static IntPtr FindWindow(uint processId, string titlePart)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != processId || !IsWindowVisible(hWnd)) return true;
            var builder = new StringBuilder(512);
            GetWindowText(hWnd, builder, builder.Capacity);
            if (builder.ToString().IndexOf(titlePart, StringComparison.OrdinalIgnoreCase) >= 0) { found = hWnd; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static void Raise(IntPtr hWnd) { SetWindowPos(hWnd, new IntPtr(-1), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0040); }
    public static void Drop(IntPtr hWnd) { SetWindowPos(hWnd, new IntPtr(-2), 0, 0, 0, 0, 0x0002 | 0x0001 | 0x0040); }
}
'@

function Get-ThemeRegistryValue {
    $item = Get-ItemProperty -Path $registryPath -Name $registryName -ErrorAction Stop
    $value = $item.$registryName
    if ($value -isnot [int] -or ($value -ne 0 -and $value -ne 1)) {
        throw "AppsUseLightTheme 不是 0/1：$value"
    }
    return [int]$value
}

function Set-ThemeRegistryValue {
    param([Parameter(Mandatory)][int]$Value)
    Set-ItemProperty -Path $registryPath -Name $registryName -Value $Value -Type DWord -ErrorAction Stop
}

function Send-ThemeChange {
    $result = [UIntPtr]::Zero
    $ok = [LyreFollowNative]::SendMessageTimeout(
        [IntPtr]0xffff, 0x001A, [UIntPtr]::Zero, 'ImmersiveColorSet', 0x0002, 5000, [ref]$result)
    if ($ok -eq [IntPtr]::Zero) {
        throw 'SendMessageTimeout(WM_SETTINGCHANGE, ImmersiveColorSet) 失败。'
    }
}

function Capture-Client {
    param(
        [Parameter(Mandatory)][IntPtr]$Handle,
        [Parameter(Mandatory)][string]$Path
    )

    $windowRect = [LyreFollowNative+RECT]::new()
    $clientRect = [LyreFollowNative+RECT]::new()
    $clientOrigin = [LyreFollowNative+POINT]::new()
    if (-not [LyreFollowNative]::GetWindowRect($Handle, [ref]$windowRect) -or
        -not [LyreFollowNative]::GetClientRect($Handle, [ref]$clientRect) -or
        -not [LyreFollowNative]::ClientToScreen($Handle, [ref]$clientOrigin)) {
        throw '读取窗口/客户区尺寸失败。'
    }

    $windowWidth = $windowRect.Right - $windowRect.Left
    $windowHeight = $windowRect.Bottom - $windowRect.Top
    $clientWidth = $clientRect.Right - $clientRect.Left
    $clientHeight = $clientRect.Bottom - $clientRect.Top
    if ($windowWidth -le 0 -or $windowHeight -le 0 -or $clientWidth -le 0 -or $clientHeight -le 0) {
        throw '窗口或客户区尺寸为空。'
    }

    $full = [System.Drawing.Bitmap]::new($windowWidth, $windowHeight)
    $graphics = [System.Drawing.Graphics]::FromImage($full)
    $hdc = $graphics.GetHdc()
    $printed = [LyreFollowNative]::PrintWindow($Handle, $hdc, 2)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()
    if (-not $printed) {
        $full.Dispose()
        throw 'PrintWindow 失败。'
    }

    $cropX = $clientOrigin.X - $windowRect.Left
    $cropY = $clientOrigin.Y - $windowRect.Top
    $crop = [System.Drawing.Rectangle]::new($cropX, $cropY, $clientWidth, $clientHeight)
    if ($cropX -lt 0 -or $cropY -lt 0 -or $crop.Right -gt $windowWidth -or $crop.Bottom -gt $windowHeight) {
        $full.Dispose()
        throw '客户区不在窗口位图范围内。'
    }

    $client = $full.Clone($crop, $full.PixelFormat)
    $full.Dispose()
    $client.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $client.Dispose()

    return [pscustomobject]@{
        Width = $clientWidth
        Height = $clientHeight
    }
}

function Get-ImageDiff {
    param(
        [Parameter(Mandatory)][string]$BeforePath,
        [Parameter(Mandatory)][string]$AfterPath
    )

    $before = [System.Drawing.Bitmap]::new($BeforePath)
    $after = [System.Drawing.Bitmap]::new($AfterPath)
    try {
        if ($before.Width -ne $after.Width -or $before.Height -ne $after.Height) {
            return [pscustomobject]@{
                Changed = $true
                MeanDiff = 255.0
                ChangedSamples = 1
                TotalSamples = 1
                BeforeColors = @()
                AfterColors = @()
            }
        }

        $samples = @(
            @(0.5, 0.03),
            @(0.5, 0.08),
            @(0.45, 0.5),
            @(0.85, 0.5),
            @(0.5, 0.985)
        )
        $beforeColors = @()
        $afterColors = @()
        $changedSamples = 0
        foreach ($sample in $samples) {
            $x = [int]($before.Width * $sample[0])
            $y = [int]($before.Height * $sample[1])
            $b = $before.GetPixel($x, $y)
            $a = $after.GetPixel($x, $y)
            $beforeColors += ('#{0:X2}{1:X2}{2:X2}' -f $b.R, $b.G, $b.B)
            $afterColors += ('#{0:X2}{1:X2}{2:X2}' -f $a.R, $a.G, $a.B)
            $diff = [Math]::Max(
                [Math]::Abs([int]$a.R - $b.R),
                [Math]::Max([Math]::Abs([int]$a.G - $b.G), [Math]::Abs([int]$a.B - $b.B)))
            if ($diff -gt 10) {
                $changedSamples++
            }
        }

        $total = 0
        $sum = 0.0
        for ($y = 0; $y -lt $before.Height; $y += 8) {
            for ($x = 0; $x -lt $before.Width; $x += 8) {
                $b = $before.GetPixel($x, $y)
                $a = $after.GetPixel($x, $y)
                $sum += [Math]::Abs([int]$a.R - $b.R)
                $sum += [Math]::Abs([int]$a.G - $b.G)
                $sum += [Math]::Abs([int]$a.B - $b.B)
                $total += 3
            }
        }

        return [pscustomobject]@{
            Changed = ($changedSamples -ge 2 -or ($sum / [Math]::Max(1, $total)) -ge 3)
            MeanDiff = $sum / [Math]::Max(1, $total)
            ChangedSamples = $changedSamples
            TotalSamples = $samples.Count
            BeforeColors = $beforeColors
            AfterColors = $afterColors
        }
    }
    finally {
        $before.Dispose()
        $after.Dispose()
    }
}

function Write-ManualFollowSteps {
    param([Parameter(Mandatory)][string]$Reason, [Parameter(Mandatory)][int]$Original)

    Write-Host "MANUAL FOLLOW CHECK REQUIRED：$Reason"
    Write-Host "1. 当前 AppsUseLightTheme 原值：$Original（0=Dark, 1=Light）。"
    Write-Host '2. 手工把 HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme 设为相反值。'
    Write-Host '3. 广播 WM_SETTINGCHANGE / ImmersiveColorSet，或打开“设置 → 个性化 → 颜色”切换“默认应用模式”。'
    Write-Host '4. 启动 ImageLyre.App --dev，截图 before/after，最后恢复原值并再次广播。'
}

if (-not $IsWindows) {
    Write-Host 'MANUAL FOLLOW CHECK REQUIRED：当前不是 Windows，AppsUseLightTheme 不适用。'
    exit 3
}

if (-not (Test-Path -LiteralPath $script:appExe -PathType Leaf)) {
    Write-Host "ERROR 找不到主程序：$script:appExe；先运行 dotnet build src/ImageLyre.slnx。"
    exit 2
}

$outPath = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $outPath -Force | Out-Null
$beforePath = Join-Path $outPath 'follow-before.png'
$afterPath = Join-Path $outPath 'follow-after.png'
$stderrPath = Join-Path $outPath 'stderr-follow.log'
$metaPath = Join-Path $outPath 'follow.json'

try {
    $originalValue = Get-ThemeRegistryValue
}
catch {
    Write-Host "EXIT 3：无法读取 AppsUseLightTheme：$($_.Exception.Message)"
    Write-Host "注册表路径：$registryPath\$registryName"
    exit 3
}

try {
    # 用写回原值验证可写性，不改变系统状态。
    Set-ThemeRegistryValue -Value $originalValue
}
catch {
    Write-Host "EXIT 3：AppsUseLightTheme 不可写：$($_.Exception.Message)"
    Write-Host "原值=$originalValue；路径=$registryPath\$registryName"
    Write-ManualFollowSteps -Reason '注册表写入被拒。' -Original $originalValue
    exit 3
}

$oppositeValue = 1 - $originalValue
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('ImageLyre.ThemeFollow.' + [guid]::NewGuid().ToString('N'))
$tempPref = Join-Path $tempRoot 'preferences.toml'
$tempUserData = Join-Path $tempRoot 'plugin-user-data'
$tempLogs = Join-Path $tempRoot 'logs'
$appDataRoot = Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)) 'ImageLyre'
$appDataPref = Join-Path $appDataRoot 'preferences.toml'
$prefBackup = Join-Path $tempRoot 'preferences.previous.toml'
$hadPreference = $false
$process = $null
$stderrTask = $null
$stdoutTask = $null
$restoreFailed = $false
$environmentFailure = $false
$captureError = $null
$diff = $null
$commitCount = 0
$timedOut = $false

try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $tempUserData -Force | Out-Null
    New-Item -ItemType Directory -Path $tempLogs -Force | Out-Null
    $toml = "version = 1`n`n[theme]`nid = `"LyreLab`"`nappearance = `"system`"`n"
    [System.IO.File]::WriteAllText($tempPref, $toml, [System.Text.UTF8Encoding]::new($false))

    New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null
    if (Test-Path -LiteralPath $appDataPref -PathType Leaf) {
        Copy-Item -LiteralPath $appDataPref -Destination $prefBackup -Force
        $hadPreference = $true
    }
    Copy-Item -LiteralPath $tempPref -Destination $appDataPref -Force

    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $script:appExe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = [System.Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [System.Text.Encoding]::UTF8
    $psi.ArgumentList.Add('--dev')
    $psi.Environment['LYRE_PLUGIN_USER_DATA'] = $tempUserData
    $psi.Environment['LYRE_LOG_DIR'] = $tempLogs
    foreach ($variable in @('LYRE_SMOKE_CLOSE_MS', 'LYRE_THEME_APPEARANCE')) {
        if ($psi.Environment.ContainsKey($variable)) {
            $psi.Environment.Remove($variable)
        }
    }

    $process = [System.Diagnostics.Process]::Start($psi)
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()

    $deadline = [DateTime]::UtcNow.AddSeconds(30)
    $handle = [IntPtr]::Zero
    while ([DateTime]::UtcNow -lt $deadline) {
        $handle = [LyreFollowNative]::FindWindow([uint32]$process.Id, '工作台')
        if ($handle -ne [IntPtr]::Zero) {
            break
        }
        Start-Sleep -Milliseconds 50
    }
    if ($handle -eq [IntPtr]::Zero) {
        throw '30 秒内没有找到主窗体。'
    }

    [void][LyreFollowNative]::ShowWindow($handle, 9)
    [LyreFollowNative]::Raise($handle)
    Start-Sleep -Milliseconds 1500
    $beforeMeta = Capture-Client -Handle $handle -Path $beforePath
    Write-Host "FOLLOW before captured ($($beforeMeta.Width)x$($beforeMeta.Height)), registry=$originalValue"

    try {
        Set-ThemeRegistryValue -Value $oppositeValue
        Send-ThemeChange
    }
    catch {
        $environmentFailure = $true
        throw
    }
    Start-Sleep -Seconds $WaitSeconds
    [void][LyreFollowNative]::ShowWindow($handle, 9)
    [LyreFollowNative]::Raise($handle)
    Start-Sleep -Milliseconds 300
    $afterMeta = Capture-Client -Handle $handle -Path $afterPath
    Write-Host "FOLLOW after captured ($($afterMeta.Width)x$($afterMeta.Height)), registry=$oppositeValue"

    $diff = Get-ImageDiff -BeforePath $beforePath -AfterPath $afterPath
    Write-Host ("FOLLOW diff mean={0:F2} changedSamples={1}/{2}" -f
        $diff.MeanDiff, $diff.ChangedSamples, $diff.TotalSamples)
    Write-Host "FOLLOW beforeColors=$($diff.BeforeColors -join ',') afterColors=$($diff.AfterColors -join ',')"
}
catch {
    $captureError = $_.Exception.Message
    Write-Host "FOLLOW capture failed：$captureError"
}
finally {
    if ($null -ne $process -and -not $process.HasExited) {
        [void]$process.CloseMainWindow()
        if (-not $process.WaitForExit(5000)) {
            try { $process.Kill($true) } catch { }
        }
    }

    if ($null -ne $process) {
        try {
            $stderr = if ($null -ne $stderrTask) { $stderrTask.GetAwaiter().GetResult() } else { '' }
            $stdout = if ($null -ne $stdoutTask) { $stdoutTask.GetAwaiter().GetResult() } else { '' }
            $stderr | Set-Content -Encoding utf8 $stderrPath
            $stdout | Set-Content -Encoding utf8 (Join-Path $outPath 'stdout-follow.log')
            $commitCount = @($stderr -split "`r?`n" | Where-Object { $_ -match '^theme\.commit=' }).Count
        }
        catch {
            $commitCount = 0
        }
        $process.Dispose()
    }

    try {
        Set-ThemeRegistryValue -Value $originalValue
        Send-ThemeChange
        $restoredValue = (Get-ItemProperty -Path $registryPath -Name $registryName -ErrorAction Stop).$registryName
        if ([int]$restoredValue -ne $originalValue) {
            $restoreFailed = $true
            Write-Host "FOLLOW restore verification failed：期望 $originalValue，实际 $restoredValue"
        }
    }
    catch {
        $restoreFailed = $true
        Write-Host "FOLLOW restore failed：$($_.Exception.Message)"
    }

    if (Test-Path -LiteralPath $appDataPref -PathType Leaf) {
        if ($hadPreference -and (Test-Path -LiteralPath $prefBackup -PathType Leaf)) {
            Copy-Item -LiteralPath $prefBackup -Destination $appDataPref -Force
        }
        else {
            Remove-Item -LiteralPath $appDataPref -Force -ErrorAction SilentlyContinue
        }
    }

    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$status = 'fail'
$exitCode = 1
if ($restoreFailed) {
    $status = 'restore-failed'
    $exitCode = 3
}
elseif ($environmentFailure) {
    $status = 'environment-error'
    $exitCode = 3
}
elseif ($null -ne $captureError) {
    $status = 'capture-error'
    $exitCode = 1
}
elseif ($null -ne $diff -and $diff.Changed -and $commitCount -eq 1) {
    $status = 'pass'
    $exitCode = 0
}

$restoredValue = $null
try {
    $restoredValue = (Get-ItemProperty -Path $registryPath -Name $registryName -ErrorAction Stop).$registryName
}
catch { }

$metadata = [ordered]@{
    status = $status
    original = $originalValue
    opposite = $oppositeValue
    before = if (Test-Path -LiteralPath $beforePath) { 'follow-before.png' } else { $null }
    after = if (Test-Path -LiteralPath $afterPath) { 'follow-after.png' } else { $null }
    beforeColors = if ($null -ne $diff) { $diff.BeforeColors } else { @() }
    afterColors = if ($null -ne $diff) { $diff.AfterColors } else { @() }
    meanDiff = if ($null -ne $diff) { [Math]::Round($diff.MeanDiff, 2) } else { $null }
    changedSamples = if ($null -ne $diff) { $diff.ChangedSamples } else { $null }
    themeCommitCount = $commitCount
    restoreFailed = $restoreFailed
    restored = $restoredValue
    error = $captureError
    capturedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffffffZ')
}
$metadata | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 $metaPath
Write-Host "FOLLOW status=$status theme.commit=$commitCount restoreFailed=$restoreFailed"
exit $exitCode
