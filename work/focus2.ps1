Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
[DllImport("user32.dll")] public static extern int GetWindowTextLength(IntPtr h);
[DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
[DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
[DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
public delegate bool EnumProc(IntPtr h, IntPtr p);
public struct RECT { public int L, T, R, B; }
'@ -Name U -Namespace N
$target = (Get-Process fm).Id
$found = @()
$cb = [N.U+EnumProc]{ param($h, $p)
  $pid2 = 0
  [void][N.U]::GetWindowThreadProcessId($h, [ref]$pid2)
  if ($pid2 -eq $target -and [N.U]::IsWindowVisible($h)) {
    $len = [N.U]::GetWindowTextLength($h)
    $sb = New-Object System.Text.StringBuilder ($len + 2)
    [void][N.U]::GetWindowText($h, $sb, $sb.Capacity)
    $r = New-Object N.U+RECT
    [void][N.U]::GetWindowRect($h, [ref]$r)
    $script:found += [pscustomobject]@{ H = $h; Title = $sb.ToString(); W = $r.R - $r.L; Ht = $r.B - $r.T; X = $r.L; Y = $r.T }
  }
  return $true
}
[void][N.U]::EnumWindows($cb, [IntPtr]::Zero)
$found | ForEach-Object { "win hwnd=$($_.H) '$($_.Title)' $($_.W)x$($_.Ht) en $($_.X),$($_.Y)" }
$best = $found | Sort-Object { $_.W * $_.Ht } -Descending | Select-Object -First 1
if ($best) {
  if ([N.U]::IsIconic($best.H)) { [void][N.U]::ShowWindow($best.H, 9) }
  [void][N.U]::SetForegroundWindow($best.H)
  "foco -> $($best.Title) ($($best.W)x$($best.Ht))"
}
