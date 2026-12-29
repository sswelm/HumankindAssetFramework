# Textures — the complete field guide

Everything texture-related in one place: how the bake turns a model's materials into the one atlas the game
renders, every knob that shapes the result, the complete failure catalog (each entry hit for real), and the
runtime re-skin system. Written after the Universal Tank's "pale tank" saga (2026-07-27), in which a perfectly
textured Sketchfab model shipped washed-out three separate ways at once — every cause is now either fixed in
the tooling or a one-checkbox recipe below.

## The pipeline in one paragraph

At bake time, each source material's **albedo** is extracted to
`Assets/FactorySource/<Model>/<Model>_matNN_<matname>_albedo.png` (Blender-side, from the GLB/FBX's textures).
The baker packs the textures into **one atlas** (`<Model>_Atlas`), remaps each submesh's UVs to its material's
rectangle, merges the submeshes, and block-compresses the result. Since 0.5.7, eligible materials with identical
albedo file contents and baked repeats share a cell (two *tiled* materials, since 2026-12-29, only when their cells
also hold the same range of the picture: the same run, to the bit). The bake log names the sharing materials. Swatches, cells
with baked surface detail, static flag or tint cells, and static materials with surface maps keep separate cells.
Whole-atlas UVs and animated flag or banner tinting preserve per-material packing. Opaque atlases use **DXT1**; when a
source albedo carries meaningful alpha (>1% transparent samples — cutout foliage, rigging cards), **every**
atlas path preserves it and compresses **DXT5** (since editor 0.5.6; before that only the static
multi-material path did — animated and single-material bakes flattened cutouts into solid triangles). See the
BLEND caveat for layered semi-transparency.
The game renders exactly this atlas; the source textures never ship. Anything wrong at any stage — extraction,
packing, matching, remapping, post-processing — shows up as "the texture looks wrong" with very different
root causes, which is why the failure catalog below leads with symptoms.

## The knobs (Model Factory, per entry)

| Knob | What it really does | Recipe guidance |
| --- | --- | --- |
| **Atlas size** | The packed albedo atlas's maximum width or height. | **Budget texture area per packed cell**. A 512×512 atlas leaves about 50 px per side for 100 equal cells. A square albedo atlas uses 2 MiB at 2048, 8 MiB at 4096 or 32 MiB at 8192 with DXT1 and one mip level. DXT5 doubles that. Text-serialized project assets are about twice the size of the compressed data. Separate surface atlases have mipmaps and add to the total. |
| **Full-size pictures** | Static bakes. Every picture of 1024 px or more that nothing reads by its atlas cell becomes a texture of its own (`<name>_Atlas_P<n>`), at its own size up to the Atlas size; its faces become draw pieces `<name>_ModelMesh_P<n>`, drawn by the plugin on a layer of their own. Flat colours, flag, banner and nation flag cells, shaded and tiled materials stay in the atlas. | The cure when the atlas shrinks large pictures: a model with a few big sheets (a ship with three 8192 px pictures) shows them at 4096 px each at Atlas size 4096, where one atlas gives 1728 px. At most 8 per model. Each is 8 MiB at 4096 and 32 MiB at 8192 (DXT1). Needs the plugin of the same version in the game. |
| **Material mode** | **Animated bakes only.** Single uses one texture for the whole model. Auto and Multi pack a shared atlas when multiple albedos are available. The Factory greys out the control for static bakes, which choose an atlas based on the imported materials. | Use Auto or Multi for separately textured parts. When the animated bake packs an atlas, it rebuilds the skinned mesh and needs tangents (see Animated-Models). |
| **Keep black (glass/cockpit)** | OFF (default) replaces every near-black texel (<32,32,32) with pale grey-blue (160,160,168) — a rescue for models whose "glass" is solid black. | **Dark/camo models MUST turn this ON** — otherwise every shadow, dark camo spot and rubber part paints pale grey-blue ("the washed-out tank"). |
| **Albedo brightness / saturation** | Post-multipliers on the packed atlas. | Leave 1/1 unless the source is uniformly too dark/garish; they cannot fix mapping problems. |
| **Keep extracted texture (reuseExtracted)** | The Blender step does NOT regenerate the extracted albedos. | **Required whenever you hand-edit an extracted file** (e.g. the white-swatch recipe below) — otherwise the next bake overwrites your edit. |
| **Height-gradient UVs / Weld & simplify** | Static-path shading/import options. | Static models only; see Factory-Manual. |
| **Texture file** (Unit Retexture) | Runtime hot-loaded PNG replacing the baked atlas. | See "Runtime re-skins" below. |

## Failure catalog — match your symptom

**Flat-colour (untextured) model comes out with wrong colours on some faces / grey fringes at part edges** →
**FIXED 2026-09-02 (0.5.0)** — just re-bake. A SketchUp-style model whose materials are pure colours (no image:
`paint`, `glass`, `copper`…) packs an 8×8 solid swatch per material, but the mesh's source UVs are garbage on
such models (islands parked anywhere, even outside 0..1), so faces sampled *neighbouring* rects and part edges
bilinear-sampled the padding between rects. The bake now pins every vertex of a flat-swatch submesh to the
**centre of its rect** — the per-submesh log says `(flat swatch — UVs pinned to rect centre)`. No external
"flat-colour atlas" rebuild of the GLB is needed any more; bake the original. (Found on the Bell H-13, a Vehicle
Lab rig with 10 flat materials.) To *repaint* one of those parts, edit its swatch file
(`<Model>_matNN_<name>_albedo.png`) to any size ≥ 16 px — a larger file returns that part to normal UV mapping.

**Flat-colour parts bake pure RED (animated path) or the grey tile (static path)** → **FIXED 2026-09-02
(0.5.2)** — just re-bake. The 8×8 solid-colour swatches glbconv extracts for untextured materials are `.tga`
files, and the bake loaded albedos with `Texture2D.LoadImage`, which decodes only PNG/JPG: the animated path
got Unity's 8×8 *red* placeholder per swatch (an all-red model once 0.5.0's centre-pinning faithfully sampled
it), the static path skipped the swatch and fell to the grey tile. Both paths now decode the TGAs directly;
any albedo that still fails to decode logs a `[Factory]` warning naming the file instead of baking silently.

**Washed-out / pale grey-blue wash over dark areas** → the **Keep black substitution** (see knob above). The
substitute color is literally (160,160,168); if your "damage" is that exact pale blue-grey, this is it.

**One part samples another part's texture (silver wheels, collaged panels)** → the atlas **rect-matcher
prefix-collision bug — FIXED 2026-07-27** (`UniversalBaker`). History for archaeology: extraction keys carry a
`matNN_` prefix that the name simplifier mangled into a leading index, so the EXACT name match could never fire
for any material; everything fell to a Contains fallback where prefix families collide first-hit
('tank_tracks' sampled 'tank_tracks_13''s rect). It was latent in **every multi-material bake ever made** —
most models survived because their material names don't prefix-collide. A rebake inherits the fix.

**A whole part renders flat white** → the source material has **no texture and no color** (glTF's default
base color is white; Sketchfab's auto-generated 'Merged_materials' is the classic case). The extractor honestly
writes a tiny white swatch. Recipe: overwrite the swatch file
(`<Model>_matNN_<name>_albedo.tga/png`) with a flat fill of a plausible color — the average of a sibling
texture works well (flat color = UV-proof) — then bake with **Keep extracted texture ✓**.

**Blurry/mushy everywhere but correctly mapped** → atlas too small for the number of pictures. Raise Atlas size.
When the pictures exceed the atlas size, the packer scales them down to fit. In the galleon bake, three 8192 px
pictures packed at 1728 px each in a 4096 atlas and at 3456 px each in an 8192 atlas (available since 0.5.7).
The packer never upscales the source images. A frigate with 49 smaller pictures gained only 1.19 times the cell width
at 8192, for four times the albedo data.
**To show a large picture at its own size, tick Full-size pictures** (static bakes, since 0.5.7): the picture leaves
the atlas and becomes a texture of its own. On the galleon, at Atlas size 4096, each of the three pictures is then
4096 px instead of 1728 px, and at 8192 it is the 8192 px the Vehicle Lab draws - the year rings in its deck planks
are lines one or two pixels wide in the source, so no atlas that shrinks the picture can keep them.
**Before 0.5.7 the divisor was the number of MATERIALS**: a model that uses one texture file under several material
names (Blender's `Hull`, `Hull.001`, `Hull.002` copies) had that picture packed once per name. A galleon with 13
materials over three pictures showed its wood grain in the Vehicle Lab and lost it in the Factory at Atlas size 4096:
each picture was in the atlas four or five times, at 972 px. Equal pictures now share one cell. **Bake the model again** to apply the new packing.

**Texture vanishes or renders flat although Blender shows it fine** → UVs parked in a non-[0,1] integer tile
relying on texture wrap. The static path's glbconv integer-shifts them back, and its atlas remap folds each
FACE into its cell (the three corners lose the same whole tiles, `AtlasFoldRules`); the animated path folds each
UV on its own into [0,1) at remap time. Diagnose via the OBJ's `vt` range or a GLB accessor scan — if UVs span e.g.
[3.0..4.0], this was it (pre-fix bakes).

**A part draws pieces of another part's picture, and the Vehicle Lab shows it right** (the Console has a `tiled
material` line) → one picture is repeated by one part (a track band running over 1.85 tiles) and used once by others
(the wheels). The bake put whole repeats of the picture into the cell and spread every part over the band's run.
Fixed 2026-12-29: the cell holds exactly the range of the picture the model uses (`AtlasTileRules`). **Bake the model
again.**

**A panel drawn as stripes, a window drawn as its frame's colour (static bake)** → the face's mapping touches a
tile edge (0 to 1 exactly, or a hair past it) and the bake folded its corners one by one onto the same line of the
picture. Fixed 2026-12-19: the static bake folds face by face. **Bake the model again.** Details and the measured
case: [Factory Manual, troubleshooting](Factory-Manual.md#8-troubleshooting).

**Subtle washed "dirt" layer differs from the source render** → the source material is **alphaMode=BLEND**
(Sketchfab layering: dirt/decals in alpha, blended over the layer beneath). The atlas preserves the alpha
channel (DXT5, all paths since editor 0.5.6), but HAF does not **composite** layered source materials into one
final albedo — semi-transparent dirt/decal RGB can therefore differ from the source render. Usually acceptable;
no compositing fix has shipped yet.

**Preview looks wrong but you suspect the bake is fine** → previews flatten materials and can hold **persisted
wrong texture bindings**: Unity resolves FBX auto-material textures BY NAME SEARCH in the folder subtree and
writes the remap into the import settings. Two rules: (1) **never place foreign FBXs inside a model's
FactorySource folder** (the raw scrubber caches live in the shared `FactorySource/raw/` tree for exactly this
reason); (2) if a preview got poisoned, moving the intruder out is NOT enough — **rebake the entry** to
regenerate the import. The game renders baked assets, not previews: when in doubt, the in-game look is truth.

**Vehicle Lab looked acceptable, but the animated Factory bake is flat, black, or scrambled** → separate the two
stages. Vehicle Lab's **Checker** is an intentional material override and its normal view is a rigging aid, not the
packed HAF atlas. In Model Factory, use **Auto/Multi** (Single deliberately assigns every polygon to slot 0) and make a
control bake with **Reduce to ~tris = 0**. If the control is correct, reduction—not the source texture—crossed a
topology/material threshold; raise the ceiling gradually and keep the lowest verified value. This is not theoretical:
one animated rotorcraft failed at 20,000 triangles and mapped correctly at 24,000. **Keep black** only controls the
near-black→grey substitution; it does not repair material assignment or UV remapping.

**Portraits/UI images** are a different system entirely — Amplitude references them by nibble-swapped
{a,b,c,d} GUIDs, which makes their path irrelevant. Since 2026-07-28 they ALL live in
`Assets/Resources/Images/` (portraits of every size, tech/constructible icons, event JPGs — in-game
verified), keeping the Resources root a pure bake-output namespace. If a card ever renders magenta, the
sprite reference broke: recover the file WITH its original .meta (same GUID) — a fresh import gets a new
GUID and stays `<Missing>`.

## Runtime re-skins (no bake) — the Unit Retexture window

Reskin an existing unit at runtime: hot-load a PNG over the baked atlas, or grey/desaturate/tint —
isolated per pawn descriptor, FREE on the vertex budget (shares the mesh). Works on custom model entries too
(the PNG replaces the baked atlas; adjust-only is a no-op there). Hot-loaded PNGs **need a mip chain** or they
sparkle at distance. The window can also dump a unit's atlas to disk — the fastest way to see exactly what the
game is sampling, and the starting point for hand-painted variants.

## Debug workflow (what actually finds the cause)

1. **Dump or open the atlas** (Unit Retexture ▸ dump, or `Assets/Resources/<Model>_Atlas`) — is the damage in
   the atlas itself (extraction/post-processing) or only on the model (mapping)?
2. **Read the bake's pairing log** (`Editor.log`, lines `submesh N 'mat' -> rect[N] 'matNN_name'`) — mismatched
   names = mapping; matched names + wrong look = the texel data.
3. **Open the extracted per-material albedos** in `FactorySource/<Model>/` — a 274-byte file is a swatch
   (untextured source material); real textures are 100KB+.
4. **Check the source's material flags** (glTF JSON: `baseColorTexture` present? `alphaMode`?) before blaming
   the pipeline — some models are genuinely untextured or alpha-layered at the source.
5. Only then reach for brightness/saturation — they are taste knobs, not repair knobs.

For Vehicle Lab outputs, insert one extra control before step 1: bake once with **Auto/Multi** and reduction **off**.
That distinguishes source/material extraction from damage introduced while simplifying the animated mesh.

Cross-references: [Factory-Manual.md](Factory-Manual.md) (the windows and bake flow),
[Animated-Models.md](Animated-Models.md) (multi-material on the animated path, tangents),
[Animation-Pitfalls.md](Animation-Pitfalls.md) (the engine contract; previews lie),
[Vertex-Budget.md](Vertex-Budget.md) (why texture size is nearly free but meshes are not).
