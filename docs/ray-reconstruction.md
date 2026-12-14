# DLSS Ray Reconstruction (`LARP_RR`)

`LARP_RR=1` answers the title's upscale with NGX's **Super Sampling Denoising**
(`NVSDK_NGX_Feature_SuperSamplingDenoising`, feature **13**, model
`nvngx_dlssd.dll`) instead of DLSS Super Resolution (feature **1**), feeding it the
G-buffer guides the title's own upscale does not carry to the host. It is **off by
default**; with it off every path below is a cached `false` and rendering is
unchanged.

This replaced an earlier report-only switch: the guides are not on the FidelityFX
dispatch, but they *are* in the title's G-buffer pass, and the layer can read that
pass's targets by the addresses its `OMSetRenderTargets` names.

## 1. The seam

The layer never uses Streamline for the upscaler. It hooks the title's FidelityFX
entry points (`crates/larp-gpu/src/dlss.rs`): `create_context` makes a `Context` and
`dispatch` answers `DISPATCH_UPSCALE`. That description carries colour (0x18), depth
(0x48), motion vectors (0x78), exposure (0xA8), reactive (0xD8), output (0x138),
jitter (0x168), sizes (0x178/0x180), the reset (0x198) and the dispatch flags (0x1AC)
— and nothing else. The guides come from the title's G-buffer pass instead.

```
draw.rs set_targets ──► rr::gbuffer::bound   (address + view format per slot)
                              │  matches LARP_RR_GBUFFER's pass description
                              ▼
                        SizeCache: newest binding per size, per frame
                              │
dlss.rs dispatch ──► rr::gather ──► rr::convert::record (compute pass into RGBA16F guides)
                              │                    │
                              │                    └► persistent descriptor-heap ring
                              ▼
                  NGX feature 13 evaluate (or DLSS SR when the guides are missing)
```

## 2. Where the guides live, and how they are found

`rr::gbuffer` watches every `OMSetRenderTargets` the title makes (from
`draw.rs::set_targets`, only while `rr::watching()` — the switch is on or a probe
runs). A binding is the configured pass when:

- every slot matches the description's format (a `_` slot must be null),
- the depth view is set,
- the slots the description *names* (albedo, specular, normals, roughness, and
  `specmv` where given) are all live and at one size.

The built-in description is the one the title uses:

```
pass:29/28/28/28/34/28,albedo:0,specular:2f0sq,normals:1oct24,roughness:1gloss
```

— six targets at `R8G8B8A8_UNORM_SRGB` (29), `R16G16B16A16_FLOAT` (28) ×3,
`R16G16_UNORM` (34) and `R16G16B16A16_FLOAT`; albedo in slot 0, specular F0-squared
in slot 2, 24-bit octahedral normals in slot 1 with gloss in its alpha. `LARP_RR_GBUFFER`
replaces it (`pass:<f>/<f>/…`, `albedo:<slot>`, `specular:<slot>[f0|f0sq]`,
`normals:<slot>[oct24]`, `roughness:<slot>[a|gloss]`, `specmv:<slot>`; `none` turns
detection off). `LARP_RR_PROBE=<frames>` (`1` → 120) dumps every binding — formats,
sizes, depth — to `%TEMP%\rr-gbuffer-probe.txt` (or `LARP_RR_PROBE_DIR`), so a new
scene or build can be described from the log rather than guessed at.

A binding stays fresh for four frames (`LARP_RR_FRESH_FRAMES`, only ever shorter): the
title's fades may reuse last frame's G-buffer for a few frames, and the guide must not
be older than that.

## 3. The conversion pass

`rr/convert.rs` records one compute dispatch into the title's own list, immediately
before the upscaler's:

- **diffuse albedo** — the target's RGB, through an sRGB SRV where the backing is
  typeless (linearized by the hardware);
- **specular albedo** — `EnvBRDFApprox2(F0, roughness², N·V)`, with F0 squared
  pre-squared back (`x²(2−x²)`);
- **normals + roughness** — 24-bit octahedral normals decoded and normalized,
  `roughness = 1 − gloss` where the map says gloss, packed into alpha when the map
  says `a`;
- **reactive mask** (`R8_UNORM`) from the colour's luma, only when a colour input
  exists (the title's own reactive mask, when it names one, wins);
- **hit distance** (`R16F`), resampled, only when a hit-distance texture was noted.

Unwritten texels are `0.5` grey for albedo (never black), zero specular and a zero
normal. The pass is compiled once per `Kinds` (oct24 / gloss / packed / specular
kind) with `D3DCompile`; guide textures are made once per render size, and the
shader-visible descriptor heap is a **ring**: a slot's token is held by the list that
names its views (`HostList::hold`) until that list has run, so a slot whose token only
the ring holds may be rewritten. The ring starts at six slots, doubles into a new heap
when every slot is in flight, and past 48 slots a conversion takes a heap of its own.
Guide textures are accounted in `hostmem::Pool::RayReconstruction`.

## 4. Feature 13, and the fallback

`dlss.rs` makes the RR feature in its own slot (`Context::rr_feature`), keyed by the
render/output size, auto exposure and the map's packed flag. Its creation sets
`DLSS.Denoise.Mode=1`, `DLSS.Roughness.Mode=<packed>`, `DLSS.Use.HW.Depth=1` and the
`RayReconstruction.Hint.Render.Preset.*` hints (`LARP_RR_PRESET`, letters A–G/J–M or
a number, F by default); it is available only when
`SuperSamplingDenoising.Available == 1` **and** `nvngx_dlssd.dll` is found (loaded,
beside the program, on `LARP_DLSS_PATH`, or in the working directory).

Each dispatch evaluates RR with `DLSS.Input.DiffuseAlbedo`,
`DLSS.Input.SpecularAlbedo`, `GBuffer.Normals`, `GBuffer.Roughness`,
`DLSSD.SpecularHitDistance`, `GBuffer.SpecularMvec`, `DLSS.Input.Bias.Current.Color.Mask`,
`WorldToViewMatrix` and `ViewToClipMatrix` beside the usual inputs.

On any frame the guides are missing, `rr::gather` returns `None` and the ordinary
DLSS SR feature upscales that frame — transparently, except for one `warn!` per
distinct reason (`used`/`fell_back` counters included):

- `colour input is not HDR` (the guides are only meaningful on the HDR path);
- `G-buffer <pass> not yet seen`, or `G-buffer size WxH != render WxH`;
- `G-buffer <pass> not bound in the last N frames` (a fade or a cut);
- `<slot>: texture released` / `no host copy` / `smaller than render`;
- `LARP_RR_GBUFFER invalid: …`, `LARP_RR_GBUFFER=none disables G-buffer detection`;
- `NGX could not create the Ray Reconstruction feature`;
- `NGX EvaluateFeature refused Ray Reconstruction (0x…)` — after 30 consecutive
  refusals the switch gives up for the run (`status()` says so) and SR stays.

Switching between the two denoisers resets NGX's history once (a camera cut's reset
is passed through as well).

## 5. What is not wired yet

Two inputs of the reference implementation need an observer of the title's own
programs, which this tree does not have (VODKA's `draw.rs` `observe_rr_dispatch`,
keyed by shader hash):

- **the camera view** (`rr::note_view`): without it the conversion uses its fixed
  `N·V = 0.5` for `EnvBRDFApprox2`, which is what the reference falls back to when the
  camera is absent (`LARP_RR_CAMERA`, `LARP_RR_TRANSLATION` therefore change nothing
  here yet);
- **the specular hit distance** (`rr::note_hit_distance`): the guides pass no hit
  distance, and NGX treats it as optional (the map's built-in `specmv` slot, when the
  title has one, still reaches `GBuffer.SpecularMvec`).

Both hooks exist with the reference's signatures and tests, so wiring them is a hook
where a dispatch's constant-buffer view and a texture view are already resolved
(`draw.rs`) plus a call, not a change to this module.

## 6. Tests

`cargo test -p larp-gpu` covers the pure parts: the switch words
(`1`/`on`/`true`/`yes` on, everything else off), the G-buffer description parser and
its rejections, the built-in map's shape, the guide decision and each of its fallback
reasons, the ring's slot discipline and growth, the per-size target reuse, the
shader's optional-write flags, the 24-bit octahedral decode, the preset table, and the
camera-view matrix. The conversion program itself is compiled from its HLSL in a test
(`FXC cs_5_1`), so a shader edit cannot pass unnoticed.
