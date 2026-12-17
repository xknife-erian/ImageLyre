<#
.SYNOPSIS
    截取 Lyre Lab 主窗体或「视图」菜单弹出层，供 theme-visual.ps1 采样。

.DESCRIPTION
    在临时目录准备 preferences.toml，必要时暂存到当前用户的 %APPDATA%/ImageLyre，
    以指定 Light/Dark/System 启动 ImageLyre.App --dev；-Surface Main 等主窗体后用
    PrintWindow(PW_RENDERFULLCONTENT) 截整窗裁客户区，-Surface Menu 用 UIA 展开「视图」
    菜单，-Surface About 打开「帮助 → 关于」截关于窗口，-Surface Tooltip 悬停工具条「关于」按钮
    截 ToolTip + 外沿 8px。分别保存 main-/menu-/dialog-/tooltip-<appearance>.png。
    只截一张终态；首帧捕获不可靠，输出明确写 first-frame=unavailable。

.NOTES
    运行：pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t07 -Appearance Dark
          pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t06 -Appearance Light -Surface Menu
          pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t06 -Appearance Light -Surface About
          pwsh scripts/qa/theme-capture.ps1 -OutDir artifacts/theme-t06 -Appearance Light -Surface Tooltip
    退出码：0 成功；3 非 Windows/找不到主窗体/菜单或关于 UIA 失败/ToolTip 未出现/截图失败，打印人工步骤；2 参数或前置错误；1 其它失败。
    P/Invoke 只在 Windows 使用；非 Windows 直接走人工退路，不伪造旧图。
    ponytail：主题存储 CreateDefault 不读环境变量，preferences.toml 先写临时目录再暂存到
    %APPDATA%/ImageLyre，退出时恢复；T08 若给存储加路径覆盖，删除这段暂存。
#>

#Requires -Version 7.0

param(
    [Parameter(Mandatory)][string]$OutDir,
    [ValidateSet('Light', 'Dark', 'System')][string]$Appearance = 'System',
    [ValidateSet('Main', 'Menu', 'About', 'Tooltip')][string]$Surface = 'Main',
    [ValidateRange(1, 300)][int]$TimeoutSeconds = 30
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$script:repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$script:appExe = Join-Path $script:repoRoot 'src\App\ImageLyre.App\bin\Debug\net10.0\ImageLyre.App.exe'
$outPath = [System.IO.Path]::GetFullPath($OutDir)
$appearanceKey = $Appearance.ToLowerInvariant()
$fileStem = switch ($Surface) {
    'Menu' { 'menu' }
    'About' { 'dialog' }
    'Tooltip' { 'tooltip' }
    default { 'main' }
}
$targetPath = Join-Path $outPath ("{0}-{1}.png" -f $fileStem, $appearanceKey)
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
    Write-Host '3. 等目标界面稳定后，只截菜单弹出层（含菜单背景）或主窗体客户区，保存为：'
    Write-Host "   $TargetPath"
    Write-Host '4. 恢复启动前的 preferences.toml；若原本不存在，删除本次写入的文件。'
    Write-Host '主题截图必须来自本次启动，不能用旧 PNG 冒充。'
}

function Get-MenuPopupBounds {
    param([Parameter(Mandatory)][IntPtr]$Handle)

    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes

    $root = [System.Windows.Automation.AutomationElement]::FromHandle($Handle)
    $nameCondition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, '视图')
    $view = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)
    if ($null -eq $view) {
        $desktop = [System.Windows.Automation.AutomationElement]::RootElement
        $view = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $nameCondition)
    }
    if ($null -eq $view) {
        return $null
    }

    try {
        $expand = $view.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        $expand.Expand()
    }
    catch {
        # 菜单可能已被指针/键盘展开；只查找子项，不重复 Expand，避免把已开菜单再关掉。
    }

    Start-Sleep -Milliseconds 800
    $names = @('浅色', '深色', '跟随系统')
    $rects = @()
    foreach ($name in $names) {
        $condition = [System.Windows.Automation.PropertyCondition]::new(
            [System.Windows.Automation.AutomationElement]::NameProperty, $name)
        $item = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -eq $item) {
            $desktop = [System.Windows.Automation.AutomationElement]::RootElement
            $item = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        }
        if ($null -ne $item) {
            $rects += $item.Current.BoundingRectangle
        }
    }

    if ($rects.Count -ne $names.Count) {
        return $null
    }

    $minX = ($rects | ForEach-Object { $_.X } | Measure-Object -Minimum).Minimum
    $minY = ($rects | ForEach-Object { $_.Y } | Measure-Object -Minimum).Minimum
    $maxX = ($rects | ForEach-Object { $_.X + $_.Width } | Measure-Object -Maximum).Maximum
    $maxY = ($rects | ForEach-Object { $_.Y + $_.Height } | Measure-Object -Maximum).Maximum

    if (($maxX - $minX) -lt 20 -or ($maxY - $minY) -lt 20) {
        return $null
    }

    return [pscustomobject]@{
        X = [int][Math]::Round($minX)
        Y = [int][Math]::Round($minY)
        Width = [int][Math]::Round($maxX - $minX)
        Height = [int][Math]::Round($maxY - $minY)
        Items = $rects
    }
}

function Find-UiaByName {
    param(
        [Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Root,
        [Parameter(Mandatory)][string]$Name,
        [System.Windows.Automation.ControlType]$ControlType
    )

    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
    try {
        $matches = $Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    catch {
        $matches = @()
    }
    foreach ($element in $matches) {
        try {
            if ($null -eq $ControlType -or $element.Current.ControlType -eq $ControlType) {
                return $element
            }
        }
        catch { }
    }

    try {
        $desktop = [System.Windows.Automation.AutomationElement]::RootElement
        $matches = $desktop.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    catch {
        $matches = @()
    }
    foreach ($element in $matches) {
        try {
            if ($null -eq $ControlType -or $element.Current.ControlType -eq $ControlType) {
                return $element
            }
        }
        catch { }
    }
    return $null
}

function Find-UiaButtonByHelpText {
    param(
        [Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Root,
        [Parameter(Mandatory)][string]$HelpText
    )

    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    try {
        $buttons = $Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    catch {
        return $null
    }

    foreach ($button in $buttons) {
        try {
            if ($button.Current.HelpText -eq $HelpText) {
                return $button
            }
        }
        catch { }
    }
    return $null
}

function Open-AboutDialog {
    param(
        [Parameter(Mandatory)][IntPtr]$Handle,
        [Parameter(Mandatory)][uint32]$ProcessId,
        [Parameter(Mandatory)][int]$TimeoutSeconds
    )

    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($Handle)
    $help = Find-UiaByName -Root $root -Name '帮助' -ControlType ([System.Windows.Automation.ControlType]::MenuItem)
    if ($null -eq $help) {
        return [IntPtr]::Zero
    }

    try {
        $expand = $help.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
        $expand.Expand()
    }
    catch {
        # Help 可能已展开；继续找「关于」。
    }

    Start-Sleep -Milliseconds 500
    $about = Find-UiaByName -Root $root -Name '关于' -ControlType ([System.Windows.Automation.ControlType]::MenuItem)
    if ($null -eq $about) {
        # Help 菜单的 UIA 展开在部分会话不稳定；工具条「关于」按钮打开同一个 AboutWindow，作为同一入口的兜底。
        $about = Find-UiaByName -Root $root -Name '关于' -ControlType ([System.Windows.Automation.ControlType]::Button)
    }
    if ($null -eq $about) {
        $aboutButton = Find-UiaButtonByHelpText -Root $root -HelpText '关于'
        if ($null -ne $aboutButton) {
            $buttonRect = $aboutButton.Current.BoundingRectangle
            [void][LyreThemeCapture]::SetCursorPos(
                [int]($buttonRect.X + $buttonRect.Width / 2),
                [int]($buttonRect.Y + $buttonRect.Height / 2))
            [LyreThemeCapture]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
            [LyreThemeCapture]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 500
            $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
            while ([DateTime]::UtcNow -lt $deadline) {
                $dialog = [LyreThemeCapture]::FindWindow($ProcessId, '关于')
                if ($dialog -ne [IntPtr]::Zero) {
                    return $dialog
                }
                Start-Sleep -Milliseconds 100
            }
        }

        $aboutText = Find-UiaByName -Root $root -Name '关于' -ControlType ([System.Windows.Automation.ControlType]::Text)
        if ($null -ne $aboutText) {
            $rect = $aboutText.Current.BoundingRectangle
            [void][LyreThemeCapture]::SetCursorPos(
                [int]($rect.X + $rect.Width / 2), [int]($rect.Y + $rect.Height / 2))
            [LyreThemeCapture]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
            [LyreThemeCapture]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 500
            $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
            while ([DateTime]::UtcNow -lt $deadline) {
                $dialog = [LyreThemeCapture]::FindWindow($ProcessId, '关于')
                if ($dialog -ne [IntPtr]::Zero) {
                    return $dialog
                }
                Start-Sleep -Milliseconds 100
            }
        }
    }
    if ($null -eq $about) {
        return [IntPtr]::Zero
    }

    try {
        $invoke = $about.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $invoke.Invoke()
    }
    catch {
        return [IntPtr]::Zero
    }

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        $dialog = [LyreThemeCapture]::FindWindow($ProcessId, '关于')
        if ($dialog -eq [IntPtr]::Zero) {
            $dialog = [LyreThemeCapture]::FindWindow($ProcessId, 'About')
        }
        if ($dialog -ne [IntPtr]::Zero) {
            return $dialog
        }
        Start-Sleep -Milliseconds 100
    }

    return [IntPtr]::Zero
}

function Get-ToolbarButtonBounds {
    param(
        [Parameter(Mandatory)][System.Windows.Automation.AutomationElement]$Root,
        [Parameter(Mandatory)][int]$ClientX,
        [Parameter(Mandatory)][int]$ClientY
    )

    $condition = [System.Windows.Automation.PropertyCondition]::new(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Button)
    try {
        $buttons = $Root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    }
    catch {
        $buttons = @()
    }

    $candidates = @()
    foreach ($button in $buttons) {
        try {
            $rect = $button.Current.BoundingRectangle
            if ($rect.Width -ge 20 -and $rect.Height -ge 20 -and
                $rect.Y -ge ($ClientY + 55) -and $rect.Y -le ($ClientY + 170) -and
                $rect.X -ge $ClientX -and $rect.X -le ($ClientX + 300)) {
                $candidates += $rect
            }
        }
        catch { }
    }

    if ($candidates.Count -eq 0) {
        return [pscustomobject]@{
            X = $ClientX + 20
            Y = $ClientY + 104
            Width = 32
            Height = 28
        }
    }

    return @($candidates | Sort-Object X)[0]
}

function Test-ColorNear {
    param(
        [Parameter(Mandatory)][System.Drawing.Color]$Color,
        [Parameter(Mandatory)][string]$Hex,
        [int]$Tolerance = 6
    )

    $expected = Convert-HexToRgb $Hex
    if ($null -eq $expected) {
        return $false
    }

    return ([Math]::Abs([int]$Color.R - $expected[0]) -le $Tolerance) -and
        ([Math]::Abs([int]$Color.G - $expected[1]) -le $Tolerance) -and
        ([Math]::Abs([int]$Color.B - $expected[2]) -le $Tolerance)
}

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
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class LyreThemeCapture
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hWnd, StringBuilder text, int count);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int command);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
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

    public static bool ForceForeground(IntPtr hWnd)
    {
        IntPtr foreground = GetForegroundWindow();
        uint foregroundThread = GetWindowThreadProcessId(foreground, out _);
        uint currentThread = GetCurrentThreadId();
        bool attached = AttachThreadInput(currentThread, foregroundThread, true);
        try
        {
            return SetForegroundWindow(hWnd);
        }
        finally
        {
            if (attached) AttachThreadInput(currentThread, foregroundThread, false);
        }
    }

    public static IntPtr FindSmallPopupWindow(uint processId, IntPtr exclude)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
        {
            if (hWnd == exclude) return true;
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != processId || !IsWindowVisible(hWnd)) return true;
            if (!GetWindowRect(hWnd, out RECT rect)) return true;
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width >= 20 && width <= 700 && height >= 10 && height <= 400)
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static IntPtr FindToolTipWindow(uint processId, IntPtr exclude)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
        {
            if (hWnd == exclude) return true;
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != processId || !IsWindowVisible(hWnd)) return true;
            if (!GetWindowRect(hWnd, out RECT rect)) return true;
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            if (width < 20 || width > 700 || height < 10 || height > 400) return true;
            var title = new StringBuilder(512);
            var cls = new StringBuilder(256);
            GetWindowText(hWnd, title, title.Capacity);
            GetClassName(hWnd, cls, cls.Capacity);
            string className = cls.ToString();
            string titleText = title.ToString();
            if (className.IndexOf("ToolTip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                className.IndexOf("Tooltip", StringComparison.OrdinalIgnoreCase) >= 0 ||
                titleText.IndexOf("关于", StringComparison.Ordinal) >= 0 ||
                titleText.IndexOf("About", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static string[] ListTopLevelWindows(uint processId)
    {
        var list = new List<string>();
        EnumWindows(delegate (IntPtr hWnd, IntPtr lParam)
        {
            GetWindowThreadProcessId(hWnd, out uint pid);
            if (pid != processId) return true;
            if (!GetWindowRect(hWnd, out RECT rect)) return true;
            var title = new StringBuilder(512);
            var cls = new StringBuilder(256);
            GetWindowText(hWnd, title, title.Capacity);
            GetClassName(hWnd, cls, cls.Capacity);
            int width = rect.Right - rect.Left;
            int height = rect.Bottom - rect.Top;
            list.Add(string.Format("{0}|visible={1}|class={2}|title={3}|rect={4},{5},{6},{7}",
                hWnd, IsWindowVisible(hWnd), cls, title, rect.Left, rect.Top, width, height));
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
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
$logStem = switch ($Surface) {
    'Menu' { 'menu-' }
    'About' { 'dialog-' }
    'Tooltip' { 'tooltip-' }
    default { '' }
}
$stderrPath = Join-Path $outPath ("stderr-{0}{1}.log" -f $logStem, $appearanceKey)
$stdoutPath = Join-Path $outPath ("stdout-{0}{1}.log" -f $logStem, $appearanceKey)
$metaPath = Join-Path $outPath ("capture-{0}{1}.json" -f $logStem, $appearanceKey)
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
    [void][LyreThemeCapture]::SetForegroundWindow($handle)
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

    if ($Surface -eq 'Tooltip') {
        Add-Type -AssemblyName UIAutomationClient
        Add-Type -AssemblyName UIAutomationTypes
        # 外部桌面操作可能把主窗体最小化到 -32000；先恢复并置顶，再点空白客户区激活。
        [void][LyreThemeCapture]::ShowWindow($handle, 9)
        [LyreThemeCapture]::Raise($handle)
        Start-Sleep -Milliseconds 300
        [void][LyreThemeCapture]::SetCursorPos($clientOrigin.X + 500, $clientOrigin.Y + 400)
        [LyreThemeCapture]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
        [LyreThemeCapture]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 300
        [void][LyreThemeCapture]::ForceForeground($handle)
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($handle)
        $aboutButton = Find-UiaButtonByHelpText -Root $root -HelpText '关于'
        if ($null -eq $aboutButton) {
            $aboutButton = Find-UiaButtonByHelpText -Root $root -HelpText 'About'
        }
        if ($null -ne $aboutButton) {
            $buttonRect = $aboutButton.Current.BoundingRectangle
            $aboutBounds = [pscustomobject]@{
                X = [int]$buttonRect.X
                Y = [int]$buttonRect.Y
                Width = [int]$buttonRect.Width
                Height = [int]$buttonRect.Height
            }
        }
        else {
            $aboutBounds = Get-ToolbarButtonBounds -Root $root -ClientX $clientOrigin.X -ClientY $clientOrigin.Y
        }

        $targetX = [int]($aboutBounds.X + $aboutBounds.Width / 2)
        $targetY = [int]($aboutBounds.Y + $aboutBounds.Height / 2)
        [void][LyreThemeCapture]::ForceForeground($handle)
        for ($moveStep = 1; $moveStep -le 12; $moveStep++) {
            [void][LyreThemeCapture]::SetCursorPos(
                $targetX - 36 + ($moveStep * 3), $targetY)
            Start-Sleep -Milliseconds 25
        }
        [void][LyreThemeCapture]::SetCursorPos($targetX, $targetY)
        [LyreThemeCapture]::mouse_event(0x0001, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 1200
        $tooltipHandle = [IntPtr]::Zero
        for ($hoverAttempt = 0; $hoverAttempt -lt 20; $hoverAttempt++) {
            [void][LyreThemeCapture]::SetCursorPos($targetX, $targetY)
            [LyreThemeCapture]::mouse_event(0x0001, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 100
            $tooltipHandle = [LyreThemeCapture]::FindToolTipWindow([uint32]$process.Id, $handle)
            if ($tooltipHandle -eq [IntPtr]::Zero) {
                $tooltipHandle = [LyreThemeCapture]::FindSmallPopupWindow([uint32]$process.Id, $handle)
            }
            if ($tooltipHandle -ne [IntPtr]::Zero) {
                break
            }
        }
                Start-Sleep -Milliseconds 100

        $cursor = [LyreThemeCapture+POINT]::new()
        [void][LyreThemeCapture]::GetCursorPos([ref]$cursor)
        $helpText = if ($null -ne $aboutButton) { $aboutButton.Current.HelpText } else { '<UIA button unavailable>' }
        Write-Host "TOOLTIP DIAG button=($($aboutBounds.X),$($aboutBounds.Y),$($aboutBounds.Width)x$($aboutBounds.Height)) help=[$helpText] cursor=($($cursor.X),$($cursor.Y)) foreground=$([LyreThemeCapture]::GetForegroundWindow()) main=$handle"
        $topLevelWindows = [LyreThemeCapture]::ListTopLevelWindows([uint32]$process.Id)
        foreach ($windowInfo in $topLevelWindows) {
            Write-Host "TOOLTIP WINDOW $windowInfo"
        }

        $tooltipHandle = [LyreThemeCapture]::FindToolTipWindow([uint32]$process.Id, $handle)
        if ($tooltipHandle -eq [IntPtr]::Zero) {
            $tooltipHandle = [LyreThemeCapture]::FindSmallPopupWindow([uint32]$process.Id, $handle)
        }

        $tooltipRect = [LyreThemeCapture+RECT]::new()
        if ($tooltipHandle -ne [IntPtr]::Zero) {
            [void][LyreThemeCapture]::GetWindowRect($tooltipHandle, [ref]$tooltipRect)
        }
        else {
            $tipCondition = [System.Windows.Automation.PropertyCondition]::new(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::ToolTip)
            $tip = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $tipCondition)
            if ($null -eq $tip) {
                $desktop = [System.Windows.Automation.AutomationElement]::RootElement
                $tip = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $tipCondition)
            }
            if ($null -ne $tip) {
                $rect = $tip.Current.BoundingRectangle
                $tooltipRect.Left = [int]$rect.X
                $tooltipRect.Top = [int]$rect.Y
                $tooltipRect.Right = [int]($rect.X + $rect.Width)
                $tooltipRect.Bottom = [int]($rect.Y + $rect.Height)
            }
        }

        $tooltipWidth = $tooltipRect.Right - $tooltipRect.Left
        $tooltipHeight = $tooltipRect.Bottom - $tooltipRect.Top
        if ($tooltipWidth -lt 20 -or $tooltipHeight -lt 10) {
            Write-ManualSteps -Reason 'UIA 悬停工具条「关于」按钮后没有找到 ToolTip 窗口。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $ringPx = 8
        $captureX = [Math]::Max(0, $tooltipRect.Left - $ringPx)
        $captureY = [Math]::Max(0, $tooltipRect.Top - $ringPx)
        $captureWidth = $tooltipWidth + $ringPx * 2
        $captureHeight = $tooltipHeight + $ringPx * 2
        $tooltipBitmap = [System.Drawing.Bitmap]::new($captureWidth, $captureHeight)
        $tooltipGraphics = [System.Drawing.Graphics]::FromImage($tooltipBitmap)
        $tooltipGraphics.CopyFromScreen(
            $captureX, $captureY, 0, 0,
            [System.Drawing.Size]::new($captureWidth, $captureHeight),
            [System.Drawing.CopyPixelOperation]::SourceCopy)
        $tooltipGraphics.Dispose()
        $tooltipBitmap.Save($targetPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $tooltipBitmap.Dispose()
        [void][LyreThemeCapture]::SetCursorPos(
            [int]($clientOrigin.X + $clientWidth / 2),
            [int]($clientOrigin.Y + $clientHeight / 2))

        $metadata = [ordered]@{
            appearance = $appearanceKey
            surface = 'tooltip'
            file = [System.IO.Path]::GetFileName($targetPath)
            width = $captureWidth
            height = $captureHeight
            tooltipBounds = '{0},{1},{2},{3}' -f $tooltipRect.Left, $tooltipRect.Top, $tooltipWidth, $tooltipHeight
            ringPx = $ringPx
            capturedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffffffZ')
            method = '屏幕裁剪 ToolTip 顶层 + 外沿 8px'
            firstFrame = 'unavailable'
            note = '只截 ToolTip 与其外沿背景；首帧捕获不可靠，first-frame=unavailable。'
        }
        $metadata | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $metaPath
        Write-Host "CAPTURED $targetPath ($captureWidth x $captureHeight)"
        Write-Host 'first-frame=unavailable'
        exit 0
    }

    if ($Surface -eq 'About') {
        $dialogHandle = [IntPtr]::Zero
        try {
            $dialogHandle = Open-AboutDialog -Handle $handle -ProcessId ([uint32]$process.Id) -TimeoutSeconds $TimeoutSeconds
        }
        catch {
            $dialogHandle = [IntPtr]::Zero
        }
        if ($dialogHandle -eq [IntPtr]::Zero) {
            Write-ManualSteps -Reason 'UIA 无法打开「帮助 → 关于」或找不到关于窗口。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        [void][LyreThemeCapture]::SetForegroundWindow($dialogHandle)
        Start-Sleep -Milliseconds 500
        $dialogRect = [LyreThemeCapture+RECT]::new()
        if (-not [LyreThemeCapture]::GetWindowRect($dialogHandle, [ref]$dialogRect)) {
            Write-ManualSteps -Reason '读取关于窗口尺寸失败。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $dialogWidth = $dialogRect.Right - $dialogRect.Left
        $dialogHeight = $dialogRect.Bottom - $dialogRect.Top
        if ($dialogWidth -le 0 -or $dialogHeight -le 0) {
            Write-ManualSteps -Reason '关于窗口尺寸为空。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $dialogBitmap = [System.Drawing.Bitmap]::new($dialogWidth, $dialogHeight)
        $dialogGraphics = [System.Drawing.Graphics]::FromImage($dialogBitmap)
        $dialogHdc = $dialogGraphics.GetHdc()
        $dialogPrinted = [LyreThemeCapture]::PrintWindow($dialogHandle, $dialogHdc, 2)
        $dialogGraphics.ReleaseHdc($dialogHdc)
        $dialogGraphics.Dispose()
        if (-not $dialogPrinted) {
            $dialogBitmap.Dispose()
            Write-ManualSteps -Reason '关于窗口 PrintWindow 失败。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $dialogBitmap.Save($targetPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $dialogBitmap.Dispose()
        [void][LyreThemeCapture]::PostMessage($dialogHandle, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero)

        $metadata = [ordered]@{
            appearance = $appearanceKey
            surface = 'about'
            file = [System.IO.Path]::GetFileName($targetPath)
            width = $dialogWidth
            height = $dialogHeight
            capturedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffffffZ')
            method = 'PrintWindow 关于窗口（含标题栏）'
            firstFrame = 'unavailable'
            note = '只截关于对话框；首帧捕获不可靠，first-frame=unavailable。'
        }
        $metadata | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $metaPath
        Write-Host "CAPTURED $targetPath ($dialogWidth x $dialogHeight)"
        Write-Host 'first-frame=unavailable'
        exit 0
    }

    if ($Surface -eq 'Menu') {
        $menuBounds = $null
        try {
            $menuBounds = Get-MenuPopupBounds -Handle $handle
        }
        catch {
            $menuBounds = $null
        }

        if ($null -eq $menuBounds) {
            Write-ManualSteps -Reason 'UIA 无法展开「视图」菜单或找不到三项菜单项。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $panelHex = switch ($appearanceKey) {
            'light' { '#FFFFFF' }
            'dark' { '#1C1F23' }
            default { $null }
        }

        # UIA 外接矩形不含弹出层左侧内边距；向右让 8px，使 x=0.107 落在首项文字，
        # 同时把光标移到首项中心触发 ItemHoverBg（不点击、不关闭菜单）。
        if (@($menuBounds.Items).Count -gt 0) {
            $firstItem = @($menuBounds.Items)[0]
            [void][LyreThemeCapture]::SetCursorPos(
                [int]($firstItem.X + $firstItem.Width / 2),
                [int]($firstItem.Y + $firstItem.Height / 2))
            Start-Sleep -Milliseconds 300
        }

        $menuCaptureLeft = $menuBounds.X + 8
        $menuCaptureTop = $menuBounds.Y
        $menuCaptureWidth = $menuBounds.Width
        $menuCaptureHeight = $menuBounds.Height

        $menuBitmap = $null
        $captureMethod = ''
        try {
            $menuWindowBitmap = [System.Drawing.Bitmap]::new($windowWidth, $windowHeight)
            $menuGraphics = [System.Drawing.Graphics]::FromImage($menuWindowBitmap)
            $menuHdc = $menuGraphics.GetHdc()
            $menuPrinted = [LyreThemeCapture]::PrintWindow($handle, $menuHdc, 2)
            $menuGraphics.ReleaseHdc($menuHdc)
            $menuGraphics.Dispose()

            if ($menuPrinted) {
                $menuCropX = $menuCaptureLeft - $windowRect.Left
                $menuCropY = $menuCaptureTop - $windowRect.Top
                $menuCrop = [System.Drawing.Rectangle]::new(
                    $menuCropX, $menuCropY, $menuCaptureWidth, $menuCaptureHeight)
                if ($menuCropX -ge 0 -and $menuCropY -ge 0 -and
                    $menuCrop.Right -le $windowWidth -and $menuCrop.Bottom -le $windowHeight) {
                    $candidate = $menuWindowBitmap.Clone($menuCrop, $menuWindowBitmap.PixelFormat)
                    $panel = $candidate.GetPixel(
                        [int]($candidate.Width * 0.5), [int]($candidate.Height * 0.35))
                    if ($null -eq $panelHex -or (Test-ColorNear -Color $panel -Hex $panelHex)) {
                        $menuBitmap = $candidate
                        $captureMethod = 'PrintWindow 主窗口裁剪菜单区域'
                    }
                    else {
                        $candidate.Dispose()
                    }
                }
            }

            $menuWindowBitmap.Dispose()
        }
        catch {
            $menuBitmap = $null
        }

        if ($null -eq $menuBitmap) {
            try {
                $screenBitmap = [System.Drawing.Bitmap]::new($menuCaptureWidth, $menuCaptureHeight)
                $screenGraphics = [System.Drawing.Graphics]::FromImage($screenBitmap)
                $screenGraphics.CopyFromScreen(
                    $menuCaptureLeft, $menuCaptureTop, 0, 0,
                    [System.Drawing.Size]::new($menuCaptureWidth, $menuCaptureHeight),
                    [System.Drawing.CopyPixelOperation]::SourceCopy)
                $screenGraphics.Dispose()
                $panel = $screenBitmap.GetPixel(
                    [int]($screenBitmap.Width * 0.5), [int]($screenBitmap.Height * 0.35))
                if ($null -eq $panelHex -or (Test-ColorNear -Color $panel -Hex $panelHex)) {
                    $menuBitmap = $screenBitmap
                    $captureMethod = '屏幕裁剪菜单区域（PrintWindow 未包含弹出层）'
                }
                else {
                    $screenBitmap.Dispose()
                }
            }
            catch {
                $menuBitmap = $null
            }
        }

        if ($null -eq $menuBitmap) {
            Write-ManualSteps -Reason '无法截取菜单弹出层（PrintWindow 与屏幕裁剪均失败）。' -PreferenceToml $toml -TargetPath $targetPath -PreferencePath $appDataPref
            exit 3
        }

        $menuBitmap.Save($targetPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $menuBitmap.Dispose()
        [LyreThemeCapture]::Drop($handle)
        $handle = [IntPtr]::Zero

        $metadata = [ordered]@{
            appearance = $appearanceKey
            surface = 'menu'
            file = [System.IO.Path]::GetFileName($targetPath)
            width = $menuCaptureWidth
            height = $menuCaptureHeight
            menuBounds = '{0},{1},{2},{3}' -f $menuBounds.X, $menuBounds.Y, $menuBounds.Width, $menuBounds.Height
            capturedAt = [DateTimeOffset]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ss.fffffffZ')
            method = $captureMethod
            firstFrame = 'unavailable'
            note = '只截「视图」菜单弹出层及其背景；首帧捕获不可靠，first-frame=unavailable。'
        }
        $metadata | ConvertTo-Json -Depth 4 | Set-Content -Encoding utf8 $metaPath
        Write-Host "CAPTURED $targetPath ($menuCaptureWidth x $menuCaptureHeight)"
        Write-Host 'first-frame=unavailable'
        exit 0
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
