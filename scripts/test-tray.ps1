# Uses the installed app like someone who closes its window and expects the microphone to go on.
# Saves pictures of the screen on the way, and leaves no MicMate running.
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Shots)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type -Namespace Native -Name Mouse -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
'@

# The first thing on the screen with a name like this, inside the windows of one process if given.
function Find-OnScreen($name, $processId, $seconds = 15) {
    $auto = [Windows.Automation.AutomationElement]
    $windows = if ($processId) { New-Object Windows.Automation.PropertyCondition $auto::ProcessIdProperty, $processId }
               else { [Windows.Automation.Condition]::TrueCondition }
    for ($i = 0; $i -lt $seconds; $i++) {
        foreach ($window in $auto::RootElement.FindAll('Children', $windows)) {
            # Without a process, only the taskbar and the flyout with its hidden icons matter.
            if (!$processId -and $window.Current.ClassName -notin 'Shell_TrayWnd', 'TopLevelWindowForOverflowXamlIsland') { continue }
            foreach ($item in $window.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) {
                if ($item.Current.Name -like $name -and !$item.Current.BoundingRectangle.IsEmpty) { return $item }
            }
        }
        Start-Sleep 1
    }
}

function Click($item, [switch]$right) {
    $box = $item.Current.BoundingRectangle
    [Native.Mouse]::SetCursorPos($box.X + $box.Width / 2, $box.Y + $box.Height / 2) | Out-Null
    Start-Sleep -Milliseconds 300
    $down, $up = if ($right) { 8, 16 } else { 2, 4 }
    [Native.Mouse]::mouse_event($down, 0, 0, 0, [UIntPtr]::Zero)
    [Native.Mouse]::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero)
}

# Windows 11 puts new icons behind the small arrow.
function Find-TrayIcon {
    $icon = Find-OnScreen 'MicMate:*' $null 2
    if ($icon) { return $icon }
    $arrow = Find-OnScreen '*hidden icons*' $null
    if ($arrow) { Click $arrow; $icon = Find-OnScreen 'MicMate:*' $null }
    Save-Screen 'windows-tray'
    if (!$icon) {
        # What there is instead, to tell a missing icon from one with another name.
        foreach ($window in [Windows.Automation.AutomationElement]::RootElement.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
            Write-Host "$($window.Current.ClassName) '$($window.Current.Name)'"
            if ($window.Current.ClassName -notmatch 'Tray|Overflow|Xaml') { continue }
            foreach ($item in $window.FindAll('Descendants', [Windows.Automation.Condition]::TrueCondition)) {
                Write-Host "    $($item.Current.ClassName) '$($item.Current.Name)' $($item.Current.AutomationId)"
            }
        }
        throw 'MicMate has no icon next to the clock'
    }
    return $icon
}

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
Click (Find-TrayIcon)
Wait-Window $app $true 'Clicking the icon did not bring the window back'
$app.CloseMainWindow() | Out-Null
Wait-Window $app $false 'Closing did not hide the window again'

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
Click (Find-TrayIcon) -right
$quit = Find-OnScreen 'Quit' $app.Id
Save-Screen 'windows-tray-menu'
if (!$quit) { throw 'The icon has no menu' }
Click $quit
if (!$app.WaitForExit(10000)) { $app.Kill(); throw 'Quit did not end MicMate' }
Write-Host 'Quit ends it.'
