param([string]$Steps, [string]$Dir = "$PSScriptRoot/shots")
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
[DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int e);
public delegate bool EnumProc(IntPtr h, IntPtr p);
public struct RECT { public int L, T, R, B; }
'@ -Name A -Namespace N

function Focus-Game {
  $target = (Get-Process fm -ErrorAction SilentlyContinue).Id
  if (-not $target) { return $false }
  $best = $null
  $cb = [N.A+EnumProc]{ param($h, $p)
    $pid2 = 0
    [void][N.A]::GetWindowThreadProcessId($h, [ref]$pid2)
    if ($pid2 -eq $target -and [N.A]::IsWindowVisible($h)) {
      $len = [N.A]::GetWindowTextLength($h)
      $sb = New-Object System.Text.StringBuilder ($len + 2)
      [void][N.A]::GetWindowText($h, $sb, $sb.Capacity)
      if ($sb.ToString() -like "Football Manager*") {
        $r = New-Object N.A+RECT
        [void][N.A]::GetWindowRect($h, [ref]$r)
        $script:best = $h
      }
    }
    return $true
  }
  [void][N.A]::EnumWindows($cb, [IntPtr]::Zero)
  if (-not $script:best) { return $false }
  [void][N.A]::ShowWindow($script:best, 9)
  Start-Sleep -Milliseconds 300
  [void][N.A]::SetForegroundWindow($script:best)
  Start-Sleep -Milliseconds 300
  return $true
}

foreach ($step in $Steps.Split(";")) {
  $parts = $step.Split(":")
  switch ($parts[0]) {
    "focus" { Focus-Game | Out-Null; "foco" }
    "click" {
      Focus-Game | Out-Null
      $xy = $parts[1].Split(",")
      [void][N.A]::SetCursorPos([int]$xy[0], [int]$xy[1])
      Start-Sleep -Milliseconds 120
      [N.A]::mouse_event(0x02, 0, 0, 0, 0)
      Start-Sleep -Milliseconds 70
      [N.A]::mouse_event(0x04, 0, 0, 0, 0)
      "click $($parts[1])"
    }
    "move" {
      Focus-Game | Out-Null
      $xy = $parts[1].Split(",")
      [void][N.A]::SetCursorPos([int]$xy[0], [int]$xy[1])
      "move $($parts[1])"
    }
    "sleep" { Start-Sleep -Milliseconds ([int]$parts[1]); "sleep $($parts[1])" }
    "shot" {
      $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
      $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
      $g = [System.Drawing.Graphics]::FromImage($bmp)
      $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
      $bmp.Save((Join-Path $Dir $parts[1]))
      "shot $($parts[1])"
    }
  }
}
