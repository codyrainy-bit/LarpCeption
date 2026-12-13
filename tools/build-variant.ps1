param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('intel', 'amd-zen3', 'amd-zen4', 'amd-zen5', 'avx2')]
    [string]$Variant
)

# Builds one release variant with the repo's fat-LTO + PGO profile and drops
# the result at dist/larp-<variant>.exe. The local .cargo/config.toml and the
# CC/CXX/CFLAGS environment are restored afterwards, so the developer's Zen 4
# setup is never left changed.
#
# C/C++ deps are compiled with clang-cl and the variant's ISA here; CI omits
# this and uses MSVC `/arch:AVX2`, which needs no particular clang version.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root

$envKeys = @(
    'CC_x86_64_pc_windows_msvc',
    'CXX_x86_64_pc_windows_msvc',
    'CFLAGS_x86_64_pc_windows_msvc',
    'CXXFLAGS_x86_64_pc_windows_msvc'
)
$savedEnv = @{}
foreach ($key in $envKeys) { $savedEnv[$key] = [Environment]::GetEnvironmentVariable($key) }

try {
    $configs = @{
        'intel'    = '.cargo/config.intel.toml'
        'amd-zen3' = '.cargo/config.znver3.toml'
        'amd-zen4' = '.cargo/config.znver4.toml'
        'amd-zen5' = '.cargo/config.znver5.toml'
        'avx2'     = '.cargo/config.avx2.toml'
    }
    $cflags = @{
        'intel'    = '-march=x86-64-v3 -mtune=alderlake -mgfni -mvaes -mvpclmulqdq -msha -maes -mpclmul -madx -mrdrnd -mrdseed -mprfchw -mclflushopt -mxsavec -mxsaveopt -mxsaves -flto=thin'
        'amd-zen3' = '-march=znver3 -flto=thin'
        'amd-zen4' = '-march=znver4 -flto=thin'
        'amd-zen5' = '-march=znver5 -flto=thin'
        'avx2'     = '/arch:AVX2'
    }
    $configPath = $configs[$Variant]
    $profile = (Join-Path $root 'pgo/merged.profdata').Replace('\', '/')
    if (-not (Test-Path $profile)) { throw "PGO profile not found: $profile" }

    $clang = 'C:\Program Files\LLVM\bin\clang-cl.exe'
    if (Test-Path $clang) {
        [Environment]::SetEnvironmentVariable('CC_x86_64_pc_windows_msvc', $clang)
        [Environment]::SetEnvironmentVariable('CXX_x86_64_pc_windows_msvc', $clang)
        [Environment]::SetEnvironmentVariable('CFLAGS_x86_64_pc_windows_msvc', $cflags[$Variant])
        [Environment]::SetEnvironmentVariable('CXXFLAGS_x86_64_pc_windows_msvc', $cflags[$Variant])
    }
    else {
        Write-Warning "clang-cl not found at $clang; C/C++ will use MSVC defaults"
    }

    $backup = $null
    if (Test-Path '.cargo/config.toml') { $backup = Get-Content '.cargo/config.toml' -Raw }
    try {
        $cfg = (Get-Content $configPath -Raw).Replace('__PGO_PROFILE__', $profile)
        New-Item -ItemType Directory -Force .cargo | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $root '.cargo/config.toml'), $cfg, (New-Object System.Text.UTF8Encoding($false)))

        # `cmd /c` keeps cargo's stderr warnings from tripping PowerShell 5.1's
        # NativeCommandError under $ErrorActionPreference = 'Stop'.
        cmd /c "cargo build --release -p larp --locked 2>&1"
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
            [System.IO.File]::WriteAllText((Join-Path $root '.cargo/config.toml'), $backup, (New-Object System.Text.UTF8Encoding($false)))
        }
        else {
            Remove-Item '.cargo/config.toml' -ErrorAction SilentlyContinue
        }
    }
}
finally {
    foreach ($key in $envKeys) { [Environment]::SetEnvironmentVariable($key, $savedEnv[$key]) }
    Pop-Location
}