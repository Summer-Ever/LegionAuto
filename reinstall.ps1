$exe = 'D:\LegionAuto\dist\LegionAutoSetup.exe'
$log = Join-Path $env:TEMP 'LegionAutoSetup.log'
if (Test-Path $log) { Remove-Item $log -Force }
Start-Process -FilePath $exe -ArgumentList '/silent' -Verb RunAs
Start-Sleep -Seconds 3
$deadline = (Get-Date).AddSeconds(90)
while ((Get-Date) -lt $deadline) {
  if (Test-Path $log) {
    $t = Get-Content $log -Raw -Encoding UTF8
    if ($t -match 'tray started' -or $t -match 'ERROR') { break }
  }
  Start-Sleep -Seconds 2
}
if (Test-Path $log) { Get-Content $log -Encoding UTF8 }
