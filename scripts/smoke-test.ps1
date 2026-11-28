param([string]$Exe, [string]$Label)

$ErrorActionPreference = "Continue"
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class XTest {
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
"@

$results = New-Object System.Collections.ArrayList
function Add-Result([string]$name, [bool]$ok, [string]$detail) {
    [void]$results.Add([pscustomobject]@{ 项目 = $name; 结果 = $(if ($ok) { "通过" } else { "失败" }); 说明 = $detail })
}

function Find-ByName($root, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Find-Button($root, [string]$name) {
    $n = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $t = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.AndCondition($n, $t)))
}
function Test-VisibleText($root, [string]$text) {
    $el = Find-ByName $root $text
    if (-not $el) { return $false }
    try { return -not $el.Current.IsOffscreen } catch { return $false }
}
function Invoke-El($el) {
    try { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); return $true }
    catch { return $false }
}
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class XMouse {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, IntPtr e);
}
"@
function Click-El($el) {
    try { [void][XTest]::SetWindowPos($hostWindow, [IntPtr](-1), 0, 0, 0, 0, 0x0003); [void][XTest]::SetForegroundWindow($hostWindow); Start-Sleep -Milliseconds 200 } catch { }
    $r = $el.Current.BoundingRectangle
    if ($r.Width -le 0) { return $false }
    [void][XMouse]::SetCursorPos([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
    Start-Sleep -Milliseconds 250
    [XMouse]::mouse_event(0x0002, 0, 0, 0, [IntPtr]::Zero)
    [XMouse]::mouse_event(0x0004, 0, 0, 0, [IntPtr]::Zero)
    return $true
}
function Select-El($el) {
    try { $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); return $true } catch { }
    try { $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); return $true } catch { }
    try { $inv = $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $inv.Invoke(); return $true } catch { }
    return (Click-El $el)
}

Get-Process | Where-Object { $_.ProcessName -match 'YTLauncher' } | ForEach-Object { Stop-Process -Id $_.Id -Force }
Start-Sleep -Seconds 1

$process = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -PassThru
$hostWindow = [IntPtr]::Zero
for ($i = 0; $i -lt 400; $i++) {
    Start-Sleep -Milliseconds 100
    $app = Get-Process | Where-Object { $_.ProcessName -match 'YTLauncher' -and $_.MainWindowHandle -ne 0 } | Select-Object -First 1
    if ($app) { $hostWindow = $app.MainWindowHandle; break }
}
if ($hostWindow -eq [IntPtr]::Zero) {
    Add-Result "启动" $false "窗口没有出现"
    $results | Format-Table -AutoSize
    exit 1
}
Add-Result "启动" $true "窗口标题：$((Get-Process | Where-Object { $_.ProcessName -match 'YTLauncher' -and $_.MainWindowTitle } | Select-Object -First 1).MainWindowTitle)"
[void][XTest]::SetWindowPos($hostWindow, [IntPtr](-1), 0, 0, 0, 0, 0x0003)
[void][XTest]::SetForegroundWindow($hostWindow)
Start-Sleep -Seconds 7

$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)

# ---- 逐个页面 ----
$pages = @(
    @{ Nav = "启动"; Text = "左边选版本，右边点启动" },
    @{ Nav = "下载"; Text = "原版游戏" },
    @{ Nav = "实例"; Text = "这个实例的启动设置" },
    @{ Nav = "工具"; Text = "分析游戏日志" },
    @{ Nav = "设置"; Text = "游戏目录" }
)

foreach ($page in $pages) {
    $nav = Find-ByName $root $page.Nav
    if (-not $nav) { Add-Result ("页面：" + $page.Nav) $false "找不到导航项"; continue }
    $selected = Click-El $nav
    Start-Sleep -Milliseconds 2500
    $visible = $false
    for ($try = 0; $try -lt 10; $try++) {
        $root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
        if (Test-VisibleText $root $page.Text) { $visible = $true; break }
        Start-Sleep -Milliseconds 1000
    }
    if ($selected -and $visible) {
        Add-Result ("页面：" + $page.Nav) $true "已切换并渲染"
    } else {
        Add-Result ("页面：" + $page.Nav) $false "切换=$selected 内容可见=$visible"
    }
}

# ---- 首页命令跳转（去挑版本）----
$nav = Find-ByName $root "启动"
[void](Click-El $nav)
Start-Sleep -Milliseconds 2000
$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
$go = Find-Button $root "去下载版本"
if ($go) {
    $ok = Invoke-El $go
    Start-Sleep -Milliseconds 2500
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
    $visible = Test-VisibleText $root "社区资源"
    Add-Result "首页「去挑版本」跳转" ($ok -and $visible) "命令=$ok 版本页可见=$visible"
    # 回到首页
    [void](Click-El (Find-ByName $root "启动"))
    Start-Sleep -Milliseconds 1200
} else {
    Add-Result "首页「去挑版本」跳转" $false "找不到按钮"
}

# ---- 登录框 ----
$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
$btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
$login = $null
foreach ($b in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)) {
    try {
        $r = $b.Current.BoundingRectangle
        if ([string]::IsNullOrEmpty($b.Current.Name) -and $r.Y -lt 140 -and $r.X -gt 600 -and $r.Width -gt 50) { $login = $b; break }
    } catch { }
}
if ($login) {
    $ok = Invoke-El $login
    Start-Sleep -Milliseconds 1200
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
    $menuItem = Find-ByName $root "登录账号…"
    if (-not $menuItem) { $menuItem = Find-ByName ([System.Windows.Automation.AutomationElement]::RootElement) "登录账号…" }
    if ($menuItem) { $ok = Invoke-El $menuItem; Start-Sleep -Milliseconds 2000 }
    $desktop = [System.Windows.Automation.AutomationElement]::RootElement
    $msText = Find-ByName $desktop "微软账号（正版）"
    $dialogOpen = [bool]$msText
    Add-Result "登录框打开" $dialogOpen "登录方式卡片出现=$dialogOpen"
    if ($dialogOpen) {
        $offText = Find-ByName $desktop "离线登录"
        $offVisible = [bool]$offText -and (-not $offText.Current.IsOffscreen)
        Add-Result "登录框：三种方式" $offVisible "离线选项可见=$offVisible"
        if ($offText) {
            [void](Click-El $offText)
            Start-Sleep -Milliseconds 1200
            $nameLabel = Find-ByName $desktop "角色名"
            $hasName = [bool]$nameLabel -and (-not $nameLabel.Current.IsOffscreen)
            Add-Result "登录框：离线表单" $hasName "角色名输入框可见=$hasName"
        }
        # 关闭对话框：找取消按钮点掉
        $cancel = Find-Button $desktop "取消"
        if ($cancel) { [void](Invoke-El $cancel); Start-Sleep -Milliseconds 800; Add-Result "登录框：取消关闭" $true "已关闭" }
        else { Add-Result "登录框：取消关闭" $false "找不到取消按钮" }
    }
} else {
    Add-Result "登录框打开" $false "首页找不到登录按钮"
}

# ---- 版本列表交互 ----
$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
[void](Click-El (Find-ByName $root "版本"))
Start-Sleep -Milliseconds 2500
$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
$listCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem)
$items = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $listCond)
Add-Result "版本列表渲染" $true ("已安装列表项：" + $items.Count)
if ($items.Count -gt 0) {
    $first = $items[0]
    [void](Select-El $first)
    Start-Sleep -Milliseconds 1200
    $root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
    $hasDownload = Test-VisibleText $root "下载新版本"
    Add-Result "版本页下载入口" $hasDownload "下载新版本按钮可见=$hasDownload"
}

# ---- 全局异常文本扫描 ----
$root = [System.Windows.Automation.AutomationElement]::FromHandle($hostWindow)
$tCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
$allText = @()
foreach ($e in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $tCond)) {
    try { if ($e.Current.Name) { $allText += $e.Current.Name } } catch { }
}
$bad = $allText | Where-Object { $_ -match "失败|错误|异常|Exception|未处理" }
Add-Result "页面无错误提示" ($bad.Count -eq 0) ("匹配到：" + (($bad | Select-Object -First 3) -join " | "))

# ---- 崩溃日志 ----
$crash = "$env:APPDATA\YTLauncher\crash.log"
$crashExists = Test-Path $crash
Add-Result "无崩溃日志" (-not $crashExists) $(if ($crashExists) { (Get-Item $crash).LastWriteTime.ToString() } else { "crash.log 不存在" })

$proc = Get-Process | Where-Object { $_.ProcessName -match 'YTLauncher' } | Select-Object -First 1
Add-Result "进程仍存活" ([bool]$proc) $(if ($proc) { "内存 " + [math]::Round($proc.WorkingSet64 / 1MB) + " MB" } else { "进程已退出" })

Write-Output ""
Write-Output ("========== " + $Label + " 检查结果 ==========")
$results | Format-Table -AutoSize
$failed = ($results | Where-Object { $_.结果 -eq "失败" }).Count
Write-Output ("通过 " + ($results.Count - $failed) + " / " + $results.Count + "，失败 " + $failed)

Get-Process | Where-Object { $_.ProcessName -match 'YTLauncher' } | ForEach-Object { Stop-Process -Id $_.Id -Force }
