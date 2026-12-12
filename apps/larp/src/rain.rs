//! Rain fix: give the title's rainy weather kinds the rain they are missing.
//!
//! Port of the community "Larp Universal Rain Fix"
//! (<https://github.com/KetcappDev/Larp-Universal-Rain-Fix>), which patches the
//! running title's memory from outside the process (`weather-probe.ps1`). The
//! same patch is applied here from inside the layer, so it needs no external
//! tool and survives world reloads.
//!
//! The bug: each weather type record (0x38 bytes, in the table the title keeps
//! at `[0x14AB45EB8]`) names its kind at `+0x30` (a pointer to the kind's name
//! hash: rain, shower, drizzle, thunderstorm, ...) and its precipitation preset
//! at `+0x28` (a pointer whose `+0x18` float is how much it rains). Every
//! preset the 151-type cycle uses is dry except the hurricane's, so rain clouds
//! roll in and nothing falls.
//!
//! The fix repoints each rainy kind at the type whose preset already rains with
//! the matching strength (types 7/8/10/11/12), and keeps it applied: the title
//! rebuilds the table when a world loads, and a save or a story script sets its
//! own season again.
//!
//! Opt-in: `LARP_RAIN_FIX=1` turns it on. `LARP_RAIN_SEASON` holds a
//! season and defaults to mode 1, "Regular" (`calendar`: follow the in-game
//! month); `winter`/`spring`/`summer`/`autumn` lock one, and `game` leaves the
//! title's own alone (fix the rain only).
//!
//! It is off by default because rain rendering is expensive and this build is
//! CPU-bound on the per-draw "preparing" cost: giving 45 weather types their
//! rain drops frames noticeably, so it is a deliberate opt-in.
//!
//! All writes are aligned single words (an 8-byte preset pointer, a 4-byte
//! season index), so the title never sees a torn value even though this runs on
//! its own thread.

use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

// ---------------------------------------------------------------------------
// Title addresses (RVA from the image base) and record layout
// ---------------------------------------------------------------------------

/// Number of loaded weather types (`i32`); zero until the world loads.
const TYPE_COUNT: usize = 0xAB4_5E80;
/// `i64` pointer to the weather type table.
const TYPE_TABLE: usize = 0xAB4_5EB8;

/// Weather type record stride.
const TYPE_STRIDE: usize = 0x38;
/// `i64` pointer to the kind's name hash (`u32`).
const TYPE_KIND: usize = 0x30;
/// `i64` pointer to the type's precipitation preset.
const TYPE_PRESET: usize = 0x28;
/// `f32` how much it rains, inside a preset.
const PRESET_RAIN: usize = 0x18;

/// The first type the weather cycle picks from (0..=16 are the fixed ones).
const FIRST_CYCLE_TYPE: i32 = 17;
/// Sanity bound so a stale/garbage count never makes us walk a wild table.
const MAX_TYPES: i32 = 4096;

/// Rainy kind name hash -> the base type whose preset rains like it (numbers
/// from the community fix; the base presets are drizzle 0.4, rain 0.6,
/// thunderstorm 1.0, hurricane 0.8, shower 0.2).
const RAINY: [(u32, i32); 6] = [
    (0x54a6_9840, 8),  // rain          -> rain
    (0x7d71_0bf6, 10), // heavyrain     -> thunderstorm
    (0xe726_79d5, 12), // shower        -> shower
    (0x995c_7f44, 7),  // drizzle       -> drizzle
    (0x7c1c_4a13, 10), // thunderstorm  -> thunderstorm
    (0x6515_d1fa, 11), // tropicalstorm -> hurricane
];

// Season/cycle state and the in-game clock (the same globals the weather fix
// uses: `cycle` is the season, `season` the sub-season inside it).
const ACTIVE_CYCLE: usize = 0xAB4_6548;
const ACTIVE_SEASON: usize = 0xAB4_654C;
const CYCLES: usize = 0xAB4_6538;
const CYCLE_STRIDE: usize = 24;
const CYCLE_SUBCOUNT: usize = 0x10;
const CLOCK_MONTH: usize = 0xAB5_CDC0 + 8; // i32, 0 = January
/// Name hash of each season, in season order: winter, spring, summer, autumn.
const SEASON_HASHES: [u32; 4] = [0x3eac_282a, 0x6a4f_dbc9, 0x91f6_d955, 0x6c51_f409];

// ---------------------------------------------------------------------------
// Installation
// ---------------------------------------------------------------------------

static INSTALLED: AtomicBool = AtomicBool::new(false);

/// Whether `LARP_RAIN_FIX=1` asks for the fix: opt-in.
///
/// Off by default: with it on, rain actually renders - that is the point - and
/// the extra draws cost frames on a CPU-bound build, so it stays off until the
/// user asks for it.
fn enabled() -> bool {
    std::env::var("LARP_RAIN_FIX").is_ok_and(|v| v.trim() == "1")
}

/// The season to hold, or `None` to leave the title's own alone.
///
/// Default is "Regular" (the community tool's mode 1): follow the in-game month.
fn season_want() -> Option<i32> {
    let v = std::env::var("LARP_RAIN_SEASON").unwrap_or_default();
    match v.trim().to_ascii_lowercase().as_str() {
        "" | "1" | "regular" | "calendar" => Some(-2), // follow the in-game month
        "game" | "0" => None,                          // fix the rain only
        "winter" | "5" => Some(0),
        "spring" | "4" => Some(1),
        "summer" | "2" => Some(2),
        "autumn" | "3" => Some(3),
        other => {
            tracing::warn!("rain: unknown LARP_RAIN_SEASON {other:?}; leaving the season alone");
            None
        }
    }
}

/// Applies the rain fix for the title mapped at `base`, on a thread of its own
/// that keeps it applied. Nothing is armed unless `LARP_RAIN_FIX=1`.
pub fn install(base: usize) {
    if !enabled() {
        tracing::debug!("rain: not installed (LARP_RAIN_FIX=1 enables it)");
        return;
    }
    if INSTALLED.swap(true, Ordering::AcqRel) {
        return;
    }
    let season = season_want();
    let spawned = std::thread::Builder::new()
        .name("larp-rain-fix".to_owned())
        .spawn(move || run(base, season));
    match spawned {
        Ok(_) => tracing::info!("rain: installed (rainy weather kinds given their rain)"),
        Err(e) => {
            INSTALLED.store(false, Ordering::Release);
            tracing::warn!("rain: could not start the thread: {e}");
        }
    }
}

fn run(base: usize, season: Option<i32>) {
    let mut last_changed = -2;
    let mut last_season: Option<i32> = None;
    loop {
        std::thread::sleep(Duration::from_secs(1));
        let changed = unsafe { repair(base) };
        if changed >= 0 && changed != last_changed {
            if changed > 0 {
                tracing::info!("rain: {changed} rainy weather kinds given their rain");
            }
            last_changed = changed;
        } else if changed < 0 {
            last_changed = changed; // layout did not match; said once, below
        }
        if let Some(want) = season {
            let want = if want == -2 {
                match unsafe { read_i32_at(base, CLOCK_MONTH) } {
                    Some(m) if (0..=11).contains(&m) => ((m + 1) % 12) / 3,
                    _ => -1,
                }
            } else {
                want
            };
            if want >= 0 {
                let was = unsafe { read_i32_at(base, ACTIVE_CYCLE) };
                unsafe { set_season(base, want) };
                if was != Some(want) && was != last_season {
                    tracing::info!("rain: season held at {}", SEASON_NAMES[want as usize]);
                    last_season = Some(want);
                }
            }
        }
    }
}

const SEASON_NAMES: [&str; 4] = ["winter", "spring", "summer", "autumn"];

// ---------------------------------------------------------------------------
// The fix
// ---------------------------------------------------------------------------

/// Points every rainy-kind type whose preset is dry at its kind's rainy preset.
/// Returns how many it changed, `0` when the world is not loaded yet, and `-1`
/// when the layout is not the one this build expects (nothing is written).
///
/// # Safety
/// `base` must be the title image base; every read is guarded by
/// [`readable`] so a stale pointer is skipped rather than faulted.
unsafe fn repair(base: usize) -> i32 {
    let Some(count) = (unsafe { read_i32_at(base, TYPE_COUNT) }) else {
        return 0;
    };
    if count <= FIRST_CYCLE_TYPE || count > MAX_TYPES {
        return 0;
    }
    let Some(table) = (unsafe { read_usize_at(base, TYPE_TABLE) }) else {
        return 0;
    };
    if !readable(table, count as usize * TYPE_STRIDE) {
        return 0;
    }
    let changed = unsafe { repair_table(count, table) };
    if changed < 0 {
        if !LAYOUT_WARNED.swap(true, Ordering::AcqRel) {
            tracing::warn!(
                "rain: the base type's preset does not rain - not this build's layout; nothing changed"
            );
        }
        return 0;
    }
    changed
}

static LAYOUT_WARNED: AtomicBool = AtomicBool::new(false);

/// The core walk, over a table already known to be readable.
///
/// # Safety
/// `table` must point at `count` readable `TYPE_STRIDE`-byte records, and any
/// pointer stored in them must be readable (checked here before use).
unsafe fn repair_table(count: i32, table: usize) -> i32 {
    let mut changed = 0;
    for i in FIRST_CYCLE_TYPE..count {
        let rec = table + i as usize * TYPE_STRIDE;

        let Some(kind_ptr) = (unsafe { read_at::<usize>(rec + TYPE_KIND) }) else {
            continue;
        };
        if !readable(kind_ptr, 4) {
            continue;
        }
        let kind = unsafe { read_u32(kind_ptr) };
        let Some(&(_, base_type)) = RAINY.iter().find(|(k, _)| *k == kind) else {
            continue;
        };

        // Already raining? Leave it (another kind may share the preset).
        let preset_slot = rec + TYPE_PRESET;
        let Some(now) = (unsafe { read_at::<usize>(rec + TYPE_PRESET) }) else {
            continue;
        };
        if now != 0 && rain_of(now) > 0.0 {
            continue;
        }

        let want_slot = table + base_type as usize * TYPE_STRIDE + TYPE_PRESET;
        let Some(want) = (unsafe { read_at::<usize>(want_slot) }) else {
            continue;
        };
        if want == 0 || !(rain_of(want) > 0.0) {
            return -1;
        }
        unsafe { write_usize(preset_slot, want) };
        changed += 1;
    }
    changed
}

/// `f32` at `preset + PRESET_RAIN`, or `-1.0` when it is not readable.
fn rain_of(preset: usize) -> f32 {
    if !readable(preset + PRESET_RAIN, 4) {
        return -1.0;
    }
    unsafe { ((preset + PRESET_RAIN) as *const f32).read_unaligned() }
}

/// Holds `want` as the season if the title is on another one, and the season
/// table is where this build keeps it (checked by name hash).
///
/// # Safety
/// `base` must be the title image base.
unsafe fn set_season(base: usize, want: i32) {
    if !(0..=3).contains(&want) {
        return;
    }
    let Some(was) = (unsafe { read_i32_at(base, ACTIVE_CYCLE) }) else {
        return;
    };
    if was == want {
        return;
    }
    let Some(regs) = (unsafe { read_usize_at(base, CYCLES) }) else {
        return;
    };
    let entry = regs + want as usize * CYCLE_STRIDE;
    if regs == 0 || !readable(entry, CYCLE_STRIDE) {
        return;
    }
    if unsafe { read_u32(entry) } != SEASON_HASHES[want as usize] {
        return;
    }
    if let Some(subs) = unsafe { read_u16_at(entry, CYCLE_SUBCOUNT) } {
        if let Some(sub) = unsafe { read_i32_at(base, ACTIVE_SEASON) } {
            if sub < 0 || sub >= subs as i32 {
                unsafe { write_i32(base + ACTIVE_SEASON, 0) };
            }
        }
    }
    unsafe { write_i32(base + ACTIVE_CYCLE, want) };
}

// ---------------------------------------------------------------------------
// Guarded memory access
// ---------------------------------------------------------------------------

/// Whether `[addr, addr + len)` is committed, readable memory in this process.
fn readable(addr: usize, len: usize) -> bool {
    use windows_sys::Win32::System::Memory::{
        MEM_COMMIT, MEMORY_BASIC_INFORMATION, PAGE_GUARD, PAGE_NOACCESS, VirtualQuery,
    };

    if addr == 0 || len == 0 {
        return false;
    }
    let Some(end) = addr.checked_add(len) else {
        return false;
    };
    let mut cur = addr;
    while cur < end {
        let mut mbi: MEMORY_BASIC_INFORMATION = unsafe { std::mem::zeroed() };
        let written = unsafe {
            VirtualQuery(
                cur as *const _,
                &mut mbi,
                std::mem::size_of::<MEMORY_BASIC_INFORMATION>(),
            )
        };
        if written == 0 || mbi.State != MEM_COMMIT {
            return false;
        }
        if mbi.Protect & PAGE_NOACCESS != 0 || mbi.Protect & PAGE_GUARD != 0 {
            return false;
        }
        let region_end = (mbi.BaseAddress as usize).wrapping_add(mbi.RegionSize);
        if region_end <= cur {
            return false;
        }
        cur = region_end;
    }
    true
}

unsafe fn read_u32(addr: usize) -> u32 {
    unsafe { (addr as *const u32).read_unaligned() }
}

unsafe fn write_usize(addr: usize, value: usize) {
    unsafe { (addr as *mut usize).write_unaligned(value) };
}

unsafe fn write_i32(addr: usize, value: i32) {
    unsafe { (addr as *mut i32).write_unaligned(value) };
}

/// Reads `T` at `base + rva` (or `rva == 0` for `base + off_slot` callers)
/// after checking it is readable.
unsafe fn read_at<T: Copy>(addr: usize) -> Option<T> {
    if !readable(addr, std::mem::size_of::<T>()) {
        return None;
    }
    Some(unsafe { (addr as *const T).read_unaligned() })
}

/// # Safety
/// `base` must be the title image base.
unsafe fn read_i32_at(base: usize, rva: usize) -> Option<i32> {
    unsafe { read_at(base + rva) }
}
/// # Safety
/// `base` must be the title image base.
unsafe fn read_usize_at(base: usize, rva: usize) -> Option<usize> {
    unsafe { read_at(base + rva) }
}
/// # Safety
/// `base` must be the title image base.
unsafe fn read_u16_at(base: usize, rva: usize) -> Option<u16> {
    unsafe { read_at(base + rva) }
}

// ---------------------------------------------------------------------------
// Tests over a synthetic table
// ---------------------------------------------------------------------------

#[cfg(test)]
mod tests {
    use super::*;

    /// A heap preset with the rain amount at `PRESET_RAIN`, like the title's.
    fn preset(rain: f32) -> usize {
        let mut b: Box<[u8; 0x20]> = Box::new([0u8; 0x20]);
        let addr = b.as_mut_ptr() as usize;
        unsafe { ((addr + PRESET_RAIN) as *mut f32).write_unaligned(rain) };
        (Box::leak(b) as *mut [u8; 0x20]).cast::<u8>() as usize
    }

    /// A heap-built weather type table, laid out like the title's.
    struct Table {
        buf: Vec<u8>,
        count: i32,
        kinds: Vec<Box<u32>>,
    }

    impl Table {
        fn new(count: i32) -> Self {
            let mut t = Self {
                buf: vec![0u8; count as usize * TYPE_STRIDE],
                count,
                kinds: Vec::new(),
            };
            // The base presets: drizzle / rain / thunderstorm / hurricane / shower.
            for (ty, rain) in [(7usize, 0.4f32), (8, 0.6), (10, 1.0), (11, 0.8), (12, 0.2)] {
                t.set_preset(ty, preset(rain));
            }
            t
        }

        fn rec(&self, i: usize) -> usize {
            self.buf.as_ptr() as usize + i * TYPE_STRIDE
        }

        fn set_kind(&mut self, i: usize, hash: u32) {
            let k: Box<u32> = Box::new(hash);
            let p = &*k as *const u32 as usize;
            self.kinds.push(k);
            let rec = self.rec(i);
            unsafe { ((rec + TYPE_KIND) as *mut usize).write_unaligned(p) };
        }

        fn set_preset(&mut self, i: usize, slot: usize) {
            let rec = self.rec(i);
            unsafe { ((rec + TYPE_PRESET) as *mut usize).write_unaligned(slot) };
        }

        fn preset_of(&self, i: usize) -> usize {
            let rec = self.rec(i);
            unsafe { ((rec + TYPE_PRESET) as *const usize).read_unaligned() }
        }
    }

    #[test]
    fn dry_rainy_kinds_get_their_kind_preset() {
        let mut t = Table::new(24);
        // A shower type and a thunderstorm type, both with dry presets.
        t.set_kind(19, 0xe726_79d5); // shower
        t.set_preset(19, preset(0.0));
        t.set_kind(20, 0x7c1c_4a13); // thunderstorm
        t.set_preset(20, preset(0.0));
        // A rainy kind that already rains must be left alone.
        t.set_kind(18, 0x54a6_9840); // rain
        let own = preset(0.5);
        t.set_preset(18, own);

        assert_eq!(unsafe { repair_table(t.count, t.buf.as_ptr() as usize) }, 2);
        assert_eq!(t.preset_of(19), t.preset_of(12), "shower -> shower preset");
        assert_eq!(t.preset_of(20), t.preset_of(10), "thunderstorm -> its preset");
        assert_eq!(t.preset_of(18), own, "already-raining kind untouched");
    }

    #[test]
    fn a_base_preset_that_does_not_rain_is_refused() {
        let mut t = Table::new(20);
        t.set_kind(19, 0xe726_79d5); // shower
        let dry = preset(0.0);
        t.set_preset(19, dry);
        t.set_preset(12, preset(0.0)); // the shower base preset is dry too

        assert_eq!(unsafe { repair_table(t.count, t.buf.as_ptr() as usize) }, -1);
        assert_eq!(t.preset_of(19), dry, "nothing written");
    }
}
