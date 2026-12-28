# Refreshes Libs/ from the installed game. Run this after PEAK updates.
#   powershell -ExecutionPolicy Bypass -File Tools\Update-Libs.ps1 [-Game "Z:\SteamLibrary\steamapps\common\PEAK"]
param([string]$Game = 'Z:\SteamLibrary\steamapps\common\PEAK')
$ErrorActionPreference = 'Stop'

$repo = Split-Path $PSScriptRoot -Parent
$libs = Join-Path $repo 'Libs'
$managed = Join-Path $Game 'PEAK_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
if (-not (Test-Path (Join-Path $managed 'Assembly-CSharp.dll'))) { throw "PEAK was not found at $Game" }

# The mod compiles against netstandard2.1, so the game's own copies of the .NET system libraries stay out.
$system = '^(mscorlib|netstandard|System(\..*)?|Mono\.Posix|Mono\.WebBrowser|Accessibility)\.dll$'

function Copy-IfChanged($from, $to) {
    $a = Get-Item $from
    if (Test-Path $to) {
        $b = Get-Item $to
        # Same size and time means already synced; only hash when they disagree.
        if ($a.Length -eq $b.Length) {
            if ($a.LastWriteTimeUtc -eq $b.LastWriteTimeUtc) { return 0 }
            if ((Get-FileHash $from).Hash -eq (Get-FileHash $to).Hash) { $b.LastWriteTimeUtc = $a.LastWriteTimeUtc; return 0 }
        }
    }
    Copy-Item $from $to -Force
    return 1
}

$changed = 0
foreach ($dll in Get-ChildItem $managed -Filter *.dll) {
    $target = Join-Path $libs $dll.Name
    if (-not (Test-Path $target) -and $dll.Name -match $system) { continue }
    $changed += Copy-IfChanged $dll.FullName $target
}
foreach ($dll in Get-ChildItem (Join-Path $libs 'Bepinex') -Filter *.dll) {
    $source = Join-Path $core $dll.Name
    if (Test-Path $source) { $changed += Copy-IfChanged $source $dll.FullName }
}
Get-ChildItem $libs -Filter *.dll | Where-Object { -not (Test-Path (Join-Path $managed $_.Name)) } |
    ForEach-Object { Write-Host "No longer in the game: Libs\$($_.Name)" }

& (Join-Path $PSScriptRoot 'Publicize.ps1')
Write-Host "Libs updated: $changed file(s) changed."
