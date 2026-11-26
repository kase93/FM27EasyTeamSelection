Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);' -Name F -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) { "sin ventana"; exit }
$h = $p.MainWindowHandle
"iconic=$([N.F]::IsIconic($h))"
[void][N.F]::ShowWindow($h, 9)
Start-Sleep -Milliseconds 400
[void][N.F]::SetForegroundWindow($h)
"focused"
