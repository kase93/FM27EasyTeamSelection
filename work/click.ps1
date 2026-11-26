param([int]$x, [int]$y)
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int e); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);' -Name M -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if ($p) { [void][N.M]::ShowWindow($p.MainWindowHandle, 9); [void][N.M]::SetForegroundWindow($p.MainWindowHandle); Start-Sleep -Milliseconds 300 }
[void][N.M]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 120
[N.M]::mouse_event(0x02, 0, 0, 0, 0); Start-Sleep -Milliseconds 80
[N.M]::mouse_event(0x04, 0, 0, 0, 0)
"sending click via mouse_event at $x,$y"
