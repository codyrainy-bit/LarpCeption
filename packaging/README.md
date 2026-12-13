# Builds the four release variants and packages each as `dist/LarpCeption-<variant>.zip`.

This folder holds the release launchers and the packaging script, so a release can be
produced from the repo alone.

## What ships in a zip

Each zip is an assembled runtime tree:

```
bin\            larp.exe (the variant build) + DLLs (SDL3, D3D12, dlss, fsr, streamline, shader-replace, ...)
data\           runtime data
rain-fix\
Play-SeriesS-DLSS.bat   <- from this folder
Play-SeriesX-DLSS.bat   <- from this folder
configure.cmd, game-dir.txt, README.txt, BUILD.txt, LICENSE.txt
```

The `bin\prev-*`, `bin\backup-stock-*`, `bin\patched-throttle-off-*` backup folders and
`logs\` are excluded from the zip.

## Usage

```powershell
# -Payload is the assembled runtime tree (the folder that already has bin\, data\, DLLs, etc.)
pwsh -File packaging\make-release.ps1 -Payload "C:\path\to\LarpCeption build"
```

The script:

1. builds `dist/larp-<variant>.exe` for `amd-zen4`, `amd-zen3`, `intel`, `avx2`
   (via `tools/build-variant.ps1`, which restores `.cargo/config.toml` and the CC/CXX env after each),
2. copies `-Payload` into a staging folder (minus `logs\` and the `bin\*` backups),
3. drops this folder's `Play-*.bat` at the zip root and the variant exe at `bin\larp.exe`,
4. writes `dist/LarpCeption-<variant>.zip`.

## Launcher notes (why these differ from `docs/launchers/`)

The `Play-*.bat` here are the release launchers. Two things matter for stability:

- They do **not** pass `--stream-budget`. Lowering the streaming budget below the title's own
  (Series S ≈ 3977 MB) starves the stream pool and trips the title's stream-pool deadlock check
  (`+0x2279daa`). Leave it automatic.
- They enable the VRAM pressure governor (`LARP_VRAM_GOVERNOR=1`) so a full card sheds cold
  textures instead of deadlocking the pager. Set `LARP_VRAM_GOVERNOR=0` to disable.
