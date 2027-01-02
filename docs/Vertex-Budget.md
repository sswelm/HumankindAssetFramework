# The GPU Vertex Budget — how many custom models you can add

The real limit on custom models is **not download size** (that compresses ~5:1 in the shipped
bundle; a 190 MB bundle zips to ~69 MB, and mod.io's soft limit is 100 MB with generous headroom
above). For **unit models** the real limit is a **GPU vertex buffer** the game packs every skinned
mesh into — this page records what that buffer actually is, measured live, and how to budget against
it. But it is only one of THREE separate draw-budget systems (units / districts / terrain), each
limiting something different — terrain, notably, stores **no vertices at all**. The full map is in
[Three pipelines, three different budgets](#three-pipelines-three-different-budgets--the-map-of-every-draw-limit)
below; the sections in between are the unit pipeline's detail.

## The mechanism (decompiled: `Amplitude.Graphics.FxComponentMeshContentManager`)

- Skinned pawn meshes are packed into **shared GPU buffers, one per "content layer."** Each layer has a
  vertex buffer, an index buffer, and a mesh registry (`FxOneMeshStruct[]`), filled by a running
  `currentVertexIndex` / `currentIndexIndex` / `currentMeshAddedCount` cursor.
- **Instancing makes copies free.** Rendering is `DrawMeshInstancedIndirect` — each **unique mesh is
  stored once** and drawn for every pawn of that type. 1 tank or 100 tanks of the same type = **one**
  entry. Units on screen are irrelevant to the budget.
- **Overflow is silent.** When the cursor would exceed a buffer, the manager logs
  `"Unable to store mesh … vertex buffer is not large enough"` and **drops the mesh** — you get
  missing / see-through geometry in-game (this is the vanished-rotor-mast class of bug), never a crash.
- The `baseVertexBufferSize = 100000` / `baseIndexBufferSize = 250000` / `maxMeshCount = 256` constants
  in the decompiled source are only **default initializers** — at runtime the game sizes the layers
  **far larger** (see measured values below). Do not trust the source defaults; measure.
- **There is NO hard per-mesh cap in practice.** Each layer carries a `maxMeshTriangleCount` — a
  per-mesh triangle ceiling whose overflow is even nastier than the buffer's: quads beyond it are
  **silently truncated at encode** (`FillIndexBufferContentFromQuad` clamps to the cap) — the model
  renders with holes and *nothing* is logged. But the shipped layer data sets it to **0 = unlimited on
  every layer** (verified live), so a single unit's practical limit is simply the free space left in
  the shared pool.

## Measured live (F8 window — the always-on "GPU mesh buffer (live)" readout, a Contemporary-era save)

Three layers exist; custom models land in the pawn layer (`FXMeshLayerIndex = 2`):

| layer | name | vertices | indices | meshes | maxTris/mesh |
|---|---|---|---|---|---|
| 0 | `Visual` | 2,995,550 / **3,000,000** (99%)¹ | 5.73M / 9M (63%) | 4606 / 8000 | unlimited |
| 1 | `Emitter` | 2,700 / 10,000 (27%) | 10k / 90k (11%) | 20 / 2000 | unlimited |
| **2** | **`MeshWithSkeletonParticleIndexBuffer`** ← **custom models** | **694,126 / 1,000,000 (69%)** | 1.48M / 6.5M (22%) | 695 / 2500 | unlimited |

¹ before `DistrictBufferHeadroom`; with the district headroom set it reads e.g. 5,000,000.

**The pawn-layer ceiling is ~1,000,000 vertices / 6,500,000 indices / 2,500 meshes** — 10× the source
default. Vertices are the binding constraint on the vanilla sizes (69% used vs 22% indices / 28% mesh slots);
once the vertices are raised, the indices become the wall — see
[How far the pawn pool stretches](#how-far-the-pawn-pool-stretches-measured-2026-11-13). Layer 0
`Visual` is the shared **building/district** buffer (the district axis draws from it), unrelated to
your unit models.

## Raising the ceilings — `[Buffers] BufferOverrides`

All four limits are plain fields set at layer creation, and the plugin can override any of them
(same Harmony seam as `DistrictBufferHeadroom`, generalized):

```ini
[Buffers]
BufferOverrides = MeshWithSkeletonParticleIndexBuffer:verts=+1000000,idx=+2000000,meshes=+1000
```

- Format: `<layerName>:verts=+N,idx=+N,meshes=+N,maxtris=N`, semicolon-separated for several layers.
  The key names **one layer exactly** (case does not matter); a trailing `*` makes it a prefix. Until
  2026-10-31 the key was a substring, and `MeshWithSkeleton` enlarged the unrelated layer of that name
  (700k → 3.7M vertices of VRAM for nothing) beside the pawn layer. `verts`/`idx`/`meshes` **add** to the
  buffer sizes; `maxtris` **sets** the per-mesh cap absolutely (0 = unlimited). Layer names come from the
  Mesh Budget dump (Shift+F8); the pawn layer is `MeshWithSkeletonParticleIndexBuffer`.
- Applied once at layer creation (next launch); the confirmation is logged as
  `[Buffers] '<layer>' baseVertexBufferSize: 1000000 -> 2000000`. A field that does not parse is logged
  as `[Buffers] BufferOverrides, NOT applied: …`, and a key that names no layer is logged once the layers
  exist, with the list of layers — a typo no longer enlarges nothing in silence.
- `idx` stops at **16,777,216**: the encoded mesh handle packs the start index into 24 bits, unmasked,
  so a larger index buffer would corrupt the particle-count byte rather than clamp. The plugin clamps
  there and says so, including a base size enlarged before this hook or an explicit `idx=0` entry. Additions cannot
  wrap into negative sizes, and a subtraction that would create a nonpositive buffer is refused. Malformed signs
  and negative `maxtris` values are reported instead of silently changing the configuration.
- Cost is memory on **both** sides, allocated in full at launch whether or not models fill it. A pawn vertex
  is **36 bytes** (`FxMeshContent.VertexDataPosUVNormalTangentBones`: position 12, UV 8, packed normal 4,
  packed tangent 4, bone indices 4, bone weights 4 — `Marshal.SizeOf` on the game's own assembly,
  2026-11-13) and an index is 4 bytes. The layer's buffers are CPU-writable: the engine keeps a managed copy
  (`WriteContent`) beside the GPU buffer and never releases it, and the plugin's re-uploads depend on it.
  So `verts=+1000000` = **+36 MB VRAM and +36 MB RAM**, `idx=+2000000` = +8 MB of each. The sizes are
  computed from the record and the allocation code; the process's memory before and after was not measured.
  (Until 2026-11-13 this page said ~28 B and VRAM only, and another passage said ~48 MB per million;
  neither was a measurement.) The shader reads buffer sizes dynamically, so the change is transparent.

**Refusals are reported when registration happens.** `[Buffers][DROPPED]` names the mesh, layer, pre-registration
fill and reason. A full mesh table throws before the engine returns, so the watcher observes that exception too
and preserves it. A capacity refusal forces the pawn budget alarm to FULL even when the fill cursor did not move.
An encoder/data refusal asks for mesh inspection instead of a larger buffer. F8 and Shift+F8 count the refusals,
and the smoke test reports them. Counts belong to each actual layer's current buffer: rebuilding it clears stale
history, while copying its CPU array keeps failures and repairing a refused entry resolves it.

`bash tools/buffer_hook_drill.sh` exercises the real Harmony adapters and configuration hook in an isolated .NET
process with engine-shaped records, without a game launch or GPU allocation. The live in-game drop acceptance is
still a separate check. The drill also runs automatically in the push gate and CI, using the .NET SDK and public
reference assemblies; no Unity installation is needed for this drill.

With the override above, a **100k-vert hero unit is entirely practical** — the shipped default pool
already fits one today (~300k free late-game); the override just restores comfortable headroom for
the rest of the roster.

## How far the pawn pool stretches (measured 2026-11-13)

**The index buffer is the wall, not memory.** The vertex buffer has no packing limit (`StartVertex` is a
full 32-bit field); the index buffer stops at 16,777,216 (above). How many vertices of models that is
depends on the roster's indices per vertex:

| roster | vertices used | indices used | indices per vertex |
|---|---|---|---|
| vanilla + the early ENC set (the table above) | 694,126 | ~1.48M | ~2.1 |
| 2026-11-13, with the large ENC models (806 meshes, incl. a 149k-vert battleship) | 3,547,067 | ~6.94M (73% of 9,500,000) | ~1.96 |

At ~1.96 the index ceiling is reached at about **8,500,000 vertices** of models. Past that a larger vertex
buffer holds nothing more. The largest useful pair on the vanilla sizes (1,000,000 / 6,500,000) is therefore

```ini
[Buffers]
BufferOverrides = MeshWithSkeletonParticleIndexBuffer:verts=+7500000,idx=+10277216,meshes=+1000,maxtris=0
```

| pawn pool | vertices | indices | VRAM | RAM (the CPU copy) |
|---|---|---|---|---|
| vanilla | 1,000,000 | 6,500,000 | 36 + 26 = 62 MB | 62 MB |
| the maximum pair above | 8,500,000 | 16,777,216 | 306 + 67 = 373 MB | 373 MB |

So the whole stretch costs about **+311 MB of VRAM and +311 MB of RAM** over vanilla — small beside the
game's own use, noticeable on a 4 GB card. What it does **not** change: the 16,320 quads per fragment (the
per-mesh limit in the map below), and the mesh table (`meshes=`), which has its own count.

Status: the ratio and the fills are read from F8 and the `[Buffers]` log lines of a live session at
`verts=+3000000,idx=+3000000`. The maximum pair itself was set on 2026-11-13 and **has not been launched
yet**; on the first start the log should read `baseIndexBufferSize: 6500000 -> 16777216` with no clamp note.
The ratio is this roster's, not a constant: read your own from F8 before sizing.

## Fewer indices for the same model - "Pack mesh for the game" (2026-12-24)

Once the index buffer is at 16,777,216 the only thing left to change is what a model costs. The game does not store
triangles: it stores **quads**, four indices each, and the SDK makes them when the skeleton is baked
(`BuildStripificationQuad`). It walks the triangles in their stored order and gives each one the lowest later triangle
that shares two of its vertex **indices**; a triangle that finds none is a quad by itself. So a mesh of T triangles
costs between T/2 and T quads, and two things push it up that the bake can undo without changing the model:

- **the order** - the first-come pass takes a partner another triangle needed more;
- **copied vertices** - two vertices equal in every attribute but stored twice share no index, so the triangles on
  either side of them cannot pair.

Model Factory's **Pack mesh for the game** (off by default, per model) merges the vertices that are bit-for-bit copies
and stores the triangles so that the SDK pairs the largest set that can be paired. Triangles are only moved: the same
corners, the same winding, the same count. The bake compares reordering alone with reordering after merging copies
and prefers the result that uses fewer quads. It rejects changes that lose a correctly drawn triangle or introduce
an unexpected face. Pairing has a work limit for meshes with crowded edges.
The log says, per piece, what was gained (`packed for the game`), and after the skeleton bake every examined piece
is checked against the SDK's full quad index array. A mismatch **refuses the bake** and restores the previous one.

Measured 2026-12-24 with a one-off harness outside the repository, on the baked mesh assets of one project:

- **The port.** For all 267 mesh assets (60 models, props and flag pieces included) the port of the SDK's pass gave
  the `quadCount` the SDK had stored in the baked skeleton. Three of those index lists are kept beside the SDK's
  counts in `Tests/sdk_quad_counts.txt`, and the unit tests hold the port to them.
- **The gain**, with `QuadPairing.Pack` itself on what the box packs: the 259 body pieces of 54 of the registry's 75
  models (6,348,285 triangles). The other 21 models are animated and one mesh each, which the box does not pack.
  The figures move a little as models are re-baked (one was, between two runs of that day).

| | now | packed | change |
|---|---|---|---|
| quads | 3,564,895 | 3,477,484 | 2.45 % fewer |
| indices (four a quad, every mesh padded to 64 quads) | 14,291,456 | 13,942,784 | 348,672 fewer: 2.08 % of the ceiling |
| vertices | 7,197,740 | 7,059,215 | 1.92 % fewer |
| per model, quads | | | 0.9 % (UnmannedAerialVehicle) to 6.5 % (HandCrankedSubmarines); 2 to 4 % for 26 of the 54 |
| per model, vertices | | | none to 27 % (HandCrankedSubmarines), 21 % (MotorTorpedoBoats) |
| time | | | 3.9 s for the 259 pieces on .NET 8, 82 ms for the slowest; on Unity's Mono 0.5 to 1.0 s over MotorTorpedoBoats' eight bakes of 2026-12-26 (80,220 to 123,602 quads; the editor's log) |

257 of the 259 pieces changed and none refused its merge. Where merging two copies would make the SDK draw a triangle
wrongly - a sliver whose corners are copies, two triangles that would come to run one edge in the same direction -
those vertices keep a place of their own and the rest of the piece merges.

**What it does not do.** Most of the cost over the half is triangles whose shared corners differ in their **normal**
(a hard edge): one SailFrigate piece has 43,228 vertices for 27,457 triangles and 19,493 distinct positions. Sharing
vertices by position and UV alone would give 8.4 % fewer quads on that project - and would smooth every hard edge, so
the box does not do it. The Factory's *Normals: Recalculate* with a smoothing angle is the existing way to trade
shading for shared vertices; lowering *Reduce to ~tris* remains the large lever (a model's indices are about twice
its triangles). The box packs the body pieces a bake builds: not the flag piece of *Nation flag on the Flag part*, and
on an animated model only the fragments of a *Multi-fragment split* (an unsplit rig mesh is the importer's own; the
Console warns that the box did nothing). A piece that would still be over the 16,320-quad draw ceiling is left as it
is: the game clips the tail of the stored order, and a new order would clip scattered unpaired triangles instead of
the parts baked last.

Eight Bake Tests rows run the Unity half: five
on four meshes built by hand whose gain is certain (copies merged through the rebuild with every attribute compared
by value, two vertices in one place kept apart when only their V differs, a welded mesh re-ordered in place, nothing
merged beside vertex colours, a prediction for every piece), and three on a bake of a faceted grid. The rule of which
vertices are copies and the rebuild itself are `editor/PackMeshRules.cs`, held by the unit suite (2026-12-26). Seven
of the eight rows ran on 2026-12-26 in their earlier form; the eighth and the comparison by value are compiled, not
run yet.
The grid checks include rejecting a quad stream with the right count and different indices.

**Or take a model out of the game.** The Factory's **Disable in game** (Runtime section; the Animation Lab's
*Disable override*) makes the plugin skip a model before it loads anything of it: the original unit shows (or the
model of another pack that owns the pawn) and the model's meshes are not registered in this buffer. No re-bake -
Save settings and restart the game. That it frees the room is read from the plugin's code (the skeleton is loaded
for the merged list only); the F8 fill before and after disabling a model is the measurement, and was not taken yet (the game's load report of
2026-12-25 does list `DISABLED in the registry, not loaded (1): Hulk`).
A prop collection named in the plugin's `PropCollectionGuids` loads whatever the registry says. The game's log
(`[Uni] DISABLED in the registry, not loaded`) and `haf_load_report.txt` list the models that are off. With
`LoadOnFirstUse` (next section) a model without a unit in the game takes no room either, so the box then frees nothing for it.

## Load a model when its unit first appears (LoadOnFirstUse)

```ini
[Buffers]
LoadOnFirstUse = true
```

Off by default. Read when the models are registered: restart the game after changing it. Two runs in the game on 2027-01-01
(one late save, a short look at the map each time): in the first all units looked right, in the second F8 was read. Not seen yet: a unit type that first appears during
play, and a second game in one run.

At start the plugin stores every model of the pack in the pawn layer, whether a game has the unit or not. Measured on
the ENC pack of 2026-12-31 (baked skeletons, four indices a quad, every mesh padded to 64 indices), as a part of the
16,777,216-index ceiling:

| | of the ceiling |
|---|---|
| all 682 unit meshes of the game itself (vehicle and ship bodies: 2.8 %) | 5.9 % |
| the pack's 78 models | 84.7 % |
| - 33 models with a unit on the map in one late game | 35.4 % |
| - 45 models without one, stored anyway | 49.3 % |

With the setting on, a model is registered with its skeleton only. Its meshes are stored when a pawn definition that uses
it is loaded, which is when the unit first appears. By the numbers above that game would have filled about 41 % of the
index buffer instead of about 90 %. In both runs of 2027-01-01 33 models were stored and 45 kept waiting. In the second F8 read
42 % of the indices and 43 % of the vertices (on the same save without the setting the log reported 91 % of the indices).

What to know before switching it on:

- **During a game the buffer still only fills.** A long game that shows every unit ends where it is today. The buffer goes with
  its game: in the next one of the same run (another save, a new game) every model waits for its unit again. Read from the
  game's code and run in the drill below, not seen in the game; the log then says `the pawn layer was emptied with its game`.
- **A new unit type may cause a short hitch.** The layer sends its whole content to the GPU again after a mesh was added (up to
  373 MB at the maximum sizes). The log says what it cost: `[Buffers] '<model>' loaded on first use: ... ms` for
  storing the meshes, and `the pawn layer was sent to the GPU again ... ms on the main thread` for the upload. Units that
  are on the map when a save is loaded cost their time behind the loading screen: in the two runs of 2027-01-01 at most 172 ms
  a model, 1.6 and 1.3 s for all 33, and one upload of 77 and 94 ms.
- **A full buffer shows later.** A model that no longer fits is reported (`[Buffers][DROPPED]`) when its unit appears, not at
  start. Each mesh is stored or refused on its own, and the original unit does not come back: such a unit draws in part or
  not at all (read from the code, not seen in the game).
- **The fill and the smoke test cover the models seen so far.** A PASS does not say that the whole pack fits. Both say how many
  models are not stored yet; for the whole pack, read F8 once with the setting off.
- It covers the unit models of the registry. Props, projectiles, districts and the game's own units load as before. A model's
  skeleton that is also listed in `PropCollectionGuids` waits for its unit like the others: units that carry it as a prop and are
  loaded before then stay without it until the next game.

F8 and Shift+F8 say how many models are still waiting. The game's own meshes are left alone: of the 5.9 %, many bodies
are still drawn by the original unit beside the one that borrows its skeleton.

`bash tools/lazy_meshes_game_drill.sh` runs the hooks inside the installed game's own registration, load and upload code,
without a launch; it shows neither the picture nor the cost.

## What actually counts

**buffer used = Σ (vertices of each *distinct loaded model type*)** — independent of instance count.

Do not confuse that vertex total with Model Factory's **Reduce to ~tris** field. The field is a Blender triangle
ceiling; it is not a vertex target and there is no stable tris→verts conversion. UV seams, material boundaries, skin
weights, and import splitting can make the baked vertex count substantially higher than the triangle count. Use the
bake log for the model's actual `verts=` cost and F8 for the roster-wide total.

- **Not units on screen** — instancing; copies are free.
- **Not the whole catalog** — only meshes that are **loaded** register. The layer held 695 meshes while
  ~10 units were visible, so it's "loaded types," far more than what's on screen, but not everything
  possible. A roster unit that never loads in a given game costs nothing.
- **Diversity is the cost, weighted by size.** A wide variety of *lean* units is cheap; a few *heavy*
  unique types can cost as much as many lean ones.
- **Resizing a unit is free.** The [unit-size axis](Unit-Size.md) multiplies the vertex positions of a mesh the
  layer already holds — no new mesh, no new vertices. (A future per-instance variant that needs a *second* size of
  the same unit would have to clone the mesh, and that clone would cost its full vertex count.)

## The fill is roster-wide at load, not per-era

Originally we assumed "era-clustering": that a late-game save loads more of the roster at once. The
measurements say otherwise — **a brand-new game reads 701,866 verts (70%), virtually identical to a
Contemporary save's 694,126 (69%)**. The pawn pool is filled at load with (nearly) the full roster's
meshes, regardless of era. Consequences:

(This describes the default. With [`LoadOnFirstUse`](#load-a-model-when-its-unit-first-appears-loadonfirstuse)
the custom models are stored as their units appear.)

- **The baseline is ~700k everywhere** — you always budget against the same ~300k free, whether Era 0
  or endgame. No per-era relief, but also no late-game surprise.
- **Every model you add costs its verts in every game**, from turn 1 — that's roughly room for
  **7–10 more heavy (30–42k) types** or **~20 lean (~15k) ones** on the default pool, or set
  `BufferOverrides` (above) and stop worrying.
- **Leanness still compounds**: trimming each model 40k→15k more than doubles how many distinct types
  fit (see the weld / low-poly notes in the Factory manual).

## How to measure (in-game)

The plugin exposes the live buffer usage:

- **F8 window — the "GPU mesh buffer (live)" readout** shows every layer's fill (verts/idx/meshes/maxTris),
  updating live in the panel (no button needed). **Shift+F8** also logs the same to `BepInEx/LogOutput.log`
  (`[Budget]` lines).

Spawning 10 more of the same unit won't move the numbers (instancing — copies are free).

## Answered (previously open) questions

1. **When do meshes register?** At load, roster-wide: a fresh Era-0 game already reads ~70% — the same
   as a Contemporary save. Not on-demand per spawn, not per era - unless `LoadOnFirstUse` is on, for the custom models.
2. **Per-era unload vs accumulate?** Moot — the pool is filled up-front and stays ~constant. The real
   ceiling is "the whole loaded roster," identical in every era, and it's ~700k/1M with vanilla + the
   current ENC set.

## Three pipelines, three different budgets — the map of every draw limit

**There is no single "vertex limit" in this game.** Three separate rendering systems each budget something
different, and they fail the same way (silently not drawn) for different reasons. Everything below is
measured, not assumed:

| Pipeline | What is stored | Pool limit (shared) | Per-mesh limit | Raise it with |
|---|---|---|---|---|
| **Units (pawns)** | baked skinned meshes, one copy per TYPE (instances free) | **~1,000,000 verts** (pawn layer; ~700k used by the roster) | 16,320 quads per FRAGMENT (compiled shader stride) | `[Buffers] BufferOverrides` for the pool; the 0.5.7 **multi-fragment split** (both bake paths since 2026-09-20) for the per-mesh cap |

> **THE TWO CEILINGS PULL AGAINST EACH OTHER** (2026-09-20, the steam frigate). The split is the cure for the
> per-fragment quad ceiling, and it is paid for out of the pool: each chunk duplicates the vertices on its seam. How
> much depends entirely on where the cuts fall — that ship went 99,676 → **125,369 verts (+26%)** as four static
> fragments, but 99,676 → **100,648 (+1%)** as four animated ones. Read your own bake's `BAKED MESH` lines rather
> than assuming either figure. The pool is shared by every unit type, and when
> it fills the game stops uploading meshes entirely — **units and districts both stop drawing, with no error**. That
> day's buffer was already doubled to 2,000,000 by `BufferOverrides` and sat at 1,999,968; one static re-bake of one
> ship was the straw. Read the fill with **F8** (`L2 … verts %`), and raise the pool with
> `BufferOverrides = MeshWithSkeletonParticleIndexBuffer:verts=+2000000` (+36 MB VRAM and +36 MB RAM per million) before splitting a second
> large model. Reducing triangles pays both ceilings at once; splitting pays one by spending the other.
| **Districts / buildings** | baked static meshes in the shared `Visual` layer | **3,000,000 verts**, ~99% full late-game — the tightest real vertex wall | 255 sub-particles × PPC (PPC dynamic, auto-boosted since 0.5.7) | `DistrictBufferHeadroom` for the pool; `DistrictMeshDensityBoost` floor for the ceiling — [District-Visuals](District-Visuals.md) |
| **Terrain tiles** | **NO stored vertices at all** — `ProceduralTerrainRenderer` GENERATES the hex geometry on the GPU every frame (visibility kernel → repack → draw-procedural + tessellation) and throws it away | n/a — vertices are manufactured per frame | **10,000 visible hexagons** per frame (post-culling) and 800,000 draw commands, both plain ints on the technical-settings asset | `[Terrain] TerrainHexagonBufferMultiplier` (0.5.7, experimental — section below) |

The practical consequences:

- A **unit or district** that is "too detailed" starves a shared *vertex pool* — the cost is per distinct
  model type, paid at load, and VRAM buys it back.
- **Terrain** can never run out of vertices — when tiles stop rendering on huge maps, the suspect is the
  *visible-hexagon count* the visibility pass may emit, not geometry storage. Different disease, different
  medicine.
- Per-hex terrain DATA (altitude, biome, sculpt/river indices) is bit-packed in the const hex buffer — those
  masks bound *value ranges* (how many distinct terrain types, etc.), never vertex counts.

## Other engine ceilings — the terrain tile limit (community lead, UNVERIFIED)

Recorded 2026-09-13 after the multi-fragment unit split shipped (0.5.7): a community report (Discord)
says map **tiles beyond roughly 21,000 stop rendering**, that each tile draws as **3 parts**, and asks
whether the unit trick generalizes. Everything below is a **hypothesis on one probe session** — treat it
per the [Review-Backlog rules](Review-Backlog.md) (re-verify before acting), it is not a finding.

- **The number diagnoses itself**: 21,845 tiles × 3 parts = **65,535 — the 16-bit (ushort) ceiling**.
  That smells like an index/element count limit in the terrain pipeline, a *different species* from the
  units' 16,320-quad **per-fragment** clamp (255×64, pawn compute shader).
- **Round 2 (same day, deeper probe): the renderer is MANAGED after all.**
  `Amplitude.Mercury.Terrain.ProceduralTerrainRenderer` is C# — GPU-indirect (visibility/repack/draw
  compute kernels) but driven entirely from patchable code. Its `CreateOrResizeVisibleHexagonsBuffer` /
  `CreateOrResizeDrawCommandsBuffer` size their buffers from **two plain ints on the loaded
  `TerrainRendererTechnicalSettings` asset** (IL read, token-resolved; no clamp constant in the renderer).
- **Measured live** (the `[Terrain]` probe line, 2026-09-13): `VisibleHexagonsBufferSize = 10,000`,
  `DrawCommandBufferSize = 800,000`. **Not 65,536** — so the clean "ushort capacity" theory is dead in
  its original form. Two live theories remain:
  1. **The visible-hexagon budget**: 10,000 is the post-culling *on-screen* hex budget. A big world
     zoomed far out can plausibly exceed it, and the repack would drop the rest — matching "tiles beyond
     a certain amount will not render." Testable directly with the multiplier below.
  2. **A ushort×3 edge/part index elsewhere**: 21,845 × 3 = 65,535 still fits a 16-bit index over
     "3 parts per tile" (a hex owns 3 edges in standard storage). Candidates checked and CLEARED so far:
     `WorldMapProviderHelper.ImportFrom`'s 65536s are capability FLAG BITS; `Matching.BakedElement`'s
     65535 is the pattern-library sentinel (`NoMatchingEntryIndex`), not a tile count.
- **The instrument exists**: `[Terrain] TerrainHexagonBufferMultiplier` (plugin config, default 1 =
  vanilla) multiplies both settings ints before buffer creation, and the probe line logs the shipped
  values every launch. **The decisive field test**: a >10k-visible-tile view (huge map, max zoom-out)
  with the multiplier at 1 vs 4 — if missing far tiles appear, theory 1 is confirmed and the ceiling is
  effectively broken; if nothing changes, hunt theory 2's ushort in the compute kernels' data layout.
- **Scope caution**: a >21k-tile world stresses more than rendering (simulation, saves, pathing) —
  rendering may not even be the binding constraint.
