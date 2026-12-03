#Requires -Version 5.1
<#
.SYNOPSIS
    LegionAuto 性能模式历史记录器（由计划任务隐藏运行）。

.DESCRIPTION
    每 N 秒采样 root\WMI 的 LENOVO_GAMEZONE_DATA，仅在模式变化时向
    %LOCALAPPDATA%\LegionAuto\history\mode-YYYYMMDD.csv 追加一行，
    附带电源、电量、双风扇转速、前台进程/窗口标题，以及来源归因：
    若模式切换来自 LegionAuto 的规则/手动/命令行（last-switch.json 记录），
    会标记为「自动化「规则名」/ 手动 / 命令行」，否则记为外部/未知。

.PARAMETER DataDir
    LegionAuto 数据目录，默认 %LOCALAPPDATA%\LegionAuto。

.PARAMETER IntervalSeconds
    采样间隔，默认 2 秒。只在模式变化时写盘，平时的开销仅为两次 WMI 调用。

.PARAMETER Probe
    实时打印原始值（校准模式名称用），不写记录。

.PARAMETER SelfTest
    写入一条测试记录后退出，用于验证安装。
#>
param(
    [string]$DataDir = (Join-Path $env:LOCALAPPDATA 'LegionAuto'),
    [int]$IntervalSeconds = 2,
    [switch]$Probe,
    [switch]$SelfTest
)

$ErrorActionPreference = 'Stop'

$HistoryDir = Join-Path $DataDir 'history'
$LogDir = Join-Path $DataDir 'logs'
$LogFile = Join-Path $LogDir 'mode-sampler.log'
$ModeMapFile = Join-Path $DataDir 'mode-map.json'
$LastSwitchFile = Join-Path $DataDir 'last-switch.json'
$MutexName = 'Local\LegionAuto_ModeSampler'
$SettingsFile = Join-Path $DataDir 'settings.json'

$DefaultModeNames = @{ 1 = '安静模式'; 2 = '均衡模式'; 3 = '野兽模式'; 4 = '自定义/超能' }
$PowerRaw = @{ quiet = 1; balanced = 2; performance = 3; }
$CsvHeader = '"时间","事件","原模式","新模式","Thermal原始值","SmartFan原始值","电源","电量%","风扇1转速","风扇2转速","前台进程","窗口标题","来源"'

$script:GzInstance = $null
$script:FgReady = $false

function Write-Log {
    param([string]$Message)
    try {
        if (-not (Test-Path -LiteralPath $LogDir)) { New-Item -ItemType Directory -Path $LogDir -Force | Out-Null }
        if ((Test-Path -LiteralPath $LogFile) -and ((Get-Item -LiteralPath $LogFile).Length -gt 512KB)) {
            Remove-Item -LiteralPath ($LogFile + '.1') -Force -ErrorAction SilentlyContinue
            Move-Item -LiteralPath $LogFile -Destination ($LogFile + '.1') -Force
        }
        Add-Content -LiteralPath $LogFile -Value ((Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + ' ' + $Message) -Encoding UTF8
    }
    catch { }
}

# 按设置的保留天数清理旧 CSV；0 表示永久保留
function Get-RetentionDays {
    try {
        if (Test-Path -LiteralPath $SettingsFile) {
            $raw = Get-Content -LiteralPath $SettingsFile -Raw -Encoding UTF8
            if ($raw) {
                $cfg = $raw | ConvertFrom-Json
                return [int]$cfg.retentionDays
            }
        }
    }
    catch { }
    return 180
}

function Remove-OldHistory {
    $days = Get-RetentionDays
    if ($days -le 0) { return }
    try {
        if (-not (Test-Path -LiteralPath $HistoryDir)) { return }
        $cutoff = (Get-Date).Date.AddDays(-$days)
        $removed = 0
        Get-ChildItem -LiteralPath $HistoryDir -Filter 'mode-*.csv' -File | ForEach-Object {
            if ($_.LastWriteTime -lt $cutoff) {
                try { Remove-Item -LiteralPath $_.FullName -Force; $removed++ } catch { }
            }
        }
        if ($removed -gt 0) { Write-Log ('已清理 ' + $removed + ' 个超过 ' + $days + ' 天的历史文件') }
    }
    catch { }
}

# 缓存 CIM 实例；休眠唤醒后实例可能失效，丢弃重试一次
function Get-GzValue {
    param([string]$Method, [switch]$Retry)
    try {
        if ($null -eq $script:GzInstance) {
            $script:GzInstance = Get-CimInstance -Namespace 'root\WMI' -ClassName 'LENOVO_GAMEZONE_DATA' -ErrorAction Stop
        }
        $r = Invoke-CimMethod -InputObject $script:GzInstance -MethodName $Method -ErrorAction Stop
        if ($null -ne $r -and $null -ne $r.Data) { return [int]$r.Data }
        return $null
    }
    catch {
        $script:GzInstance = $null
        if ($Retry) { return $null }
        return (Get-GzValue -Method $Method -Retry)
    }
}

function Get-ModeNames {
    $names = @{}
    foreach ($k in $DefaultModeNames.Keys) { $names[$k] = $DefaultModeNames[$k] }
    try {
        if (Test-Path -LiteralPath $ModeMapFile) {
            $raw = Get-Content -LiteralPath $ModeMapFile -Raw -Encoding UTF8
            if ($raw) {
                $obj = $raw | ConvertFrom-Json
                foreach ($p in $obj.PSObject.Properties) {
                    $n = 0
                    if ([int]::TryParse([string]$p.Name, [ref]$n) -and -not [string]::IsNullOrWhiteSpace([string]$p.Value)) {
                        $names[$n] = [string]$p.Value
                    }
                }
            }
        }
    }
    catch { }
    return $names
}

function Get-ModeLabel {
    param($Thermal, $FanMode, $Names)
    $raw = $Thermal
    if ($null -eq $raw) { $raw = $FanMode }
    if ($null -eq $raw) { return '读取失败' }
    $k = [int]$raw
    if ($Names.ContainsKey($k)) { return $Names[$k] }
    return ('未知(' + $k + ')')
}

function Get-PowerInfo {
    $onAC = $null
    $pct = ''
    try {
        if (-not ('System.Windows.Forms.SystemInformation' -as [type])) {
            Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
        }
        $ps = [System.Windows.Forms.SystemInformation]::PowerStatus
        if ($ps.PowerLineStatus -eq [System.Windows.Forms.PowerLineStatus]::Online) { $onAC = $true }
        elseif ($ps.PowerLineStatus -eq [System.Windows.Forms.PowerLineStatus]::Offline) { $onAC = $false }
        $lp = [double]$ps.BatteryLifePercent
        if ($lp -ge 0 -and $lp -le 1) { $pct = [int][math]::Round($lp * 100) }
    }
    catch { }

    if ($null -eq $onAC -or $pct -eq '') {
        try {
            $b = Get-CimInstance -ClassName Win32_Battery -ErrorAction Stop | Select-Object -First 1
            if ($b) {
                if ($null -eq $onAC) { $onAC = ($b.BatteryStatus -eq 2) }
                if ($pct -eq '') { $pct = [int]$b.EstimatedChargeRemaining }
            }
        }
        catch { }
    }

    $src = '未知'
    if ($onAC -eq $true) { $src = '交流电' }
    elseif ($onAC -eq $false) { $src = '电池' }
    return [pscustomobject]@{ Source = $src; Percent = $pct }
}

function Initialize-ForegroundApi {
    if ($script:FgReady) { return $true }
    try {
        if (-not ('FgWin' -as [type])) {
            Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class FgWin {
    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
}
'@ -ErrorAction Stop
        }
        $script:FgReady = $true
        return $true
    }
    catch {
        $script:FgReady = $false
        return $false
    }
}

function Get-ForegroundInfo {
    if (-not (Initialize-ForegroundApi)) {
        return [pscustomobject]@{ Process = ''; Title = '' }
    }
    try {
        $h = [FgWin]::GetForegroundWindow()
        if ($h -eq [IntPtr]::Zero) { return [pscustomobject]@{ Process = ''; Title = '' } }
        $procId = [uint32]0
        [void][FgWin]::GetWindowThreadProcessId($h, [ref]$procId)
        $sb = New-Object System.Text.StringBuilder 512
        [void][FgWin]::GetWindowText($h, $sb, 512)
        $p = Get-Process -Id $procId -ErrorAction SilentlyContinue
        $name = ''
        if ($p) { $name = $p.ProcessName }
        return [pscustomobject]@{ Process = $name; Title = $sb.ToString() }
    }
    catch {
        return [pscustomobject]@{ Process = ''; Title = '' }
    }
}

# 归因：最近 20 秒内 LegionAuto 自身发起过同值切换，则标记来源
function Get-SourceLabel {
    param($Thermal, $FanMode)
    try {
        if (-not (Test-Path -LiteralPath $LastSwitchFile)) { return '外部/未知' }
        $raw = Get-Content -LiteralPath $LastSwitchFile -Raw -Encoding UTF8
        if (-not $raw) { return '外部/未知' }
        $j = $raw | ConvertFrom-Json
        $at = [datetime]::Parse([string]$j.at, [System.Globalization.CultureInfo]::InvariantCulture, [System.Globalization.DateTimeStyles]::RoundtripKind)
        $age = ((Get-Date).ToUniversalTime() - $at.ToUniversalTime()).TotalSeconds
        if ($age -lt 0 -or $age -gt 20) { return '外部/未知' }

        $modeKey = [string]$j.mode
        $expected = $PowerRaw[$modeKey]
        if ($null -ne $expected) {
            $values = @()
            if ($null -ne $Thermal) { $values += [int]$Thermal }
            if ($null -ne $FanMode) { $values += [int]$FanMode }
            if ($values -notcontains [int]$expected) { return '外部/未知' }
        }

        if ([string]$j.source -eq 'rule' -and $j.rule) { return ('自动化「' + [string]$j.rule + '」') }
        switch ([string]$j.source) {
            'manual' { return '手动' }
            'cli' { return '命令行' }
            default { return '自动化' }
        }
    }
    catch { }
    return '外部/未知'
}

function Write-ModeRecord {
    param($Rec)
    if (-not (Test-Path -LiteralPath $HistoryDir)) {
        New-Item -ItemType Directory -Path $HistoryDir -Force | Out-Null
    }
    $file = Join-Path $HistoryDir ('mode-' + $Rec.Time.ToString('yyyyMMdd') + '.csv')
    $enc = New-Object System.Text.UTF8Encoding($true)
    if (-not (Test-Path -LiteralPath $file)) {
        [System.IO.File]::WriteAllText($file, $CsvHeader + "`r`n", $enc)
    }
    $vals = @(
        $Rec.Time.ToString('yyyy-MM-dd HH:mm:ss'),
        $Rec.Event,
        $Rec.From,
        $Rec.To,
        $Rec.Thermal,
        $Rec.FanRaw,
        $Rec.Power,
        $Rec.Battery,
        $Rec.Fan1,
        $Rec.Fan2,
        $Rec.Process,
        $Rec.Title,
        $Rec.Source
    )
    $line = ($vals | ForEach-Object { '"' + ([string]$_).Replace('"', '""') + '"' }) -join ','
    [System.IO.File]::AppendAllText($file, $line + "`r`n", $enc)
}

function New-Record {
    param([string]$Event, [string]$From, [string]$To, $Thermal, $FanRaw, [string]$Source)
    $pw = Get-PowerInfo
    $fg = Get-ForegroundInfo
    return [pscustomobject]@{
        Time    = Get-Date
        Event   = $Event
        From    = $From
        To      = $To
        Thermal = $Thermal
        FanRaw  = $FanRaw
        Power   = $pw.Source
        Battery = $pw.Percent
        Fan1    = (Get-GzValue -Method 'GetFan1Speed')
        Fan2    = (Get-GzValue -Method 'GetFan2Speed')
        Process = $fg.Process
        Title   = $fg.Title
        Source  = $Source
    }
}

function Invoke-Probe {
    Write-Host ''
    Write-Host '  实时模式原始值：按 Fn+Q 切换各档位，记下数值后 Ctrl+C 退出' -ForegroundColor Cyan
    Write-Host ('  ' + ('-' * 56))
    while ($true) {
        $t = Get-GzValue -Method 'GetThermalMode'
        $f = Get-GzValue -Method 'GetSmartFanMode'
        $names = Get-ModeNames
        $label = Get-ModeLabel $t $f $names
        $ts = '-'
        $fs = '-'
        if ($null -ne $t) { $ts = [string]$t }
        if ($null -ne $f) { $fs = [string]$f }
        $line = '{0}  Thermal={1,-4} SmartFan={2,-4} -> {3}' -f (Get-Date).ToString('HH:mm:ss'), $ts, $fs, $label
        if ($null -eq $t -and $null -eq $f) {
            Write-Host ($line + '   [读不到，需要管理员权限或该机型不支持]') -ForegroundColor Red
        }
        else {
            Write-Host $line -ForegroundColor Green
        }
        Start-Sleep -Seconds 1
    }
}

function Invoke-SelfTest {
    $names = Get-ModeNames
    $to = '野兽模式'
    if ($names.ContainsKey(3)) { $to = $names[3] }
    $rec = [pscustomobject]@{
        Time    = Get-Date
        Event   = '启动'
        From    = ''
        To      = $to
        Thermal = 3
        FanRaw  = 3
        Power   = '交流电'
        Battery = 88
        Fan1    = 3200
        Fan2    = 3100
        Process = 'selftest'
        Title   = 'LegionAuto 采样器自检'
        Source  = '自检'
    }
    Write-ModeRecord -Rec $rec
    Write-Host ('已写入测试记录: ' + (Join-Path $HistoryDir ('mode-' + (Get-Date).ToString('yyyyMMdd') + '.csv')))
}

if ($IntervalSeconds -lt 1) { $IntervalSeconds = 1 }

if ($SelfTest) { Invoke-SelfTest; return }
if ($Probe) { Invoke-Probe; return }

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Log '非管理员权限启动，无法读取联想 WMI'
    Write-Host '需要管理员权限：请通过 LegionAuto 控制面板或计划任务启动记录器。' -ForegroundColor Red
    exit 2
}

$created = $false
$mutex = $null
try { $mutex = New-Object System.Threading.Mutex($true, $MutexName, [ref]$created) } catch { $mutex = $null }

if ($null -ne $mutex -and -not $created) {
    Write-Log '已有记录器实例在运行，忽略本次启动'
    exit 0
}

Write-Log ('记录器启动（间隔 ' + $IntervalSeconds + ' 秒，目录 ' + $HistoryDir + '）')
Remove-OldHistory

$prevKey = $null
$prevLabel = $null
$failCount = 0
$nextPrune = (Get-Date).AddHours(6)

try {
    while ($true) {
        $t = Get-GzValue -Method 'GetThermalMode'
        $f = Get-GzValue -Method 'GetSmartFanMode'

        if ($null -eq $t -and $null -eq $f) {
            $failCount++
            if ($failCount -eq 5) { Write-Log '连续读取失败（权限或机型不支持）' }
            if ($failCount -ge 15) { Write-Log '连续 15 次读取失败，记录器退出'; break }
        }
        else {
            if ($failCount -gt 0) { Write-Log '读取已恢复' }
            $failCount = 0

            $key = ([string]$t) + '|' + ([string]$f)
            if ($key -ne $prevKey) {
                $names = Get-ModeNames
                $label = Get-ModeLabel $t $f $names
                $source = Get-SourceLabel $t $f
                if ($null -eq $prevKey) {
                    $rec = New-Record -Event '启动' -From '' -To $label -Thermal $t -FanRaw $f -Source $source
                }
                else {
                    $rec = New-Record -Event '切换' -From $prevLabel -To $label -Thermal $t -FanRaw $f -Source $source
                }
                Write-ModeRecord -Rec $rec
                $prevKey = $key
                $prevLabel = $label
            }
        }

        if ((Get-Date) -ge $nextPrune) {
            Remove-OldHistory
            $nextPrune = (Get-Date).AddHours(6)
        }

        Start-Sleep -Seconds $IntervalSeconds
    }
}
catch {
    Write-Log ('采样循环异常: ' + $_.Exception.Message)
    exit 1
}
finally {
    try {
        if ($null -ne $prevKey) {
            $rec = New-Record -Event '停止' -From $prevLabel -To $prevLabel -Thermal $null -FanRaw $null -Source '记录器'
            Write-ModeRecord -Rec $rec
        }
    }
    catch { }
    if ($null -ne $mutex) {
        try { $mutex.ReleaseMutex() } catch { }
        $mutex.Dispose()
    }
    Write-Log '记录器停止'
}
