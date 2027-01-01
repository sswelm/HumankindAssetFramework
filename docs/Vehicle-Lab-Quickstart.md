# Vehicle Lab quickstart — static model to animated unit

Use this page when you have a **static vehicle model** and want HAF to generate the rig and motion: rolling wheels,
tracks, a turret/gun, split trails, helicopter rotors, or wave rock. It is the shortest complete route from a raw model
to the game. The deeper references remain [Editor Tools](Editor-Tools.md),
[Animated Models](Animated-Models.md), and the [Factory Manual](Factory-Manual.md).

Vehicle Lab does **one** job: it turns the raw model into a rigged, animated GLB. It does not add a unit entry, build
the HAF atlas, build the Humankind mod, or deploy anything to the game. Those happen afterward.

## The complete route

| Stage | Tool | Output / proof |
|---|---|---|
| 1. Classify and rig parts | `Tools ▸ HAF ▸ Vehicle Lab` | `<name>_Spin.glb` plus an optional recipe JSON |
| 2. Configure animation | `Tools ▸ HAF ▸ Animation Lab` | Animation settings on the model entry |
| 3. Bake model and atlas | `Tools ▸ HAF ▸ Model Factory` | Skeleton, clips, mesh, material, and atlas assets |
| 4. Package and deploy | Humankind Mod Editor or `haf build` | Updated mod in Humankind's `Community` folder |
| 5. Verify | Humankind + F8 | The real runtime model, animation, and shared mesh-budget cost |

The C# port is the default Generate backend since 2026-10-27. It uses available C++ kernels from the package's native plugin (the reduce stage's BMesh builds, double search, limited dissolve and edge collapse since 2026-10-28), with managed kernels otherwise; Blender is still needed for named fallback cases and for the Blender bake route. A recipe can pin either backend (see below). Probe parts uses an in-process path for supported `.glb`/`.gltf`
sources; morph targets, bone-parented meshes, animated or placed skinned meshes, animated second models and reader-refused
features keep the Blender path. HAF auto-detects it; use the override in the HAF
settings only when detection fails.

## 1. Prepare the source

Keep an untouched copy of the original model. GLB is the easiest input because it keeps mesh, material, and hierarchy
together. A static `.fbx` works just as well since 2026-11-02: the Lab reads it natively, with no Blender, unless the
console names a limit of the reader. A skinned or animated `.fbx` still goes through Blender's FBX import, and the
console says so.

Every independently moving object must be separable geometry. **Probe parts** can split a combined mesh into disconnected
loose pieces, but it cannot infer a boundary through connected topology. If a rotor blade, rotor shaft, and internal
motor are one connected piece, split them in a modelling tool first; otherwise they can only receive one role and one
bone. The same rule applies to wheels fused into an axle or a gun barrel fused into its carriage.

Do not remove material slots to make rigging easier. Vehicle Lab preserves them; Model Factory needs those slots later
to build the atlas.

**Second model (optional, collapsible).** The Lab can merge a second source (glb/gltf/fbx/obj — .blend cannot merge)
into the same scene before the probe: a figurehead grafted onto a hull, a different sail on a mast, two hulls into a
composite. Its parts arrive with a **`B_` prefix** (both sources typically name parts `Object_N`) and take roles,
reduce dials and rigging exactly like the first model's. Three placement controls — **Offset** (in the first model's
units), **Rotation** (Euler °, X→Y→Z about its own origin), and **Scale (X, Y, Z)** — per axis since 0.5.7. Type
the same number three times for a plain unit fix (two sources rarely agree on units; a cm-authored file next to a
meter one is 100× off), or different numbers to **fit a borrowed part**: a paddle wheel cut from one ship has to match
the new hull's beam *and* its freeboard, and those rarely differ by the same factor. Probe, read the `B_` row's size,
and divide — wanted size ÷ current size, per axis. The order is scale, then rotation, then offset, so the scale axes
are the second model's own, as it arrives, *before* your Rotation dial turns it; a zero or negative component counts
as 1 (zero flattens the model, a negative one mirrors it inside out). The Generate log prints the placed **`B bbox`**
next to the part list, so alignment is dialed with numbers, not eyeballs. Not available on the source-skeleton fast path.
Watch the combined triangle count against the draw ceiling (section 9).

Two sources rarely agree on exposure either: the **Brightness** sliders (one per source, default 1) multiply
each model's albedo — base-color textures and colors only, never normal/roughness maps — baked into the
generated GLB, so the preview, the probe and the Factory atlas all show the same tone. Darken the light one
(or lighten the dark one) until the pair reads as one unit. The first-model dial also works without a merge.

## 2. Probe and orient

1. Open **`Tools ▸ HAF ▸ Vehicle Lab`**.
2. Set **Raw model**. Leave **Output GLB** at the suggested `<source>_Spin.glb`, or choose another file.
3. Press **Probe parts**.
4. Open **Orientation — straighten the model** before tuning axes or tracks. Vehicle Lab expects the vehicle's length
   along X. Orientation is baked into the generated rig; Model Factory's Rotation is a later whole-model adjustment.
   Moving tracks require it: when a part marked **Caterpillar** runs along Y, the Spin section shows a warning that
   names the track, with the button **Turn the model 90° (Yaw Z)**, and Generate stops with `Track '<name>' runs
   along Y` until the model is turned. Tracks that do not move are not asked (**Static tracks** ticked, spin
   switched off, or the source-skeleton fast path). Wheels alone turn on any axis and need no turn.
5. Use the height/side filters and click a row to zoom and highlight the corresponding part. The **Only flat
   parts** slider (0.5.7) is the deck finder: at ~60% only parts whose surface lies mostly level remain —
   decks, platforms, hatch tops — while masts, plating and rigging vanish; bracket with the height sliders to
   isolate one deck level. Rows tagged **⟲** (0.5.7) are parts the *Fix inside-out faces* pass would reverse —
   shown whether the fix is on or off, so you can see its reach (and Flip-mark exceptions) before generating;
   the verdict uses the same island scoring Generate runs, so re-Probe after straightening for exact tags.

**Meshes that hang from bones** probe in C# since 2026-11-08: a mesh below a joint (a canoe's cloth and rope) and a
mesh placed on the joint node itself (a turret mesh on its bone) get the matrices Blender gives them. Placing any part
on such a model, a first clip with CUBICSPLINE keys on such a model, or a mesh with a skin but no joint weights still
sends the probe to Blender; the console line "probe: using Blender because ..." names the case. Generate still hands a mesh placed on the
joint node itself to Blender ("Generate: using Blender because ...").

If the source is already skinned and at least 90% of its vertices are weighted, Vehicle Lab offers **Use source
skeleton (fast path)**. In that mode each row is a bone, not an individual mesh shard. Leave it enabled to preserve the
artist's pivots and weights; disable it when those weights are the problem or you need shard-level control.

**The fast path spins Wheel-marked bones only.** Mark any bone that should spin — a helicopter rotor included — as
**Wheel** (fast-path bones spin about their own axis, which is exactly what a rotor bone wants). Rotor / Tail rotor
roles, Oar recovery, and Wave rock all need the mesh rig: Generate refuses them on the fast path with the workaround
in the warning (since 0.5.6 — before that the rig generated and the marked parts silently didn't move).

## 3. Assign roles

Resolve every **Default** row before generating the rig. **Verify** reports undecided parts, unexpected wheel clusters,
axle disagreement, unpaired wheels, turret outliers, and visible interior geometry.

| Role | Meaning |
|---|---|
| **Body** (`B`) | Reviewed, static geometry; weighted to Root. |
| **Wheel** (`W`) | Spins about its inferred or selected axle; nearby wheel shards form one hub. Optional **Wheel reduce (%)** dial (CAD rims are dense for what reads as a spinning disc; runs before clustering). Rolling-contact speed scaling applies only to wheels that reach the ground — a propeller marked Wheel keeps the dialed speed. |
| **Turret** (`T`) | Joins the shared Turret bone. Optional **Turret reduce (%)** dial (hatches, periscopes and vision blocks modelled for a close-up; welded within each material, then collapsed, before the Turret bone is measured, so its pivot comes from the reduced mesh; 0 = untouched). With its **2-sided** box checked, a turret that is open underneath gets a floor at Generate: see *A turret open underneath gets a floor* below. |
| **Rotor** | Main rotor group; fused to one hub and spun about the mast axis. |
| **Tail rotor** (`L`) | Tail fan group; fused to one hub with its own lateral axle and trim controls. |
| **Caterpillar** (`C`) | Tread loop; enables the path-instanced rigid-link controls. Optional **Caterpillar reduce (%)** dial, 0 to 95 (it only reduces). What it cuts depends on how the track runs. **Rigid links:** every link of the loop is a copy of one template link, so the dial cuts that one link - laid flat, seams welded within each material, then collapsed - before it is copied; every link stays identical, and the link count, the belt's path and its speed do not change. The dial's target for a link never goes below 8 vertices. **Static tracks** (the box, or Spin switched off): the tracks are hull geometry and are cut like Wheel or Body parts. **Conveyor:** not applied, and the row is greyed - the conveyor re-cuts its band to short edges so it can bend, which would undo the dial. A track under Rigid links that has no measurable link pitch is not rebuilt from a link either: the Generate log says the dial is not applied to it. Such a track - a smooth band with the links only painted on, or a model that is not in metres - runs as links once **Links per track** (*Spin — wheels & tracks*, under *Tread type*) is set: it cuts each track into that many links whatever the band measures (0 = measured; see [Animated models](Animated-Models.md), *Links per track*). Tracks are often the densest part of a tank; the Generate log prints each link's before and after (`VEHICLE CATERPILLAR '<part>' link cell ...`), and **Verify** counts the whole tread after a Generate. |
| **Secondary wheel** | A wheel beside a tread that the tread never wraps: the Mk I's steering tail wheels behind its tracks, a half-track's front wheels before them. It spins exactly like a **Wheel** (its own bone, the rolling speed, the Wheel reduce dial) but is never a tread's sprocket, idler, road wheel or return roller - left as Wheel, the rearmost or frontmost wheel on a side becomes the tread's idler or sprocket and the belt is built round it (on the Mk I the track came out 1.5 units too long and bunched up at the rear). The Console lists them: `VEHICLE secondary wheels: N of M wheel(s) spin but carry no tread`. Dropdown only. |
| **Gun** (`G`) | Barrel assembly on the Gun bone; rides the Turret when one exists. Optional **Gun reduce (%)** dial (CAD barrels are turned from dense rings for what reads as a tube; welded within each material, then collapsed, before the Gun bone is measured). |
| **Cradle** | Gun support that elevates with the tube but remains fixed during recoil. |
| **Muzzle** | Muzzle brake/flash-hider; refines the measured muzzle end and follows the tube (`Gun`, or `Barrel` when recoil creates that split). |
| **Trail** | Split-trail arm; receives a body-end hinge and the generated `Deploy` action. |
| **Oar** (`O`) | A galley oar bank — one merged mesh of poles/blades spanning **both** sides. Split into one bone per oar with a baked rowing stroke. Optional **Oar reduce (%)** dial (runs before clustering, so bones land on the slim mesh). |
| **Sail** | Marked canvas. Exported double-sided (unless you untick the **2-sided** box on its reduce row: *Sails and rudders that are two-sided already*, below), kept out of the inside-out flip, and struck/raised by its own generated `Furl` clip — hidden at idle, up while moving. Optional **Sail reduce (%)** dial — every vertex kept ships twice (while the canvas is doubled), but the first non-zero step already cuts hard on flat canvas, so go gently. |
| **Rigging** (`R`) | Rope/line geometry — dense but barely visible at game distance. Reduced at Generate by the **Rigging reduce (%)** dial, at the source. When sails are marked, rigging **rides the Sail bone**: struck below the keel with the canvas at idle, raised underway — but single-sided (its own mesh, never doubled with the canvas). Without sails it welds to the hull as before. |
| **Structure** (`S`) | Dense detail geometry (deckhouses, a carved bow; railings have their own **Railing** role) — more visible than rigging, so its own usually-gentler **Structure reduce (%)** dial. |
| **Flag** | Flags (the ensign; streamers and pennants have the **Banner** role below) — the **opposite of sails**: they fly at anchor and are struck below the keel while the ship moves (one Flag bone, held flipped through `Spin`). Double-sided. On a land unit the same strike makes the part **disappear into the terrain** while moving (a TOW's tripod); tick **Fold mode** in the Deploy section to fold it at its top hinge instead — see *Flag fold* below. The Model Factory's **Tint Flag in owner's colour** box selects the owning empire's first colour for the Flag part. With the box clear the Flag part uses its original texture. On static bakes an available nation picture takes precedence when **Nation flag on the Flag part** is enabled ([Factory Manual](Factory-Manual.md)). |
| **Banner** | *(2026-12-15.)* A flag that **always shows the owner's first colour, and nothing else**: the streamers and pennants at the mastheads, where **Flag** is for the flag proper (the ensign). The Model Factory's bake paints a banner plain white under that colour *(2026-12-27)*, so a banner that came with a picture (a national ensign) loses it; mark such a part **Flag** to keep its picture. It rides a bone of its own, `Banner`, that no clip keys, and so becomes a mesh of its own (`Mesh_Banner`) that the bake finds; it is double-sided like a flag. **A banner is always shown, in the same place** *(2026-12-26)*: the `Banner` bone hangs from the body bone, so the banner stays where the model has it at idle and while moving, and takes no part in the flags' strike or fold. Tick **Hide banners while moving** in the Deploy section to have it move as the flags do instead (the `Banner` bone becomes a child of the `Flag` bone: struck below the keel while moving, or folded in Fold mode) — which is what every banner did before that date; see *Banners while moving* below. Dropdown only; a part named *banner*, *pennant*, *streamer*, *vaandel* or *wimpel* is guessed Banner. Sent to the rig as `banners=@file`, only when a part is marked. |
| **Rudder** | Double-sided (unless you untick the **2-sided** box on its reduce row) and **always visible**, winding kept — for slabs the inside-out test cannot decide (a half-inverted rudder scores ~0; no flip can repair it). No bone, no clip. |
| **Preserve** | Shipped as authored: never winding-flipped, never doubled (not even under the global Double-sided switch). Its **Preserve reduce (%)** dial (default 0 = byte-identical, the original promise) can opt reduction in. For parts every automatic pass keeps getting wrong. |
| **Two-sided** | For a part that **mixes closed solids with single sheets** in one piece (a conning tower: thick walls, periscope tubes, and one wall that is a single sheet). Rudder doubles *every* face and pushes the copy inward by a fraction of the whole model, which fattens or shreds thin closed parts. Two-sided doubles **only the faces whose back can be seen** — from outside, or from an open pocket such as a cockpit — and puts the copy exactly on the original, like the pairs game rips ship. Every other face is left, and a face that already has an authored opposite twin is kept as it is. Nothing is reversed. The Generate log says how many (`VEHICLE two-sided '…'`). Rigid with the hull, no bone, no reduce dial. For a part that needs a reduce dial or a bone as well, or for a whole group, use the group's **2-sided** box (*Two-sided for a whole group* below). |
| **Flip** (`F`) | Winding reversed **once** at export, applied on top of the inside-out fix — an XOR **per island**: islands the fix flipped land back on their authored winding, and with the fix off (or on islands the fix left alone) the mark alone reverses them. A part whose islands got *mixed* fix verdicts can't be fully repaired by Flip — split it in the Workshop, or use Rudder (double-sided) there. Own **Flip reduce (%)** dial. Mesh rig only (the fast path refuses it loudly). |
| **Detail** | A plain reduction tier of its own (**Detail reduce (%)**) for ornament/trim geometry that wants a dial between Structure and Body. No exemptions — the winding fix and doubling treat it like Body. |
| **Shroud** | The *standing* rigging — shrouds, stays, ratlines. Cut like Rigging (dissolve + collapse on the raw mesh, no weld unless its texture box is ticked) by its own **Shroud reduce (%)** dial, because ratlines are the densest geometry on a sailing ship and usually want a harder cut than the running rigging. Unlike Rigging it never rides the Sail bone: it holds the mast up and stays standing while the canvas gathers. Auto-guessed from `shroud` / `ratline` in a part name. |
| **Railing** (`A`) | Deck railings, stanchions, guard wires, ladders — hundreds of thin posts and lines that read as a faint line at game distance. Cut like Rigging and Shroud (dissolve + collapse on the raw mesh, no weld unless its texture box is ticked) by its own **Railing reduce (%)** dial, so the railings can take a harder cut than the structure they stand on. Rigid with the hull; never on the Sail bone. Auto-guessed from `railing` / `handrail` / `stanchion` in a part name (these were guessed Structure before). |
| **Chain** (`N`) | Anchor chains and chain cables — links by the hundred, each a tiny closed ring, that read as one thin line at game distance. Cut like Rigging, Shroud and Railing (dissolve + collapse on the raw mesh, no weld unless its texture box is ticked) by its own **Chain reduce (%)** dial, so the chains can take a harder cut than the railings beside them. Rigid with the hull; never on the Sail bone. Auto-guessed from `chain` in a part name. |
| **Deck** (`K`) | The decks — a few large flat faces the eye reads at once. Cut like Body (seams welded within each material, then collapse) by its own **Deck reduce (%)** dial, so a deck can keep its big faces while the hull and fittings take a harder cut. A reduce percentage counts from what the part holds: after the Model Fuser's *Leave out faces no camera can see* the deck part is smaller, and the same percentage cuts into the visible deck (the Saleg's Revenge at 65 % lost a wedge of its deck; 60 % kept it). Rigid with the hull. Not guessed from names — mark it yourself. |
| **Secondaries** (`Y`) | The secondary armament — casemate guns, small mounts and their shields: dense solid geometry that reads as a few shapes at game distance. Cut like Turret and Gun (seams welded within each material, then collapse) by its own **Secondaries reduce (%)** dial, so the small guns can take a harder cut than the main battery. Rigid with the hull: no bone of their own, they do not turn or recoil. Not guessed from names — mark it yourself. |
| **Ignore** (`I`) | Deleted from the generated GLB. Use for genuinely invisible internals or unwanted variants. |
| **Window** | Glazing — portholes, bridge windows, windshields, skylights — as a reduction tier of its own (**Window reduce (%)**): panes are often dense curved or bevelled sheets that read as a flat glint at game distance. Welded within each material, then collapsed, like Detail. Guessed from `window`, `windshield`, `windscreen`, `glass` in part names. |
| **Default / Edgecase** (`D` / `E`) | Root-weighted review markers: undecided, or deliberately parked for another pass. Default has its own catch-all dial, **Default reduce (%)** — everything you never marked, cut in one move like Body. |

Marking a part **Two-sided** alone enables Generate. Disable **Use source skeleton** for this repair: it needs mesh
parts, and the source-skeleton fast path refuses it.

### A turret open underneath gets a floor

A turret ripped from a game is often a shell with no floor. Through its gun ports the camera then sees the deck under
it. With the **Turret group's 2-sided box** checked, Generate checks every Turret part for this, shell by shell, and
an open one gets a floor.

- **The 2-sided box is the switch.** Without it no floor is made and the Turret parts come out as before (the
  author's rule, 2026-12-04: the floor belongs to the 2-sided option).

- **What counts as open underneath:** a closed ring of open edges at the very bottom of the shell (its bottom tenth)
  that spans at least a quarter of the shell's footprint. Gun ports, hatches and small cracks are not it and stay
  open. A turret that is closed underneath, and a flat plate, are left as they are.
- **Where the floor goes:** not at the rim. A turret's rim is usually sunk into the deck (on the Barbaros 0.1 to 0.2
  units under the planks), and a floor there would lie under the deck. The floor is a level cut through the turret's
  own wall at the sill of its lowest gun port, flush with it. On a turret with a ring round its foot whose ports are
  cut down to the ring, that is the ring's top. Without a port it lies a tenth of the shell's height above the open
  rim.
- **What counts as a port:** another closed ring of open edges whose lowest point lies in the shell's lower half
  and whose largest span is at least 5 % of the shell's height. Broken boundaries, small cracks and openings in
  the upper half are skipped when choosing the floor height. A gun tub open above and below gets its floor a tenth up.
- **Its colour:** one flat colour, the texture at the middle of one wall face the floor touches, in that wall's
  material. It faces up and takes none of the wall's file normals.
- **When no floor is made:** up to three heights are tried, from the sill downward. If the wall's outline there is
  more than one ring, crosses or touches itself, or cannot be cut into triangles at any of them, the turret is left open and the Console line
  says so (`2 of 3 open underside(s) closed`). A bottom ring the rule turns down is not counted at all, and the line
  then reads `0 of 0`: a ring under a quarter of the footprint (a turret with a long barrel welded into the same
  shell), a ring that climbs out of the bottom tenth (a gun slot cut down to the rim), and a shell whose every face
  has a reversed twin (it has no open edge).
- **Small parts too:** every shell of a Turret part is checked, so a bolt or vision block whose hidden underside
  was deleted gets a floor of a few triangles nobody sees.
- **The Console line:** `VEHICLE turret floor '<mesh>': 3 of 3 open underside(s) closed with 150 face(s) at 24, 24,
  24% of the shell's height; 10 open ring(s); 2141 -> 2297 verts` (one percentage per floor, counted from the
  shell's lowest point).
- **Before the 2-sided pass:** the floor is made first, so the pass no longer looks up into the turret
  from below. On the Barbaros the turret part then had 900 faces doubled where it had 1,576.
- **Not on the source-skeleton fast path,** which exports the source geometry as it is.
- **Saved recipes:** a recipe with the Turret 2-sided box checked whose turret is open underneath comes out different
  from before (the floor's triangles, fewer doubled faces). Its Bake Tests goldens need blessing again. A recipe
  without the box is unchanged.
- **Blender backend:** Generate stops and names the project script if it predates the floor and the recipe has a
  Turret part with the 2-sided box checked. Copy the package's `Tools~/vehicle_rig.py` over the project copy or use the C# backend.

Measured on a copy of the Barbaros recipe through Blender, with the Turret 2-sided box on: all three domes closed with
150 floor triangles at 24 % of their height, and the 2-sided pass doubling 676 fewer faces of the turret part. Rendered
with one flat colour per mesh, from 30 and from 62 degrees above the horizon, the deck showed through both ports
before and the turret's own floor, flush with the sill, after. Rendered with its texture from straight above with
the roof clipped away, each floor is one grey (texels 130, 128, 132 and 112, 109, 108).

### Two-sided for a whole group

In **Vertices control**, most reduce dials end in a **2-sided** box. Check it and every part of that group is treated
as the Two-sided role treats a part, while it **keeps its own role**: the Structure parts still take the Structure
reduce dial, the Turret parts still turn with the Turret bone. Use it when a part needs both, or when a whole group
is see-through.

| Group | 2-sided box |
|---|---|
| Default, Shroud, Railing, Chain, Turret, Gun, Secondaries, Window, Structure, Body, Deck, Detail | Yes |
| Sail, Rudder | A box of another kind, **ticked by default**: the role's own doubling of every face. Untick it for a part the source models with both sides already: *Sails and rudders that are two-sided already*, below |
| Rigging, Oar, Wheel, Flip, Preserve | Greyed: hover the box for the reason. Mark a single part **Two-sided** instead where that fits |

What a checked box does at Generate:

- The reduction runs first, with the group's own dial. Then every face whose **back can be seen** gets a copy facing
  the other way, on the same place. A closed solid gains nothing; open sheets, hollow shells and one-sided walls grow.
- **Fix inside-out faces** and the **Double-sided** switch leave these parts alone, as they leave a Two-sided part
  alone. A face wound inside-out shows its back and is doubled instead of turned. The ⟲ mark in the part list says
  `a 2-sided group is skipped`.
- **In game the copy must not lie exactly on its face.** The game misdraws two faces in one place: a two-sided turret
  showed black and white triangles in game while every Unity preview was clean. The Factory's bake now moves each
  copy 0.004 game units off its face, into the part, and says so in the Console
  (`[Factory] <name> coincident twins: ...`). The faces the model was made with are not moved. A model baked before
  2026-12-04 needs a **re-bake**; no new Generate is needed. Static bakes only; the
  [Factory Manual](Factory-Manual.md)'s troubleshooting table has the symptom.
- Each part of a checked group ships as a mesh of its own, where it would otherwise be joined with the rest of its
  bone. On a fused model that is a handful of meshes. On a model of hundreds of small parts, fuse first.
- The pass casts rays from every face of the part, so it costs time. On the Barbaros, the Structure, Turret and
  Detail boxes together (five parts, 73,128 vertices) took a Generate through Blender from 14 s to 74 s and added
  2,340 triangles to 187,423.
- A checked box alone enables Generate. On the source-skeleton fast path the boxes do nothing, like the dials.
- **Gun.** A hollow barrel modelled as one wall is see-through down the bore. With the Gun box checked, only the bore
  faces you can see through the muzzle get a copy; the outside of the barrel and the deep bore are left as they are.
  On a test tube of radius 0.1 and length 6, closed at the breech, 59 of 128 wall faces were doubled: all of them down
  to 0.4 from the muzzle, 11 of 16 between 0.4 and 1, none deeper. Under recoil the tube still slides with the barrel,
  and the breech clearance warning measures it as before. A muzzle brake marked **Muzzle** is in no reduce group and
  gets no copy. Marking it Gun gives it one, but the muzzle tip (the fire origin) is then measured from the tube's
  box and no longer pinned to the brake. On the Blender backend this needs the current `Tools~/vehicle_rig.py`; an
  older copy in the project is refused by name when the box is checked with recoil on.
- The Default box keeps the usual importer placeholder check. When a Default part has an Icosphere name,
  this check needs the current `Tools~/vehicle_rig.py` on the Blender backend.

Three things to know before checking the box of a large group (Body, Default):

- **Time.** Generate stops at five minutes. With the Body and Default boxes checked, the pass's stage took Blender
  145 s on the España (14 parts; 20 s without) and 208 s on the Khelandion (7 parts; 3 s without), four Blender runs
  at once. The C# Generate backend was not timed. Past 200 two-sided parts the window warns.
- **Fix inside-out faces.** The fix judges each joined mesh about its own axis, and two-sided parts leave their bone's
  mesh. With the Body and Default boxes checked, the fix wound 37 of 9,963 triangles of the Khelandion's remaining hull
  mesh the other way than without the boxes, and 594 of 67,858 of the España's. The window says so when both are on;
  look the model over after Generate. (A part marked Two-sided, Rudder, Preserve or Flip always had this effect.)
- **The Model Fuser's *Leave out faces no camera can see*.** A part of a checked group still counts as standing still
  there, so an opted-in group loses its hidden faces (a hull's bottom). The two-sided pass looks from every direction,
  also from below, and then finds the back of the remaining shell through the opening. Nothing becomes see-through,
  but more is doubled than shows. This was reasoned from the two rules, not measured.

The box is saved with the recipe. The **Two-sided** role stays for one part on its own, and every recipe that uses
it works as before.

### Sails and rudders that are two-sided already

*(2026-12-18.)* The **Sail** and the **Rudder** role double **every** face at Generate: each face gets a copy facing
the other way, set a hair inside the part, so a sail of one sheet shows from both tacks. That is right for a
one-sheet sail and wasted on a sail the source already models with both sides as **two skins a small gap apart**
(canvas with thickness). Such a part ships four layers where two show, and pays its vertices and quads twice.

The **2-sided** box at the end of the **Sail reduce** and **Rudder reduce** rows switches the role's doubling. It was
shown ticked and greyed before; now you can untick it.

| Box | What Generate does with the role's parts |
|---|---|
| Ticked (the default, and every recipe saved before) | Doubles every face, as before |
| Unticked | Adds no copy and no extra layer: the parts ship with the faces the source has (after the reduce dial, if one is set) |

**Which kind of two-sided is it?** Three sources look alike in a viewer and behave differently here:

| The source's back side | Box unticked | Advice |
|---|---|---|
| A second skin separated by more than the weld distance (canvas with thickness, a rudder slab) | The weld keeps the two skins separate | Untick and check both sides after Generate |
| A second face **exactly on** the front, on vertices of its own | Both reach export at dial 0. An active dial can weld the two together. Generate warns and names the part when the weld removes coincident faces | Keep the box ticked, or use dial 0 to skip the weld |
| A second face on the front's **own vertices**, or only a "double sided" flag on the material | The import keeps one face of the two, and the game ignores the flag: one-sided, with no warning | Keep the box ticked |

The Lab cannot see which one you have before Generate. The preview draws back faces culled, as the game does, so
**turn the model and look at the sail from behind after Generate**.

- **Everything else the role does stays.** The sails still ride the `Sail` bone, are struck or folded by the `Furl`
  clip and stay out of the inside-out fix. A rudder is still a mesh of its own that the fix leaves alone.
- **The Double-sided switch leaves an unticked role alone too,** as it leaves the oars and Preserve parts alone.
- **Rigging on the Sail bone is not part of this.** It was never doubled with the canvas and is not now.
- **Flags and banners have no such box.** They are doubled as before.
- **A one-sheet part with the box unticked shows from one side only.** Leave the box ticked when unsure.
- **Two faces in one place and the bake.** A sail whose two sides lie in one place and that ships unticked at dial 0
  reaches the bake as coincident faces, which the game misdraws. The **static** bake moves each copy 0.004 game units
  off its face (*Two-sided for a whole group*, above); the **animated** bake does not. A registry entry that still
  carries the Factory's old `doubleSided` setting doubles every triangle of the model, an unticked sail included.
- **An open Lab after the update** shows its loaded recipe as changed once (the recipe gained two keys) and a
  measured tread step as unmeasured until the next Generate.
- **A lone rudder no longer enables Generate when its box is unticked:** the doubled mesh was all a Rudder mark
  built. A marked sail still does (its bone and the `Furl` clip).
- **Verify** reports whether each role adds back faces and includes those vertices in its projection even when the
  global Double-sided switch is off. The Generate log reports the settings on the `VEHICLE SAIL:` and `VEHICLE RUDDER:` lines
  and reports how many meshes skipped doubling.
- **Saved with the recipe** as `sailSingleSided` and `rudderSingleSided`; a recipe without the keys doubles, so no
  saved recipe changes. Sent to the rig as `saildouble=off` and `rudderdouble=off`. Not on the source-skeleton fast
  path, which doubles nothing.
- **Blender backend:** Generate stops and names the project script if it predates the boxes and a part of an unticked
  role is marked. Copy the package's `Tools~/vehicle_rig.py` over the project copy or use the C# backend.
- **A model baked before needs a new Generate and a re-bake** to lose the extra layer.

**Two ships, two answers** (2026-12-18, the C# backend on copies of the sources; rays at the game's camera tilts, 28
to 80 degrees above the horizon from twelve sides, counted see-through when they meet a sail face from behind with no
front-facing surface within 1 % of the sail's size behind it). The counting script is a scratch tool, not part of
the package; in the Lab the check is the look from behind:

| Ship | Sail as the source has it | Box unticked | Box ticked |
|---|---|---|---|
| A galleon whose sail is modelled with two skins (5,684 triangles, Sail reduce 60 %) | 301 of 53,143 rays see-through (0.57 %; worst view 3.7 %, from almost straight above) | 148,720 vertices, 217,901 triangles exported; 301 of 53,164 rays see-through (0.57 %) | 150,059 vertices, 220,173 triangles; 40 of 53,362 rays (0.07 %) |
| The Laurore frigate, whose sail is one sheet (5,171 triangles) | 17,655 of 65,321 rays see-through (27 %; 92 to 94 % from the side behind the canvas) | 188,612 vertices, 136,872 triangles exported | 196,462 vertices, 142,043 triangles |

On the galleon the box saves 1,339 vertices and 2,272 triangles and costs half a percent of see-through rays. On
the Laurore it would save 7,850 vertices and 5,171 triangles and open the sails from behind: leave it ticked there.
Counting triangles does not tell the two apart: on both sails about two thirds of the faces have another face close
behind them (yards, ropes and other thin solids in the sail part count too). Only the view from behind does. The
Laurore's two exports were not ray-counted; its row's see-through figure is the source's.

### Keep the texture in place

A reduce dial normally looks at the **shape** only. On a large flat surface with a detailed picture (a hull with its
plating lines, a planked deck) every vertex is free to go, and the picture is dragged along: lines bend, panels skew, and
gun tubs look melted. Tick the **texture** box at the end of a dial's row in **Vertices control** and press **Generate**
again. Each group has its own box. **All** above the dials ticks every group but the four rope groups; **None** clears them all. A ticked group is cut another way:

- Every vertex that is left stands where the source had one. The cut counts how far the picture would slide, and holds
  the lines between two pieces of a picture, or two flat colours, in place. A steep dial on a picture cut into many
  small pieces can still shift some of them.
- The shading stored in the source file is carried along, so hard edges stay hard and round parts stay round. A file
  without stored normals is shaded as before.
- **The dials mean what they meant**: the same number of triangles, give or take a few (0.3 % more on the SS Romanic, the
  largest difference seen).
- **The price is shape**: the surface ends up two to three times as far from the original as before. On the Iowa, 270 m
  long, that is 1.7 cm on average for the hull instead of 0.6, and 1.2 cm for the deck instead of 0.3.
- **Small round parts come out thinner at a steep dial** (75 % and more): points are only taken away, never moved outward. On
  the Sa Legs one part of small pieces kept 57 % of its surface at 75 %, where the usual cut kept 82 %. The log warns when a
  part lost more than 40 %; compare with the box unticked, or lower the dial.

| model, its saved dials | surface where the picture sits more than 0.1 % of the model's length off: before | with every box ticked |
|---|---|---|
| USS Iowa (404,000 to 197,000 triangles) | 15.7 % (the hull 22.8 %, the deck 23.7 %) | 0.9 % (the hull 0.9 %, the deck 0.1 %) |
| HMS Roberts | 23.7 % | 0.1 % |
| Sd.Kfz. 251 | 11.6 % | 1.0 % |
| T-28 | 18.1 % | 1.8 % |
| Portuguese carrack | 5.6 % | 1.3 % |

**What it costs, and where to tick it.** Hard edges survive, and a hard edge needs its vertices twice. The game also pairs
triangles over shared vertices, so more edges mean more quads in the game's index budget. Every box ticked, same dials:

| model | vertices in the GLB | quads (estimated) |
|---|---|---|
| USS Iowa | +7 % | +3 % |
| SS Romanic | +31 % | +8 % |
| Portuguese carrack | +12 % | +2 % |
| Sd.Kfz. 251 | +9 % | -1 % |
| HMS Sirius | +3 % | +1 % |
| HMS Roberts | -3 % | 0 % |
| Renault FT | -7 % | -6 % |

The gain and the cost sit in different groups. On the Iowa:

| boxes ticked | picture off | extra vertices | extra quads |
|---|---|---|---|
| none | 15.7 % | 0 | 0 |
| Body | 5.2 % | 7,300 | 600 |
| Body, Deck | 2.0 % | 7,600 | 660 |
| **Body, Deck, Detail** | **1.1 %** | **8,200** | **700** |
| Secondaries alone | 15.7 % | 13,600 | 3,000 |
| all | 0.9 % | 24,500 | 4,000 |

- **Tick** the groups that carry a detailed picture on large surfaces: usually Body and Deck, here Detail as well.
- **Leave off** the groups of many small solid parts, such as Secondaries.
- It differs per model: on the Romanic, Default gives the most (1.7 to 0.8 %, for 2,400 quads) and Body costs the most
  (5,900 quads, 1.7 to 1.1 %). The Generate log says "texture kept in place" after every part that was cut this way.
- **Or raise the dials a little**: with every box ticked, the Iowa at 55 instead of 50, 64 instead of 60 and 37 instead of 30
  needs fewer vertices and quads than the old cut did, with 1.2 % of the picture off.

**Rigging, Shroud, Railing and Chain** have the box too, and there it is a choice per model. These groups are normally cut as
loose lines; a ticked one is welded first and then cut like the others. Tick it, press **Generate**, and look at the ropes:

| textured rope part, its saved dial | today's cut | with the box |
|---|---|---|
| USS Midway, railings and mast wires, 30 % | 23 % of the lines gone | 2.5 % gone |
| SMS Wespe, shrouds, 90 % | the picture off on 42 % | off on 0.3 % |
| Carrack and cog railings, Khelandion rigging | good | good, for a few more vertices in the GLB |
| Khelandion, a net of 334 large triangles, 80 % | 33 % gone | 95 % gone |

- **Two kinds of rope part are cut as before**, ticked or not, and the log says so: one without texture coordinates, which
  has no picture to hold, and one drawn as two sheets back to back or a hair apart (the SMS Geier's railings), where the weld would drop the back.
- **The dial counts from the welded part**, so a ticked rope group can come out with a fifth more triangles or fewer.
- **Corners under 40 degrees are shaded round** on a ticked rope without stored normals; the usual cut leaves its faces flat.
- **The log warns** when a cut took more than 40 % of a ticked rope part's surface. Lower the dial or untick the box.

What it does not do:

- **The boxes are off by default**, and a recipe saved before them generates as it did. Bake the model again after Generate.
- **The links of a moving track** under **Rigid links** are cut as before. A dial below zero adds vertices and already leaves
  the picture in place.
- A part whose every face has its own little piece of the picture (a rope drawn with a repeating strip) cannot be cut without moving some of it. One such part, the Skarv's, came out no better: 51 % against 46 %.
- **On an `.fbx` with four-sided faces, tick the box of every group you reduce** (the four rope groups may stay off). A
  reduced group without the box still sends the whole Generate to Blender, and Blender ignores the boxes; the log says so.
- **Only the first texture layer counts** for the slide. A picture on a second layer keeps its seams, but may be dragged along.
- **The Blender backend does not have it.** It cuts with Blender's own collapse; the package's `vehicle_rig.py`
  says so in the log, an older project copy says nothing.
- The Model Factory's **Reduce to ~tris** is another step and still drags the picture. Reduce in the Vehicle Lab and
  leave that field at 0.

### A negative reduce dial adds vertices

Some downloads were optimised too far before you got them: a gunhouse dome of eight flat panels, an eight-sided funnel,
a six-sided mast. Every reduce dial except **Rigging**, **Shroud**, **Railing** and **Chain** also runs below zero, down
to -100. A negative value **adds** vertices to the parts of that role and rounds them:

- **-50** gives a part up to 50 % more vertices than it has once its seams are welded; **-100**, the dial's end, up
  to twice as many.
  On a fused part of a few hundred vertices or more, start around **-25 to -50**: on the battleship Barbaros, whose
  three gunhouses are one part of 1,722 welded vertices, -25 already reads as three domes.
- The vertices the part already has **do not move**, so it cannot shrink and still meets the deck; a flat side bulges
  out to the round its corners lie on. New vertices go on the rounded surface between the old ones, and UVs and vertex
  colours are blended at each one, so the texture stays put.
- An edge folded **more than 65°** stays hard: a box stays a box and a dome keeps the sharp line at its foot, while an
  eight-sided (45°) or six-sided (60°) tube becomes round. Two large plates that meet at less than 65° are rounded
  into each other; leave such a part at 0.
- The dial is a **ceiling**, not a promise. Vertices are spent where they round the part most, and a ring is rounded
  whole or not at all, so a flat part gains nothing. The Generate log prints what happened per part: `VEHICLE TURRET
  'Fused_T_Barbaros_Part_733': 1722 -> 2141 verts (welded from 3813 raw; dial -25% = target 2152; vertices added)`.
- **A small part on its own needs a lower dial than a large one, and some need more than the dial has.** An
  eight-sided tube that is a part by itself has 16 welded vertices and its smallest step is 24 (both rims and the
  diagonals between them): more than -100 gives, so it cannot be rounded on its own. Fuse it with its neighbours in the
  Model Fuser and the larger part's dial covers it. The log says which case it is: `...; none added: the smallest step
  is 24 vertices, more than the dial's -100% gives)`, or, where the dial reaches, `...; none added: the smallest step is
  8 vertices, a dial of -25%)`. A part with nothing to round reads `none added: nothing to round`.
- Added vertices count against the unit's budget like any others. Pay for them with a harder cut on a role nobody
  looks at closely. **Verify**'s projection shows `at most ~N` for a negative dial: a ceiling counted on the probe's raw
  vertices, usually well above what Generate adds. The Generate log has the real count.
- Like every reduce tier that welds, the pass drops a face that lies exactly on another one (the back of a sheet
  modelled as two faces). On the Barbaros that is none on the gunhouses and 861 of 2,178 faces on one undecided part.
  Check a part built from such sheets from both sides after Generate, or leave its dial at 0.
- On the **Blender** backend the project's own copy of `vehicle_rig.py` (in `Tools/`) must be the one that has this
  pass. When it is older the Lab stops and names the file, because the old script would ignore the dial without a word.
  The source-skeleton fast path skips geometry work, so saved negative dials do not require the newer script there.

The part is welded across its materials first and shaded smooth between its hard edges; the normals stored in the file
are dropped for it, because they describe the flat panels.

The **Visibility** filter can isolate parts that escape-ray probing found fully enclosed. It is conservative: anything
visible through an opening counts as external. Review interior parts before marking them Ignore.

### Placing parts — floating or intersecting props

Some sources ship props that hover or cut through each other: the steam frigate's original file has **54 parts with
nothing under their footprint**, a lifeboat hanging 0.79 above its deck among them. The pipeline does not cause it —
measured end to end, the Cutter keeps 962/962 parts in place, the Fuser 20/20 groups, the probe 20/20 — so the
correction is per part, by hand. **Click a row** to select it and a **Placement** box appears under the list:
**Offset (X, Y, Z)** nudges the part, **Scale (X, Y, Z)** resizes it about its own centre, **Reset** clears both;
placed rows carry a ⇄ tag. The numbers are in the model file's own axes and units — the same frame as the row's
centre/size and the second model's Offset — and they apply *before* the Orientation straightening, so Probe and
Generate agree. **Re-Probe** to see a placement in the preview, **Generate** to bake it; the Generate log prints each
placed part's centre and size before and after (`VEHICLE PLACED`). Placements are saved in the recipe and survive a
re-Probe by part name, like roles. If the Model Fuser renames a group's node — it is named after the group's
first member, so changing the membership renames it — a re-Probe carries the role and the placement over to the one
fresh row with the same `Fused_<group>_` prefix and says so in the status. The source-skeleton fast path leaves meshes as authored, so it ignores placement
and says so in the log.

**Re-pointed at a fused file.** A fuse renames every part it groups, so the roles kept by name have nothing to land on.
A re-Probe first checks the role lists in `Assets/FactorySource/VehicleLab/<Output GLB file name>_oars.txt`,
`_sails.txt`, and so on for each part that is new to the session. It uses the lists when the output GLB exists
and is at least as recent as every list. When the Default dial is zero, Generate clears its list. Probe
ignores a legacy Default list that predates the rest of the batch. A part without a role from those lists
takes the role its fuse-group members share, read from
`<source>.fuse-report.txt`; a member split since the fuse votes with the part it was cut from. A group whose members
disagree stays undecided, and the status names it with its members' roles. A group whose members are all Default
decides nothing and is not named. The last Generate wins over the members, even when they were re-marked since.
A role taken from the members is a guess: they carry the roles of the unfused file, and on the Khelandion galley only
2 of the 9 parts that got a role this way matched what was last generated (five came back Ignored). The status counts
those parts and the Console names each one with "(fuse group)" behind it; check them before Generate.
A part the session already listed keeps the role it has, Default included, and **＜new model＞** starts from nothing.
So after a probe that came back undecided, **Reload** the recipe before probing again. Not covered: a second model's
fuse report (only the Raw model's is read), and source bones on the source-skeleton fast path.

**The source changed after Probe.** Probe records the Raw model (and the Second model, when one is set) it read: its
path, write time and size. When you press **Generate** and either file differs (re-fused, re-saved or re-pointed),
the Lab re-probes first, with the carry-overs above. It generates only when the new parts need no review:
- every marking lands, on the mesh parts and on the source bones alike, whichever path generates. A role lands by
  name, through a renamed fused group, or on a split child new to the session. A placement lands by name or through a
  renamed fused group only, because split children do not inherit placements;
- no new part or bone takes a role nobody set (a name guess, such as Rigging for "propeller", which contains "rope", or
  a role recovered from the last Generate or the fuse report). A bone already in the session keeps its role, Default
  included, so a bone you cleared from its guess stays cleared;
- the source-skeleton fast path does not switch on or off.

The DONE status then ends with "Re-probed first: …".

Otherwise Generate stops before writing anything and **changes nothing**: the parts list, its markings, the turntable
and the probe record stay as they were. The status names each marking that would not carry over (with its role, or
"placement") and each new part with the role it would take. Two marked members of one fused group that are now a
single part count as not carried: neither role is given to that part. A manual Probe says so in its status too.
On a Blender-probed source (OBJ, .blend), the Lab publishes the preview FBX only after accepting the probe.
A nested split child carries the nearest marked ancestor's role. Generate stops if another marked ancestor
has no part left to carry its role.

If the file changes again while the Lab re-probes it, Generate keeps the last accepted rows and preview and reports
that the source changed again. Press Generate again to check the newest file.

From the stop, either point the field back at the file you probed (Generate then runs as before), or press
**Probe parts** to take the new file's parts. Probe parts drops the named markings, so check those rows before you
generate. Pressing Generate again without either changes nothing and stops again.

A session whose parts came from **Load recipe** has no probe record, and Generate runs those parts as saved, as
before. Probe once to turn the check on.

## 4. Tune and generate

For ordinary wheels, leave **Axle axis = Auto**, **Spin frames = 15**, and start with one full turn. If the wheels roll
backward, reverse the sign of **Spin degrees**. Tracks, trails, gun deployment/recoil, rotors, and wave rock reveal their
own controls only when the corresponding roles are present.

**A screw or propeller that wobbles: Wheel centre (2026-11-23).** A wheel bone sits at the middle of the wheel's bounding
box. That is the axle of a round wheel, and of a propeller with an even number of blades. With an odd number (3, 5, 7) one
blade points up while two point down and out, so the box is not centred on the shaft and the screw turns about a point
beside it. Set **Wheel centre = Surface centroid (screws, propellers)** in *Spin — wheels & tracks* and press **Generate
rig** again: the bone moves to the area-weighted middle of the wheel's surface, which lies on the shaft whatever the blade
count. Generate shows where it went, in the status box under the button and in the Console:

```
VEHICLE wheel centre: Wheel_00 at its surface centroid (0.005,6.006,0.312), 0.071 from the box centre
```

Measured on the H.L. Hunley's three-bladed screw (0.60 wide, hub radius 0.067): the box centre lies 0.072 off the shaft,
the surface centroid 0.006. The setting is one per model, covers every part marked **Wheel** and is saved in the recipe
as `wheelCentre`. Rotors keep their hub.

- **The screw must come out as ONE wheel.** Parts are grouped into wheels as before - a part joins the biggest part
  whose centre is near enough - and the centroid is taken per wheel. A screw that is one part, like the Hunley's, is one
  wheel. A propeller cut into separate blades is NOT: the biggest part is a blade, the other blades lie outside its
  reach, and each blade becomes a wheel of its own turning about itself (measured: three blades and a hub, three wheel
  bones, none on the shaft). The `VEHICLE RIG DONE` line counts them - `4 wheel part(s) clustered into 3 wheel(s)` is
  that case. Join the blades and hub into one part in the Model Fuser first.
- **Every part of a wheel is weighed**, where Box centre reads only the biggest. A part marked Wheel that sits beside the
  axle - a bracket, a fender - pulls the pivot towards it under this setting.
- **What moves and what does not.** Only the bone's pivot moves, and only across the axle. The axle direction, the
  rolling-contact radius and the tread's wheel geometry still read the box. Two things read the bone and follow it: a
  tread's wrap bones, and the spoke-symmetry snap of a ground wheel's degrees, which measures the rim about the bone -
  a wheel on the ground whose pivot moves far can come out at another snapped speed.
- **A wheel with no surface area** keeps its box centre, and the status box says so (`*** WARNING: wheel centre`).
- On the source-skeleton fast path the source's own bones are the pivots: the setting is greyed out and not sent.
- Leave it at **Box centre** for round wheels: every earlier recipe bakes exactly as before. On a tracked vehicle keep
  **Box centre** as well: the tread's path is fitted to the wheels' boxes, and how a tread looks around wheel bones moved
  off them has not been judged.

**A wheel that orbits another wheel: Wheel parts (2026-12-14).** Parts marked **Wheel** are grouped into wheels by
distance: taken biggest first, a part joins the first bigger Wheel part whose centre lies within 3/4 of that part's
largest size, and the whole group turns about that bigger part's centre. That is right for a wheel that came in several parts (tire, rim, spokes,
bolts). It is wrong for parts that are whole wheels already and stand closer together than they are long. A battering
ram's two axles, each fused with both its wheels into one part, are 180 long across the vehicle and 52 thick, and stand
closer together than 135 (3/4 of 180): both went onto one bone at the rear axle, and in the preview the front pair swung
round it, over the roof. The `VEHICLE RIG DONE` line shows it: `2 wheel part(s) clustered into 1 wheel(s)`.

Set **Wheel parts = Every part its own wheel** in *Spin — wheels & tracks* and press **Generate rig** again. No part
joins another. Each Wheel or Secondary wheel part gets its own bone, with the pivot set by **Wheel centre**. The
setting also applies when spin animation is disabled. Generate reports the count in the status box under
the button and in the Console:

```
VEHICLE wheel grouping: every part its own wheel - 2 wheel(s)
```

Measured on that ram: grouped by distance, the wheels' mesh centre travels 103.7 over the Spin clip (the model is 196
long); with every part its own wheel, 0.04 and 0.06. The setting is one per model and is saved in the recipe as
`wheelGroup`.

- **It is a choice, not a detection.** The Lab does not try to tell two axles standing close from one wheel cut in
  two: a saved recipe's propeller shaft, cut lengthwise into two halves, is one wheel only because its halves group by
  distance, and a narrower reach that parted the ram's axles would part those halves too.
  **Verify** counts the parts on each wheel and names this setting when parts share a centre.
- **Fuse each wheel into one part first.** With this setting a wheel still in several parts falls apart: its bolt
  becomes a wheel of its own, turning about itself.
- **Set the Axle axis too.** An axle with its wheels is longer than it is thick, so **Auto** (the thinnest size) reads
  its axle wrong: pick the axis that runs across the vehicle (on the ram: X).
- **With the axis set, a wheel's diameter is read across it.** Under this setting a part's diameter is its largest size
  across the chosen axle, so an axle part counts as its wheels (52 on the ram, not 180), and two axles of unequal length
  with the same wheels turn at the same speed. The diameter sets how fast a wheel turns beside wheels of another size
  and, on a tracked vehicle, the size of a tread's wheels. On **Auto** it is the part's largest size, as it is without
  this setting. **Verify** estimates each wheel's diameter from the last Probe (`wheel ⌀…`) and says which of the two it is.
- **An older rig script in the project.** With the Blender backend, a project that keeps its own older
  `Tools/vehicle_rig.py` would ignore the setting or read the diameters differently; Generate refuses and names the
  file instead of rigging something else without a word.
- Rotors keep their own grouping (one hub per rotor role). On the source-skeleton fast path the source's own bones are
  the wheels: the setting is greyed out and not sent.
- Leave it at **Grouped by distance** otherwise: every earlier recipe bakes exactly as before.

**Recoil, as Generate reports it (2026-11-07).** With **Recoil (fraction of tube)** set, Generate prints the breech
clearance at full recoil:

```
VEHICLE RECOIL breech clearance at full recoil: 0.90 above the model's lowest static point (Z -1.00)
```

A `*** WARNING ... it will punch through the ground` instead means the deployed, recoiled breech goes below the model's
lowest part: lower **Recoil (fraction of tube)** or **Gun raise on deploy (deg)**. A tube whose marked points coincide
has no length to recoil along: Generate warns `the tube's breech and muzzle coincide (a zero span)` and makes no recoil
arm, so mark the tube parts that have a length. **Gun pivot (breech→muzzle)** at 1.0, the muzzle end, now elevates and
recoils along the full bore, the same way as any other pivot.

**The whole gun rolls back when it fires: Roll back (2026-12-28).** **Recoil (fraction of tube)** slides the tube on
its carriage. **Roll back (fraction of tube)**, below it in the *Gun* section, moves the carriage itself: when the gun
fires, the whole model rolls back on its wheels, stands for a moment and rolls forward again to where it stood. Use it
alone for a gun that has no recoil system, or beside the barrel's recoil.

| Setting | What it does |
|---|---|
| **Roll back (fraction of tube)** | The distance, as a fraction of the tube's length (the breech-to-muzzle span Generate prints as `VEHICLE gun pivot`). 0 to 3. 0 is off, and nothing is added to the rig. |
| **Roll-back frames** | How long the trip takes: 8 to 400 frames, counted from the end of the lead-in. The gun runs back over the first 3/10 of them (fast at the shot, then slowing), stands for 1/10 and rolls forward over the rest. One more frame then holds it at rest. |
| **Recoil lead-in (frames)** | Shared with the barrel's recoil: both start when it ends. |

The travel is part of the `Recoil` clip, so it plays when `Recoil` is the Attack clip. Set that in the Animation Lab
by hand: **Auto-detect** leaves the Attack clip empty, and the Lab's status line after Generate names it
(`Attack = Recoil`). With both motions enabled, the clip lasts for the lead-in, the longer of **Recoil frames** and
**Roll-back frames**, and one extra frame so the game samples both motions at rest. With rollback alone, count the
lead-in, **Roll-back frames**, and the extra frame. Pick `Recoil` in the Lab's preview to see the motion.
Generate prints two lines; these are a WW1 anti-tank gun with a 13.7-unit tube, Roll back 1.47 and 130 frames:

```
VEHICLE ROLLBACK ARM: pivot (-0.01, -0.00, -571.03), R=577.9 for a 20.18-unit roll (1.470 of a 13.7-unit tube, residual tilt 2.0 deg) below the wheels' middle (-0.01, -0.00, 6.84) — the carriage and every bone on it hang from it
VEHICLE ROLLBACK clip: the carriage rolls 20.18 units back over 39 frame(s), stands 13, rolls forward over 78, from frame 0 of 'Recoil'; 2 wheel(s) turn with it (deg): Wheel_00=171.7, Wheel_01=171.7
```

- **It needs a gun part**: Gun, or a Muzzle or a Cradle on its own. The gun rolls away from its muzzle, level with the
  ground, and the distance is a fraction of that part's breech-to-muzzle length. With none marked Generate prints
  `VEHICLE ROLLBACK *** WARNING: no gun tube to roll back from`. A tube raised past 78 degrees
  (a mortar) triggers `VEHICLE ROLLBACK *** WARNING: the tube has no length along the ground`. Both warnings mean
  Generate skipped the rollback and kept the original bone hierarchy.
- **Wheels on the ground turn with it**, by the distance over their own radius, the way a wheel that is pushed back
  rolls, and forwards again. That does not depend on the **Spin degrees** dial or its sign. The log gives each wheel's
  turn in degrees. A wheel off the ground (a propeller marked Wheel) and a rotor do not turn. A tracked vehicle keeps
  its wheels and tracks still: only the hull travels, and the log says so.
- **How it is built.** Two bones are added. `RootRoll` is a hidden arm whose pivot sits far below the middle of the
  wheels (below the gun's trunnion on a model without wheels). `RootRollBody` hangs from it and carries the body and
  every other bone. Turning the arm a little swings the whole model along a long arc. The barrel's `RecoilArm` is the
  same construction, for the same reason: the game draws a part that hangs under a turning bone, while a bone's own
  slide does not show. The roll is rotation only: the bake's rig step gives the same travel with **Keep bone
  translations** on and off.
- **The price of the arc.** At the far end of the travel the model is tilted by 2 degrees, muzzle up, and stands lower
  by distance² / (2 × radius): 0.35 units on that gun, for a roll of 20.
- **Small steps near rest.** The game stores a bone's turn in 16 bits, and coarsely close to no turn at all: the
  first step away from rest is about 2% of the travel (0.4 units on that gun's 20), the next ones 0.8%, 0.6% and
  shrinking. The gun's last approach to its place is therefore a few small steps, not a glide. Derived from the game's
  clip encoder; not seen.
- **A long way in few frames** turns the wheels faster than a clip can show: past half a turn between two frames a
  wheel plays backwards. Generate warns: `VEHICLE ROLLBACK *** WARNING: a wheel turns more than 170 degrees in the
  first frame`. Raise **Roll-back frames** or lower **Roll back**.
- **A gun on a turret** rolls the way the tube points in the model as it stands, also when the turret is aimed
  elsewhere in game. A gun set across its carriage slides sideways: its wheels' turn is 0.
- **Bake it with the Lab's usual settings**: Convert raw rig on, and for an artillery donor **Clear aim layer** on. The
  arm is one of the first bones of the skeleton, and a donor's leftover aim rotation that lands on it by number would
  swing the whole unit.
- **If the unit moves or fires again while the clip plays**, the model jumps to where the new clip puts it. With the
  barrel's recoil that was a small pop of the tube; with a roll it is the whole gun, by up to the roll's distance. Keep
  the clip short enough for the game's pace: 48 frames is two seconds.
- **A recipe without the setting bakes exactly as before.** Generate adds the two bones when it can animate the
  requested rollback. The recipe keeps the two dials as `rollBack` and `rollFrames`.
- **Not on the source-skeleton path** (**Use source skeleton**), which keeps the model's own bones and adds none. The
  Lab says so under the dial.
- **Playback verification.** In the generated file for that gun, the wheels' middle travels 20.18 units back and
  returns to its starting point. While it rolls, the wheel's lowest point moves at 1% to 4% of the axle's speed.
  The Lab's Unity preview matched Blender across a test rig's combined recoil clip. The Unity asset bake and in-game
  playback still need verification.

For a helicopter:

- assign the blade disc and its moving hub/shaft to **Rotor**, but keep a stationary mast or engine housing as Body;
- assign the tail blades and their moving hub to **Tail rotor**;
- use **Tail-rotor axle** and yaw/pitch trim only when Auto does not keep the fan flat in its ring;
- judge the rotation plane with Pause and frame-step, not from one still frame.

**Double-sided (fix see-through parts).** The game culls backfaces, so a single-sided / CAD-style source (thin
wheel spokes, flat plates, an open frame) renders see-through from the wrong angle. Tick **Double-sided** and the
rig export appends a reversed copy of every face to the Spin GLB — genuinely two-sided geometry, nudged slightly
inward so it never reads as ~50% transparent, with the skin weights carried onto the new faces. Because the fix
is in the exported GLB, it just works in every preview (this turntable, the Model Factory, the Animation Lab) and
in-game — no Model Factory option is involved (that checkbox was removed). It **doubles the triangle count**; the
Model Factory's **Reduce to ~tris** still caps the shipped mesh, so lower that if you are near the vertex budget.
Leave it **off** for models that are already solid.

**Fix inside-out faces.** Some sources ship with part of their winding **inverted** — from outside you see through
the near hull wall while the far wall's *interior* renders. Tick this and at export the islands that provably face
the hull's interior (inverted side planking, judged against an axis through the hull belly) are **reversed** — the
cheap, no-extra-triangles fix. Everything the test cannot call decisively keeps the artist's winding, as do marked
**Sail** and **Oar** meshes. Do not expect it to fix sails or flags: no flip can show both sides of a sheet — mark
those **Sail** instead. (A blunt whole-model recalc, and then a sheet-detection heuristic, were both tried and
rejected: each flipped or missed authored surfaces; explicit marking wins.) Global **Double-sided** remains for
models that need both sides everywhere; when combined, this fix runs first.

**Sails.** Mark the canvas **Sail** (dropdown; `S` marks Structure). All sail parts weld to one `Sail` bone and are **exported
double-sided** (unless the Sail row's **2-sided** box is unticked) — canvas must read from both tacks — with the artist's winding untouched. The rig also authors a
separate **`Furl` clip** whose frame 1 **flips the canvas 180° below the keel** (rotation-only — the same
Deploy-proven stance mechanism the trails use; an earlier translation-based strike fought the converter's
rest-fold and location-strip and shipped misplaced). Use it as a **stance, never as an animation to play**: the
clip format has no visibility or alpha, so out-of-sight *is* the disappear, and the clean on/off comes from never
playing the move. Assign after baking: Idle/reference = **`Furl[0..0]`** (frame 0 of `Furl` is always the fully
DEPLOYED state, and the reference clip's frame 0 becomes the model's REST — never reference `Spin[0..0]` on a
rig with flags or sails: `Spin` holds its strike on *every* frame, so the hidden pose would bake into the rest
skeleton, and the bake's grounding then lifts the whole model by the struck part's depth — the sky-floating
TOW, 2026-09-12; since 2026-09-20 every animated bake grounds, so this applies to every unit, and the bake warns
in the log when the lift is worth more than a quarter of the model's height) · Idle stance (override) = `Furl[1..1]` (a ship under oars, no canvas) · Movement = `Spin`
(sails up) · **After-move and Pre-move empty** — the state change swaps the pose in one tick. **Keep bone
translations** can stay **OFF**: the strike is pure rotation.

**Fold sail at idle** (checkbox under the sails notice) swaps the strike for the vanilla ships' look: instead of
vanishing below the keel, the idle canvas **curls up to the yard** — a hand-close roll on a generated
`Sail → SailF1 → SailF2 → SailF3` fold chain, the canvas band-skinned in height **quarters** and every fold
joint bending the **same way**, like fingers closing onto a palm (the top band). At the default 270° total each
joint bends 90°: the canvas's **foot lands at the beam**, tucked against the yard in a C-shaped roll — the way
a brailed sail actually gathers, and the gather *moves* like a hand closing. Still **pure rotation** (per-bone
*scale* is the pipeline's known trap — deploy_convert strips it for a reason). Rigging keeps standing — it
rides the root `Sail` bone, which holds. Three controls: **Fold frames** (default 12) spans the gather over
real frames, **Curl** (default 270° total) sets how far the roll closes — less = a looser, more open curl —
and **Reverse curl direction** mirrors the roll to the other side of the sail plane (which way is "backwards"
depends on the source model's facing; the reverse direction curls against the billow camber and bundles a
little looser). A fourth control, **Sag (gravity)**, drapes the folded roll: gravity pulls each cloth segment
toward hanging vertical, squashing the roll's horizontal spread — 0 = the free zero-g curl, 0.5 ≈ half the
protruding width, 1 = hangs flat (and slightly lower, as drooping cloth does). The bands' authored billow
camber survives (rotations can't flatten a curved sheet), so the last of the fore-aft depth is set by the
source canvas.

With frames, the fold is the **deployment mechanic** applied to canvas — assign like the split-trail gun:
Idle/reference = `Furl[0..0]` (deployed — see the reference rule above) · Idle stance (override) = `Furl[N..N]`
(held folded) · Movement = `Spin` (sails up) · **Pre-move = `Furl[N..0]`** (the canvas lets out as the ship gets
under way) · **After-move = `Furl[0..N]`** (it gathers on arrival) — or leave Pre/After empty for a one-tick
swap. Not available on the source-skeleton fast path (the fold needs generated bones and band skinning);
regenerate and rebake to apply.

**Flag fold (land units)** *(2026-09-12, the TOW launcher's tripod)*. A **Flag**-marked part defaults to the
ships' naval strike: deployed at idle, mirrored below the keel while moving — which on land means it
**disappears into the terrain** (the clip format has no visibility channel; out-of-sight *is* the disappear).
Assign that default as: Idle/reference = `Furl[0..0]` (deployed) · Movement = `Spin` (struck) · Pre/After
empty — or just press **Auto-detect**, which recognizes the flag/sail rig. When you'd rather *see* the part
stow than vanish, tick **Fold mode (instead of the naval strike)** in the Deploy section: the Flag bone's
hinge moves to the **top of the flag geometry** (where a tripod meets its launcher) and the `Furl` clip plays
a fold by the dialed angle (−175..175°, ~100° tucks a tripod against its mount; negative folds the other way)
over the **Flag fold frames**. Assign like any deploy: Idle/reference = `Furl[0..0]` · Movement = `Spin` (holds
the folded pose) · **Pre-move = `Furl[0..N]`** (folds — the unit waits for it) · **After-move = `Furl[N..0]`**
(redeploys on arrival). Angle **0** in fold mode means the part simply **stays deployed** while moving — never
struck. Fold mode is not available on the source-skeleton fast path.

**Banners while moving** *(2026-12-26)*. A part marked **Banner** is **always shown, in the same place**: at idle
and while the unit moves. Its `Banner` bone is a child of the body bone and no clip keys it, so there is nothing to
assign for it in the Animation Lab; it rocks with the hull under Wave rock like any body part. The flags beside it
are struck or folded as described above, by their own box and hinge. A model with banners and no Flag part gets no
`Flag` bone, and no `Furl` clip unless a sail makes one. To hide the banners while the unit moves, tick **Hide
banners while moving** in the Deploy section (recipe key `bannerHide`, sent to the rig as `bannerhide=on`): the
`Banner` bone is then a child of the `Flag` bone and the banners are flag parts in everything the paragraph above
says: struck below the keel through `Spin`, or folded with the flags in Fold mode. Regenerate and rebake after
changing the box. **Recipes saved before 2026-12-26** have no such key and hid their banners while moving; they now
show them, from the next Generate on. An animated unit whose only flag parts were banners, with no sail, also loses
its `Furl` clip that way: if its registry entry names `Furl` (Idle/reference `Furl[0..0]`), the next bake stops
because that clip is gone — press **Auto-detect** in the Animation Lab again, or tick the box to keep the old rig.
When nothing else on the model moves (no wheel, oar or wave rock either) the rig has **no clip at all**, Auto-detect
finds none, and only the ticked box lets the model bake animated. Beside a shown banner a flag in Fold mode hinges
at the top of the flags alone (the banner used to count), and the log's flag line reads "flags held … (the banners
stay shown)". **The box acts on the rig**: it hides a banner in the Lab's preview and in an animated bake. A static
bake drops the rig and shows its banners all the time, with the box in either state. On the Blender backend a project copy of `vehicle_rig.py` older than the box is refused by name.

**Oars (galley rowing).** A galley's oars usually arrive as a **few merged meshes** — all the poles in one, all the
blades in another (often split front/back) — each mesh holding *every* oar across *both* banks. Mark those meshes
**Oar** (`O`). Unlike any other role, one marked mesh becomes **many** bones: the rig recovers each individual oar
(by projecting the geometry onto the plane perpendicular to the common pole direction, where each oar separates
cleanly), gives it a bone at its oarlock, and bakes a unison rowing stroke into `Spin` — a fore-aft **Sweep** about
the oarlock plus a phase-locked **Dip** (blades drop into the water on the aft drive, lift clear on the recovery). It
adds one bone per oar (~60 on a full galley), well within the skeleton budget. Tune **Sweep**, **Dip**, and **Stroke
frames** while watching the preview loop — the believable-from-a-distance amplitudes are a judgement made on the
moving turntable, not a still frame. The two banks are told apart by which way the hull runs: **Hull length axis** in
the Oars section. It is the same dial as Wave rock's: X or Y chosen in either place holds for both, also while the wave
is off — so if you once forced it for the rock, check that it names the axis the hull really runs along. On **Auto** the
oars measure the hull *without* its oars and take the longer horizontal extent, so a galley whose file runs along Y rows
exactly like one along X — the rowing needs no Orientation turn (the log then says `VEHICLE ROWING hull: runs along Y`).
The wave rock's Auto measures the whole model, oars included; the two can differ only on a boat that is wider than it is
long once its oars are out. Following the hull's axis holds for the oars and the wave rock only: the sail strike (Furl), a flag held below the keel and **Fix inside-out faces** still read the hull along X, so a
ship that uses those is better turned with Orientation ▸ Yaw Z first. If Generate reports a `modelled oar rake` near 90 and
the oars swing about points along the hull, Auto took the wrong axis (a hull wider than it is long): pick X or Y by
hand. If the ship **rows backwards** (blades push water toward the bow while in the
water), make **Sweep negative** — the same sign convention as Spin degrees for wheels that roll the wrong way. If the blades knife through the water edge-on instead of scooping, the source
models them *feathered* — set **Blade roll (deg)** (typically 90) to spin each oar about its own long axis in the
rest geometry; the cylindrical pole shows no change, only the blade face squares to the water. The oars row
whenever the movement clip plays; no Model Factory option is
involved. Marked oar meshes **keep their authored winding**: blades usually ship as front/back sheet pairs (already
two-sided by construction), so the **Fix inside-out faces** recalc skips them — recalculating an open sheet picks
an arbitrary side and culls half the blades. The rest of the model follows the Double-sided / inside-out checkboxes. For a rigged source, turn off **Use source skeleton (fast path)** first: oar recovery needs the merged mesh
geometry, not the source skeleton's bone rows. If wheel spin or wave rock requests a longer `Spin` clip, Stroke frames
is treated as the preferred period and the nearest whole number of strokes is fitted across the shared clip so it
loops without a pause or snap.

**Generate backend** is saved with the recipe: **Editor default**, **Blender**, or the **C#** route. The C# choice says
**C# + C++ kernels** when native kernels are available and **C# (managed kernels)** otherwise, followed by the Blender
fallback availability.
The fallback label appears only when Blender is detected through its saved executable path, a standard installation,
or `PATH`. Without it, the Blender choice says **Blender (unavailable)** and the C# choice ends in **(Blender fallback unavailable)**;
**Editor default** also reflects that availability. Supported C# models still generate. If a model needs Blender,
generation stops with the unsupported-operation reason and instructions to install Blender or set its executable
in the Model Factory Settings. An existing output GLB is preserved when Blender cannot start.
The editor default is C# unless changed through **Tools ▸ HAF ▸ Vehicle Generate default** (before 2026-10-27 it was Blender;
a valid preference set earlier still wins). Blank or unrecognized preferences use the C# factory default. There is no
separate C++ backend: the C# route uses native kernels when available, and the result line reports native/managed kernel
availability, including the managed fallback reason.

The C# log uses `VEHICLE timing:` lines for import, prep, reduce, **rig + skin + join**, **clips**, **mesh + export prep**,
and GLB export. These are the C# port's stage boundaries: skinning and joining happen in its rig stage, clips in its
action stage, and mesh finishing/export preparation in its final stage. They are not one-to-one with Blender's timing labels.
The C# path generates supported glTF rigs in-process and previews the written GLB, moving treads included (Rigid links
too). Skinned or animated `.fbx` sources, the few tread shapes listed in [Capabilities.md](Capabilities.md) and named
image-editing limits use Blender; the status names the backend and fallback reason.
For alpha-reading JPEG textures, C# retains the original JPEG: glTF defines its texture alpha as 1, so material
and vertex alpha still apply normally. Blender converts that image to PNG instead. Backend acceptance verifies
identical decoded RGBA pixels and checks every other GLB field and non-image buffer byte. Brightness edits that
require changing texture pixels remain a named Blender limit.
C# replaces the output after the new GLB is complete; cancellation preserves the previous file. The backend acceptance row in **Bake Tests** generates
every saved recipe both ways and checks its GLB, diagnostics, gun span sidecar and Lab golden. A named fallback is
reported separately from a C# pass.

**Save recipe** writes the recipe you loaded, or, for a model without one, a recipe named after the model file. When
**Raw model** is another file than the loaded recipe was saved for, Save asks once what you mean:

- **Re-point**: the same vehicle in a new file (a revised export, a split or fused file). The recipe keeps its name and
  takes the new model; its old state is kept as `<recipe>.json.<old model>.bak~` beside the usual `.bak~`.
  Save numbers the separate backup if that name is already taken. If the old source is missing from the recipe, the backup uses `unknown-source`.
- **New recipe**: a different vehicle. It is saved under the new model's own name and the loaded recipe stays as it is.
  If both models have the same filename, Save uses the first free numbered name, such as `scene_2.json`.
- **Cancel**: nothing is written.

A **Raw model** emptied while a recipe is loaded is asked about in the same way. A loaded recipe that cannot be read at
all (damaged, or empty) is too; whichever answer writes over it, the damaged file is kept as
`<recipe>.json.unknown-source.bak~` and the `.bak~` is left as it is, because that may be the last good state.

Save asks one more thing, when the recipe and **Raw model** agree but the parts in the window were probed from another
file (you probed one model and then put the path of another back): saving would store that file's parts in this
model's recipe. Cancel and press **Probe** first, or choose **Save anyway**.

Press **Verify**, resolve meaningful warnings, optionally **Save recipe**, then press **Generate rig**. The Verify report
is a separate window on the screen the Lab is on; drag it anywhere on that screen and it stays there for the next press
(left on another screen, it is brought back over the Lab). The output path is
copied to the clipboard and the generated animation appears in the preview. Re-run **Generate rig** after changing any
role, orientation, axle, or motion control; Animation Lab otherwise keeps using the older GLB on disk.

## 5. Know what each preview proves

| Surface | Trust it for | Do not trust it for |
|---|---|---|
| **Vehicle Lab preview** | Part grouping, pivots, axes, rotation direction, generated clips | Final HAF atlas or in-game material appearance. **Checker** deliberately replaces materials. |
| **Model Factory post-Bake preview** | Baked geometry and atlas mapping/material boundaries | Final lighting, gloss, or exact in-game colour. It uses editor lighting. |
| **Exported `<name>_Atlas` PNG** | The actual packed pixels | Whether the runtime shader and donor presentation look right. |
| **Humankind** | Final model, materials, animation, scale, donor effects, and performance | Nothing downstream remains; this is authoritative. |

## 6. Configure the generated GLB

In **Model Factory**, select or create the unit entry, set **Model file** to the generated GLB, and open
**Animation Lab**. Press **Auto-detect settings from the model**, then review what it chose.

For wheels/tracks, the expected recipe is:

- **State-driven ON**
- Idle/reference: `Spin[0..0]`
- Movement: `Spin`
- **Convert raw rig ON**
- **Fix 100× OFF**
- **Keep bone translations ON**

(There is no grounding toggle: every bake centres the model's box on the origin and drops its lowest point to it,
the same placement a static bake gets.)

For a rig with **flags or sails** (a `Furl` clip exists), Auto-detect fills Idle/reference = `Furl[0..0]`
instead — the deployed frame; `Spin[0..0]` would bake the struck/folded pose into the rest skeleton and the
grounding would sky-lift the unit (see *Flags* / *Flag fold* in §4). Add the Idle-stance/Pre/After clips
from the Lab's printed recipe by hand — Auto-detect leaves them empty.

For rotorcraft, override the generic Spin detection with the recipe Vehicle Lab prints:

- **State-driven OFF** — rotors spin continuously
- Clip/reference: full `Spin`
- **Convert raw rig ON**
- **Fix 100× OFF**
- **Keep bone translations ON**
- a flyer is grounded like everything else — dial its flying height with **Position offset Z**

Set Size and the target pawn in Model Factory. A donor with no unwanted animated parts is simplest.

## 7. Prove materials before reducing geometry

Click **Save (no bake)** in the Animation Lab, then return to Model Factory. For an animated multi-material
vehicle, make the first bake a control:

- **Material mode = Auto** (or Multi)
- **Reduce to ~tris = 0**
- **Keep black ON** when black cockpit, glass, tyre, or shadow materials are intentional

If that is correct, lower the triangle ceiling gradually and re-bake after each change. `Reduce to ~tris` is a triangle
ceiling, not a vertex target. Animated decimation changes topology before atlas remapping, so a small threshold change
can alter the result; one rotorcraft mapped incorrectly at 20,000 and correctly at 24,000. Use the lowest value you have
actually verified, then check the bake's `verts=` count and F8's shared pawn-buffer readout.

## 8. Build, deploy, and verify

After Bake, **rebuild and deploy the Humankind mod**. A correct editor preview does not update the bundle already loaded
by the game. Launch Humankind, enable the mod, load the target unit, and use F8 plus
`BepInEx/LogOutput.log` when the runtime result differs.

## 9. Large models — fitting the engine's draw ceiling

The engine draws **at most 16,320 quads per draw fragment** (255 sub-particles × 64 primitives, a hard 8-bit
field) and the overrun is **silent**: the mesh stores fully, but whatever baked last — masts, rigging, sails —
simply never renders in-game, with no error anywhere. Every preview shows the full model; only the game clips.
Since 0.5.7 a bake over the ceiling **can split itself — opt-in via the Factory entry's
"Multi-fragment split (over-ceiling bake)" checkbox** (default off: extra fragments are extra draw work, so
this is a conscious per-model choice; unchecked keeps the classic warn-and-clip). When enabled, the Factory
partitions the mesh into spatial chunks (`…_ModelMesh`, `…_ModelMesh_B`, …), each under the budget, and the
plugin draws every overflow chunk as its own fragment on the same unit — the engine-native way past the
ceiling, the same mechanism vanilla's detailed multi-fragment units use. The `BAKED MESH` console line reports
each chunk (`fits (N to spare)`), the split is logged as `split into K meshes`, and a **budget warning**
(console + dialog) states the total — "N quads across K fragments, K.K× the normal per-unit budget" — so the
cost stays visible even though every chunk fits. The plugin logs `[Uni][Multi] … chunk … encoded` per chunk at
load. The dial guidance below still matters — fewer triangles are still cheaper.

**Animated bakes split too, since 2026-09-20** (before that the checkbox was there but did nothing on the animated
path, and an over-ceiling rig simply lost its masts in-game). The rigged mesh is partitioned by the same splitter —
it carries bone weights and bindposes, so every chunk skins against the same skeleton and plays the same clips — and
the bake writes a `…_Split.prefab` holding one `SkinnedMeshRenderer` per chunk, which is what the skeleton is baked
from. The body is renamed `<name>_ModelMesh` so the plugin retargets the right renderer onto the donor's mesh name.

**Mind the vertex cost.** Splitting duplicates every seam vertex, and chunks share the pawn vertex buffer
(1,000,000 vanilla). How much it costs depends on where the cuts fall: the steam frigate measured 99,676 → 125,369
(**+26%**) split static, but only 99,676 → 100,648 (**+1%**) split animated — the `BAKED MESH` lines give the real
figure for your bake. A full buffer stops the game drawing units *and* districts, silently. Check F8 after a split
bake; raise the pool with `BufferOverrides` if you split more than one big model. See [Vertex-Budget](Vertex-Budget.md).
The plugin also logs a `[Uni][BUDGET]` audit line per injected unit at load, catching units baked before the
check existed.

A 395k-vertex source (a fully rigged galley: 64+ oars, sails, flags, rigging) fits under that ceiling at full
visual quality with this workflow — **delete and cut per role at the source, so the Factory's blind global
reduction never has to choose what survives**:

1. **Amputate before you diet.** Open the source in the **Model Cutter** (`Tools ▸ HAF ▸ Model Cutter`):
   Probe lists every part's disconnected-island count; split the parts hiding floating junk (the merge-distance
   slider keeps segmented ropes and trim lines whole — only genuinely distant debris separates); then, in the
   Vehicle Lab, mark the junk **Ignore**. Deleting invisible geometry is free quality — on the galley this
   removed three quarters of the raw source before any reduction ran. And when one CONNECTED part spans two
   roles (a hull welded to its deck), select its row and **Plane cut** it in two — flat slice or by surface
   orientation (*Horizontal surfaces*: deck vs bow plating) — the yellow/grey preview shows exactly which
   triangles land in `_CutA`/`_CutB`, and each half then takes its own role and reduce dial.
2. **Cut where nobody looks, spare the silhouette.** In **Vertices control**, set the per-role reduce dials by
   visibility, not uniformly: Rigging 85–90 (ropes read as lines at game distance), Structure ~80, Body and
   **Default** (the catch-all for everything still unmarked) to taste — but keep **Oar around 40 and Sail at or below 50**: blades and canvas *are* the unit's identity, and
   thin sheets are what decimation destroys first (half-blades and tattered sails read worse than fewer ropes).
   Cutting a rope past ~90 leaves floating dash fragments — lower the dial or Ignore the part outright.
   Every tier but Rigging welds the model's seams before it collapses (0.5.7), so a hull reduces as one surface
   instead of cracking along every plate; the dial counts the welded vertices, which the log reports per part.
   The weld stays within each material, so painted borders (a boot-topping stripe, plating rows, portholes) keep
   their lines instead of smearing into the neighbouring plate. Lines drawn *inside* one picture need that
   dial's **texture** box (*Keep the texture in place*, above).
   A dial **below zero** does the opposite on every tier but the four rope ones: it adds vertices and rounds a part
   that arrived too coarse (see *A negative reduce dial adds vertices* above). Spend there what you saved elsewhere.
3. **Read the projection before generating.** **Verify** now ends with per-role vertex statistics and the
   post-dial projection. Aim the generated GLB below roughly **30k triangles**: then the Factory bakes with
   **Reduce to ~tris = 0** — no global decimation at all — and still fits the ceiling.
4. **Trust the bake line, not the previews.** After Bake, the console's `BAKED MESH` line is the verdict. If it
   says OVER, lower dials or Ignore more; do not ship it — the missing geometry will be exactly the parts you
   care about, and the game will not tell you.
5. **The escape hatches for stubborn parts.** A surface see-through from one side (mirrored halves import with
   inverted winding; bow/stern-facing surfaces sit in the inside-out fix's deliberate blind spot; artists leave
   backfaces behind occluders you may Ignore away) → mark it **Rudder** (double-sided, winding-proof).
   If Rudder makes the part look worse — tubes swell, ladder rungs turn into blobs — the part holds closed solids
   too: mark it **Two-sided** instead, which doubles only the faces that need it.
   A part every automatic pass keeps damaging → **Preserve** (shipped byte-identical). Sail-attached fittings
   must be marked **Sail** or they hang in mid-air when the canvas strikes; mast fittings stay **Structure**.
6. **Re-point, don't re-classify.** When a Workshop split (or any re-export) produces a new GLB: load the
   recipe, **Browse** to the new file (marked roles are kept), **Probe** (roles re-apply by part name — only the
   new `_Part_NNN` rows need marking), Save and answer **Re-point** (Save asks once, because the recipe was saved
   for another file). Every Save keeps a `.bak~` of what it overwrites, and a re-point keeps a second copy named after
   the old file.

Beyond the single-fragment ceiling, the engine-native path is multiple meshes per unit (each with its own
16,320 budget, as vanilla's detailed units do) — the opt-in Multi-fragment split checkbox does this on **both**
bake paths (static since 0.5.7, animated since 2026-09-20; see the top of this section), at the cost of the
duplicated seam vertices it adds to the shared pawn buffer.

## 10. A worked recipe — the Khelandion galley (2026-10-20)

The settings a 149-part galley source (`khelandion_2_split.glb`, 34 MB, split on 2026-09-06 before the Fuser existed)
plays right with in game — sails struck at anchor, raised and drawing under way, oars on the water. Kept here so a
re-mark after a re-fuse or a lost recipe starts from numbers that worked, not from zero.

**Roles.** Body: the hull (`Object_7`, `Object_12_Part_003`, `Object_27`). Structure: decks and benches
(`Object_20_Part_003` is the main deck, a thin slab; `Object_3`, `Object_18_Part_001`, `Object_23`, `Object_28`,
`Object_29`). Shroud (`H`): masts, stays, ratlines — the standing rigging, which stays up while the sail furls.
Rigging (`R`): only the spars and ropes that belong to the canvas (they ride the Sail bone and strike with it; marking a
mast Rigging swings it under the hull at idle). Sail: the canvas. Oar: the three merged oar meshes (`Object_22`,
`Object_23`, `Object_24` in the source's node names). Rudder: four. Preserve: `Object_4`, `Object_5`. Ignore: 58 interior
and duplicate parts. Fix inside-out faces: on (128 parts flagged). Double-sided: off — the open oar ports show water
through them up close; that is the source's own geometry, and doubling the hull would cost a fragment.

**Reduction (%).** Rigging 90 · Shroud 85 · Structure 80 · Body 70 · Oar 63 · Sail 50 · Rudder 40 · Detail 10 ·
Default, Turret, Gun, Secondaries, Window, Railing, Chain, Deck, Wheel, Flip, Preserve 0. Structure, Body, Deck and Secondaries are weld tiers (seams welded, then
collapse); Shroud, Rigging, Railing and Chain are soup tiers (dissolve first, then collapse) — the dissolve keeps a planked flat
surface's edges straighter at the same percentage, so a deck that smears on Structure can go to Shroud instead
(it stays rigid with the hull either way; only the reduction differs).

**Oars.** Sweep 50° · Dip 18° · Lift 24° · Rake 50° · Pivot 30 % · Length 120 % · Stroke 50 frames · Blade roll 90°.

**Furl.** Fold sail at idle: off — the naval strike, a 180° flip of the Sail bone about the keel line, puts the struck
canvas under the water where the game does not draw it. (The Lab and Animation Lab previews have no water, so they
show it hanging below the hull; that is not a fault.) Fold angle 270°, 12 frames, sag 0, reverse off.

**Animation Lab.** State-driven; Idle / reference `Spin[0..0]` (the deployed frame defines the rest — never a struck
frame, it turns the bind upside-down); Idle stance (override) `Furl[1..1]`; Movement `Spin`; the rest empty.
Blender rig route; Keep bone translations on; Convert raw rig on.

**Registry (Model Factory).** Size 9; Position offset x 0, y 0.5 (fore/aft), **z −0.2** — the keel sits 0.2 below the
water plane (0.16), so the blades cross the surface on the pull and clear it on the return. An animated bake grounds
itself (keel → 0) since 2026-09-20; the +2.1 this entry carried from its 09-06 bake was the old hand-dialled lift and
floated the ship by exactly that much.

**The fused galley (since 2026-10-20; the recipe since 2026-11-25).** The game's galley is the fused bake
(`khelandion_2_split_fused_Spin.glb`): 15 groups, the three oar meshes in group O. The recipe `khelandion_2` holds it
since 2026-11-25; the unfused recipe above is kept only in `D:\Backups\HAF\2026-11-25_before-hidden-twin-rebake`.
Roles: Oar `Fused_O_Object_24`, Sail `Z`, Rudder `I` and `F`, Body `H`, Structure `S`, Rigging `L`, Shroud `D`, Window
`A`, the rest Default. The fused hull `Fused_B_Object_13` (138,357 vertices) is Default, so the Default dial carries the
hull. Reduction (%): Default 50 · Rigging 85 · Shroud 80 · Structure 80 · Body 70 · Oar 60 · Sail 50 · Rudder 40 ·
Detail 10; oar stroke, furl and registry as above. It exports 233,172 triangles in 6 meshes, the October bake's 233,398;
at Default 0 it was 357,974. A Probe after a re-fuse takes the roles back from the last bake's lists (§3).
`tools/recipe_migrate.py` still writes a recipe for a fused file from its members' roles; it takes the majority of a mixed
group, and on this galley that is wrong for four groups.

## Fast symptom map

| Symptom | First check |
|---|---|
| Rotor/shaft cannot be assigned separately | They are connected topology. Split the moving piece in the source, then Probe again. |
| Generated animation still uses old roles or axes | Press **Generate rig** again before re-baking. |
| Checker/missing texture in Vehicle Lab | Expected rigging preview; inspect the post-Bake Factory preview and atlas. |
| Whole model takes one material or becomes uniformly dark | Use **Material mode Auto/Multi** in Model Factory. Single uses one texture for the whole model. Control-bake with reduction 0. |
| Black cockpit becomes grey | Turn on **Keep black** and re-bake. |
| Materials work at reduction 0 but break when reduced | Raise the triangle ceiling until mapping is stable. |
| Tail rotor spins in the wrong plane | Adjust Tail-rotor axle/trim, then **Generate rig** again. |
| A screw or propeller wobbles about a point beside its shaft | Odd blade count: set **Wheel centre = Surface centroid** in *Spin — wheels & tracks*, then **Generate rig** again. |
| One wheel (or axle) swings round another in the preview | The parts share one bone: set **Wheel parts = Every part its own wheel** in *Spin — wheels & tracks* (and the **Axle axis**, for an axle fused with its wheels), then **Generate rig** again. |
| Wheels spin while parked or stay still while moving | Review the state-driven wheel recipe and `Spin[0..0]`/`Spin` roles. |
| A flat animated donor rotor remains over your real rotor | In Model Factory's Runtime section enable **Silence donor VFX (flashes)**, Save settings, and relaunch. This suppresses donor VFX; it does not remove donor mesh geometry. |
| First borrowed donor rotor sits too low | **Respawn after load** is only for models borrowing a donor's animated rotor, not models using their own generated rotor bones. |

For deeper diagnosis, continue with [Textures](Textures.md),
[Animation Pitfalls](Animation-Pitfalls.md), or [Donor Clip Flight](Donor-Clip-Flight.md).
