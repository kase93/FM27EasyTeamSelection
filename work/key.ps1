param([string]$keys)
Add-Type -AssemblyName System.Windows.Forms
Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);' -Name F -Namespace N
$p = Get-Process fm -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if ($p) { [void][N.F]::SetForegroundWindow($p.MainWindowHandle); Start-Sleep -Milliseconds 250 }
[System.Windows.Forms.SendKeys]::SendWait($keys)
"keys=$keys"
