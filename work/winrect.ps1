Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r); [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p); [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r); public struct RECT { public int L, T, R, B; } public struct POINT { public int X, Y; }' -Name W -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) { "sin ventana"; exit }
$h = $p.MainWindowHandle
$c = New-Object N.W+RECT; [void][N.W]::GetClientRect($h, [ref]$c)
$pt = New-Object N.W+POINT; [void][N.W]::ClientToScreen($h, [ref]$pt)
$w = New-Object N.W+RECT; [void][N.W]::GetWindowRect($h, [ref]$w)
"hwnd=$h cliente=${($c.R)}x${($c.B)} origen_cliente=$($pt.X),$($pt.Y) ventana=$($w.L),$($w.T)-$($w.R),$($w.B)"
