param([int]$vk = 121)
Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, System.UIntPtr dwExtraInfo);
'@ -Name K -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $p) { "fm no abierto"; exit 1 }
[void][N.K]::SetForegroundWindow($p.MainWindowHandle)
Start-Sleep -Milliseconds 400
[N.K]::keybd_event([byte]$vk, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 60
[N.K]::keybd_event([byte]$vk, 0, 2, [UIntPtr]::Zero)
"vk=$vk enviado"
