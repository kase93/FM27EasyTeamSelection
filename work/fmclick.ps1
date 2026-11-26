param([string]$Click = "1128,204", [int]$WaitSeconds = 180, [string]$Shot = "fmtest.png", [int]$AfterMs = 6000)
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, int e);
'@ -Name F -Namespace N

$fmPid = (Get-Process fm -ErrorAction SilentlyContinue).Id
if (-not $fmPid) { "FM no está abierto"; exit 1 }

$deadline = (Get-Date).AddSeconds($WaitSeconds)
$focused = $false
while ((Get-Date) -lt $deadline) {
  $h = [N.F]::GetForegroundWindow()
  $pid2 = 0
  [void][N.F]::GetWindowThreadProcessId($h, [ref]$pid2)
  if ($pid2 -eq $fmPid) { $focused = $true; break }
  Start-Sleep -Milliseconds 700
}
if (-not $focused) { "FM no está en primer plano (no pulso nada)"; exit 2 }

$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
function Shot($path) {
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
  $bmp.Save($path)
}
Shot "$PSScriptRoot/shots/pre.png"

$xy = $Click.Split(",")
[void][N.F]::SetCursorPos([int]$xy[0], [int]$xy[1])
Start-Sleep -Milliseconds 150
[N.F]::mouse_event(0x02, 0, 0, 0, 0)
Start-Sleep -Milliseconds 80
[N.F]::mouse_event(0x04, 0, 0, 0, 0)
"click $Click"
Start-Sleep -Milliseconds $AfterMs
Shot ("$PSScriptRoot/shots/" + $Shot)
"shot $Shot"
