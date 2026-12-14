# `larp-more-better` full source vs ours — what we do not have

Source obtained 2026-12-14 at `C:\Users\Administrator\Desktop\New folder (2)`: a full Rust
workspace (same crate layout, 450 `.rs`, no `.git`). Inventory only — nothing here is ported
yet. Verified by file-by-file comparison against this repo (2026-12-14, HEAD `b45ea00`).

## Provenance — verified

His engine is built on **our LarpCeption source**, not a clean copy of it:

- All **70** of our `shaders/replace` sources are present in his tree, identical after
  line-ending normalisation — including our handwritten sun-shadow form
  `191ecaed66eea3b1` and the 7 shadow-atlas shaders from our #3096 port. His set is our
  70 + 203 more (273 sources; `BUILD.txt` declares 100 unique replacement hashes).
- **324** shared files are byte-identical to our current tree (core crates included).
- He is **not on our current main**: he has no `LARP_SOUND_THREADS`/MMCSS audio fix, no
  `LARP_SHADOW_RESET_ONCE`, `LARP_ANTILAG2`, `LARP_OPT_RECORD_PRIORITY`,
  `LARP_DEPTH_OF_FIELD`, `LARP_STREAM_BUDGET` or `LARP_VRAM_GOVERNOR`. Sync window is
  around 2026-12-12/13 (has #3096, pre-dates the shadow-reset flag).
- His `BUILD.txt` (v0.4.1) names `engine_base_commit=4285770…`, `engine_commit=ba57a1d…`,
  `release_commit=62f413b…`; none exist in our repo, `larpalpatin/LarpCeption`,
  `larpcity/larp`, his public repo, or the other candidate repos — a private/unpublished
  engine line, merged with larpcity's Wave 7 / Stage 8, the Frontier launcher and VISE 0.3.1.
- Consequence: the 203 extra shaders are *his additions on top of our set*; our 70 need no
  porting. His 132 non-shader additions break down as **45 Frontier launcher files**
  (1.30 MB), **86 engine files** (larp-shader 49 / 882 KB, larp-gpu 26 / 472 KB,
  larp-core 3 / 148 KB, apps/larp 6 / 61 KB, larp-hle 2 / 32 KB), and 1 packaging file.

## Scale

| | Ours | Theirs |
| --- | --- | --- |
| Files (excluding `target/`, `third-party/`) | 598 | 862 |
| Only on one side | 71 | 335 |
| `shaders/replace` sources | 70 | **273** |
| `.rs` in `crates/larp-gpu` | 156 | 176 |
| `.rs` in `crates/larp-shader` | 74 | 102 |
| `.rs` in `crates/larp-core` | 9 | 12 |
| `.rs` in `crates/larp-hle` | 62 | 64 |
| `.rs` in `apps/larp` | 27 | 32 |

## Ray Reconstruction — completes the two inputs our port leaves unwired

Our RR (`crates/larp-gpu/src/rr.rs`, from VODKA) is missing the camera view and the
specular hit distance. Theirs has them, in a different architecture (ported from
DropItLikeItsHot — `dilih-gpu` `streamline/`).

* **`crates/larp-gpu/src/rrhit.rs` (42 KB)** — the reflections' hit distance for
  `DLSSD.SpecularHitDistance`: how far each reflected ray went, so the denoiser moves a
  reflection with its own depth (less smear) and keeps mirror-like ones sharp. Read from the
  title's reflection temporal resolve (`CS_TemporalResolve2_Opaque_FrameStatistics`,
  `71883e40620a567a`): view 16 dwords into its second root table is an RGBA16F texture whose
  active region holds the signed world-space hit distance in red, written by
  `CS_SpatialFilter(_Std)`. Half resolution (console / GI-High) keeps the region in the
  top-left quarter.
* **`crates/larp-gpu/src/rrdecode.rs` (27 KB)** — the RR guide **decode pass**: the title's
  G-buffer holds albedo as sRGB, normals as 24-bit octahedral bytes beside smoothness, and
  specular encoded; this compute shader writes linear albedo, world normals + packed
  roughness, and linear specular albedo into our RGBA16F textures.
* **`crates/larp-gpu/src/gbuffer.rs` (7.9 KB)** — the G-buffer watcher: `[29, 28, 28, 28, 34,
  28]` + depth, formats `RGBA8 sRGB`, `RGBA8 x3`, `RG16F`, `RGBA8`; declared by 5,427 opaque
  deferred pipelines (`known-pipelines.bin`).
* `crates/larp-shader/tests/rr_temporal_and_determinism.rs` (12.7 KB) — their RR tests.

## HDR / tone mapping (the "RR + HDR" item)

* **`crates/larp-gpu/src/tonemap.rs` (16.8 KB)** — native HDR tone mapping and grading before
  the interface: replacements of the final composite (`PS_Composite*`,
  `shaders/replace/7c649c422f6208e4.pixel.hlsl`) and of the PQ output's highlight shoulder
  (`6c948c6e56430fb7.pixel.hlsl`) read their settings from the layer's `b13 space50` 16 dwords
  (`LAYER_CONSTANTS_REGISTER`). From `sov87/hdr-larp` (GPL-3.0) / RenoDX `RenoDRT`
  (clshortfuse, MIT) — i.e. what the RenoDX request was really after, done in-engine.
* **`crates/larp-gpu/src/hdrauto.rs` (6.5 KB)** — switches Windows HDR on for the game when
  the monitor can show it and Windows has it off, restores it when the game ends; after RHI's
  `HdrAutoToggle`. `LARP_HDR_AUTO=0` leaves it alone.
* **`crates/larp-gpu/src/hdrshot.rs` (17.6 KB)** — HDR screenshots.

## Shader backend / compiler

* **`crates/larp-shader/src/emit/bitcode/`** — a whole structural backend we lack:
  `lds_preload.rs` (139 KB), `load_vec.rs` (74 KB), `mesh_fold.rs` (60 KB), `structural.rs`
  (40 KB — `W5-T253-BYPASS` sinks `t253` shift chains into a heap diamond;
  `W5-RAYQUERY-DEAD-LDS` strips unread groupshared), `opt/cbv_remat.rs` (17 KB),
  `opt/finite_legacy_mul.rs` (97 KB), `opt/flm_bounds.rs` (28 KB), `opt/gfx_flow.rs` (16 KB),
  `opt/mesh_fold_v2.rs` (20 KB), `opt/pressure.rs` (13 KB), `opt/trial.rs` (3 KB).
* **`crates/larp-shader/src/emit/by_hash/tune_table.rs` (40 KB)** +
  `crates/larp-shader/shader_tune_table_w4.json` — per-program tuning table.
* `crates/larp-shader/src/emit/const_fold.rs` (4 KB), `src/ir/tests.rs` (17 KB).
* Their test set is much larger (`smt_verify.rs` 116 KB, `reflection_filter.rs`, `shadow_tile_count.rs`,
  `mesh_fp16_io`, `rayquery-dead-lds`, `cs-s23-rtas-raw-flag`, …).

## GPU / submission / caches

* `crates/larp-gpu/src/pipeline/cs_canon.rs` (54 KB), `gfx_canon.rs` (20 KB), `dual.rs`,
  `replaced.rs` — pipeline canonicalisation/dedup (PSO cache work).
* `crates/larp-gpu/src/host/sendprep.rs` (32 KB) — group-wise submission pipelining
  (`LARP_SENDPREP=0`, default off), `slow_submit.rs` (23 KB), `submit_batch.rs`,
  `submit_workers.rs`.
* `crates/larp-gpu/src/heapfeed/fastcopy.rs` (18.9 KB).
* `crates/larp-gpu/src/descriptor/table_memo_tests.rs` (66 KB) + `kept_view_tests.rs` — table
  memoization work.
* `crates/larp-gpu/src/drivercache.rs` (39 KB) — trims NVIDIA `DXCache\*.nvph` mapped views
  after warmup (`LARP_DXCACHE_WS_TRIM`, default off; claims 10–18 GB working set).
* `crates/larp-gpu/src/t4.rs`, `w4.rs`, `bubbles.rs`, `monitor.rs`, `uber_dump.rs`,
  `uber_guard.rs`, `uber_spec.rs`, `barriers/scope_hardware_test.rs`.

## CPU / runtime / HLE

* `crates/larp-core/src/thread_policy.rs` (75 KB) — SMT-aware thread priority and soft CPU-set
  policy (`LARP_SMT_POLICY`); `flight.rs` (39 KB); `large_pages.rs` (34.6 KB).
* `apps/larp/src/` — `cpu_guard.rs`, `hair.rs`, `thread_policy.rs`, `vehlock.rs`,
  `rage_opt/priority_scan.rs`, `rage_opt/rt_collector.rs` (bounded cache-line lookahead for the
  serial RT scene collector).
* `crates/larp-hle/src/rtultra.rs` (19.9 KB) — RT Ultra Q3 guards: NaN in 5 degenerate
  roughness/remap vectors, keeps `+0x6B4DF58` (`SR_UPSCALE`) in sync with the GI tier
  (8x8 blue/purple dot grid on cars), clears aliased tile-list pointers before `SR_DESTROY`
  (double-free). From `sov87/larp-rt-ultra` 2.0.0.
* `crates/larp-hle/src/modules/audio/device.rs` (11.9 KB).

## What we have that they do not

`rr.rs` + `rr/convert.rs` + `rr/gbuffer.rs` (our VODKA-based RR), `antilag.rs`, `pressure.rs`,
`skodar/` (Skodar FG), `emit/postfx.rs` (DOF-off strips), `apps/larp/src/rain.rs`, our
`docs/`, `packaging/` (launchers, `make-release.ps1`, the shader-replace guard), CI
workflows and the 5 CPU-variant builds, and PGO data.

## Suggested order if we port

1. `rrhit.rs` + `rrdecode.rs` (+ their `gbuffer.rs`) — completes RR (our only missing inputs).
2. `tonemap.rs` + `hdrauto.rs` + `hdrshot.rs` — real in-engine HDR instead of RenoDX.
3. `rtultra.rs` Q3 guards — verified visual bugs (NaN roughness, dot grid, double-free).
4. `pipeline/{cs_canon,gfx_canon,dual,replaced}.rs` and `descriptor` table memo — PSO/cache wins.
5. `host/sendprep.rs`, `heapfeed/fastcopy.rs`, `drivercache.rs` (all default-off or trim-only).
6. `emit/bitcode/*` + `tune_table` — largest, needs A/B measurement before trusting.

Note: their RR is DropItLikeItsHot-shaped and ours is VODKA-shaped; porting the hit-distance
and decode paths needs adapting to our `rr.rs`, not a copy.
