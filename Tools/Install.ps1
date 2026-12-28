# Builds PeakVR and installs it into PEAK.
#   powershell -ExecutionPolicy Bypass -File Tools\Install.ps1            install or update
#   powershell -ExecutionPolicy Bypass -File Tools\Install.ps1 -Remove    take it out again
#   powershell -ExecutionPolicy Bypass -File Tools\Install.ps1 -Zip       make PeakVR.zip for other people instead
param(
    [string]$Game = 'Z:\SteamLibrary\steamapps\common\PEAK',
    [switch]$Remove,
    [switch]$Zip
)
$ErrorActionPreference = 'Stop'

$repo = Split-Path $PSScriptRoot -Parent
$folder = 'plugins\PeakVR'
# Older versions had a second half in here. The mod does that job itself now.
$retired = 'patchers\PeakVR'
$bepinex = Join-Path $Game 'BepInEx'

if (-not $Zip) {
    if (-not (Test-Path $bepinex)) { throw "BepInEx was not found in $Game" }
    $running = Get-Process PEAK -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($Game, 'OrdinalIgnoreCase') }
    if ($running) { throw 'PEAK is running. Close it first.' }
}

if ($Remove) {
    foreach ($name in $folder, $retired) {
        $path = Join-Path $bepinex $name
        if (Test-Path $path) { Remove-Item $path -Recurse -Force -Confirm:$false; "Removed $path" }
    }
    'PeakVR is out. The OpenXR files in PEAK_Data are left behind; PEAK ignores them without the mod.'
    return
}

# Build into an empty stand-in for the game first, so a failed build never leaves a half-updated mod behind.
$stage = Join-Path $repo 'PeakVR\bin\Stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force -Confirm:$false }
New-Item -ItemType Directory -Force (Join-Path $stage 'BepInEx') | Out-Null
dotnet build (Join-Path $repo 'PeakVR') -c Release -v q --nologo "-p:GameDir=$stage"
if ($LASTEXITCODE -ne 0) { throw 'PeakVR did not build.' }

if ($Zip) {
    # Laid out like the BepInEx folder, so that dragging "plugins" onto it puts everything in the right place.
    $package = Join-Path $repo 'PeakVR\bin\Package'
    if (Test-Path $package) { Remove-Item $package -Recurse -Force -Confirm:$false }
    New-Item -ItemType Directory -Force $package | Out-Null
    Copy-Item (Join-Path $stage 'BepInEx\plugins') $package -Recurse
    Get-ChildItem $package -Recurse -Filter *.pdb | Remove-Item -Confirm:$false
    Copy-Item (Join-Path $PSScriptRoot 'HOW TO INSTALL.txt') $package
    $file = Join-Path $repo 'PeakVR.zip'
    Compress-Archive -Path (Join-Path $package '*') -DestinationPath $file -Force
    "Made $file"
    return
}

# Early builds went straight into these places. Two copies of the mod would fight, so set them aside.
$old = Join-Path $bepinex 'PeakVR-old'
foreach ($name in 'patchers\PeakVR.dll', 'patchers\PeakVRPatcher.dll', 'plugins\PeakVR.dll') {
    $path = Join-Path $bepinex $name
    if (-not (Test-Path $path)) { continue }
    $target = Join-Path $old $name
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    if (Test-Path $target) { $target = "$target.$(Get-Date -Format yyyyMMdd-HHmmss)" }
    Move-Item $path $target
    "Moved the old $name to $target"
}

$path = Join-Path $bepinex $retired
if (Test-Path $path) { Remove-Item $path -Recurse -Force -Confirm:$false; "Removed $path, which isn't needed any more" }

$target = Join-Path $bepinex $folder
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $stage "BepInEx\$folder\*") $target -Recurse -Force
"Installed $target"
