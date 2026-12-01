$ErrorActionPreference = 'Continue'
$bad = 'C:\Program Files\LegionAuto\app\bin'
if (Test-Path $bad -PathType Leaf) { Remove-Item $bad -Force }
& 'D:\LegionAuto\dist\LegionAutoSetup.exe' /silent
$log = Join-Path $env:TEMP 'LegionAutoSetup.log'
if (Test-Path $log) { Get-Content $log -Tail 15 }
Start-Sleep -Seconds 2
Get-Process LegionAutoTray -ErrorAction SilentlyContinue | Select-Object Id,MainWindowTitle | Format-Table -AutoSize
