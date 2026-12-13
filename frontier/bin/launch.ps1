# Starts the game with the program in this folder, in its window, and waits for it to end. Started by
# series-x.cmd (the game sees an Xbox Series X), series-s.cmd (which passes -SeriesS) and the launcher's
# Start buttons; -Intro keeps the game's intro video.
#
# The game's folder is read from game-dir.txt (the launcher's Setup tab or configure.cmd writes it), the
# options from options.ini, the keys from bindings.ini, all in the package's folder, at each launch. The
# shader cache, the game's saves and settings, and the log stay there too: cache\, data\, logs\play.log
# (written anew at each launch).
#
# The diagnostics tools in tools\ start the game through this script too, so a tool's run has every option
# of options.ini and the launcher, as play does, plus its own:
#   -Build bench|diag   bin\larp-bench.exe (the frame line) or bin\larp-diag.exe (diagnostics) in place of
#                       bin\larp.exe, which writes no periodic lines
#   -LogName <name>     logs\<name>.log in place of logs\play.log (play.log and its two before are kept)
#   -DataRoot <folder>  the game's saves and settings from <folder>\data (a tool's copy) in place of data\;
#                       options.ini is then only read, never changed
#   -ToolEnv <file>     KEY=VALUE lines of LARP_ switches set after the options' own (the tool's)
param(
    [switch]$Intro,
    [switch]$SeriesS,
    [ValidateSet('', 'High End PC', 'XSX', 'Series S')][string]$Profile = '',
    [string]$CaptureDir,
    [int]$CaptureFrames = 30,
    [ValidateSet('release', 'bench', 'diag')][string]$Build = 'release',
    [string]$LogName = 'play',
    [string]$DataRoot = '',
    [string]$ToolEnv = '',
    # Set by the launcher's Play (which starts this with no window of its own): the file its build view
    # reads. This writes "check" at the start and "game" as the game starts; larp writes the shader build's
    # progress into it between (LARP_PRECOMPILE_PROGRESS).
    [string]$ProgressFile = '',
    [int64]$OverrideVramMb = -1
)
$ErrorActionPreference = 'Stop'
function Write-StartState([string]$what) {
    if ($ProgressFile) { try { Set-Content -LiteralPath $ProgressFile -Value "$what`t0`t0`t0`t0`t0" -Encoding ascii } catch { } }
}
Write-StartState 'check'
# One start at a time (12 Dec: two launchers' Play started the game twice; the second's logs clashed with the
# first's). Held until this script ends, i.e. through the shader build and the game; a start that finds it held
# says so and stops. An abandoned one (a start killed) is taken over.
$script:oneStart = New-Object System.Threading.Mutex($false, 'Local\larp-frontier-start')
$held = $false
try { $held = $script:oneStart.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $held = $true }
if (-not $held) {
    Write-Host 'larp frontier is already starting or running (another start holds it): this start stopped. Close the game first.'
    exit 1
}
# Linux (PowerShell 7 under linux/run.sh): larp.exe runs through Proton (umu-run), $env:LARP_LINUX_RUNNER.
$onLinux = [bool](Get-Variable IsLinux -ValueOnly -ErrorAction SilentlyContinue)
$bin = $PSScriptRoot
$here = Split-Path -Parent $bin
$exe = Join-Path $bin (@{ release = 'larp.exe'; bench = 'larp-bench.exe'; diag = 'larp-diag.exe' }[$Build])
if ($Build -eq 'release') {
    $zen5Exe = Join-Path $bin 'larp-znver5.exe'
    $cpuVariant = if ($env:LARP_CPU_VARIANT) { $env:LARP_CPU_VARIANT.Trim().ToLowerInvariant() } else { '' }
    $envIniEarly = Join-Path $here 'env.ini'
    if (Test-Path -LiteralPath $envIniEarly) {
        try {
            foreach ($line in [IO.File]::ReadAllLines($envIniEarly)) {
                $t = ($line -split '#', 2)[0].Trim()
                if ($t -match '^LARP_CPU_VARIANT\s*=\s*(.*)$') {
                    $cpuVariant = $Matches[1].Trim().ToLowerInvariant()
                }
            }
        } catch { }
    }
    if ($cpuVariant -eq 'x86-64-v3') {
        Write-Host 'CPU auto-select: LARP_CPU_VARIANT=x86-64-v3 -> using universal x86-64-v3 bin\larp.exe'
    } elseif ($cpuVariant -eq 'znver5') {
        if (Test-Path -LiteralPath $zen5Exe) {
            $exe = $zen5Exe
            Write-Host 'CPU auto-select: LARP_CPU_VARIANT=znver5 -> bin\larp-znver5.exe'
        } else {
            Write-Host 'CPU auto-select: using universal x86-64-v3 bin\larp.exe'
        }
    } elseif ((Test-Path -LiteralPath $zen5Exe) -and -not $onLinux) {
        $isZen5 = $false
        try {
            $cpuInfo = Get-CimInstance Win32_Processor -ErrorAction Stop | Select-Object -First 1
            if ($cpuInfo -and $cpuInfo.Manufacturer -eq 'AuthenticAMD' -and ($cpuInfo.Caption -match '\bFamily 26\b' -or $cpuInfo.Name -match 'Ryzen(?:\s+(?:PRO\s+)?[3579])?\s+9[0-9]{3}')) {
                $isZen5 = $true
            }
        } catch {
            $isZen5 = $false
        }
        if ($isZen5) {
            $exe = $zen5Exe
            Write-Host 'CPU auto-select: AMD Zen 5 detected -> bin\larp-znver5.exe'
        } else {
            Write-Host 'CPU auto-select: using universal x86-64-v3 bin\larp.exe'
        }
    } else {
        Write-Host 'CPU auto-select: using universal x86-64-v3 bin\larp.exe'
    }
}
if (-not (Test-Path -LiteralPath $exe)) { throw "no ${exe}: this package has no $Build build of larp (packages from 2026.12.08 on ship it)" }
# A package unpacked only in part (its .zip.001 to .005 parts not all downloaded, or an unpacker that stopped):
# the shader replacements are the folder larp cannot start without. Said plainly instead of larp.exe's error.
if (-not $env:LARP_SHADER_REPLACE -and -not (Test-Path -LiteralPath (Join-Path $bin 'shader-replace')) -and -not (Test-Path -LiteralPath (Join-Path (Split-Path -Parent $here) 'shader-replace'))) {
    throw "this install is incomplete: bin\shader-replace is missing. Download every part of the release (larp-frontier-...zip.001 to .005) and unpack them together with 7-Zip (open the .001), or use install-larp-frontier.zip, which does it for you."
}
$tool = [bool]$DataRoot
$dataRoot = if ($tool) { $DataRoot } else { $here }

$gameFile = Join-Path $here 'game-dir.txt'
if (-not (Test-Path $gameFile)) { throw 'no game-dir.txt: open launcher.cmd and choose the game folder on its Setup tab (or run configure.cmd)' }
$gameDir = (Get-Content $gameFile -TotalCount 1).Trim()
# [IO.Path]::Combine, not Join-Path: a game-dir.txt on a drive this PC does not have (removed, or copied from another
# PC) made Join-Path stop with "Cannot find drive" instead of the message below.
$title = try { [IO.Path]::Combine($gameDir, 'game_scarlett_master.exe') } catch { $gameDir }
if (-not (Test-Path -LiteralPath $title -ErrorAction SilentlyContinue)) { throw "no game at ${title}: choose the game folder again on the launcher's Setup tab" }

# options.ini: `key = value` lines, `;` starts a comment. A key left out keeps its default here.
# Each option: default, the values it takes (a regex), and what to say when it is not one of them.
$hex = '[0-9a-f]{16}'
$spec = [ordered]@{
    # 4.5's
    frame_rate      = @('menu', '^(menu|auto|30|40|60|72|90|100|120|144|165|180|240|300)$', 'menu, auto, 30, 40, 60, 72, 90, 100, 120, 144, 165, 180, 240 or 300')
    stream_budget   = @('default', '^(default|title|[1-9][0-9]{0,6})$', 'default (automatic), title or a number of MB (as 2000)')
    wave_lanes      = @('default', '^(default|32|64)$', 'default, 32 or 64')
    darner_mouse    = @('off', '^(off|on)$', 'off or on')
    input_mix       = @('off', '^(on|off)$', 'on or off')
    mouse_confine   = @('on', '^(on|off)$', 'on or off')
    vise            = @('on', '^(on|off)$', 'on or off')
    updates         = @('off', '^(auto|stable|experimental|off)$', 'off')
    vise_mods       = @('gta6-custom-radio', '^([a-z0-9-]+(,[a-z0-9-]+)*)?$', 'a list of VISE mods (the launcher''s Mods tab), as sprint-everywhere,my-mod')
    fsr_fg_version  = @('default', '^(default|3\.1|4\.0)$', 'default, 3.1 or 4.0')
    gpu_debug       = @('off', '^(off|on)$', 'off or on')
    mesh_counts     = @('default', '^(default|exact)$', 'default or exact')
    heap_first_lane = @('default', '^(default|on|off)$', 'default, on or off')
    audio_gain      = @('default', '^(default|[0-4](\.[0-9]+)?)$', 'default or a number from 0 to 4 (as 0.5)')
    audio_reverb    = @('on', '^(on|off)$', 'on or off')
    byte_views      = @('default', '^(default|off)$', 'default or off')
    shader_replace  = @('on', '^(on|off)$', 'on or off')
    pipeline_wait   = @('full', '^(full|[1-9][0-9]?)$', 'full or a number of milliseconds (as 8)')
    cpu_cores       = @('fast', '^(fast|free|title)$', 'fast, free or title')
    compile_threads = @('default', '^(default|low|medium|high|max|[1-9][0-9]?|1[0-9][0-9]|2[0-4][0-9]|25[0-6])$', 'default, max or a number from 1 to 256')
    leave_out       = @('none', "^(none|$hex(,$hex)*)$", 'none or shader hashes of 16 hex digits separated by commas')
    fg_hudless      = @('auto', '^(auto|off|on)$', 'auto, off or on')
    tiled_shadows   = @('default', '^(default|stripped|pairs|larpcity|all)$', 'default, stripped, pairs, larpcity or all')
    shadow_forms    = @('larpcity', '^(larpcity|gimzzy)$', 'larpcity or gimzzy')
    shader_loop_limit = @('default', '^(default|4096|16384|65536)$', 'default, 4096, 16384 or 65536')
    heap_nonuniform = @('default', "^(default|off|on|(default,)?$hex(,$hex)*)$", 'default, on, off or shader hashes')
    no_live_quads   = @('default', "^(default|off|all|$hex(,$hex)*)$", 'default, off, all or shader hashes')
    intel_mesh_rest = @('default', '^(default|on|off|draw)$', 'default, on, off or draw')
    amd_leave_out   = @('default', "^(default|off|on|((default|on),)?$hex(,$hex)*)$", 'default, off, on or shader hashes')
    defer_discards  = @('off', '^(off|on)$', 'off or on')
    pipeline_hold   = @('all', '^(all|drawn)$', 'all or drawn')
    vram_priority   = @('default', '^(default|on|off)$', 'default, on or off')
    fg_proxy        = @('on', '^(off|on)$', 'off or on')
    antilag2        = @('menu', '^(menu|off|on)$', 'menu, off or on')
    xess_fg         = @('off', '^(off|2|3|4)$', 'off, 2, 3 or 4')
    # this package's
    resolution      = @('default', '^(default|monitor|[1-9][0-9]{2,4}x[1-9][0-9]{2,4})$', 'default, monitor or a size as 3440x1440')
    frame_pacing    = @('cap', '^(smooth|static|cap)$', 'cap, smooth or static')
    pacing_fps      = @('auto', '^(auto|[1-9][0-9]{1,2}(\.[0-9]+)?)$', 'auto or a number of frames a second')
    aim_vignette    = @('on', '^(on|off)$', 'on or off')
    movies          = @('off', '^(off|intro|once|all)$', 'off, intro, once or all')
    lens_flare      = @('on', '^(on|off)$', 'on or off')
    letterbox       = @('auto', '^(auto|on|off)$', 'auto, on or off')
    vignette        = @('on', '^(on|off)$', 'on or off')
    screen_overlay  = @('on', '^(on|off)$', 'on or off')
    dark_edges      = @('on', '^(on|off)$', 'on or off')
    depth_of_field  = @('on', '^(on|off)$', 'on or off')
    decoders        = @('fast', '^(fast|old)$', 'fast or old')
    cpu_qos         = @('high', '^(high|system)$', 'high or system')
    nvapi_cvv       = @('off', '^(on|off)$', 'on or off')
    audio_buffer    = @('default', '^(default|40|80|120)$', 'default, 40, 80 or 120')
    rt_ultra        = @('auto', '^(off|auto|crisp|max|raw|rr)$', 'off, auto, crisp, raw, max or rr')
    rt_q3_probes    = @('32', '^(32|16|8)$', '32, 16 or 8')
    rt_experimental = @('default', '^(default|on|off)$', 'default, on or off')
    rt_boot_cycle   = @('off', '^(on|off)$', 'on or off')
    pad_hides_cursor = @('on', '^(on|off)$', 'on or off')
    ds_triggers     = @('auto', '^(auto|off)$', 'auto or off')
    ds_haptics      = @('auto', '^(auto|off)$', 'auto or off')
    ds_haptics_gain = @('20', '^(0|4|6|8|10|12|14|16|18|20|22|24)$', '8, 12, 14, 16, 18, 20, 22 or 24 (dB)')
    ds_speaker      = @('on', '^(on|off)$', 'on or off')
    ds_speaker_gain = @('0', '^(-12|-6|-3|0|3|6)$', '-12, -6, -3, 0, 3 or 6 (dB)')
    ds_police_radio = @('on', '^(on|off)$', 'on or off')
    ds_speed_limiter = @('on', '^(on|off)$', 'on or off')
    ds_full_power   = @('on', '^(on|off)$', 'on or off')
    ds_trigger_rumble = @('vibration', '^(vibration|wall)$', 'vibration or wall')
    apu_workers     = @('off', '^(on|off)$', 'on or off')
    dsp_thread      = @('off', '^(on|off)$', 'on or off')
    xma_pool        = @('off', '^(on|off)$', 'on or off')
    mfg_unlocker    = @('off', '^(on|off)$', 'on or off')
    ds_trigger_strength = @('strong', '^(strong|medium|weak|off)$', 'strong, medium, weak or off')
    ds_lightbar     = @('game', '^(game|off|red|amber|magenta|white|#?[0-9a-fA-F]{6})$', 'game, off, a colour name or RRGGBB')
    reflex2         = @('off', '^(on|off)$', 'on or off')
    # (Missing from this list until 11 Dec: the launcher's Windows HDR switch was passed over, always on.)
    hdr_auto        = @('on', '^(on|off)$', 'on or off')
    # The launcher's own (its language, the NVIDIA profile it writes): not used here, but listed, as the launcher
    # saves only the options this list names (Get-InstallOptionNames): before 11 Dec they were lost at every start.
    launcher_language = @('auto', '^(auto|en|de|fr|es|pt-BR|it|pl|tr|ru|ja|ko|zh-CN|zh-TW)$', 'auto or a language tag')
    nv_low_latency  = @('default', '^(default|0|1|2)$', 'default, 0, 1 or 2')
    nv_power        = @('default', '^(default|0x[0-9a-f]+)$', 'default or a driver value (0x...)')
    nv_shader_cache = @('default', '^(default|0x[0-9a-f]+)$', 'default or a driver value (0x...)')
    nv_smooth_motion = @('default', '^(default|0|1)$', 'default, 0 or 1')
    nv_vsync        = @('default', '^(default|0x[0-9a-f]+)$', 'default or a driver value (0x...)')
    ds_touchpad     = @('auto', '^(auto|on|map|split|off)$', 'auto, map, split or off')
    ds_pad          = @('auto', '^(auto|both|off)$', 'auto or both or off')
    ds_ps5_drive    = @('on', '^(on|off)$', 'on or off')
    ds_haptics_layers = @('on', '^(on|off)$', 'on or off')
    ds_haptics_band = @('on', '^(on|off)$', 'on or off')
    ds_lightbar_idle = @('off', '^(off|blue)$', 'off or blue')
    ds_create       = @('console', '^(console|view)$', 'console or view')
    guards          = @('on', '^(on|off)$', 'on or off')
    first_draw      = @('off', '^(on|off)$', 'on or off')
    lumasharpen     = @('off', '^(off|[0-2](\.[0-9]+)?|3)$', 'off or a strength from 0 to 3')
    vibrance        = @('off', '^(off|-?(0(\.[0-9]+)?|1))$', 'off or a number from -1 to 1')
    kept_auto_cap   = @('on', '^(on|off)$', 'on or off')
    audio_priority  = @('on', '^(on|off)$', 'on or off')
    plane_composite = @('on', '^(on|off)$', 'on or off')
    memory_saver    = @('on', '^(on|off)$', 'on or off')
    rt_narrow_barriers = @('on', '^(on|off)$', 'on or off')
    interp_f16_fix  = @('on', '^(on|off)$', 'on or off')
    dynamic_depth_bias = @('on', '^(on|off)$', 'on or off')
    dlss_unlocked   = @('auto', '^(auto|off|[A-Za-z]:\\.+|/.+)$', 'auto, off or the folder DLSS Unlocked (or DLSSG for SM86) is in')
    monitor         = @('primary', '^(primary|[1-9]|\\\\\.\\display[0-9]+)$', 'primary, a number (1, 2, ...) or a device name as \\.\DISPLAY2')
    borderless      = @('menu', '^(menu|on|off)$', 'menu, on or off')
    prompts         = @('auto', '^(auto|xbox|playstation|keys)$', 'auto, xbox, playstation or keys')
    vehicle_camera  = @('menu', '^(menu|on|auto|off)$', 'menu, on, auto or off')
    frame_cap       = @('auto', '^(auto|off|[1-9][0-9]{1,2}(\.[0-9]+)?)$', 'auto, off or a number of frames a second')
    max_refresh     = @('auto', '^(auto|[1-9][0-9]{1,3})$', 'auto or a refresh rate in Hz')
    view_distance   = @('1.00', '^[0-3](\.[0-9]{1,2})?$', 'a scale such as 1.00 (the game''s) or 1.25')
    fg_target       = @('off', '^(off|auto|[1-9][0-9]{1,3})$', 'off, auto or frames a second')
    fg_min_fps      = @('60', '^(off|[2-9][0-9]|[1-4][0-9]{2})$', 'off or frames a second (20 to 499)')
    precompile      = @('off', '^(on|off)$', 'on or off')
    streamline      = @('on', '^(on|off)$', 'on or off')
    rr_rt_blend     = @('auto', '^(auto|off|0|0\.5|0\.75|raw|bypass)$', 'auto, off, 0, 0.5 or 0.75')
    stream_pool_12g = @('default', '^(default|auto|on|off)$', 'default, auto, on or off')
    weather_fix     = @('on', '^(on|off)$', 'on or off')
    hair_tile_shadows = @('on', '^(on|off)$', 'on or off')
    aniso_16        = @('on', '^(on|off)$', 'on or off')
    compile_async   = @('on', '^(on|off)$', 'on or off')
    cull_first      = @('on', '^(on|off)$', 'on or off')
    threads_auto    = @('on', '^(on|off)$', 'on or off')
    opt_fast_heap_tables = @('on', '^(on|off)$', 'on or off')
    opt_copy_batch  = @('on', '^(on|off)$', 'on or off')
    exec_batch      = @('on', '^(on|off)$', 'on or off')
    copy_in_place   = @('on', '^(on|off)$', 'on or off')
    mesh_warm       = @('on', '^(on|off)$', 'on or off')
    defer_lists     = @('on', '^(on|off)$', 'on or off')
    host_dedupe     = @('on', '^(on|off)$', 'on or off')
    d3d12_background = @('off', '^(on|off)$', 'on or off')
    arena_keep      = @('on', '^(on|off)$', 'on or off')
    opt_view_mirror = @('on', '^(on|off)$', 'on or off')
    opt_list_reuse  = @('on', '^(on|off)$', 'on or off')
    opt_release_held = @('on', '^(on|off)$', 'on or off')
    opt_window_clip = @('on', '^(on|off)$', 'on or off')
    kept_textures   = @('default', '^(default|[1-9][0-9]{2,5})$', 'default or a number of MB (as 4096)')
    dlss_preset     = @('default', '^(default|j|k|l|m)$', 'default, j, k, l or m')
    dlss_nr         = @('off', '^(off|on)$', 'off or on')
    dlss_nr_build   = @('standard', '^(standard|fp16)$', 'standard or fp16')
    dlss_nr_intensity = @('0.09', '^(0(\.[0-9]+)?|1(\.0+)?)$', 'a number from 0 to 1')
    dlss_nr_structure = @('0.26', '^(0(\.[0-9]+)?|1(\.0+)?)$', 'a number from 0 to 1')
    dlss_nr_tone    = @('0.16', '^(0(\.[0-9]+)?|1(\.0+)?)$', 'a number from 0 to 1')
    dlss_nr_skin    = @('0.18', '^(0(\.[0-9]+)?|1(\.0+)?)$', 'a number from 0 to 1')
    dlss_nr_model   = @('c', '^(a|b|c)$', 'a, b or c')
    dlss_nr_network = @('b', '^(a|b)$', 'a or b')
    dlss_nr_automask = @('on', '^(on|off)$', 'on or off')
    hdr             = @('off', '^(off|on)$', 'off or on')
    hdr_paper_white = @('150', '^([89][0-9]|[1-4][0-9]{2}|500)$', 'a number of nits from 80 to 500')
    hdr_tonemap     = @('game', '^(renodrt|renodx|psychov|aces|dice|reinhard|game|off)$', 'game, renodrt, renodx, psychov, aces, dice, reinhard or off')
    hdr_max_nits    = @('display', '^(display|[2-9][0-9]{2}|[1-9][0-9]{3}|10000)$', 'display or a number of nits from 200 to 10000')
    card_budget     = @('default', '^(default|[1-9][0-9]{3,5})$', 'default or a number of MB (as 16384)')
    vram_limit      = @('menu', '^(menu|off|90|85|80|75|70|65|60|55|50)$', 'menu, off or a share from 50 to 90 (as 80)')
}
# Options earlier packages wrote that no longer do anything: read and passed over.
$gone = @('opt_null_skip', 'weather')
$ini = Join-Path $here 'options.ini'
# Options the game's settings file (F10) now owns: moved there once, so F10 can change them again.
. (Join-Path $bin 'gamesettings.ps1')
# The game at 60 frames a second the first time, as the launcher always ran it (its own console cap is 30),
# once: a later choice in F10 or on the In-game tab stands. Once per data folder (frame-rate-60.done), not
# only when the settings file is missing: the launcher now makes that file before the first start (the F10
# options from the template), which left the game at its console's 30 (EXP3, EXP4).
$gameIniPath = Get-GameSettingsPath $dataRoot
$fr60 = Join-Path (Split-Path -Parent $gameIniPath) 'frame-rate-60.done'
if (-not (Test-Path -LiteralPath $fr60)) {
    Invoke-WithGameSettingsLock $gameIniPath {
        if (-not (Test-Path -LiteralPath $fr60)) {
            $frRows = Read-GameSettings $gameIniPath
            $frRow = $frRows | Where-Object { $_.Key -eq 'frame_rate' } | Select-Object -First 1
            if (-not $frRow -or $frRow.Value -eq 'default') {
                Write-GameSettings $gameIniPath ([ordered]@{ frame_rate = 'unlimited' })
                Write-Host 'settings.ini: frame_rate = unlimited (F10 or the launcher''s In-game tab can cap it)'
            }
            New-Item -ItemType Directory -Force (Split-Path -Parent $gameIniPath) | Out-Null
            Set-Content -LiteralPath $fr60 -Value (Get-Date -Format 's') -Encoding ascii
        }
    }
}
# The game's own cap at auto (12 Dec, the user's: room for frame generation above 60): larp sets it to the smallest
# rate at or over the monitor's refresh at every start (larp_gpu::frame::auto_frame_rate), so a new monitor or
# LARP_MAX_REFRESH follows. Once per data folder: a cap the launcher wrote for the player (60, or EXP6's rate at or
# over the refresh: frame-rate-refresh.done) becomes auto; a rate chosen in F10 or on the In-game tab stands.
# (frame_rate uses settings.rs values directly: 30/40/60/120/240/unlimited)

# (A tool's run leaves options.ini as it is.)
if (-not $tool) { foreach ($m in Move-OptionsToGame $ini (Get-GameSettingsPath $here)) { Write-Host "options.ini: $m moved to the game's settings (data\7952987A\settings.ini, F10)" } }
# Legacy Frontier one-time migrations omitted so fresh installs keep explicit user/profile choices intact.
$opt = @{}
foreach ($k in $spec.Keys) { $opt[$k] = $spec[$k][0] }
$fromIni = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
if (Test-Path $ini) {
    foreach ($line in Get-Content $ini) {
        $t = ($line -replace '[;#].*$', '').Trim()
        if (-not $t) { continue }
        $k, $v = $t -split '=', 2 | ForEach-Object { $_.Trim().ToLowerInvariant() }
        if ($k -in $gone) { continue }
        # A line that is no option (one this version does not know, or a damaged one) is passed over with a
        # warning: it must not keep the game from starting.
        if ($null -eq $v -or -not $spec.Contains($k)) { Write-Warning "${ini}: not an option, passed over: $line"; continue }
        # A value it can't take (11 Dec: a translated launcher saved Shaders left out's "None" in its language, and
        # the game would not start at all): passed over with a warning, the option at its default.
        if ($v -notmatch $spec[$k][1]) { Write-Warning "${ini}: $k is $($spec[$k][2]), not $v; its default ($($spec[$k][0])) is used"; continue }
        $opt[$k] = $v
        [void]$fromIni.Add($k)
    }
}

function Read-PresetSnapshot([string]$file) {
    $bytes = [IO.File]::ReadAllBytes($file)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = -join ($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('X2') }) } finally { $sha.Dispose() }
    $reader = New-Object IO.StreamReader((New-Object IO.MemoryStream(, $bytes)), [Text.Encoding]::UTF8, $true)
    try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
    [pscustomobject]@{ Hash = $hash; Lines = @($text -split '\r\n|\r|\n') }
}

if ($Profile) {
    $presetRoot = Join-Path (Join-Path $bin 'presets') 'launcher'
    $profFile = Join-Path $presetRoot "$Profile.ini"
    if (Test-Path -LiteralPath $profFile) {
        $bundledPresets = @('Default', 'High End PC', 'XSX', 'Series S')
        $profileOwned = @('resolution', 'stream_budget', 'kept_textures', 'rt_experimental', 'rr_rt_blend', 'stream_pool_12g')
        $presetLauncherKeys = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        if (-not $tool) { foreach ($po in $profileOwned) { [void]$presetLauncherKeys.Add($po) } }
        $presetGameKeys = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $launcherValues = @{}
        $bundledCount = 0
        $profSnap = $null
        foreach ($bn in $bundledPresets) {
            $pf = Join-Path $presetRoot "$bn.ini"
            if (-not (Test-Path -LiteralPath $pf)) { continue }
            $bundledCount++
            $snap = Read-PresetSnapshot $pf
            if ($bn -eq $Profile) { $profSnap = $snap }
            $seenInFile = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach ($l in $snap.Lines) {
                $t = ($l -replace '^\s*;.*$', '').Trim()
                if ($t -notmatch '^([A-Za-z0-9_.*]+)\s*=\s*(.*?)\s*$') { continue }
                $k = $Matches[1]; $lv = $Matches[2].ToLowerInvariant()
                if ($k -eq 'launcher.*' -or $k -eq 'game.*' -or $k -like 'bindings.*' -or $k -eq 'launcher._console') { continue }
                if ($k -like 'launcher.*') {
                    $lk = $k.Substring(9)
                    [void]$presetLauncherKeys.Add($lk)
                    if (-not $launcherValues.ContainsKey($lk)) { $launcherValues[$lk] = [System.Collections.Generic.List[string]]::new() }
                    if ($seenInFile.Add($lk)) { $launcherValues[$lk].Add($lv) } else { $launcherValues[$lk][$launcherValues[$lk].Count - 1] = $lv }
                }
                else { [void]$presetGameKeys.Add($k) }
            }
        }
        if (-not $profSnap) { $profSnap = Read-PresetSnapshot $profFile }
        $userKept = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($lk in $launcherValues.Keys) {
            $vals = $launcherValues[$lk]
            if (-not $tool -and $lk -notin $profileOwned -and $fromIni.Contains($lk) -and $bundledCount -ge 2 -and $vals.Count -eq $bundledCount -and @($vals | Select-Object -Unique).Count -eq 1) { [void]$userKept.Add($lk) }
        }
        $tmplDefaults = @{}
        foreach ($tr in (Read-GameSettingsFile (Get-GameSettingsTemplate))) { $tmplDefaults[$tr.Key] = $tr.Value }
        $profGame = [ordered]@{}
        foreach ($gk in $presetGameKeys) {
            if ($tmplDefaults.ContainsKey($gk)) { $profGame[$gk] = $tmplDefaults[$gk] }
        }
        foreach ($ok in $presetLauncherKeys) {
            if ($userKept.Contains($ok)) { continue }
            if ($opt.Contains($ok) -and $spec.Contains($ok)) { $opt[$ok] = $spec[$ok][0] }
        }
        $profResolution = $null
        foreach ($pline in $profSnap.Lines) {
            $pt = ($pline -replace '^\s*;.*$', '').Trim()
            if ($pt -notmatch '^([A-Za-z0-9_.*]+)\s*=\s*(.*?)\s*$') { continue }
            $pk = $Matches[1]; $pv = $Matches[2]
            if ($pk -eq 'launcher.*' -or $pk -eq 'game.*' -or $pk -like 'bindings.*') { continue }
            if ($pk -eq 'launcher._console') {
                if ($pv -eq 's') { $SeriesS = $true } else { $SeriesS = $false }
            } elseif ($pk -like 'launcher.*') {
                $ok = $pk.Substring(9)
                if ($opt.Contains($ok) -and -not $userKept.Contains($ok)) { $opt[$ok] = $pv }
                if ($ok -eq 'resolution') { $profResolution = $pv }
            } else {
                $profGame[$pk] = $pv
            }
        }
        foreach ($ok in $userKept) { if ($opt[$ok] -ne $launcherValues[$ok][0]) { Write-Host "options.ini: $ok = $($opt[$ok]) kept over the profile's $($launcherValues[$ok][0])" } }
        $profStamp = Join-Path (Split-Path -Parent $gameIniPath) 'profile-applied.txt'
        $profMark = "$Profile`t$($profSnap.Hash)"
        $profFileMark = "$Profile $($profSnap.Hash)"
        if ($profGame.Count -gt 0 -and $tool) {
            Write-GameSettings $gameIniPath $profGame
            Write-Host "Profile game settings: $Profile rows applied to settings.ini (F10)"
        } elseif ($profGame.Count -gt 0) {
            $profState = @{ Kept = $false; Saved = $false }
            try {
                Invoke-WithGameSettingsLock $gameIniPath {
                    try {
                        if ((Test-Path -LiteralPath $gameIniPath) -and (Test-Path -LiteralPath $profStamp)) {
                            try {
                                $profHad = ([string](Get-Content -LiteralPath $profStamp -TotalCount 1)).Trim()
                                $profState.Kept = ($profHad -eq $profMark) -and ((Get-ProfileMarker $gameIniPath) -eq $profFileMark)
                            } catch { $profState.Kept = $false }
                        }
                        if ($profState.Kept) {
                            if ($profResolution -and $profResolution -ne 'monitor' -and $opt['resolution'] -eq $profResolution) { $opt['resolution'] = 'default' }
                            Write-Host "Profile game settings: $Profile rows already applied, F10 changes stand"
                        } else {
                            Write-GameSettings $gameIniPath $profGame -ProfileMarker $profFileMark
                            $profState.Saved = $true
                            Write-Host "Profile game settings: $Profile rows applied to settings.ini (F10)"
                            Set-Content -LiteralPath $profStamp -Value $profMark -Encoding ascii
                        }
                    } catch {
                        if ($profState.Saved -and (Test-Path -LiteralPath $profStamp -PathType Leaf)) { Remove-Item -LiteralPath $profStamp -Force -ErrorAction SilentlyContinue }
                        throw
                    }
                }
            } catch {
                if ($profState.Saved) { Write-Warning "profile marker not saved ($($_.Exception.Message)); the next start applies the profile's rows again" }
                else {
                    Write-Warning "profile rows not saved to settings.ini ($($_.Exception.Message)); the game starts with its current settings and the next start tries again"
                    if ($profResolution -and $profResolution -ne 'monitor' -and $opt['resolution'] -eq $profResolution) { $opt['resolution'] = 'default' }
                }
            }
        }
        Write-Host "Profile selected: $Profile (console: $(if ($SeriesS) { 'series-s' } else { 'series-x' }))"
    }
}
if (-not $tool -and -not $Profile) {
    $balancedDone = Join-Path (Split-Path -Parent $gameIniPath) 'upscaler-balanced.done'
    if (-not (Test-Path -LiteralPath $balancedDone)) {
        try {
            Invoke-WithGameSettingsLock $gameIniPath {
                if (Test-Path -LiteralPath $balancedDone) { return }
                $seedRows = Read-GameSettings $gameIniPath
                $umChosen = 0
                if (Test-Path -LiteralPath $gameIniPath) {
                    foreach ($l in [IO.File]::ReadAllLines($gameIniPath)) {
                        if ($l -match '^\s*upscaler_mode\s*=(.*)$') {
                            $umValue = ($Matches[1] -replace '[;#].*$', '').Trim().ToLowerInvariant()
                            if ($umValue -and $umValue -ne 'default') { $umChosen++ }
                        }
                    }
                }
                if ($umChosen -eq 0) {
                    $seed = [ordered]@{ upscaler_mode = 'balanced' }
                    $frRowNow = $seedRows | Where-Object { $_.Key -eq 'frame_rate' } | Select-Object -First 1
                    $seed['frame_rate'] = if ($frRowNow) { $frRowNow.Value } else { 'default' }
                    Write-GameSettings $gameIniPath $seed
                    Write-Host 'settings.ini: upscaler_mode = balanced (F10 or the launcher''s In-game tab can change it)'
                }
                New-Item -ItemType Directory -Force (Split-Path -Parent $balancedDone) | Out-Null
                Set-Content -LiteralPath $balancedDone -Value (Get-Date -Format 's') -Encoding ascii
            }
        } catch { Write-Warning "upscaler_mode not seeded ($($_.Exception.Message)); the next start tries again" }
    }
}

# Intel XeSS frame generation: Intel's own SDK release, fetched once into bin\xess when xess_fg asks for it
# (pinned and checked against its SHA-256) where the package has no bin\xess (release packages ship it). Only
# its two DLLs and the licence.
$XessUrl = 'https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip'
$XessSha = '88B8A373F30E33F3558A77A93E634F11B8132FC3047EA1A8EDEEAD32B8471990'
function Get-Xess {
    $dir = Join-Path $bin 'xess'
    if ((Test-Path (Join-Path $dir 'libxess_fg.dll')) -and (Test-Path (Join-Path $dir 'libxell.dll'))) { return $true }
    $tmp = Join-Path $env:TEMP "larp-xess-$(Get-Random)"
    try {
        New-Item -ItemType Directory -Force $tmp, $dir | Out-Null
        $zip = Join-Path $tmp 'xess.zip'
        Write-Host "Intel XeSS: downloading Intel's SDK once (77 MB) from github.com/intel/xess ..."
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest $XessUrl -OutFile $zip -UseBasicParsing -TimeoutSec 900
        if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $XessSha) { throw 'the download is not Intel''s file (hash mismatch)' }
        Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $tmp 'x')
        foreach ($f in 'libxess_fg.dll', 'libxell.dll') { Copy-Item -LiteralPath (Join-Path $tmp "x\bin\$f") $dir -Force }
        Copy-Item -LiteralPath (Join-Path $tmp 'x\LICENSE.txt') (Join-Path $dir 'LICENSE-XeSS.txt') -Force
        $true
    } catch {
        Write-Host "Intel XeSS: not downloaded ($($_.Exception.Message)); this run uses the frame generation of F10."
        $false
    } finally { if (Test-Path -LiteralPath $tmp) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue } }
}
$xess = $opt['xess_fg'] -ne 'off' -and (Get-Xess)

# The output size. "monitor": the primary monitor's own size, in real pixels (not scaled by Windows' text size).
$resolution = $opt['resolution']
if ($resolution -eq 'monitor' -and $onLinux) {
    # linux/run.sh measures the screen (xrandr / wlr-randr) into LARP_LINUX_SCREEN.
    $resolution = if ($env:LARP_LINUX_SCREEN -match '^\d+x\d+$') { $env:LARP_LINUX_SCREEN } else { 'default' }
    Write-Host "resolution: $resolution (the screen, as linux/run.sh measured it)"
} elseif ($resolution -eq 'monitor') {
    try {
        Add-Type -Namespace LarpLaunch -Name Dpi -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();'
        [void][LarpLaunch.Dpi]::SetProcessDPIAware()
        Add-Type -AssemblyName System.Windows.Forms
        # The monitor chosen in the launcher (Display tab), else the primary one.
        $screen = [System.Windows.Forms.Screen]::PrimaryScreen
        $all = [System.Windows.Forms.Screen]::AllScreens
        if ($opt['monitor'] -match '^[1-9]$' -and [int]$opt['monitor'] -le $all.Count) { $screen = $all[[int]$opt['monitor'] - 1] }
        elseif ($opt['monitor'] -ne 'primary') { $found = $all | Where-Object { $_.DeviceName -ieq $opt['monitor'] } | Select-Object -First 1; if ($found) { $screen = $found } }
        $b = $screen.Bounds
        $resolution = "$($b.Width)x$($b.Height)"
        Write-Host "resolution: $resolution, the monitor's own (launcher: Output resolution from = This monitor); it replaces the size chosen in F10 or the launcher at every start"
    } catch { $resolution = 'default' }
}
# The title's own sizes; any other (ultrawide, 16:10) is listed in place of one of its modes, as a Series X only.
$listed = @('3840x2160', '2560x1440', '1920x1080', '1664x936', '1280x720')
if ($resolution -ne 'default' -and $resolution -notin $listed) {
    if ($SeriesS) {
        Write-Host "resolution: $resolution needs the Xbox Series X (series-x.cmd); this run keeps the game's setting"
        $resolution = 'default'
    } else {
        $w, $h = $resolution -split 'x' | ForEach-Object { [double]$_ }
        Write-Host ("resolution: {0} ({1:N2}:1); the interface stays 16:9 in the middle" -f $resolution, ($w / $h))
    }
}

# Only these switches: none taken over from the shell this is started in. The diagnostics build's own
# (timing-run.cmd: the timing, device-removed data and the shader names file) are kept for it.
$keptForDiag = @{}
if ($Build -eq 'diag') {
    # (and the pass recorder's: record-run.cmd)
    # (LARP_RT_SUN_ABOVE_LOW: the launcher's denoiser recording lets the ray-traced sun shadows above Low.)
    $names = @('LARP_GPU_TIMING', 'LARP_GPU_TIMING_TOP', 'LARP_D3D12_DRED', 'LARP_SHADER_NAMES', 'LARP_RT_SUN_ABOVE_LOW', 'LARP_RT_LOCAL_SHADOWS_ABOVE_RETAIL', 'LARP_SOFT_SHADOWS_ABOVE_LOW', 'LARP_CAPTURE', 'LARP_DUMP_TARGETS', 'LARP_CAPTURE_FRAMES') + @(Get-ChildItem env:LARP_RECORD* | ForEach-Object Name)
    foreach ($k in $names) {
        $v = [Environment]::GetEnvironmentVariable($k)
        if ($v) { $keptForDiag[$k] = $v }
    }
}
Get-ChildItem env:LARP_* | ForEach-Object { Remove-Item "env:$($_.Name)" }
foreach ($k in $keptForDiag.Keys) { Set-Item -LiteralPath "env:$k" -Value $keptForDiag[$k]; Write-Host "diagnostics: $k = $($keptForDiag[$k]) (from the shell)" }
# The shader cache: this install's own, or for an Experimental build with the Release Candidate install's
# shader translator that install's (tracks.ps1), so the shaders are built once for both.
$env:LARP_CACHE_DIR = Join-Path $here 'cache-epoch3-w33-frontier'
if (Test-Path -LiteralPath (Join-Path $bin 'tracks.ps1')) {
    try {
        . (Join-Path $bin 'tracks.ps1')
        $cacheDir, $cacheWhy = Get-SharedCache $here
        $env:LARP_CACHE_DIR = $cacheDir
        Write-Host "shader cache: $cacheWhy"
        # Pipeline lists asked for once (cache\pipelines\seed-from.txt: another install's cache\pipelines folder):
        # its creations of earlier runs taken over where this one has fewer (Copy-PipelineLists), then forgotten.
        $seed = Join-Path $cacheDir 'pipelines\seed-from.txt'
        if (Test-Path -LiteralPath $seed) {
            $from = (Get-Content -LiteralPath $seed -TotalCount 1).Trim()
            if ($from -and (Test-Path -LiteralPath $from)) { foreach ($l in @(Copy-PipelineLists $from (Join-Path $cacheDir 'pipelines'))) { Write-Host $l } }
            Remove-Item -LiteralPath $seed -Force -ErrorAction SilentlyContinue
        }
    } catch { Write-Host "shader cache: its own (tracks not read: $($_.Exception.Message))" }
}
$env:LARP_DATA_DIR = Join-Path $dataRoot 'data'
$env:LARP_DLSS_PATH = Join-Path $bin 'dlss'
$env:LARP_FSR_PATH = Join-Path $bin 'fsr'
$env:LARP_SDL_PATH = $bin
if (-not $env:LARP_SHADER_REPLACE) {
    $srBin = Join-Path $bin 'shader-replace'
    if (Test-Path -LiteralPath $srBin) { $env:LARP_SHADER_REPLACE = $srBin }
}
$tuneJson = Join-Path $bin 'shader_tune_table.json'
if (Test-Path -LiteralPath $tuneJson) { $env:LARP_SHADER_TUNE_JSON = $tuneJson }
$slDir = Join-Path $bin 'streamline'
if (Test-Path -LiteralPath $slDir) { $env:LARP_STREAMLINE_DIR = $slDir }

# Verified Epoch-3 Wave 3.3 CPU, GPU, shader, and zero-stutter driving defaults
# (LARP_RT_OWN_COMPACTION is pinned to '0' across all VRAM sizes on Wave 3.3 binaries.
#  LARP_GFX_UNIFIED_ROOT, LARP_GFX_STATIC_SAMPLER_ROOT, and LARP_GFX_ULDC_S3 remain at their engine ON defaults.
#  LARP_SMT_POLICY defaults to prio and LARP_HEAPFEED_FAST_COPY defaults to 0 in the engine.)
$env:LARP_DXCACHE_WS_TRIM = 'once'
$env:LARP_DXCACHE_MAX_AGE_S = '95'
$env:LARP_REPLACE_SIG_GUARD = '1'
$env:LARP_CS_S23_SINGLE_BANK = '1'
$env:LARP_CS_SINGLE_ROOT = '1'
$env:LARP_PROMO_FAST_USE_AT = '1'
$env:LARP_DESC_READ_YIELD = '1'
$env:LARP_TTAS_SPIN_CAP = '1024'
$env:LARP_FLM3 = '1'
$env:LARP_SHADER_D2 = '1'
$env:LARP_W32_PRESSURE_HOIST = '1'
$env:LARP_RT_OWN_COMPACTION = '0'
$env:LARP_SWAPCHAIN_BUFFERS = '3'
$env:LARP_HELD_LATELY_64 = '1'
$env:LARP_SINGLE_READ_STAND = '1'
$env:LARP_XMA_SIMD = '1'
$env:LARP_SUBRENDER_WORKERS = '8'
$env:LARP_INPLACE = '0'
$env:LARP_HEAP_AHEAD = '0'
$env:LARP_RECOMP = '0'

# Frontier visual stack defaults (DLSS reactive opt-in off, 16x AF, auto mip bias, weather & hair shadows on)
$env:LARP_DLSS_REACTIVE = '0'
$env:LARP_ANISO_16 = $(if ($opt['aniso_16'] -eq 'off') { '0' } else { '1' })
$env:LARP_WEATHER_FIX = $(if ($opt['weather_fix'] -eq 'off') { '0' } else { '1' })
$env:LARP_HAIR_TILE_SHADOWS = $(if ($opt['hair_tile_shadows'] -eq 'off') { '0' } else { '1' })
$env:LARP_TEXTURE_BIAS = 'auto'

# VISE 0.3.1 drop-in mod menu (bin\mods\vise_loader.dll -> bin\vise\vise_core.dll; F4 or Insert in-game).
# Disable via `vise = off` in options.ini or `LARP_VISE = 0` in env.ini.
$env:LARP_VISE = if ($opt['vise'] -eq 'off') { '0' } else { '1' }

# Streaming pool 12G: fails closed ('0') when VRAM is undetected (0 MB) or <11000 MB (<=8-10 GB cards)
# or Series S; '1' only when detected VRAM >= 11000 MB or explicitly 'on'.
function Resolve-StreamPool12G([bool]$isSeriesS, [string]$setting, [int64]$vramMb) {
    if ($isSeriesS -or $setting -eq 'off') { return '0' }
    if ($setting -eq 'on') { return '1' }
    if ($vramMb -ge 11000) { return '1' }
    return '0'
}
$gpuVramMb = 0
if ($OverrideVramMb -ge 0) {
    $gpuVramMb = $OverrideVramMb
} else {
    try {
        foreach ($k in @(Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}' -ErrorAction SilentlyContinue)) {
            $gp = Get-ItemProperty -LiteralPath $k.PSPath -ErrorAction SilentlyContinue
            if ($gp -and $gp.'HardwareInformation.qwMemorySize') {
                $gpuVramMb = [math]::Max($gpuVramMb, [int64]($gp.'HardwareInformation.qwMemorySize' / 1MB))
            }
        }
    } catch { }
}
$env:LARP_STREAM_POOL_12G = Resolve-StreamPool12G ([bool]$SeriesS) $opt['stream_pool_12g'] $gpuVramMb
if ($opt['wave_lanes'] -ne 'default') { $env:LARP_HOST_MAX_WAVE = $opt['wave_lanes'] }
# Keyboard/mouse controls are read directly by the engine from controls.ini.
if ($opt['gpu_debug'] -eq 'on') { $env:LARP_D3D12_DRED = '1' }
if ($opt['pipeline_wait'] -ne 'full') { $env:LARP_PIPELINE_WAIT_MS = $opt['pipeline_wait'] }
if ($opt['cpu_cores'] -ne 'fast') { $env:LARP_CORES = $opt['cpu_cores'] }
if ($opt['compile_threads'] -ne 'default') { $env:LARP_PRELOAD_THREADS = $opt['compile_threads'] }
if ($opt['leave_out'] -ne 'none') { $env:LARP_LEAVE_OUT = $opt['leave_out'] }
if ($opt['shader_loop_limit'] -ne 'default') { $env:LARP_SHADER_LOOP_LIMIT = $opt['shader_loop_limit'] }
if ($opt['tiled_shadows'] -ne 'default') { $env:LARP_TILED_SHADOWS = $opt['tiled_shadows'] }
# A/B: GIMZZY's V4.5.1 forms of the replacement shaders (his shadow tracers: hair), a whole set of its own.
if ($opt['shadow_forms'] -eq 'gimzzy' -and -not $env:LARP_SHADER_REPLACE) {
    $gzSet = Join-Path $PSScriptRoot 'shader-replace-gimzzy'
    if (Test-Path -LiteralPath $gzSet) { $env:LARP_SHADER_REPLACE = $gzSet } else { Write-Warning "shadow_forms = gimzzy: no $gzSet; the usual set is used" }
}
if ($opt['fg_hudless'] -eq 'off') { $env:LARP_FG_HUDLESS = '0' } elseif ($opt['fg_hudless'] -eq 'on') { $env:LARP_FG_HUDLESS = '1' }
if ($opt['amd_leave_out'] -ne 'default') { $env:LARP_AMD_LEAVE_OUT = $opt['amd_leave_out'] }
if ($xess) { $env:LARP_XESS_FG = $opt['xess_fg']; $env:LARP_XESS_PATH = Join-Path $bin 'xess' }
if ($opt['heap_first_lane'] -eq 'on') { $env:LARP_HEAP_FIRST_LANE = '1' }
if ($opt['heap_first_lane'] -eq 'off') { $env:LARP_HEAP_FIRST_LANE = '0' }
if ($opt['byte_views'] -eq 'off') { $env:LARP_BYTE_VIEWS = '0' }
# off: an empty folder of replacements (larp has no off of its own: a folder that is not there stops the start).
if ($opt['shader_replace'] -eq 'off') {
    $none = Join-Path $bin 'shader-replace-none'
    New-Item -ItemType Directory -Force $none | Out-Null
    $env:LARP_SHADER_REPLACE = $none
}
# A size the game's settings list is set there (F10); only the monitor's own size, when it is not one, is fixed here.
if ($resolution -ne 'default') {
    if ($resolution -in $GameSizes) { Write-GameSettings (Get-GameSettingsPath $dataRoot) ([ordered]@{ resolution = $resolution }) }
    else { $env:LARP_RESOLUTION = $resolution }
}
if ($opt['prompts'] -ne 'auto') { $env:LARP_PROMPTS = $opt['prompts'] }
# The most the screen is given (below the monitor's refresh), and DLSS frame generation's dynamic target.
# View distance: the world's object detail distance scale (1.00 the game's); F10's Object detail distance overrides it.
$env:LARP_LOD_SCALE_DEFAULT = $opt['view_distance']
# Movie skip switches (C-GDev Bink skip).
switch ($opt['movies']) {
    'intro' { $env:LARP_SKIP_INTRO = '1' }
    'once' { $env:LARP_SKIP_BINK = '1' }
    'all' { $env:LARP_SKIP_BINK = 'all' }
}
if ($opt['decoders'] -eq 'old') { $env:LARP_INFLATE = 'zlib' }
# bandaid: NVAPI's CPU-visible card memory where D3D12 has no GPU upload heaps (RTX 20, Windows 10).
if ($opt['nvapi_cvv'] -eq 'on') { $env:LARP_CVV = '1' }
# RT Ultra (sov87 larp-rt-ultra 2.0): auto (Crisp), crisp, max, raw, rr, or off.
$env:LARP_RT_ULTRA = $opt['rt_ultra']
$env:LARP_RT_Q3_PROBES = $opt['rt_q3_probes']
# Experimental RT (Q2+ / full-res Q3): default lets rtultra.rs auto-enable on >8 GB NVIDIA and stay OFF on <=8 GB.
$env:LARP_RT_EXPERIMENTAL = $(if ($SeriesS -and $opt['rt_experimental'] -eq 'default') { 'off' } else { $opt['rt_experimental'] })

# DLSS Ray Reconstruction denoiser bypass + SpecularHitDistance ONLY when effective upscaler is dlss-rr.
$curUpscaler = ''
try {
    $uRow = (Read-GameSettings $gameIniPath) | Where-Object { $_.Key -eq 'upscaler' } | Select-Object -First 1
    if ($uRow) { $curUpscaler = $uRow.Value.Trim().ToLowerInvariant() }
} catch { }
if ($curUpscaler -eq 'dlss-rr') {
    $env:LARP_RR_HIT_DISTANCE = '1'
    if ($opt['rr_rt_blend'] -eq 'auto') {
        $env:LARP_RR_RT_BLEND = '0'
    } elseif ($opt['rr_rt_blend'] -ne 'off') {
        $env:LARP_RR_RT_BLEND = $opt['rr_rt_blend']
    }
}
# Mirror frame_rate into LARP_FRAME_RATE so larp_gpu::frame arms its startup override against the title's 60 FPS SetFrameIntervalX(16667) calls.
if (-not $env:LARP_FRAME_RATE) {
    $curFrameRate = ''
    if ($opt['frame_rate'] -and $opt['frame_rate'] -notin @('menu', 'auto', 'default')) {
        $curFrameRate = $opt['frame_rate']
    } else {
        try {
            $frNow = (Read-GameSettings $gameIniPath) | Where-Object { $_.Key -eq 'frame_rate' } | Select-Object -First 1
            if ($frNow) { $curFrameRate = $frNow.Value.Trim().ToLowerInvariant() }
        } catch { }
    }
    if (-not $curFrameRate -or $curFrameRate -in @('default', 'menu', 'auto')) { $curFrameRate = 'unlimited' }
    $env:LARP_FRAME_RATE = $curFrameRate
}
# Screen surfaces kept in video memory first (WDDM priorities; default: cards over 12 GB, crates\larp-gpu\src\residency.rs).
if ($opt['vram_priority'] -ne 'default' -and -not $env:LARP_RESIDENCY_PRIORITY) { $env:LARP_RESIDENCY_PRIORITY = $(if ($opt['vram_priority'] -eq 'on') { '1' } else { '0' }) }
# PS5 DualSense controller options supported by this engine.
if ($opt['ds_triggers'] -eq 'off') { $env:LARP_DS_TRIGGERS = '0' }
if ($opt['ds_haptics'] -eq 'off') { $env:LARP_DS_HAPTICS = '0' }
if ($opt['ds_haptics_gain'] -ne '20') { $env:LARP_HAPTICS_GAIN_DB = $opt['ds_haptics_gain'] }
if ($opt['ds_trigger_rumble'] -eq 'wall') { $env:LARP_DS_TRIGGER_RUMBLE = 'wall' }
if ($opt['ds_lightbar'] -ne 'game') { $env:LARP_DS_LIGHTBAR = $opt['ds_lightbar'] }
# Streamline Frame Generation backend (LARP_FG_BACKEND=streamline + LARP_STREAMLINE_DIR).
if ($opt['streamline'] -ne 'off' -and -not $xess) {
    $env:LARP_FG_BACKEND = 'streamline'
}
if ($opt['cull_first'] -eq 'off') { $env:LARP_CULL_FIRST = '0' }
if ($opt['opt_fast_heap_tables'] -eq 'off') { $env:LARP_FAST_HEAP_TABLES = '0' }
if ($opt['opt_copy_batch'] -eq 'off') { $env:LARP_OPT_COPY_BATCH = '0' }
# From bandaid (dasidk/bandaid): submissions batched, the heap feed's copies read in place, mesh pipelines warmed.
# From bandaid: the game's list calls written down on its threads and translated by larp's own (LARP_DEFER),
# replayed with the state's lock held over runs (LARP_REPLAY=lean).
# From bandaid: the runtime's background shader recompiles off, and up to 256 MB of the arena's freed pages kept.
# From bandaid: viewports, scissors, targets and the like not sent again when the card's list has them.
if ($opt['opt_view_mirror'] -eq 'off') { $env:LARP_OPT_VIEW_MIRROR = '0' }
if ($opt['opt_list_reuse'] -eq 'off') { $env:LARP_OPT_LIST_REUSE = '0' }
if ($opt['opt_release_held'] -eq 'off') { $env:LARP_OPT_RELEASE_HELD = '0' }
if ($opt['kept_textures'] -ne 'default') { $env:LARP_KEPT_MIPS_MB = $opt['kept_textures'] }
if ($opt['dlss_preset'] -ne 'default') { $env:LARP_DLSS_PRESET = $opt['dlss_preset'] }
# F11 in play: a screenshot (in HDR a .jxr and an SDR .png) in the install's screenshots folder.
$env:LARP_SCREENSHOTS = Join-Path $here 'screenshots'
# HDR10: the game's HDR mode and its HDR menu show only with it (Windows' HDR must be on too).
if ($opt['hdr'] -eq 'on') {
    $env:LARP_HDR = '1'
    # Windows HDR switched on for the game and off after it (larp-gpu hdrauto), unless asked not to.
    if ($opt['hdr_auto'] -eq 'off') { $env:LARP_HDR_AUTO = '0' }
    $env:LARP_HDR_PAPER_WHITE = $opt['hdr_paper_white']
    if ($opt['hdr_max_nits'] -ne 'display') { $env:LARP_HDR_MAX_NITS = $opt['hdr_max_nits'] }
    # Tone mapping before the HUD (hdr-larp, native; crate larp-gpu tonemap): RenoDRT unless chosen.
    $env:LARP_HDR_TONEMAP = $opt['hdr_tonemap']
    # F11 in play: HDR screenshots for the launcher's HDR calibration (larp-gpu hdrshot.rs).
    $env:LARP_HDR_SHOTS = Join-Path $here 'hdrcalibration'
}
# DLSS 5 neural rendering: the model the launcher's Setup tab put in bin\dlssnr\<build>, copied to the
# model folder (bin\dlss) where NGX looks; a .rar there is unpacked with Windows' tar first.
# (DLSS 5 Neural Rendering not enabled in this build)

# A tool's own switches, after the options' (they win).
if ($ToolEnv) {
    foreach ($line in Get-Content -LiteralPath $ToolEnv) {
        if ($line -match '^\s*(LARP_[A-Z0-9_]+)\s*=(.*)$') { Set-Item "env:$($Matches[1])" $Matches[2].Trim() }
    }
}

$logs = Join-Path $here 'logs'
New-Item -ItemType Directory -Force $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR, $logs | Out-Null
$log = Join-Path $logs "$LogName.log"
# The two runs before this one are kept: play-1.log (the last) and play-2.log. A tool's log is written anew.
if ($LogName -ne 'play') { foreach ($f in $log, "$log.err") { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } } }
elseif (Test-Path -LiteralPath $log) {
    $one = Join-Path $logs 'play-1.log'
    if (Test-Path -LiteralPath $one) { Move-Item -LiteralPath $one (Join-Path $logs 'play-2.log') -Force }
    Move-Item -LiteralPath $log $one -Force
}

# logs\system.log: the hardware and Windows of this PC, for bug reports (no user or machine names).
if ($onLinux) {
    try {
        $sys = @(
            "graphics: " + ((& lspci 2>$null | Select-String -Pattern 'VGA|3D|Display') -join '; ')
            "cpu:      " + ((Get-Content /proc/cpuinfo | Select-String -Pattern '^model name' | Select-Object -First 1) -replace '^model name\s*:\s*', '')
            "linux:    " + (& uname -sr) + ", runner $env:LARP_LINUX_RUNNER, Proton $env:PROTONPATH"
            "console:  Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
            "options:  " + (($opt.Keys | Sort-Object | ForEach-Object { "$_=$($opt[$_])" }) -join ' ')
        )
        Set-Content -Path (Join-Path $logs 'system.log') -Value $sys -Encoding utf8
    } catch { }
} else { try {
    $gpu = Get-CimInstance Win32_VideoController | Where-Object { $_.Name -notmatch 'Basic|Virtual|Remote' }
    $cpu = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name
    $os = Get-CimInstance Win32_OperatingSystem
    $sys = @(
        "graphics: " + (($gpu | ForEach-Object { "$($_.Name) (driver $($_.DriverVersion))" }) -join '; ')
        "cpu:      $cpu"
        ("ram:      {0:N1} GB, commit limit (RAM + page file) {1:N1} GB" -f ($os.TotalVisibleMemorySize / 1MB), ($os.TotalVirtualMemorySize / 1MB))
        "windows:  $($os.Caption) $($os.Version) (build $($os.BuildNumber))"
        "console:  Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
        "build:    $(Split-Path -Leaf $exe)"
        "options:  " + (($opt.Keys | Sort-Object | ForEach-Object { "$_=$($opt[$_])" }) -join ' ')
    )
    Set-Content -Path (Join-Path $logs 'system.log') -Value $sys -Encoding utf8
} catch { } }
Set-Location $here

# The timing run (the diagnostics build with LARP_GPU_TIMING, timing-run.cmd): each list is timed only on the
# path that sends a submission's lists one at a time, so the paths that send them otherwise are left out for it:
# sent as prepared, batched, deferred. (Their speed is not what a timing run measures.)
if ($Build -eq 'diag' -and $env:LARP_GPU_TIMING) {
    Remove-Item env:LARP_EXEC_BATCH, env:LARP_EXEC_HELP -ErrorAction SilentlyContinue
    Write-Host 'timing run: lists sent one at a time'
}
# env.ini (the launcher's Diagnostics tab): NAME = value lines set last, so one there wins over the
# options above; an empty value takes the variable away. For tests and switches from a changelog.
$envIni = Join-Path $here 'env.ini'
if (Test-Path -LiteralPath $envIni) {
    $n = 0
    foreach ($line in [IO.File]::ReadAllLines($envIni)) {
        $n++
        $t = ($line -split '#', 2)[0].Trim()
        if (-not $t) { continue }
        if ($t -notmatch '^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(.*)$') { Write-Host "env.ini line ${n}: not NAME = value, passed over: $t"; continue }
        $name = $Matches[1]; $value = $Matches[2].Trim()
        if ($value) { Set-Item -LiteralPath "env:$name" -Value $value; Write-Host "env.ini: $name = $value" }
        else { Remove-Item -LiteralPath "env:$name" -ErrorAction SilentlyContinue; Write-Host "env.ini: $name taken away" }
    }
}


# capture-shadows.cmd (bin\shadow-capture.ps1): pictures of what reaches the screen saved into
# $CaptureDir, a run of $CaptureFrames frames in a row each time a file named `now` appears there.
if ($CaptureDir) {
    New-Item -ItemType Directory -Force $CaptureDir | Out-Null
    $env:LARP_CAPTURE = $CaptureDir
    $env:LARP_CAPTURE_FRAMES = [string]$CaptureFrames
    Write-Host "capture: F12 saves $CaptureFrames frames in a row into $CaptureDir"
}

# Pipelines earlier runs made, compiled before play into the caches the game loads (only when the
# translator, the cache folder or the list changed since the last precompile). Same switches as the
# game, so it fills the cache the game reads; Streamline is not needed for it.
# (Epoch-3 builds pipelines on demand with disk caching; precompile subcommand omitted)

$args_ = @('run', "`"$title`"", '--execute')
if ($SeriesS) { $args_ += @('--console', 'series-s') } else { $args_ += @('--console', 'series-x') }
if ($opt['stream_budget'] -notin 'default', 'title') { $args_ += @('--stream-budget', $opt['stream_budget']) }
if ($opt['card_budget'] -ne 'default') { $args_ += @('--card-budget', $opt['card_budget']) }
$args_ += '--'
if (-not $Intro) { $args_ += '-skipToIIS' }
Write-Host "game: $title, as an Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
Write-Host "options.ini: frame cap $($opt['frame_cap']), stream budget $($opt['stream_budget'])"
Write-Host "log:  $log"
# NVIDIA's shader heap for larp.exe at every start until it is set (11 Dec): below the target (2048 MiB, 1024 on
# cards with 8 GB or less) the game ends in Device Removed (0x887A0005). The wizard set it once, only for those
# who went through its graphics page; now any start on an NVIDIA card below the target asks for administrator
# rights (larp.exe nv-profile, one Windows prompt). Declined, the game starts anyway and the next start asks again.
if (-not $tool -and -not $onLinux) {
    try {
        . (Join-Path $bin 'setup.ps1')
        if (Test-Nvidia) {
            $heapWant = Get-WantedShaderHeapMb
            $heapHave = Get-ShaderHeapMb -ExePath $exe
            if ($heapHave -lt $heapWant) {
                Write-Host "NVIDIA shader heap: $(if ($heapHave) { "$heapHave MiB" } else { 'the driver''s 512 MiB' }), below the $heapWant MiB that stops Device Removed: asking Windows for administrator rights to set it"
                if (Set-ShaderHeap -Yes -ExePath $exe) { Write-Host "NVIDIA shader heap: set to $heapWant MiB" }
                else { Write-Host 'NVIDIA shader heap: not set (the prompt was declined or failed); the game starts anyway and the next start asks again' }
            }
        }
    } catch { Write-Host "NVIDIA shader heap: not checked ($($_.Exception.Message))" }
}

# VISE 0.3.1 runs via bin\mods\vise_loader.dll loading bin\vise\vise_core.dll (controlled by LARP_VISE / options.ini `vise`).

# The pipelines being made, kept in a mapped file that outlives a driver compiler's abort (Intel's
# ends the process with no line of ours): appended to the log below when the run ends badly.
$inflight = Join-Path $logs 'pipelines-in-flight.txt'
Write-StartState 'game'
Write-Host "larp: $exe"
if ($onLinux) {
    # larp.exe runs in Wine: every LARP_ path and the game's path as Wine sees them (Z: is /).
    $wine = { param($p) if ($p -is [string] -and $p.StartsWith('/')) { 'Z:' + $p.Replace('/', '\') } else { $p } }
    foreach ($v in Get-ChildItem env: | Where-Object { $_.Name -like 'LARP_*' -and $_.Name -ne 'LARP_LINUX_RUNNER' -and $_.Value.StartsWith('/') }) {
        Set-Item -LiteralPath "env:$($v.Name)" -Value (& $wine $v.Value)
    }
    $args_ = @($args_ | ForEach-Object { if ($_ -like '"/*"') { '"' + (& $wine $_.Trim('"')) + '"' } else { $_ } })
    # Set by linux/run.sh; a launcher started another way (a shortcut, pwsh by hand) comes without it: umu-run as
    # PATH or the usual places have it.
    if (-not $env:LARP_LINUX_RUNNER) {
        $umu = Get-Command umu-run -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        $env:LARP_LINUX_RUNNER = if ($umu) { $umu.Source } else { @('/usr/bin/umu-run', '/usr/local/bin/umu-run', "$HOME/.local/bin/umu-run") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1 }
        if ($env:LARP_LINUX_RUNNER) { Write-Host "Linux: LARP_LINUX_RUNNER not set (not started through linux/run.sh): $env:LARP_LINUX_RUNNER" }
    }
    if (-not $env:LARP_LINUX_RUNNER) { throw 'no LARP_LINUX_RUNNER and no umu-run found: start the game with linux/run.sh, or set it in env.ini' }
    # DLSS Unlocked (DLSSG for SM86) under Proton: NVIDIA's API and CUDA passed through, as its own Linux
    # notes ask (its frame generation backend runs CUDA kernels). Set where it is asked for or installed.
    $dlssUnlocked = ($opt['dlss_unlocked'] -ne 'off') -and (($opt['dlss_unlocked'] -ne 'auto') -or (Test-Path -LiteralPath (Join-Path $bin 'dlss-unlocked')))
    if ($dlssUnlocked) {
        if (-not $env:PROTON_ENABLE_NVAPI) { $env:PROTON_ENABLE_NVAPI = '1' }
        if (-not $env:PROTON_NVIDIA_NVCUDA) { $env:PROTON_NVIDIA_NVCUDA = '1' }
        Write-Host 'Linux: DLSS Unlocked: PROTON_ENABLE_NVAPI=1 PROTON_NVIDIA_NVCUDA=1'
    }
    $p = Start-Process -FilePath $env:LARP_LINUX_RUNNER -ArgumentList (@("`"$exe`"") + $args_) -NoNewWindow -PassThru `
        -RedirectStandardOutput $log -RedirectStandardError "$log.err"
} else {
# Xbox Game Bar: larp.exe remembered as a game (its "Remember this is a game", which Windows keeps per
# program path, so each version folder needs it): an entry in HKCU\System\GameConfigStore\Children as Game Bar
# writes one (Type 1, Flags 17, Parent the program's name sealed for this user). LARP_GAMEBAR=0 leaves it.
if (-not $tool -and $env:LARP_GAMEBAR -ne '0') {
    try {
        $gbRoot = 'HKCU:\System\GameConfigStore\Children'
        $gbKnown = @(Get-ChildItem $gbRoot -ErrorAction SilentlyContinue | Where-Object { (Get-ItemProperty -LiteralPath $_.PSPath -ErrorAction SilentlyContinue).MatchedExeFullPath -eq $exe })
        if (-not $gbKnown.Count -and (Test-Path $gbRoot)) {
            Add-Type -AssemblyName System.Security
            $gbKey = Join-Path $gbRoot ([guid]::NewGuid().ToString())
            New-Item -Path $gbKey -Force | Out-Null
            $gbParent = [Security.Cryptography.ProtectedData]::Protect([Text.Encoding]::Unicode.GetBytes([IO.Path]::GetFileName($exe)), $null, 'CurrentUser')
            New-ItemProperty -LiteralPath $gbKey -Name Type -PropertyType DWord -Value 1 | Out-Null
            New-ItemProperty -LiteralPath $gbKey -Name Revision -PropertyType DWord -Value 1 | Out-Null
            New-ItemProperty -LiteralPath $gbKey -Name Flags -PropertyType DWord -Value 17 | Out-Null
            New-ItemProperty -LiteralPath $gbKey -Name Parent -PropertyType Binary -Value $gbParent | Out-Null
            New-ItemProperty -LiteralPath $gbKey -Name ExeParentDirectory -PropertyType String -Value (Split-Path -Parent $exe) | Out-Null
            New-ItemProperty -LiteralPath $gbKey -Name MatchedExeFullPath -PropertyType String -Value $exe | Out-Null
            Write-Host "Xbox Game Bar: $exe remembered as a game"
        }
    } catch { Write-Warning "Xbox Game Bar: not remembered as a game ($($_.Exception.Message))" }
}
$p = Start-Process -FilePath $exe -ArgumentList $args_ -NoNewWindow -PassThru `
    -RedirectStandardOutput $log -RedirectStandardError "$log.err"
}
$null = $p.Handle
$p.WaitForExit()
Get-Content "$log.err" | Add-Content $log
Remove-Item -LiteralPath "$log.err"
if ($p.ExitCode -ne 0 -and (Test-Path -LiteralPath $inflight)) {
    $held = ([System.IO.File]::ReadAllText($inflight)).TrimEnd([char]0).Trim()
    if ($held -and $held -notmatch '(?m)^none$') {
        Add-Content $log ''
        Add-Content $log $held
        Add-Content $log 'larp: one of the pipelines above was being compiled when the game ended. Their shader hashes can go in the launcher''s Diagnostics > Shaders left out (one at a time to find it); send this log.'
        Write-Host 'The game ended while pipelines were being made: they are named at the end of logs\play.log.'
    }
}
Write-Host "exit $($p.ExitCode)"
exit $p.ExitCode
