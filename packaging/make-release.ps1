# Builds the four release variants and packages each as dist/LarpCeption-<variant>.zip
# from an assembled runtime tree (`-Payload`): a folder that already holds bin\ (with the
# DLLs), data\, rain-fix\, README.txt, configure.cmd, game-dir.txt, LICENSE.txt, ...
#
#   pwsh -File packaging\make-release.ps1 -Payload "C:\path\to\LarpCeption build"
#
# For each variant it:
#   1. builds dist\larp-<variant>.exe with tools\build-variant.ps1 (restores .cargo/config.toml
#      and the CC/CXX environment afterwards),
#   2. copies the payload into a staging folder, skipping logs\ and the bin\ back-ups
#      (prev-*, backup-stock-*, patched-throttle-off-*),
#   3. drops this folder's Play-*.bat at the zip root and the variant exe at bin\larp.exe,
#   4. writes dist\LarpCeption-<variant>.zip.
param(
    [Parameter(Mandatory = $true)][string]$Payload,
    [string[]]$Variants = @('amd-zen5', 'amd-zen4', 'amd-zen3', 'intel', 'avx2')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$here = $PSScriptRoot
$stage = Join-Path $env:TEMP 'larp-release-stage'
$skip = '^(prev-|backup-stock-|patched-throttle-off-)'

if (-not (Test-Path (Join-Path $Payload 'bin\larp.exe'))) {
    throw "-Payload '$Payload' does not look like a runtime tree (no bin\larp.exe)"
}

foreach ($v in $Variants) {
    Write-Host "== ${v}: build =="
    & (Join-Path $root 'tools\build-variant.ps1') -Variant $v
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $root "dist\larp-$v.exe"))) {
        throw "build-variant $v produced no dist\larp-$v.exe"
    }

    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force $stage | Out-Null
    Get-ChildItem $Payload -Force | Where-Object { $_.Name -ne 'logs' -and $_.Name -ne 'data' -and $_.Name -notlike 'cache-*' } |
        ForEach-Object { Copy-Item $_.FullName (Join-Path $stage $_.Name) -Recurse -Force }
    Get-ChildItem (Join-Path $stage 'bin') -Directory |
        Where-Object { $_.Name -match $skip } | Remove-Item -Recurse -Force
    # Leftover test binaries from the developer's folder (never shipped).
    Get-ChildItem (Join-Path $stage 'bin') -File |
        Where-Object { $_.Name -match '^larp-(old|noaudio)\.exe$' } | Remove-Item -Force
    Copy-Item (Join-Path $root "dist\larp-$v.exe") (Join-Path $stage 'bin\larp.exe') -Force
    Get-ChildItem $here -Filter 'Play-*.bat' | ForEach-Object { Copy-Item $_.FullName $stage -Force }

    # The compiled replacement shaders are the source of truth. The payload's
    # bin\shader-replace is assembled by hand and can be stale (a whole family of
    # programs was once left out, which silently killed ray-traced reflections),
    # so overlay the build's own target\shader-replace and fail if anything is
    # still missing rather than ship a runtime tree that drops them.
    $compiled = Join-Path $root 'target\shader-replace'
    $stageShaders = Join-Path $stage 'bin\shader-replace'
    if (Test-Path $compiled) {
        New-Item -ItemType Directory -Force $stageShaders | Out-Null
        Copy-Item (Join-Path $compiled '*') $stageShaders -Recurse -Force
        # Relative names must be computed from the enumerated paths themselves.
        # $stage sits under $env:TEMP, which can be an 8.3 short path, so a
        # separately-resolved base string does not line up with the long names
        # the filesystem reports; Directory.GetFiles echoes the root as given.
        $relNames = {
            param($base)
            $b = $base.TrimEnd('\')
            [System.IO.Directory]::GetFiles($b, '*', [System.IO.SearchOption]::AllDirectories) |
                ForEach-Object { $_.Substring($b.Length).TrimStart('\') }
        }
        $cNames = & $relNames $compiled
        $sNames = & $relNames $stageShaders
        $miss = @($cNames | Where-Object { $_ -notin $sNames })
        if ($miss.Count -gt 0) {
            throw "shader-replace is missing $($miss.Count) compiled program(s): $($miss -join ', ')"
        }
        Write-Host "== ${v}: shader-replace verified, $($sNames.Count) files =="
    } else {
        Write-Warning "no $compiled to verify the payload's bin\shader-replace against"
    }

    $zip = Join-Path $root "dist\LarpCeption-$v.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    Write-Host ("== ${v}: wrote " + $zip + " (" + (Get-Item $zip).Length + " bytes) ==")
}

Remove-Item $stage -Recurse -Force
Write-Host 'Done.'
