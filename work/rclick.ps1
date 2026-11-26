param([int]$X=1816,[int]$Y=204,[string]$Shot="rclick.png")
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int e);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
'@ -Name R -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) { "fm no abierto"; exit 1 }
[void][N.R]::SetForegroundWindow($p.MainWindowHandle); Start-Sleep -Milliseconds 300
[void][N.R]::SetCursorPos($X,$Y); Start-Sleep -Milliseconds 250
[N.R]::mouse_event(0x0008,0,0,0,0); Start-Sleep -Milliseconds 80; [N.R]::mouse_event(0x0010,0,0,0,0)
Start-Sleep -Milliseconds 900
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
$bmp.Save("$PSScriptRoot/shots/$Shot")
"rclick $X,$Y -> $Shot"
