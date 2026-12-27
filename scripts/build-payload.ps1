# Packs what the Windows installer carries besides MicMate itself: the Android app, Google's adb
# and the VB-CABLE driver. Usage: build-payload.ps1 -Apk path\to\micmate.apk
param([Parameter(Mandatory)][string]$Apk)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$downloads = @{
    adb    = @{ Url = 'https://dl.google.com/android/repository/platform-tools_r36.0.0-win.zip'; Sha256 = '12C2841F354E92A0EB2FD7BF6F0F9BF8538ABCE7BD6B060AC8349D6F6A61107C' }
    # Shipped whole and unchanged, as VB-Audio asks: https://vb-audio.com/Services/licensing.htm
    vbcable = @{ Url = 'https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack45.zip'; Sha256 = 'B950E39F01AF1D04EA623C8F6D8EB9B6EA5C477C637295FABF20631C85116BFB' }
}

$root = Split-Path $PSScriptRoot
$work = Join-Path $root 'dist/payload'
Remove-Item $work -Recurse -Force -ErrorAction Ignore
New-Item $work, "$root/dist/downloads" -ItemType Directory -Force | Out-Null

foreach ($name in $downloads.Keys) {
    $zip = "$root/dist/downloads/$name.zip"
    Invoke-WebRequest $downloads[$name].Url -OutFile $zip
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($hash -ne $downloads[$name].Sha256) { throw "$name.zip is not the expected file: SHA-256 $hash" }
    Expand-Archive $zip "$root/dist/downloads/$name" -Force
}

New-Item "$work/adb" -ItemType Directory | Out-Null
foreach ($file in 'adb.exe', 'AdbWinApi.dll', 'AdbWinUsbApi.dll', 'NOTICE.txt') {
    Copy-Item "$root/dist/downloads/adb/platform-tools/$file" "$work/adb"
}
Copy-Item "$root/dist/downloads/vbcable" "$work/vbcable" -Recurse
Copy-Item $Apk "$work/micmate.apk"
Copy-Item "$root/THIRD-PARTY.md", "$root/LICENSE" $work

$target = "$root/pc/MicMate.App/payload.zip"
Remove-Item $target -ErrorAction Ignore
Compress-Archive "$work/*" $target
Write-Host "Packed $target"
