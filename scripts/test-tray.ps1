# Uses the installed app like someone who closes its window and expects the microphone to go on.
# Saves pictures of the screen on the way, and leaves no MicMate running.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

function Save-Screen($name) {
    $bounds = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    $image = New-Object Drawing.Bitmap $bounds.Width, $bounds.Height
    [Drawing.Graphics]::FromImage($image).CopyFromScreen($bounds.Location, [Drawing.Point]::Empty, $bounds.Size)
    $image.Save((Join-Path (Get-Location) "$Shots/$name.png"))
}

function Wait-Window($process, [bool]$visible, $problem) {
    for ($i = 0; $i -lt 40; $i++) {
        $process.Refresh()
        if ($process.HasExited) { throw "MicMate closed by itself with code $($process.ExitCode)" }
        # Windows gives a process no main window while all of its windows are hidden.
        if (($process.MainWindowHandle -ne 0) -eq $visible) { return }
        Start-Sleep -Milliseconds 500
    }
    Save-Screen 'windows-tray-problem'
    throw $problem
}

# Someone coming from 0.1.1, who already knows about the tray.
$settings = "$env:APPDATA\MicMate\settings.json"
New-Item (Split-Path $settings) -ItemType Directory -Force | Out-Null
'{"Italian":false,"Welcomed":true,"KnowsTray":true,"AutoUpdate":false}' | Set-Content $settings

$app = Start-Process $Exe -PassThru
Wait-Window $app $true 'The window did not open'
Start-Sleep 8
Save-Screen 'windows-app'

$app.CloseMainWindow() | Out-Null
Wait-Window $app $false 'Closing did not hide the window'
Start-Sleep 3
Save-Screen 'windows-tray'
if ($app.HasExited) { throw 'Closing the window ended MicMate' }

$second = Start-Process $Exe -PassThru
if (!$second.WaitForExit(20000)) { $second.Kill(); throw 'A second MicMate stayed open' }
Wait-Window $app $true 'Opening MicMate again did not bring the window back'
Write-Host 'Closing hides the window, opening again brings it back.'
$app.Kill()
$app.WaitForExit()

# How Windows opens it after signing in.
$app = Start-Process $Exe --minimized -PassThru
Start-Sleep 8
Wait-Window $app $false 'It opened a window instead of starting in the tray'
$second = Start-Process $Exe --minimized -PassThru
if (!$second.WaitForExit(20000)) { $second.Kill(); throw 'A second MicMate stayed open' }
Start-Sleep 2
Wait-Window $app $false 'A second start in the background opened the window'
Write-Host 'It starts in the tray.'
$app.Kill()
$app.WaitForExit()
