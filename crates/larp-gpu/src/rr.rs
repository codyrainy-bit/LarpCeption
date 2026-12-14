//! DLSS Ray Reconstruction (`LARP_RR`, off by default): read and answered,
//! never obeyed.
//!
//! Ray Reconstruction is one Streamline feature (`kFeatureRayReconstruction`,
//! its plugin `sl.dlss_d.dll` and its model `nvngx_dlssd.dll`) that replaces a
//! title's ray-tracing denoiser and its super-resolution in a single pass. It
//! takes a superset of DLSS's inputs: colour, depth and motion vectors (all
//! this layer sees), plus world normals, roughness, diffuse albedo, specular
//! albedo and a specular hit distance. None of those extra buffers are in the
//! host path: the title's upscale reaches this layer as a FidelityFX-shaped
//! dispatch ([`crate::dlss`]'s `dispatch`) carrying colour, depth and motion
//! vectors alone, and the Streamline integration ([`crate::slfg`]) loads the
//! frame-generation features only. `docs/ray-reconstruction.md` has the full
//! account and the patch outline that would make it work.
//!
//! So this switch turns nothing on: an enabling value says, once, in the log,
//! exactly what is missing, and leaves rendering as it was. `1`, `on`, `true`
//! and `yes` are the on words ([`larp_core::switch`]); every other value, and
//! an unset variable, say nothing.

use std::ffi::OsStr;
use std::sync::OnceLock;

/// Whether `LARP_RR` asks for Ray Reconstruction: an on word, and nothing
/// else. Read once, as the other switches are; a caller that needs a fixed
/// answer caches it.
pub fn asked() -> bool {
    static ON: OnceLock<bool> = OnceLock::new();
    *ON.get_or_init(|| asked_for(std::env::var("LARP_RR").ok().as_deref()))
}

/// [`asked`]'s rule on a value already read: `1`/`on`/`true`/`yes` on,
/// everything else off.
fn asked_for(value: Option<&str>) -> bool {
    larp_core::switch::asked_in("LARP_RR", value.map(OsStr::new)) == Some(true)
}

/// What `LARP_RR` is answered with. There is no Ray Reconstruction here to be
/// gated, only a report of its absence, so a value never turns one on.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Verdict {
    /// Not asked for: nothing is said.
    Silent,
    /// Asked for, and this layer cannot honour it: one warning names what is
    /// missing.
    Unavailable,
}

/// [`asked`]'s value, as the one thing the switch means.
pub fn verdict(asked: bool) -> Verdict {
    if asked { Verdict::Unavailable } else { Verdict::Silent }
}

/// What is not here, in the one line `LARP_RR` is answered with.
pub const MISSING: &str = "Ray Reconstruction is not implemented: the title's upscale carries colour, \
depth and motion vectors only, not the world normals, roughness, albedo and specular hit distance it \
needs, and Streamline is loaded for frame generation alone (sl.dlss_d.dll / nvngx_dlssd.dll are not \
used); see docs/ray-reconstruction.md";

/// Answers `LARP_RR` once, at the start of a run (`apps/larp` `mods::load_all`):
/// with an enabling value, one warning saying what is missing, and nothing
/// otherwise. Rendering is the same either way.
pub fn report() {
    static REPORTED: OnceLock<()> = OnceLock::new();
    if verdict(asked()) == Verdict::Unavailable && REPORTED.set(()).is_ok() {
        tracing::warn!(switch = "LARP_RR", "{MISSING}");
    }
}

#[cfg(test)]
mod tests {
    use super::{Verdict, asked_for, verdict};

    #[test]
    fn the_on_words_ask_for_it_and_nothing_else_does() {
        for value in ["1", "on", "ON", "true", "TRUE", "yes", " 1 ", "true\r\n"] {
            assert!(asked_for(Some(value)), "{value:?} asks for Ray Reconstruction");
        }
        for value in [
            None,
            Some(""),
            Some("   "),
            Some("0"),
            Some("off"),
            Some("no"),
            Some("false"),
            Some("2"),
            Some("dlss"),
        ] {
            assert!(!asked_for(value), "{value:?} does not");
        }
    }

    #[test]
    fn the_switch_only_ever_reports_its_absence() {
        assert_eq!(verdict(false), Verdict::Silent);
        assert_eq!(verdict(true), Verdict::Unavailable);
    }
}
