# Opens a program, checks it is still running after a few seconds, and saves a picture of the screen.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$process = Start-Process $Exe -PassThru
Start-Sleep 12
if ($process.HasExited) { throw "$Exe closed by itself with code $($process.ExitCode)" }

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
$image = New-Object Drawing.Bitmap $bounds.Width, $bounds.Height
[Drawing.Graphics]::FromImage($image).CopyFromScreen($bounds.Location, [Drawing.Point]::Empty, $bounds.Size)
$image.Save((Join-Path (Get-Location) $Out))
$process.CloseMainWindow() | Out-Null
if (!$process.WaitForExit(10000)) { $process.Kill(); throw "$Exe did not close" }
