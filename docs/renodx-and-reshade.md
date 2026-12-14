# RenoDX / ReShade (optional, not bundled)

The group chat asks for "RenoDX integration". RenoDX is **not an engine feature** — it is a
ReShade add-on — and, more importantly, it is **game-specific**, so it cannot be integrated
into this runtime the way the other requests can. This note says why, and what to do if you
still want ReShade.

## Why RenoDX is not something we can add

RenoDX works by hooking **a particular game's own tonemapping shaders** through a
hand-written, per-game add-on file (`RenoDX.<game>.addon64`). That add-on has to know the
game's exact shader bytecode: which SRV holds the HDR scene colour, where the tonemapper
sits, what its constants mean. There is **no generic RenoDX** — every supported game has its
own add-on, maintained by hand.

This title has no RenoDX add-on (and one cannot be produced without reverse-engineering the
title's tonemapper, which is exactly what we do for other effects — a real project, not a
switch).

## The goal RenoDX chases is already covered here

People usually want RenoDX to stop a game's tonemapper from crushing highlights / producing
washed-out "fake HDR". This runtime already has a first-class path for that:

* **`LARP_HDR=1`** presents the swap chain in **linear HDR10 (PQ / BT.2020)** with
  `LARP_HDR_MAX_NITS` (peak) and `LARP_HDR_PAPER_WHITE` (SDR UI brightness) — the same
  linear-light output RenoDX would aim for, without a per-game hook.
* The title's own exposure is available live through the **Exposure** setting.

If HDR still looks wrong, that is a bug to fix in **`crates/larp-gpu/src/hdr.rs`**, not
something to paper over with a ReShade add-on.

## If you still want ReShade effects

ReShade (the host, with its own shaders — contrast, CAS, LUTs, etc.) can be installed beside
the runtime, but it is **not bundled** (its licence and the risk of it colliding with our own
DXGI/D3D12 handling make it opt-in):

1. Install ReShade **into the same folder as `larp.exe`** (`bin\`), choosing **Direct3D 12**
   at its prompt — it installs as `dxgi.dll`. If the runtime already loads a `dxgi.dll`
   wrapper there, use `d3d12.dll` for ReShade instead and leave `dxgi.dll` alone.
2. **Do not run ReShade's tonemapping/`RenoDX`-style HDR pass at the same time as
   `LARP_HDR=1`** — you would tonemap twice. Pick one:
   * engine HDR: `set LARP_HDR=1`, ReShade effects only (no HDR shader); or
   * ReShade HDR: `set LARP_HDR=0` and let ReShade do it.
3. If a frame-generation backend is active, install ReShade **before** it in the chain and
   avoid shaders that touch the swap chain (they fight frame generation).

`packaging\install-reshade.ps1` automates step 1 from a ReShade installer/zip you already
have; it downloads nothing.
