param(
    [string]$Root = $PSScriptRoot,
    [string]$NodeExe = ''
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $Root).Path
$app = Join-Path $root 'app'
$dist = Join-Path $root 'dist'
$stage = Join-Path $root 'build\payload'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not $NodeExe) {
    $cmd = Get-Command node -ErrorAction SilentlyContinue
    if ($cmd) { $NodeExe = $cmd.Source }
    elseif (Test-Path 'D:\nodejs\node.exe') { $NodeExe = 'D:\nodejs\node.exe' }
}
if (-not (Test-Path $NodeExe)) { throw "找不到 node.exe，请用 -NodeExe 指定路径" }
if (-not (Test-Path $csc)) { throw "找不到 csc.exe: $csc" }

$traySources = @(Get-ChildItem (Join-Path $app 'src\tray') -Filter *.cs | ForEach-Object { $_.FullName })

Write-Host '[1/5] compiling tray'
$trayOut = Join-Path $root 'build\appbin'
if (!(Test-Path $trayOut)) { New-Item -ItemType Directory -Path $trayOut | Out-Null }
& $csc -nologo -target:winexe -out:"$trayOut\LegionAutoTray.exe" `
    -win32manifest:"$app\src\tray\tray.manifest" -win32icon:"$app\assets\app.ico" `
    -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Management.dll `
    $traySources
if ($LASTEXITCODE -ne 0) { throw 'tray compile failed' }

Write-Host '[2/5] staging payload'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$payloadApp = Join-Path $stage 'app'
New-Item -ItemType Directory -Path $payloadApp -Force | Out-Null
Copy-Item $NodeExe (Join-Path $stage 'node.exe')
Copy-Item "$app\cli.js" $payloadApp
Copy-Item "$app\package.json" $payloadApp
Copy-Item "$app\hidden.vbs" $payloadApp
Copy-Item "$app\src" (Join-Path $payloadApp 'src') -Recurse
New-Item -ItemType Directory -Path (Join-Path $payloadApp 'bin') -Force | Out-Null
Copy-Item "$trayOut\LegionAutoTray.exe" (Join-Path $payloadApp 'bin') -Force
Get-ChildItem $payloadApp -Recurse -Include *.cs | Remove-Item -Force

Write-Host '[3/5] creating payload.zip'
$zip = Join-Path $root 'build\payload.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host '[4/5] compiling setup'
if (!(Test-Path $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
$setup = Join-Path $dist 'LegionAutoSetup.exe'
& $csc -nologo -target:winexe -out:$setup -win32manifest:"$app\src\setup\setup.manifest" -win32icon:"$app\assets\app.ico" -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -resource:"$zip,payload.zip" "$app\src\setup\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw 'setup compile failed' }

Write-Host '[5/5] done'
Get-Item $setup | Format-List Name, Length, LastWriteTime
