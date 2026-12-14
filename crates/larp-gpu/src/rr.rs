//! DLSS Ray Reconstruction (`NVSDK_NGX_Feature_SuperSamplingDenoising = 13`) in place of
//! DLSS Super Resolution when `LARP_RR=1`.
//!
//! Converts the title's G-buffer targets into linear diffuse albedo (`RGBA16F`),
//! integrated specular albedo (`RGBA16F`, `EnvBRDFApprox2`), and world-space normals +
//! linear roughness (`RGBA16F`, decoded from 24-bit octahedral normals and `1 - gloss`).
//! Falls back to DLSS Super Resolution transparently on any frame whose G-buffer or HDR
//! input is absent; [`fallback`] says why in the log.
//!
//! Off by default: [`asked`] reads `LARP_RR` through `crate::dlss`'s switch words
//! (`1`/`on`/`true`/`yes` on, everything else off), and with it off nothing here is
//! reached but a cached `false`.
//!
//! `LARP_RR_GBUFFER` overrides the G-buffer description ([`BUILT_IN`] otherwise), a
//! comma-separated list of `pass:<formats>`, `albedo:<slot>`, `specular:<slot>[f0|f0sq]`,
//! `normals:<slot>[oct24]`, `roughness:<slot>[a|gloss]` and `specmv:<slot>`; `none`
//! turns detection off. `LARP_RR_PRESET` picks the NGX preset (letter or number, F by
//! default), `LARP_RR_FRESH_FRAMES` shortens how long a G-buffer binding stays fresh,
//! `LARP_RR_PROBE=<frames>` dumps every binding the title sets (see
//! [`gbuffer`]) and `LARP_RR_CAMERA`, `LARP_RR_TRANSLATION` and `LARP_RR_HIT` turn off
//! parts of the guides.
//!
//! The camera view and the specular hit distance come from shader-constant and texture
//! probes of the title's own programs in VODKA (`note_view`, `note_hit_distance`); this
//! tree has no such observer yet, so both hooks are here but unwired: the conversion
//! uses its fixed N·V (`NOV`) and no hit distance. `docs/ray-reconstruction.md` says
//! so.

mod convert;
pub(crate) mod gbuffer;

use std::sync::atomic::{AtomicBool, AtomicU64, AtomicU8, Ordering::*};
use std::sync::{Mutex, OnceLock};

use windows::Win32::Graphics::Direct3D12::ID3D12Resource;

use crate::host::HostList;

pub const BUILT_IN: &str = "pass:29/28/28/28/34/28,albedo:0,specular:2f0sq,normals:1oct24,roughness:1gloss";

const FFX_HDR: u32 = 1 << 0;
const GIVE_UP_AFTER: u64 = 30;

// Tequila 94e3ef8 lets fades reuse guides for up to 600 frames. These
// caches hold title addresses, not resource identities. Allow a tighter
// window but never extend the existing four-frame lifetime.
const MAX_FRESH_FRAMES: u64 = 4;

fn guide_age_limit(value: &str) -> u64 {
    value.trim().parse::<u64>().unwrap_or(MAX_FRESH_FRAMES).clamp(1, MAX_FRESH_FRAMES)
}

fn fresh_frames() -> u64 {
    static LIMIT: OnceLock<u64> = OnceLock::new();
    *LIMIT.get_or_init(|| guide_age_limit(&std::env::var("LARP_RR_FRESH_FRAMES").unwrap_or_default()))
}

static GIVEN_UP: AtomicBool = AtomicBool::new(false);
static FAILED_IN_A_ROW: AtomicU64 = AtomicU64::new(0);
static USED: AtomicU64 = AtomicU64::new(0);
static FELL_BACK: AtomicU64 = AtomicU64::new(0);
static LAST_TAKEN: AtomicU8 = AtomicU8::new(0);
static SWITCHES: AtomicU64 = AtomicU64::new(0);
static HIT: Mutex<Option<(usize, u64)>> = Mutex::new(None);
static VIEW: Mutex<Option<(View, u64)>> = Mutex::new(None);

/// The switch words `crate::dlss`'s environment uses: `1`/`on`/`true`/`yes` ask for
/// Ray Reconstruction; every other value (and an unset variable) does not.
fn asked_for(value: Option<&str>) -> bool {
    larp_core::switch::asked_in("LARP_RR", value.map(std::ffi::OsStr::new)) == Some(true)
}

pub(crate) fn asked() -> bool {
    static ENV: OnceLock<bool> = OnceLock::new();
    *ENV.get_or_init(|| asked_for(std::env::var("LARP_RR").ok().as_deref()))
}

pub(crate) fn ready() -> bool {
    asked() && crate::dlss::rr_available() && !GIVEN_UP.load(Relaxed)
}

/// Whether a G-buffer binding is worth resolving: Ray Reconstruction may run, or a
/// probe is watching every pass.
pub(crate) fn watching() -> bool {
    ready() || gbuffer::probe_active()
}

pub fn status() -> String {
    if !crate::dlss::rr_available() {
        return "Unavailable (NGX SuperSamplingDenoising missing; check bin/dlss/nvngx_dlssd.dll).".to_owned();
    }
    if GIVEN_UP.load(Relaxed) {
        return "Fell back to DLSS SR after driver refusals.".to_owned();
    }
    if !asked() {
        return "Off (DLSS Super Resolution active).".to_owned();
    }
    let used = USED.load(Relaxed);
    let fell = FELL_BACK.load(Relaxed);
    if used > 0 {
        format!("Active ({used} upscalings, {fell} SR fallbacks).")
    } else {
        "On (waiting for G-buffer pass).".to_owned()
    }
}

/// What the startup says about the switch: on, one line; off, nothing. Whether NGX
/// has the feature is known only once the device is made, and `dlss::init` says it.
pub fn report() {
    static REPORTED: OnceLock<()> = OnceLock::new();
    if !asked() || REPORTED.set(()).is_err() {
        return;
    }
    tracing::info!(
        switch = "LARP_RR",
        "Ray Reconstruction: on; NGX's Super Sampling Denoising (feature 13) upscales from converted G-buffer \
         guides where they are there, and DLSS SR elsewhere (the DLSS init line says whether it is available; \
         LARP_RR_GBUFFER, LARP_RR_PRESET, LARP_RR_PROBE tune it)"
    );
}

pub(crate) fn preset() -> u32 {
    static PRESET: OnceLock<u32> = OnceLock::new();
    *PRESET.get_or_init(|| preset_of(&std::env::var("LARP_RR_PRESET").unwrap_or_default()))
}

/// The preset a `LARP_RR_PRESET` value names; letters NGX does not use (h, i) and
/// anything else fall back to F, the default.
fn preset_of(raw: &str) -> u32 {
    match raw.trim().to_ascii_lowercase().as_str() {
        "default" => 0,
        "a" => 1,
        "b" => 2,
        "c" => 3,
        "d" => 4,
        "e" => 5,
        "f" => 6,
        "g" => 7,
        "j" => 10,
        "k" => 11,
        "l" => 12,
        "m" => 13,
        _ => 6,
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Roughness {
    Packed,
    Slot(usize),
    Gloss(usize),
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Normals {
    Plain,
    Oct24,
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub(crate) enum Specular {
    Albedo,
    F0,
    F0Squared,
}

#[derive(Clone, Debug, PartialEq, Eq)]
pub(crate) struct Map {
    pub pass: Vec<u32>,
    pub albedo: usize,
    pub specular: usize,
    pub specular_kind: Specular,
    pub normals: usize,
    pub normals_kind: Normals,
    pub roughness: Roughness,
    pub specular_motion: Option<usize>,
}

fn slot_and_suffix(key: &str, value: &str) -> Result<(usize, String), String> {
    let digits = value.chars().take_while(char::is_ascii_digit).count();
    let slot = value[..digits].parse::<usize>().map_err(|_| format!("{key}: `{value}` is not a slot number"))?;
    Ok((slot, value[digits..].trim().to_ascii_lowercase()))
}

impl Map {
    pub(crate) fn parse(spec: &str) -> Result<Map, String> {
        let mut pass = None;
        let (mut albedo, mut specular, mut normals, mut roughness, mut specular_motion) = (None, None, None, None, None);
        for part in spec.split(',').map(str::trim).filter(|p| !p.is_empty()) {
            let (key, value) = part.split_once(':').ok_or_else(|| format!("`{part}` is not key:value"))?;
            let (key, value) = (key.trim().to_ascii_lowercase(), value.trim());
            let plain = |v: &str| match slot_and_suffix(&key, v)? {
                (n, s) if s.is_empty() => Ok(n),
                (_, s) => Err(format!("{key}: `{s}` after the slot means nothing here")),
            };
            match key.as_str() {
                "pass" => {
                    let formats = value
                        .split('/')
                        .map(|f| match f.trim() {
                            "_" => Ok(0),
                            f => f.parse::<u32>().map_err(|_| format!("pass: `{f}` is not a format number")),
                        })
                        .collect::<Result<Vec<_>, _>>()?;
                    pass = Some(formats);
                }
                "albedo" => albedo = Some(plain(value)?),
                "specular" => {
                    let (n, s) = slot_and_suffix(&key, value)?;
                    let kind = match s.as_str() {
                        "" => Specular::Albedo,
                        "f0" => Specular::F0,
                        "f0sq" => Specular::F0Squared,
                        _ => return Err(format!("specular: `{s}` is not f0 or f0sq")),
                    };
                    specular = Some((n, kind));
                }
                "normals" => {
                    let (n, s) = slot_and_suffix(&key, value)?;
                    let kind = match s.as_str() {
                        "" => Normals::Plain,
                        "oct24" => Normals::Oct24,
                        _ => return Err(format!("normals: `{s}` is not oct24")),
                    };
                    normals = Some((n, kind));
                }
                "roughness" => {
                    let (n, s) = slot_and_suffix(&key, value)?;
                    if !matches!(s.as_str(), "" | "a" | "gloss") {
                        return Err(format!("roughness: `{s}` is not a or gloss"));
                    }
                    roughness = Some((n, s));
                }
                "specmv" => specular_motion = Some(plain(value)?),
                _ => return Err(format!("unknown key `{key}`")),
            }
        }
        let missing = |name: &str| format!("no {name}");
        let pass = pass.ok_or_else(|| missing("pass"))?;
        let albedo = albedo.ok_or_else(|| missing("albedo"))?;
        let (specular, specular_kind) = specular.ok_or_else(|| missing("specular"))?;
        let (normals, normals_kind) = normals.ok_or_else(|| missing("normals"))?;
        let (rough_slot, how) = roughness.ok_or_else(|| missing("roughness"))?;
        let red_free = normals_kind == Normals::Oct24;
        let roughness = match (how.as_str(), rough_slot == normals) {
            ("a", true) if red_free => return Err(format!("roughness:{rough_slot}a conflicts with oct24 normals")),
            ("a", true) => Roughness::Packed,
            ("a", false) => return Err(format!("roughness:{rough_slot}a must match normals slot ({normals})")),
            (_, true) if !red_free => return Err(format!("roughness:{rough_slot} collides with plain normals")),
            ("gloss", _) => Roughness::Gloss(rough_slot),
            _ => Roughness::Slot(rough_slot),
        };
        let map = Map { pass, albedo, specular, specular_kind, normals, normals_kind, roughness, specular_motion };
        for (name, slot) in map.slots() {
            match map.pass.get(slot) {
                None => return Err(format!("{name}:{slot}: slot past pass length {}", map.pass.len())),
                Some(0) => return Err(format!("{name}:{slot}: null slot")),
                Some(_) => {}
            }
        }
        Ok(map)
    }

    fn slots(&self) -> impl Iterator<Item = (&'static str, usize)> {
        let roughness = match self.roughness {
            Roughness::Packed => None,
            Roughness::Slot(s) | Roughness::Gloss(s) => Some(("roughness", s)),
        };
        [("albedo", self.albedo), ("specular", self.specular), ("normals", self.normals)]
            .into_iter()
            .chain(roughness)
            .chain(self.specular_motion.map(|s| ("specmv", s)))
    }

    fn roughness_slot(&self) -> usize {
        match self.roughness {
            Roughness::Packed => self.normals,
            Roughness::Slot(s) | Roughness::Gloss(s) => s,
        }
    }

    pub(crate) fn converts(&self) -> bool {
        self.normals_kind != Normals::Plain
            || self.specular_kind != Specular::Albedo
            || matches!(self.roughness, Roughness::Gloss(_))
            || self.roughness_slot() == self.normals && self.roughness != Roughness::Packed
            || self.pass.get(self.albedo).is_some_and(|&f| srgb(f))
    }

    fn plain_normals_refused(&self, format: u32) -> Option<String> {
        (self.normals_kind == Normals::Plain && !matches!(format, 2 | 6 | 10))
            .then(|| format!("format {format} is not RGB16F, RGBA16F or RGBA32F"))
    }
}

fn map() -> Option<Result<&'static Map, &'static str>> {
    static MAP: OnceLock<Option<Result<Map, String>>> = OnceLock::new();
    MAP.get_or_init(|| {
        let raw = std::env::var("LARP_RR_GBUFFER").ok();
        let spec = raw.as_deref().unwrap_or(BUILT_IN).trim();
        if spec.eq_ignore_ascii_case("none") {
            None
        } else {
            Some(Map::parse(spec))
        }
    })
    .as_ref()
    .map(|r| r.as_ref().map_err(String::as_str))
}

fn srgb(format: u32) -> bool {
    matches!(format, 29 | 72 | 75 | 78 | 91 | 93 | 99)
}

pub(crate) fn typeless(format: u32) -> bool {
    matches!(format, 1 | 5 | 9 | 15 | 19 | 23 | 27 | 33 | 39 | 48 | 53 | 60 | 70 | 73 | 76 | 79 | 82 | 83 | 90 | 92 | 94 | 97)
}

#[derive(Clone, Copy, Debug, PartialEq)]
pub(crate) struct View {
    pub world_to_view: [[f32; 4]; 4],
    pub view_to_world: [[f32; 4]; 4],
    pub position: [f32; 3],
    pub scale: [f32; 2],
}

impl View {
    pub(crate) fn of_constants(words: &[u32]) -> Option<View> {
        if words.len() < 51 {
            return None;
        }
        let w = |i: usize| f32::from_bits(words[i]);
        let block = |at: usize| -> [[f32; 4]; 4] { std::array::from_fn(|r| std::array::from_fn(|c| w(at + r * 4 + c))) };
        let (rotation, inverse) = (block(0), block(32));
        let dot = |a: &[f32; 4], b: &[f32; 4]| a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        let rotation_rows = (0..3).all(|i| {
            (0..3).all(|j| (dot(&rotation[i], &rotation[j]) - f32::from(u8::from(i == j))).abs() < 1e-3) && rotation[i][3] == 0.0
        });
        let no_translation = rotation[3] == [0.0, 0.0, 0.0, 1.0] && inverse[3] == [0.0, 0.0, 0.0, 1.0];
        let transposed = (0..3).all(|i| (0..3).all(|j| (rotation[i][j] - inverse[j][i]).abs() < 1e-4));
        let scale = [w(16), w(21)].map(|s| if s.is_finite() && s > 0.0 { s } else { 0.0 });
        if !(rotation_rows && no_translation && transposed) {
            return None;
        }
        let position = [w(48), w(49), w(50)];
        if !position.iter().all(|p| p.is_finite()) {
            return None;
        }
        let mut world_to_view = rotation;
        // Row-vector convention (`v_row * M`): row 3 holds `-pos * R` so `[pos, 1] * WTV == [0, 0, 0, 1]`.
        for j in 0..3 {
            world_to_view[3][j] = -(position[0] * rotation[0][j] + position[1] * rotation[1][j] + position[2] * rotation[2][j]);
        }
        world_to_view[3][3] = 1.0;
        Some(View { world_to_view, view_to_world: inverse, position, scale })
    }
}

/// Notes the camera constants of a dispatch of the title's (`View::of_constants`'s
/// words). This tree has no shader-constant observer to call it yet
/// (`docs/ray-reconstruction.md`): the conversion runs on its fixed N·V until one is
/// wired.
#[allow(dead_code)]
pub(crate) fn note_view(words: &[u32]) {
    if let Some(view) = View::of_constants(words) {
        static SAID: AtomicBool = AtomicBool::new(false);
        if !SAID.swap(true, Relaxed) {
            tracing::info!(forward = ?view.view_to_world[2], position = ?view.position, "Ray Reconstruction: captured camera view");
        }
        *VIEW.lock().unwrap_or_else(|e| e.into_inner()) = Some((view, crate::queue::presented() + 1));
    }
}

/// Notes the texture of the title's specular hit distance (`R16F`). As
/// [`note_view`], nothing observes it in this tree yet; the guides pass no hit distance.
#[allow(dead_code)]
pub(crate) fn note_hit_distance(resource: usize) {
    *HIT.lock().unwrap_or_else(|e| e.into_inner()) = Some((resource, crate::queue::presented() + 1));
}

/// Whether `LARP_RR_<name>` turns a part of the guides off: read once, as the
/// environment is the launch's.
fn turned_off(cell: &OnceLock<bool>, larp: &str) -> bool {
    *cell.get_or_init(|| larp_core::switch::asked(larp) == Some(false))
}

fn camera_off() -> bool {
    static OFF: OnceLock<bool> = OnceLock::new();
    turned_off(&OFF, "LARP_RR_CAMERA")
}

fn translation_off() -> bool {
    static OFF: OnceLock<bool> = OnceLock::new();
    turned_off(&OFF, "LARP_RR_TRANSLATION")
}

fn hit_off() -> bool {
    static OFF: OnceLock<bool> = OnceLock::new();
    turned_off(&OFF, "LARP_RR_HIT")
}

fn view(fresh: &std::ops::RangeInclusive<u64>) -> Option<View> {
    if camera_off() {
        return None;
    }
    let (mut v, frame) = (*VIEW.lock().unwrap_or_else(|e| e.into_inner()))?;
    if !fresh.contains(&frame) {
        return None;
    }
    if translation_off() {
        v.world_to_view[3] = [0.0, 0.0, 0.0, 1.0];
    }
    Some(v)
}

// Both SR and RR call took() on success. This survives the periodic reset
// of the DLSS diagnostics counters, including during a G-buffer probe.
fn has_evaluated() -> bool {
    LAST_TAKEN.load(Relaxed) != 0
}

pub(crate) fn switching(by_rr: bool) -> bool {
    let want = if by_rr { 2 } else { 1 };
    let last = LAST_TAKEN.load(Relaxed);
    last != 0 && last != want
}

pub(crate) fn took(by_rr: bool) {
    let want = if by_rr { 2 } else { 1 };
    let before = LAST_TAKEN.swap(want, Relaxed);
    if before != 0 && before != want {
        let switches = SWITCHES.fetch_add(1, Relaxed) + 1;
        if switches <= 10 || switches.is_multiple_of(100) {
            tracing::info!(switches, to = if by_rr { "Ray Reconstruction" } else { "DLSS SR" }, "DLSS: switched denoiser");
        }
    }
}

pub(crate) fn eval_succeeded() {
    FAILED_IN_A_ROW.store(0, Relaxed);
    USED.fetch_add(1, Relaxed);
}

pub(crate) fn creation_failed() {
    let _ = fallback("NGX could not create the Ray Reconstruction feature");
}

// The dispatch reset arrives after this frame's bindings. Keep them on
// a camera cut, but discard every address before a target rebuild.
pub(crate) fn reset_guides(keep_frame: Option<u64>) {
    gbuffer::reset(keep_frame);
    let _ = HIT.lock().unwrap_or_else(|e| e.into_inner()).take_if(|(_, frame)| Some(*frame) != keep_frame);
    let _ = VIEW.lock().unwrap_or_else(|e| e.into_inner()).take_if(|(_, frame)| Some(*frame) != keep_frame);
}

pub(crate) fn release_guides() {
    reset_guides(None);
    convert::release_targets();
}

pub(crate) fn eval_failed(code: u32) {
    let _ = fallback(&format!("NGX EvaluateFeature refused Ray Reconstruction ({code:#x})"));
    if FAILED_IN_A_ROW.fetch_add(1, Relaxed) + 1 >= GIVE_UP_AFTER && !GIVEN_UP.swap(true, Relaxed) {
        tracing::warn!("Ray Reconstruction: {GIVE_UP_AFTER} consecutive NGX refusals; falling back to DLSS SR for this run");
    }
}

pub(crate) struct Guides {
    pub albedo: ID3D12Resource,
    pub specular: ID3D12Resource,
    pub normals: ID3D12Resource,
    pub roughness: Option<ID3D12Resource>,
    pub hit: Option<ID3D12Resource>,
    pub reactive: Option<ID3D12Resource>,
    pub specular_mv: Option<ID3D12Resource>,
    pub packed: bool,
    pub converted: bool,
    pub view: Option<View>,
    _held: Vec<crate::resource::Held>,
}

/// The guide decision, apart from the resources: whether this frame can run Ray
/// Reconstruction at all and, if not, the reason the log gives for the SR fallback.
/// `bound` is the newest binding of the render size, `latest` the newest of any size,
/// and `pass` the configured pass's key (for the log).
#[allow(clippy::too_many_arguments)]
fn guide_verdict(
    ready: bool,
    hdr: bool,
    bound: Option<[u32; 2]>,
    latest: Option<[u32; 2]>,
    render: [u32; 2],
    fresh: bool,
    pass: &str,
    limit: u64,
) -> Result<(), String> {
    if !ready {
        return Err("Ray Reconstruction is off or unavailable".to_owned());
    }
    if !hdr {
        return Err("colour input is not HDR".to_owned());
    }
    let Some(size) = bound else {
        return Err(match latest {
            Some(other) => format!("G-buffer size {}x{} != render {}x{}", other[0], other[1], render[0], render[1]),
            None => format!("G-buffer {pass} not yet seen"),
        });
    };
    if size != render {
        return Err(format!("G-buffer size {}x{} != render {}x{}", size[0], size[1], render[0], render[1]));
    }
    if !fresh {
        return Err(format!("G-buffer {pass} not bound in the last {limit} frames"));
    }
    Ok(())
}

fn fallback(why: &str) -> Option<Guides> {
    FELL_BACK.fetch_add(1, Relaxed);
    static LAST: Mutex<String> = Mutex::new(String::new());
    let mut last = LAST.lock().unwrap_or_else(|e| e.into_inner());
    if *last != why {
        tracing::warn!(
            used = USED.load(Relaxed),
            fell_back = FELL_BACK.load(Relaxed),
            "Ray Reconstruction: {why}; DLSS SR upscales this frame"
        );
        why.clone_into(&mut last);
    }
    None
}

/// A title texture's host copy, kept alive by the caller ([`HostList::keep`]) and by
/// the returned reference (`ID3D12Resource::clone`): `least` is the size the guides
/// need of it. `held` pins the title texture until the guides are done with it.
fn prepared_texture(
    list: &HostList,
    address: usize,
    name: &str,
    held: &mut Vec<crate::resource::Held>,
    least: [u32; 2],
) -> Result<ID3D12Resource, String> {
    let Some(pinned) = crate::resource::held_texture(address) else {
        return Err(format!("{name}: texture released"));
    };
    let this = pinned.get();
    held.push(pinned);
    let Some(tex) = crate::dlss::input_resource(list, this) else {
        return Err(format!("{name}: no host copy"));
    };
    // SAFETY: live D3D12 resource.
    let desc = unsafe { tex.GetDesc() };
    if desc.Width < u64::from(least[0]) || desc.Height < least[1] {
        return Err(format!("{name} is {}x{}, smaller than render {}x{}", desc.Width, desc.Height, least[0], least[1]));
    }
    list.keep(tex);
    Ok(tex.clone())
}

pub(crate) fn gather(
    list: &HostList,
    render: [u32; 2],
    flags: u32,
    color: Option<&ID3D12Resource>,
) -> Option<Guides> {
    if !ready() {
        return None;
    }
    let now = crate::queue::presented() + 1;
    let limit = fresh_frames();
    let fresh = now.saturating_sub(limit)..=now;
    let map = match map() {
        None => return fallback("LARP_RR_GBUFFER=none disables G-buffer detection"),
        Some(Err(why)) => return fallback(&format!("LARP_RR_GBUFFER invalid: {why}")),
        Some(Ok(map)) => map,
    };
    let bound = gbuffer::latest_for(render);
    let verdict = guide_verdict(
        true,
        flags & FFX_HDR != 0,
        bound.as_ref().map(|b| b.size),
        gbuffer::latest().map(|b| b.size),
        render,
        bound.as_ref().is_some_and(|b| fresh.contains(&b.frame)),
        &gbuffer::pass_key(&map.pass),
        limit,
    );
    if let Err(why) = verdict {
        return fallback(&why);
    }
    let bound = bound?;
    let mut held = Vec::new();
    let mut hit_tex = None;
    if !hit_off() {
        let noted = *HIT.lock().unwrap_or_else(|e| e.into_inner());
        if let Some((res, frame)) = noted
            && fresh.contains(&frame)
            && let Ok(tex) = prepared_texture(list, res, "specular hit distance", &mut held, [1, 1])
            && matches!(unsafe { tex.GetDesc() }.Format.0 as u32, 41 | 54)
        {
            hit_tex = Some(tex);
        }
    }
    let slot_tex = |held: &mut Vec<crate::resource::Held>, slot: usize, name: &str| -> Result<ID3D12Resource, String> {
        let &addr = bound.slots.get(slot).ok_or_else(|| format!("{name}: slot {slot} missing"))?;
        prepared_texture(list, addr, name, held, render)
    };
    let view = view(&fresh);
    if map.converts() {
        let mut cache: Vec<(usize, ID3D12Resource)> = Vec::new();
        let mut get_slot = |held: &mut Vec<crate::resource::Held>, slot: usize, name: &str| -> Result<ID3D12Resource, String> {
            if let Some((_, t)) = cache.iter().find(|(s, _)| *s == slot) {
                return Ok(t.clone());
            }
            let t = slot_tex(held, slot, name)?;
            cache.push((slot, t.clone()));
            Ok(t)
        };
        let albedo_in = match get_slot(&mut held, map.albedo, "albedo") {
            Ok(t) => t,
            Err(why) => return fallback(&why),
        };
        let normals_in = match get_slot(&mut held, map.normals, "normals") {
            Ok(t) => t,
            Err(why) => return fallback(&why),
        };
        let rough_in = match get_slot(&mut held, map.roughness_slot(), "roughness") {
            Ok(t) => t,
            Err(why) => return fallback(&why),
        };
        let specular_in = match get_slot(&mut held, map.specular, "specular") {
            Ok(t) => t,
            Err(why) => return fallback(&why),
        };
        let inputs = [
            convert::Input { texture: &albedo_in, view_format: map.pass[map.albedo] },
            convert::Input { texture: &normals_in, view_format: map.pass[map.normals] },
            convert::Input { texture: &rough_in, view_format: map.pass[map.roughness_slot()] },
            convert::Input { texture: &specular_in, view_format: map.pass[map.specular] },
        ];
        if let Some(why) = map.plain_normals_refused(convert::view_format(&inputs[1]).0 as u32) {
            return fallback(&format!("normals: {why}"));
        }
        let specular_mv = map
            .specular_motion
            .and_then(|slot| slot_tex(&mut held, slot, "specular motion vectors").ok())
            .filter(|t| matches!(unsafe { t.GetDesc() }.Format.0, 16 | 34));
        let made = match convert::record(list, render, convert::Kinds::of(map), &inputs, hit_tex.as_ref(), color, view) {
            Ok(m) => m,
            Err(why) => return fallback(&why),
        };
        // The hit distance and reactive mask are made only where their input is.
        let convert::Outputs { albedo, specular, normals, hit, reactive } = made;
        return Some(Guides {
            albedo,
            specular,
            normals,
            roughness: None,
            hit,
            reactive,
            specular_mv,
            packed: true,
            converted: true,
            view,
            _held: held,
        });
    }
    let albedo = match slot_tex(&mut held, map.albedo, "albedo") {
        Ok(t) => t,
        Err(why) => return fallback(&why),
    };
    let specular = match slot_tex(&mut held, map.specular, "specular") {
        Ok(t) => t,
        Err(why) => return fallback(&why),
    };
    let normals = match slot_tex(&mut held, map.normals, "normals") {
        Ok(t) => t,
        Err(why) => return fallback(&why),
    };
    let roughness = match map.roughness {
        Roughness::Packed => None,
        Roughness::Slot(s) | Roughness::Gloss(s) => match slot_tex(&mut held, s, "roughness") {
            Ok(t) => Some(t),
            Err(why) => return fallback(&why),
        },
    };
    let specular_mv = map.specular_motion.and_then(|s| slot_tex(&mut held, s, "specular motion vectors").ok());
    let hit = hit_tex.filter(|t| {
        // SAFETY: live texture.
        let desc = unsafe { t.GetDesc() };
        desc.Width >= u64::from(render[0]) && desc.Height >= render[1]
    });
    Some(Guides {
        albedo,
        specular,
        normals,
        roughness,
        hit,
        reactive: None,
        specular_mv,
        packed: map.roughness == Roughness::Packed,
        converted: false,
        view,
        _held: held,
    })
}

/// Whether the guides' own probes have ever produced a frame: the probe waits for
/// the first upscale so the title has built its targets.
pub(crate) fn evaluated() -> bool {
    has_evaluated()
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn fade_override_can_only_shorten_the_guide_lifetime() {
        for value in ["", "invalid", "-1", "4", "30", "600"] {
            assert_eq!(guide_age_limit(value), 4);
        }
        assert_eq!(guide_age_limit(" 2 "), 2);
        assert_eq!(guide_age_limit("0"), 1);
    }

    #[test]
    fn built_in_map_matches_default_gbuffer() {
        let map = Map::parse(BUILT_IN).unwrap();
        assert_eq!(map.pass, vec![29, 28, 28, 28, 34, 28]);
        assert_eq!((map.albedo, map.specular, map.normals), (0, 2, 1));
        assert_eq!((map.normals_kind, map.specular_kind, map.roughness), (Normals::Oct24, Specular::F0Squared, Roughness::Gloss(1)));
        assert!(map.converts());
        assert_eq!(map.roughness_slot(), 1);
    }

    #[test]
    fn a_plain_map_with_three_16f_targets_needs_no_conversion() {
        let map = Map::parse("pass:10/2/6,albedo:1,specular:1,normals:2,roughness:0").unwrap();
        assert_eq!(map.pass.len(), 3);
        assert!(!map.converts(), "no oct24, no gloss, no typeless sRGB albedo: the targets are the guides");
        assert_eq!(map.roughness_slot(), 0);
        assert!(map.plain_normals_refused(2).is_none());
        assert!(map.plain_normals_refused(28).is_some());
    }

    #[test]
    fn invalid_mapped_slots_are_rejected_including_optional_inputs() {
        for (suffix, expected) in [
            ("roughness:1", "roughness:1: null slot"),
            ("roughness:3gloss", "roughness:3: slot past pass length 3"),
            ("roughness:0a,specmv:1", "specmv:1: null slot"),
            ("roughness:0a,specmv:3", "specmv:3: slot past pass length 3"),
        ] {
            let spec = format!("pass:10/_/28,albedo:2,specular:2,normals:0,{suffix}");
            assert_eq!(Map::parse(&spec).unwrap_err(), expected);
        }
    }

    #[test]
    fn parsing_refuses_unknown_keys_suffixes_and_shapes() {
        let base = "pass:10/2,albedo:1,specular:1,normals:0,roughness:0";
        assert_eq!(Map::parse("pass:10/2,albedo:1,specular:1,normals:0").unwrap_err(), "no roughness");
        assert_eq!(Map::parse(&format!("{base},colour:1")).unwrap_err(), "unknown key `colour`");
        assert_eq!(Map::parse("pass:10/2,albedo:1,specular:1f0x,normals:0,roughness:0").unwrap_err(), "specular: `f0x` is not f0 or f0sq");
        assert_eq!(Map::parse("pass:10/x,albedo:1,specular:1,normals:0,roughness:0").unwrap_err(), "pass: `x` is not a format number");
        assert_eq!(Map::parse("pass:10/2,albedo:1a,specular:1,normals:0,roughness:0").unwrap_err(), "albedo: `a` after the slot means nothing here");
    }

    #[test]
    fn switching_triggers_reset_only_when_changing_mode() {
        LAST_TAKEN.store(0, Relaxed);
        assert!(!has_evaluated());
        assert!(!switching(true) && !switching(false));
        took(false);
        assert!(has_evaluated());
        assert!(!switching(false));
        assert!(switching(true));
        took(true);
        assert!(has_evaluated());
        assert!(!switching(true));
        assert!(switching(false));
        LAST_TAKEN.store(0, Relaxed);
    }

    #[test]
    fn presets_by_letter_or_number_default_to_f() {
        assert_eq!(preset_of(""), 6);
        assert_eq!(preset_of("default"), 0);
        assert_eq!(preset_of("A"), 1);
        assert_eq!(preset_of(" c "), 3);
        assert_eq!(preset_of("m"), 13);
        assert_eq!(preset_of("h"), 6, "NGX has no preset H");
        assert_eq!(preset_of("nonsense"), 6);
    }

    #[test]
    fn the_switch_asks_for_ray_reconstruction_and_nothing_else_does() {
        for value in ["1", "on", "ON", "true", "TRUE", "yes", " 1 ", "true\r\n"] {
            assert!(asked_for(Some(value)), "{value:?} asks for Ray Reconstruction");
        }
        for value in [None, Some(""), Some("   "), Some("0"), Some("off"), Some("no"), Some("false"), Some("2"), Some("dlss")] {
            assert!(!asked_for(value), "{value:?} does not");
        }
    }

    #[test]
    fn a_missing_guide_or_hdr_falls_back_with_a_reason() {
        let render = [1920, 1080];
        let pass = "pass:29/28";
        assert_eq!(
            guide_verdict(false, true, Some(render), None, render, true, pass, 4).unwrap_err(),
            "Ray Reconstruction is off or unavailable"
        );
        assert_eq!(
            guide_verdict(true, false, Some(render), Some(render), render, true, pass, 4).unwrap_err(),
            "colour input is not HDR"
        );
        assert_eq!(
            guide_verdict(true, true, None, None, render, false, pass, 4).unwrap_err(),
            "G-buffer pass:29/28 not yet seen"
        );
        assert_eq!(
            guide_verdict(true, true, None, Some([1280, 720]), render, false, pass, 4).unwrap_err(),
            "G-buffer size 1280x720 != render 1920x1080"
        );
        assert_eq!(
            guide_verdict(true, true, Some([1280, 720]), None, render, true, pass, 4).unwrap_err(),
            "G-buffer size 1280x720 != render 1920x1080"
        );
        assert_eq!(
            guide_verdict(true, true, Some(render), None, render, false, pass, 4).unwrap_err(),
            "G-buffer pass:29/28 not bound in the last 4 frames"
        );
        assert!(guide_verdict(true, true, Some(render), None, render, true, pass, 4).is_ok());
    }

    #[test]
    fn view_world_to_view_maps_camera_position_to_origin() {
        // 90-deg yaw rotation around Z: view_to_world rows, world_to_view = transpose.
        let r = [
            [0.0f32, -1.0, 0.0, 0.0],
            [1.0, 0.0, 0.0, 0.0],
            [0.0, 0.0, 1.0, 0.0],
            [0.0, 0.0, 0.0, 1.0],
        ];
        let inv = [
            [0.0f32, 1.0, 0.0, 0.0],
            [-1.0, 0.0, 0.0, 0.0],
            [0.0, 0.0, 1.0, 0.0],
            [0.0, 0.0, 0.0, 1.0],
        ];
        let pos = [12.5f32, -34.25, 7.75];
        let mut words = vec![0u32; 51];
        for row in 0..4 {
            for col in 0..4 {
                words[row * 4 + col] = r[row][col].to_bits();
                words[32 + row * 4 + col] = inv[row][col].to_bits();
            }
        }
        words[16] = 1.0f32.to_bits();
        words[21] = 1.0f32.to_bits();
        words[48] = pos[0].to_bits();
        words[49] = pos[1].to_bits();
        words[50] = pos[2].to_bits();

        let view = View::of_constants(&words).expect("valid camera constants");
        let p = [pos[0], pos[1], pos[2], 1.0f32];
        let mut transformed = [0.0f32; 4];
        for j in 0..4 {
            transformed[j] = (0..4).map(|i| p[i] * view.world_to_view[i][j]).sum();
        }
        for (actual, expected) in transformed.iter().zip([0.0f32, 0.0, 0.0, 1.0]) {
            assert!((actual - expected).abs() < 1e-5, "got {transformed:?}");
        }
    }
}
