param([string]$Steps, [string]$Dir = "$PSScriptRoot/shots")
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int e);
public delegate bool EnumProc(IntPtr h, IntPtr p);
public struct RECT { public int L, T, R, B; }
'@ -Name P -Namespace N

$target = (Get-Process fm -ErrorAction SilentlyContinue).Id
if (-not $target) { "FM no está abierto"; exit 1 }
$script:best = [IntPtr]::Zero
$cb = [N.P+EnumProc]{ param($h, $p)
  $pid2 = 0
  [void][N.P]::GetWindowThreadProcessId($h, [ref]$pid2)
  if ($pid2 -eq $target -and [N.P]::IsWindowVisible($h)) {
    $r = New-Object N.P+RECT
    [void][N.P]::GetWindowRect($h, [ref]$r)
    if (($r.R - $r.L) -ge 1200) { $script:best = $h }
  }
  return $true
}
[void][N.P]::EnumWindows($cb, [IntPtr]::Zero)
if ($script:best -ne [IntPtr]::Zero) {
  [void][N.P]::ShowWindow($script:best, 9)
  [void][N.P]::SetForegroundWindow($script:best)
  Start-Sleep -Milliseconds 250
}

function Shot($name) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save((Join-Path $Dir $name))
  "shot $name"
}

foreach ($step in $Steps.Split(";")) {
  $i = $step.IndexOf(":")
  $cmd = if ($i -lt 0) { $step } else { $step.Substring(0, $i) }
  $arg = if ($i -lt 0) { "" } else { $step.Substring($i + 1) }
  switch ($cmd) {
    "move" { $xy = $arg.Split(","); [void][N.P]::SetCursorPos([int]$xy[0], [int]$xy[1]); "move $arg" }
    "down" { $xy = $arg.Split(","); [void][N.P]::SetCursorPos([int]$xy[0], [int]$xy[1]); Start-Sleep -Milliseconds 120; [N.P]::mouse_event(0x02,0,0,0,0); "down $arg" }
    "up"   { [N.P]::mouse_event(0x04,0,0,0,0); "up" }
    "click" { $xy = $arg.Split(","); [void][N.P]::SetCursorPos([int]$xy[0], [int]$xy[1]); Start-Sleep -Milliseconds 120; [N.P]::mouse_event(0x02,0,0,0,0); Start-Sleep -Milliseconds 60; [N.P]::mouse_event(0x04,0,0,0,0); "click $arg" }
    "sleep" { Start-Sleep -Milliseconds ([int]$arg); "sleep $arg" }
    "shot" { Shot $arg }
  }
}
