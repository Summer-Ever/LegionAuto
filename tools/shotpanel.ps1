param(
    [string]$Out = '',
    [string]$ProcessName = 'LegionAutoTray'
)

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public class TP {
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  public delegate bool EnumProc(IntPtr h, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rr, B; }
  public static IntPtr FindMain(uint target) {
    IntPtr best = IntPtr.Zero; int bestArea = 0;
    EnumWindows((h, l) => {
      uint pid; GetWindowThreadProcessId(h, out pid);
      if (pid != target || !IsWindowVisible(h) || GetWindowTextLength(h) == 0) return true;
      R r; if (!GetWindowRect(h, out r)) return true;
      int area = (r.Rr - r.L) * (r.B - r.T);
      if (area > bestArea) { bestArea = area; best = h; }
      return true;
    }, IntPtr.Zero);
    return best;
  }
}
"@

if (-not $Out) { $Out = Join-Path $PSScriptRoot 'panel.png' }
$p = Get-Process $ProcessName -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) {
    $candidates = Get-Process $ProcessName -ErrorAction SilentlyContinue
    foreach ($c in $candidates) {
        $h = [TP]::FindMain([uint32]$c.Id)
        if ($h -ne [IntPtr]::Zero) { $p = $c; break }
    }
}
if (-not $p) { 'no window'; exit 1 }
$h = $p.MainWindowHandle
if ($h -eq 0) { $h = [TP]::FindMain([uint32]$p.Id) }
if ($h -eq [IntPtr]::Zero) { 'no window'; exit 1 }
[TP]::ShowWindow($h, 9) | Out-Null
[TP]::SetWindowPos($h, [IntPtr](-1), 0, 0, 0, 0, 0x0003) | Out-Null
Start-Sleep -Milliseconds 900
$r = New-Object TP+R
[TP]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Rr - $r.L
$hh = $r.B - $r.T
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
$bmp.Save($Out)
$g.Dispose()
$bmp.Dispose()
[TP]::SetWindowPos($h, [IntPtr](-2), 0, 0, 0, 0, 0x0003) | Out-Null
"captured $w x $hh -> $Out"
