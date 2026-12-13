//! On/off switches read from the environment.
//!
//! The words: `1`, `on`, `true` and `yes` turn a switch on; `0`, `off`,
//! `false`, `no` and an empty value turn it off. Case is ignored, and so is
//! surrounding whitespace, which cmd keeps: `set LARP_X=0 && ...` stores
//! `"0 "`. Any other value turns the switch on, with a warning.

use std::ffi::OsStr;

/// Read the switch `name` from the environment: off when unset or an off
/// word, on for an on word, and on with a warning for any other value. Each
/// call reads the variable again and warns again, so a caller that needs a
/// fixed answer caches it.
pub fn on(name: &str) -> bool {
    value_on(name, std::env::var_os(name).as_deref())
}

/// Read a switch from a value already read, as [`on`] does; `name` is only
/// for the warning.
fn value_on(name: &str, value: Option<&OsStr>) -> bool {
    match said(value) {
        Said::Unset | Said::Off => false,
        Said::On => true,
        Said::Unknown(value) => {
            tracing::warn!("{name}: {value:?} is not a switch word, read as on; use 1 or 0");
            true
        }
    }
}

/// Match a trimmed, case-insensitive word without warning. Use this when other
/// values are meaningful to the caller (for example, a path with a `0` sentinel).
pub fn match_word<'a>(value: &str, words: &[&'a str]) -> Option<&'a str> {
    let said = value.trim();
    if said.is_empty() {
        return None;
    }
    words
        .iter()
        .copied()
        .find(|word| word.eq_ignore_ascii_case(said))
}

/// Read a word variable from a value already read, as [`on`] does; `name` is
/// only for the warning. The value is matched against `words` (trimmed, case
/// ignored, and padding ignored); unset or empty is `None`, and any other
/// spelling warns and is `None`. For a reader that keeps its own value parser.
pub fn word_in<'a>(name: &str, value: Option<&OsStr>, words: &[&'a str]) -> Option<&'a str> {
    let raw = value?;
    let lossy = raw.to_string_lossy();
    let said = lossy.trim();
    if said.is_empty() {
        return None;
    }
    let found = match_word(said, words);
    if found.is_none() {
        let list = words.join(", ");
        tracing::warn!("{name}: {raw:?} is none of {list}; ignored");
    }
    found
}

/// Read an opt-in switch that also has a meaningful "off": the three states
/// an unset/mismatched value leaves to the caller (`None`) and the on/off
/// words turn into `Some(true)`/`Some(false)`.
pub fn asked(name: &str) -> Option<bool> {
    asked_in(name, std::env::var_os(name).as_deref())
}

/// [`asked`] of a value already read; `name` is only for the warning. An
/// empty value (or whitespace) reads as unset, so `set LARP_X=` keeps the
/// caller's own rule rather than forcing one.
pub fn asked_in(name: &str, value: Option<&OsStr>) -> Option<bool> {
    if value
        .and_then(OsStr::to_str)
        .is_some_and(|v| v.trim().is_empty())
    {
        return None;
    }
    match said(value) {
        Said::Unset => None,
        Said::Off => Some(false),
        Said::On => Some(true),
        Said::Unknown(value) => {
            tracing::warn!("{name}: {value:?} is not a switch word, its default is kept; use 1 or 0");
            None
        }
    }
}

/// What a switch's raw value says.
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
enum Said<'a> {
    Unset,
    Off,
    On,
    Unknown(&'a OsStr),
}

/// Classify a switch's raw value (see the module docs).
fn said(value: Option<&OsStr>) -> Said<'_> {
    let Some(value) = value else {
        return Said::Unset;
    };
    match value.to_string_lossy().trim().to_ascii_lowercase().as_str() {
        "1" | "on" | "true" | "yes" => Said::On,
        "" | "0" | "off" | "false" | "no" => Said::Off,
        _ => Said::Unknown(value),
    }
}

#[cfg(test)]
mod tests {
    use super::{Said, said, value_on, word_in, asked_in};
    use std::ffi::OsStr;

    fn said_str(value: &str) -> Said<'_> {
        said(Some(OsStr::new(value)))
    }

    #[test]
    fn unset_is_unset() {
        assert_eq!(said(None), Said::Unset);
    }

    #[test]
    fn off_words() {
        for value in [
            "0", "", "off", "OFF", "false", "No", " 0", "0 ", "0\r", " off ",
        ] {
            assert_eq!(
                said_str(value),
                Said::Off,
                "{value:?} should be an off word"
            );
        }
    }

    #[test]
    fn on_words() {
        for value in ["1", "on", "yes", "TRUE", " 1 "] {
            assert_eq!(said_str(value), Said::On, "{value:?} should be an on word");
        }
    }

    #[test]
    fn other_values_are_unknown() {
        for value in ["2", "00", "offline", "disabled", "\"0\""] {
            assert_eq!(
                said_str(value),
                Said::Unknown(OsStr::new(value)),
                "{value:?} should not be a switch word"
            );
        }
    }

    #[test]
    fn on_reads_unset_and_off_words_as_off_and_anything_else_as_on() {
        let on = |value: Option<&str>| value_on("LARP_TEST", value.map(OsStr::new));
        assert!(!on(None), "unset");
        assert!(!on(Some("0")), "\"0\", the documented off");
        assert!(!on(Some("")), "empty");
        assert!(on(Some("1")), "\"1\"");
        assert!(on(Some("garbage")), "an unknown word reads as on");
    }

    #[test]
    fn word_in_matches_trimmed_case_insensitively_and_pads() {
        let words = ["0", "off", "1", "on", "ab"];
        let word = |v: Option<&str>| word_in("LARP_TEST", v.map(OsStr::new), &words);
        assert_eq!(word(None), None, "unset");
        for value in ["", " ", "\r\n"] {
            assert_eq!(word(Some(value)), None, "{value:?} reads as unset");
        }
        assert_eq!(word(Some(" 1 ")), Some("1"));
        assert_eq!(word(Some("ON")), Some("on"));
        assert_eq!(word(Some("AB\r\n")), Some("ab"));
        assert_eq!(word(Some("yes")), None, "a word not in the list");
    }

    #[test]
    fn asked_keeps_the_callers_rule_for_unset_and_unknown() {
        let asked = |v: Option<&str>| asked_in("LARP_TEST", v.map(OsStr::new));
        assert_eq!(asked(None), None, "unset");
        assert_eq!(asked(Some("  ")), None, "empty keeps the caller's rule");
        assert_eq!(asked(Some("1")), Some(true));
        assert_eq!(asked(Some(" on ")), Some(true));
        assert_eq!(asked(Some("0")), Some(false));
        assert_eq!(asked(Some("off")), Some(false));
        assert_eq!(asked(Some("perhaps")), None, "unknown keeps the caller's rule");
    }
}
