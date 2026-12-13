@echo off
setlocal

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "BIN=%ROOT%\bin"

set "GAME="
if exist "%ROOT%\game-dir.txt" (
    set /p GAME=<"%ROOT%\game-dir.txt"
)
if not defined GAME if exist "%ROOT%\game\game_scarlett_master.exe" set "GAME=%ROOT%\game"
if not defined GAME if exist "%ROOT%\..\game\game_scarlett_master.exe" set "GAME=%ROOT%\..\game"

if not exist "%GAME%\game_scarlett_master.exe" (
    echo ERROR: Could not find game_scarlett_master.exe.
    echo Please run configure.cmd first to set your game folder.
    pause
    exit /b 1
)

set "LARP_GAME_DIR=%GAME%"
set "LARP_CACHE_DIR=%LOCALAPPDATA%\larp\cache"
set "LARP_DATA_DIR=%ROOT%\data"
set "LARP_SHADER_REPLACE=%BIN%\shader-replace"
set "LARP_SDL_PATH=%BIN%"
set "LARP_DLSS_PATH=%BIN%\dlss"
set "LARP_STREAMLINE_DIR=%BIN%\streamline"
set "LARP_FSR_PATH=%BIN%\fsr"

:: Xbox Series X | DLSS Quality (Preset L) + Streamline FG (2560x1440, Workers=8)
set "LARP_RESOLUTION=2560x1440"
set "LARP_DISPLAY_MODE=borderless"
set "LARP_FRAME_RATE=unlimited"
set "LARP_UPSCALER=dlss"
set "LARP_UPSCALER_SCALE=balanced"
set "LARP_DLSS_PRESET=L"
set "LARP_FG_BACKEND=streamline"
:: Optional A/B: uncomment below to test static-camera projection fallback under Streamline
:: set "LARP_FG_CAMERA=projection"
set "LARP_RAM_PRIORITY=0"
set "LARP_GPU_DETILE=0"
set "LARP_SKIP_INTRO=1"
set "LARP_INPLACE=0"
set "LARP_RECOMP=0"
:: --- CPU toggles back on; keep the one crash fix -----------------------------
:: Alias pool: no host-copy sharing (v2 shares almost nothing anyway; the
:: overlap is what fringes coloured edges over water and foliage).
set "LARP_ALIAS_SHARE=0"
:: Kept (reported to stop the crashes).
set "LARP_LPT_DYNAMIC_POP=0"
set "LARP_RAIN_FIX=0"
set "LARP_RAIN_SEASON=calendar"
:: CPU job-scheduler detours at their fork defaults (on): LARP_JOB_FUTEX,
:: LARP_SUBRENDER_LPT, LARP_RT_PHASE_BOOST, LARP_JOIN_WAKE.
set "LARP_SUBRENDER_WORKERS=8"
set "LARP_SL_BUFFERS=3"
set "LARP_REFLEX=on"
:: Commit / VRAM pressure (kept from the crash fix).
set "LARP_RAM_TRIM=1"
set "LARP_RESIDENCY_PRIORITY=1"
set "LARP_HEAP_AHEAD=0"
set "LARP_KEEP_DRAWN_PIPELINES=0"
:: Compile pools back to full.
set "LARP_PRELOAD_THREADS=max"
set "LARP_IN_PLAY_WORKERS=0"
:: Opt-in VRAM pressure governor (larpcity #4310): sheds cold textures and spare
:: scratch when VRAM runs tight, then recovers. Off unless set to 1.
set "LARP_VRAM_GOVERNOR=1"
:: Diagnostic log (remove these two lines for normal play).
set "LARP_LOG=info"
if not exist "%ROOT%\logs" mkdir "%ROOT%\logs"

:: Optional: uncomment below for slightly tighter worst-case CPU frame spikes (zero visual change)
:: set "LARP_DESCRIPTOR_STRIPES=1"
:: set "LARP_COPY_MEMO=1"
:: set "LARP_TEXTURE_AT_CACHE=1"
:: set "LARP_WAIT_SPIN_US=50"

if not exist "%LARP_DATA_DIR%" mkdir "%LARP_DATA_DIR%"
cd /d "%BIN%"
"%BIN%\larp.exe" run "%GAME%\game_scarlett_master.exe" --execute --console series-x --card-budget 8900 -- -skipToIIS 1>"%ROOT%\logs\play.log" 2>&1
endlocal
