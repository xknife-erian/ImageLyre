<#
.SYNOPSIS
    截取 Lyre Lab 主窗体终态截图，供 theme-visual.ps1 采样。

.DESCRIPTION
    在临时目录准备 preferences.toml，必要时暂存到当前用户的 %APPDATA%/ImageLyre，
    以指定 Light/Dark/System 启动 ImageLyre.App --dev；等待主窗体后用 PrintWindow
    (PW_RENDERFULLCONTENT) 截整窗，再裁到主窗体客户区，保存 main-<appearance>.png。
    只截一张终态；首帧捕获不可靠，输出明确写 first-frame=unavailable。

.NOTES
    运行：pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t07 -Appearance Dark
    退出码：0 成功；3 非 Windows/截图失败，打印人工步骤；2 参数或前置错误；1 其它失败。
    P/Invoke 只在 Windows 使用；非 Windows 直接走人工退路，不伪造旧图。
    ponytail：主题存储 CreateDefault 不读环境变量，preferences.toml 先写临时目录再暂存到
    %APPDATA%/ImageLyre，退出时恢复；T08 若给存储加路径覆盖，删除这段暂存。
#>

#Requires -Version 7.0

param(
    [Parameter(Mandatory)][string]$OutDir,
    [ValidateSet('Light', 'Dark', 'System')][string]$Appearance = 'System',
    [ValidateRange(1, 300)][int]$TimeoutSeconds = 30
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$script:appExe = Join-Path $script:repoRoot 'src\App\ImageLyre.App\bin\Debug\net10.0\ImageLyre.App.exe'
$outPath = [System.IO.Path]::GetFullPath($OutDir)
$appearanceKey = $Appearance.ToLowerInvariant()
$targetPath = Join-Path $outPath ("main-{0}.png" -f $appearanceKey)
if (Test-Path -LiteralPath $targetPath) {
    # 不把上一次的截图留在本次输出目录里，失败时也不能让旧图冒充新图。
    Remove-Item -LiteralPath $targetPath -Force
}

function Write-ManualSteps {
    param(
        [Parameter(Mandatory)][string]$Reason,
        [Parameter(Mandatory)][string]$PreferenceToml,
        [Parameter(Mandatory)][string]$TargetPath,
        [Parameter(Mandatory)][string]$PreferencePath
    )

    Write-Host "MANUAL CAPTURE REQUIRED：$Reason"
    Write-Host '1. 把下面的内容保存为当前用户的主题偏好文件：'
    Write-Host "   $PreferencePath"
    Write-Host '   ---8<--- preferences.toml ---8<---'
    Write-Host $PreferenceToml.TrimEnd()
    Write-Host '   ---8<-------------------------8<---'
    Write-Host '2. 启动主程序（当前仓库构建产物）：'
    Write-Host "   $script:appExe --dev"
    Write-Host '3. 等主窗体稳定后，只截主窗体客户区（不含边框），保存为：'
    Write-Host "   $TargetPath"
    Write-Host '4. 恢复启动前的 preferences.toml；若原本不存在，删除本次写入的文件。'
    Write-Host '主题截图必须来自本次启动，不能用旧 PNG 冒充。'
}

if (-not $IsWindows) {
    $toml = "version = 1`n`n[theme]`nid = `"LyreLab`"`nappearance = `"$appearanceKey`"`n"
    $prefPath = Join-Path (Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)) 'ImageLyre') 'preferences.toml'
    Write-ManualSteps -Reason '当前不是 Windows，PrintWindow 不可用。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $prefPath
    exit 3
}

if (-not (Test-Path -LiteralPath $script:appExe -PathType Leaf)) {
    Write-Host "ERROR 找不到主程序：$script:appExe；先运行 dotnet build src/ImageLyre.slnx。"
    exit 2
}

try {
    Add-Type -AssemblyName System.Drawing
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class LyreThemeCapture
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
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    public static void MakeDpiAware() { try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { } }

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
}
catch {
    Write-Host "ERROR 初始化 PrintWindow 失败：$($_.Exception.Message)"
    exit 2
}

[LyreThemeCapture]::MakeDpiAware()

$outPath = [System.IO.Path]::GetFullPath($OutDir)
New-Item -ItemType Directory -Path $outPath -Force | Out-Null
$stderrPath = Join-Path $outPath ("stderr-{0}.log" -f $appearanceKey)
$stdoutPath = Join-Path $outPath ("stdout-{0}.log" -f $appearanceKey)
$metaPath = Join-Path $outPath ("capture-{0}.json" -f $appearanceKey)
$toml = "version = 1`n`n[theme]`nid = `"LyreLab`"`nappearance = `"$appearanceKey`"`n"

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('ImageLyre.ThemeCapture.' + [guid]::NewGuid().ToString('N'))
$tempPref = Join-Path $tempRoot 'preferences.toml'
$tempUserData = Join-Path $tempRoot 'plugin-user-data'
$tempLogs = Join-Path $tempRoot 'logs'
$appDataRoot = Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)) 'ImageLyre'
$appDataPref = Join-Path $appDataRoot 'preferences.toml'
$preferenceBackup = Join-Path $tempRoot 'preferences.previous.toml'
$hadPreference = $false
$process = $null
$stderrTask = $null
$stdoutTask = $null
$handle = [IntPtr]::Zero

try {
    New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
    New-Item -ItemType Directory -Path $tempUserData -Force | Out-Null
    New-Item -ItemType Directory -Path $tempLogs -Force | Out-Null
    [System.IO.File]::WriteAllText($tempPref, $toml, [System.Text.UTF8Encoding]::new($false))

    # ponytail: 主题存储不读环境变量，先把临时偏好暂存到它实际读取的位置，再在 finally 恢复。
    New-Item -ItemType Directory -Path $appDataRoot -Force | Out-Null
    if (Test-Path -LiteralPath $appDataPref -PathType Leaf) {
        Copy-Item -LiteralPath $appDataPref -Destination $preferenceBackup -Force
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
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        $handle = [LyreThemeCapture]::FindWindow([uint32]$process.Id, '工作台')
        if ($handle -eq [IntPtr]::Zero) {
            $handle = [LyreThemeCapture]::FindWindow([uint32]$process.Id, 'ImageLyre')
        }
        if ($handle -ne [IntPtr]::Zero) {
            break
        }
        Start-Sleep -Milliseconds 50
    }

    if ($handle -eq [IntPtr]::Zero) {
        Write-ManualSteps -Reason "在 $TimeoutSeconds 秒内没有找到主窗体。" -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    [LyreThemeCapture]::Raise($handle)
    # 主窗体可见后等一次完整布局/渲染；只截终态，不逐帧轮询。
    Start-Sleep -Milliseconds 1500

    # 若刚才命中的是启动画面，1.5 秒后它可能已经关闭；刷新到仍然有效的主窗体。
    $refreshed = [LyreThemeCapture]::FindWindow([uint32]$process.Id, '工作台')
    if ($refreshed -ne [IntPtr]::Zero) {
        $handle = $refreshed
    }

    $windowRect = [LyreThemeCapture+RECT]::new()
    $clientRect = [LyreThemeCapture+RECT]::new()
    $clientOrigin = [LyreThemeCapture+POINT]::new()
    if (-not [LyreThemeCapture]::GetWindowRect($handle, [ref]$windowRect) -or
        -not [LyreThemeCapture]::GetClientRect($handle, [ref]$clientRect) -or
        -not [LyreThemeCapture]::ClientToScreen($handle, [ref]$clientOrigin)) {
        Write-ManualSteps -Reason '读取窗口/客户区尺寸失败。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    $windowWidth = $windowRect.Right - $windowRect.Left
    $windowHeight = $windowRect.Bottom - $windowRect.Top
    $clientWidth = $clientRect.Right - $clientRect.Left
    $clientHeight = $clientRect.Bottom - $clientRect.Top
    if ($windowWidth -le 0 -or $windowHeight -le 0 -or $clientWidth -le 0 -or $clientHeight -le 0) {
        Write-ManualSteps -Reason '窗口或客户区尺寸为空。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    $fullBitmap = [System.Drawing.Bitmap]::new($windowWidth, $windowHeight)
    $graphics = [System.Drawing.Graphics]::FromImage($fullBitmap)
    $hdc = $graphics.GetHdc()
    $printed = [LyreThemeCapture]::PrintWindow($handle, $hdc, 2)
    $graphics.ReleaseHdc($hdc)
    $graphics.Dispose()

    if (-not $printed) {
        $fullBitmap.Dispose()
        Write-ManualSteps -Reason 'PrintWindow(PW_RENDERFULLCONTENT) 返回失败。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    $cropX = $clientOrigin.X - $windowRect.Left
    $cropY = $clientOrigin.Y - $windowRect.Top
    $crop = [System.Drawing.Rectangle]::new($cropX, $cropY, $clientWidth, $clientHeight)
    if ($cropX -lt 0 -or $cropY -lt 0 -or $crop.Right -gt $windowWidth -or $crop.Bottom -gt $windowHeight) {
        $fullBitmap.Dispose()
        Write-ManualSteps -Reason '客户区不在 PrintWindow 位图范围内。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    $clientBitmap = $fullBitmap.Clone($crop, $fullBitmap.PixelFormat)
    $fullBitmap.Dispose()

    $mid = $clientBitmap.GetPixel([int]($clientWidth / 2), [int]($clientHeight / 2))
    $top = $clientBitmap.GetPixel([int]($clientWidth / 2), [int]($clientHeight * 0.25))
    if ($mid.R -eq 0 -and $mid.G -eq 0 -and $mid.B -eq 0 -and
        $top.R -eq 0 -and $top.G -eq 0 -and $top.B -eq 0) {
        $clientBitmap.Dispose()
        Write-ManualSteps -Reason 'PrintWindow 返回全黑位图，截图不可用。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
        exit 3
    }

    $clientBitmap.Save($targetPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $clientBitmap.Dispose()
    [LyreThemeCapture]::Drop($handle)
    $handle = [IntPtr]::Zero

    $metadata = [ordered]@{
        appearance = $appearanceKey
        file = [System.IO.Path]::GetFileName($targetPath)
        width = $clientWidth
        height = $clientHeight
        capturedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffffffZ')
        method = 'PrintWindow(PW_RENDERFULLCONTENT) 整窗后裁客户区'
        firstFrame = 'unavailable'
        note = '只截终态主窗体；首帧捕获不可靠，first-frame=unavailable。'
    }
    $metadata | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $metaPath
    Write-Host "CAPTURED $targetPath ($clientWidth x $clientHeight)"
    Write-Host 'first-frame=unavailable'
    exit 0
}
catch {
    Write-Host "ERROR 主题截图失败：$($_.Exception.Message)"
    exit 1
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
            $stdout | Set-Content -Encoding utf8 $stdoutPath
        }
        catch {
            # 日志失败不改变截图结果；stderr 文件可能为空。
        }
        $process.Dispose()
    }

    if (Test-Path -LiteralPath $appDataPref -PathType Leaf) {
        if ($hadPreference -and (Test-Path -LiteralPath $preferenceBackup -PathType Leaf)) {
            Copy-Item -LiteralPath $preferenceBackup -Destination $appDataPref -Force
        }
        else {
            Remove-Item -LiteralPath $appDataPref -Force -ErrorAction SilentlyContinue
        }
    }

    if (Test-Path -LiteralPath $tempRoot) {
        Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}