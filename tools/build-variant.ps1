param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('intel', 'amd-zen3', 'amd-zen4')]
    [string]$Variant
)

# Builds one release variant with the repo's fat-LTO + PGO profile and drops
# the result at dist/larp-<variant>.exe. The local .cargo/config.toml is
# restored afterwards, so the developer's Zen 4 config is never left changed.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $configs = @{
        'intel'    = '.cargo/config.intel.toml'
        'amd-zen3' = '.cargo/config.znver3.toml'
        'amd-zen4' = '.cargo/config.znver4.toml'
    }
    $configPath = $configs[$Variant]
    $profile = (Join-Path $root 'pgo/merged.profdata').Replace('\', '/')
    if (-not (Test-Path $profile)) { throw "PGO profile not found: $profile" }

    $backup = $null
    if (Test-Path '.cargo/config.toml') { $backup = Get-Content '.cargo/config.toml' -Raw }
    try {
        $cfg = (Get-Content $configPath -Raw).Replace('__PGO_PROFILE__', $profile)
        New-Item -ItemType Directory -Force .cargo | Out-Null
        Set-Content -Path '.cargo/config.toml' -Value $cfg -NoNewline

        cargo build --release -p larp --locked
        if ($LASTEXITCODE -ne 0) { throw "cargo build failed ($LASTEXITCODE)" }

        $out = Join-Path $root "dist/larp-$Variant.exe"
        New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null
        Copy-Item 'target/release/larp.exe' $out -Force

        $file = Get-Item $out
        $sha = (Get-FileHash $out -Algorithm SHA256).Hash
        Write-Host ("built {0}: {1} bytes  sha256 {2}" -f $out, $file.Length, $sha)
    }
    finally {
        if ($null -ne $backup) {
            Set-Content -Path '.cargo/config.toml' -Value $backup -NoNewline
        }
        else {
            Remove-Item '.cargo/config.toml' -ErrorAction SilentlyContinue
        }
    }
}
finally {
    Pop-Location
}