# LarpCeption Launcher

Design inspired by the Nerr launcher - not tupacfan's own design.

A small Windows launcher (C# WinForms, .NET 8) for a LarpCeption build folder. It sets the same `LARP_*` environment variables as the `Play-Series*-DLSS.bat` files and starts `bin\larp.exe` the same way, and gives you a window for the settings, saves, mods and logs. The `.bat` files keep working next to it.

The launcher makes no network calls and ships no binaries.

## Pages

- **Play:** Series S / Series X console buttons, "Use recommended settings", upscaler, quality mode, DLSS preset, sharpening, Reflex, Reflex 2 (Frame Warp) with a status line, frame generation (Off, 2x-6x), frame generator, frame-rate cap, and an "Older RTX cards" section for the MFG unlocker.
- **Display:** picture size, window mode, V-Sync, HDR, performance overlay, skip intro.
- **Graphics:** card memory budget, "Keep textures sharp", quality presets, distance and detail, and a searchable editor for every key in `data\<title>\settings.ini` (the file the F10 menu uses).
- **Engine:** frame-generation backend, Streamline buffers, workers, diagnostics, extra environment variables and arguments.
- **Mods:** turn files in `bin\mods` on or off.
- **Saves:** named backups, restore with undo, import from other runner folders, settings snapshots.
- **Diagnostics:** last-run summary in plain words, live log with a filter, clear the compiled cache.
- **Game & Paths / Settings:** setup check, folders, desktop shortcut, timed save backups, reset.

## Safety

- Refuses to change settings, saves, mods or the cache while `larp.exe` is running.
- Backs up `settings.ini` before the first change of a session and the save before a restore or import.
- `settings.ini` edits change only the value on the one line; comments and line endings are kept.

## Build

Needs the .NET 8 SDK. Run `build.cmd`, or:

    dotnet publish LarpCeptionLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out

Copy `out\LarpCeption Launcher.exe` into the build folder, next to `Play-SeriesS-DLSS.bat`. Running it needs the .NET 8 Desktop Runtime (x64).

Optional: put `TitanOne.ttf` (Titan One, SIL OFL 1.1) beside the project file before building to embed the heading font; without it the launcher uses Segoe UI.

## Checks

- `"LarpCeption Launcher.exe" --dry-run --out <file>` prints the command and variables it would start, without starting anything.
- `--selftest <empty folder>` runs the save-replace, config and cache-path tests inside that folder and writes `result.txt` there.

## Licence and credits

GPL-3.0-or-later, like the rest of this repository. The look and parts of the UI code are ported from the Nerr launcher (GPL-3.0-or-later). Some feature ideas came from AmericasLauncher and the VODKA launcher; no code was copied from them.
