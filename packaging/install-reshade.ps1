# install-reshade.ps1 - put ReShade next to larp.exe. Nothing is downloaded:
# you supply the ReShade build (the "with add-on support" zip, or its dll).
#
#   pwsh -File packaging\install-reshade.ps1 -Runtime "C:\path\to\LarpCeption build" -ReShade "C:\Downloads\ReShade_Setup.zip"
#
# ReShade is optional and not bundled (licence + it can collide with the runtime's own
# DXGI/D3D12 handling). Read docs\renodx-and-reshade.md first: do NOT run ReShade HDR at
# the same time as LARP_HDR=1.
param(
    [Parameter(Mandatory = $true)][string]$Runtime,
    [Parameter(Mandatory = $true)][string]$ReShade,
    [ValidateSet('dxgi', 'd3d12')][string]$As = 'dxgi'
)
$ErrorActionPreference = 'Stop'

$bin = Join-Path $Runtime 'bin'
if (-not (Test-Path (Join-Path $bin 'larp.exe'))) {
    throw "-Runtime '$Runtime' does not look like a runtime tree (no bin\larp.exe)"
}
if (-not (Test-Path $ReShade)) { throw "-ReShade '$ReShade' not found" }

$target = Join-Path $bin ("{0}.dll" -f $As)
$src = $ReShade
if ((Get-Item $ReShade).Extension -in '.zip') {
    $tmp = Join-Path $env:TEMP ("reshade-extract-{0}" -f $PID)
    if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
    Expand-Archive -Path $ReShade -DestinationPath $tmp -Force
    $dll = Get-ChildItem $tmp -Recurse -File |
        Where-Object { $_.Name -match '^(ReShade64|dxgi|d3d12)\.dll$' } |
        Sort-Object { if ($_.Name -eq 'ReShade64.dll') { 0 } else { 1 } } |
        Select-Object -First 1
    if (-not $dll) { throw "no ReShade64.dll (or dxgi/d3d12 dll) inside $ReShade" }
    $src = $dll.FullName
}

if ((Test-Path $target) -and -not (Test-Path ("{0}.bak-reshade" -f $target))) {
    Copy-Item $target ("{0}.bak-reshade" -f $target) -Force
    Write-Host ("backed up the existing {0} to {0}.bak-reshade" -f $As)
}
Copy-Item $src $target -Force
Write-Host ("installed ReShade as bin\{0}.dll" -f $As)

$note = @"
ReShade is installed as bin\$As.dll.

Pick ONE HDR path (see docs\renodx-and-reshade.md):
  * engine HDR:      set LARP_HDR=1   (and do not run a ReShade HDR effect), or
  * ReShade HDR:     set LARP_HDR=0   (and let ReShade tone-map).

With a frame-generation backend active, install ReShade before it and avoid swap-chain
shaders. To remove ReShade: delete bin\$As.dll (restore the .bak-reshade copy if there was
one).
"@
[System.IO.File]::WriteAllText((Join-Path $Runtime 'reshade-note.txt'), $note)
Write-Host ("wrote " + (Join-Path $Runtime 'reshade-note.txt'))
