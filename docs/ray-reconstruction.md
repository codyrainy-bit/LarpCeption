# DLSS Ray Reconstruction (`LARP_RR`): feasibility report

**Verdict: not cleanly feasible in this codebase.** Ray Reconstruction needs a
superset of DLSS's inputs — world normals, roughness, diffuse albedo, specular
albedo and a specular hit distance — none of which reach the host, and the
Streamline integration loads and evaluates only the frame-generation features.
`LARP_RR` is therefore read and *answered* (one `tracing::warn!` naming what is
missing), never obeyed: it is off by default and changes no rendering. This
document records the evidence and the shortest patch that would make RR real.

---

## 1. What Ray Reconstruction is, and what it needs

Ray Reconstruction is the Streamline feature `kFeatureRayReconstruction`
(`sl.dlss_d.dll`, model `nvngx_dlssd.dll`). It replaces **both** a title's
ray-tracing denoiser **and** its super-resolution in a single pass, so it takes
the union of what each needs:

| Input | RR | DLSS SR | this layer has it? |
|---|---|---|---|
| colour (scaling input) | yes | yes | yes |
| depth | yes | yes | yes |
| motion vectors | yes | yes | yes |
| exposure / pre-exposure | yes | yes | yes |
| jitter | yes | yes | yes |
| **world normals** | yes | no | **no** |
| **roughness** | yes | no | **no** |
| **diffuse albedo** | yes | no | **no** |
| **specular albedo** | yes | no | **no** |
| **specular hit distance** (optional) | yes | no | **no** |

Streamline also wants `slSetFeatureLoaded(kFeatureRayReconstruction, true)` and
an `slEvaluateFeature(kFeatureRayReconstruction, frameToken, tags, ...)` in place
of the upscale evaluation, with `slSetConstants` (view/clip matrices and jitter)
already in place. None of that exists here yet.

## 2. What this layer's upscaler path actually is (and is not)

The layer does **not** drive the upscaler through Streamline. It hooks the
title's FidelityFX entry points and answers them itself:

- `crates/larp-gpu/src/dlss.rs:334-338` — `CREATE_UPSCALE`/`DISPATCH_UPSCALE`/
  `QUERY_*` are the `FfxApi` description types the hooks recognise.
- `crates/larp-gpu/src/dlss.rs:1231` — `create_context` makes a `Context` and
  chooses DLSS/FSR/DittoSR/XeSS (`dlss.rs:1240-1255`).
- `crates/larp-gpu/src/dlss.rs:349` — DLSS is `NGX_FEATURE_SUPER_SAMPLING = 1`,
  a **NGX** feature (`nvngx_dlss.dll`), not a Streamline one.
- `crates/larp-gpu/src/dlss.rs:1422` — `make_feature` builds that NGX feature;
  `dlss.rs:1568` — `dispatch` evaluates it.

**The dispatch it intercepts is a FidelityFX FSR3-upscaler description.** Every
field the layer reads is an upscaler field (`crates/larp-gpu/src/dlss.rs:1587-1593`):

```
resource(0x18) colour     resource(0x48) depth      resource(0x78) motion vectors
resource(0xA8) exposure    resource(0xD8) reactive   resource(0x138) output
read(0x168) jitter         read(0x170) scale         read(0x178) render size
read(0x180) upscale size   read(0x190) frame ms      read(0x194) pre-exposure
read(0x198) reset          read(0x1AC) dispatch flags
```

That struct is the FSR API's. It has **no** normals, roughness, albedo, specular
or hit-distance members — those are not part of the FSR3 upscaler description at
all. So the RR superset cannot be fed from the one place the layer sees the
title's upscaling. The layer is not "missing a wire"; the wire it would need is
not on the connector.

## 3. The Streamline integration cannot load or evaluate RR

`crates/larp-gpu/src/slfg.rs` is the whole Streamline integration (re-exported as
`larp_hle::slfg`, `crates/larp-hle/src/lib.rs:61`). It exists for DLSS frame
generation and Reflex only:

- `slfg.rs:228` — `const PLUGINS: [&str; 4] = ["sl.common.dll", "sl.dlss_g.dll",
  "sl.reflex.dll", "sl.pcl.dll"];` — **`sl.dlss_d.dll` is not here**, so
  `find_runtime` (`slfg.rs:241-253`) never looks for it and `init` never loads it.
- `slfg.rs:297` — `let features = [abi::FEATURE_DLSS_G, abi::FEATURE_REFLEX,
  abi::FEATURE_PCL];` — RR is never in `slInit`'s feature list.
- `slfg.rs:122-135` — the `Sl` struct resolves `set_constants`, `set_tag_for_frame`,
  `get_feature_function`, … but **not** `slSetFeatureLoaded` and not
  `slEvaluateFeature`, so even if a plugin were present there is no code path to
  load or evaluate an RR feature.
- `crates/larp-gpu/src/slfg/abi.rs:64-68` — the feature constants stop at
  `FEATURE_DLSS = 0`, `FEATURE_REFLEX = 3`, `FEATURE_PCL = 4`, `FEATURE_DLSS_G =
  1000`; there is no `FEATURE_DLSS_RR`. The FFI types for the two missing calls
  exist but are unused (`abi.rs:650-652`).
- The ABI's buffer list (`abi.rs:70-78`) has depth, motion vectors and exposure,
  but no normals/roughness/albedo/specular buffers either.

So "swap the upscaler" is not a small change here: the upscaler is NGX-based and
RR is a Streamline feature, and the Streamline half of the codebase was never
built for a super-resolution (let alone RR) evaluate.

## 4. Where the extra buffers live in this title, and why they are unreachable

The buffers do exist inside the title's pipeline: the layer has hand-written
SM 6.6 replacements for the GBuffer-shading pixel shader and for the GI
temporal pass, and those write exactly the RR inputs:

- `shaders/replace/b0e293b1b8fa5a77.pixel.hlsl:413` — *"Specular reflectance
  (target2.xyz) and diffuse albedo (target0.xyz)"*, with the 24-bit octahedral
  **normal** packed at `:402-411` and roughness blended alongside
  (`shaders/replace/prop_foliage_gbuffer.hlsli`).
- `shaders/replace/34fb51b8a0312e82.compute.hlsl:1` — *"Temporal GI reprojection &
  accumulation (diffuse, specular, translucent, half-res RGB565)"* — the title's
  own **denoiser/accumulator**, the pass RR would have to replace.
- `shaders/replace/2dc364df5d3278b8.compute.hlsl:88` — the ray/projection pass
  (`reconstruct_ray`).
- `crates/larp-gpu/src/indirect.rs:520` — the layer even names a denoise shader
  by hash (`DenoiseShadowMaskLDSPacked`), but only to schedule its indirect
  dispatch.

The problem is that all of this is **per-shader and inside the title's own
resources**. Nothing in `crates/larp-gpu` classifies a host resource *pointer* as
"world normals", "roughness", "diffuse albedo", "specular albedo" or
"specular hit distance": a repo-wide search for those roles finds only shader
comments and non-graphics hits (e.g. `primitive.rs` "subnormals", `rt.rs`
per-lane normals). There is no GBuffer role table, no resource-role tagging, and
no host-side object that holds these buffers. The title's denoiser runs *before*
its upscaler, so by the time the layer sees the FSR upscale dispatch the
denoising has already happened and only the denoised colour remains.

RR is also in the wrong place structurally: it is meant to replace the denoiser.
This layer sees the title's denoise/GI dispatches as *translated shaders*
(`shaders/replace/…`, `shader_replace.rs`), not as a step it owns, so there is no
seam at which to substitute an RR pass.

## 5. Corroboration

- `docs/merge-instructions.md:313` still lists *"Ray Reconstruction (`rr/` +
  `rr/convert.rs` persistent descriptor heap ring)"* as an item to merge — it is
  not present in this tree (a repo-wide search for `RayReconstruction`,
  `dlss_d`, `nvngx_dlssd` finds nothing but unrelated hits).
- `docs/merge-instructions.md:292` and `crates/larp-gpu/src/cardmem.rs:336-345`
  show the intended shape: `UPSCALER_ROOM` gated on *"FG/RR active"*, but the
  code gates it on `fg_active()` only — RR was never wired in.

## 6. What was implemented instead

Because RR cannot be enabled honestly, `LARP_RR` is a **reported-only** switch:

- `crates/larp-gpu/src/rr.rs` — `asked()` (env parse via `larp_core::switch`:
  `1`/`on`/`true`/`yes` on, everything else and unset off), the pure `verdict()`
  gate, the `MISSING` line, and `report()`, which warns once.
- `crates/larp-gpu/src/lib.rs` — `pub mod rr;`; `crates/larp-hle/src/lib.rs`
  re-exports it as `larp_hle::rr`.
- `apps/larp/src/mods.rs` `load_all` calls `larp_hle::rr::report()` once, before
  the title starts: an enabling `LARP_RR` produces exactly one
  `tracing::warn!(switch = "LARP_RR", …)` naming the missing buffers and DLLs,
  and nothing else changes. Unset/off is a no-op, so DLSS, FSR, DittoSR, XeSS and
  DLSS-G behaviour is untouched.
- `docs/environment-variables.md` documents the switch.

## 7. Minimal patch outline that would make RR work

This is genuinely multi-part work; the outline below is the shortest honest path.
It assumes an opt-in `LARP_RR` and that the three frame-generation paths stay
byte-for-byte as they are when the switch is off.

**A. Carry the missing buffers to the host.** The hard part, and the reason this
is not a flag.

1. Add a resource-role registry (a new `crates/larp-gpu/src/rr/roles.rs`, or a
   table beside `texture.rs`): map a `This` (host resource) to a role
   (`WorldNormal`, `Roughness`, `DiffuseAlbedo`, `SpecularAlbedo`,
   `SpecularHitDistance`, `NoisyRtsColor`). Populate it where the layer already
   knows the role:
   - `shaders/replace/b0e293b1b8fa5a77.pixel.hlsl` writes target0/1/2 through
     known RTV slots: capture those RTVs at that program's draws
     (`crates/larp-gpu/src/draw.rs`, the pass where the GBuffer pixel shader is
     bound) into the registry.
   - the RT GI/denoise passes (`shaders/replace/34fb51b8a0312e82.compute.hlsl`,
     `2dc364df5d3278b8.compute.hlsl`) name their inputs/outputs in their
     `.views`/UAV slots — capture the noisy GI colour and hit distance there.
   - invert the packed normal (`:402-411`) or ask the shader to emit a linear
     normal the first frame RR runs.
2. Keep the registry keyed per frame so stale pointers are never handed to RR.

**B. Load and evaluate the Streamline RR feature.** New, or an extension of
`slfg.rs`:

3. `slfg/abi.rs`: add `pub const FEATURE_DLSS_RR: u32 = 1001;` and the RR buffer
   type constants (`NORMALS`, `ROUGHNESS`, `DIFFUSE_ALBEDO`, `SPECULAR_ALBEDO`,
   `SPECULAR_HIT_DISTANCE`; see Streamline `sl_common.h`'s `BufferType`).
4. `slfg.rs`: when `LARP_RR` is on, add `"sl.dlss_d.dll"` to the required files
   (`PLUGINS`/`find_runtime`), add `FEATURE_DLSS_RR` to the `slInit` feature list
   (`slfg.rs:297`), resolve `slSetFeatureLoaded`/`slEvaluateFeature` in the `Sl`
   struct (`slfg.rs:122-135`), and `slSetFeatureLoaded(FEATURE_DLSS_RR, true)`.
5. Evaluate RR in the present/upscale path: at `dlss.rs:1568`'s `dispatch`,
   with RR on, tag the colour/depth/motion-vector/exposure resources plus the
   registry's normal/roughness/albedo/hit-distance resources for the frame token
   and `slEvaluateFeature(FEATURE_DLSS_RR, …)`, writing to the same output the
   DLSS path writes to (`dlss.rs:1718`'s `output`/`sharpen`).

**C. Denoiser and swap semantics.**

6. Decide per-frame whether to *also* run the title's denoiser (cheap fallback,
   RR gets denoised colour — wrong but harmless) or to skip the denoise/GI
   accumulation dispatches RR replaces (correct, and requires letting the
   replacements at `34fb51b8a0312e82`/`2dc364df5d3278b8` be suppressed). Start
   with "RR consumes denoised colour + GBuffer" and prove the RR API path first.
7. Make RR *replace* the DLSS/FSR upscaler for RT frames (do not run both), and
   extend `cardmem.rs:338` `placement_cap` to take RR into account as the
   upstream note intends.

**D. Gate and honesty.**

8. `rr::verdict()` becomes `Off`/`Enabled` instead of `Off`/`Unavailable`, and
   `MISSING`/`report()` are replaced by the real enable path — with a warning
   when the plugin, model or any registry input is missing, exactly as the rest
   of the layer does.

Until A–C exist, enabling RR would feed a driver feature undefined data, which
is worse than not having it; hence the report-only switch in §6.
