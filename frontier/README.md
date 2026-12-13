# Frontier launcher (vendored)

This folder contains the **Epoch-3 Frontier GUI launcher** used by the
`larp-more-better/larp-more-better` distribution. It is a PowerShell front-end
(from `cuddlyblanket/larp-frontier`) that reads `options.ini`, maps every option
to engine environment variables, and then starts `bin\larp.exe` through
`bin\launch.ps1`.

It is shipped **as-is** so our build has the same GUI, presets, save/profile
manager, HDR-shot viewer and per-option tuning screen that the distribution
exposes — the engine underneath stays ours.

## Provenance / licence

- Source: `github.com/larp-more-better/larp-more-better` (branch `main`),
  which credits **"LarpCeption — Epoch-3 Wave 3.3 Frontier engine, shader-
  translator, and runtime optimizations"** in its `THIRD-PARTY.md`.
- Launcher upstream: `cuddlyblanket/larp-frontier` — **GPL-3.0-or-later**.
- Copied unmodified. The three root entry points differ from ours and are kept
  **out of the build root** where they would collide:
  this repo keeps our own `README.txt`, `BUILD.txt` and `configure.cmd`.

## How it lands in the release payload

`packaging/make-release.ps1` copies the assembled runtime tree; the launcher
files live at the payload root (`launcher.cmd`, `high-end-pc.cmd`,
`series-s.cmd`, `series-x.cmd`, `options.ini`, `bindings.ini`) and under
`bin\` (`*.ps1`, `lang\`, `presets\`, `wizard\`, `settings-template.ini`,
`graphicsmods.sha256`, `shader_tune_table.json`).

Entry points (from the payload root):

| Command | Action |
| --- | --- |
| `launcher.cmd` | Frontier GUI (`bin\launcher.ps1`) |
| `high-end-pc.cmd` | straight into the High End PC profile |
| `series-x.cmd` | straight into the XSX profile |
| `series-s.cmd` | straight into the Series S profile |

Our own `Play-SeriesS-DLSS.bat` / `Play-SeriesX-DLSS.bat` remain and are
unaffected.

## Not included

- `BUILD.txt`, `README.txt`, `configure.cmd` at the upstream root — they are
  distribution-specific and collide with our own files.
- `bin\vise\*` (VISE 0.3.1 mod menu) — a third-party MIT mod runtime, not part
  of our engine.
- Upstream `bin\larp.exe`, `bin\larp-znver5.exe` — our own variant builds are
  used instead.
