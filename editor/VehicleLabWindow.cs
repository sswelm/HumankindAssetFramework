// VehicleLabWindow.cs — "Vehicle Lab" (Tools ▸ HAF ▸ Vehicle Lab, 2026-07-25): turn a raw STATIC model into the
// rigged, animated GLB the animated bake path consumes — the hand-made Ehrhardt recipe (Animated-Models.md) as a
// dialog. Despite the name it is no longer wheels-only: the button is "Generate rig", and a FLOATING unit (the
// dug-out canoe) rigs with no wheels at all — parts marked Ignore are stripped and Wave rock authors the sway.
//   1. Browse a raw model (glb/gltf/fbx/obj/blend) and PROBE it (headless Blender lists the mesh parts).
//   2. Assign roles per part — Wheel / Turret / Body — auto-guessed from names (wheel|tyre|tire / turret); the
//      axle axis per wheel is inferred geometrically in the tool (a wheel is THIN along its axle), overridable.
//   3. Vehicleize: Blender builds Root + per-wheel bones (+Turret), rigid-skins every part, authors the LINEAR
//      "Spin" action (frame 0 = rest — Spin[0..0] is the motionless Idle), exports <name>_Spin.glb + a preview FBX.
//   4. The TURNTABLE PREVIEW plays the Spin clip on the real imported FBX (Unity can't import glb) — wheels visibly
//      spinning before you ever open the Factory. Then: Factory ▸ Browse the generated GLB, Lab: Idle Spin[0..0],
//      Movement Spin[1..N], Convert raw rig ON, Fix 100× OFF (the settings are printed on success; placement —
//      centred + grounded — is automatic on both bake paths since 2026-09-20, so there is no ground toggle).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public class VehicleLabWindow : EditorWindow
{
    [MenuItem("Tools/HAF/Vehicle Lab")]
    static void Open()
    {
        var w = GetWindow<VehicleLabWindow>("Vehicle Lab");
        w.minSize = new Vector2(680, 560);   // wide enough for the info text; tall enough for list + knobs + preview
    }

    // Default = NOT YET REVIEWED (the probe's initial state); Body is an explicit "looked at it, it's hull" verdict.
    // Both skin to Root in the rig — the split only exists so review progress is visible. Default is APPENDED so
    // the ints in saved recipes stay valid (Body=0, Wheel=1, Turret=2, Ignore=3).
    // Edgecase = "not sure yet, don't let me forget": rig-wise identical to Default (skins to Root), stays in
    // the only-unreviewed filter, exists purely as a parking flag during a review sweep. Appended (order matters
    // for saved-recipe ints).
    // Track = a tread loop: rigs STATIC like Body but gets its OWN bone (Track_NN_L/R) and therefore its own
    // mesh through the per-bone join — never welded into the hull, so future tread-motion tricks (flipbook /
    // texture scroll) can target it. Appended (saved-recipe ints must keep meaning).
    // Rotor / TailRotor appended LAST so saved-recipe role ints stay valid (Body=0 … Gun=7). Both rig like a Wheel
    // (proximity-cluster → one bone; axle = the cluster's thinnest extent) — which is geometrically correct for BOTH a
    // main rotor (flat top disc → vertical mast axle) and a tail rotor (vertical tail disc → lateral axle). They differ
    // from Wheel only downstream: a rotorcraft bakes CONTINUOUS (always spins). (Its flying height is the Position z
// dial: every bake grounds the model since 2026-09-20, flyers included, exactly as the static path always has.)
    // Trail (2026-08-22, the M114 deploy): a split-trail ARM that swings OPEN when the gun deploys — one bone hinged at
    // the end nearest the body, rotating about the vertical, mirrored per side. ("Leg" is deliberately NOT used —
    // it is reserved for a walking mech limb.) Dropdown-only for now: no shortcut key.
    // Oar (2026-09-04, the Khalandion galley): a MERGED oar mesh — every oar across both banks in one part — that the
    // rigger splits into one bone per physical oar and bakes a rowing stroke (sweep + dip) into Spin. Unlike every other
    // role, ONE marked part becomes MANY bones. Appended LAST so saved-recipe role ints stay valid. Hotkey: O.
    // Sail (2026-09-04): marked canvas — a role, not a heuristic (auto-detecting sails broke on every next surface;
    // the user's verdict: "instead of a complex algorithm, why not just mark it?"). All sail parts weld to ONE Sail
    // bone: exported double-sided (unless the Sail row's 2-sided box is unticked, 2026-12-18), excluded from the inside-out flip, and HIDDEN at idle — Spin frame 0 drops
    // the bone below the hull, frames 1..N hold it raised (Movement = Spin[1..N]). Appended LAST. Dropdown-only
    // since 2026-09-06: S now marks Structure (user request — a review pass marks far more railings than canvases).
    // Rigging (2026-09-05): marked rope/line geometry — dense tube meshes barely visible at game distance (the
    // Khalandion's ropes alone are 65k verts). Decimated by the user-dialed percentage at Generate, at the source,
    // so every downstream stage sees the slim mesh. Body-like otherwise (welds to Root). Dropdown-only, no hotkey.
    // Structure (2026-09-05): the second reduction tier — small-but-dense DETAIL geometry (railings, a carved bow
    // figure) that is more visible than rigging, so it gets its own, usually gentler, percentage dial. Same
    // weld+collapse treatment at Generate; Body-like otherwise. Dropdown-only, no hotkey.
    // Preserve (2026-09-06): geometry shipped EXACTLY as authored — never winding-flipped, never doubled (not
    // even under the global Double-sided switch); welds to the hull like Body but stays its own mesh so no
    // export pass can touch it. For parts every automatic pass keeps getting wrong. Appended LAST.
    // Since 2026-09-08 it has an OPTIONAL reduce dial: 0 (the default, and the absent-key value in old
    // recipes) keeps the byte-identical promise; a non-zero dial opts that one mutation in.
    // Flip (2026-09-08, the Triconter deck/aft-underside): winding reversed ONCE at export, applied ON TOP of
    // the inside-out fix — so a part the belly-radial test flips wrongly lands back on its authored winding
    // (user design: "Flip combined with Inside out effectively will keep it the same"), and with the fix off
    // it corrects a part that was simply authored inside-out. Reduced like Body by its own dial.
    // Detail (2026-09-08): a plain reduction tier of its own — ornament/trim geometry that wants a dial
    // between Structure and Body. Welds to the hull like Body; no exemptions, no special handling.
    // Shroud (2026-09-21, user request): the STANDING rigging — shrouds, stays, ratlines. Same soup-pass reduction as
    // Rigging (dissolve + collapse, no weld; ropes thin to lines) with its own dial, because ratlines are the densest
    // geometry on a sailing ship and want a harder cut than the running rigging. Unlike Rigging it never rides the
    // Sail bone: it holds the mast up, so it stays standing while the canvas gathers. ALWAYS APPENDED LAST: Part.role
    // is serialized as its integer, so inserting a value anywhere else renumbers every saved recipe's roles.
    enum Role { Body, Wheel, Turret, Ignore, Default, Edgecase, Caterpillar, Gun, Rotor, TailRotor, Trail, Muzzle, Cradle, Oar, Sail, Rigging, Structure, Flag, Rudder, Preserve, Flip, Detail, Shroud, Window, Railing, TwoSided, Chain, Deck, Secondaries, SecondaryWheel, Banner }   // Banner (2026-12-15, user: "split up the flag group into flag and vaandel ... vaandel would be simply the team color while the flag would cary the countries flag", then "instead of vaandel, we should call it Banner and it should always use the Team Primary Color"): a flag in everything the rig does (one fold, one strike, the doubling), told apart by its own Banner bone so the bake can treat it differently; enum 30, appended last. SecondaryWheel (2026-12-06, user: "an extra group called secondary wheel, which rotate like a wheel but are ignored for the track"): a wheel beside a tread that the tread must never wrap - the Mk I's tail wheels, a half-track's front wheels; enum 29, appended last. TwoSided (2026-11-14, user: "the double walling should be applied discriminately"): a face whose back can be seen is doubled, every other face left - for a part that mixes closed solids with single sheets; appended last. Window (2026-09-25, user: "add the reducable part type Window"): glazing as a weld reduce tier of its own; appended last, see above. Railing (2026-11-12, user: "add Railing as a new reducible classification"): deck railings, stanchions, guard wires, ladders - a SOUP tier like Rigging and Shroud with its own dial; appended last
    [Serializable] class Part { public string name; public int verts; public Vector3 center, size; public Role role;
        public int vis = -1;   // probe's escape-ray verdict: 1 = external (visible from outside), 0 = interior (never visible — strippable), -1 = unclassified (pre-visibility probe)
        public string bone = "";   // rigged sources: the bone this shard is weighted to (probe 2026-08-20) — lets a BONE row highlight its shards
        public int flip = -1;      // islands the inside-out fix would REVERSE in this part (probe 2026-09-13): 0 = keeps authored winding, -1 = unclassified (re-Probe)
        // PLACEMENT (2026-09-20, "address the floating objects"): a per-part nudge baked into the generated GLB —
        // model-file axes and units, scale about the part's own centre. Absent-key defaults (JsonUtility runs these
        // initializers) keep old recipes neutral; carried across a re-Probe by name, exactly like the role.
        public Vector3 offset = Vector3.zero; public Vector3 scale = Vector3.one; }
    static bool IsPlaced(Part p) => p.offset.sqrMagnitude > 1e-10f || (p.scale - Vector3.one).sqrMagnitude > 1e-10f;
    // THE ROLE A NEW PART IS GUESSED FROM ITS NAME (a Probe's part with no session role): VehicleLabNameGuess.cs, which
    // the Model Fuser asks too. Its numbers are this enum's; the check below logs an error on the first guess if they drift.
    internal static int GuessRoleFromName(string name) { _ = NameGuessNumbersMatch; return VehicleLabNameGuess.RoleOf(name); }
    static readonly bool NameGuessNumbersMatch = CheckNameGuessNumbers();
    static bool CheckNameGuessNumbers()
    {
        var pairs = new (int guess, Role role)[] {
            (VehicleLabNameGuess.Wheel, Role.Wheel), (VehicleLabNameGuess.Turret, Role.Turret), (VehicleLabNameGuess.Default, Role.Default),
            (VehicleLabNameGuess.Rotor, Role.Rotor), (VehicleLabNameGuess.TailRotor, Role.TailRotor), (VehicleLabNameGuess.Oar, Role.Oar),
            (VehicleLabNameGuess.Sail, Role.Sail), (VehicleLabNameGuess.Rigging, Role.Rigging), (VehicleLabNameGuess.Flag, Role.Flag),
            (VehicleLabNameGuess.Rudder, Role.Rudder), (VehicleLabNameGuess.Shroud, Role.Shroud), (VehicleLabNameGuess.Window, Role.Window),
            (VehicleLabNameGuess.Railing, Role.Railing), (VehicleLabNameGuess.Chain, Role.Chain), (VehicleLabNameGuess.Banner, Role.Banner) };
        foreach (var (guess, role) in pairs)
            if (guess != (int)role) { Debug.LogError($"[VehicleLab] VehicleLabNameGuess.cs numbers {role} {guess}, the enum {(int)role}: the name guess would give the wrong role"); return false; }
        return true;
    }


    // The Generate-time fix skips these roles entirely (authored winding wins there) — the ⟲ row tag must agree.
    static bool FixSkipsRole(Role r) => r == Role.Sail || r == Role.Oar || IsFlag(r) || r == Role.Rudder || r == Role.Preserve || r == Role.TwoSided;
    // ...and a part of a group whose Two-sided box is checked: it reaches the rig in the twosided= file, whose meshes the fix leaves alone.
    bool FixSkips(Role r) => FixSkipsRole(r) || (!FastPath && GroupTwoSided(r));

    // Everything an assignment session builds is [SerializeField]: a DOMAIN RELOAD (any recompile) must never eat
    // the marked roles again — the field incident that motivated recipes in the first place.
    [SerializeField] string srcFile = "";
    [SerializeField] string outGlb = "";   // explicit output path — never silently derived at write time (overwrite guard in Vehicleize)
    [SerializeField] List<Part> parts = new List<Part>();
    // ── SKM fast path: a rip that ships FULLY skinned (probe prints RIGBONE rows) can reuse its ARTIST skeleton —
    // mark which BONES spin instead of marking shards; Vehicleize then authors Spin on the source rig (pivots,
    // weights and weapon bones untouched). boneParts mirrors `parts` row-for-row, holding bones.
    [SerializeField] List<Part> boneParts = new List<Part>();
    [SerializeField] bool useSourceRig;
    // THE FAST-PATH PREDICATE, DEFINED ONCE (2026-08-22). The UI and Generate each had their own copy, and the
    // Deploy/gun/recoil block then read the RAW `parts` list while Generate read `boneParts` — so on a rigged
    // source (the Ehrhardt, any SKM_ rip) marking a bone as Trail or Gun left the whole section reading
    // "no trails marked" with every dial disabled, while Generate happily consumed those bone roles and shipped
    // the defaults (35°, pivot 0.5, recoil 0) with no way to change them. One predicate, one list, no drift.
    bool FastPath => useSourceRig && boneParts.Count > 0;
    // RAW COUNTS (2026-12-12, user: Verify "should tell the amount of raw vertices and quads"): each part's triangles and the quads
    // the game would count for them (QuadEstimate, the bake's estimator), from the in-process probe. Kept BESIDE the part list, not
    // in the Part: a Part is saved into the recipe, and a count the probe adds would make an untouched recipe read as unsaved after
    // a mere Probe (RecipeIsSavedClean compares the JSON; review of PR #367). Three lists because Unity serializes no dictionary:
    // they survive a script reload. Empty = not counted (a probe that ran in Blender, a recipe loaded and not probed yet): Verify
    // prints no number then. Set at the probe's swap, emptied where the part list is replaced by anything else.
    [SerializeField] List<string> rawCountNames = new List<string>();
    [SerializeField] List<int> rawCountTris = new List<int>(), rawCountQuads = new List<int>();
    // the running in-process probe's counts, until its rows are accepted; null when the rows came from Blender
    [NonSerialized] Dictionary<string, (int tris, int quads)> probeCounts;
    void SetRawCounts(Dictionary<string, (int tris, int quads)> counts)
    {
        rawCountNames.Clear(); rawCountTris.Clear(); rawCountQuads.Clear();
        if (counts == null) return;
        foreach (var kv in counts) { rawCountNames.Add(kv.Key); rawCountTris.Add(kv.Value.tris); rawCountQuads.Add(kv.Value.quads); }
    }
    Dictionary<string, (int tris, int quads)> RawCounts()
    {
        var d = new Dictionary<string, (int tris, int quads)>(StringComparer.Ordinal);
        if (rawCountTris.Count != rawCountNames.Count || rawCountQuads.Count != rawCountNames.Count) return d;   // never a number from lists that do not agree
        for (int i = 0; i < rawCountNames.Count; i++) d[rawCountNames[i]] = (rawCountTris[i], rawCountQuads[i]);
        return d;
    }
    List<Part> ActiveParts => FastPath ? boneParts : parts;
    [SerializeField] int frames = 15; [SerializeField] float degrees = -360f; [SerializeField] int axisChoice = 0;   // 0 = Auto (per wheel), 1..3 = X/Y/Z
    // TRAILS (2026-08-22): how far each split-trail arm swings open when the gun deploys, and over how many
    // frames. Mirrored per side, hinged at the arm's body end — the rigger authors it as a separate "Deploy" action.
    [SerializeField] float trailSpreadDeg = 35f; [SerializeField] int trailFrames = 12;
    // OARS (2026-09-04): the rowing stroke baked onto every recovered oar bone — a fore-aft sweep about the oarlock
    // plus a phase-locked dip (blade down on the drive, up on the recovery), unison across the whole bank. Tunable
    // because "believable from a distance" is a call made watching the preview loop, not from any one frame.
    [SerializeField] float oarSweepDeg = 24f; [SerializeField] float oarDipDeg = 18f; [SerializeField] int oarFrames = 24;
    // OAR LIFT: constant tilt re-centring the stroke height — a source whose oars are modelled raked steeply into
    // the water rides too deep at any dip; positive lifts every oar toward horizontal, dip oscillates around it.
    [SerializeField] float oarLiftDeg = 0f;
    // OAR RAKE: the horizontal twin — constant fore/aft rotation re-centring the sweep arc. A source whose oars
    // are modelled raked far aft swings "all backward" at any sweep; rake shifts the whole arc toward the bow.
    [SerializeField] float oarRakeDeg = 0f;
    // OAR PIVOT: where the oarlock (the fulcrum every rotation happens about) sits along each oar, % of its
    // inboard->outboard extent. 30 was the build's hardcoded value; lower = nearer the handle = more oar swings.
    [SerializeField] float oarPivotPct = 30f;
    // OAR LENGTH: stretch each oar along its own axis about the oarlock — the pivot stays planted at the hull,
    // the blade reaches further out and down. Pure axial scale; blade width and pole thickness untouched.
    [SerializeField] float oarLengthPct = 100f;
    // BLADE ROLL: some sources model the blades feathered — flat face parallel to the stroke — so they knife through
    // the water edge-on. Spins each oar about its own long axis in the rest geometry (the Khalandion wants 90).
    [SerializeField] float oarBladeRollDeg = 0f;
    // RIGGING REDUCE: percentage of vertices removed from Rigging-marked parts at Generate (collapse decimate,
    // at the source). 0 = untouched even when parts are marked.
    [SerializeField] float riggingReducePct = 75f;
    // STRUCTURE REDUCE: the second tier — visible-but-dense detail (railings, bow carving), usually cut gentler.
    [SerializeField] float structureReducePct = 50f;
    // BODY REDUCE: the third tier — parts explicitly marked Body. Default 0 (untouched): the hull is the model's
    // face and usually deserves the Factory's global Reduce instead.
    [SerializeField] float bodyReducePct = 0f;
    // OAR / SAIL REDUCE: the marked-role meshes themselves (the Khalandion's three merged oar meshes are dense).
    // Cut in the same pre-armature pass, so clustering/skinning land on the slim mesh. Default 0 = untouched.
    [SerializeField] float oarReducePct = 0f;
    [SerializeField] float sailReducePct = 0f;
    [SerializeField] float rudderReducePct = 0f;   // rudders ship double-sided (while their row's 2-sided box is ticked) — every kept vertex counts twice
    [SerializeField] float wheelReducePct = 0f;    // CAD-style rims/spokes are dense for what reads as a spinning disc
    [SerializeField] float flipReducePct = 0f;     // Flip role: reduced like Body; winding reversed once at export
    [SerializeField] float preserveReducePct = 0f; // Preserve role: 0 = byte-identical (the promise); >0 opts reduction in
    [SerializeField] float detailReducePct = 0f;   // Detail role: a plain reduction tier for ornament/trim geometry
    [SerializeField] float shroudReducePct = 0f;   // Shroud role: the standing rigging's own soup-pass dial (0 = untouched, like every tier added since Detail)
    [SerializeField] float turretReducePct = 0f;   // Turret role (2026-10-16, user: "could you add a turret reduce slider"): a weld tier like Gun, 0 = untouched
    [SerializeField] float gunReducePct = 0f;      // Gun role (2026-09-25, user: "add Gun part type as a reducable group"): a weld tier like Wheel, 0 = untouched
    [SerializeField] float windowReducePct = 0f;   // Window role (2026-09-25): glazing's own weld-tier dial, 0 = untouched
    [SerializeField] float railingReducePct = 0f;  // Railing role (2026-11-12): deck railings' own soup-pass dial, 0 = untouched
    [SerializeField] float deckReducePct = 0f;     // Deck role (2026-11-27, user: "could you add one additional Reduce group called Deck"): decks' own weld-tier dial, 0 = untouched
    [SerializeField] float secondariesReducePct = 0f;   // Secondaries role (2026-12-03, user: "create an extra reduce group called secondaries"): the secondary armament's own weld-tier dial, 0 = untouched; enum 28, appended last
    // Caterpillar role (2026-12-24, user: "could you make the catapilar a reducable group"): the tread parts' own dial, 0..95, 0 =
    // untouched. Static tracks: a weld tier. Rigid links: the ONE template link is cut before it is copied round the loop. The
    // conveyor: not applied (its band is re-cut to short edges so it can bend) - the row is greyed and says so.
    [SerializeField] float caterpillarReducePct = 0f;
    [SerializeField] float chainReducePct = 0f;    // Chain role (2026-11-25, user: "an additional Reduce group called Chains"): anchor chains' own soup-pass dial, 0 = untouched
    [SerializeField] float defaultReducePct = 0f;  // Default role (2026-09-19): the catch-all — every part still unmarked, cut like Body
    // TWO-SIDED AS A PROPERTY OF A GROUP (2026-12-03, user: "right now 2 sided is a separate group but I would like it to become
    // a property per group which can be enabled with a checkbox after the reduce percentage"). A box after the group's reduce
    // dial: the group's parts KEEP their role (its bone, its dial) and are named in the rig's twosided= file as well, so the
    // faces whose back shows are doubled on them exactly as on a part of the Two-sided role. Which groups have a box, and why
    // the others have none: VehicleRigArgLine.TwoSidedGroups (the recipe keys are these fields' names).
    [SerializeField] bool defaultTwoSided, shroudTwoSided, railingTwoSided, chainTwoSided, turretTwoSided, windowTwoSided, structureTwoSided, bodyTwoSided, deckTwoSided, detailTwoSided, gunTwoSided, secondariesTwoSided;
    // THE SAIL AND RUDDER ROWS' BOX (2026-12-18, user: "sometimes the sails are already double sided so there should be an ability
    // to untick the double sided checkbox so it won't get an extra layer wasting quads and vertices"). These two roles double
    // EVERY face at export, and their rows showed the box ticked and greyed. It is a live box now, of another kind than the
    // groups' above: ticked = the role's doubling (as every recipe before), unticked = the part ships as authored, under the
    // Double-sided switch too. The fields hold the UNTICKED state, so a recipe without the key and a window serialized before
    // the fields existed both read as ticked (VehicleRigArgs.sailSingleSided; the tags saildouble=off / rudderdouble=off).
    [SerializeField] bool sailSingleSided, rudderSingleSided;
    bool GroupTwoSided(Role r) => r == Role.Default ? defaultTwoSided : r == Role.Shroud ? shroudTwoSided : r == Role.Railing ? railingTwoSided : r == Role.Chain ? chainTwoSided
                                : r == Role.Turret ? turretTwoSided : r == Role.Window ? windowTwoSided : r == Role.Structure ? structureTwoSided : r == Role.Body ? bodyTwoSided
                                : r == Role.Deck ? deckTwoSided : r == Role.Detail ? detailTwoSided : r == Role.Gun ? gunTwoSided
                                : r == Role.Secondaries ? secondariesTwoSided : false;
    /// <summary>The roles whose group has its Two-sided box checked, as the recipe reader holds them (VehicleRigArgLine.Recipe.twoSidedGroups).</summary>
    HashSet<int> TwoSidedGroupRoles() => new HashSet<int>(VehicleRigArgLine.TwoSidedGroups.Select(g => g.role).Where(r => GroupTwoSided((Role)r)));
    /// <summary>Every two-sided part of a list: the Two-sided role's and, on the mesh path, those of the checked groups (the one rule: VehicleRigArgLine.IsTwoSided).</summary>
    IEnumerable<Part> TwoSidedParts(IEnumerable<Part> src) { var groups = TwoSidedGroupRoles(); bool fast = FastPath; return src.Where(p => VehicleRigArgLine.IsTwoSided((int)p.role, fast, groups)); }
    string[] TwoSidedUnmarkedNames(IEnumerable<Part> src) => TwoSidedParts(src)
        .Where(p => VehicleRigArgLine.IsTwoSidedUnmarked((int)p.role, p.name)).Select(p => p.name).ToArray();
    // SAIL IDLE FOLD (2026-09-09, vanilla parity): at idle the canvas FOLDS at the yard — visible brailed-up
    // cloth like the vanilla triaconter's — instead of flipping below the keel. Rotation-only by construction
    // (Sail->SailF1..F3 accordion; scale curves are the AW101 trap), rigging stays standing on the root
    // Sail bone. The band count is EVEN (4) on purpose: parity puts the canvas's bottom edge AT the yard when
    // folded ("the underside folds to the top of the beam"). Fast path rejects it: needs generated bones.
    [SerializeField] bool sailFoldIdle = false;
    // FOLD FRAMES / CURL (2026-09-09 follow-ups: "moving too fast, in a single frame" then "fold more how an
    // open hand thumb and fingers close"): frames give the Furl clip a real span so Pre-move Furl[N..0] /
    // After-move Furl[0..N] can PLAY the gather (the trails' Deploy pattern); the angle is the TOTAL curl the
    // canvas rolls through, split equally over the three fold joints all bending the SAME way — fingers
    // closing onto a palm. 270 = each joint 90, the canvas's foot lands at the beam in a C-shaped roll.
    [SerializeField] int sailFoldFrames = 12;
    [SerializeField] float sailFoldAngleDeg = 270f;
    // Which side of the sail plane the roll tucks toward depends on the source model's facing — underivable,
    // so it's a per-model flip (same lesson as the blade-roll mirror: R(a, th) mirrors to R(a, -th)).
    [SerializeField] bool sailFoldReverse = false;
    // SAG (2026-09-09: "fold thinner where gravity exists and not behave like in space"): 0 = open zero-g
    // C-curl, 1 = layers pressed flat by gravity (per-joint angle LERPed toward ~170 — never 180, coplanar
    // cloth z-fights). Thins the folded bundle without changing the hand-close motion.
    [SerializeField] float sailFoldSag = 0f;
    // FLAG FOLD (2026-09-16, the TOW tripod: "upside down and not animating at all"): 0 = the legacy naval
    // strike (banners mirrored below the keel — ships unchanged). Non-zero = the Flag bone's hinge moves to
    // the TOP of the flag geometry and the Furl clip PLAYS a fold by this angle over the frames — deployed
    // at idle, tucked while moving, deploy-pattern assignable so the unit waits for the fold.
    [SerializeField] bool flagFoldOn = false;   // fold MODE is this checkbox, not the angle (field: "make it work at 0") — in fold mode angle 0 = "stays deployed while moving"; unchecked = the naval strike ships rely on
    [SerializeField] float flagFoldDeg = 0f;
    [SerializeField] int flagFoldFrames = 12;
    // HIDE BANNERS WHILE MOVING (2026-12-26, user: "a checkbox (in the Vehicle Lab Deploy section) that will explicitly
    // hide the banner while moving, meaning by default it will always show at the same location"): off = the Banner bone
    // hangs from the body bone, keyed in no clip - a banner is always shown where the model has it. On = the Banner bone
    // is a child of the Flag bone, as it always was before: struck (or folded) with the flags while moving.
    [SerializeField] bool bannerHide = false;
    [SerializeField] string keepTexture = "";   // Vertices control's "texture" boxes: the groups (VehicleRigArgLine.KeepTextureGroups, by commas) whose dial cuts with TextureReduce (2027-01-01)
    // GUN PIVOT: where the Gun bone sits along the assembly — the runtime elevation rotates about it, so this IS
    // the trunnion. 0.5 = bbox centre (unchanged default); an artillery piece wants ~0.4 (measured on the M114).
    [SerializeField] float gunPivot = 0.5f;
    // GUN DEPLOY ELEVATION: degrees the gun raises ACROSS the Deploy clip, on the same frames as the trail spread.
    // A towed gun travels clamped level and elevates once the trails are planted — so the raise belongs in the
    // same clip, and every use the state machine makes of Deploy (unfold / fold / hold) carries it along free.
    [SerializeField] float gunDeployElev = 0f;
    // RECOIL: how far the tube kicks back as a FRACTION OF ITS OWN LENGTH, and over how many frames. 0 = off, and
    // off means no Barrel bone is created at all — a gun that never recoils costs nothing and regenerates unchanged.
    [SerializeField] float recoilDist = 0f; [SerializeField] int recoilFrames = 16;
    // Frames of held pose before the kick — the engine can start the attack clip while the gun is still slewing,
    // and the front of the clip is the one part of that timing we control outright.
    [SerializeField] int recoilLead = 0;
    // ROLL-BACK (2026-12-28, user: "the unit need to move in game backwards and forward again like a real gun"): when the gun
    // fires the WHOLE carriage rolls back by this fraction of the tube's length and forward again, over rollFrames frames of
    // the Recoil clip, the wheels on the ground turning by the distance. 0 = off: no bone, no key, every recipe as it was.
    [SerializeField] float rollBack = 0f; [SerializeField] int rollFrames = VehicleLabRules.RollFramesDefault;
    [SerializeField] int tailAxisChoice = 0;   // a tail rotor spins on a different axis than the main rotor — its own Auto/X/Y/Z override
    [SerializeField] float tailYawAdj = 0f;    // manual trim on the tail axle: swing about vertical, degrees
    [SerializeField] float tailPitchAdj = 0f;  // manual trim on the tail axle: tilt up/down, degrees
    [SerializeField] string loadedRecipe = "";   // the recipe shown in the "Edit existing" combobox ("" = ＜new model＞); tracked by NAME so the frame-rebuilt file list can't desync it
    // The CLEAN-STATE SNAPSHOT (PR #33 review): serialized window state as of the last Save/Load. The dirty
    // check compares against THIS, not a re-read of the disk file — LoadRecipeFromPath normalizes values on
    // load (trims, <=0 guards, Clamp01), so a guard-tripping recipe file could never compare byte-identical
    // to its own round-trip and the discard dialog fired on untouched sessions. "" = no clean state (dirty).
    [SerializeField] string savedRecipeJson = "";
    [SerializeField] bool recipeReadThisSession = false;   // Save's overwrite guard: true once THIS window instance has read (or written) the recipe file — survives domain reloads via window serialization, resets to false in a fresh window, which is exactly the state whose reflex-Save once ate a tuned recipe
    [SerializeField] int treadAdvCells = 3;   // tread advance per loop in cells
    [SerializeField] float treadCellsPerLink = 4f; // tread detail: cells per molded link = the BONES dial (4 = smoothest; 0.25 = one bone per four links)
    static readonly float[] TreadDetailValues = { 4f, 2f, 1f, 0.5f, 0.25f };
    static readonly string[] TreadDetailLabels = {
        "4 — quarter link (smoothest, most bones)", "2 — half link", "1 — one bone per link",
        "0.5 — one bone per TWO links", "0.25 — one bone per FOUR links (coarsest)" };
    [SerializeField] bool tracksStatic = false; // isolation switch: rig tread loops rigid to the hull (no link bones, no conveyor)
    [SerializeField] int treadMode = 1;         // 0 = hybrid conveyor (the tread since 2026-07), 1 = rigid links (instanced, full circuit - 2026-11-10). A NEW model starts on rigid links since 2026-12-08 (user: the conveyor "was always a compromise ... up close you would notice the jerking"); a recipe without the key is the conveyor it was made with
    // Counts from the last successful Generate with these source files and rig inputs.
    [SerializeField] string treadMeasureKey = "", treadMeasureAt = "";
    [SerializeField] int treadMeasureCount, treadMeasureRigidCount;
    [SerializeField] long treadMeasureIn, treadMeasureOut;
    static readonly string[] TreadModeNames = { "Conveyor (cells + shuttles, short loop)", "Rigid links (instanced, full circuit)" };
    [SerializeField] int treadLinkCount = 0;          // rigid links: each track cut into this many links, 0 = the measured link (2026-12-25, a half-track's painted bands)
    [SerializeField] bool treadFollowWheels = false;  // rigid links: the belt at the drive wheel's rim speed (2026-12-07). On for a new model (NewModel, and OnEnable on a window that holds nothing); a rigid-links recipe saved before it loads as off (its dial's pace). The initializer is OFF because a window that was open across the update has no stored value for a new field and would take the initializer: a loaded Jagdpanzer would have shown the box ticked (review, 2026-12-08)
    [SerializeField] int wheelCentre = 0;       // 0 = a wheel bone at its anchor's box centre (every recipe before 2026-11-23), 1 = at the cluster's surface centroid (a screw with an odd blade count)
    static readonly string[] WheelCentreNames = { "Box centre (round wheels)", "Surface centroid (screws, propellers)" };
    [SerializeField] int wheelGroup = 0;        // 0 = wheel parts grouped by distance (every recipe before 2026-12-14), 1 = every part marked Wheel its own wheel (an axle fused with both its wheels)
    static readonly string[] WheelGroupNames = { "Grouped by distance (a wheel in several parts)", "Every part its own wheel" };
    [SerializeField] bool spinEnabled = true;   // MASTER spin switch (2026-08-19, user request: disabling spin on a wheeled vehicle meant unmarking every wheel — the wave-checkbox lesson again). Off = generate with 0 spin degrees + static tracks; bones/markings all kept.
    [SerializeField] bool doubleSided = false;  // DOUBLE-SIDED at the source (2026-09-03): the game culls backfaces, so single-sided / CAD parts (thin spokes, plates) render see-through. On = vehicle_rig.py appends reversed, slightly-inset faces so the exported Spin GLB is genuinely two-sided — no runtime doubling, no preview mismatch.
    // THE ROLE MENUS IN ALPHABETICAL ORDER (2026-11-27, user: "could you also sort these groups alfabeticly?"): display order
    // only, with the names EnumPopup showed ("Tail Rotor", "Two Sided"); a part's role is still saved as the enum's integer.
    // Built on first use, never in a field initializer: Unity runs a window's static initializers while it constructs the
    // ScriptableObject, and ObjectNames.NicifyVariableName refuses that ("not allowed to be called from a ScriptableObject
    // constructor") - the Lab came up blank (2026-11-27).
    static Role[] rolesSorted; static GUIContent[] roleLabelsSorted;
    static Role[] RolesSorted => rolesSorted ?? (rolesSorted = ((Role[])Enum.GetValues(typeof(Role))).OrderBy(r => ObjectNames.NicifyVariableName(r.ToString()), StringComparer.OrdinalIgnoreCase).ToArray());
    static GUIContent[] RoleLabelsSorted => roleLabelsSorted ?? (roleLabelsSorted = RolesSorted.Select(r => new GUIContent(ObjectNames.NicifyVariableName(r.ToString()))).ToArray());
    static Role RolePopup(Role current, params GUILayoutOption[] options)
    {
        int picked = EditorGUILayout.Popup(Array.IndexOf(RolesSorted, current), RoleLabelsSorted, options);
        return picked >= 0 && picked < RolesSorted.Length ? RolesSorted[picked] : current;
    }
    [SerializeField] Role bulkRole = Role.Ignore;   // "Mark all shown as" — the role applied to every filtered-in part at once
    [SerializeField] bool fixInsideOut = false; // FIX INSIDE-OUT FACES (2026-09-04): a source whose winding ships consistently inverted (the Khalandion hull) reads see-through from outside while showing the far wall's interior. On = vehicle_rig.py recalculates face normals outward (Shift+N) — the cheap single-sided fix; no extra triangles.
    // WAVE ROCK (2026-07-31): slow idle sway for FLOATING units, authored on a Hull bone under Root. 0 = off.
    [SerializeField] float rockDegrees = 0f;
    [SerializeField] int rockFrames = 120;
    [SerializeField] int rockAxisChoice = 0;   // 0 = Auto (longer horizontal extent = the hull's length), 1 = X, 2 = Y
    static readonly string[] RockAxisOptions = { "Auto (longest horizontal extent = hull length)", "X (hull runs along X)", "Y (hull runs along Y)" };
    [SerializeField] float rockHeading = 0f;      // heading OFFSET from that axis, degrees about vertical
    [SerializeField] float rockPitchDeg = 2.4f;   // pitch amplitude in DEGREES (absolute, not a ratio)
    [SerializeField] bool waveEnabled = false;    // wave-rock MASTER toggle (user request): off = wheeled/tracked (default), on = floating unit. When off, 0° is sent regardless of the amplitude sliders (which keep their values).
    [SerializeField] int rockRollCycles = 1;      // full roll swings per clip (integer = seamless loop)
    [SerializeField] int rockPitchCycles = 1;     // full pitch swings per clip
        [SerializeField] float rockPitchPhase = 90f;  // degrees; at equal speed this is what keeps the motion 2D (ellipse, not one diagonal)
    const string FrameTiming = "Duration is frames divided by the imported scene's frame rate: 24 for glTF, " +
        "the FBX file's imported rate for FBX. The runtime keeps that authored duration.";
    // The two motion sections fold independently (Sound Studio pattern): a model is almost always EITHER a wheeled
    // vehicle OR a floating one, so ~10 permanently-irrelevant rows were on screen at all times.
    [SerializeField] bool foldSpin = true, foldWave = false, foldOrient = false, foldTrails = false, foldGun = false, foldOars = false, foldReduce = false, foldParts = true, foldModel2 = false;
    // SECOND MODEL (2026-09-12, "combine 2 3d models and merge"): an optional second source imported into the
    // SAME Blender scene before the probe — its parts arrive with a "B_" prefix and are marked/reduced/rigged
    // like any others. Offset/rotation/scale place it against the first model (two sources rarely agree on
    // units — the cm-vs-m disease — hence the scale dial). Mesh path only; collapsible (rarely relevant).
    [SerializeField] string srcFile2 = "";
    [SerializeField] Vector3 model2Off = Vector3.zero;
    [SerializeField] Vector3 model2Rot = Vector3.zero;
    [SerializeField] Vector3 model2Scale = Vector3.one;   // PER AXIS since 2026-09-21 (was one uniform float); the field keeps its name, the recipe keeps its legacy key
    // BRIGHTNESS (2026-09-13, the TOW launcher vs its tripod): per-SOURCE albedo multiplier so a merged
    // pair reads as one unit instead of a patched model. Applied in Blender to base-color textures/values
    // only (never normal/roughness maps), baked into the GLB — preview, probe and Factory atlas all agree.
    [SerializeField] float model1Bright = 1f;
    [SerializeField] float model2Bright = 1f;
    // Straighten a source that imports crooked / on its side. Baked into the vertex data BEFORE the rig is built,
    // so wheel axles, tread side detection and the rock's auto hull-length axis all read the corrected pose.
    [SerializeField] Vector3 modelRot = Vector3.zero;
    [SerializeField] bool showWaterline = true;   // level reference grid in the preview
    [SerializeField] bool previewPaused;           // freeze the turntable spin (to judge level / inspect a pose)
    [SerializeField] bool showLevelLine = true;    // a horizontal reference cross at rotor height — align the rotor bar to it
    [SerializeField] int minVerts = 50;   // parts below this are COLLAPSED into Body (a triangle-soup FBX probes into thousands of shards)
    [SerializeField] float minPartSize = 0f;  // hide parts whose LARGEST bbox dimension is below this — drop minVerts + raise this to surface big-but-low-poly parts (flat discs, plates)
    [SerializeField] float minHeight = -999f; // hide parts whose CENTER height is below this (clamped to the model's span, so the default means "off") — slide up to isolate turret-level parts
    [SerializeField] float maxHeight = 999f;  // the reverse: hide parts whose CENTER height is ABOVE this — slide down to strip the superstructure and isolate wheel/chassis level
    [SerializeField] float minWidth = -999f;  // LEFT/RIGHT slice (user request 2026-08-01): hide parts whose center is LEFT of this on the WIDTH axis (center.y — the axis the two wheels mirror across); bracket with maxWidth to isolate ONE side's wheel. Default span = off.
    [SerializeField] float maxWidth = 999f;   // the reverse: hide parts whose center is RIGHT of this (center.y).
    [SerializeField] float minFlatPct = 0f;   // 0 = off — hide parts whose LEVEL-surface share (% of area within 30° of horizontal) is below this: the deck finder (2026-09-13, "which Object is the deck?")
    Dictionary<string, double> flatAreaByName, flatLevelByName;   // raw per-RENDERER sums, keyed by EXACT name (review P2: stripping suffixes in the cache while looking up unstripped part names sent every "Wall.001" through the fail-open door)
    Dictionary<string, float> flatShare; GameObject flatShareFor; // resolved per-PART share memo (exact-first, digits-only ".NNN" alias merge)
    static float MaxDim(Part p) => Mathf.Max(p.size.x, Mathf.Max(p.size.y, p.size.z));
    bool VisiblePart(Part x) => x.verts >= minVerts && MaxDim(x) >= minPartSize && x.center.z >= minHeight && x.center.z <= maxHeight && x.center.y >= minWidth && x.center.y <= maxWidth && FlatOk(x);
    // Every part filter wide open (the "Show all parts" button). Use the whole finite range, including authored parts
    // beyond +/-999; the height and side sliders clamp to the model's padded span when they next draw.
    void ShowAllParts()
    {
        minVerts = 1; minPartSize = 0f; minHeight = float.MinValue; maxHeight = float.MaxValue; minWidth = float.MinValue; maxWidth = float.MaxValue; minFlatPct = 0f;
        partFilter = 0; visFilter = 0;
    }

    // FLAT-SURFACE FILTER: the share of a part's surface area lying within 30° of level, measured on the
    // PREVIEW meshes (the preview stands upright in Unity, so world +Y is 'level'; the geometric triangle
    // normal is used — no reliance on authored normals). Cached once per preview instance; a part the preview
    // doesn't carry (or any state before a probe) PASSES the filter — a filter must never hide what it cannot
    // measure. Blender collision suffixes ("Object_2.001") count toward their base part, like SelectPart.
    bool FlatOk(Part x)
    {
        if (minFlatPct <= 0f) return true;
        BuildFlatShareIFN();
        if (flatAreaByName == null) return true;
        if (!flatShare.TryGetValue(x.name, out float s))
        {
            // EXACT probed name first, else the digits-only ".NNN" aliases, else -1 = unmeasurable (passes — a filter
            // must never hide what it cannot measure). The rule is the pure VehicleLabRules.FlatShare (EditorRules.cs),
            // unit-tested since 2026-09-14: review P2 had found the old cache stripping ".001" while lookups used the
            // full name, so every suffixed part passed unconditionally — the kind of bug only a test row catches.
            s = VehicleLabRules.FlatShare(x.name, flatAreaByName, flatLevelByName);
            flatShare[x.name] = s;
        }
        return s < 0f || s * 100f >= minFlatPct;
    }
    void BuildFlatShareIFN()
    {
        if (inst == null) { flatAreaByName = null; flatLevelByName = null; flatShare = null; flatShareFor = null; return; }
        if (flatAreaByName != null && flatShareFor == inst) return;
        flatAreaByName = new Dictionary<string, double>(); flatLevelByName = new Dictionary<string, double>();
        foreach (var mf in inst.GetComponentsInChildren<MeshFilter>())
        {
            if (mf == null || mf.sharedMesh == null) continue;
            string nm = mf.gameObject.name;   // EXACT — alias merging is the lookup's job, with digits-only proof
            var m = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix;
            var v = m.vertices; var t = m.triangles;
            double a0 = 0, af = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 p0 = l2w.MultiplyPoint3x4(v[t[i]]), p1 = l2w.MultiplyPoint3x4(v[t[i + 1]]), p2 = l2w.MultiplyPoint3x4(v[t[i + 2]]);
                Vector3 c = Vector3.Cross(p1 - p0, p2 - p0);
                float a2 = c.magnitude;
                if (a2 <= 0f) continue;
                a0 += a2;
                if (Mathf.Abs(c.y) / a2 >= 0.866f) af += a2;   // cos 30° — matches the Workshop facing cut's default tilt
            }
            flatAreaByName.TryGetValue(nm, out double ta); flatAreaByName[nm] = ta + a0;
            flatLevelByName.TryGetValue(nm, out double tf); flatLevelByName[nm] = tf + af;
        }
        flatShare = new Dictionary<string, float>();
        flatShareFor = inst;
    }
    [SerializeField] int partFilter;      // list filter: 0 = all; see FilterOptions (Unreviewed = Default + Edgecase)
    static readonly string[] FilterOptions = { "None (all parts)", "Undecided (Default + Edgecase)", "Default", "Wheel", "Turret", "Body", "Ignore", "Edgecase", "Caterpillar", "Gun", "Rotor", "Tail rotor", "Trail", "Muzzle", "Cradle", "Oar", "Sail", "Rigging", "Structure", "Flag", "Rudder", "Preserve", "Flip", "Detail", "Shroud", "Window", "Railing", "Two-sided", "Chain", "Deck", "Secondaries", "Secondary wheel", "Banner" };
    bool MatchesFilter(Role r) => partFilter == 1 ? (r == Role.Default || r == Role.Edgecase)
                                : partFilter == 2 ? r == Role.Default
                                : partFilter == 3 ? r == Role.Wheel
                                : partFilter == 4 ? r == Role.Turret
                                : partFilter == 5 ? r == Role.Body
                                : partFilter == 6 ? r == Role.Ignore
                                : partFilter == 7 ? r == Role.Edgecase
                                : partFilter == 8 ? r == Role.Caterpillar
                                : partFilter == 9 ? r == Role.Gun
                                : partFilter == 10 ? r == Role.Rotor
                                : partFilter == 11 ? r == Role.TailRotor
                                : partFilter == 12 ? r == Role.Trail
                                : partFilter == 13 ? r == Role.Muzzle
                                : partFilter == 14 ? r == Role.Cradle
                                : partFilter == 15 ? r == Role.Oar
                                : partFilter == 16 ? r == Role.Sail
                                : partFilter == 17 ? r == Role.Rigging
                                : partFilter == 18 ? r == Role.Structure
                                : partFilter == 19 ? r == Role.Flag
                                : partFilter == 20 ? r == Role.Rudder
                                : partFilter == 21 ? r == Role.Preserve
                                : partFilter == 22 ? r == Role.Flip
                                : partFilter == 23 ? r == Role.Detail
                                : partFilter == 24 ? r == Role.Shroud
                                : partFilter == 25 ? r == Role.Window
                                : partFilter == 26 ? r == Role.Railing
                                : partFilter == 27 ? r == Role.TwoSided
                                : partFilter == 28 ? r == Role.Chain
                                : partFilter == 29 ? r == Role.Deck
                                : partFilter == 30 ? r == Role.Secondaries
                                : partFilter == 31 ? r == Role.SecondaryWheel
                                : partFilter == 32 ? r == Role.Banner : true;
    // Roles that SPIN (get a bone + the Spin action): wheels and both rotor kinds. Used for the Generate-enable gate,
    // the spin-section summary, Verify, and the "inside the wheel" test — so a rotorcraft with no Wheel parts still rigs.
    static bool IsSpinner(Role r) => r == Role.Wheel || r == Role.SecondaryWheel || r == Role.Rotor || r == Role.TailRotor;
    // A wheel in every count the rig makes of wheels (its cluster, its bone, the wheel reduce dial): Wheel and Secondary wheel.
    static bool IsWheel(Role r) => r == Role.Wheel || r == Role.SecondaryWheel;
    // Cloth of the flags' kind - doubled at export, left alone by the inside-out fix, counted in the back-face projection: Flag and
    // Banner. (Whose box, hinge, strike and fold the Flag bone's are is another question since 2026-12-26: RidesFlagBone.)
    static bool IsFlag(Role r) => r == Role.Flag || r == Role.Banner;
    // What the Flag bone carries through its strike or fold: the flags, and the banners only under "Hide banners while moving".
    // A banner that is always shown (the default) rides its own bone under the body and is no part of the Flag bone's motion.
    bool RidesFlagBone(Role r) => r == Role.Flag || (bannerHide && r == Role.Banner);
    // THE ADD PASS (2026-12-02, user: "the opposite of reduce and set a negative value to add vertices that smooth the object"):
    // a weld tier's reduce dial runs down to -100 (at most twice the vertices; the user's limit after trying -25); below zero the tier ADDS vertices and rounds the part (vehicle_rig.py
    // _add_vertices, BlenderVehicleRig.AddVertices). The four rope tiers have no surface to round and stop at 0.
    internal const float ReduceDialMin = -100f;
    static bool IsRopeTier(Role r) => r == Role.Rigging || r == Role.Shroud || r == Role.Railing || r == Role.Chain;
    /// <summary>Does this dial make its tier run? Above 0.5 it reduces; below -0.5 it adds, on a weld tier only (VehicleLabRules).</summary>
    static bool DialActive(Role r, float pct) => VehicleLabRules.ReduceDialActive(IsRopeTier(r), pct);
    float ReduceDialOf(Role r) => r == Role.Rigging ? riggingReducePct : r == Role.Structure ? structureReducePct
                                : r == Role.Body ? bodyReducePct : r == Role.Oar ? oarReducePct : r == Role.Sail ? sailReducePct
                                : r == Role.Rudder ? rudderReducePct : IsWheel(r) ? wheelReducePct : r == Role.Flip ? flipReducePct : r == Role.Preserve ? preserveReducePct : r == Role.Detail ? detailReducePct : r == Role.Default ? defaultReducePct : r == Role.Shroud ? shroudReducePct : r == Role.Turret ? turretReducePct : r == Role.Gun ? gunReducePct : r == Role.Window ? windowReducePct : r == Role.Railing ? railingReducePct : r == Role.Chain ? chainReducePct : r == Role.Deck ? deckReducePct : r == Role.Secondaries ? secondariesReducePct : r == Role.Caterpillar ? CaterpillarTierPct : 0f;
    // THE CATERPILLAR DIAL'S THREE CASES (2026-12-24). Static tracks (the box, or Spin switched off - the rig is told "static"
    // either way): the parts are hull geometry and the dial is a weld tier like any other, projected like one. Rigid links: the
    // dial cuts the template link inside the tread step, whose vertex count only a Generate measures - so no tier projection.
    // The conveyor: not applied.
    bool TreadsStatic => VehicleLabRules.TreadsStatic(tracksStatic, spinEnabled);
    bool CaterpillarDialApplies => VehicleLabRules.CaterpillarDialApplies(FastPath, tracksStatic, spinEnabled, treadMode);
    // as the argument line sends it (one decimal) and both backends read it: 0.54 is sent as 0.5 and cuts nothing
    float CaterpillarPct => VehicleLabRules.CaterpillarReducePercent(caterpillarReducePct);
    bool CaterpillarDialActive => VehicleLabRules.ReduceDialActive(true, CaterpillarPct);
    float CaterpillarTierPct => VehicleLabRules.CaterpillarTierPercent(FastPath, tracksStatic, spinEnabled, caterpillarReducePct);
    /// <summary>The first MOVING track that runs along Y under the Orientation dial as it stands, or null: the tread rig reads x
    /// as the band's travel, and Generate refuses such a track by name (BlenderVehicleRig.TreadRunsAlongY, vehicle_rig.py's
    /// _tread_runs_along_y; 2026-12-26, the Sd.Kfz. 251/22, whose hull imports along Y). Read off the part list's boxes
    /// (BlenderVehicleRig.TrackAlongYInLab: the boxes are exact for quarter turns of the dial). Static tracks, Spin switched off and the
    /// source-skeleton fast path move no tread and are not asked. The wheels are the parts marked Wheel, where the rig asks its
    /// clusters: a reading before the run, which the rig's own refusal settles.</summary>
    string TrackAlongY(IEnumerable<Part> src)
    {
        if (tracksStatic || !spinEnabled || FastPath) return null;
        var all = src as IList<Part> ?? src.ToList();
        return BlenderVehicleRig.TrackAlongYInLab(LabTracks(all), LabWheels(all), modelRot.x, modelRot.y, modelRot.z);
    }
    static List<(string name, float[] size)> LabTracks(IList<Part> all) => all.Where(x => x.role == Role.Caterpillar).Select(x => (x.name, new[] { x.size.x, x.size.y, x.size.z })).ToList();
    static List<float[]> LabWheels(IList<Part> all) => all.Where(x => x.role == Role.Wheel).Select(x => new[] { x.center.x, x.center.y, x.center.z }).ToList();
    bool QuarterYawCures(IList<Part> all, out float yaw)
    {
        // A part's stored bounds can predate an edit to its placement.
        yaw = modelRot.z;
        if (all.Any(p => p.role == Role.Caterpillar && IsPlaced(p))) return false;

        // Generate can merge wheel parts or add rotor clusters that are absent from the Lab wheel list.
        bool useWheelCentres = wheelGroup == 1 && !all.Any(p =>
            p.role == Role.Rotor || p.role == Role.TailRotor || (p.role == Role.Wheel && IsPlaced(p)));
        return BlenderVehicleRig.QuarterYawCuresInLab(LabTracks(all), LabWheels(all), modelRot.x, modelRot.y, modelRot.z, out yaw, useWheelCentres);
    }
    /// <summary>Explain when the project's Blender script predates a requested geometry option.</summary>
    string GenerateScriptRefusal(IEnumerable<Part> src, bool hasTwoSidedUnmarked, VehicleRigArgs rigArgs)
    {
        string alongY = TrackAlongY(src);   // an older script writes the rig of a track along Y, round its own cross-section
        bool adds = !FastPath && src.Any(p => ReduceDialOf(p.role) < 0f && DialActive(p.role, ReduceDialOf(p.role)));
        bool secondaries = !FastPath && DialActive(Role.Secondaries, secondariesReducePct) && src.Any(p => p.role == Role.Secondaries);
        bool gunBox = !FastPath && gunTwoSided && recoilDist > 0f && src.Any(p => p.role == Role.Gun);   // the breech clearance must find the two-sided tube
        bool turretFloor = !FastPath && turretTwoSided && src.Any(p => p.role == Role.Turret);   // the floor comes with the Turret group's 2-sided box
        bool caterpillar = CaterpillarDialApplies && CaterpillarDialActive && src.Any(p => p.role == Role.Caterpillar);   // an older script ignores caterpillarreduce=: the tracks uncut, DONE all the same
        bool secWheels = src.Any(p => p.role == Role.SecondaryWheel);   // an older script ignores secwheels=: the wheels would neither spin nor leave the tread
        bool treadLinks = VehicleLabRules.TreadLinksSent(treadMode, treadLinkCount, tracksStatic, spinEnabled) && src.Any(p => p.role == Role.Caterpillar);   // an older script ignores treadlinks=: the measured link, or the carriers, under a count that did nothing
        bool treadPace = VehicleLabRules.TreadPaceSent(treadMode, treadFollowWheels, tracksStatic, spinEnabled) && src.Any(p => p.role == Role.Caterpillar);   // an older script ignores treadpace=wheels: the dial's pace with the dial greyed out
        bool wheelGroupOn = !FastPath && wheelGroup == 1 && src.Any(p => IsWheel(p.role));   // an older script ignores wheelgroup=part: grouped by distance again, DONE all the same
        bool banners = !FastPath && src.Any(p => p.role == Role.Banner);   // an older script ignores banners=: the parts would be no flags at all; one from before bannerhide=on strikes them with the flags whatever the box says
        bool roleSingle = VehicleRigArgs.RoleSingleSidedAsked(rigArgs, src.Select(p => (int)p.role), out bool roleWeld);
        bool rollBackOn = !FastPath && VehicleLabRules.RollBackPermille(rollBack) > 0;   // an older script ignores rollback=: the gun stands still, DONE all the same
        if (!adds && !hasTwoSidedUnmarked && !secondaries && !caterpillar && !gunBox && !turretFloor && !secWheels && !treadPace && !treadLinks && !wheelGroupOn && !banners && !roleSingle && !rollBackOn && alongY == null) return null;
        string script = HafPackageContext.ToolPath("vehicle_rig.py");
        try
        {
            if (!File.Exists(script)) return null;
            string source = File.ReadAllText(script);
            if (hasTwoSidedUnmarked && !source.Contains("twosidedunmarked="))
                return "The Blender script at " + script + " is too old to distinguish Default 2-sided targets from explicit roles. " +
                    "Update it from the package's Tools~/vehicle_rig.py, or pick the C# Generate backend.";
            string oldForSecondaries = secondaries ? VehicleLabRules.SecondariesScriptRefusal(script, source) : null;   // a script from before the Secondaries group ignores its tag
            if (oldForSecondaries != null) return oldForSecondaries;
            string oldForCaterpillar = caterpillar ? VehicleLabRules.CaterpillarScriptRefusal(script, source) : null;
            if (oldForCaterpillar != null) return oldForCaterpillar;
            string oldForSecWheels = secWheels ? VehicleLabRules.SecWheelsScriptRefusal(script, source) : null;
            if (oldForSecWheels != null) return oldForSecWheels;
            string oldForBanners = banners ? VehicleLabRules.BannersScriptRefusal(script, source) : null;
            if (oldForBanners != null) return oldForBanners;
            string oldForAlongY = alongY != null ? VehicleLabRules.TreadAlongYScriptRefusal(script, source, alongY) : null;
            if (oldForAlongY != null) return oldForAlongY;
            string oldForTreadLinks = treadLinks ? VehicleLabRules.TreadLinksScriptRefusal(script, source) : null;
            if (oldForTreadLinks != null) return oldForTreadLinks;
            string oldForTreadPace = treadPace ? VehicleLabRules.TreadPaceScriptRefusal(script, source) : null;
            if (oldForTreadPace != null) return oldForTreadPace;
            string oldForWheelGroup = wheelGroupOn ? VehicleLabRules.WheelGroupScriptRefusal(script, source, axisChoice >= 1 && axisChoice <= 3) : null;
            if (oldForWheelGroup != null) return oldForWheelGroup;
            string oldForRoleSingle = roleSingle ? VehicleLabRules.RoleSingleSidedScriptRefusal(script, source, roleWeld) : null;
            if (oldForRoleSingle != null) return oldForRoleSingle;
            string oldForRollBack = rollBackOn ? VehicleLabRules.RollBackScriptRefusal(script, source) : null;
            if (oldForRollBack != null) return oldForRollBack;
            string oldForGunBox = gunBox ? VehicleLabRules.GunBoxScriptRefusal(script, source) : null;
            if (oldForGunBox != null) return oldForGunBox;
            string oldForTurretFloor = turretFloor ? VehicleLabRules.TurretFloorScriptRefusal(script, source) : null;
            if (oldForTurretFloor != null) return oldForTurretFloor;
            return adds ? VehicleLabRules.AddPassScriptRefusal(script, source) : null;
        }
        catch (IOException) { return null; }   // unreadable: the run reports it
    }
    const string AddDialTip = "\n\nNEGATIVE = ADD vertices instead (for a model that was optimised too far: a dome of flat panels, an " +
        "eight-sided funnel or barrel). The part is welded and gets up to that many percent more vertices, spent where they round " +
        "it most; the vertices it has never move. Edges folded more than 65° stay hard, a flat part gains nothing, and a ring is " +
        "rounded whole or not at all - so a small part on its own needs a lower dial than a large one, and a lone eight-sided " +
        "tube more than the dial's -100 gives (fuse it with its neighbours). The Generate log prints what was added, or the " +
        "dial the smallest step needs.";
    static GUIContent WeldDial(string label, string tip) => new GUIContent(label, tip + AddDialTip);
    // The four rope tiers only reduce. Their sliders are drawn on the weld tiers' track all the same (user, 2026-12-02: "why is
    // railing reduce at 0 all the way to the left and not in the middle like all other reduce sliders?"), so every dial's 0
    // sits at the same place; left of 0 the value stays 0.
    const string RopeDialTip = "\n\nThis tier only reduces: left of 0 the dial stays at 0 (ropes, railings and chains have no surface to round).";
    static float RopeDial(GUIContent label, float value)
        => Mathf.Max(0f, EditorGUILayout.Slider(new GUIContent(label.text, label.tooltip + RopeDialTip), Mathf.Max(0f, value), ReduceDialMin, 95f));
    // THE GROUP'S TWO-SIDED BOX, after its reduce dial (2026-12-03). Every dial row ends in a box of this width - a live one, or
    // a dead one saying why the group has none - so every dial keeps the same track.
    const float TwoSidedBoxWidth = 66f;
    const int TwoSidedManyParts = 200;   // past this many two-sided parts the window warns (see the HelpBox at the Generate button)
    static bool TwoSidedBox(bool on, string group)
    {
        int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;   // a fixed-width cell: the section's indent would eat the label
        on = EditorGUILayout.ToggleLeft(new GUIContent("2-sided",
            "Two-sided for the whole " + group + " group. Its parts keep their role - their bone and this reduce dial - and at Generate, " +
            "after the reduction, every face whose BACK can be seen (from outside, or from a pocket open to the outside) gets a copy " +
            "facing the other way, on the same place. A face whose back is hidden is left alone, so a closed solid costs nothing: " +
            "only open sheets, hollow shells and one-sided walls grow. It is the Two-sided role's pass; that role stays, for a single " +
            "part on its own.\n\nA 2-sided part ships as a mesh of its own (it is not joined with the rest of its bone), and " +
            "'Fix inside-out faces' and the Double-sided switch above leave it alone: a face wound inside-out shows its back and is " +
            "doubled here instead. Fuse a model of hundreds of small parts first - hundreds of meshes slow the bake. Not on the " +
            "source-skeleton fast path."), on, GUILayout.Width(TwoSidedBoxWidth));
        EditorGUI.indentLevel = indent;
        return on;
    }
    // THE BOX OF A ROLE THAT DOUBLES EVERY FACE (Sail, Rudder; 2026-12-18): the same cell as a group's box, another meaning -
    // ticked is the role's own doubling, which every recipe before had; unticked skips the role's doubling.
    static bool RoleDoubledBox(bool doubled, string role, string ticked, string unticked)
    {
        int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
        doubled = EditorGUILayout.ToggleLeft(new GUIContent("2-sided",
            "TICKED: " + ticked + "\n\nUNTICKED: " + unticked + " The reduce dial still applies. " +
            "Use this for two skins separated by more than the weld distance. Check the " + role + " from both sides after Generate.\n\n" +
            "If the front and back use separate vertices at identical positions, a nonzero reduce dial can weld them together. " +
            "Generate warns when the weld removes coincident faces. Keep the box ticked or use a dial of 0.\n\n" +
            "If the front and back use the same vertices, import keeps one face. Keep the box ticked to add a back face.\n\n" +
            "This control applies to generated rigs."), doubled, GUILayout.Width(TwoSidedBoxWidth));
        EditorGUI.indentLevel = indent;
        return doubled;
    }
    // THE GROUP'S TEXTURE BOX, the last cell of its dial's row (2027-01-01, user: "partially apply this new technique to some section as
    // checkbox option, that way we can apply it strategically instead of to the whole unit").
    const float TextureBoxWidth = 62f;
    const string KeepTextureTip =
        "How the dial cuts this group. Unticked: Blender's collapse, which looks at the shape alone - on a flat side every cut is free, so plating lines, portholes and " +
        "stripes slide and skew, and the shading smears. Ticked: HAF's own collapse, which also weighs how far the picture would slide on the surface, keeps the " +
        "texture's seams on their lines, and carries the shading the file stores (hard edges stay hard; a file without normals of its own is shaded as before).\n\n" +
        "THE COST: the same number of triangles, give or take a few, but more vertices, because hard edges are kept, and the surface lies a little further from the original. " +
        "So tick it where a detailed picture lies on a large surface (Body, Deck, Detail) and leave it off for many small solid parts (Secondaries): on the USS Iowa the first " +
        "three gave nearly all of the gain for a sixth of the extra quads, and Secondaries three quarters of them for no gain in the picture. At a steep dial small round parts " +
        "come out thinner; the log warns when a part lost more than 40% of its surface.\n\n" +
        "ROPES (Rigging, Shroud, Railing, Chain): try it per model and look. It held the picture on the SMS Wespe's shrouds and kept the USS Midway's mast wires, which the usual cut " +
        "loses; the Khelandion's net came out far worse. The dial then counts from the welded part, so the number of triangles can differ by a fifth, and corners under 40 degrees " +
        "are shaded round. A part without texture coordinates, or drawn as two sheets back to back, is cut as usual and the log says so. The log warns when a cut took more than 40% " +
        "of a part's surface. The All button leaves these four as they are.\n\n" +
        "Nothing happens at a dial of 0 or below, or on the links of a moving tread. C# Generate only: on the Blender backend the box does nothing and the log says so. " +
        "Regenerate + rebake to apply.";
    bool KeepsTexture(string group) => ("," + keepTexture + ",").Contains("," + group + ",");
    void KeepTextureBox(string group)
    {
        int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
        bool on = KeepsTexture(group), now = EditorGUILayout.ToggleLeft(new GUIContent("texture", KeepTextureTip), on, GUILayout.Width(TextureBoxWidth));
        EditorGUI.indentLevel = indent;
        if (now == on) return;
        keepTexture = VehicleRigArgLine.KeepTextureOf(now ? keepTexture + "," + group : string.Join(",", keepTexture.Split(',').Where(g => g != group)));
    }
    static void NoTwoSidedBox(bool always, string why)
    {
        int indent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ToggleLeft(new GUIContent("2-sided", why), always, GUILayout.Width(TwoSidedBoxWidth));
        EditorGUI.indentLevel = indent;
    }
    // Visibility switch (probe's escape-ray verdict): All / External / Interior. Interior = never visible from any
    // outside direction — the strip candidates (mark them Ignore to reclaim triangle budget for visible surfaces).
    [SerializeField] int visFilter;
    // FilterOptions' indices in the order the menu shows them: "None" and "Undecided" first, then the roles alphabetically
    static readonly int[] FilterOrder = new[] { 0, 1 }.Concat(Enumerable.Range(2, FilterOptions.Length - 2).OrderBy(i => FilterOptions[i], StringComparer.OrdinalIgnoreCase)).ToArray();
    static readonly string[] FilterLabelsSorted = FilterOrder.Select(i => FilterOptions[i]).ToArray();
    static readonly string[] VisFilterOptions = { "All parts", "External only", "Interior only" };
    bool MatchesVis(Part p) => visFilter == 0 || (visFilter == 1 ? p.vis != 0 : p.vis == 0);   // unclassified (-1, old probe) counts as external
    Vector2 partsScroll;
    Vector2 windowScroll;                        // the whole dialog scrolls — the knob sections outgrew a normal window
    [SerializeField] int previewHeight = 400;    // fixed (not greedy): a scroll view needs a bounded child

    // ── Recipes: the whole vehicleize configuration as a JSON file — reload it after a restart, keep one per model,
    // ship it next to the model so a collaborator reproduces the exact rig. ──
    // The source path of a saved recipe, for the "Edit existing" list. The list is rebuilt on every repaint, so a file is read
    // once per change of its write time.
    [Serializable] class RecipeHead { public string srcFile, outGlb; }
    static readonly Dictionary<string, KeyValuePair<DateTime, string>> recipeSourceMemo = new Dictionary<string, KeyValuePair<DateTime, string>>();
    static string RecipeSource(string recipePath)
    {
        try
        {
            DateTime t = File.GetLastWriteTimeUtc(recipePath);
            if (recipeSourceMemo.TryGetValue(recipePath, out var hit) && hit.Key == t) return hit.Value;
            string src = JsonUtility.FromJson<RecipeHead>(File.ReadAllText(recipePath))?.srcFile ?? "";
            recipeSourceMemo[recipePath] = new KeyValuePair<DateTime, string>(t, src);
            return src;
        }
        catch (Exception) { return ""; }   // unreadable or half-written: listed under "(no source)", still loadable
    }
    [Serializable] class Recipe
    {
        public string generateRoute = ""; // absent: editor default, Blender until acceptance
        public string srcFile, outGlb; public int frames, axisChoice, minVerts; public float degrees;
        public List<Part> parts; public List<Part> boneParts; public bool useSourceRig;
        public int treadAdvCells = 3; public float treadCellsPerLink = 4f;
        // 2026-08-01: these ALSO drive the bake command (line ~800), but the DTO omitted them — so a saved recipe
        // baked a DIFFERENT rig on reload (as-imported orientation, no wave rock, live tracks) and, worse, whatever
        // rock/orientation was on screen LEAKED into the next model's bake because Load never reset them. Now stored.
        // Defaults match the live field defaults so a PRE-2026-08-01 recipe (missing these keys) loads NEUTRALLY =
        // wheeled / as-imported / no rock (waveEnabled false gates the rock params regardless).
        public float trailSpreadDeg = 35f; public int trailFrames = 12;   // trails: spread angle + clip length
        public float gunPivot = 0.5f;      // where the Gun bone (= the elevation trunnion) sits along the assembly
        public float gunDeployElev = 0f;   // degrees the gun raises across the Deploy clip
        public float recoilDist = 0f; public int recoilFrames = 16;   // recoil: fraction of tube length + clip length
        public int recoilLead = 0;         // held frames before the kick
        public float rollBack = 0f; public int rollFrames = VehicleLabRules.RollFramesDefault;   // the whole carriage rolls back and forward again in the Recoil clip: fraction of tube length + frames (absent keys = no roll-back, recipes before 2026-12-28)
        public bool tracksStatic = false;
        public int treadMode = 0;
        public int treadLinkCount = 0;           // absent-field = the measured link, as before 2026-12-25
        public bool treadFollowWheels = false;   // absent-field = the speed dial sets the pace, as before 2026-12-07
        public int wheelCentre = 0;        // absent-field = the box centre, as before
        public int wheelGroup = 0;         // absent-field = grouped by distance, as before
        public bool spinEnabled = true;    // default true: recipes that predate the field keep their spin (absent-field = old behavior)
        public bool doubleSided = false;   // source double-siding (absent-field = old behavior: off)
        public bool fixInsideOut = false;  // outward normal recalc (absent-field = old behavior: off)
        public float oarSweepDeg = 24f; public float oarDipDeg = 18f; public int oarFrames = 24;   // rowing stroke (absent = live defaults)
        public float oarBladeRollDeg = 0f;   // rest-pose blade squaring (absent-key 0 == the do-nothing default)
        public float oarLiftDeg = 0f;        // stroke-height re-centre (absent-key 0 == the do-nothing default)
        public float oarRakeDeg = 0f;        // sweep-arc fore/aft re-centre (absent-key 0 == the do-nothing default)
        // These initializers ARE the absent-key defaults: JsonUtility.FromJson runs field initializers and only
        // overwrites keys present in the JSON (measured, Unity 2021.3.1f1 batch probe 2026-09-07 — review
        // finding 10; the load path used to duplicate each value in a Has() guard built on the opposite belief).
        public float oarPivotPct = 30f;      // oarlock position along the oar
        public float oarLengthPct = 100f;    // axial oar stretch about the oarlock
        public float riggingReducePct = 75f; // rigging decimation percentage
        public float structureReducePct = 50f; // structure decimation percentage
        public float bodyReducePct = 0f;       // body decimation percentage (absent-key 0 == the do-nothing default)
        public float oarReducePct = 0f;        // oar decimation percentage (absent-key 0 == the do-nothing default)
        public float sailReducePct = 0f;       // sail decimation percentage (absent-key 0 == the do-nothing default)
        public float rudderReducePct = 0f;     // rudder decimation percentage (absent-key 0 == the do-nothing default)
        public float wheelReducePct = 0f;      // wheel decimation percentage (absent-key 0 == the do-nothing default)
        public float flipReducePct = 0f;       // Flip-role decimation percentage (absent-key 0 == the do-nothing default)
        public float preserveReducePct = 0f;   // Preserve-role decimation percentage (absent-key 0 == byte-identical, the old promise)
        public float detailReducePct = 0f;     // Detail-role decimation percentage (absent-key 0 == the do-nothing default)
        public float shroudReducePct = 0f;     // Shroud-role decimation percentage (absent-key 0 == the do-nothing default)
        public float gunReducePct = 0f;        // Gun-role decimation percentage (absent-key 0 == the do-nothing default)
        public float turretReducePct = 0f;     // Turret-role decimation percentage (absent-key 0 == the do-nothing default)
        public float windowReducePct = 0f;     // Window-role decimation percentage (absent-key 0 == the do-nothing default)
        public float railingReducePct = 0f;    // Railing-role decimation percentage (absent-key 0 == the do-nothing default)
        public float deckReducePct = 0f;       // Deck-role decimation percentage (absent-key 0 == the do-nothing default)
        public float secondariesReducePct = 0f;   // Secondaries-role decimation percentage (absent-key 0 == the do-nothing default)
        public float caterpillarReducePct = 0f;   // Caterpillar-role reduce percentage (absent-key 0 == the do-nothing default, every recipe before 2026-12-24)
        public float chainReducePct = 0f;      // Chain-role decimation percentage (absent-key 0 == the do-nothing default)
        public string keepTexture = ""; // the groups whose dial cuts texture-true (absent-key "" == Blender's collapse, every recipe before 2027-01-01)
        public bool reduceKeepTexture = false; // read only: the first day's one box for every group; a save names the groups in keepTexture
        public float defaultReducePct = 0f;    // Default-role decimation percentage (absent-key 0 == the do-nothing default)
        public bool defaultTwoSided, shroudTwoSided, railingTwoSided, chainTwoSided, turretTwoSided, windowTwoSided, structureTwoSided, bodyTwoSided, deckTwoSided, detailTwoSided, gunTwoSided, secondariesTwoSided;   // a group's Two-sided box (absent-key false == every recipe before 2026-12-03); the keys are VehicleRigArgLine.TwoSidedGroups'
        public bool sailSingleSided, rudderSingleSided;   // the Sail / Rudder row's 2-sided box UNTICKED: the role's parts ship as authored (absent-key false == doubled, as every recipe before 2026-12-18)
        public bool sailFoldIdle = false;      // idle sail FOLDS at the yard instead of hiding below the keel (absent-key false == the legacy strike)
        public int sailFoldFrames = 12;        // Furl clip span in fold mode — lets Pre/After-move PLAY the gather (absent-key 12)
        public float sailFoldAngleDeg = 270f;  // TOTAL curl over the three joints, hand-close style (absent-key 270 = foot lands at the beam)
        public bool sailFoldReverse = false;   // mirror the curl to the other side of the sail plane (absent-key false)
        public float sailFoldSag = 0f;         // 0 = open zero-g curl, 1 = gravity-pressed thin roll (absent-key 0)
        public bool flagFoldOn = false;        // fold mode switch (absent-key false == the naval strike — ships unchanged)
        public float flagFoldDeg = 0f;         // fold angle at the top hinge; 0 in fold mode = stays deployed while moving (absent-key 0)
        public int flagFoldFrames = 12;        // Furl span for the flag fold (absent-key 12)
        public bool bannerHide = false;        // the Deploy section's "Hide banners while moving" (absent-key false == a banner is always shown; recipes before 2026-12-26 struck theirs with the flags)
        public string srcFile2 = "";           // optional second model merged into the scene (absent-key "" == none)
        public Vector3 model2Off = Vector3.zero;    // its placement against the first model
        public Vector3 model2Rot = Vector3.zero;    // Euler degrees, X then Y then Z, about its own origin
        public float model2Scale = 1f;         // LEGACY uniform scale — read for recipes saved before 2026-09-21, always written as 1 since (see VehicleLabRules.Model2ScaleOnLoad)
        public Vector3 model2ScaleXYZ = Vector3.one;   // per-axis scale of the second model; absent key == (1,1,1), so an old recipe's legacy number carries over untouched
        public float model1Bright = 1f;        // per-source albedo multiplier, first model (absent-key 1 == untouched)
        public float model2Bright = 1f;        // per-source albedo multiplier, second model (absent-key 1 == untouched)
        // TAIL ROTOR (review round 3, 2026-09-06): these fed the Blender command since the helicopter era but
        // were never saved — a tuned tail trim vanished on every recipe reload. Absent-key 0 == Auto/no trim.
        public int tailAxisChoice = 0;
        public float tailYawAdj = 0f;
        public float tailPitchAdj = 0f;
        public Vector3 modelRot = Vector3.zero;
        public bool waveEnabled = false;
        public float rockDegrees = 0f;
        public int rockFrames = 120;
        public int rockAxisChoice = 0;
        public float rockHeading = 0f;
        public float rockPitchDeg = 2.4f;
        public int rockRollCycles = 1;
        public int rockPitchCycles = 1;
        public float rockPitchPhase = 90f;
    }
    const string RecipesDir = "Assets/FactorySource/VehicleLab/Recipes";
    static readonly string[] AxisOptions = { "Auto (thinnest extent = axle, per wheel)", "X", "Y", "Z" };
    string status = "";
    // BAKE TESTS (2026-09-25, user: "add fuse and split and extra generate test to the bake test"): a headless instance
    // drives the SAME Vehicleize the Generate button runs - no dialogs, no preview, no clipboard, every file under a
    // project-relative work dir outside Assets/ - and hands the rig script's stdout back for the golden diff
    // (VehicleLabGateTest). Nothing else reads these.
    bool headless;
    string headlessDir = "";      // project-relative (like PrevDir's Assets/ path): the names files, the preview FBX, the output
    public const string GenerateRouteDefaultPref = "HAF.VehicleGenerateRouteDefault";
    [SerializeField] string generateRoute = "";
    internal string lastGenerateRoute = "", lastGenerateFallback = "";
    Func<string> findBlender = UniversalBaker.FindBlender;
    string cachedBlender;
    double nextBlenderCheck;
    string BlenderExecutablePath(bool refresh = false)
    {
        if (refresh || EditorApplication.timeSinceStartup >= nextBlenderCheck)
        { cachedBlender = findBlender(); nextBlenderCheck = EditorApplication.timeSinceStartup + 1; }
        return cachedBlender;
    }
    internal static string[] GenerateBackendLabels(bool blenderAvailable, string editorDefault)
    {
        string csharp = BlenderVehicleRigInProcess.CSharpBackendName(HafNativeKernels.Available)
            + (blenderAvailable ? " (fallback to Blender)" : " (Blender fallback unavailable)");
        string blender = blenderAvailable ? "Blender" : "Blender (unavailable)";
        bool csharpDefault = BlenderVehicleRigInProcess.UseCSharp("", editorDefault);
        return new[] { "Editor default (" + (csharpDefault ? csharp : blender) + ")", blender, csharp };
    }
    string lastStdout = "";       // the last Generate/probe output, for the headless caller
    string PrevDir => headless ? headlessDir : "Assets/FactorySource/VehicleLab";
    string lastOutGlb = "";

    // turntable preview state
    GameObject inst; PreviewRenderUtility pru; AnimationClip spinClip; List<UnityEngine.Object> previewAssets;   // previewAssets: what the in-process probe preview made (VehicleProbePreview), destroyed with the instance
    // CLIP PICKER (2026-08-22): the rig can now author more than one action (Spin + Deploy), so the turntable must
    // let you choose which to judge — the same need the Animation Lab preview had. Rebuilt with every preview.
    List<AnimationClip> previewClips; [SerializeField] int previewClipIdx;
    Bounds bounds; bool boundsValid; float spinT; double lastTick;
    float fullRadius;   // whole-model radius — far-plane margin must NOT shrink to a focused part's bounds
    Vector2 orbit = new Vector2(140f, -18f); float zoom = 1.5f;
    bool reprobingForMigration;   // guards the one automatic re-Probe after a fused-group rename migration (see Probe)
    // The source files the parts list was probed from (VehicleLabRules.SourceStamp); "" = not probed this session (a loaded
    // recipe, a new model), which Generate leaves alone. Serialized so a recompile keeps the check ("" is also what Unity
    // turns a null string into on reload, so "" is the one "none" value).
    [SerializeField] string probedSourceStamp = "";
    // Generate's automatic re-Probe: set around its Probe call, which then swaps only a result that needs no review and
    // otherwise leaves the session alone and lists why here (see Probe, before the swap)
    bool autoReprobe;
    List<string> autoReprobeBlockers = new List<string>();
    int probeSwaps;   // counts the probes that replaced the session: tells a failed re-probe from a source that changed again
    string migrationOuterStamp = "";   // the file the first run read, for the migration's second probe (it may redraw only that file)
    [SerializeField] Vector2 previewPan;   // camera-plane pan (middle/right-drag), in dist units — ported from the Factory preview
    // part focus/highlight: clicking a row zooms onto that part and tints it — the "which shard is the wheel?" x-ray
    string selectedPart = "";
    List<Renderer> highlightedRenderers; List<Material[]> highlightedOriginals;   // a bone row tints MANY shards
    // CHECKER SKIN for the turntable (2026-08-22): rotation is invisible on an untextured, rotationally symmetric
    // part. Painted onto the live instance's renderers; the yellow part-highlight still wins on top of it.
    [SerializeField] bool previewChecker = true;
    static Texture2D checkerTex; static Material checkerMat;
    Dictionary<Renderer, Material[]> checkerOriginals;
    static Material highlightMat;

    void OnEnable()
    {
        EditorApplication.update += Tick; lastTick = EditorApplication.timeSinceStartup;
        // a window that holds nothing yet is a new model in waiting: the wheels' pace, as NewModel sets it
        if (string.IsNullOrEmpty(srcFile) && string.IsNullOrEmpty(loadedRecipe) && parts.Count == 0 && boneParts.Count == 0) treadFollowWheels = true;
    }
    void OnDisable()
    {
        EditorApplication.update -= Tick;
        if (inst != null) DestroyImmediate(inst);
        if (pru != null) { try { pru.Cleanup(); } catch { } pru = null; }
    }
    void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        if (inst != null) { if (!previewPaused) spinT += (float)(now - lastTick); Repaint(); }
        lastTick = now;
    }

    // THE WINDOW, PANEL BY PANEL (2026-12-29). OnGUI was ONE method of 1,254 lines; it is the list below now, and each row
    // and section is a method after it, in the order they are drawn (DrawTurntablePreview, a method before that date,
    // still stands after them). The code was MOVED by a script: a panel's lines are the method's lines, less their
    // indentation, with the comment that stood above them as the panel's head. Five heads got lines written new, which
    // say so: one panel had no comment, for two the comment that stood there opens the panel's body instead, two keep
    // theirs under the new lines. No panel reads a local of another: the one thing the sections shared was the part
    // list (`list`, and in the parts section the filtered `shown`), now a parameter. Everything else a panel reads is
    // the window's own - the parts too: several panels ask ActiveParts or `parts` themselves, as they did as sections.
    // No panel has a `return`, and none had as part of OnGUI; what leaves one early is what left OnGUI early: Unity's
    // ExitGUI, which MaxImport.ExitGuiAfterDialogs throws in DrawSourceRows and DrawSecondModelSection when a .max
    // was picked in this pass. IMGUI gives every control its number by the ORDER it is drawn in:
    // the order of the calls below, and of the three in DrawPartsSection, is the window
    // (Tests/VehicleLabGuiPanelsTests.cs holds it, and that the panels are declared in that order too).
    void OnGUI()
    {
        // WINDOW SCROLL: with Orientation + Spin + Wave rock the knobs outgrew a normal window height. Both the
        // parts list and the preview below are given FIXED heights for this — a greedy (ExpandHeight) child inside
        // a scroll view resolves against infinite space and the scrollbar never appears.
        windowScroll = EditorGUILayout.BeginScrollView(windowScroll);
        EditorGUILayout.HelpBox(
            "Rig a STATIC model for the animated bake: probe its parts, mark what moves (wheels, turret) or what to strip, and generate the rigged " +
            "Spin GLB the animated bake consumes — no Blender knowledge needed. The preview below plays the result. " +
            "Then bake it in the Factory/Animation Lab (settings printed on success).", MessageType.Info);

        DrawRecipeRow();            // Edit existing: the saved recipes, Reload, Remove
        DrawSourceRows();           // Raw model, a typed .max path's Convert, Output GLB
        DrawSecondModelSection();   // a second source merged in, its place, the brightness of both models
        DrawActionsRow();           // Probe parts, Save, Verify

        if (parts.Count > 0 || boneParts.Count > 0)
        {
            if (boneParts.Count > 0)
                useSourceRig = EditorGUILayout.ToggleLeft(new GUIContent($"Use source skeleton (fast path) — the model ships fully rigged ({boneParts.Count} bones)",
                    "The probe found an artist skeleton with full vertex weights. ON: mark which BONES spin and the rig step reuses that skeleton unchanged (artist axle pivots, weapon/socket bones kept). OFF: the static shard-marking flow."), useSourceRig);
            var list = ActiveParts;
            DrawPartsSection(list);     // the filters, the keys, the rows, the selected part's placement
            // PREVIEW directly under the part list (2026-09-05 user request): classification is click-a-row →
            // look at the yellow highlight, so the turntable belongs next to the rows, not at the window's bottom.
            DrawTurntablePreview();
            DrawOrientationSection();
            DrawSpinSection(list);      // wheels and tracks
            DrawVerticesSection(list);  // facing and the reduce dials
            DrawDeploySection();        // trails, sails, banners, the flag's fold
            DrawGunSection();           // pivot, deploy raise, recoil, roll-back
            DrawOarsSection();
            DrawWaveSection();
            EditorGUILayout.Space(4);
            DrawGenerateRow(list);      // what the gate says, the backend, Generate
        }

        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
        EditorGUILayout.EndScrollView();
    }

    // --- Edit existing (FIRST row, Animation-Lab-style; folds in the old New-model button + Recipes dropdown +
    // Load-recipe file dialog). ＜new model＞ = start fresh; any other entry loads that saved recipe (which fills in
    // Raw model / Output GLB below). Tracked by NAME (loadedRecipe) so the per-frame-rebuilt file list can't desync it. ---
    void DrawRecipeRow()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            string rdirFull = Path.Combine(Directory.GetParent(Application.dataPath).FullName, RecipesDir);
            string[] rfiles = Directory.Exists(rdirFull) ? Directory.GetFiles(rdirFull, "*.json").OrderByDescending(File.GetLastWriteTime).ThenBy(x => x).ToArray() : new string[0];
            // BY FOLDER (2026-11-18 user request: thirty recipes by date alone, "I'm getting confused"). Each row names the
            // folder its source model lives in, and the list sorts on it; within a folder the newest stays on top.
            string[] rfolders = VehicleLabRules.SourceFolders(rfiles.Select(RecipeSource).ToArray());
            {
                var order = Enumerable.Range(0, rfiles.Length).OrderBy(i => rfolders[i], StringComparer.OrdinalIgnoreCase).ToArray();   // stable: date order kept inside a folder
                rfiles = order.Select(i => rfiles[i]).ToArray(); rfolders = order.Select(i => rfolders[i]).ToArray();
            }
            var names = new string[rfiles.Length + 1];
            names[0] = "＜new model＞";
            // Display labels carry the file's last-modified stamp (user ask 2026-08-20: a bare name list can't tell
            // you which recipe you worked on yesterday); `names` stays the bare name for matching/dialogs.
            var labels = new string[rfiles.Length + 1];
            labels[0] = names[0];
            for (int i = 0; i < rfiles.Length; i++)
            {
                names[i + 1] = Path.GetFileNameWithoutExtension(rfiles[i]);
                // The stamp first (user, 2026-11-18), then the folder (the sort key), then the name. A '/' in a popup label opens a submenu: none here.
                labels[i + 1] = (File.GetLastWriteTime(rfiles[i]).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) + "      " +
                    (rfolders[i].Length > 0 ? rfolders[i] : "(no source)") + "   —  " + names[i + 1]).Replace('/', '-');
            }
            int cur = 0;
            for (int i = 0; i < rfiles.Length; i++) if (names[i + 1] == loadedRecipe) { cur = i + 1; break; }

            int sel = EditorGUILayout.Popup(new GUIContent("Edit existing",
                "Load a saved recipe, or ＜new model＞ to start fresh. Recipes live in " + RecipesDir + "; Save writes the current one in place (and asks once when Raw model is another file than the recipe was saved for: re-point it, or save a new recipe)."), cur, labels);
            if (sel != cur)
            {
                // DIRTY means "differs from the saved recipe", not "has parts" (2026-09-12 user report: the
                // discard warning fired right after a Save). A state that round-trips byte-identically to the
                // file on disk is re-loadable at will — switching away silently is exactly what Save promised.
                bool dirty = (parts.Count > 0 || boneParts.Count > 0) && !RecipeIsSavedClean();
                int marked = ActiveParts.Count(x => x.role != Role.Default);
                bool ok = !dirty || EditorUtility.DisplayDialog("Vehicle Lab",
                    (sel == 0 ? "Start a new model — discard the current session?" : $"Load recipe '{names[sel]}' — discard the current session?") + "\n\n" +
                    (marked > 0 ? $"This session has UNSAVED changes; its {marked} marked part(s) will be discarded. (Save first — a saved recipe re-loads at its last-saved state.)\n\n" : "") +
                    "The generated GLB on disk is not touched.", sel == 0 ? "Start new" : "Load", "Cancel");
                if (ok) { if (sel == 0) NewModel(); else LoadRecipeFromPath(rfiles[sel - 1]); }
                GUI.FocusControl(null);
            }
            using (new EditorGUI.DisabledScope(cur <= 0))
            {
                if (GUILayout.Button(new GUIContent("↻ Reload", "Re-load the selected recipe from disk, discarding unsaved form changes."), GUILayout.Width(72)))
                    { LoadRecipeFromPath(rfiles[cur - 1]); GUI.FocusControl(null); }
                if (GUILayout.Button(new GUIContent("Remove", "Delete the selected recipe FILE from disk. The generated GLB and the current session are not touched."), GUILayout.Width(72)))
                    if (EditorUtility.DisplayDialog("Remove recipe", $"Delete recipe '{names[cur]}' from disk?\n\n(The generated GLB and the current session are not touched.)", "Delete", "Cancel"))
                    {
                        try
                        {
                            File.Delete(rfiles[cur - 1]);
                            loadedRecipe = "";
                            savedRecipeJson = "";
                            recipeReadThisSession = false;
                            GUI.FocusControl(null);
                            AssetDatabase.Refresh();
                        }
                        catch (Exception e) { status = "Delete failed: " + e.Message; }
                    }
            }
        }
    }

    // --- The source rows (head written 2026-12-29; they had none): Raw model, typed or picked; a Convert button under
    //     a typed .max path; Output GLB. A picked or converted source keeps the roles and suggests the output. ---
    void DrawSourceRows()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            srcFile = EditorGUILayout.TextField(new GUIContent("Raw model", "The static source model (glb/gltf/fbx/obj/blend). A 3ds Max file (.max) is converted to name_max.glb beside it first."), srcFile);
            if (GUILayout.Button("Browse…", GUILayout.Width(70)))
            {
                var p = EditorUtility.OpenFilePanel("Pick the static vehicle model", Path.GetDirectoryName(string.IsNullOrEmpty(srcFile) ? "D:/3DModels" : srcFile), "glb,gltf,fbx,obj,blend,max");
                p = MaxImport.Picked(p);   // a .max is converted to a .glb beside it; null = not converted (the user was told)
                if (!string.IsNullOrEmpty(p))
                {
                    // KEEP the marked roles (2026-09-06, "I had to redo everything again"): re-pointing a recipe at a
                    // revised export (a Workshop-split GLB, a re-decimated source) is the NORMAL flow, and Probe already
                    // merges by part name — clearing here silently defeated that merge and threw away a whole
                    // classification. Parts absent from the new file drop out at the next Probe on their own;
                    // <new model> in Edit-existing is the deliberate fresh start.
                    srcFile = p;
                    status = parts.Count > 0 ? $"Source changed; {parts.Count} marked part(s) KEPT — press Probe parts to re-list against the new file (roles re-apply by name)." : "";
                    outGlb = Path.Combine(Path.GetDirectoryName(p), Path.GetFileNameWithoutExtension(p) + "_Spin.glb").Replace('\\', '/');   // suggestion only — fully editable below
                }
                MaxImport.ExitGuiAfterDialogs();
            }
        }
        // a typed .max path: a Convert button under the field
        if (MaxModel.IsMax(srcFile)) MaxImport.TypedPathGui(srcFile, glb =>
        {
            srcFile = glb;
            status = parts.Count > 0 ? $"Source converted; {parts.Count} marked part(s) KEPT — press Probe parts to re-list against the new file." : "3ds Max file converted — press Probe parts.";
            // as a picked file does: suggest the output beside the new source (fully editable below), so the field does
            // not keep the name a previous model left in it
            outGlb = Path.Combine(Path.GetDirectoryName(glb), Path.GetFileNameWithoutExtension(glb) + "_Spin.glb").Replace('\\', '/');
            Repaint();
        });
        using (new EditorGUILayout.HorizontalScope())
        {
            outGlb = EditorGUILayout.TextField(new GUIContent("Output GLB", "Where the rigged Spin GLB is written. Defaults to <source>_Spin.glb next to the source, but fully yours — an existing file asks before being overwritten (protect hand-made rigs!)."), outGlb);
            if (GUILayout.Button("…", GUILayout.Width(28)))
            {
                var p = EditorUtility.SaveFilePanel("Output GLB", Path.GetDirectoryName(string.IsNullOrEmpty(outGlb) ? srcFile : outGlb),
                    Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(outGlb) ? srcFile + "_Spin" : outGlb), "glb");
                if (!string.IsNullOrEmpty(p)) outGlb = p.Replace('\\', '/');
            }
        }
    }

    // --- SECOND MODEL (optional, collapsible — most vehicles never need it): merged into the same scene
    //     before the probe, parts arrive prefixed "B_" and are marked/reduced/rigged like any others. ---
    void DrawSecondModelSection()
    {
        if (Section(ref foldModel2, "Second model — merge another source",
                (string.IsNullOrWhiteSpace(srcFile2) ? "none"
                    : $"{Path.GetFileName(srcFile2)} · offset ({model2Off.x:0.##}, {model2Off.y:0.##}, {model2Off.z:0.##})"
                      + (model2Rot != Vector3.zero ? $" · rot ({model2Rot.x:0.#}, {model2Rot.y:0.#}, {model2Rot.z:0.#})" : "")
                      + (model2Scale == Vector3.one ? "" : $" · scale ({model2Scale.x:0.###}, {model2Scale.y:0.###}, {model2Scale.z:0.###})"))
                + (Mathf.Approximately(model1Bright, 1f) ? "" : $" · bright A x{model1Bright:0.##}")
                + (!string.IsNullOrWhiteSpace(srcFile2) && !Mathf.Approximately(model2Bright, 1f) ? $" · bright B x{model2Bright:0.##}" : "")))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                srcFile2 = EditorGUILayout.TextField(new GUIContent("Second model",
                    "Optional second source (glb/gltf/fbx/obj — .blend cannot merge) imported into the SAME scene " +
                    "before the probe. Its parts appear with a B_ prefix and take roles, reduce dials and rigging " +
                    "like any others. Not available on the source-skeleton fast path."), srcFile2);
                if (GUILayout.Button("Browse…", GUILayout.Width(70)))
                {
                    var p2 = EditorUtility.OpenFilePanel("Pick the second model",
                        Path.GetDirectoryName(string.IsNullOrEmpty(srcFile2) ? (string.IsNullOrEmpty(srcFile) ? "D:/3DModels" : srcFile) : srcFile2), "glb,gltf,fbx,obj,max");
                    p2 = MaxImport.Picked(p2);   // a .max is converted to a .glb beside it
                    if (!string.IsNullOrEmpty(p2)) { srcFile2 = p2.Replace('\\', '/'); status = "Second model set — press Probe parts to list the merged pair (B_ prefix)."; }
                    MaxImport.ExitGuiAfterDialogs();
                }
                if (!string.IsNullOrWhiteSpace(srcFile2) && GUILayout.Button("Clear", GUILayout.Width(50)))
                { srcFile2 = ""; status = "Second model cleared — press Probe parts to re-list; its B_ parts drop out on their own."; }
            }
            // a typed .max path: a Convert button under this field too
            if (MaxModel.IsMax(srcFile2)) MaxImport.TypedPathGui(srcFile2, glb =>
            {
                srcFile2 = glb;
                status = "Second model converted — press Probe parts to list the merged pair (B_ prefix).";
                Repaint();
            });
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(srcFile2)))
            {
                model2Off = EditorGUILayout.Vector3Field(new GUIContent("Offset (X, Y, Z)",
                    "Where the second model sits relative to the first, in the first model's units. The Generate log " +
                    "prints the placed B bbox next to the part list — align with numbers, not eyeballs."), model2Off);
                model2Rot = EditorGUILayout.Vector3Field(new GUIContent("Rotation (°)",
                    "Euler degrees applied to the second model (X, then Y, then Z) about its own origin, before the offset."), model2Rot);
                // A saved window layout still holds this field as the old single float; Unity cannot map that onto a
                // Vector3 and may hand back (0,0,0). ALL THREE non-positive can only be that — typing a lone 0 into one
                // box mid-keystroke never trips it (review finding 7: a live guard must not fight "0.5").
                if (model2Scale.x <= 0f && model2Scale.y <= 0f && model2Scale.z <= 0f) model2Scale = Vector3.one;
                model2Scale = EditorGUILayout.Vector3Field(new GUIContent("Scale (X, Y, Z)",
                    "Per-axis scale for the second model, along its OWN axes — applied first, then the Rotation, then the " +
                    "Offset, so a rotated model never shears. Type the same number three times for a plain unit fix (a " +
                    "cm-authored file next to a meter one is 100x off); use different numbers to FIT a borrowed part — a " +
                    "paddle wheel to a new hull's beam and freeboard. Read each B_ row's size after a Probe and divide: " +
                    "wanted size / current size, per axis. 1 = as authored; zero or negative counts as 1."), model2Scale);
                // NO live guard here (review finding 7: snapping 0 -> 1 mid-keystroke fought typing "0.5") —
                // the recipe-load guard and the Merge2Arg/rig-script boundary guards own the invariant.
            }
            // TONE MATCHING: two sources rarely agree on exposure either (the TOW launcher arrived several
            // stops lighter than its tripod). The first-model dial works with or without a merge.
            model1Bright = EditorGUILayout.Slider(new GUIContent("Brightness — first model",
                "Multiplies the FIRST model's albedo (base-color textures and colors only — normal/roughness " +
                "maps untouched), baked into the generated GLB so preview, probe and the Factory atlas all " +
                "agree. <1 darkens, >1 lightens (clipped at white). 1 = as authored. Regenerate to apply."),
                model1Bright, 0.25f, 4f);   // ceiling 4 = the rig-script boundary clamp (field requests kept raising it; a very dark source needs real headroom)
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(srcFile2)))
                model2Bright = EditorGUILayout.Slider(new GUIContent("Brightness — second model",
                    "Same albedo multiplier for the SECOND model — the tone-matching dial that makes a merged " +
                    "pair read as one unit instead of a patched model. 1 = as authored."),
                    model2Bright, 0.25f, 4f);
        }
    }

    // --- Actions: probe the source, save the current marking as a recipe (appears above), verify the classification ---
    void DrawActionsRow()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(srcFile) || !File.Exists(srcFile)))
                if (GUILayout.Button(new GUIContent("Probe parts", "Lists the model's mesh parts (a single combined mesh is split into loose parts). Supported .glb/.gltf sources run in-process; other formats and unsupported geometry use headless Blender. Roles are auto-guessed from names."), GUILayout.Height(24)))
                    Probe();
            using (new EditorGUI.DisabledScope(parts.Count == 0 && boneParts.Count == 0))
                if (GUILayout.Button(new GUIContent("Save", "Save the whole configuration (source, output, roles, knobs) to the current recipe file — no rename: the loaded recipe (or, for a new session, one named after the source model) is written in place. One question, once: when Raw model is another file than the loaded recipe was saved for, Save asks whether to RE-POINT the recipe (the same vehicle, a new file) or to save a NEW RECIPE (another vehicle) and leave the loaded one alone. Under " + RecipesDir + " and appears in the Edit-existing dropdown above."), GUILayout.Width(70), GUILayout.Height(24)))
                    SaveRecipe();
            using (new EditorGUI.DisabledScope(parts.Count == 0 && boneParts.Count == 0))
                if (GUILayout.Button(new GUIContent("Verify", "Sanity-check the classification: shows the wheel bones the rig step would build (clustering preview) and flags stray clusters, axle disagreement, unpaired wheels, turret outliers and undecided leftovers."), GUILayout.Width(70), GUILayout.Height(24)))
                    VerifySelection();
        }
    }

    // PARTS SECTION (2026-09-05 user request): the whole filter + marking list folds away once the roles
    // are decided, so the preview and the tuning sections below are reachable without scrolling past it.
    // (Folded = the keyboard review loop is off too; it lives inside.)
    void DrawPartsSection(List<Part> list)
    {
        int foldUndecided = list.Count(x => x.role == Role.Default);
        if (Section(ref foldParts, "Parts — filter & mark the roles",
                $"{list.Count} part(s) · {(foldUndecided > 0 ? $"{foldUndecided} undecided" : "all decided")}"))
        {
            DrawPartFilters(list);
            int interiorN = list.Count(x => x.vis == 0);
            visFilter = EditorGUILayout.Popup(new GUIContent("Visibility",
                "The probe's escape-ray verdict per part: External = some surface point can see out; Interior = provably " +
                "never visible from outside (cockpit gear, engine guts) — mark those Ignore to reclaim triangle budget. " +
                "Probed before this feature existed? Re-Probe to classify." + (interiorN > 0 ? $"  ({interiorN} interior found)" : "")),
                visFilter, VisFilterOptions);
            var shown = list.Where(x => VisiblePart(x) && MatchesFilter(x.role) && MatchesVis(x)).ToList();
            int hidden = list.Count(x => !VisiblePart(x));
            int unreviewed = list.Count(x => VisiblePart(x) && x.role == Role.Default);
            int edgecases = list.Count(x => VisiblePart(x) && x.role == Role.Edgecase);
            EditorGUILayout.LabelField($"{(useSourceRig && boneParts.Count > 0 ? "Source BONES" : "Parts")} ({shown.Count} shown{(hidden > 0 ? $", {hidden} hidden by the sliders" : "")}{(unreviewed > 0 ? $", {unreviewed} undecided" : ", all decided")}{(edgecases > 0 ? $", {edgecases} edge-case" : "")}) — mark {(useSourceRig && boneParts.Count > 0 ? "the bones that SPIN (Wheel)" : "the wheels & turret")}:", EditorStyles.boldLabel);
            // MARK ALL SHOWN (2026-09-17, the SS Romanic: 144 stray copies of one fitting 3 km down the length axis and
            // 190 m up, an authoring leftover). The filters isolate such a cluster in seconds; marking it row by row
            // does not scale. One role for every part the filters currently show — the same parts the list draws.
            if (!(useSourceRig && boneParts.Count > 0) && shown.Count > 0)
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("Mark all shown as:", GUILayout.Width(120));
                    bulkRole = RolePopup(bulkRole, GUILayout.Width(90));
                    if (GUILayout.Button(new GUIContent($"Apply to {shown.Count} shown part(s)",
                            "Sets this role on EVERY part the filters currently show (sliders, Show only, Visibility) — filter first, then apply. " +
                            "Undo: filter the same way and apply Default."), GUILayout.Width(200)))
                    { foreach (var x in shown) x.role = bulkRole; Repaint(); }
                    EditorGUILayout.LabelField($"({shown.Count} of {list.Count} parts pass the filters)", EditorStyles.miniLabel);
                }
            if (useSourceRig && boneParts.Count > 0)   // 2026-08-20: a user hunted for the turret's shards here — in this mode they are ONE row
                EditorGUILayout.LabelField("Each row is one BONE of the shipped skeleton; all the shards skinned to it count as that row (the turret's parts = the Turret bone). Untick the fast path to list and mark individual parts.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("  Keys:  ↑/↓ = previous/next part   ·   W/T/B = Wheel/Turret/Body   ·   R = Rigging   ·   L = taiL rotor (spins about the lateral axis)   ·   G = Gun (rides the Turret; muzzle/socket anchor)   ·   C = Caterpillar (tread loop)   ·   O = Oar   ·   S = Structure   ·   F = Flip (reverse winding)   ·   P = Preserve (ship byte-identical)   ·   H = sHroud (standing rigging, soup-reduced)   ·   A = rAiling (deck railings, soup-reduced)   ·   N = chaiN (anchor chains, soup-reduced)   ·   K = decK (decks, own weld reduce)   ·   Y = secondarY (secondary armament, own weld reduce)   ·   I = Ignore (DELETED)   ·   D = Default   ·   E = Edgecase", EditorStyles.miniLabel);
            HandlePartKeys(shown);
            partsScroll = EditorGUILayout.BeginScrollView(partsScroll, GUILayout.Height(280));   // fixed: a greedy child inside the window scroll would never let it scroll
            foreach (var p in shown)
                using (new EditorGUILayout.HorizontalScope())
                {
                    p.role = RolePopup(p.role, GUILayout.Width(70));
                    // the row label is a BUTTON: click = zoom the preview onto this part and tint it yellow
                    bool isSel = selectedPart == p.name;
                    var st = isSel ? EditorStyles.whiteMiniLabel : EditorStyles.miniLabel;
                    // ⟲ = the inside-out fix would reverse island(s) of this part (probe verdict; struck through
                    // by role when the fix skips it — the mark shows the fix's REACH whether the toggle is on or off)
                    string flipTag = p.flip > 0 ? (FixSkips(p.role) ? (FixSkipsRole(p.role) ? "   (⟲ fix would flip, but this role is skipped)" : "   (⟲ fix would flip, but a 2-sided group is skipped)") : $"   ⟲ fix flips {(p.flip == 1 ? "it" : p.flip + " islands")}") : "";
                    string placedTag = IsPlaced(p) ? "   ⇄ placed" : "";
                    if (GUILayout.Button($"{(isSel ? "◉ " : "")}{p.name}   ({p.verts} verts, size {p.size.x:0.00}×{p.size.y:0.00}×{p.size.z:0.00}){flipTag}{placedTag}", st))
                        SelectPart(isSel ? "" : p.name);   // click again = back to full view
                }
            EditorGUILayout.EndScrollView();
            DrawPartPlacement();
            if (inst == null)
                EditorGUILayout.LabelField("  (probe preview unavailable — part focus needs the probe's preview FBX; re-Probe after recompiling)", EditorStyles.miniLabel);
            else
                EditorGUILayout.LabelField("  Click a row to zoom + highlight it in the preview below; click again for the full view.", EditorStyles.miniLabel);
        }
    }

    // THE FILTERS of the part list (head written 2026-12-29). First, and drawing nothing: an arrow key is taken away
    // from a control that still holds the keyboard, a field being typed in aside (second note below). Then the button
    // that opens every filter, the seven sliders and Show only; the first note below is the first slider's. Visibility,
    // the other popup, is drawn by DrawPartsSection right after this.
    void DrawPartFilters(List<Part> list)
    {
        // Tiny-fragment collapse: a triangle-soup FBX probes into THOUSANDS of 3-4-vert shards — they all belong
        // to Body anyway (anything not marked wheel/turret skins to Root). Only substantial parts are listed.
        // THE ARROWS BELONG TO THE PART LIST (2026-11-18, "these sliders keep getting shifted unrequested"). The review
        // loop below reads the arrow keys, but it runs AFTER the filters draw, and a slider or popup that still has the
        // keyboard focus from an earlier click takes the key first and moves. Drop that focus before they draw. A
        // number being typed in a field keeps its keys.
        {
            var kev = Event.current;
            if (kev.type == EventType.KeyDown && !EditorGUIUtility.editingTextField && GUIUtility.keyboardControl != 0 &&
                (kev.keyCode == KeyCode.UpArrow || kev.keyCode == KeyCode.DownArrow || kev.keyCode == KeyCode.LeftArrow || kev.keyCode == KeyCode.RightArrow))
                GUIUtility.keyboardControl = 0;
        }
        // SHOW ALL PARTS (2026-11-18 user request: "I often get confused by these filters"). Seven sliders and two
        // popups each hide parts, and a list that reads "0 shown" does not say which one did it. One button opens
        // them all. View only: no filter reaches Generate, and the roles are untouched.
        {
            int filteredOut = list.Count(x => !(VisiblePart(x) && MatchesFilter(x.role) && MatchesVis(x)));
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(filteredOut == 0))
                    if (GUILayout.Button(new GUIContent(filteredOut > 0 ? $"Show all {list.Count} parts  ({filteredOut} hidden now)" : $"All {list.Count} parts are shown",
                            "Opens every filter below at once: the verts, size, height, side and flat sliders, Show only and Visibility. " +
                            "The roles you marked stay as they are, and the filters never change what Generate builds."), GUILayout.Height(24)))
                    { ShowAllParts(); GUI.FocusControl(null); Repaint(); }
            }
        }
        minVerts = EditorGUILayout.IntSlider(new GUIContent("Hide parts under (verts)",
            "Parts smaller than this are collapsed into Body automatically (they skin to Root). Raise it if the list is still noisy; lower it if a small wheel is missing."), minVerts, 1, 2000);
        minPartSize = EditorGUILayout.Slider(new GUIContent("Hide parts under (size)",
            "Parts whose largest bbox dimension is below this are hidden (they stay on the hull, like the verts filter). Drop the verts slider and raise this to find LARGE parts with only a few vertices — flat discs and plates."), minPartSize, 0f, 2f);
        // Height filter: slider range auto-fits the model's actual vertical span (probe center heights, Z-up).
        // PAD the ends a hair BEYOND the outermost part (user finding 2026-08-01): the default clamps to the exact
        // min/max, but the slider rounds slightly inside, clipping the edge part ("1 hidden by the sliders" at rest).
        // With the pad, "fully open" sits just past the parts, so nothing hides until you actually drag inward.
        float zLo = list.Min(x => x.center.z), zHi = list.Max(x => x.center.z), zPad = Mathf.Max(0.02f, (zHi - zLo) * 0.02f);
        minHeight = EditorGUILayout.Slider(new GUIContent("Hide parts below (height)",
            "Parts whose center height is below this are hidden. Slide up past the hull deck to isolate turret-level parts."), Mathf.Clamp(minHeight, zLo - zPad, zHi + zPad), zLo - zPad, zHi + zPad);
        maxHeight = EditorGUILayout.Slider(new GUIContent("Hide parts above (height)",
            "Parts whose center height is above this are hidden. Slide down to strip the superstructure and isolate wheel/chassis-level parts."), Mathf.Clamp(maxHeight, zLo - zPad, zHi + zPad), zLo - zPad, zHi + zPad);
        // Left/right (width) filter (user request 2026-08-01): the horizontal companion to the height bracket —
        // slice along the WIDTH axis (center.y, where the two wheels mirror) to isolate ONE side's wheel. Same
        // end-padding so a fresh model hides nothing until you drag.
        float yLo = list.Min(x => x.center.y), yHi = list.Max(x => x.center.y), yPad = Mathf.Max(0.02f, (yHi - yLo) * 0.02f);
        minWidth = EditorGUILayout.Slider(new GUIContent("Hide parts left of (side)",
            "Parts whose center is LEFT of this on the width axis are hidden — bracket with the next slider to keep just one side's wheel. (Straighten the model in Orientation first so the two wheels split along this axis.)"), Mathf.Clamp(minWidth, yLo - yPad, yHi + yPad), yLo - yPad, yHi + yPad);
        maxWidth = EditorGUILayout.Slider(new GUIContent("Hide parts right of (side)",
            "Parts whose center is RIGHT of this on the width axis are hidden. Slide the two together onto one wheel to isolate it, then mark it Wheel."), Mathf.Clamp(maxWidth, yLo - yPad, yHi + yPad), yLo - yPad, yHi + yPad);
        minFlatPct = EditorGUILayout.Slider(new GUIContent("Only flat parts (≥ % level)",
            "The deck finder: hide parts whose surface area is less than this % LEVEL (within 30° of horizontal, " +
            "measured on the preview meshes). Slide up to ~60 and the walking decks, platforms and hatch tops " +
            "remain while masts, hull plating and rigging vanish; combine with the height sliders to pick one deck " +
            "level. 0 = off. Parts the preview can't measure stay visible."), minFlatPct, 0f, 100f);
        {   // the role entries in alphabetical order after the two fixed ones (2026-11-27); partFilter keeps its number
            int shownAt = Array.IndexOf(FilterOrder, partFilter);
            int picked = EditorGUILayout.Popup(new GUIContent("Show only",
                "Filter the list to one classification. Marking a part out of the current filter removes it from the list and auto-advances to the next."), shownAt < 0 ? 0 : shownAt, FilterLabelsSorted);
            partFilter = picked >= 0 && picked < FilterOrder.Length ? FilterOrder[picked] : 0;
        }
    }

    // Keyboard review loop: ↑/↓ step the selection (zoom+highlight follows), W/T/B/I mark the selected
    // part's role — the whole list can be reviewed without mousing between rows and dropdowns.
    void HandlePartKeys(List<Part> shown)
    {
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && shown.Count > 0 && !EditorGUIUtility.editingTextField)
        {
            int idx = shown.FindIndex(x => x.name == selectedPart);
            if (ev.keyCode == KeyCode.UpArrow || ev.keyCode == KeyCode.DownArrow)
            {
                idx = ev.keyCode == KeyCode.DownArrow ? Mathf.Min(idx + 1, shown.Count - 1) : Mathf.Max(idx - 1, 0);
                SelectPart(shown[idx].name);
                partsScroll.y = Mathf.Max(0f, idx * 20f - 120f);   // keep the selected row in view (~20px rows)
                GUIUtility.keyboardControl = 0;                    // a focused slider/popup must not swallow the arrows
                ev.Use(); Repaint();
            }
            else if (idx >= 0 && (ev.keyCode == KeyCode.W || ev.keyCode == KeyCode.T || ev.keyCode == KeyCode.B || ev.keyCode == KeyCode.I || ev.keyCode == KeyCode.D || ev.keyCode == KeyCode.E || ev.keyCode == KeyCode.C || ev.keyCode == KeyCode.G || ev.keyCode == KeyCode.R || ev.keyCode == KeyCode.L || ev.keyCode == KeyCode.O || ev.keyCode == KeyCode.S || ev.keyCode == KeyCode.H || ev.keyCode == KeyCode.A || ev.keyCode == KeyCode.N || ev.keyCode == KeyCode.K || ev.keyCode == KeyCode.Y || ev.keyCode == KeyCode.F || ev.keyCode == KeyCode.P))
            {
                shown[idx].role = ev.keyCode == KeyCode.W ? Role.Wheel
                                : ev.keyCode == KeyCode.T ? Role.Turret
                                : ev.keyCode == KeyCode.I ? Role.Ignore
                                : ev.keyCode == KeyCode.D ? Role.Default
                                : ev.keyCode == KeyCode.H ? Role.Shroud      // H = sHroud (2026-10-20 user request, reclassifying the galley: masts and stays are marked by the dozen)
                                : ev.keyCode == KeyCode.A ? Role.Railing     // A = rAiling (2026-11-12): a warship carries railing sections by the dozen; R is Rigging
                                : ev.keyCode == KeyCode.N ? Role.Chain       // N = chaiN (2026-11-25): an anchor chain is links by the hundred; C is Caterpillar
                                : ev.keyCode == KeyCode.K ? Role.Deck        // K = decK (2026-11-27): D is Default
                                : ev.keyCode == KeyCode.Y ? Role.Secondaries // Y = secondarY (2026-12-03): S is Structure
                                : ev.keyCode == KeyCode.E ? Role.Edgecase
                                : ev.keyCode == KeyCode.C ? Role.Caterpillar
                                : ev.keyCode == KeyCode.G ? Role.Gun
                                : ev.keyCode == KeyCode.R ? Role.Rigging   // R = Rigging (2026-09-06 user request; Rotor is dropdown-only — ropes are marked by the dozen, rotors once per helicopter)
                                : ev.keyCode == KeyCode.O ? Role.Oar
                                : ev.keyCode == KeyCode.S ? Role.Structure   // S = Structure (2026-09-06 user request; Sail is dropdown-only — a review pass marks far more railings than canvases)
                                : ev.keyCode == KeyCode.F ? Role.Flip       // F = Flip (2026-09-08 user request; Flag is dropdown-only — winding surgery is marked far more often than a banner)
                                : ev.keyCode == KeyCode.P ? Role.Preserve   // P = Preserve (2026-09-13 user request; shipped byte-identical, spared every automatic pass)
                                : ev.keyCode == KeyCode.L ? Role.TailRotor : Role.Body;
                // If the new role falls outside the active filter, the part leaves the list — advance to the
                // next one so the sweep continues instead of the selection dying with the removed row.
                if (partFilter != 0 && !MatchesFilter(shown[idx].role))
                {
                    SelectPart(idx + 1 < shown.Count ? shown[idx + 1].name : idx > 0 ? shown[idx - 1].name : "");
                    partsScroll.y = Mathf.Max(0f, idx * 20f - 120f);
                }
                ev.Use(); Repaint();
            }
        }
    }

    // PLACEMENT of the selected part (2026-09-20, "address the floating objects"). The pipeline was measured
    // clean end to end — Cutter 962/962 parts in place, Fuser 20/20 groups, probe 20/20 — so a prop that
    // floats or intersects is AUTHORED that way, and the fix is per part, by hand. Lives on the selected
    // row rather than in every row: a marking session is hundreds of rows, and six number fields each
    // would bury the list. Applied by vehicle_rig.py right after the split, before straightening, in
    // BOTH probe and rig modes — so re-Probe shows exactly what Generate will bake.
    void DrawPartPlacement()
    {
        var sp = string.IsNullOrEmpty(selectedPart) ? null : parts.FirstOrDefault(x => x.name == selectedPart);
        int placedCount = parts.Count(IsPlaced);
        if (sp != null)
            using (new EditorGUILayout.VerticalScope("box"))
            {
                EditorGUILayout.LabelField($"Placement — {sp.name}", EditorStyles.boldLabel);
                sp.offset = EditorGUILayout.Vector3Field(new GUIContent("Offset (X, Y, Z)",
                    "Nudge this part, in the model file's own axes and units — the same frame as the centre/size " +
                    "in the row and the second model's Offset. Applied before the Orientation straightening, so " +
                    "Probe and Generate agree. Re-Probe to see it in the preview; Generate to bake it."), sp.offset);
                sp.scale = EditorGUILayout.Vector3Field(new GUIContent("Scale (X, Y, Z)",
                    "Resize this part about its OWN centre (a shrunk wheel stays where it is). 1 = as authored; " +
                    "unequal values stretch it. Must be positive — the rig script refuses 0 or less and uses 1."), sp.scale);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Reset", "Back to as authored: offset 0, scale 1."), GUILayout.Width(60)))
                    { sp.offset = Vector3.zero; sp.scale = Vector3.one; }
                    EditorGUILayout.LabelField(placedCount > 0
                        ? $"{placedCount} part(s) placed — re-Probe to see them, Generate to bake them (the log prints each part's centre and size before and after)"
                        : "Saved in the recipe and kept across a re-Probe by part name, like the role.", EditorStyles.miniLabel);
                }
            }
        else if (placedCount > 0)
            EditorGUILayout.LabelField($"  {placedCount} part(s) placed (⇄) — click a row to edit its Offset / Scale", EditorStyles.miniLabel);
    }

    // ORIENTATION first among the knobs: it changes what every measurement below sees, so it reads as step one.
    void DrawOrientationSection()
    {
        if (Section(ref foldOrient, "Orientation — straighten the model",
                modelRot == Vector3.zero ? "as imported" : $"{modelRot.x:0}° / {modelRot.y:0}° / {modelRot.z:0}°"))
        {
            EditorGUILayout.LabelField("  Rotates the model BEFORE rigging, baked into the mesh — so the axle, tread and hull-length inferences all read the straightened pose. (The Factory's own Rotation turns the finished bake instead.)", EditorStyles.miniLabel);
            modelRot.x = EditorGUILayout.Slider(new GUIContent("Roll X (deg)", "Rotate about X. Use to stand up a model that imports lying on its side."), modelRot.x, -180f, 180f);
            modelRot.y = EditorGUILayout.Slider(new GUIContent("Pitch Y (deg)", "Rotate about Y. Use to level a model that imports nose-up or nose-down."), modelRot.y, -180f, 180f);
            modelRot.z = EditorGUILayout.Slider(new GUIContent("Yaw Z (deg)", "Rotate about the vertical. Use to point the model along the axis the rig expects (vehicles here run along X)."), modelRot.z, -180f, 180f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(EditorGUIUtility.labelWidth);
                if (GUILayout.Button("Reset to as-imported", GUILayout.Width(160))) modelRot = Vector3.zero;
                foreach (var q in new[] { 90f, -90f, 180f })
                    if (GUILayout.Button($"Z {q:+0;-0}°", GUILayout.Width(58))) modelRot.z = Mathf.Repeat(modelRot.z + q + 180f, 360f) - 180f;
            }
        }
    }

    // SPIN: the wheels and the tracks (2 lines written 2026-12-29). The note under it is about this section AND Wave rock
    // (DrawWaveSection), the other of the two, which is drawn five sections further down.
    // TWO MOTION SECTIONS, collapsible (2026-07-31): a model is almost always EITHER a wheeled vehicle OR a
    // floating one, so showing both knob sets at once was ~10 permanently-irrelevant rows. Each header
    // summarises its state while collapsed, so nothing is hidden — only folded away.
    void DrawSpinSection(List<Part> list)
    {
        int wheelCount = list.Count(x => IsSpinner(x.role));
        string trackAlongY = TrackAlongY(list);
        if (Section(ref foldSpin, "Spin — wheels & tracks",
                (wheelCount == 0 ? "no wheels/rotors marked — inert"
                : !spinEnabled ? "DISABLED (rig keeps bones, nothing turns)"
                : $"{wheelCount} spinning part(s) · {degrees:0}° / {frames} frames") + (trackAlongY != null ? " · A TRACK RUNS ALONG Y" : "")))
        {
            // MASTER SWITCH (2026-08-19, the wave-checkbox lesson applied to spin: disabling spin on a wheeled
            // vehicle used to mean unmarking every wheel). Off = Generate passes 0 spin degrees and forces
            // static tracks — bones and markings all survive for re-enabling. Dials stay visible, disabled.
            spinEnabled = EditorGUILayout.ToggleLeft(new GUIContent("  Enable spin animation",
                "Off: the rig is generated with zero wheel/rotor rotation and static tracks — every bone and marking is kept, nothing turns. On: normal spin. Markings and dial values survive toggling."), spinEnabled);
            // SPIN GATING (2026-08-19, user: "really confusing that this is also present [on a boat] — we
            // should be able to disable it"): with NO wheel/rotor/turret marked, spin is inert by definition,
            // so the dials gray out instead of inviting tuning that does nothing. The ONE honest exception is
            // named below: Spin frames still FLOORS the generated clip length (vehicle_rig: frame_end =
            // max(spin frames, rock frames)), so a wave-only model with a rock cycle SHORTER than Spin frames
            // would still be affected — the note says so instead of hiding it.
            bool spinInert = wheelCount == 0;
            if (spinInert)
                EditorGUILayout.HelpBox("No wheel/rotor/turret parts are marked — spin does nothing on this model. " +
                    "(Only 'Spin frames' can still matter: it floors the generated clip length, e.g. for a wave-rock cycle shorter than it.)", MessageType.None);
            using (new EditorGUI.DisabledScope(FastPath || !list.Any(p => IsWheel(p.role))))
            wheelGroup = EditorGUILayout.Popup(new GUIContent("Wheel parts", "WHICH PARTS TURN TOGETHER. Grouped by distance: the Wheel parts are taken biggest first, and a part joins the first bigger one whose centre lies within 3/4 of that part's LARGEST size; the group turns about the bigger part's centre - right for a wheel that came in several parts (tire, rim, spokes, bolts), and what every earlier bake used. " +
                "Every part its own wheel: each Wheel or Secondary wheel part gets its own bone, with the pivot set by Wheel centre - pick it when a wheel ORBITS another wheel in the preview. " +
                "That happens when the parts are whole wheels already and stand closer together than they are long: two axles, each fused with both its wheels, are long across the vehicle and close along it. " +
                "With this setting a wheel that is still in several parts falls apart - fuse each wheel (or each axle with its wheels) into one part first. " +
                "An axle with its wheels is longer than it is thick, so Auto reads its axle wrong: set the Axle axis too. Under this setting, with the axis set, each wheel's diameter is read across it (on Auto, and under Grouped by distance, it is the part's largest size), which sets how fast it turns beside wheels of another size. Rotors keep their own grouping. Verify counts the wheels either way, and Generate shows the count in the status box. " +
                "The setting also applies with spin animation disabled. The source-skeleton fast path uses the source bones."), wheelGroup == 1 ? 1 : 0, WheelGroupNames);
            using (new EditorGUI.DisabledScope(spinInert || !spinEnabled))
            {
            axisChoice = EditorGUILayout.Popup(new GUIContent("Axle axis", "Auto infers each wheel's axle as its thinnest bbox extent — right for normal wheels; override only if a wheel spins the wrong way around."), axisChoice, AxisOptions);
            using (new EditorGUI.DisabledScope(FastPath))   // the fast path spins the SOURCE's bones: no wheel bone is placed, the setting is not sent
            wheelCentre = EditorGUILayout.Popup(new GUIContent("Wheel centre", "WHERE A WHEEL TURNS ABOUT. Box centre: the middle of the wheel's bounding box - exact for a round wheel, and what every earlier bake used. " +
                "Surface centroid: the area-weighted middle of the wheel's surface - pick it when a screw or propeller WOBBLES about a point beside its shaft. " +
                "A shape with an odd number of blades (3, 5, 7) has a box that is not centred on its axis; its surface centroid is. " +
                "Applies to every part marked Wheel (rotors keep their hub), per wheel as the parts are grouped: EVERY part of a wheel is weighed, so join a screw cut into separate blades into one part first, and do not mark off-axle furniture Wheel. " +
                "Only the pivot moves; the axle direction stays. Generate shows where each bone went in the status box. " +
                "Greyed out on the source-skeleton fast path: there the source's own bones are the pivots."), wheelCentre == 1 ? 1 : 0, WheelCentreNames);
            if (list.Any(x => x.role == Role.TailRotor))
            {
                tailAxisChoice = EditorGUILayout.Popup(new GUIContent("Tail-rotor axle", "The tail fan spins about a DIFFERENT axis than the main rotor (lateral, not vertical). Auto reads it from the disc; if the fan spins wrong, pick X / Y / Z by eye in the preview — this affects ONLY the tail rotor, so the main rotor stays put."), tailAxisChoice, AxisOptions);
                tailYawAdj = EditorGUILayout.Slider(new GUIContent("Tail axle yaw trim", "Swing the tail axle left/right about vertical, degrees — on top of the Auto/forced axle. Dial by eye until the fan spins flat in its ring."), tailYawAdj, -90f, 90f);
                tailPitchAdj = EditorGUILayout.Slider(new GUIContent("Tail axle pitch trim", "Tilt the tail axle up/down, degrees — on top of the Auto/forced axle. Dial by eye until the fan spins flat in its ring."), tailPitchAdj, -90f, 90f);
            }
            frames = EditorGUILayout.IntSlider(new GUIContent("Spin frames", "Length of the generated Spin action. Apparent speed is tuned later with slice steps (Spin[1..N/2]) — this just needs to be a smooth loop. Up to 100: a big slow wheel (a paddle steamer's) wants a long clip, so one turn stays smooth at the slowest slice step."), frames, 5, 100);   // ceiling 60 -> 100 (2026-09-21, user: paddle wheels); the rig script has no upper limit and the wave rock already bakes longer clips
            degrees = EditorGUILayout.Slider(new GUIContent("Spin degrees", "Wheel rotation over the clip (one full turn = 360). Which SIGN rolls forward depends on the model's nose direction — check the preview and negate if the wheels roll backward. For a +X-facing model (like the Ehrhardt), +360 is forward."), degrees, -720f, 720f);
            if (list.Any(x => x.role == Role.Caterpillar))
            {
                // The isolation switch FIRST, gating the dials it makes moot (user design 2026-08-19: "the
                // checkbox should be moved before tread speed and should enable the tread speed controls").
                tracksStatic = EditorGUILayout.Toggle(new GUIContent("Static tracks (no movement)", "ISOLATION SWITCH: rig the tread loops rigid to the hull — no link bones, no conveyor animation. Wheels still spin; the track geometry stays but doesn't run. For debugging (or a cheap LOD-style rig). Untick to enable the tread dials below."), tracksStatic);
                // A MOVING TREAD RUNS ALONG X (2026-12-26, the Sd.Kfz. 251/22: its hull imports along Y, and the rig laid the
                // path round the band's cross-section). The Lab previews the axis check that Generate runs on the mesh.
                if (trackAlongY != null && !TreadsStatic)
                {
                    // the cure stays clickable with no wheel marked: this block sits in the section's greyed-out scope then
                    bool greyed = !GUI.enabled; GUI.enabled = true;
                    bool turnCures = QuarterYawCures(list, out float turnedYaw);
                    string advice = turnCures
                        ? "Use the button below to add 90° to Yaw Z."
                        : "Adjust Orientation so the hull runs along X. Check the Caterpillar markings if the warning persists.";
                    EditorGUILayout.HelpBox("Track '" + trackAlongY + "' appears to run along Y. Moving treads need the hull along X. " +
                        advice + (greyed ? "" : " Enable Static tracks to keep the treads fixed."), MessageType.Warning);
                    if (turnCures)
                    {
                        using var row = new EditorGUILayout.HorizontalScope();
                        GUILayout.Space(EditorGUIUtility.labelWidth);
                        if (GUILayout.Button(new GUIContent("Turn the model 90° (Yaw Z)", "Adds 90 degrees to Orientation > Yaw Z. The Lab predicts this will clear its track warning. " +
                                "The turn is baked into the generated model. The Factory's own Rotation sets the facing in game. " +
                                "If the wheels and tracks then roll backward, negate Spin degrees. If the two tracks come out unequal, try the opposite quarter turn (Orientation's Z +180° button). " +
                                "On a fused model whose fuse left out unseen faces, Generate asks about any turn, as it does for the dial."), GUILayout.Width(200)))
                            modelRot.z = turnedYaw;
                    }
                    GUI.enabled = !greyed;
                }
                using (new EditorGUI.DisabledScope(tracksStatic))
                {
                    treadMode = EditorGUILayout.Popup(new GUIContent("Tread type", "HOW THE TRACK RUNS. Conveyor: the tread since 2026-07 - rigid cells with link bones on the wheel wraps, the straight runs sliding as shuttles, a short loop that restarts onto itself. Rigid links: learned from the T-62 - one complete link of the ground run is copied onto every place of the loop, each copy flat on its own bone, and the clip runs ONE FULL CIRCUIT, so nothing stretches and nothing snaps back (a longer clip, a polygon round each wheel). Tread detail then asks for bones per link, as far as the 126-bone wall allows; Tread speed sets the pace. Switch back any time - the choice is saved in the recipe."), treadMode == 1 ? 1 : 0, TreadModeNames);
                    using (new EditorGUI.DisabledScope(treadMode != 1))
                        treadLinkCount = VehicleLabRules.TreadLinkCount(EditorGUILayout.DelayedIntField(new GUIContent("Links per track (0 = measured)", "LINKS PER TRACK - RIGID LINKS ONLY. 0 = measured: the Lab finds the link length on the track's ground run and cuts by it. Any other number (4 to 126) cuts each track into that many links, whatever it measures.\n\nSet it when:\n- the track is a smooth band with the links only PAINTED on. There is nothing to measure, so Rigid links leave the band on the carriers (it sags under the road wheels mid-loop) and the Generate log says 'no measurable link pitch';\n- the model is not in metres. The measurement reads link lengths of 0.04 to 0.5 units;\n- the measured count is one off, or you want shorter links: more links wrap the wheels more smoothly and cost a bone each.\n\nA link about half as long as the smallest wrap wheel's radius is a good start (a half-track ran well on 49). The rig has a bone limit. If that reduces the requested count, Generate reports the resulting count. On a counted track the template link comes from the middle of the ground run. Tread detail still splits each link into cells. With 'Tracks keep pace with the wheels' unticked, Tread speed counts quarter links, so more links also make a longer clip."), treadLinkCount));
                    using (new EditorGUI.DisabledScope(treadMode != 1))
                        treadFollowWheels = EditorGUILayout.Toggle(new GUIContent("Tracks keep pace with the wheels", "RIGID LINKS ONLY. Ticked: the track runs at the rim speed of its own front or rear wheel, whichever is larger, at the Spin degrees dialed above, so the teeth and the links travel together - for a slower or faster track, change Spin degrees. The whole loop still takes a whole number of spin loops, so the pace is the nearest such step to the rim's (0.3 % off on a T-28 that takes six loops, more on a short track that takes fewer); Generate prints both. At Spin degrees 0 there is no rim travel and Tread speed sets the pace. Unticked: Tread speed below sets the pace, in quarter MOLDED links per spin loop - at most two links a loop, which on a finely linked track is a crawl beside wheels that turn a full round (a T-28, 2026-12-07: 0.4 a loop against a rim travelling 5.2). A recipe saved before this box loads with it unticked and keeps its pace."), treadFollowWheels);
                    using (new EditorGUI.DisabledScope(treadMode == 1 && treadFollowWheels && Mathf.Abs(degrees) > 1e-6f))
                        treadAdvCells = EditorGUILayout.IntSlider(new GUIContent("Tread speed (cells/loop)", "Belt advance per Spin loop, in cells (cell size set by Tread detail below). At detail 4: 4 cells = one full link — the belt matches the big wrap wheels exactly; 3 = slightly slower. Restarts stay invisible at any value (the pattern maps onto the cleat sub-grid). Greyed out under Rigid links with 'Tracks keep pace with the wheels' ticked: the wheels set the pace there."), treadAdvCells, 1, 8);
                    int di = System.Array.IndexOf(TreadDetailValues, treadCellsPerLink); if (di < 0) di = 0;
                    di = EditorGUILayout.Popup(new GUIContent("Tread detail (cells/link)", "THE BONES DIAL: how many rigid tread pieces per molded track link. Above 1 splits links (smoother wheel wraps, more bones); below 1 MERGES links (one bone carries 2 or 4 links — the escape hatch for finely-molded tracks like the Bradley's 0.186 pitch, where even one-per-link is 75 bones a side). Tread speed is in these cells; the pattern still maps at every restart."), di, TreadDetailLabels);
                    treadCellsPerLink = TreadDetailValues[di];
                }
                // road-wheel/roller and rear-idler speeds are AUTOMATIC: rims match the belt's advance
                // (belt-continuity), each snapped to its own spoke-symmetry grid for pop-free loop restarts
                // (both proven manually via dials first, then automated at the user's request)
            }
            }   // end spin-inert DisabledScope
        }
    }

    // VERTICES CONTROL — its own section (2026-09-05 user requests: the reduce dials and the two facing
    // checkboxes lived inside Spin, where they had no business). Everything here reshapes the exported
    // GEOMETRY at Generate: facing fixes (double-sided, winding) + the three source-side reduction tiers.
    void DrawVerticesSection(List<Part> list)
    {
        int nRig = ActiveParts.Count(p => p.role == Role.Rigging), nStr = ActiveParts.Count(p => p.role == Role.Structure), nBod = ActiveParts.Count(p => p.role == Role.Body);
        int nOar = ActiveParts.Count(p => p.role == Role.Oar), nSail = ActiveParts.Count(p => p.role == Role.Sail);
        int nRud = ActiveParts.Count(p => p.role == Role.Rudder);
        int nWhl = ActiveParts.Count(p => IsWheel(p.role));   // the wheel reduce dial reaches the Secondary wheels too
        int nFlp = ActiveParts.Count(p => p.role == Role.Flip);
        int nPre = ActiveParts.Count(p => p.role == Role.Preserve);
        int nDet = ActiveParts.Count(p => p.role == Role.Detail);
        int nShr = ActiveParts.Count(p => p.role == Role.Shroud);
        int nGun = ActiveParts.Count(p => p.role == Role.Gun);
        int nTur = ActiveParts.Count(p => p.role == Role.Turret);
        int nWin = ActiveParts.Count(p => p.role == Role.Window);
        int nRai = ActiveParts.Count(p => p.role == Role.Railing);
        int nCha = ActiveParts.Count(p => p.role == Role.Chain);
        int nDck = ActiveParts.Count(p => p.role == Role.Deck);
        int nSec = ActiveParts.Count(p => p.role == Role.Secondaries);
        int nCat = ActiveParts.Count(p => p.role == Role.Caterpillar);
        int nDef = ActiveParts.Count(p => p.role == Role.Default);
        string facingSummary = (doubleSided ? "double-sided" : null);   // "2-sided" is a group's box now (the tiers below)
        if (keepTexture.Length > 0)
        {
            string kept = keepTexture == VehicleRigArgLine.AllKeepTexture ? "texture kept in place" : "texture kept on " + string.Join(", ", VehicleRigArgLine.KeepTextureGroups.Where(g => KeepsTexture(g.key)).Select(g => g.label));
            facingSummary = facingSummary == null ? kept : facingSummary + " · " + kept;
        }
        if (fixInsideOut) facingSummary = facingSummary == null ? "winding fix" : facingSummary + " · winding fix";
        // Only tiers with parts marked make the header — five always-on entries would drown it.
        string reduceSummary = null;
        var twoSidedGroupsNow = TwoSidedGroupRoles(); bool boxesCount = !FastPath;   // on the fast path the boxes are inert, like the dials
        void Tier(int n, string label, float pct, Role? group = null) { if (n > 0) reduceSummary = (reduceSummary == null ? "" : reduceSummary + " · ") + $"{n} {label} @ {pct:0}%" + (boxesCount && group.HasValue && twoSidedGroupsNow.Contains((int)group.Value) ? " 2-sided" : ""); }
        Tier(nDef, "default", defaultReducePct, Role.Default); Tier(nRig, "rigging", riggingReducePct); Tier(nShr, "shroud", shroudReducePct, Role.Shroud); Tier(nRai, "railing", railingReducePct, Role.Railing); Tier(nCha, "chain", chainReducePct, Role.Chain); Tier(nStr, "structure", structureReducePct, Role.Structure); Tier(nBod, "body", bodyReducePct, Role.Body); Tier(nDck, "deck", deckReducePct, Role.Deck); Tier(nOar, "oar", oarReducePct); Tier(nSail, sailSingleSided && boxesCount ? "sail (not doubled)" : "sail", sailReducePct); Tier(nRud, rudderSingleSided && boxesCount ? "rudder (not doubled)" : "rudder", rudderReducePct); Tier(nWhl, "wheel", wheelReducePct); if (CaterpillarDialApplies) Tier(nCat, "caterpillar", caterpillarReducePct); Tier(nFlp, "flip", flipReducePct); Tier(nPre, "preserve", preserveReducePct); Tier(nDet, "detail", detailReducePct, Role.Detail); Tier(nTur, "turret", turretReducePct, Role.Turret); Tier(nGun, "gun", gunReducePct, Role.Gun); Tier(nSec, "secondaries", secondariesReducePct, Role.Secondaries); Tier(nWin, "window", windowReducePct, Role.Window);
        if (Section(ref foldReduce, "Vertices control — facing & density at the source",
                facingSummary == null && reduceSummary == null ? "geometry exported as authored"
                    : facingSummary == null ? reduceSummary
                    : reduceSummary == null ? facingSummary : facingSummary + " · " + reduceSummary))
        {
            doubleSided = EditorGUILayout.ToggleLeft(new GUIContent("  Double-sided (fix see-through parts)",
                "The game culls backfaces, so single-sided / CAD parts (thin spokes, flat plates) render see-through from the wrong angle. On: the exported Spin GLB gets a reversed, slightly-inset copy of every face, making it genuinely two-sided at the source — the animated bake and both previews then just work. Doubles the triangle count; leave off for already-solid models. Marked Oar and Preserve meshes are never doubled — galley blades are authored as front/back pairs, and doubling them z-shimmers (Sail/Flag/Rudder are double-sided by their ROLE regardless of this switch; a Sail or Rudder row whose 2-sided box is unticked is left as authored by this switch too)."), doubleSided);
            int flipAffected = list.Count(x => x.flip > 0 && !FixSkips(x.role));
            bool flipProbed = list.Any(x => x.flip >= 0);
            fixInsideOut = EditorGUILayout.ToggleLeft(new GUIContent(
                "  Fix inside-out faces" + (flipProbed ? $"   (⟲ would flip {flipAffected} part(s) — marked in the list)" : "   (re-Probe to see which parts it would flip)"),
                "For a source whose winding ships partly INVERTED — you see through the near hull wall from outside while the far wall's interior renders. On: islands that provably face the hull's interior (inverted side planking) are REVERSED at export — no extra triangles; everything else keeps the artist's winding, as do marked Sail, Oar, Rudder and Preserve meshes. A Flip-marked part composes with this as an XOR (per island): where this fix flips, the Flip mark cancels it back. Sails are a ROLE (dropdown): mark the canvas instead of relying on any detection — marked sails are double-sided (the Sail row's 2-sided box, ticked unless you untick it) and hide at idle. " +
                "The ⟲ row marks show each part the fix WOULD reverse, on or off — computed at Probe with the same island scoring, against the whole model's axis (Generate re-judges each merged role mesh against its own axis). The probe judges in the Orientation dialed AT PROBE TIME (it is passed along and applied to the classification math), so after changing Orientation, re-Probe and the verdicts follow."), fixInsideOut);
            EditorGUILayout.LabelField("  Reduction cuts marked parts at Generate (seams welded, then collapse; Rigging: dissolve + collapse) — the previews and the bake all see the slim mesh. The Generate log prints each part's real before/after.", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(new GUIContent("  Keep the texture in place, per group (the texture box after a dial)", KeepTextureTip), GUILayout.MinWidth(200f));
                if (GUILayout.Button(new GUIContent("All", "Tick every group's texture box but the four rope groups' (Rigging, Shroud, Railing, Chain): tick those by hand where they help."), EditorStyles.miniButtonLeft, GUILayout.Width(44f))) keepTexture = VehicleRigArgLine.KeepTextureOf(VehicleRigArgLine.AllKeepTexture + "," + keepTexture);
                if (GUILayout.Button(new GUIContent("None", "Untick every group's texture box."), EditorStyles.miniButtonRight, GUILayout.Width(44f))) keepTexture = "";
            }
            EditorGUILayout.LabelField("  A NEGATIVE dial adds vertices instead and rounds the part (a dome of flat panels, a faceted funnel): -50 = up to 50 % more, -100 at most. Rigging, Shroud, Railing and Chain only reduce: left of 0 they stay at 0.", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("  2-sided (the box after a dial): the group's parts keep their role and dial, and every face whose BACK can be seen gets a copy facing the other way. A group without the box shows it greyed: hover it for the reason.", EditorStyles.miniLabel);
            EditorGUILayout.LabelField("  On the Sail and Rudder rows the box is the role's own doubling of EVERY face, ticked as it always was: untick it for a sail or rudder the source already models with both sides, and it ships without the extra layer.", EditorStyles.miniLabel);
            // THE FIX AND A TWO-SIDED PART (review of PR 336, measured 2026-12-03). The fix judges every joined mesh about an axis
            // taken from that mesh's own vertices, and a two-sided part is a mesh of its own: what is left of its bone's mesh
            // has another axis, so the fix winds some of ITS faces differently. With the Body and Default boxes checked: 37 of
            // 9,963 triangles of the Khelandion's remaining hull mesh, 594 of 67,858 of the Espana's. (A Two-sided, Rudder,
            // Preserve or Flip part always did the same; a box does it for a whole group.)
            if (fixInsideOut && TwoSidedParts(list).Any())
                EditorGUILayout.HelpBox("Fix inside-out faces is on and " + TwoSidedParts(list).Count() + " part(s) are two-sided. The fix judges each joined mesh about its own axis, and a " +
                    "two-sided part leaves its bone's mesh: the fix can then turn faces of the OTHER parts that it left alone before, or leave ones it turned " +
                    "(the list's marks do not show this: they are judged about the whole model). Look the model over after Generate; mark a part Flip where a face turned.", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nDef == 0))
            {
                defaultReducePct = EditorGUILayout.Slider(WeldDial("Default reduce (%)",
                    "The CATCH-ALL tier (2026-09-19): every part still marked Default — nothing chosen for it — " +
                    "cut by this one dial at Generate, exactly as Body parts are (seams welded, then collapse; no " +
                    "exemptions). A model whose thousand small fittings are all undecided slims in one move, " +
                    "without marking each one. Marking a part anything else takes it out of this tier. Every part is " +
                    "cut on its own, so a model with thousands of undecided shards spends real time in Blender here — " +
                    "watch the Generate log. 0 = untouched."),
                    defaultReducePct, ReduceDialMin, 95f);
                defaultTwoSided = TwoSidedBox(defaultTwoSided, "Default");
                KeepTextureBox("default");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nRig == 0))
            {
                riggingReducePct = RopeDial(new GUIContent("Rigging reduce (%)",
                    "Percentage of vertices REMOVED from Rigging-marked parts at Generate (dissolve + collapse on the raw mesh — ropes thin to lines, at the " +
                    "source — every preview and the bake see the slim mesh). Rope/line geometry is dense but barely " +
                    "visible at game distance; mark it Rigging in the dropdown and dial how hard to cut. 0 = untouched."),
                    riggingReducePct);
                NoTwoSidedBox(false, "Rigging has no 2-sided box: beside marked sails it rides the Sail bone, where the canvas rule would double every face of a 2-sided part. Mark a single part Two-sided instead.");
                KeepTextureBox("rigging");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nShr == 0))
            {
                shroudReducePct = RopeDial(new GUIContent("Shroud reduce (%)",
                    "The STANDING rigging's own dial — shrouds, stays, ratlines. Cut like Rigging (dissolve + collapse on the " +
                    "raw mesh, no weld unless its texture box is ticked: ropes thin to lines) but separately, because ratlines are the densest geometry on a " +
                    "sailing ship and usually want a harder cut than the running rigging. Shroud parts never ride the Sail " +
                    "bone: they hold the mast up and stay standing while the canvas gathers. 0 = untouched."),
                    shroudReducePct);
                shroudTwoSided = TwoSidedBox(shroudTwoSided, "Shroud");
                KeepTextureBox("shroud");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nRai == 0))
            {
                railingReducePct = RopeDial(new GUIContent("Railing reduce (%)",
                    "The Railing parts' own dial - deck railings, stanchions, guard wires, ladders. Hundreds of thin posts " +
                    "and lines that read as a faint line at game distance. Cut like Rigging and Shroud (dissolve + collapse on " +
                    "the raw mesh, no weld unless its texture box is ticked: posts thin to lines) but separately, so the railings can take a harder cut than " +
                    "the structure they stand on. Mark parts Railing in the dropdown (or press A). 0 = untouched."),
                    railingReducePct);
                railingTwoSided = TwoSidedBox(railingTwoSided, "Railing");
                KeepTextureBox("railing");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nCha == 0))
            {
                chainReducePct = RopeDial(new GUIContent("Chain reduce (%)",
                    "The Chain parts' own dial - anchor chains and chain cables. Links by the hundred, each a tiny closed " +
                    "ring, that read as one thin line at game distance. Cut like Rigging, Shroud and Railing (dissolve + " +
                    "collapse on the raw mesh, no weld unless its texture box is ticked) but separately, so the chains can take a harder cut than the " +
                    "railings beside them. Mark parts Chain in the dropdown (or press N). 0 = untouched."),
                    chainReducePct);
                chainTwoSided = TwoSidedBox(chainTwoSided, "Chain");
                KeepTextureBox("chain");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nTur == 0))
            {
                turretReducePct = EditorGUILayout.Slider(WeldDial("Turret reduce (%)",
                    "The Turret parts' own reduction tier (everything on the Turret bone). A ripped turret carries hatches, " +
                    "periscopes, bolts and vision blocks modelled for a close-up. Seams welded within each material, then " +
                    "collapse, at Generate (the dial counts welded vertices), before the Turret bone is measured, so its " +
                    "pivot comes from the reduced mesh. 0 = untouched."),
                    turretReducePct, ReduceDialMin, 95f);
                turretTwoSided = TwoSidedBox(turretTwoSided, "Turret");
                KeepTextureBox("turrets");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nGun == 0))
            {
                gunReducePct = EditorGUILayout.Slider(WeldDial("Gun reduce (%)",
                    "The Gun parts' own reduction tier (the barrel assembly on the Gun bone). CAD barrels, breeches and " +
                    "muzzle brakes are turned from dense rings for what reads as a tube at game distance. Seams welded " +
                    "within each material, then collapse, at Generate (the dial counts welded vertices), before the Gun " +
                    "bone is measured, so the recoil and the muzzle tip still come from the reduced tube. 0 = untouched."),
                    gunReducePct, ReduceDialMin, 95f);
                gunTwoSided = TwoSidedBox(gunTwoSided, "Gun");
                KeepTextureBox("guns");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nSec == 0))
            {
                secondariesReducePct = EditorGUILayout.Slider(WeldDial("Secondaries reduce (%)",
                    "The Secondaries parts' own dial - the secondary armament: casemate guns, small mounts and their shields, " +
                    "dense solid geometry that reads as a few shapes at game distance. Cut like Turret and Gun (weld within " +
                    "each material, then the collapse) but separately, so the small guns can take a harder cut than the main " +
                    "battery. The parts stay rigid with the hull: no bone of their own. Mark parts Secondaries in the " +
                    "dropdown (or press Y). 0 = untouched."),
                    secondariesReducePct, ReduceDialMin, 95f);
                secondariesTwoSided = TwoSidedBox(secondariesTwoSided, "Secondaries");
                KeepTextureBox("secondaries");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nWin == 0))
            {
                windowReducePct = EditorGUILayout.Slider(WeldDial("Window reduce (%)",
                    "The Window parts' own reduction tier: glazing - portholes, bridge windows, windshields, skylights. Panes " +
                    "are often modelled as dense curved or bevelled sheets that read as a flat glint at game distance. Seams " +
                    "welded within each material, then collapse, at Generate (the dial counts welded vertices). 0 = untouched."),
                    windowReducePct, ReduceDialMin, 95f);
                windowTwoSided = TwoSidedBox(windowTwoSided, "Window");
                KeepTextureBox("window");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nStr == 0))
            {
                structureReducePct = EditorGUILayout.Slider(WeldDial("Structure reduce (%)",
                    "The SECOND reduction tier: small-but-dense DETAIL geometry (railings, a carved bow figure) that " +
                    "is more visible than rigging, so it usually takes a gentler cut. Mark parts Structure in the " +
                    "dropdown; seams welded, then collapse, at Generate (the dial counts welded vertices), separate dial. 0 = untouched."),
                    structureReducePct, ReduceDialMin, 95f);
                structureTwoSided = TwoSidedBox(structureTwoSided, "Structure");
                KeepTextureBox("structure");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nBod == 0))
            {
                bodyReducePct = EditorGUILayout.Slider(WeldDial("Body reduce (%)",
                    "The THIRD reduction tier: parts explicitly marked Body. Default 0 = untouched — the hull is the " +
                    "model's face, and the Factory's global 'Reduce to ~tris' is usually the smarter place to slim " +
                    "it. Use this only when the reviewed body geometry is itself needlessly dense at the source."),
                    bodyReducePct, ReduceDialMin, 95f);
                bodyTwoSided = TwoSidedBox(bodyTwoSided, "Body");
                KeepTextureBox("bodies");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nDck == 0))
            {
                deckReducePct = EditorGUILayout.Slider(WeldDial("Deck reduce (%)",
                    "The Deck parts' own dial - the decks: a few large flat faces the eye reads at once. Cut like Body " +
                    "(weld within each material, then the collapse) but separately, so a deck can keep its big faces while " +
                    "the hull and fittings take a harder cut (2026-11-27, the Saleg's Revenge: at Body 65 % its deck lost a " +
                    "wedge once the fuse had left out its hidden faces). Mark parts Deck in the dropdown (or press K). 0 = untouched."),
                    deckReducePct, ReduceDialMin, 95f);
                deckTwoSided = TwoSidedBox(deckTwoSided, "Deck");
                KeepTextureBox("deck");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nOar == 0))
            {
                oarReducePct = EditorGUILayout.Slider(WeldDial("Oar reduce (%)",
                    "Cuts the Oar-marked meshes themselves (a galley's merged oar meshes can be very dense). " +
                    "Runs BEFORE the per-oar clustering and skinning, so the bones and weights land on the slim " +
                    "mesh; separate oars stay separate. Keep it gentle — the blades are thin sheets and over-" +
                    "cutting shows at the waterline. 0 = untouched."),
                    oarReducePct, ReduceDialMin, 95f);
                NoTwoSidedBox(false, "Oars are never doubled: blades are authored as front/back pairs.");
                KeepTextureBox("oars");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nSail == 0))
            {
                sailReducePct = EditorGUILayout.Slider(WeldDial("Sail reduce (%)",
                    "Cuts the Sail-marked canvas at the source. Worth a look because sails are exported DOUBLE-" +
                    "sided — every vertex kept here ships twice (with the 2-sided box at the end of this row ticked) — " +
                    "but the canvas curvature is the sail's whole shape, so cut gently. 0 = untouched."),
                    sailReducePct, ReduceDialMin, 95f);
                sailSingleSided = !RoleDoubledBox(!sailSingleSided, "Sail",
                    "the Sail role doubles every face of the canvas - a copy facing the other way, set a hair inside -, so a one-sheet sail shows from both tacks.",
                    "the canvas is not doubled.");
                KeepTextureBox("sails");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nRud == 0))
            {
                rudderReducePct = EditorGUILayout.Slider(WeldDial("Rudder reduce (%)",
                    "Cuts the Rudder-marked parts at the source. Rudders are exported DOUBLE-sided — every kept " +
                    "vertex ships twice (with the 2-sided box at the end of this row ticked) — so a dense rudder pays " +
                    "double; the cut runs before the doubling. " +
                    "0 = untouched."),
                    rudderReducePct, ReduceDialMin, 95f);
                rudderSingleSided = !RoleDoubledBox(!rudderSingleSided, "Rudder",
                    "the Rudder role doubles every face - a copy facing the other way, set a hair inside -, so a rudder blade of one sheet, or one wound inside-out on a side, shows from both sides.",
                    "the rudder is not doubled.");
                KeepTextureBox("rudders");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nWhl == 0))
            {
                wheelReducePct = EditorGUILayout.Slider(WeldDial("Wheel reduce (%)",
                    "Cuts the Wheel-marked parts at the source. CAD-style rims — bolted flanges, individual " +
                    "spokes — carry far more vertices than a spinning disc ever shows at game distance. Runs " +
                    "before the wheel clustering and axle inference, which read the slim mesh. Each part keeps " +
                    "at least 8 verts, so triangle-soup wheels (hundreds of tiny shards) cut less than the dial " +
                    "asks — the log prints the real total. 0 = untouched."),
                    wheelReducePct, ReduceDialMin, 95f);
                NoTwoSidedBox(false, "Wheel has no 2-sided box: the spoke snap looks a wheel up as one mesh by its bone, and a 2-sided part ships as a mesh of its own. See-through spokes: the Double-sided switch above.");
                KeepTextureBox("wheels");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nCat == 0 || !CaterpillarDialApplies))
            {
                // drawn on the weld tiers' track, so its 0 sits where every dial's does; left of 0 the value stays 0
                caterpillarReducePct = Mathf.Max(0f, EditorGUILayout.Slider(new GUIContent("Caterpillar reduce (%)",
                    "Cuts the Caterpillar-marked tracks at the source. What it cuts depends on how the track runs (Spin section):\n\n" +
                    "RIGID LINKS - every link of the loop is a copy of ONE template link, so the dial cuts that link (laid flat: " +
                    "seams welded, then collapse) before it is copied. Every link stays identical, and the link count, the belt's " +
                    "path and its speed do not change - only the link's own shape. The dial's target for a link never goes below 8 vertices.\n\n" +
                    "STATIC TRACKS (the box, or Spin switched off) - the tracks are hull geometry: cut like Wheel or Body parts.\n\n" +
                    "CONVEYOR - not applied, and this row is greyed: the conveyor re-cuts its band to short edges so it can bend, " +
                    "which would undo the dial. Pick Rigid links (Tread type) or Static tracks.\n\n" +
                    "Tracks are often the densest part of a tank: the Generate log prints each link's real before/after, and " +
                    "Verify counts the whole tread after a Generate. This dial only reduces: left of 0 it stays at 0. 0 = untouched."),
                    CaterpillarPct, ReduceDialMin, 95f));
                NoTwoSidedBox(false, "Caterpillar has no 2-sided box: the tread rig rebuilds the track and skins it link by link, and a 2-sided part ships as a mesh of its own. See-through tracks: the Double-sided switch above.");
                KeepTextureBox("tracks");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nFlp == 0))
            {
                flipReducePct = EditorGUILayout.Slider(WeldDial("Flip reduce (%)",
                    "Cuts the Flip-marked parts at the source. Flip = winding reversed ONCE at export, on top " +
                    "of the inside-out fix: a part the fix flips wrongly (a deck, a stern overhang) lands back " +
                    "on its authored winding; with the fix off it corrects a part authored inside-out. " +
                    "0 = untouched."),
                    flipReducePct, ReduceDialMin, 95f);
                NoTwoSidedBox(false, "Flip has no 2-sided box: the role is one reversal of the winding, and a 2-sided part is never reversed.");
                KeepTextureBox("flip");
            }
            // Detail before Preserve (user 2026-09-19): Preserve is the exception, and an exception reads last.
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nDet == 0))
            {
                detailReducePct = EditorGUILayout.Slider(WeldDial("Detail reduce (%)",
                    "Cuts the Detail-marked parts at the source — a plain reduction tier of its own, for " +
                    "ornament/trim geometry that wants a dial between Structure and Body. No exemptions: the " +
                    "winding fix and doubling treat Detail like Body. 0 = untouched."),
                    detailReducePct, ReduceDialMin, 95f);
                detailTwoSided = TwoSidedBox(detailTwoSided, "Detail");
                KeepTextureBox("detail");
            }
            using (new EditorGUILayout.HorizontalScope())
            using (new EditorGUI.DisabledScope(nPre == 0))
            {
                preserveReducePct = EditorGUILayout.Slider(WeldDial("Preserve reduce (%)",
                    "Cuts the Preserve-marked parts at the source. 0 (the default) keeps Preserve's promise — " +
                    "byte-identical geometry. A non-zero dial opts reduction in; every OTHER exemption (no " +
                    "winding fix, no doubling) always holds."),
                    preserveReducePct, ReduceDialMin, 95f);
                NoTwoSidedBox(false, "Preserve has no 2-sided box: the role promises no doubling.");
                KeepTextureBox("preserve");
            }
        }
    }

    // DEPLOY (2 lines written 2026-12-29): the trails, then the sails' furl, the banners' box and the flag's fold, each
    // under a note of its own inside; last, what to assign for the trails. The note under this line is the trails'.
    // TRAILS — a split-trail gun's DEPLOY. The arms marked Trail get a bone hinged at their body end and a
    // separate "Deploy" action that swings them open, mirrored per side; `Spin` keeps the wheels rolling
    // with the arms at their folded rest. Assign in the Lab as: Idle/reference `Deploy`, Idle stance
    // `Deploy[N..N]`, Movement `Spin`, After-move `Deploy`, Pre-move `Deploy[N..0]`.
    void DrawDeploySection()
    {
        int deploySails = ActiveParts.Count(p => p.role == Role.Sail);
        int deployBanners = FastPath ? 0 : ActiveParts.Count(p => p.role == Role.Banner);   // the fast path builds no Banner bone: no box to offer there
        if (Section(ref foldTrails, "Deploy — trails opening, sails furling",
                (ActiveParts.Count(p => p.role == Role.Trail) == 0 && deploySails == 0 && deployBanners == 0) ? "no trails or sails marked"
                    : string.Join(" · ", new[] {
                        ActiveParts.Count(p => p.role == Role.Trail) > 0 ? $"{ActiveParts.Count(p => p.role == Role.Trail)} trail(s) · {trailSpreadDeg:0.#}° over {trailFrames} frames" : null,
                        gunDeployElev != 0f ? $"gun +{gunDeployElev:0.#}°" : null,
                        deploySails > 0 ? (sailFoldIdle ? $"sail curls {sailFoldAngleDeg:0.#}° over {Mathf.Max(1, sailFoldFrames)} frames" : "sail hides at idle") : null,
                        deployBanners > 0 ? (bannerHide ? "banners hide while moving" : "banners always shown") : null,
                      }.Where(s => s != null))))
        {
            using (new EditorGUI.DisabledScope(ActiveParts.Count(p => p.role == Role.Trail) == 0))
            {
                trailSpreadDeg = EditorGUILayout.Slider(new GUIContent("Spread (deg)",
                    "How far each trail swings OUT from its towing position when the gun deploys — mirrored per " +
                    "side, hinged at the arm's body end and rotated about the vertical. The M114's trails open " +
                    "to roughly 35–45°. 0 = no deploy motion."), trailSpreadDeg, 0f, 90f);
                trailFrames = EditorGUILayout.IntSlider(new GUIContent("Deploy frames",
                    "Length of the 'Deploy' clip in frames. " + FrameTiming), trailFrames, 2, 60);
            }
            // SAIL FURL (2026-09-09, user: "like the deployment mechanic ... move it to deploy section"):
            // the canvas is the naval deploy — its Furl clip is held as the idle stance and, with frames,
            // PLAYED by Pre-move/After-move exactly like the trails' Deploy.
            if (deploySails > 0)
            {
                EditorGUILayout.HelpBox(sailFoldIdle
                    ? "Sails marked, FOLD mode: the 'Furl' clip CURLS the canvas up to the yard over " +
                      $"{Mathf.Max(1, sailFoldFrames)} frame(s) (a hand-close roll on generated fold bones — the sail stays visible, " +
                      "like the vanilla ships'). Assign after baking: Idle/reference = Spin[0..0] (defines the rest — never put Furl " +
                      $"here) · Idle stance (override) = Furl[{Mathf.Max(1, sailFoldFrames)}..{Mathf.Max(1, sailFoldFrames)}] (sails folded) · Movement = Spin (sails up) · " +
                      $"Pre-move = Furl[{Mathf.Max(1, sailFoldFrames)}..0] and After-move = Furl[0..{Mathf.Max(1, sailFoldFrames)}] to PLAY the gather (leave both " +
                      "EMPTY for a one-tick swap). Keep bone translations can stay OFF: the stance is pure rotation."
                    : "Sails marked: the rig authors a separate 'Furl' clip whose frame 1 FLIPS the canvas below the keel " +
                      "(rotation-only, the Deploy-proven stance mechanism) — a STANCE, never an animation to play. Assign after baking: " +
                      "Idle/reference = Spin[0..0] (defines the rest — never put Furl here, or the bind adopts the struck pose) · " +
                      "Idle stance (override) = Furl[1..1] (no sails) · Movement = Spin (sails up) · After-move and Pre-move EMPTY — " +
                      "the state change swaps the pose in one tick. Keep bone translations can stay OFF: the stance is pure rotation.",
                    MessageType.None);
                sailFoldIdle = EditorGUILayout.ToggleLeft(new GUIContent("  Fold sail at idle (instead of hiding)",
                    "On: the idle stance gathers the canvas into a visible bundle at the yard — the vanilla ships' " +
                    "brailed-up look, the underside folding up to the beam — via a Sail→SailF1..F3 fold chain, pure rotation keys. Rigging keeps " +
                    "standing (it rides the root Sail bone). Off (default): the canvas flips below the keel and " +
                    "disappears at idle, as before. Regenerate + rebake to apply. Not available on the source-" +
                    "skeleton fast path (the fold needs generated bones and band skinning)."), sailFoldIdle);
                using (new EditorGUI.DisabledScope(!sailFoldIdle))
                {
                    sailFoldFrames = EditorGUILayout.IntSlider(new GUIContent("  Fold frames",
                        "Frames the Furl clip spends gathering the canvas. Assign Pre-move = Furl[N..0] and " +
                        "After-move = Furl[0..N] in the Animation Lab and the game PLAYS the fold/unfold at " +
                        "stop/start (the split-trail Deploy pattern); with those empty the pose still swaps in " +
                        "one tick regardless of this number."), Mathf.Max(1, sailFoldFrames), 1, 60);
                    sailFoldAngleDeg = EditorGUILayout.Slider(new GUIContent("  Curl (° total)",
                        "TOTAL degrees the canvas rolls through, split over the three fold joints — all bending " +
                        "the same way, like fingers closing onto a palm. 270 (default) = 90 per joint, the " +
                        "canvas's foot lands at the beam in a C-shaped roll; less = a looser, more open curl; " +
                        "360 wraps a full turn."), sailFoldAngleDeg, 90f, 360f);
                    sailFoldReverse = EditorGUILayout.ToggleLeft(new GUIContent("  Reverse curl direction",
                        "Mirrors the roll to the other side of the sail plane. Which way is 'backwards' depends " +
                        "on the source model's facing, so it can't be auto-derived — if the curl tucks toward the " +
                        "bow (or through the mast), tick this."), sailFoldReverse);
                    sailFoldSag = EditorGUILayout.Slider(new GUIContent("  Sag (gravity)",
                        "Drapes the folded roll: gravity pulls every cloth segment toward hanging vertical, " +
                        "squashing the roll's horizontal spread while the curl shape survives. 0 = the free " +
                        "zero-g curl; 0.5 ≈ half the horizontal width; 1 = hangs flat. The hand-close motion " +
                        "is unchanged."), sailFoldSag, 0f, 1f);
                }
            }
            // BANNERS — shown or hidden while moving (2026-12-26, user: "a checkbox ... that will explicitly hide the
            // banner while moving, meaning by default it will always show at the same location"). Drawn before the
            // flag block: ticked, the banners are flag parts in everything that block says and dials.
            if (deployBanners > 0)
            {
                bannerHide = EditorGUILayout.ToggleLeft(new GUIContent("  Hide banners while moving",
                    "Off (default): a part marked Banner is always shown, in the same place on the model - at idle and " +
                    "while moving. It rides the hull: no clip moves it on its own, and it takes no part in the flags' strike or fold. " +
                    "On: banners move as the flags do - struck below the keel while moving, or folded with them in " +
                    "Fold mode. That is the rig's motion: it shows in the preview here and in an ANIMATED bake. A static bake " +
                    "drops the rig and shows the banner all the time, with the box in either state. Regenerate + rebake to apply."), bannerHide);
                if (!bannerHide)
                    EditorGUILayout.HelpBox("Banners marked: always shown, in the same place on the model, at idle and while moving. " +
                        "They need no clip of their own and none assigned for them.", MessageType.None);
                else   // the box acts on the rig: say where that is seen, so a static bake's banner is no surprise
                    EditorGUILayout.HelpBox("Banners hide with the flags while moving: in the preview here and in an animated bake. " +
                        "A static bake drops the rig, so there the banner is always shown.", MessageType.None);
            }
            // FLAG FOLD — the land-unit deploy: a Flag-marked tripod/stand folds at its TOP hinge instead
            // of the naval below-keel strike, and the fold PLAYS (2026-09-16, the TOW tripod).
            // Asked of what RIDES the Flag bone: the flags, and the banners only under the box above.
            int deployFlags = ActiveParts.Count(p => RidesFlagBone(p.role));
            string flagNoun = ActiveParts.Any(p => p.role == Role.Flag) ? "Flags" : "Hidden banners";   // banners alone under the box: say whose motion this is
            if (deployFlags > 0)
            {
                EditorGUILayout.HelpBox(flagFoldOn
                    ? flagNoun + " marked, FOLD mode: the 'Furl' clip FOLDS them " +
                      $"{flagFoldDeg:0.#}° at their TOP hinge over {flagFoldFrames} frame(s) — deployed at idle" +
                      (Mathf.Abs(flagFoldDeg) < 0.01f ? " AND while moving (angle 0 = no fold, never struck)" : ", tucked while moving") +
                      ". Assign after baking (or press Auto-detect): Idle/reference = Furl[0..0] (the DEPLOYED frame — " +
                      "never Spin[0..0]: Spin holds the folded pose on every frame, and a folded reference bakes into " +
                      $"the rest skeleton and the bake's grounding lifts the model into the sky) · Movement = Spin · Pre-move = Furl[0..{flagFoldFrames}] " +
                      $"(folds before moving — the unit WAITS for it) · After-move = Furl[{flagFoldFrames}..0] (redeploys on arrival)."
                    : flagNoun + " marked: they fly at idle and are struck below the keel while moving (an instant stance " +
                      "swap — the naval default). For a tripod/stand, tick Fold mode below: the part then folds at its " +
                      "TOP hinge by the dialed angle — or stays deployed at angle 0 — instead of mirroring under the model.", MessageType.None);
                flagFoldOn = EditorGUILayout.ToggleLeft(new GUIContent("  Fold mode (instead of the naval strike)",
                    "On: flag parts hinge at the TOP of their geometry and fold by the angle below while moving — " +
                    "angle 0 means they simply STAY DEPLOYED (never struck). Off: the naval default — flags " +
                    "mirrored below the keel while moving. Regenerate + rebake to apply."), flagFoldOn);
                using (new EditorGUI.DisabledScope(!flagFoldOn))
                {
                    flagFoldDeg = EditorGUILayout.Slider(new GUIContent("  Flag fold (°)",
                        "How far the flag parts fold about their TOP hinge while the unit moves. 0 = stay deployed; " +
                        "~100 tucks a tripod against its mount; negative folds the other way."), flagFoldDeg, -175f, 175f);
                }
                using (new EditorGUI.DisabledScope(!flagFoldOn || Mathf.Abs(flagFoldDeg) < 0.01f))
                    flagFoldFrames = EditorGUILayout.IntSlider(new GUIContent("  Flag fold frames",
                        "Frames the fold takes. Assign Pre-move = Furl[0..N] and After-move = Furl[N..0] and " +
                        "the game plays the fold at move start/stop, waiting for it like the howitzer's trails. " + FrameTiming),
                        Mathf.Max(1, flagFoldFrames), 1, 60);
            }
            using (new EditorGUI.DisabledScope(ActiveParts.Count(p => p.role == Role.Trail) == 0))
            {
                EditorGUILayout.HelpBox("Assign after baking: Idle/reference = Deploy · Idle stance = Deploy[" +
                    trailFrames + ".." + trailFrames + "] · Movement = Spin · After-move = Deploy · Pre-move = Deploy[" +
                    trailFrames + "..0]", MessageType.None);
            }
        }
    }

    // GUN — pivot, deploy raise, recoil (2026-09-26, user: "I cannot set this value, why is it in deploy anyway?"):
    // the gun's own section. The pivot used to sit inside Deploy, greyed out until a gun role was marked; it is a
    // recipe value that the Animation Lab's pivot preview now names, so it is always editable here, and the note
    // below says when it takes effect. The deploy raise still rides the Deploy clip (it says so).
    void DrawGunSection()
    {
        int nGunParts = ActiveParts.Count(p => p.role == Role.Gun || p.role == Role.Muzzle || p.role == Role.Cradle);
        if (Section(ref foldGun, "Gun — pivot, deploy raise & recoil",
                nGunParts == 0 ? "no gun parts marked"
                    : string.Join(" · ", new[] {
                        $"pivot {gunPivot:0.00}",
                        gunDeployElev != 0f ? $"raise +{gunDeployElev:0.#}° on deploy" : null,
                        recoilDist > 0f ? $"recoil {recoilDist:0.##} of tube" : null,
                        rollBack > 0f ? $"rolls back {rollBack:0.##} of tube" : null }.Where(x => x != null))))
        {
            // THE PIVOT: the Gun bone's origin, and so where the runtime elevation turns (Animation Lab > Gun elevation
            // rotates the bone about ITS OWN ORIGIN). Always editable: the Animation Lab's Pivot slider previews the
            // effect on the baked model and names the value to dial here; Generate places the bone, Bake ships it.
            gunPivot = EditorGUILayout.Slider(new GUIContent("Gun pivot (breech→muzzle)",
                "Where the Gun bone sits along the gun assembly — and therefore where the barrel ELEVATES " +
                "from, measured along the TUBE: 0 = the breech end, 1 = the muzzle, 0.5 = halfway along it. " +
                "(Until 2026-09-26 exactly 0.5 meant something else — the whole assembly's bounding-box centre, " +
                "cradle included — so a gun left at the default moves slightly the next time it is generated.) " +
                "A real gun pivots at " +
                "its trunnions: ~0.4 on the M114. Too far forward and the breech swings down through the " +
                "carriage when the gun elevates."), gunPivot, 0f, 1f);
            if (nGunParts == 0)
                EditorGUILayout.HelpBox("No Gun, Muzzle or Cradle part is marked yet — the value is kept in the recipe and " +
                "places the Gun bone as soon as one is. Mark the barrel Gun (G) in the parts list above.", MessageType.None);
            else
                EditorGUILayout.HelpBox("Takes effect at Generate (the bone is placed there), then Bake in the Animation Lab. " +
                "To find the value: Animation Lab > Pivot (breech→muzzle, preview) turns the baked model about any point and names it.", MessageType.None);
            gunDeployElev = EditorGUILayout.Slider(new GUIContent("Gun raise on deploy (deg)",
                "Degrees the gun elevates ACROSS the Deploy clip — same frames as the trail spread, because " +
                "a towed gun travels clamped level over its closed trails and only comes up once they are " +
                "planted. Every use the state machine makes of Deploy carries it: unfold raises, the " +
                "reversed clip lowers it back onto the travel lock before the unit rolls, the held last " +
                "frame keeps it up. Composes with the Animation Lab's runtime 'Gun elevation — max', which " +
                "writes a separate channel — dial that one against this raised base, not against level. " +
                "0 = leave the gun level. Needs trails: the Deploy clip is what carries it."),
                gunDeployElev, 0f, 45f);
            if (gunDeployElev != 0f && ActiveParts.Count(p => p.role == Role.Trail) == 0)
                EditorGUILayout.HelpBox("No trails marked — there is no Deploy clip to carry the raise, so " +
                    "this is doing nothing. Mark the trail arms (T) first.", MessageType.Warning);
            // MUZZLE marking is optional, so say what it is FOR rather than leaving the role a mystery in
            // the dropdown — and say plainly that it is not a bone, which is the thing to get wrong.
            // The three gun roles all weld to the ONE Gun bone, so the dropdown alone cannot explain why they
            // are separate. Say what each one is FOR — the differences only appear in the span and, later,
            // in recoil.
            int nM = ActiveParts.Count(p => p.role == Role.Muzzle), nC = ActiveParts.Count(p => p.role == Role.Cradle);
            EditorGUILayout.HelpBox(
                "Gun · Cradle · Muzzle all weld to the one Gun bone — they elevate together about the " +
                "trunnions. They differ in what else they mean:\n" +
                "• Gun — the tube itself. Defines the breech→muzzle span the pivot above slides along, and " +
                "it is the part that will KICK BACK when recoil is authored.\n" +
                "• Cradle — the frame that holds the tube (trunnions, recoil cylinders, the trough it slides " +
                "in). Kept OUT of the span, because a cradle stops well short of the muzzle and would " +
                "otherwise shrink it. It is what STAYS while the barrel recoils.\n" +
                "• Muzzle — a separately-modelled brake or flash hider. Pins the tip exactly instead of " +
                "guessing at the gun bbox's far extreme, and the run reports the measured fire origin for " +
                "the Animation Lab's Muzzle offset. Skip it if the brake is modelled INTO the barrel mesh."
                + (nM + nC > 0 ? $"\n\nMarked: {nC} cradle, {nM} muzzle." : ""), MessageType.None);

            // RECOIL — the one motion that needs Gun and Cradle on SEPARATE bones, so it lives with them.
            recoilDist = EditorGUILayout.Slider(new GUIContent("Recoil (fraction of tube)",
                "How far the tube kicks back when the gun fires, as a fraction of its OWN length — so the " +
                "dial means the same thing on any model at any scale. 0 = off, and off means no Barrel bone " +
                "is created at all, so a gun that never recoils costs nothing.\n\n" +
                "AN ELEVATED GUN WANTS LESS. Sliding back down a raised bore drives the breech DOWN as well " +
                "as back, so the stroke a level gun can afford will bury the breech in the ground at 45°. " +
                "Real howitzers solve this with variable recoil — a shorter stroke the higher they elevate. " +
                "The ~0.3 quoted for an M114 is its LOW-elevation stroke; on the 45° M114 rig, 0.15 is " +
                "about the ceiling. The run measures the actual clearance and warns you.\n\n" +
                "This is the only motion that needs the tube and the cradle on SEPARATE bones — mark them " +
                "Gun and Cradle above, or the whole assembly slides together."), recoilDist, 0f, 0.6f);
            using (new EditorGUI.DisabledScope(recoilDist <= 0f && rollBack <= 0f))
                recoilLead = EditorGUILayout.IntSlider(new GUIContent("Recoil lead-in (frames)",
                    "Frames the gun holds STILL at the start of the Recoil clip, before the kick. The engine " +
                    "starts the attack clip on its own strike clock — an estimate that can fire while the gun " +
                    "is still slewing onto the target — and the front of this clip is the one part of that " +
                    "timing under our control. Raise it until the kick visibly lands AFTER the turn. " +
                    "0 = kick immediately. " + FrameTiming), recoilLead, 0, 96);
            using (new EditorGUI.DisabledScope(recoilDist <= 0f))
                recoilFrames = EditorGUILayout.IntSlider(new GUIContent("Recoil frames",
                    "Length of the 'Recoil' clip in frames. The kick takes the first ~15% and the ride " +
                    "forward gets the rest — that asymmetry is what reads as a shot, so it is derived " +
                    "rather than left to be set wrong. A gun kicks back in a blink and the recuperator eases it home " +
                    "over about a second, so ~16-36 frames is the realistic range. (The proven M114 attack " +
                    "clip is 157 frames, but that is its whole fire cycle — slam, slide home, reload, aiming " +
                    "raise — not the kick.) " + FrameTiming), recoilFrames, 3, 160);
            if (recoilDist > 0f)
            {
                int nG = ActiveParts.Count(p => p.role == Role.Gun);
                if (nG == 0)
                    EditorGUILayout.HelpBox("Recoil needs Gun parts — nothing is marked Gun, so there is no " +
                        "tube to slide.", MessageType.Warning);
                else if (nC == 0)
                    EditorGUILayout.HelpBox("No Cradle marked: the whole gun assembly will slide back " +
                        "together, mount and all. Mark the frame that holds the tube as Cradle so it stays.",
                        MessageType.Warning);
                EditorGUILayout.HelpBox("Recoil is a TRANSLATION. Tick Animation Lab ▸ Keep bone " +
                    "translations, or the bake discards it and the gun will not move at all — the clip bake " +
                    "is rotation-only by default. Assign 'Recoil' to the Attack clip.", MessageType.Info);
            }
            // ROLL-BACK - the whole piece runs back when it fires and is pushed forward again (2026-12-28).
            rollBack = EditorGUILayout.Slider(new GUIContent("Roll back (fraction of tube)",
                "How far the WHOLE gun rolls back on its wheels when it fires, as a fraction of the tube's length, " +
                "before it rolls forward again to where it stood. 0 = off (the default): no bone and no key is added.\n\n" +
                "The barrel's Recoil above slides the tube on its carriage; this moves the carriage itself, the " +
                "way a gun without a recoil system (or a light one on hard ground) runs back. Use either, or both.\n\n" +
                "The travel is part of the 'Recoil' clip, so it plays when 'Recoil' is the Attack clip; pick 'Recoil' in " +
                "the preview's clip list to look at it here. It is built from rotation alone: a hidden arm far below " +
                "the carriage turns a little, so at the far end of the travel the model is tilted by 2 degrees, muzzle up, " +
                "and stands a little lower. Bake it with the Lab's usual settings (Convert raw rig on). It needs a gun part (Gun, Muzzle or Cradle): " +
                "the gun rolls away from its muzzle.\n\n" +
                "Wheels that stand on the ground turn by the distance, the way a wheel that is pushed back rolls, " +
                "whatever the Spin dial says. A tracked vehicle keeps its wheels and tracks still. A gun on a turret " +
                "rolls the way the tube points in the model as it stands, also when the turret is aimed elsewhere in game.\n\n" +
                "The Generate log prints the distance in the model's units and each wheel's turn " +
                "(VEHICLE ROLLBACK ...)."), rollBack, 0f, VehicleLabRules.RollBackMax);
            using (new EditorGUI.DisabledScope(rollBack <= 0f))
                rollFrames = EditorGUILayout.IntSlider(new GUIContent("Roll-back frames",
                    "Frames the roll back and forward takes, counted from the end of the lead-in. The gun runs back " +
                    "over the first 3/10 of them (fast at the shot, slowing), stands for 1/10 and rolls forward over " +
                    "the rest. With barrel recoil enabled, the clip lasts for the longer of Recoil frames and Roll-back frames. " +
                    "An extra frame at the end lets the game sample both motions at rest. " +
                    "A long way in few frames turns the wheels faster than a clip can show: Generate warns when " +
                    "a wheel passes 170 degrees in one frame. " + FrameTiming), VehicleLabRules.RollFrames(rollFrames), 8, 400);
            if (rollBack > 0f)
            {
                if (FastPath)
                    EditorGUILayout.HelpBox("Roll back is not made on the source-skeleton path (Use source skeleton): " +
                        "that path keeps the model's own bones and adds none.", MessageType.Warning);
                else if (nGunParts == 0)
                    EditorGUILayout.HelpBox("Roll back needs a gun part (Gun, Muzzle or Cradle): the gun rolls away from " +
                        "its muzzle, and the distance is a fraction of the tube's length. None is marked, so Generate " +
                        "will make no roll-back and say so.", MessageType.Warning);
                else
                    EditorGUILayout.HelpBox("Assign 'Recoil' to the Attack clip in the Animation Lab. The roll-back ends " +
                        "where it began, so the unit stands on its own spot again when the clip is over.", MessageType.Info);
            }
        }
    }

    // OARS — a galley's rowing bank. Unlike every other role, ONE marked oar mesh (poles + blades, each
    // spanning both sides) becomes MANY bones: the rig splits it into one bone per oar and bakes the stroke.
    void DrawOarsSection()
    {
        if (Section(ref foldOars, "Oars — a galley rowing",
                ActiveParts.Count(p => p.role == Role.Oar) == 0 ? "no oars marked"
                    : $"{ActiveParts.Count(p => p.role == Role.Oar)} oar part(s) · sweep {oarSweepDeg:0.#}° · dip {oarDipDeg:0.#}° over {oarFrames} frames"))
        {
            using (new EditorGUI.DisabledScope(ActiveParts.Count(p => p.role == Role.Oar) == 0))
            {
                oarSweepDeg = EditorGUILayout.Slider(new GUIContent("Sweep (deg)",
                    "The TOTAL fore-aft arc each oar swings about its oarlock, split evenly around the stroke " +
                    "centre — 24 means 12° forward and 12° back. POSITIVE rows the ship forward on a correctly " +
                    "oriented model (bow toward the forward arrow) — same convention as Rake; flip the sign if it " +
                    "rows backwards (the Spin-degrees convention for wheels). ~24–48° total reads clearly from " +
                    "the game's distance."), oarSweepDeg, -90f, 90f);
                oarDipDeg = EditorGUILayout.Slider(new GUIContent("Dip (deg)",
                    "How far the blades drop into the water on the drive and lift clear on the recovery — a second " +
                    "rotation phase-locked to the sweep. NEGATIVE flips WHICH half of the stroke is submerged — the " +
                    "other way to reverse the rowing direction (flip either Sweep or Dip, not both: both flips " +
                    "cancel). 0 = a flat fore-aft sweep with no dip. Keep |Sweep| above ~2x the dip so the stroke " +
                    "reads directional instead of churning."), oarDipDeg, -45f, 45f);
                oarLiftDeg = EditorGUILayout.Slider(new GUIContent("Lift (deg)",
                    "Re-centres the WHOLE stroke's height: a constant tilt about the dip axis, with the dip " +
                    "oscillating around it. Positive raises every oar toward horizontal — the fix when the source " +
                    "models the oars raked steeply into the water and they ride too deep at any dip (the dip's " +
                    "sign cannot do this: ±dip is the same oscillation, phase-flipped). 0 = the modelled rake."),
                    oarLiftDeg, -60f, 60f);
                oarRakeDeg = EditorGUILayout.Slider(new GUIContent("Rake (deg)",
                    "Re-centres the sweep ARC fore/aft: a constant rotation about the oarlock, with the sweep " +
                    "oscillating around it — the horizontal twin of Lift. A source that models the oars raked far " +
                    "aft swings 'all backward, nothing forward' at any sweep; rake the arc toward the bow until the " +
                    "stroke straddles the perpendicular. Same sign convention as Sweep — flip if it shifts the " +
                    "wrong way. 0 = the modelled rake."), oarRakeDeg, -90f, 90f);
                oarPivotPct = EditorGUILayout.Slider(new GUIContent("Pivot (%)",
                    "Where the oarlock — the fulcrum every sweep/dip/lift/rake rotates about — sits along each " +
                    "oar, as a percentage of its inboard→outboard extent. 0 = at the handle (the whole oar " +
                    "swings), higher = further out toward the blade (less oar moves, and the inboard handle " +
                    "counter-swings more). 30 is the historical default. Needs a re-Generate: the pivot is the " +
                    "bone's position."), oarPivotPct, 0f, 90f);
                oarLengthPct = EditorGUILayout.Slider(new GUIContent("Length (%)",
                    "Stretches each oar along its own axis ABOUT THE OARLOCK — the pivot stays planted at the " +
                    "hull, the blade reaches further out and down (and the handle further in). Pure lengthening: " +
                    "blade width and pole thickness are untouched. 100 = the modelled length. Needs a re-Generate: " +
                    "it reshapes the rest geometry."), oarLengthPct, 50f, 200f);
                oarFrames = EditorGUILayout.IntSlider(new GUIContent("Stroke frames",
                    "Preferred length of one stroke. When another Spin motion uses a longer clip, Vehicle Lab fits " +
                    "the nearest whole number of strokes across it so every subsystem loops without a pause or snap. " +
                    FrameTiming), oarFrames, 4, 90);
                oarBladeRollDeg = EditorGUILayout.Slider(new GUIContent("Blade roll (deg)",
                    "Spins each oar about its own long axis in the rest geometry, for sources whose blades are " +
                    "modelled FEATHERED — flat face parallel to the stroke, knifing through the water edge-on " +
                    "instead of scooping. 90 squares such a blade to the water; 0 = leave the source untouched. " +
                    "The cylindrical pole shows no change — only the blade face turns."), oarBladeRollDeg, -180f, 180f);
                // THE HULL'S AXIS, reachable here too (2026-12-23, the Galliot: its hull runs along Y and the oars flew). The
                // same field as Wave rock's dial - that one is greyed while the wave is off, and a galley need not rock.
                // ONE FIELD, so X or Y left over from the wave rock (kept while the wave is off) now decides the banks too: a
                // forced value that is not the hull's real axis cuts the banks bow from stern. The dial showing here is what
                // makes that visible (2026-12-23: none of the 69 saved recipes forces it). Auto is two rules: the oars
                // measure the parts that are not oars, the rock every part.
                rockAxisChoice = EditorGUILayout.Popup(new GUIContent("Hull length axis",
                    "Which axis the hull RUNS ALONG — the oars stick out along the other horizontal axis, one bank on " +
                    "each side of the hull. Auto measures the hull WITHOUT its oars and takes the longer horizontal " +
                    "extent, so a galley rows the same whether its file runs along X or along Y. Override when Auto " +
                    "picks the wrong one: Generate's log then reports a 'modelled oar rake' near 90 and the oars swing " +
                    "about points along the hull. This is the SAME dial as Wave rock ▸ Hull length axis: X or Y chosen in " +
                    "either place holds for both, also while the wave is off. Only Auto differs — the wave rock's Auto " +
                    "measures the whole model, its oars included."), rockAxisChoice, RockAxisOptions);
            }
            EditorGUILayout.HelpBox("Mark the oar meshes (O) — poles and blades, each a single merged mesh spanning " +
                "both banks. The rig recovers every oar to its own bone and bakes the stroke into Spin, so the oars " +
                "row whenever the movement clip plays. Adds one bone per oar (~60 on a galley) — well within budget.",
                MessageType.None);
        }
    }

    // WAVE ROCK — a FLOATING unit's idle sway. Independent of wheels: a boat marks nothing but Ignore
    // (to strip parts) and rocks. Rotation-only on a Hull bone, so no Keep-translations needed downstream.
    void DrawWaveSection()
    {
        if (Section(ref foldWave, "Wave rock — floating units",
                !waveEnabled ? "off"
                : rockDegrees > 0f || rockPitchDeg > 0f ? $"roll {rockDegrees:0.#}°×{rockRollCycles} · pitch {rockPitchDeg:0.#}°×{rockPitchCycles} · {rockFrames} frames" : "on (0°)"))
        {
            // ONE CHECKBOX to disable the whole section (2026-08-01, user request): a wheeled/tracked vehicle needs
            // no sway, and hunting for two amplitude sliders to zero is clumsy. Off by default — floating units tick
            // it on. When off, nothing is authored regardless of the slider values (they stay for when you re-enable).
            waveEnabled = EditorGUILayout.ToggleLeft(new GUIContent("  Enable wave rock",
                "Idle sway for FLOATING units (boats). Leave OFF for wheeled/tracked vehicles — the wheels' Spin is all they need."), waveEnabled);
            using (new EditorGUI.DisabledScope(!waveEnabled))
            {
                // TWO INDEPENDENT WAVES, stated plainly (2026-07-31): each swing owns its amplitude in DEGREES and
                // its own whole cycle count. Ratios and multipliers coupled them and made the outcome unpredictable.
                EditorGUILayout.LabelField("  Two independent sine waves on the hull. Each: how far (degrees) and how many full swings per clip.", EditorStyles.miniLabel);
                rockFrames = EditorGUILayout.IntSlider(new GUIContent("Clip length (frames)",
                    "How long the whole looping clip is, in frames. The cycle counts below are per " +
                    "THIS clip, so a longer clip at the same cycle count means slower motion. " + FrameTiming), rockFrames, 20, 600);

                EditorGUILayout.LabelField("  Roll — side to side, about the hull's length", EditorStyles.miniBoldLabel);
                rockDegrees = EditorGUILayout.Slider(new GUIContent("   Roll amount (deg)",
                    "How far the vessel heels each way. 3-8 suits a small boat."), rockDegrees, 0f, 30f);
                rockRollCycles = EditorGUILayout.IntSlider(new GUIContent("   Roll swings per clip",
                    "How many full roll cycles fit in the clip. Whole numbers only, so the loop never pops."), rockRollCycles, 1, 8);

                EditorGUILayout.LabelField("  Pitch — bow up and down, across the hull", EditorStyles.miniBoldLabel);
                rockPitchDeg = EditorGUILayout.Slider(new GUIContent("   Pitch amount (deg)",
                    "How far the bow rises and falls. 0 = a pure beam roll with no pitching at all."), rockPitchDeg, 0f, 30f);
                rockPitchCycles = EditorGUILayout.IntSlider(new GUIContent("   Pitch swings per clip",
                    "How many full pitch cycles fit in the clip. Set it EQUAL to the roll count for both axes at the " +
                    "same speed; higher makes the bow bob faster than the vessel heels."), rockPitchCycles, 1, 8);
                rockPitchPhase = EditorGUILayout.Slider(new GUIContent("   Pitch offset (deg)",
                    "How far the pitch wave is shifted against the roll. At EQUAL swing counts this decides the shape: " +
                    "0 keeps them in lockstep so the hull tilts along one fixed diagonal (reads as a single axis), " +
                    "90 traces an ellipse — the hull circling as it bobs — and 180 mirrors that."), rockPitchPhase, 0f, 360f);

                EditorGUILayout.LabelField("  Axis", EditorStyles.miniBoldLabel);
                rockAxisChoice = EditorGUILayout.Popup(new GUIContent("   Hull length axis",
                    "Which axis the hull RUNS ALONG — it rolls about this one and pitches about the other horizontal " +
                    "axis. Auto picks the longer horizontal extent of the whole model, oars included. Override if roll and " +
                    "pitch appear swapped. The oars read this SAME dial (Oars ▸ Hull length axis): X or Y here also puts " +
                    "their banks on either side of that axis — on a galley, name the axis the hull really runs along. " +
                    "On Auto the oars measure the hull without its oars."), rockAxisChoice, RockAxisOptions);
                rockHeading = EditorGUILayout.Slider(new GUIContent("   Axis heading (deg)",
                    "Swings both axes around the vertical together. For a hull that isn't axis-aligned, or to take " +
                    "the swell on the quarter."), rockHeading, -90f, 90f);
            }
        }
    }

    // THE GENERATE ROW (head written 2026-12-29): the notes and warnings on this marking (most of them the gate's
    // answers), the backend popup (and that Blender is missing), Generate, greyed on a refusal or without an output.
    void DrawGenerateRow(List<Part> list)
    {
        // the gate is asked in one place (Gate, below): Verify reads the same answer
        var gate = Gate(list);
        bool canRig = gate.canRig, fastPathOars = gate.fastPathOars, fastWave = gate.fastWave, fastSailFold = gate.fastSailFold, fastModel2 = gate.fastModel2, fastFlagFold = gate.fastFlagFold;
        int fastRotors = gate.fastRotors, fastFlip = gate.fastFlip; string fastTwoSided = gate.fastTwoSided;
        // The rest of Vertices control (facing fixes + reduce dials) is INERT on the fast path — rigfast
        // exports the source mesh untouched. Not a reject (dials are passive), but say it (PR #28 review:
        // the section silently did nothing on this path since it existed).
        if (FastPath && (doubleSided || fixInsideOut || keepTexture.Length > 0 || riggingReducePct != 0f || structureReducePct != 0f || bodyReducePct != 0f
                         || oarReducePct != 0f || sailReducePct != 0f || rudderReducePct != 0f || wheelReducePct != 0f
                         || flipReducePct != 0f || preserveReducePct != 0f || detailReducePct != 0f || defaultReducePct != 0f || shroudReducePct != 0f || turretReducePct != 0f || gunReducePct != 0f || windowReducePct != 0f || railingReducePct != 0f || chainReducePct != 0f || deckReducePct != 0f || secondariesReducePct != 0f || caterpillarReducePct != 0f || TwoSidedGroupRoles().Count > 0))
            EditorGUILayout.HelpBox("Vertices control (Double-sided, Fix inside-out, every reduce dial and every group's 2-sided and texture box) does not run " +
                "on the source-skeleton fast path — rigfast exports the source geometry as-is. Disable Use source " +
                "skeleton for facing fixes or reduction.", MessageType.Info);
        if (fastPathOars)
            EditorGUILayout.HelpBox("Oar recovery is not available on the source-skeleton fast path. Disable " +
                "Use source skeleton, Probe parts, and mark the merged oar meshes instead.", MessageType.Warning);
        if (fastRotors > 0)
            EditorGUILayout.HelpBox("Rotor / Tail rotor roles don't run on the source-skeleton fast path — mark the " +
                "spinning source BONE as Wheel instead (fast-path bones spin about their own axis), or disable " +
                "Use source skeleton to rig the mesh parts.", MessageType.Warning);
        if (fastFlip > 0)
            EditorGUILayout.HelpBox("Flip (winding surgery) doesn't run on the source-skeleton fast path — rigfast " +
                "exports the source geometry as-is. Disable Use source skeleton to flip mesh parts.", MessageType.Warning);
        if (fastTwoSided != null)
            EditorGUILayout.HelpBox(fastTwoSided, MessageType.Warning);
        // every two-sided part ships as a mesh of its own (the rig finds it by name), and the join per bone exists because
        // thousands of meshes made the animated bake time out (vehicle_rig.py, _join_per_bone: 3,350 objects). The limit
        // here is a judgment, not a measurement: a fused model has a few dozen parts, an unfused one hundreds or thousands.
        int twoSidedCount = TwoSidedParts(list).Count();
        if (twoSidedCount > TwoSidedManyParts)
            EditorGUILayout.HelpBox(twoSidedCount + " parts are two-sided (the Two-sided role and the checked 2-sided boxes). Each ships as a mesh of its own instead of " +
                "being joined with its bone, and the pass casts rays from every face of each: Generate and the bake slow down, and Generate stops at five minutes. " +
                "Fuse the model in the Model Fuser first, or uncheck the box of the large group.", MessageType.Warning);
        if (fastWave)
            EditorGUILayout.HelpBox("Wave rock doesn't run on the source-skeleton fast path — disable Use source " +
                "skeleton to rig the mesh with a rocking hull.", MessageType.Warning);
        if (fastSailFold)
            EditorGUILayout.HelpBox("Fold sail at idle doesn't run on the source-skeleton fast path — the fold " +
                "needs generated bones and band skinning. Disable Use source skeleton, or the fold option.", MessageType.Warning);
        if (fastModel2)
            EditorGUILayout.HelpBox("A second model can't merge on the source-skeleton fast path — rigfast keeps " +
                "the artist skeleton and geometry as-is. Disable Use source skeleton, or clear the second model.", MessageType.Warning);
        if (fastFlagFold)
            EditorGUILayout.HelpBox("Flag fold needs the generated Flag bone + Furl clip — not available on the " +
                "source-skeleton fast path. Disable Use source skeleton, or set Flag fold back to 0.", MessageType.Warning);
        bool blenderAvailable = File.Exists(BlenderExecutablePath());
        string normalized = BlenderVehicleRigInProcess.NormalizeRoute(generateRoute);
        generateRoute = new[] { "", "blender", "csharp" }[EditorGUILayout.Popup("Generate backend", normalized == "blender" ? 1 : normalized == "csharp" ? 2 : 0,
            GenerateBackendLabels(blenderAvailable, EditorPrefs.GetString(GenerateRouteDefaultPref, BlenderVehicleRigInProcess.FactoryDefaultRoute)))];
        if (!blenderAvailable)
            EditorGUILayout.HelpBox("Blender was not found. Supported models can generate in C#. Models that require Blender cannot generate until Blender is installed or its executable is set in the Model Factory Settings.", MessageType.Warning);
        using (new EditorGUI.DisabledScope(!canRig || string.IsNullOrEmpty(outGlb)))
            if (GUILayout.Button(new GUIContent($"Generate rig{(useSourceRig && boneParts.Count > 0 ? " (fast path)" : "")}  →  {(string.IsNullOrEmpty(outGlb) ? "(set the Output GLB)" : Path.GetFileName(outGlb))}",
                    gate.refusal ?? "Generates the rig, actions, GLB and preview with the selected backend."), GUILayout.Height(28)))
                Vehicleize();
    }

    // turntable preview (the real imported preview FBX playing its Spin clip) — drawn directly UNDER the part
    // list (2026-09-05 user request: classifying parts means click-a-row → look at the highlight, and with the
    // preview at the window's bottom every row cost a scroll).
    void DrawTurntablePreview()
    {
        if (inst != null)
        {
            EditorGUILayout.LabelField("Preview   (drag = orbit · middle/right-drag = pan · scroll = zoom · click a part row to focus)", EditorStyles.miniBoldLabel);
            // the VIEW first, its size dial second, the option buttons last (2026-09-05 user request: the options
            // moved below Preview height)
            var rect = GUILayoutUtility.GetRect(200f, 4000f, previewHeight, previewHeight, GUILayout.ExpandWidth(true));
            HandlePreviewInput(rect);
            if (Event.current.type == EventType.Repaint) RenderPreview(rect);
            previewHeight = EditorGUILayout.IntSlider(new GUIContent("Preview height", "Taller preview, or shorter to keep the knobs on screen. The window scrolls either way."), previewHeight, 220, 900);
            using (new EditorGUILayout.HorizontalScope())
            {
                // WHICH CLIP (2026-08-22): the rig authors `Spin` (wheels) and, for a split-trail gun, `Deploy`
                // (the arms swinging open). Judge either here rather than waiting for a bake.
                if (previewClips != null && previewClips.Count > 1)
                {
                    // 180, not 90: the names arrive prefixed with the rig's own name ("VehicleRig|Deploy"), so at the
                    // old width every entry truncated to "VehicleRig|D…" — the half that identifies the clip was the
                    // half being cut. Wide enough for the longest name this rigger authors, prefix included.
                    int pick = EditorGUILayout.Popup(previewClipIdx, previewClips.Select(c => c.name).ToArray(), GUILayout.Width(180));
                    if (pick != previewClipIdx)
                    {
                        previewClipIdx = pick; spinClip = previewClips[pick]; spinT = 0f; previewPaused = false; Repaint();
                    }
                }
                previewPaused = GUILayout.Toggle(previewPaused, new GUIContent(previewPaused ? "▶ Play" : "❚❚ Pause",
                    "Freeze the spin so you can judge whether the rotor is level (or inspect a static pose)."),
                    EditorStyles.miniButton, GUILayout.Width(70));
                // FRAME STEP: nudge the sampled time by exactly one clip frame (and pause, so the pose holds). The
                // close-inspection tool for judging an axle: step through a few frames and watch where each blade goes.
                if (GUILayout.Button(new GUIContent("◀", "Step one animation frame BACK (pauses playback)."), EditorStyles.miniButtonLeft, GUILayout.Width(26)) && spinClip != null)
                {
                    previewPaused = true;
                    float fr = spinClip.frameRate > 1f ? spinClip.frameRate : 30f;
                    spinT -= 1f / fr;
                    if (spinT < 0f) spinT += Mathf.Max(spinClip.length, 1f / fr);   // wrap so % never sees a negative
                    Repaint();
                }
                if (GUILayout.Button(new GUIContent("▶", "Step one animation frame FORWARD (pauses playback)."), EditorStyles.miniButtonRight, GUILayout.Width(26)) && spinClip != null)
                {
                    previewPaused = true;
                    float fr = spinClip.frameRate > 1f ? spinClip.frameRate : 30f;
                    spinT += 1f / fr;
                    Repaint();
                }
                showLevelLine = GUILayout.Toggle(showLevelLine, new GUIContent("Level line",
                    "A world-horizontal cross at rotor height. The rotor is level when its blade bar runs PARALLEL to this line; if it slopes, adjust Orientation ▸ Roll X / Pitch Y until it matches."),
                    EditorStyles.miniButton, GUILayout.Width(80));
                showWaterline = GUILayout.Toggle(showWaterline, new GUIContent("Waterline grid",
                    "A level grid at the model's lowest point — the reference to straighten against. The brighter " +
                    "centre line runs along +X (the axis the rig treats as forward), so heading is readable too."),
                    EditorStyles.miniButton, GUILayout.Width(100));
                // CHECKER (2026-08-22, user: "I can't see the wheels spin"): the preview renders the raw model with
                // no material, and a featureless grey disc gives the eye NOTHING to track — a spinning wheel and a
                // still one look identical. A high-contrast checker fixes that, and beats the real tyre texture,
                // which is itself nearly rotationally symmetric. Same blind spot the Animation Lab preview had.
                bool wantChecker = GUILayout.Toggle(previewChecker, new GUIContent("Checker",
                    "Paint the preview with a high-contrast checker so ROTATION is visible — a bare grey wheel looks " +
                    "identical spinning or still. Off = the model's own (usually untextured) look."),
                    EditorStyles.miniButton, GUILayout.Width(70));
                if (wantChecker != previewChecker) { previewChecker = wantChecker; ApplyChecker(previewChecker); Repaint(); }
            }
        }
    }

    // Stage the FBX beside its final path so relative texture references keep the same base directory.
    // The dot prefix keeps the candidate and its placement file out of Unity's asset import.
    sealed class ProbePreviewStage : IDisposable
    {
        public string BaseName { get; } = ".haf-probe-" + Guid.NewGuid().ToString("N");
        public string Fbx { get; }
        readonly string placements;

        public ProbePreviewStage(string directory)
        {
            Fbx = Path.Combine(directory, BaseName + ".fbx").Replace('\\', '/');
            placements = Path.Combine(directory, BaseName + "_parttx.txt");
        }

        public void Publish(string destination)
        {
            if (File.Exists(destination)) File.Replace(Fbx, destination, null);
            else File.Move(Fbx, destination);
        }

        public void Dispose()
        {
            foreach (string file in new[] { Fbx, placements })
                try { File.Delete(file); }
                catch (Exception e) { Debug.LogWarning("[VehicleLab] could not clean staged probe file '" + file + "': " + e.Message); }
        }
    }

    void Probe()
    {
        // A typed or recipe-loaded .max that was never converted: no probe (ours or Blender's) can open one, and the
        // Blender one answered with an import error that does not name the way out.
        if (MaxModel.IsMax(srcFile) || MaxModel.IsMax(srcFile2))
        {
            bool first = MaxModel.IsMax(srcFile); string max = (first ? srcFile : srcFile2).Trim();
            // the Convert button is drawn only for a file that exists: name the missing file instead of a button that is not there
            status = !File.Exists(max) ? "The 3ds Max file in the " + (first ? "Raw model" : "Second model") + " field does not exist: " + max
                : "A 3ds Max file must be converted first: press 'Convert .max' under the " + (first ? "Raw model" : "Second model (in 'Second model — merge another source')") + " field, then Probe parts.";
            return;
        }
        // taken BEFORE the read: a file rewritten while the probe runs must read as changed at the next Generate
        string stampAtRead = CurrentSourceStamp();
        // Re-probing MERGES, never wipes: roles already assigned (by hand or a loaded recipe) are re-applied by
        // part name. This is also how a minimal recipe expands for review — Load recipe, then Probe to surface
        // every unmarked part around the kept markings.
        var kept = new Dictionary<string, Role>();
        foreach (var p0 in parts) if (p0.role != Role.Default) kept[p0.name] = p0.role;   // explicit Body verdicts survive too
        var keptPlace = new Dictionary<string, (Vector3 off, Vector3 scl)>();   // placements survive a re-Probe by name, like roles
        foreach (var p0 in parts) if (IsPlaced(p0)) keptPlace[p0.name] = (p0.offset, p0.scale);
        var keptBones = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var b0 in boneParts) if (b0.role != Role.Default) keptBones[b0.name] = (int)b0.role;
        // every bone the session listed, Default included - as sessionRoles is for mesh rows: a bone the user cleared from its name
        // guess (an auto "Turret" set back to Default) keeps that Default on a re-probe instead of being guessed again (PR #326
        // review round 2: with the guess back, a merely touched rigged source stopped every Generate)
        var sessionBones = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var b0 in boneParts) sessionBones[b0.name] = (int)b0.role;
        bool hadBones = boneParts.Count > 0;
        // every part the session listed, Default included: a name not in here is NEW to the session (see RecoverFreshRoles below)
        var sessionRoles = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p0 in parts) sessionRoles[p0.name] = (int)p0.role;
        var roleOriginByPart = new Dictionary<Part, string>();
        var fresh = new List<Part>();
        // The session is NOT touched until a probe has actually succeeded (external review P1: the old
        // clear-first flow meant a failed probe — a typo'd second-model path, a crashed Blender — erased
        // every marking and the preview before the error was even known). Parse into fresh lists; swap in
        // only when there are rows.
        var newParts = new List<Part>(); var newBoneParts = new List<Part>();
        // probe also exports a preview FBX of the SPLIT model, so part rows can zoom/highlight in the turntable
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string prevDir = PrevDir;   // Assets/FactorySource/VehicleLab, or the Bake Tests' work dir while headless
        Directory.CreateDirectory(Path.Combine(projRoot, prevDir));
        string prevRel = prevDir + "/" + Path.GetFileNameWithoutExtension(srcFile) + "_probe.fbx";
        string prevFull = Path.Combine(projRoot, prevRel).Replace('\\', '/');
        // THE PROBE IN C# for a .glb/.gltf source (2026-10-03, step 3d of replacing Blender; ProbeInProcess below): the same rows,
        // in-process, and a preview built from the probe's own parts. OBJ/.blend sources keep the Blender probe and its FBX (an .fbx the native reader leaves by name too).
        IEnumerable<string> rowLines; GameObject builtPreview = null; List<UnityEngine.Object> builtObjects = null;
        bool inProcess = CanProbeInProcess;
        List<string> nativeRows = null;
        probeCounts = null;
        if (inProcess)
        {
            if (!ProbeInProcess(out nativeRows, out builtPreview, out builtObjects, out bool useBlender))
            {
                probeCounts = null;   // the rows will be Blender's, or none
                if (!useBlender) return;   // failed: session intact, error already in status/Console
                inProcess = false;
            }
        }
        if (!inProcess)
        {
            // Blender's FBX importer searches the whole directory tree for every texture it does not find, with no
            // budget (2026-11-30: a destroyer whose nine procedural maps climb to D:\ - hours). The reader knows (it has
            // just read the file, or reads it now): stop here, with the way that works. On EVERY way to Blender - also
            // with an .obj or .blend as the other model, where no in-process probe ran (review of PR #329)
            string wholeDrive = HafModelLoader.BlenderSearchRefusal(srcFile) ?? (string.IsNullOrWhiteSpace(srcFile2) ? null : HafModelLoader.BlenderSearchRefusal(srcFile2.Trim()));
            if (wholeDrive != null)
            {
                status = "VEHICLE ERROR: " + wholeDrive; Debug.LogError("[VehicleLab] probe: " + wholeDrive);
                if (!headless) EditorUtility.DisplayDialog("Vehicle Lab", wholeDrive, "OK");
                return;
            }
        }
        using var stagedPreview = inProcess ? null : new ProbePreviewStage(Path.GetDirectoryName(prevFull));
        if (inProcess) rowLines = nativeRows;
        else
        {
            if (!RunBlender($"probe \"{srcFile}\" \"{stagedPreview.Fbx}\"{Merge2Arg()}{BrightArg()}{ProbeRotArg()}{PartTxArg(projRoot, prevDir, stagedPreview.BaseName)}", out string stdout)) return;
            rowLines = stdout.Split('\n');
        }
        void DropBuilt() { if (builtPreview != null) DestroyImmediate(builtPreview); if (builtObjects != null) foreach (var o in builtObjects) if (o != null) DestroyImmediate(o); builtPreview = null; builtObjects = null; }
        // Lenient float parse: degenerate shards can emit "nan" (python lowercase — .NET rejects it) — such a value
        // becomes 0 instead of killing the whole probe on one bad line out of thousands.
        // The row contract is parsed by the pure kernel (EditorRules.cs: VehicleLabRules.TryParsePartLine, unit-tested):
        // a '|' inside a part name folds back into the name; a row whose numeric tail does not parse is REJECTED
        // LOUDLY (before 2026-09-14 a 9th field, or a pipe in a name, silently emptied the Lab).
        var rejected = new List<string>();
        foreach (var line in rowLines)
        {
            if (!VehicleLabRules.TryParsePartLine(line, out var row, out string why))
            {
                if (why != null) rejected.Add(line.Trim() + "  <- " + why);
                continue;
            }
            var p = new Part
            {
                name = row.Name,
                verts = row.Verts,
                center = new Vector3(row.Center[0], row.Center[1], row.Center[2]),
                size = new Vector3(row.Size[0], row.Size[1], row.Size[2]),
                vis = row.Vis,
                bone = row.Bone,
                flip = row.Flip,
            };
            bool rigBone = row.Kind == "RIGBONE";
            if (!rigBone && keptPlace.TryGetValue(p.name, out var kp)) { p.offset = kp.off; p.scale = kp.scl; }
            // Preserve explicit defaults and inherit marked roles for split children before guessing from the name.
            int? sessionRole = VehicleLabRules.ProbeSessionRole(p.name, rigBone ? sessionBones : sessionRoles, (int)Role.Default, out string roleSource);
            p.role = sessionRole.HasValue ? (Role)sessionRole.Value
                   : (Role)GuessRoleFromName(p.name);
            if (roleSource != null && p.role != Role.Default) roleOriginByPart.Add(p, roleSource);
            if (!rigBone && !sessionRole.HasValue) fresh.Add(p);
            (rigBone ? newBoneParts : newParts).Add(p);
        }
        if (rejected.Count > 0)
            Debug.LogWarning($"[VehicleLab] probe: {rejected.Count} PART/RIGBONE row(s) rejected (a row shape this Lab cannot parse — a new field in vehicle_rig.py needs a parser change):\n  " +
                             string.Join("\n  ", rejected.Take(5)) + (rejected.Count > 5 ? $"\n  … {rejected.Count - 5} more" : ""));
        if (newParts.Count == 0 && newBoneParts.Count == 0)
        {   // the probe ran but listed nothing — keep the session (markings + preview) and say so
            DropBuilt();
            status = "Probe found no mesh parts — is this a mesh model? Existing markings kept. (See the Console for the probe's output.)";
            return;
        }
        // RENAMED FUSED GROUPS (2026-09-21, user: "I had given Fused_Y_Object_1740 a Z offset of -0.5 … this seems to
        // have gotten wiped after I made some changes to the group in the Model Fuser"). The Fuser names a fused node
        // after the group's FIRST member, so changing a group's membership renames the node — the recipe held the
        // placement under Fused_Y_Object_1722, the re-fused file called the node Fused_Y_Object_1740 — and a role or
        // placement kept by exact name had nothing to land on. The GROUP is the stable identity: when a kept fused
        // name is gone and exactly ONE fresh row carries the same Fused_<group>_ prefix, the role and the placement
        // move to it, and the status says so. Anything less certain than "exactly one" stays a manual re-mark.
        var migrated = new List<string>();
        var migratedPlacements = new List<string>();
        var collided = new List<string>();   // rows claimed by two or more old markings: none carried (named in the status)
        {
            var newNames = new HashSet<string>(newParts.Select(x => x.name));
            string GroupOf(string n) { var m = System.Text.RegularExpressions.Regex.Match(n ?? "", @"^Fused_([^_]+)_"); return m.Success ? m.Groups[1].Value : null; }
            // a target claimed by TWO old names (two marked members of one group fused into one row) takes neither: the second
            // overwrote the first's role, and both counted as carried (PR review 2026-11-27, a Wheel and a Turret -> Turret)
            var single = new List<(string old, Part t)>();
            foreach (string old in kept.Keys.Concat(keptPlace.Keys).Distinct().ToList())
            {
                if (newNames.Contains(old)) continue;
                string g = GroupOf(old); if (g == null) continue;
                var cands = newParts.Where(x => GroupOf(x.name) == g && !sessionRoles.ContainsKey(x.name) && !keptPlace.ContainsKey(x.name)).ToList();
                if (cands.Count == 1) single.Add((old, cands[0]));
            }
            foreach (var claim in single.GroupBy(c => c.t).Where(gr => gr.Count() > 1))
            {
                string one = $"{claim.Key.name} ({string.Join(", ", claim.Select(c => c.old))})";
                collided.Add(one);
                Debug.LogWarning("[VehicleLab] probe: " + claim.Count() + " marked parts of one fused group are now the one part " + one +
                                 " - their markings are not carried over by group; check that row by hand.");
            }
            foreach (var (old, t) in single.GroupBy(c => c.t).Where(gr => gr.Count() == 1).Select(gr => gr.First()))
            {
                var what = new List<string>();
                if (kept.TryGetValue(old, out var r0))
                {
                    t.role = r0;
                    roleOriginByPart[t] = old;
                    what.Add("role " + r0);
                    fresh.Remove(t);
                }
                if (keptPlace.TryGetValue(old, out var pl))
                {
                    t.offset = pl.off;
                    t.scale = pl.scl;
                    migratedPlacements.Add(old);
                    what.Add("placement");
                }
                migrated.Add($"{old} → {t.name} ({string.Join(" + ", what)})");
            }
            if (migrated.Count > 0) Debug.Log("[VehicleLab] fused group(s) renamed by the Fuser — markings carried over by group: " + string.Join("; ", migrated));
        }
        // PARTS NEW TO THE SESSION (2026-11-25, the re-fused Khelandion: every row came back Default) take the role the last
        // Generate of the Output GLB baked them with, else the one role their fuse group's members hold (VehicleLabRules.
        // RecoverFreshRoles). Only when the session HAD parts: <new model> is the deliberate fresh start.
        string recoveredNote = "";
        if (fresh.Count > 0 && sessionRoles.Count > 0)
        {
            Dictionary<string, int> lastGen = null;
            string output = (outGlb ?? "").Trim();
            if (File.Exists(output))
            {
                try
                {
                    string bn = Path.GetFileNameWithoutExtension(output);
                    DateTime written = File.GetLastWriteTimeUtc(output);
                    var lists = new List<VehicleLabRules.RoleList>();
                    foreach (var kv in VehicleRigArgLine.RoleOfNamesFile)
                    {
                        string f = Path.Combine(projRoot, prevDir, bn + "_" + kv.Key + ".txt");
                        if (File.Exists(f)) lists.Add(new VehicleLabRules.RoleList { Role = kv.Value, Written = File.GetLastWriteTimeUtc(f), Names = File.ReadAllLines(f) });
                    }
                    if (File.GetLastWriteTimeUtc(output) == written)
                        lastGen = VehicleLabRules.LastGenerateRoles(lists, (int)Role.Default, written);
                }
                catch (Exception e) { Debug.LogWarning("[VehicleLab] probe: could not read Generate's role lists for " + output + ": " + e.Message); }
            }
            Dictionary<string, string[]> groups = null;
            string report = (srcFile ?? "").Trim() + ".fuse-report.txt";
            try { if (File.Exists(report)) groups = VehicleLabRules.FuseReportGroups(File.ReadAllText(report), sessionRoles.Keys); }
            catch (Exception e) { Debug.LogWarning("[VehicleLab] probe: could not read the fuse report " + report + ": " + e.Message); }
            var got = VehicleLabRules.RecoverFreshRoles(fresh.Select(x => x.name), lastGen, groups, sessionRoles, (int)Role.Default, out var undecided);
            var byName = fresh.ToDictionary(x => x.name, StringComparer.Ordinal);
            foreach (var g in got) byName[g.Name].role = (Role)g.Role;
            var notes = new List<string>();
            int fromGen = got.Count(g => g.From == "last Generate" && g.Role != (int)Role.Default), fromGroup = got.Count(g => g.From == "fuse group");
            if (fromGen > 0) notes.Add($"{fromGen} from the last Generate of {Path.GetFileName(outGlb)}");
            if (fromGroup > 0) notes.Add($"{fromGroup} from their fuse group's members");
            string undecidedText = string.Join("; ", undecided.Select(u => u.Name + " (" + string.Join(", ", u.MemberRoles.OrderByDescending(kv => kv.Value).Select(kv => (Role)kv.Key + " ×" + kv.Value)) + ")"));
            if (notes.Count > 0 || undecided.Count > 0)
            {
                recoveredNote = (notes.Count > 0 ? $" · {fresh.Count} part(s) new to this session; roles taken: {string.Join(", ", notes)}" : "") +
                                (undecided.Count > 0 ? $" · {undecided.Count} fused part(s) left undecided, their members disagree: {undecidedText}" : "");
                Debug.Log("[VehicleLab] probe: roles for the parts new to this session —\n  " +
                    string.Join("\n  ", got.Select(g => $"{g.Name} = {(Role)g.Role} ({g.From})")) +
                    (undecided.Count > 0 ? "\n  undecided (members disagree): " + undecidedText : ""));
            }
        }
        // GENERATE'S AUTOMATIC RE-PROBE decides here, BEFORE anything of the session is replaced (PR review 2026-11-27: the
        // first version swapped first, so a stop had already dropped the markings it named, and a second press generated
        // without them). It goes on only when the new rows are the session's own: every marking of the list Generate uses
        // lands, no new row takes a role nobody set (a name guess - "propeller" contains "rope" - or a recovered one), and
        // the fast path does not switch. Anything else is the user's call: the session stays as it was and Generate stops.
        // BOTH lists are judged, whichever path generates (review round 2: on the fast path, mesh markings that did not land
        // were swapped away unnamed - the output was right, the session was no longer the user's).
        if (autoReprobe)
        {
            var blockers = new List<string>();
            bool fastBefore = FastPath, fastAfter = newBoneParts.Count > 0 && (useSourceRig || !hadBones);
            if (fastBefore != fastAfter)
                blockers.Add(fastAfter ? "the file now has a skeleton, so the source-skeleton fast path would switch on" : "the file no longer has the skeleton the fast path rigs");
            IEnumerable<string> RoleSources(IEnumerable<Part> list) => list.Where(roleOriginByPart.ContainsKey).Select(p => roleOriginByPart[p]);
            var lost = VehicleLabRules.MarksNotCarried(kept.Select(kv => new KeyValuePair<string, string>(kv.Key, kv.Value.ToString())), keptPlace.Keys,
                                                       RoleSources(newParts), newParts.Select(x => x.name), migratedPlacements);
            lost.AddRange(VehicleLabRules.MarksNotCarried(keptBones.Select(kv => new KeyValuePair<string, string>(kv.Key, "bone " + (Role)kv.Value)), null,
                                                          RoleSources(newBoneParts), null, null));
            bool HasUnassignedRole(Part p) => p.role != Role.Default && !roleOriginByPart.ContainsKey(p);
            var unset = newParts.Where(HasUnassignedRole).Select(p => p.name + " (" + p.role + ")")
                             .Concat(newBoneParts.Where(HasUnassignedRole).Select(b => "bone " + b.name + " (" + b.role + ")")).ToList();
            if (lost.Count > 0) blockers.Add(lost.Count + " marking(s) would not carry over: " + string.Join("; ", lost));
            if (unset.Count > 0) blockers.Add(unset.Count + " part(s) new to the session would take a role nobody set: " + string.Join("; ", unset));
            autoReprobeBlockers = blockers;
            if (blockers.Count > 0) { DropBuilt(); return; }   // the session, its stamp and its preview untouched
        }
        // Each candidate must still describe the source at the time of publication. The placement redraw may
        // only use the source accepted by the first probe.
        if (stampAtRead != CurrentSourceStamp() || (reprobingForMigration && stampAtRead != migrationOuterStamp))
        {
            DropBuilt();
            status = "The source changed again while it was being probed. The last accepted rows and preview are still shown. Probe again.";
            Debug.LogWarning("[VehicleLab] " + status);
            return;
        }
        if (stagedPreview != null)
        {
            try { stagedPreview.Publish(prevFull); }
            catch (Exception e)
            {
                status = "Probe could not publish its preview: " + e.Message;
                Debug.LogWarning("[VehicleLab] " + status);
                return;
            }
        }
        parts.Clear(); parts.AddRange(newParts);
        boneParts.Clear(); boneParts.AddRange(newBoneParts);
        SetRawCounts(probeCounts);   // these rows' counts, or none after a probe that ran in Blender
        probedSourceStamp = stampAtRead;   // the parts list now describes these files (Generate re-probes when they change)
        probeSwaps++;
        DestroyPreview();
        if (boneParts.Count > 0 && !hadBones) useSourceRig = true;   // first detection: default to the fast path
        if (builtPreview != null) AttachPreview(builtPreview, new List<AnimationClip>(), builtObjects);   // the C# probe's parts: a static turntable for part inspection
        else if (File.Exists(prevFull))
        {
            AssetDatabase.ImportAsset(prevRel, ImportAssetOptions.ForceUpdate);
            BuildPreview(prevRel);   // no Spin clip yet — a static turntable for part inspection
        }
        status = parts.Count == 0
            ? "Probe found no mesh parts — is this a mesh model? (See the Console for Blender output.)"
            : (boneParts.Count > 0
                ? $"SOURCE IS RIGGED: {boneParts.Count} skinned bones found ({boneParts.Count(x => x.role == Role.Wheel)} auto-guessed as wheels) — fast path ON: mark the bones that spin and Generate rig. " +
                  "Toggle it off for the static shard flow. "
                : "") +
              $"Probed {parts.Count} part(s); {parts.Count(x => x.role == Role.Wheel)} wheel(s), {parts.Count(x => x.role == Role.Turret)} turret(s)" +
              (kept.Count > 0 ? $" ({parts.Count(x => kept.ContainsKey(x.name) && x.role == kept[x.name])} of {kept.Count} earlier markings kept)" : " (auto-guessed)") +
              (migrated.Count > 0 ? $" · {migrated.Count} renamed fused group(s) carried over: {string.Join("; ", migrated)}" : "") +
              (collided.Count > 0 ? $" · {collided.Count} part(s) that several marked members of one fused group became - not carried over by group, check by hand: {string.Join("; ", collided)}" : "") +
              recoveredNote +
              ". Click a row to see WHICH part it is (zoom + yellow highlight), assign roles, then Generate rig.";
        // THE PREVIEW WAS EXPORTED BEFORE THE MIGRATION (PR #74 review P2). Blender ran with the placement list
        // written from the OLD names: it warned "no such part", exported unplaced geometry, and only then did the
        // C# above move the placement to the renamed row — so the list showed the migrated value while the preview
        // showed the part unmoved until the next Probe. Once a placement migrates, Probe runs once more with
        // the now-correct names. Role-only migrations leave the preview geometry as it is.
        if (migratedPlacements.Count > 0 && !reprobingForMigration)
        {
            migrationOuterStamp = stampAtRead;
            reprobingForMigration = true;
            int swapsBefore = probeSwaps;
            try { Probe(); }
            finally { reprobingForMigration = false; }
            // the re-probe finds every name in the session, so it recovers nothing: the first run's note is the one to keep
            status = probeSwaps > swapsBefore
                ? $"Re-probed once so the preview shows the {migratedPlacements.Count} migrated placement(s).  " + status + recoveredNote
                : "The preview redraw did not finish. The rows are from the first read. Probe again.  " + status;
        }
    }

    // THE GENERATE GATE, asked in one place (2026-12-12, user: Verify "should show something whenever the generate button is
    // active"): the Generate button and Verify read the same answer, so Verify can not call a model idle that the button would
    // generate. What is refused on the source-skeleton fast path is named beside the button, from the fields here.
    struct GenerateGate
    {
        public bool canRig, fastPathOars, fastWave, fastSailFold, fastModel2, fastFlagFold, wantWave, hasModel2, reduceWork, wantBright;
        public int fastRotors, fastFlip;
        public string fastTwoSided, refusal;
    }
    GenerateGate Gate(List<Part> list)
    {
        int wheels = list.Count(x => IsSpinner(x.role));
        int oars = list.Count(x => x.role == Role.Oar);
        // FAST-PATH SUPPORT MATRIX (review finding 9, 2026-09-07): rigfast spins WHEEL bones only — it
        // parsed but silently ignored Rotor/Tail rotor lists and wave rock, while this gate counted all
        // three spinner roles and accepted wave alone: Generate reported DONE and nothing moved. Keep this
        // gate aligned with vehicle_rig.py's rigfast rejections so the UI can never report a successful
        // no-op. (On the fast path a spinning bone marked Wheel works today — the rejection says so.)
        bool fastPathOars = FastPath && oars > 0;
        int fastRotors = FastPath ? list.Count(x => x.role == Role.Rotor || x.role == Role.TailRotor) : 0;
        // Flip is winding SURGERY — the strongest expectation of effect a mark can carry — and rigfast never
        // reaches the winding passes. Loud-reject like Oar/Rotor (PR #28 review): a silent no-op here would
        // ship the see-through part the user just marked to fix.
        int fastFlip = FastPath ? list.Count(x => x.role == Role.Flip) : 0;
        bool wantWave = waveEnabled && (rockDegrees > 0f || rockPitchDeg > 0f);
        bool fastWave = FastPath && wantWave;
        int fastWheels = FastPath ? list.Count(x => IsWheel(x.role)) : 0;
        // GEOMETRY-ONLY generates are legitimate (post-merge review of PR #28): a static ship that only
        // needs Flip surgery, facing fixes or reduction has no spinner/oar/wave — the old gate refused it
        // even though the mesh path handles a motion-less rig fine. Fast path excluded: geometry work is
        // inert there (the info box above says so).
        bool TierActive(Role rr, float pct) => DialActive(rr, pct) && list.Any(x => x.role == rr);
        bool reduceWork = TierActive(Role.Rigging, riggingReducePct) || TierActive(Role.Structure, structureReducePct)
            || TierActive(Role.Body, bodyReducePct) || TierActive(Role.Oar, oarReducePct)
            || TierActive(Role.Sail, sailReducePct) || TierActive(Role.Rudder, rudderReducePct)
            || TierActive(Role.Wheel, wheelReducePct) || TierActive(Role.SecondaryWheel, wheelReducePct) || TierActive(Role.Flip, flipReducePct)
            || TierActive(Role.Preserve, preserveReducePct) || TierActive(Role.Detail, detailReducePct)
            || TierActive(Role.Default, defaultReducePct) || TierActive(Role.Shroud, shroudReducePct) || TierActive(Role.Turret, turretReducePct) || TierActive(Role.Gun, gunReducePct) || TierActive(Role.Window, windowReducePct) || TierActive(Role.Railing, railingReducePct) || TierActive(Role.Chain, chainReducePct) || TierActive(Role.Deck, deckReducePct) || TierActive(Role.Secondaries, secondariesReducePct)
            || TierActive(Role.Caterpillar, CaterpillarTierPct);   // static tracks only: there the dial is a tier, and a Generate on its own account
        bool twoSidedMarked = list.Any(x => x.role == Role.TwoSided);   // the ROLE: refused on the fast path. A checked group's box is inert there, like the dials
        bool geometryWork = VehicleLabRules.HasGeometryWork(FastPath, doubleSided || fixInsideOut,
            list.Any(x => x.role == Role.Flip), TwoSidedParts(list).Any(), reduceWork);
        string fastTwoSided = VehicleLabRules.TwoSidedFastPathRefusal(FastPath, twoSidedMarked);
        bool wantSailFold = sailFoldIdle && list.Any(x => x.role == Role.Sail);
        bool fastSailFold = FastPath && wantSailFold;
        bool hasModel2 = !string.IsNullOrWhiteSpace(srcFile2);   // a merge is real geometry work: two static hulls may need no spinner at all
        bool fastModel2 = FastPath && hasModel2;
        bool wantBright = Mathf.Abs(model1Bright - 1f) > 0.005f || (hasModel2 && Mathf.Abs(model2Bright - 1f) > 0.005f);   // PR #34 review P4: the documented standalone brightness must satisfy the gate
        bool wantFlagFold = flagFoldOn && list.Any(x => RidesFlagBone(x.role));   // the flag fold needs the generated Flag bone + Furl clip (a banner that is always shown makes neither)
        bool fastFlagFold = FastPath && wantFlagFold;
        // A ROLE THAT IS RIG WORK ON ITS OWN (2026-12-12, a ship with only its sails marked could not Generate): a marked
        // Sail, Flag, Rudder, Trail, Turret or Gun part makes the mesh path author a bone, a clip or a doubled mesh from
        // the mark alone, so it opens the gate like a wheel does (the one list: VehicleRigArgLine.RigWorkNamesFiles).
        // (a Rudder whose 2-sided box is unticked builds nothing: the doubled mesh was all its mark asked for)
        bool roleWork = list.Any(x => VehicleRigArgLine.IsRigWorkAlone((int)x.role, FastPath, !rudderSingleSided));
        bool canRig = FastPath ? (!fastPathOars && fastRotors == 0 && fastFlip == 0 && fastTwoSided == null && !fastWave && !fastSailFold && !fastModel2 && !fastFlagFold && fastWheels > 0)
                               : (wheels > 0 || oars > 0 || wantWave || geometryWork || roleWork || wantSailFold || hasModel2 || wantBright || wantFlagFold);
        return new GenerateGate { canRig = canRig, fastPathOars = fastPathOars, fastWave = fastWave, fastSailFold = fastSailFold, fastModel2 = fastModel2, fastFlagFold = fastFlagFold,
            wantWave = wantWave, hasModel2 = hasModel2, reduceWork = !FastPath && reduceWork, wantBright = wantBright, fastRotors = fastRotors, fastFlip = fastFlip, fastTwoSided = fastTwoSided,
            refusal = VehicleLabVerification.GenerateRefusal(FastPath, canRig, fastPathOars, fastRotors, fastFlip, fastTwoSided, fastWave, fastSailFold, fastModel2, fastFlagFold, outGlb) };
    }

    // Sanity report on the current classification, using the boxes from Probe. Generate measures the final geometry
    // and reports the bone positions when Wheel centre = Surface centroid.
    void VerifySelection()
    {
        var report = new List<(string text, string part)>();
        bool warn = false;
        var vlist = ActiveParts;   // fast path verifies the BONE marking (each wheel bone = its own cluster)
        var wheels = vlist.Where(p => FastPath ? IsWheel(p.role) : IsSpinner(p.role)).ToList();
        var turrets = vlist.Where(p => p.role == Role.Turret).ToList();

        // NOTHING SPINS, AND THAT CAN BE RIGHT (2026-12-12, user, on a ship with a sail marked: Verify "should show something
        // whenever the generate button is active"). The ✗ stays for the model the Generate button refuses - the same gate.
        var gate = Gate(vlist);
        if (gate.refusal != null) { report.Add(("✗ Generate unavailable: " + gate.refusal, null)); warn = true; }
        if (wheels.Count == 0)
        {
            if (gate.refusal == null) report.Add(("• No parts marked Wheel / Rotor / Tail rotor — nothing spins. Generate builds what is listed below.", null));
        }
        else
        {
            // Wheels cluster by PROXIMITY (tire+rim+spokes near one hub). Rotors do NOT: each role fuses to ONE hub at
            // its centroid — a rotor disc's blades are far apart but spin as one, exactly what the rig script builds.
            var clusters = new List<(Part anchor, List<Part> members)>();   // wheel hubs only (proximity)
            // a wheel's diameter from the last probe boxes: the part's largest extent - under Wheel parts = Every part its own wheel with the
            // Axle axis set, its largest extent ACROSS that axis (vehicle_rig.py's _wg_across)
            bool perPart = wheelGroup == 1 && !FastPath;
            bool forcedAxle = axisChoice >= 1 && axisChoice <= 3;
            bool acrossAxle = perPart && forcedAxle;
            float WheelDia(Part p) => !acrossAxle ? MaxDim(p) : axisChoice == 1 ? Mathf.Max(p.size.y, p.size.z) : axisChoice == 2 ? Mathf.Max(p.size.x, p.size.z) : Mathf.Max(p.size.x, p.size.y);
            foreach (var p in wheels.Where(x => IsWheel(x.role)).OrderByDescending(WheelDia))
            {
                // Wheel parts = Every part its own wheel (wheelgroup=part): no part joins another's hub - a name listed twice is still one
                // part, as in the script. Never on the fast path, where the tag is not sent.
                var home = perPart ? clusters.FirstOrDefault(cl => cl.anchor.name == p.name)
                                                        : clusters.FirstOrDefault(cl => (p.center - cl.anchor.center).magnitude <= 0.75f * MaxDim(cl.anchor));
                if (home.anchor == null) clusters.Add((p, new List<Part> { p }));
                else home.members.Add(p);
            }
            var rotorGroups = new List<(string label, List<Part> members)>();
            var mains = wheels.Where(x => x.role == Role.Rotor).ToList();
            var tails = wheels.Where(x => x.role == Role.TailRotor).ToList();
            if (mains.Count > 0) rotorGroups.Add(("main rotor", mains));
            if (tails.Count > 0) rotorGroups.Add(("tail rotor", tails));

            report.Add(($"• {wheels.Count} spinning part(s) → {clusters.Count + rotorGroups.Count} spin bone(s):", null));
            int AxleIdx(Part a) => a.size.x <= a.size.y && a.size.x <= a.size.z ? 0 : a.size.y <= a.size.z ? 1 : 2;
            if (clusters.Count > 0)
            {
                float biggest = clusters.Max(c => WheelDia(c.anchor));
                foreach (var c in clusters.Take(12))
                {
                    bool stray = !perPart && WheelDia(c.anchor) < 0.5f * biggest;
                    if (stray) warn = true;
                    report.Add(($"    wheel ⌀{WheelDia(c.anchor):0.00} at ({c.anchor.center.x:0.00}, {c.anchor.center.y:0.00}, {c.anchor.center.z:0.00}) — {c.members.Count} part(s)" +
                                (stray ? "  ⚠ small anchor — stray shard far from every wheel? (becomes its own bone)" : ""), c.anchor.name));
                }
                if (clusters.Count > 12) report.Add(($"    … and {clusters.Count - 12} more", null));
                // parts grouped on one hub turn about the BIGGEST part's centre: right for a wheel in shards, wrong for whole wheels standing close
                // together (2026-12-14, a battering ram's two axles on one bone). The report cannot tell which it is looking at; it says what to pick.
                if (!FastPath && !perPart && clusters.Any(c => c.members.Count > 1))
                    report.Add(("    Parts listed together turn about ONE centre, the biggest part's. If they are separate wheels (one orbits the other in the preview), set Wheel parts = Every part its own wheel.", null));
                if (perPart)
                    report.Add(("    Wheel parts = Every part its own wheel: no part joins another. Wheel centre sets the pivot of each bone." +
                        (acrossAxle ? " The ⌀ above uses the last probed boxes, measured across the " + AxisOptions[axisChoice] + " axle. Re-Probe after changing Orientation or part placements." : " Axle axis = Auto: the ⌀ above is each part's largest size - for an axle with its wheels that is its length; set the Axle axis."), null));
                // the positions above are the anchors' BOX centres; under Wheel centre = Surface centroid the bone is elsewhere across the axle
                if (wheelCentre == 1 && !FastPath)
                    report.Add(("    Wheel centre = Surface centroid: each wheel bone will sit at its parts' surface centroid across the axle, not at the box centre shown above (Generate prints where).", null));
                // axle-agreement + left/right-mirror are CAR geometry (paired wheels, one shared axle) — WHEELS ONLY.
                if (!forcedAxle && clusters.Select(c => AxleIdx(c.anchor)).Distinct().Count() > 1)
                { report.Add(("  ⚠ wheel anchors disagree on the axle axis — a stray cluster, or set the Axle axis override.", null)); warn = true; }
                foreach (var c in clusters)
                    if (Mathf.Abs(c.anchor.center.y) > 0.15f &&
                        !clusters.Any(o => o.anchor != c.anchor && Mathf.Abs(o.anchor.center.x - c.anchor.center.x) < 0.2f
                                                                && Mathf.Abs(o.anchor.center.y + c.anchor.center.y) < 0.2f))
                    { report.Add(($"  ⚠ wheel at ({c.anchor.center.x:0.00}, {c.anchor.center.y:0.00}) has no mirrored partner — missed the other side?", c.anchor.name)); warn = true; }
            }
            foreach (var g in rotorGroups)
            {
                var ctr = g.members.Aggregate(Vector3.zero, (a, p) => a + p.center) / g.members.Count;
                int ax = AxleIdx(g.members.OrderByDescending(MaxDim).First());
                report.Add(($"    {g.label} → 1 hub · {g.members.Count} blade part(s) at ({ctr.x:0.00}, {ctr.y:0.00}, {ctr.z:0.00}) · axle {"XYZ"[ax]}", null));
            }
            // center-in-sphere is a coarse test — run it on WHEEL clusters only. A rotor's radius engulfs the fuselage,
            // so testing "inside a rotor" would flag half the body (the earlier false 41-part warning).
            var insideParts = vlist.Where(p => !IsSpinner(p.role) &&
                    clusters.Any(c => MaxDim(p) < 0.9f * MaxDim(c.anchor) &&
                                      (p.center - c.anchor.center).magnitude <= 0.5f * MaxDim(c.anchor)))
                .OrderByDescending(MaxDim).ToList();
            if (insideParts.Count > 0)
            {
                report.Add(($"• {insideParts.Count} unmarked part(s) sit inside wheel volumes — fine if deliberate (static hub rings), else check them (largest first):", null));
                foreach (var p in insideParts.Take(150))
                    report.Add(($"      {p.name}  [{p.role}]  ⌀{MaxDim(p):0.00} at ({p.center.x:0.00}, {p.center.y:0.00}, {p.center.z:0.00})", p.name));
                if (insideParts.Count > 150) report.Add(($"      … and {insideParts.Count - 150} more (tiny)", null));
            }
        }

        // WHAT ELSE GENERATE BUILDS (2026-12-12): one line per kind of work the marks and switches ask for, as the rig reports
        // it at Generate. Mesh path only: the fast path keeps the source's skeleton and geometry and builds none of this.
        if (!FastPath)
        {
            int N(Role r) => vlist.Count(p => p.role == r);
            int nSail = N(Role.Sail), nRigging = N(Role.Rigging), nFlag = N(Role.Flag), nBanner = N(Role.Banner), nRudder = N(Role.Rudder), nTrail = N(Role.Trail), nOar = N(Role.Oar);
            int nGun = N(Role.Gun) + N(Role.Muzzle) + N(Role.Cradle), nTwoSided = TwoSidedParts(vlist).Count();
            if (nSail > 0)
                report.Add(($"• {nSail} sail part(s) on the Sail bone{(sailFoldIdle ? " and SailF1..F3 fold chain" : "")}, {(sailSingleSided ? "not doubled (the Sail row's 2-sided box is unticked: no back faces added)" : "every face two-sided")}. The Furl clip " +
                    (sailFoldIdle ? $"curls the canvas up to the yard over {Mathf.Max(1, sailFoldFrames)} frame(s)." : "flips the canvas below the keel (the idle stance, not an animation to play).") +
                    (nRigging > 0 ? $" {nRigging} rigging part(s) ride the Sail bone." : ""), null));
            if (nFlag + nBanner > 0)
            {
                var cloth = new List<string>();
                if (nFlag > 0) cloth.Add($"{nFlag} flag part(s) on the Flag bone");
                if (nBanner > 0) cloth.Add(bannerHide ? $"{nBanner} banner part(s) on the Banner bone under Flag" : $"{nBanner} banner part(s) on the Banner bone under the body");
                // what moves is what rides the Flag bone: the flags, and the banners only under "Hide banners while moving"
                bool flagsOnly = nFlag > 0 && nBanner > 0 && !bannerHide;   // beside banners that stay, say whose motion it is
                string flagMotion = nFlag == 0 && !bannerHide ? ""
                    : flagFoldOn ? (flagsOnly ? "The flag part(s) fold " : "Fold ") + $"{flagFoldDeg:0.#}° at the top hinge over {flagFoldFrames} frame(s) in the Furl clip."
                                 : (flagsOnly ? "The flag part(s) fly" : "Fly") + " at idle and strike below the keel while moving.";
                string bannerStay = nBanner > 0 && !bannerHide ? (nFlag > 0 ? " The banner part(s) are always shown, in the same place on the model (Deploy: Hide banners while moving is off)."
                                                                             : "Always shown, in the same place on the model: no clip moves them on their own (Deploy: Hide banners while moving is off).") : "";
                report.Add(($"• {string.Join(" and ", cloth)}, every face two-sided. " + flagMotion + bannerStay, null));
            }
            if (nRudder > 0) report.Add((rudderSingleSided ? $"• {nRudder} rudder part(s), not doubled (the Rudder row's 2-sided box is unticked: no back faces added)." : $"• {nRudder} rudder part(s), every face two-sided.", null));
            if (nTrail > 0)
                report.Add(($"• {nTrail} trail part(s), each on its own bone. " +
                    (trailSpreadDeg > 0.01f ? $"The Deploy clip opens them {trailSpreadDeg:0.#}° over {trailFrames} frames." : "Spread is 0: no Deploy clip."), null));
            if (nGun > 0) report.Add(($"• {nGun} gun part(s) (Gun, Muzzle, Cradle) on the Gun assembly{(turrets.Count > 0 ? ", which rides the Turret bone" : "")}. " +
                (recoilDist > 0f && N(Role.Gun) + N(Role.Muzzle) > 0 ? "Recoil adds RecoilArm and Barrel bones for the tube; Cradle stays on Gun (a zero-span tube cannot recoil)." : "One Gun bone."), null));
            if (rollBack > 0f && !FastPath) report.Add((nGun > 0
                ? $"• Roll back: when it fires, the whole model rolls back {rollBack:0.##} of the tube's length and forward again over {VehicleLabRules.RollFrames(rollFrames)} frames of the Recoil clip, on two added bones (RootRoll, RootRollBody). Wheels on the ground turn with it; a tracked vehicle keeps its wheels and tracks still."
                : "• Roll back is set, but no part is marked Gun, Muzzle or Cradle: Generate makes no roll-back and says so.", null));
            if (nOar > 0) report.Add(($"• {nOar} oar part(s): every oar gets a bone of its own and the rowing stroke goes into Spin.", null));
            if (gate.wantWave) report.Add(($"• Wave rock: roll {rockDegrees:0.##}°, pitch {rockPitchDeg:0.##}°, in Spin.", null));
            if (nTwoSided > 0) report.Add(($"• {nTwoSided} part(s) two-sided (the Two-sided role and the checked 2-sided boxes): a face whose back can be seen gets a copy facing the other way.", null));
            if (gate.hasModel2) report.Add(("• The second model is merged into the output.", null));
            // the geometry work that opens the button on its own (Double-sided has its warning further down)
            int nFlip = N(Role.Flip);
            if (nFlip > 0) report.Add(($"• {nFlip} part(s) marked Flip: their winding is reversed once at export.", null));
            if (fixInsideOut) report.Add(("• Fix inside-out faces is on: the parts the list marks get their winding corrected.", null));
            if (gate.reduceWork) report.Add(("• Reduce dials are active: the statistics below project each role's vertices." + (keepTexture.Length > 0 ? " The texture is kept in place on the groups whose texture box is ticked: their vertex counts can come out higher or lower than projected." : ""), null));
            if (gate.wantBright) report.Add(($"• Brightness is changed: first model ×{model1Bright:0.##}{(gate.hasModel2 ? $", second model ×{model2Bright:0.##}" : "")}.", null));
        }

        // INTERIOR parts (probe's escape-ray verdict) still baked in: provably invisible from outside, so any that
        // aren't Ignored are pure wasted vertex budget. Listed clickable, biggest waste first. Silent when the probe
        // predates the visibility feature (vis == -1 everywhere) or on the fast path (bones carry no verdict).
        var interiorKept = vlist.Where(p => p.vis == 0 && p.role != Role.Ignore).OrderByDescending(p => p.verts).ToList();
        if (interiorKept.Count > 0)
        {
            warn = true;
            report.Add(($"⚠ {interiorKept.Count} interior part(s) not Ignored — provably invisible, {interiorKept.Sum(p => p.verts)} verts still baked in:", null));
            foreach (var p in interiorKept.Take(60))
                report.Add(($"      {p.name}  [{p.role}]  {p.verts} verts", p.name));
            if (interiorKept.Count > 60) report.Add(($"      … and {interiorKept.Count - 60} more", null));
        }

        if (!FastPath && turrets.Count > 0)
        {
            var cen = turrets.Aggregate(Vector3.zero, (a, p) => a + p.center) / turrets.Count;
            report.Add(($"• {turrets.Count} turret part(s) on one Turret bone at ({cen.x:0.00}, {cen.y:0.00}, {cen.z:0.00}).", null));
            var far = turrets.Where(p => (p.center - cen).magnitude > 1.5f).ToList();
            if (far.Count > 0)
            {
                warn = true;
                report.Add(($"  ⚠ {far.Count} turret part(s) far from the turret centroid — accidental marks?", null));
                foreach (var p in far.Take(8))
                    report.Add(($"      {p.name} at ({p.center.x:0.00}, {p.center.y:0.00}, {p.center.z:0.00})", p.name));
                if (far.Count > 8) report.Add(($"      … and {far.Count - 8} more", null));
            }
        }

        int undecided = vlist.Count(p => p.role == Role.Default);
        int edge = vlist.Count(p => p.role == Role.Edgecase);
        if (undecided > 0) { report.Add(($"⚠ {undecided} part(s) still undecided (Default).", null)); warn = true; }
        if (edge > 0) report.Add(($"• {edge} Edgecase part(s) — rig static (like Body), safe.", null));
        bool backs = doubleSided && !FastPath;
        if (backs)
        {
            report.Add(("⚠ Double-sided (fix see-through parts) is on. The rig adds back faces to eligible parts. Mark individual see-through parts Two-sided to limit this cost.", null));
            warn = true;
        }
        if (!warn) report.Add(("Looks sane — ready to generate the rig.", null));

        // STATISTICS (2026-09-06 user request: "when I press verify I expect it to list all statistics like
        // vertices"): per-role part and vertex totals from the probe data, with the source-reduce dials applied
        // as a PROJECTION. Raw mesh counts are separate from source-bone rows; only Generate and the bake know
        // the shipped counts after geometry work.
        {
            report.Add(("", null));
            report.Add(("— Statistics (probe and projected vertices) —", null));
            // RAW COUNTS (2026-12-12, user: "it should tell the amount of raw vertices and quads in the verify dialog"): what the probe
            // read, before any dial. A quad is the unit of the game's draw ceiling; the estimate is the bake's own (QuadEstimate), on
            // the probe's triangles. A part without counts gets no number: the line says how many and how to count them.
            var rawCounts = RawCounts();
            {
                var raw = (FastPath ? parts : vlist.Where(p => p.role != Role.Ignore)).ToList();   // the fast path exports every mesh part as it is
                long rawV = raw.Sum(p => (long)p.verts);
                int uncounted = raw.Count(p => !rawCounts.ContainsKey(p.name));
                if (raw.Count > 0 && uncounted == 0)
                {
                    long rawT = raw.Sum(p => (long)rawCounts[p.name].tris), rawQ = raw.Sum(p => (long)rawCounts[p.name].quads);
                    report.Add(($"  RAW model (as probed, before any dial{(FastPath ? "" : "; Ignore parts left out")}): {rawV:N0} verts, {rawT:N0} triangles, ~{rawQ:N0} quads — " +
                                $"{(double)rawQ / QuadEstimate.EngineQuadCeiling:0.0}x the engine's normal {QuadEstimate.EngineQuadCeiling:N0}-quad per-unit budget. " +
                                "The game counts quads: two triangles that share an edge make one, a triangle on its own costs a whole one. An estimate of the file as it is; what Generate writes can count more, and the bake reports the real count.", null));
                }
                else if (raw.Count > 0)
                    report.Add(($"  RAW model: {rawV:N0} verts. Triangles and quads are not counted for {uncounted} of {raw.Count} part(s): press Probe parts " +
                                "(a probe that ran in Blender does not count them, and a loaded recipe has none until it is probed).", null));
            }
            if (FastPath)
                report.Add(("  Source-skeleton fast path: all source meshes are kept. Bone roles do not delete geometry, and reduce dials and automatic back faces are inactive. Raw geometry totals are shown above.", null));
            else
            {
                float DialFor(Role r) => ReduceDialOf(r);
                long totalV = 0, totalProj = 0, doubledV = 0; bool treadUnknown = false;
                var twoSidedGroups = TwoSidedGroupRoles();
                bool hasSelectiveBackFaces = false;
                bool movingTreads = !FastPath && !TreadsStatic;
                bool treadMeasured = movingTreads && treadMeasureIn > 0
                    && treadMeasureCount == vlist.Count(p => p.role == Role.Caterpillar)
                    && treadMeasureKey == TreadMeasurementKey();
                foreach (var grp in vlist.Where(p => p.role != Role.Ignore).GroupBy(p => p.role).OrderByDescending(g => g.Sum(p => (long)p.verts)))
                {
                    long v = grp.Sum(p => (long)p.verts);
                    float dial = DialFor(grp.Key);
                    // as the backends read the dial: active past half a percent either way, a weld tier below zero ADDS (at most that
                    // many percent more - a ceiling, and on the probe's raw count where the tier counts welded vertices)
                    bool rope = IsRopeTier(grp.Key), active = DialActive(grp.Key, dial), adds = active && dial < 0;
                    long proj = VehicleLabRules.ProjectedVerts(v, rope, dial);
                    string line = $"  {grp.Key}: {grp.Count()} part(s), {v:N0} verts" + VehicleLabVerification.RawMeshCountsSuffix(FastPath, grp.Select(p => p.name), rawCounts)
                        + (adds ? $" → at most ~{proj:N0} at {dial:0}% (vertices added; a ceiling on the probe's count - the Generate log has the welded one)" : active ? $" → ~{proj:N0} at {dial:0}% reduce" : "");
                    // THE TREAD STEP (2026-12-07): it rebuilds the Caterpillar band after the dials - a count only a Generate measures
                    if (grp.Key == Role.Caterpillar && movingTreads)
                    {
                        if (treadMeasured)
                        {
                            proj = treadMeasureOut;
                            line += $" → {proj:N0} after the tread step ({treadMeasureIn:N0} → {treadMeasureOut:N0} measured at the last Generate, {treadMeasureAt})";
                        }
                        else
                        {
                            treadUnknown = true;
                            line += " — Generate with the current settings to measure the tread step.";
                        }
                        if (CaterpillarDialActive)
                        {
                            line += $" Caterpillar reduce {CaterpillarPct:0}%";
                            if (treadMode != 1)
                                line += " is inactive on the conveyor. Pick Rigid links or Static tracks to reduce the tread.";
                            else if (!treadMeasured)
                                line += treadLinkCount > 0 ? " applies to each tread’s template link (Links per track cuts every tread)." : " applies to treads with a measurable link pitch.";
                            else if (treadMeasureRigidCount == 0)
                                line += " was skipped because no tread had a measurable link pitch.";
                            else if (treadMeasureRigidCount < treadMeasureCount)
                                line += $" ran on {treadMeasureRigidCount} of {treadMeasureCount} treads. The others had no measurable link pitch.";
                            else
                                line += " ran on each tread’s template link.";
                        }
                    }
                    var role = grp.Key;
                    if (VehicleRigArgLine.IsTwoSided((int)role, false, twoSidedGroups))
                        hasSelectiveBackFaces = true;
                    else if (role == Role.Sail ? !sailSingleSided
                        : role == Role.Rudder ? !rudderSingleSided
                        : IsFlag(role) || (backs && role != Role.Oar && role != Role.Preserve))
                        doubledV += proj;
                    totalV += v; totalProj += proj;
                    report.Add((line, null));
                }
                long ignored = vlist.Where(p => p.role == Role.Ignore).Sum(p => (long)p.verts);
                if (ignored > 0) report.Add(($"  Ignore: {vlist.Count(p => p.role == Role.Ignore)} part(s), {ignored:N0} verts DELETED at generate", null));
                if (doubledV > 0)
                {
                    report.Add(($"  Full back-face copies add ~{doubledV:N0} projected verts.", null));
                    totalProj += doubledV;
                }
                report.Add(($"  TOTAL: {totalV:N0} verts → projected ~{totalProj:N0}"
                            + $"{(treadUnknown ? " before the tread step" : "")}. {(hasSelectiveBackFaces ? "Selective Two-sided faces can add vertices. " : "")}"
                            + "The Generate log reports the geometry sent to export.", null));
            }
        }

        Debug.Log("[VehicleLab] Verify:\n" + string.Join("\n", report.Select(r => r.text)));
        VerifyReportWindow.Open(this, report, warn);
        status = (warn ? "Verify: warnings (report window / Console). " : "Verify: looks sane. ") + report[0].text;
    }

    // "Show" in the report jumps the Lab to the part — preview highlight AND the list row (selected + scrolled
    // into view), so it can be reclassified on the spot. If the current sliders/filter hide the part, they are
    // relaxed just enough for its row to exist. Non-modal by design: the report stays readable while working.
    internal void FocusPart(string name)
    {
        var p = ActiveParts.FirstOrDefault(x => x.name == name);
        if (p != null)
        {
            if (p.verts < minVerts) minVerts = Mathf.Max(1, p.verts);
            if (MaxDim(p) < minPartSize) minPartSize = 0f;
            if (p.center.z < minHeight) minHeight = p.center.z;
            if (p.center.z > maxHeight) maxHeight = p.center.z;
            if (p.center.y < minWidth) minWidth = p.center.y;
            if (p.center.y > maxWidth) maxWidth = p.center.y;
            if (!MatchesFilter(p.role)) partFilter = 0;
            int idx = ActiveParts.Where(x => VisiblePart(x) && MatchesFilter(x.role) && MatchesVis(x)).ToList().FindIndex(x => x.name == name);
            if (idx >= 0) partsScroll.y = Mathf.Max(0f, idx * 20f - 120f);
        }
        SelectPart(name);
        Repaint();
    }

    class VerifyReportWindow : EditorWindow
    {
        VehicleLabWindow lab; List<(string text, string part)> rows; Vector2 scroll;
        string activePart;   // the row whose Show was pressed last — highlighted, so the reading position is never lost
        // Unity restores the utility window's saved rect and updates its screen position before OnGUI.
        // Moving between display scales can resize the window in points, so retain the original size
        // until it settles. Only Layout events spend a retry.
        Rect? placeBy;
        Rect placeAt;
        Vector2? placeSize;
        int placeTries;
        public static void Open(VehicleLabWindow lab, List<(string text, string part)> rows, bool warn)
        {
            // NO WINDOW WITHOUT A GRAPHICS DEVICE (2026-12-18): an editor started with -nographics (the batch drills) still "shows"
            // the window, with an empty rect, and Unity saves that rect in the editor's preferences, which every project shares:
            // one run of tools/vehiclerig_unity_generate_drill.sh left the user's report at 0,0 0x0. The report is in the log.
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Rect by = lab.position;
            var w = GetWindow<VerifyReportWindow>(utility: true, title: warn ? "Verify — warnings" : "Verify — looks sane", focus: true);
            w.lab = lab; w.rows = rows; w.activePart = null;
            w.minSize = new Vector2(520, 220);
            // Repeat presses at the same spot let the move settle. A new Lab position gets a fresh target.
            if (w.placeBy != by) { w.placeBy = by; w.placeTries = 0; }
            w.Repaint();
        }
        const int PlaceDraws = 5;   // four sets, and a fifth draw that only looks
        // Unity's own fit, the one it gives a window it opens: it knows the title bar and the taskbar, which the screen's bounds
        // do not show (the drill: a report clamped to the bottom of the bounds had its last 48 points under the taskbar). An
        // internal of the editor, so asked for by name; without it the rect stays as the rule gave it.
        static Rect FitToScreen(Rect r)
        {
            try
            {
                var fit = typeof(EditorWindow).Assembly.GetType("UnityEditor.ContainerWindow")?.GetMethod("FitRectToScreen",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                    null, new[] { typeof(Rect), typeof(bool), typeof(bool) }, null);
                if (fit != null && fit.Invoke(null, new object[] { r, true, false }) is Rect fitted && fitted.width > 0f && fitted.height > 0f) return fitted;
            }
            catch (Exception) { }
            return r;
        }
        void PlaceOnTheLabsScreen(Rect by)
        {
            Rect at = position;
            if (placeTries == 0)
            {
                Rect screen = UnityEditorInternal.InternalEditorUtility.GetBoundsOfDesktopAtPoint(by.center);
                Vector2 size = placeSize ?? at.size;
                var to = VehicleLabVerification.ReportPlace((by.x, by.y, by.width, by.height), (at.x, at.y, size.x, size.y),
                    (screen.x, screen.y, screen.width, screen.height), keepParked: !placeSize.HasValue);
                placeAt = new Rect(to.x, to.y, to.w, to.h);
                if (placeAt != at)
                {
                    placeSize = size;
                    placeAt = FitToScreen(placeAt);
                }
                placeTries = PlaceDraws;
            }
            bool there = Mathf.Abs(at.x - placeAt.x) <= 1f && Mathf.Abs(at.y - placeAt.y) <= 1f
                      && Mathf.Abs(at.width - placeAt.width) <= 1f && Mathf.Abs(at.height - placeAt.height) <= 1f;
            if (there || --placeTries == 0)
            {
                placeBy = null;
                placeSize = null;
                placeTries = 0;
                return;
            }
            position = placeAt; Repaint();
        }
        void OnGUI()
        {
            if (rows == null) { Close(); return; }   // stale after a domain reload — just re-run Verify
            if (placeBy is Rect by && Event.current.type == EventType.Layout) PlaceOnTheLabsScreen(by);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            var wrap = new GUIStyle(EditorStyles.label) { wordWrap = true };
            var wrapActive = new GUIStyle(wrap) { fontStyle = FontStyle.Bold };
            wrapActive.normal.textColor = new Color(1f, 0.85f, 0.1f);   // matches the preview highlight tint
            foreach (var r in rows)
            {
                bool active = r.part != null && r.part == activePart;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField((active ? "▶ " : "") + r.text, active ? wrapActive : wrap);
                    if (r.part != null && lab != null && GUILayout.Button("Show", GUILayout.Width(48)))
                    { activePart = r.part; lab.FocusPart(r.part); }
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }

    // Reset EVERY piece of session state to its declared default. Deliberately exhaustive: a half-reset is the
    // bug this button exists to kill (stale bone rows silently kept the SKM fast path on for an unrigged model).
    void NewModel()
    {
        generateRoute = "";
        srcFile = ""; outGlb = ""; lastOutGlb = ""; loadedRecipe = ""; recipeReadThisSession = false; savedRecipeJson = "";
        parts.Clear(); boneParts.Clear(); useSourceRig = false; probedSourceStamp = ""; autoReprobeBlockers.Clear(); SetRawCounts(null);
        frames = 15; degrees = -360f; axisChoice = 0;
        treadAdvCells = 3; treadCellsPerLink = 4f; tracksStatic = false; treadMode = 1; treadFollowWheels = true; treadLinkCount = 0; wheelCentre = 0; wheelGroup = 0;
        rockDegrees = 0f; rockFrames = 120; rockAxisChoice = 0; rockHeading = 0f; rockPitchDeg = 2.4f; rockRollCycles = 1; rockPitchCycles = 1; rockPitchPhase = 90f; waveEnabled = false; foldSpin = true; foldWave = false; foldOrient = false; foldParts = true; foldOars = false; foldReduce = false; foldTrails = false; modelRot = Vector3.zero;
        // 0.5.4/0.5.5 fields (review find 2026-09-06: "new model" silently carried a 95% reduce or a tuned
        // stroke into the next model) — reset to the live defaults, same values as a fresh window.
        doubleSided = false; fixInsideOut = false; sailSingleSided = false; rudderSingleSided = false; bannerHide = false; keepTexture = "";
        oarSweepDeg = 24f; oarDipDeg = 18f; oarFrames = 24; oarBladeRollDeg = 0f; oarLiftDeg = 0f; oarRakeDeg = 0f; oarPivotPct = 30f; oarLengthPct = 100f;
        riggingReducePct = 75f; structureReducePct = 50f; bodyReducePct = 0f; oarReducePct = 0f; sailReducePct = 0f; rudderReducePct = 0f; wheelReducePct = 0f; flipReducePct = 0f; preserveReducePct = 0f; defaultReducePct = 0f; detailReducePct = 0f; shroudReducePct = 0f; turretReducePct = 0f; gunReducePct = 0f; windowReducePct = 0f; railingReducePct = 0f; chainReducePct = 0f; deckReducePct = 0f; secondariesReducePct = 0f; caterpillarReducePct = 0f; defaultTwoSided = shroudTwoSided = railingTwoSided = chainTwoSided = turretTwoSided = windowTwoSided = structureTwoSided = bodyTwoSided = deckTwoSided = detailTwoSided = gunTwoSided = secondariesTwoSided = false; sailFoldIdle = false; sailFoldFrames = 12; sailFoldAngleDeg = 270f; sailFoldReverse = false; sailFoldSag = 0f; flagFoldOn = false; flagFoldDeg = 0f; flagFoldFrames = 12; srcFile2 = ""; model2Off = Vector3.zero; model2Rot = Vector3.zero; model2Scale = Vector3.one; model1Bright = 1f; model2Bright = 1f;
        // …and the pre-0.5.4 generation dials the reset had ALWAYS skipped (review round 2): a tuned trail
        // spread, gun trunnion, recoil or tail-rotor trim silently carried into the next model too.
        spinEnabled = true; trailSpreadDeg = 35f; trailFrames = 12; gunPivot = 0.5f; gunDeployElev = 0f;
        recoilDist = 0f; recoilFrames = 16; recoilLead = 0; rollBack = 0f; rollFrames = VehicleLabRules.RollFramesDefault; tailAxisChoice = 0; tailYawAdj = 0f; tailPitchAdj = 0f;
        minVerts = 50; minPartSize = 0f; minHeight = -999f; maxHeight = 999f; minWidth = -999f; maxWidth = 999f; minFlatPct = 0f;
        partFilter = 0; selectedPart = ""; partsScroll = Vector2.zero; previewPan = Vector2.zero;
        DestroyPreview();
        status = "New model: pick a Raw model, then Probe parts. (Wheels optional — a floating unit just needs a Wave rock amplitude.)";
        GUI.FocusControl(null);
        Repaint();
    }

    // WATERLINE / HORIZON GRID: a level reference at the model's base so "is it straight?" is answerable by eye —
    // straightening has nothing to judge against otherwise. Submitted as a LINE MESH through the preview camera
    // (pru.DrawMesh before cam.Render()), NOT as immediate GL after it: raw GL there inherits the GUI matrices and
    // the current render target, so the first attempt drew nothing visible. The centre line runs along +X — the
    // axis the rig treats as forward — and is brighter, so heading reads as well as level.
    static Material lineMat;
    Mesh waterMesh; Vector4 waterKey = Vector4.zero;
    void SubmitWaterline(float radius)
    {
        if (!showWaterline || pru == null) return;
        if (lineMat == null)
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return;
            lineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            lineMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMat.SetInt("_ZWrite", 0);
        }
        float half = Mathf.Max(radius * 1.8f, 0.5f);
        float y = bounds.center.y - bounds.extents.y;   // the model's lowest point = where it meets the water
        var c = bounds.center;
        var key = new Vector4(half, y, c.x, c.z);
        if (waterMesh == null || key != waterKey)
        {
            waterKey = key;
            if (waterMesh == null) waterMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            waterMesh.Clear();
            const int Lines = 6;                       // per side of centre
            float step = half / Lines;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var idx = new List<int>();
            var faint = new Color(0.45f, 0.62f, 0.75f, 0.30f);
            for (int i = -Lines; i <= Lines; i++)
            {
                float o = i * step;
                bool axis = i == 0;
                AddLine(verts, cols, idx, new Vector3(c.x - half, y, c.z + o), new Vector3(c.x + half, y, c.z + o),
                        axis ? new Color(0.55f, 0.85f, 1f, 0.95f) : faint);
                AddLine(verts, cols, idx, new Vector3(c.x + o, y, c.z - half), new Vector3(c.x + o, y, c.z + half),
                        axis ? new Color(0.55f, 0.85f, 1f, 0.5f) : faint);
            }
            waterMesh.SetVertices(verts);
            waterMesh.SetColors(cols);
            waterMesh.SetIndices(idx.ToArray(), MeshTopology.Lines, 0);
        }
        pru.DrawMesh(waterMesh, Matrix4x4.identity, lineMat, 0);
    }
    // A bright WORLD-HORIZONTAL cross at the model's top (rotor height): the rotor is level when its blade bar runs
    // parallel to this line. Unlike the waterline grid (at the bottom), it sits right at the rotor for a direct compare.
    Mesh levelMesh; Vector4 levelKey = Vector4.zero;
    void SubmitLevelLine(float radius)
    {
        if (!showLevelLine || pru == null) return;
        if (lineMat == null)
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) return;
            lineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            lineMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            lineMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            lineMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            lineMat.SetInt("_ZWrite", 0);
        }
        float half = Mathf.Max(radius * 1.9f, 0.5f);
        float y = bounds.center.y + bounds.extents.y * 0.92f;   // near the top = rotor height
        var c = bounds.center;
        var key = new Vector4(half, y, c.x, c.z);
        if (levelMesh == null || key != levelKey)
        {
            levelKey = key;
            if (levelMesh == null) levelMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
            levelMesh.Clear();
            var verts = new List<Vector3>(); var cols = new List<Color>(); var idx = new List<int>();
            var col = new Color(1f, 0.82f, 0.15f, 0.95f);   // bright amber, dead horizontal
            AddLine(verts, cols, idx, new Vector3(c.x - half, y, c.z), new Vector3(c.x + half, y, c.z), col);
            AddLine(verts, cols, idx, new Vector3(c.x, y, c.z - half), new Vector3(c.x, y, c.z + half), col);
            levelMesh.SetVertices(verts); levelMesh.SetColors(cols);
            levelMesh.SetIndices(idx.ToArray(), MeshTopology.Lines, 0);
        }
        pru.DrawMesh(levelMesh, Matrix4x4.identity, lineMat, 0);
    }
    static void AddLine(List<Vector3> v, List<Color> c, List<int> i, Vector3 a, Vector3 b, Color col)
    {
        i.Add(v.Count); i.Add(v.Count + 1);
        v.Add(a); v.Add(b); c.Add(col); c.Add(col);
    }

    // A collapsible section header — the Sound Studio's, so both windows read the same. Uses Foldout (not
    // BeginFoldoutHeaderGroup) so there is no strict End pairing to balance, with a RIGHT-ALIGNED grey summary
    // shown only WHILE FOLDED: a collapsed window still says at a glance which sections carry a configuration.
    static GUIStyle sectionSummaryStyle;
    static bool Section(ref bool state, string title, string summary = null)
    {
        EditorGUILayout.Space(4);
        var rect = GUILayoutUtility.GetRect(1, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
        state = EditorGUI.Foldout(rect, state, title, true, EditorStyles.foldoutHeader);
        if (!state && !string.IsNullOrEmpty(summary))
        {
            if (sectionSummaryStyle == null)
                sectionSummaryStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, normal = { textColor = new Color(0.55f, 0.75f, 0.55f) } };
            var r2 = rect; r2.xMin = rect.xMin + rect.width * 0.35f;
            GUI.Label(r2, summary, sectionSummaryStyle);
        }
        return state;
    }

    // The one place the window state becomes a Recipe — Save writes it, and the discard-dialog dirty check
    // compares it against the file on disk. A field added to the DTO but not here is caught by the hand-list
    // round-trip gate, same as before the extraction.
    Recipe BuildRecipe() => new Recipe
    {
        generateRoute = generateRoute,
        srcFile = srcFile, outGlb = outGlb, frames = frames, axisChoice = axisChoice, minVerts = minVerts, degrees = degrees,
        parts = parts, boneParts = boneParts, useSourceRig = useSourceRig, treadAdvCells = treadAdvCells, treadCellsPerLink = treadCellsPerLink,
        // orientation + tread isolation + wave rock — the rest of what the bake command consumes
        keepTexture = keepTexture, reduceKeepTexture = false,   // the old key is read, never written
        tracksStatic = tracksStatic, treadMode = treadMode, treadFollowWheels = treadFollowWheels, treadLinkCount = VehicleLabRules.TreadLinkCount(treadLinkCount), wheelCentre = wheelCentre, wheelGroup = wheelGroup, spinEnabled = spinEnabled, doubleSided = doubleSided, fixInsideOut = fixInsideOut, sailSingleSided = sailSingleSided, rudderSingleSided = rudderSingleSided, oarSweepDeg = oarSweepDeg, oarDipDeg = oarDipDeg, oarFrames = oarFrames, oarBladeRollDeg = oarBladeRollDeg, oarLiftDeg = oarLiftDeg, oarRakeDeg = oarRakeDeg, oarPivotPct = oarPivotPct, oarLengthPct = oarLengthPct, riggingReducePct = riggingReducePct, structureReducePct = structureReducePct, bodyReducePct = bodyReducePct, oarReducePct = oarReducePct, sailReducePct = sailReducePct, rudderReducePct = rudderReducePct, wheelReducePct = wheelReducePct, flipReducePct = flipReducePct, preserveReducePct = preserveReducePct, detailReducePct = detailReducePct, defaultReducePct = defaultReducePct, shroudReducePct = shroudReducePct, turretReducePct = turretReducePct, gunReducePct = gunReducePct, windowReducePct = windowReducePct, railingReducePct = railingReducePct, chainReducePct = chainReducePct, deckReducePct = deckReducePct, secondariesReducePct = secondariesReducePct, caterpillarReducePct = caterpillarReducePct, defaultTwoSided = defaultTwoSided, shroudTwoSided = shroudTwoSided, railingTwoSided = railingTwoSided, chainTwoSided = chainTwoSided, turretTwoSided = turretTwoSided, windowTwoSided = windowTwoSided, structureTwoSided = structureTwoSided, bodyTwoSided = bodyTwoSided, deckTwoSided = deckTwoSided, detailTwoSided = detailTwoSided, gunTwoSided = gunTwoSided, secondariesTwoSided = secondariesTwoSided, sailFoldIdle = sailFoldIdle, sailFoldFrames = sailFoldFrames, sailFoldAngleDeg = sailFoldAngleDeg, sailFoldReverse = sailFoldReverse, sailFoldSag = sailFoldSag, flagFoldOn = flagFoldOn, flagFoldDeg = flagFoldDeg, flagFoldFrames = flagFoldFrames, bannerHide = bannerHide, srcFile2 = srcFile2, model2Off = model2Off, model2Rot = model2Rot, model2Scale = 1f, model2ScaleXYZ = model2Scale, model1Bright = model1Bright, model2Bright = model2Bright, tailAxisChoice = tailAxisChoice, tailYawAdj = tailYawAdj, tailPitchAdj = tailPitchAdj, modelRot = modelRot, waveEnabled = waveEnabled,
        trailSpreadDeg = trailSpreadDeg, trailFrames = trailFrames, gunPivot = gunPivot, gunDeployElev = gunDeployElev, recoilDist = recoilDist, recoilFrames = recoilFrames, recoilLead = recoilLead, rollBack = rollBack, rollFrames = VehicleLabRules.RollFrames(rollFrames),
        rockDegrees = rockDegrees, rockFrames = rockFrames, rockAxisChoice = rockAxisChoice, rockHeading = rockHeading,
        rockPitchDeg = rockPitchDeg, rockRollCycles = rockRollCycles, rockPitchCycles = rockPitchCycles, rockPitchPhase = rockPitchPhase,
    };

    // DIRTY CHECK (2026-09-12, user: "when I save the current model, it still shows this message — it should
    // verify if the last changes were actually saved"): CLEAN = the current window state serializes byte-
    // identically to the SNAPSHOT taken at the last Save/Load. Comparing against the snapshot rather than a
    // re-read of the disk file (PR #33 review) makes load-time normalization invisible to the check: the
    // guards in LoadRecipeFromPath run BEFORE the snapshot is taken, so an untouched session is clean even
    // when the file on disk carries values those guards rewrite. Any real difference — a role changed, a
    // dial moved, a new part probed — reads as dirty.
    bool RecipeIsSavedClean()
    {
        try { return !string.IsNullOrEmpty(savedRecipeJson) && JsonUtility.ToJson(BuildRecipe()) == savedRecipeJson; }
        catch { return false; }   // serialization failure = assume dirty — the dialog is the safe direction
    }

    // The batch Unity drill answers Save's dialogs through these seams.
    internal Func<string, string, string, string, int> askOtherModel;
    internal Func<string, string, bool> confirmOverwrite;

    VehicleLabRecipeRules.Choice AskOtherModel(string loaded, string loadedSource, string source, string newName)
    {
        if (askOtherModel != null) return (VehicleLabRecipeRules.Choice)askOtherModel(loaded, loadedSource, source, newName);
        string message =
            (loadedSource == null ? $"The loaded recipe '{loaded}' has no readable Raw model path.\n"
                                  : $"The loaded recipe '{loaded}' was saved for\n    {loadedSource}\n") +
            $"Raw model is now\n    {(string.IsNullOrWhiteSpace(source) ? "(empty)" : source)}\n\n" +
            $"Re-point: '{loaded}.json' takes this model. Its old state is kept in a separate backup.\n\n" +
            $"New recipe: save as '{newName}.json' and leave '{loaded}' as it is.";
        // the buttons come from the rule that names the answers: DisplayDialogComplex returns ok 0, cancel 1, alt 2
        return (VehicleLabRecipeRules.Choice)EditorUtility.DisplayDialogComplex("The loaded recipe is for another model file", message,
            VehicleLabRecipeRules.Button((VehicleLabRecipeRules.Choice)0), VehicleLabRecipeRules.Button((VehicleLabRecipeRules.Choice)1), VehicleLabRecipeRules.Button((VehicleLabRecipeRules.Choice)2));
    }

    bool ConfirmOverwrite(string title, string message, string yes = "Overwrite")
        => confirmOverwrite != null ? confirmOverwrite(title, message) : EditorUtility.DisplayDialog(title, message, yes, "Cancel");

    // Keep the exact bytes for recovery, including files with malformed JSON. CheckedReplace compares the decoded text
    // using the same BOM detection as File.ReadAllText.
    static byte[] ReadRecipeForSave(string path, out string text)
    {
        text = null;
        if (!File.Exists(path)) return null;
        byte[] bytes = File.ReadAllBytes(path);
        using (var reader = new StreamReader(new MemoryStream(bytes))) text = reader.ReadToEnd();
        return bytes;
    }

    static RecipeHead RecipeHeadForSave(string text)
    {
        if (text == null) return null;
        try { return JsonUtility.FromJson<RecipeHead>(text); }
        catch (ArgumentException) { return null; }
    }

    void SaveRecipe()
    {
        try { SaveRecipeToDisk(); }
        catch (Exception e)
        {
            status = "Recipe save failed: " + e.Message;
            Debug.LogError("[VehicleLab] " + status);
        }
    }

    void SaveRecipeToDisk()
    {
        string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, RecipesDir);
        Directory.CreateDirectory(dir);
        string PathFor(string file) => Path.Combine(dir, file);
        bool PathTaken(string file) => File.Exists(PathFor(file)) || Directory.Exists(PathFor(file));

        string wasLoaded = loadedRecipe;
        string loadedText = null;
        byte[] loadedBytes = string.IsNullOrEmpty(wasLoaded) ? null : ReadRecipeForSave(PathFor(wasLoaded + ".json"), out loadedText);
        var loadedHead = RecipeHeadForSave(loadedText);
        bool changed = loadedBytes != null &&
            (string.IsNullOrWhiteSpace(loadedHead?.srcFile) || VehicleLabRecipeRules.SourceChanged(wasLoaded, loadedHead.srcFile, srcFile));
        bool newRecipe = false;
        string name = string.IsNullOrEmpty(wasLoaded) ? VehicleLabRecipeRules.OwnName(srcFile) : wasLoaded;
        if (changed)
        {
            string newName = VehicleLabRecipeRules.NewRecipeName(wasLoaded, srcFile, PathTaken);
            var choice = AskOtherModel(wasLoaded, loadedHead?.srcFile, srcFile, newName);
            if (choice != VehicleLabRecipeRules.Choice.NewRecipe && choice != VehicleLabRecipeRules.Choice.Repoint)
            {
                status = "Save cancelled. No recipe was written.";
                return;
            }
            newRecipe = choice == VehicleLabRecipeRules.Choice.NewRecipe;
            if (newRecipe) name = newName;
        }
        else
        {
            // THE SAME LOSS BY ANOTHER ROAD (second review, 2026-12-02): the Barbaros probed, then Raw model put back to the
            // Centurion's path. Recipe and window agree, so the question above is not asked - and the Centurion's recipe
            // would take the Barbaros' parts. The probe knows which file its parts came from.
            string probedFrom = VehicleLabRecipeRules.ProbedFromAnother(probedSourceStamp, srcFile);
            if (probedFrom != null && !ConfirmOverwrite("Save parts probed from another file?",
                    $"The parts in this window were probed from\n    {probedFrom}\nbut Raw model is now\n    {(string.IsNullOrWhiteSpace(srcFile) ? "(empty)" : srcFile)}\n\n" +
                    "Saving stores that file's parts and roles in a recipe for this one. Cancel and press Probe to list this model's " +
                    "own parts first (roles carry over by name), or save them as they are.", "Save anyway"))
            {
                status = "Save cancelled. The parts were probed from " + probedFrom + ", not from Raw model; Probe first. No recipe was written.";
                return;
            }
        }

        string path = PathFor(name + ".json");
        string previousText = loadedText;
        byte[] previousBytes = loadedBytes;
        if (newRecipe || string.IsNullOrEmpty(wasLoaded))
            previousBytes = ReadRecipeForSave(path, out previousText);
        if (previousBytes != null && (!recipeReadThisSession || newRecipe || string.IsNullOrEmpty(wasLoaded)) &&
            !ConfirmOverwrite("Overwrite saved recipe?",
                $"'{name}.json' already exists. Overwrite it with the current window state? " +
                $"The old recipe is kept as '{name}.json.bak~'."))
        {
            status = "Save cancelled. No recipe was written.";
            return;
        }

        if (previousBytes != null &&
            (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(previousBytes)))
        {
            status = "Save stopped because the recipe changed on disk. Review it before saving again.";
            return;
        }

        var recipe = BuildRecipe();
        bool outputChanged = newRecipe && !string.IsNullOrWhiteSpace(loadedHead?.outGlb) &&
            VehicleLabRecipeRules.SameSource(loadedHead.outGlb, recipe.outGlb);
        if (outputChanged)
        {
            string source = (srcFile ?? "").Trim().Trim('"').Replace((char)92, '/');
            string folder = source.Substring(0, source.LastIndexOf('/') + 1);
            recipe.outGlb = folder + name + "_Spin.glb";
            if (VehicleLabRecipeRules.SameSource(loadedHead.outGlb, recipe.outGlb))
                recipe.outGlb = folder + name + "_2_Spin.glb";
        }

        string backup = null; bool keptBak = false;
        if (previousBytes != null)
        {
            var previousHead = newRecipe || string.IsNullOrEmpty(wasLoaded) ? RecipeHeadForSave(previousText) : loadedHead;
            // A file that does not parse at all (damaged, conflict markers, empty) always gets a separate copy and does NOT
            // replace the .bak~ (second review, 2026-12-02): the .bak~ may be the recipe's last good state, and the copy
            // beside it already holds the damaged bytes.
            bool unreadable = previousHead == null;
            if (unreadable || (changed && !newRecipe) ||
                (newRecipe && (string.IsNullOrWhiteSpace(previousHead?.srcFile) || !VehicleLabRecipeRules.SameSource(previousHead.srcFile, srcFile))))
            {
                backup = VehicleLabRecipeRules.RepointBackupName(name, previousHead?.srcFile, PathTaken);
                using (var stream = new FileStream(PathFor(backup), FileMode.CreateNew, FileAccess.Write))
                    stream.Write(previousBytes, 0, previousBytes.Length);
            }
            keptBak = unreadable && File.Exists(path + ".bak~");
            if (!keptBak) File.WriteAllBytes(path + ".bak~", previousBytes);
        }

        // If a file appeared or was changed during a dialog, stop instead of overwriting the version the user did not see.
        var outcome = CheckedReplace.Write(path, previousText, JsonUtility.ToJson(recipe, true), out string note);
        if (outcome != CheckedReplace.Outcome.Written)
        {
            status = outcome == CheckedReplace.Outcome.Conflict
                ? "Save stopped because the recipe changed on disk. Review it before saving again."
                : "Recipe save could not be confirmed. Check the recipe and its backups before saving again.";
            if (note != null) status += " " + note;
            return;
        }

        outGlb = recipe.outGlb;
        loadedRecipe = name;
        recipeReadThisSession = true;
        savedRecipeJson = JsonUtility.ToJson(recipe);
        status = "Recipe saved: " + path;
        if (newRecipe) status += $" as a new recipe. '{wasLoaded}' was left untouched.";
        if (outputChanged) status += " Output GLB is now " + outGlb + ".";
        if (backup != null) status += " The previous recipe is kept as " + backup + ".";
        if (keptBak) status += " It could not be read, so the .bak~ was left as it was.";
        if (note != null) status += " " + note;
        try { AssetDatabase.Refresh(); }
        catch (Exception e) { status += " Unity could not refresh the asset list: " + e.Message; }
    }

    void LoadRecipeFromPath(string p)
    {
        if (string.IsNullOrEmpty(p) || !File.Exists(p)) return;
        try
        {
            string json = File.ReadAllText(p);
            var r = JsonUtility.FromJson<Recipe>(json);
            if (r == null || r.parts == null) { status = "Not a vehicleize recipe: " + p; return; }
            // HONESTY NOTE (2026-08-20): a recipe saved before a feature existed carries no key for it, and
            // JsonUtility silently fills the C# default — which is correct loading, but INVISIBLE (the canoe's
            // wave config "loss" took GLB forensics to diagnose). JsonUtility can't tell absent from default,
            // so key-presence in the raw text is the honest signal; one representative key per feature era.
            var predates = new List<string>();
            bool Has(string key) => json.Contains("\"" + key + "\"");
            void Chk(string key, string label) { if (!Has(key)) predates.Add(label); }
            Chk("boneParts", "source-rig fast path");
            Chk("treadAdvCells", "tread dials");
            Chk("tracksStatic", "orientation + static tracks");
            Chk("waveEnabled", "wave rock");
            Chk("spinEnabled", "spin switch");
            Chk("oarSweepDeg", "oar stroke");
            DestroyPreview();
            srcFile = r.srcFile; outGlb = r.outGlb; frames = r.frames; axisChoice = r.axisChoice; minVerts = r.minVerts; degrees = r.degrees;
            treadAdvCells = r.treadAdvCells > 0 ? r.treadAdvCells : 3;   // pre-knob recipes default to road-wheel sync
            treadCellsPerLink = r.treadCellsPerLink > 0f ? r.treadCellsPerLink : 4f;
            // orientation + tread isolation + wave rock: fully RESTORE them (so a wheeled recipe overwrites a boat's
            // rock and vice-versa — no leak between models). off/zero is the safe neutral for a pre-2026-08-01 recipe;
            // the counted fields guard against a missing-key 0 the way treadAdvCells does.
            generateRoute = BlenderVehicleRigInProcess.NormalizeRoute(r.generateRoute);
            modelRot = r.modelRot; tracksStatic = r.tracksStatic; treadMode = r.treadMode == 1 ? 1 : 0; treadFollowWheels = r.treadFollowWheels || (r.treadMode != 1 && !json.Contains("\"treadFollowWheels\"")) /* a conveyor recipe from before the box has no rigid-links pace to keep: switched to Rigid links it takes the wheels' (the Bradley crawled through a 1,584-frame circuit first, 2026-12-08); the tag is only sent with Rigid links, so its arguments are what they were */; treadLinkCount = VehicleLabRules.TreadLinkCount(r.treadLinkCount); wheelCentre = r.wheelCentre == 1 ? 1 : 0; wheelGroup = r.wheelGroup == 1 ? 1 : 0; spinEnabled = r.spinEnabled; doubleSided = r.doubleSided; fixInsideOut = r.fixInsideOut; sailSingleSided = r.sailSingleSided; rudderSingleSided = r.rudderSingleSided;
            // MEASURED (review finding 10, Unity 2021.3.1f1 batch probe 2026-09-07): JsonUtility.FromJson DOES
            // run field initializers — a key absent from an old recipe keeps the DTO initializer, which is that
            // field's live default by construction. The Has() ternaries that duplicated each default here were
            // built on the opposite (wrong) assumption; being wrong they were dead code, and a silently
            // diverging copy of a default constant was the only thing they could ever contribute. Absent-key
            // migration is the DTO initializer's job ALONE now. Has() itself stays: key PRESENCE is still the
            // honest signal for the predates-note above (JsonUtility can't tell absent from saved-default).
            oarSweepDeg = r.oarSweepDeg; oarDipDeg = r.oarDipDeg; oarFrames = r.oarFrames;
            oarBladeRollDeg = r.oarBladeRollDeg;   // DTO initializer 0 = do-nothing
            oarLiftDeg = r.oarLiftDeg;
            oarRakeDeg = r.oarRakeDeg;
            oarPivotPct = r.oarPivotPct;           // DTO initializer 30 — an absent key cannot slam the pivot to the handle
            oarLengthPct = r.oarLengthPct;         // DTO initializer 100 — an absent key cannot crush the oars
            riggingReducePct = r.riggingReducePct; structureReducePct = r.structureReducePct;
            bodyReducePct = r.bodyReducePct;   // DTO initializer 0 = do-nothing
            oarReducePct = r.oarReducePct; sailReducePct = r.sailReducePct; rudderReducePct = r.rudderReducePct; wheelReducePct = r.wheelReducePct; flipReducePct = r.flipReducePct; defaultReducePct = r.defaultReducePct; shroudReducePct = r.shroudReducePct; turretReducePct = r.turretReducePct; gunReducePct = r.gunReducePct; windowReducePct = r.windowReducePct; railingReducePct = r.railingReducePct; chainReducePct = r.chainReducePct; deckReducePct = r.deckReducePct; secondariesReducePct = r.secondariesReducePct; caterpillarReducePct = r.caterpillarReducePct; preserveReducePct = r.preserveReducePct; detailReducePct = r.detailReducePct;   // same: absent-key 0 == untouched (Preserve: byte-identical)
            defaultTwoSided = r.defaultTwoSided; shroudTwoSided = r.shroudTwoSided; railingTwoSided = r.railingTwoSided; chainTwoSided = r.chainTwoSided; turretTwoSided = r.turretTwoSided;
            windowTwoSided = r.windowTwoSided; structureTwoSided = r.structureTwoSided; bodyTwoSided = r.bodyTwoSided; deckTwoSided = r.deckTwoSided; detailTwoSided = r.detailTwoSided; gunTwoSided = r.gunTwoSided; secondariesTwoSided = r.secondariesTwoSided;   // absent-key false == no group is two-sided
            sailFoldIdle = r.sailFoldIdle;   // absent-key false == the legacy strike below the keel
            sailFoldFrames = r.sailFoldFrames <= 0 ? 12 : r.sailFoldFrames; sailFoldAngleDeg = r.sailFoldAngleDeg <= 0f ? 270f : r.sailFoldAngleDeg;   // absent-key: initializer defaults; <=0 guards a hand-edited file
            sailFoldReverse = r.sailFoldReverse;   // absent-key false == the drill-verified default direction
            sailFoldSag = Mathf.Clamp01(r.sailFoldSag);   // absent-key 0 == the open zero-g curl
            flagFoldOn = r.flagFoldOn;   // absent-key false == the naval strike (ships unchanged)
            flagFoldDeg = Mathf.Clamp(r.flagFoldDeg, -175f, 175f); flagFoldFrames = r.flagFoldFrames <= 0 ? 12 : r.flagFoldFrames;   // in fold mode, angle 0 == stays deployed
            bannerHide = r.bannerHide;   // absent-key false == the banners always shown
            keepTexture = VehicleRigArgLine.KeepTextureOf(r.keepTexture, r.reduceKeepTexture);   // absent keys == Blender's collapse
            srcFile2 = (r.srcFile2 ?? "").Trim(); model2Off = r.model2Off; model2Rot = r.model2Rot;
            // legacy uniform x per-axis, component-wise: an old recipe (no per-axis key) keeps its number on all three axes,
            // a new one (legacy written as 1) is simply its per-axis value; non-positive on either side counts as 1.
            { var m2s = VehicleLabRules.Model2ScaleOnLoad(r.model2Scale, r.model2ScaleXYZ.x, r.model2ScaleXYZ.y, r.model2ScaleXYZ.z); model2Scale = new Vector3(m2s[0], m2s[1], m2s[2]); }
            model1Bright = r.model1Bright <= 0f ? 1f : r.model1Bright; model2Bright = r.model2Bright <= 0f ? 1f : r.model2Bright;   // same guard shape
            tailAxisChoice = r.tailAxisChoice; tailYawAdj = r.tailYawAdj; tailPitchAdj = r.tailPitchAdj;   // absent-key 0 == Auto/no trim, the old effective behavior
            trailSpreadDeg = r.trailSpreadDeg; trailFrames = r.trailFrames; gunPivot = r.gunPivot; gunDeployElev = r.gunDeployElev; recoilDist = r.recoilDist; recoilFrames = r.recoilFrames; recoilLead = r.recoilLead; rollBack = Mathf.Clamp(r.rollBack, 0f, VehicleLabRules.RollBackMax); rollFrames = VehicleLabRules.RollFrames(r.rollFrames);
            waveEnabled = r.waveEnabled; rockDegrees = r.rockDegrees; rockAxisChoice = r.rockAxisChoice; rockHeading = r.rockHeading;
            rockPitchDeg = r.rockPitchDeg; rockPitchPhase = r.rockPitchPhase;
            rockFrames = r.rockFrames > 0 ? r.rockFrames : 120;
            rockRollCycles = r.rockRollCycles > 0 ? r.rockRollCycles : 1;
            rockPitchCycles = r.rockPitchCycles > 0 ? r.rockPitchCycles : 1;
            parts = r.parts;
            boneParts = r.boneParts ?? new List<Part>();   // pre-fast-path recipes have no bone list
            useSourceRig = r.useSourceRig && boneParts.Count > 0;
            // the parts now come from the recipe, not from a probe: Generate runs them as saved (the recipe's own contract)
            probedSourceStamp = ""; autoReprobeBlockers.Clear(); SetRawCounts(null);   // a loaded recipe's parts were not probed in this session
            // Start with every view filter open, AFTER restoring recipe fields: the legacy saved minVerts must not
            // re-hide small parts. Reset before the clean-state snapshot so a fresh load has no unsaved changes.
            ShowAllParts();
            loadedRecipe = Path.GetFileNameWithoutExtension(p);   // reflect the loaded recipe in the combobox
            recipeReadThisSession = true;   // the window now derives from the file — Save may overwrite silently
            savedRecipeJson = JsonUtility.ToJson(BuildRecipe());   // snapshot AFTER the load guards ran — normalization can't read as dirt
            status = $"Recipe loaded ({parts.Count} parts{(boneParts.Count > 0 ? $", {boneParts.Count} source bones, fast path {(useSourceRig ? "ON" : "off")}" : "")}, {ActiveParts.Count(x => IsWheel(x.role))} wheels). " +
                     "generate the rig directly — or press Probe to list ALL parts for review (your marked roles are kept, plus the preview returns for click-to-highlight)." +
                     (predates.Count > 0 ? $"\nNOTE — recipe predates: {string.Join(", ", predates)}. Those loaded as safe defaults; check the dials and Save to modernize it." : "");
        }
        catch (Exception e) { status = "Recipe load failed: " + e.Message; }
    }

    // Zoom the preview onto one row's geometry and tint it — restores the previous selection's materials first.
    // "" = full view. Two kinds of row: a mesh SHARD (matched by renderer name, exact before prefix — ".100" must
    // not grab ".1000") or, on the source-skeleton fast path, a BONE. No renderer is named after a bone, so a bone
    // row highlights every shard whose vertex weights point dominantly at it (2026-08-20: the Ehrhardt's bone rows
    // "stopped" highlighting — they never could; only shard rows did. Now both do).
    void SelectPart(string name)
    {
        if (highlightedRenderers != null)
            for (int i = 0; i < highlightedRenderers.Count; i++)
                try { if (highlightedRenderers[i] != null) highlightedRenderers[i].sharedMaterials = highlightedOriginals[i]; } catch { }
        highlightedRenderers = null; highlightedOriginals = null;
        selectedPart = name;
        // DROP KEYBOARD FOCUS on every selection change (2026-09-21, user: the Placement values "do not consistently
        // get updated when switching between objects"). IMGUI text fields are identified by POSITION, so the Offset
        // and Scale fields keep their control ids from one selected part to the next — and a field that still has
        // focus shows its own edit buffer, not the new part's value, until focus leaves. Same cure this window
        // already applies after a recipe load (the Edit-existing dropdown above).
        GUI.FocusControl(null); EditorGUIUtility.editingTextField = false;
        boundsValid = false;   // re-derive (full model or the part) on next render
        previewPan = Vector2.zero;   // a part focus should CENTER the part — a leftover pan would frame empty space
        if (inst == null || string.IsNullOrEmpty(name)) return;
        var all = inst.GetComponentsInChildren<Renderer>();
        var hits = new List<Renderer>();
        // the fallback accepts only Blender's collision suffix ("Object_2.001"), never a bare prefix — a bare
        // StartsWith would pick Object_20 for a missing Object_2 (the Workshop hit this; hardened here too)
        var byName = all.FirstOrDefault(x => x != null && x.gameObject.name == name)
                  ?? all.FirstOrDefault(x => x != null && x.gameObject.name.StartsWith(name + "."));
        if (byName != null) hits.Add(byName);
        else if (ShardsByBone(all).TryGetValue(name, out var shards)) hits.AddRange(shards);
        if (hits.Count == 0) return;
        if (highlightMat == null)
        {
            var sh = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            highlightMat = new Material(sh) { color = new Color(1f, 0.85f, 0.1f) };
            highlightMat.hideFlags = HideFlags.HideAndDontSave;
        }
        highlightedRenderers = hits;
        highlightedOriginals = hits.Select(r => r.sharedMaterials).ToList();
        Bounds b = hits[0].bounds;
        foreach (var r in hits)
        {
            r.sharedMaterials = Enumerable.Repeat(highlightMat, r.sharedMaterials.Length).ToArray();
            b.Encapsulate(r.bounds);
        }
        bounds = b; bounds.Expand(bounds.size.magnitude * 0.6f + 0.1f); boundsValid = true;   // frame the selection with context
    }

    // bone name → the skinned shards whose vertex weights point dominantly at that bone. Built once per preview
    // instance (3,350 shards × boneWeights is a one-off cost) and cleared with the preview.
    Dictionary<string, List<Renderer>> boneShards;
    Dictionary<string, List<Renderer>> ShardsByBone(Renderer[] all)
    {
        if (boneShards != null) return boneShards;
        boneShards = new Dictionary<string, List<Renderer>>();
        // Preferred source (2026-08-20): the probe reports each shard's dominant bone in its PART line, so the preview
        // no longer needs skin weights (the skinned preview export was the 84 s probe hog). Renderers are matched by
        // shard name; the weight tally below remains as the fallback for skinned previews (the rig-mode FBX).
        var byName = new Dictionary<string, Renderer>();
        foreach (var r in all) if (r != null && !byName.ContainsKey(r.gameObject.name)) byName[r.gameObject.name] = r;
        foreach (var p in parts)
        {
            if (string.IsNullOrEmpty(p.bone) || !byName.TryGetValue(p.name, out var rr)) continue;
            if (!boneShards.TryGetValue(p.bone, out var l)) boneShards[p.bone] = l = new List<Renderer>();
            l.Add(rr);
        }
        if (boneShards.Count > 0) return boneShards;
        foreach (var r in all)
        {
            var smr = r as SkinnedMeshRenderer;
            if (smr == null || smr.sharedMesh == null || smr.bones == null || smr.bones.Length == 0) continue;
            var bw = smr.sharedMesh.boneWeights;
            if (bw == null || bw.Length == 0) continue;
            var tally = new Dictionary<int, float>();
            foreach (var w in bw)
            {
                if (w.weight0 > 0f) tally[w.boneIndex0] = (tally.TryGetValue(w.boneIndex0, out var a) ? a : 0f) + w.weight0;
                if (w.weight1 > 0f) tally[w.boneIndex1] = (tally.TryGetValue(w.boneIndex1, out var c) ? c : 0f) + w.weight1;
            }
            if (tally.Count == 0) continue;
            int best = tally.OrderByDescending(kv => kv.Value).First().Key;
            if (best < 0 || best >= smr.bones.Length || smr.bones[best] == null) continue;
            string bn = smr.bones[best].name;
            if (!boneShards.TryGetValue(bn, out var list)) boneShards[bn] = list = new List<Renderer>();
            list.Add(r);
        }
        return boneShards;
    }

    [MenuItem("Tools/HAF/Vehicle Generate default/Blender")]
    static void DefaultGenerateBlender() => EditorPrefs.SetString(GenerateRouteDefaultPref, "blender");
    [MenuItem("Tools/HAF/Vehicle Generate default/Blender", true)]
    static bool CheckDefaultBlender() { Menu.SetChecked("Tools/HAF/Vehicle Generate default/Blender", !BlenderVehicleRigInProcess.UseCSharp("", EditorPrefs.GetString(GenerateRouteDefaultPref, BlenderVehicleRigInProcess.FactoryDefaultRoute))); return true; }
    [MenuItem("Tools/HAF/Vehicle Generate default/C#")]
    static void DefaultGenerateCSharp() => EditorPrefs.SetString(GenerateRouteDefaultPref, "csharp");
    [MenuItem("Tools/HAF/Vehicle Generate default/C#", true)]
    static bool CheckDefaultCSharp() { Menu.SetChecked("Tools/HAF/Vehicle Generate default/C#", BlenderVehicleRigInProcess.UseCSharp("", EditorPrefs.GetString(GenerateRouteDefaultPref, BlenderVehicleRigInProcess.FactoryDefaultRoute))); return true; }

    void Vehicleize()
    {
        lastStdout = ""; lastGenerateRoute = ""; lastGenerateFallback = "";
        // as Probe: an unconverted .max (typed over a session that still has probed parts) went to Blender and came back
        // as "unsupported extension .max", which does not name the way out
        if (MaxModel.IsMax(srcFile) || MaxModel.IsMax(srcFile2))
        {
            status = "A 3ds Max file must be converted first: press 'Convert .max' under the " + (MaxModel.IsMax(srcFile) ? "Raw model" : "Second model") + " field, Probe parts, then Generate.";
            return;
        }
        // STALE PROBE (VehicleLabRules.ProbeStaleReason): the parts list names what Probe read; a source rewritten since (a
        // re-fuse renames fused groups) made Generate stop on "part '…' not found". Re-probe first - it keeps every marking by
        // name, carries renamed fused groups and split children - and take its rows only when they need no review (Probe
        // decides that before its swap: every marking lands, no new row takes a role nobody set, the fast path stays as it
        // is). Otherwise the session is left exactly as it was and Generate stops. BEFORE the refusals below: they judge the
        // roles, and those are the re-probed ones.
        string reprobeNote = null;
        string stale = VehicleLabRules.ProbeStaleReason(probedSourceStamp, CurrentSourceStamp());
        if (stale != null)
        {
            Debug.Log("[VehicleLab] Generate: " + stale + ". Re-probing first so the marked parts match the file.");
            int swapsBefore = probeSwaps; autoReprobeBlockers = new List<string>();
            autoReprobe = true;
            try { Probe(); }
            finally { autoReprobe = false; }
            if (autoReprobeBlockers.Count > 0)
            {
                status = "Generate stopped: " + stale + ". The last accepted parts and markings are still shown. Re-probing would change them - " +
                         string.Join("; and ", autoReprobeBlockers) + ". Press Probe parts to take the new file's parts and check those rows, " +
                         "or point the field back at the file you probed.";
                Debug.LogWarning("[VehicleLab] " + status);
                return;
            }
            if (probeSwaps == swapsBefore)
            {   // the probe failed or found nothing: its status says why, the session is intact, nothing was generated
                status = "Generate stopped: " + stale + ", and the automatic re-Probe did not finish.\n" + status;
                Debug.LogWarning("[VehicleLab] " + status);
                return;
            }
            if (VehicleLabRules.ProbeStaleReason(probedSourceStamp, CurrentSourceStamp()) != null)
            {
                status = "Generate stopped: the source changed again while it was being re-probed. Press Generate again.";
                Debug.LogWarning("[VehicleLab] " + status);
                return;
            }
            reprobeNote = "Re-probed first: " + stale + "; every marking carried over.";
        }
        string twoSidedRefusal = VehicleLabRules.TwoSidedFastPathRefusal(FastPath, ActiveParts.Any(p => p.role == Role.TwoSided));
        if (twoSidedRefusal != null) { status = twoSidedRefusal; return; }
        if (FastPath && ActiveParts.Any(p => p.role == Role.Oar))
        {
            status = "Oar recovery needs mesh parts. Disable Use source skeleton, Probe parts, then mark the merged oar meshes.";
            return;
        }
        // Mirror of the Generate gate (review finding 9): rigfast spins WHEEL bones only — a Rotor/TailRotor
        // marking or wave rock would be silently dropped by the fast path, so refuse here too (the script also
        // hard-rejects, this just keeps the message in the window instead of the console).
        if (FastPath && ActiveParts.Any(p => p.role == Role.Rotor || p.role == Role.TailRotor))
        {
            status = "Rotor / Tail rotor roles don't run on the fast path. Mark the spinning source bone as Wheel, or disable Use source skeleton.";
            return;
        }
        if (FastPath && waveEnabled && (rockDegrees > 0f || rockPitchDeg > 0f))
        {
            status = "Wave rock doesn't run on the fast path. Disable Use source skeleton to rig the mesh with a rocking hull.";
            return;
        }
        if (FastPath && ActiveParts.Any(p => p.role == Role.Flip))
        {
            status = "Flip (winding surgery) doesn't run on the fast path. Disable Use source skeleton to flip mesh parts.";
            return;
        }
        // SOURCE GUARD (review 2026-09-27): the dialog below is an ordinary overwrite prompt, so a yes on it let Generate
        // write the rig over the RAW MODEL — an Output GLB browsed to the source, or a recipe whose outGlb equals it —
        // and neither route (vehicle_rig.py, BlenderVehicleRig) has a same-file check of its own. The Workshop already
        // refuses output == source outright (GuardPaths: "the source GLB is never overwritten"); the Lab now asks the
        // same comparison, for both models, before either route runs.
        string sourceRefusal = VehicleLabSourceGuard.Refusal(srcFile, srcFile2, outGlb);
        if (sourceRefusal != null) { status = sourceRefusal; return; }
        string baseName = Path.GetFileNameWithoutExtension(outGlb);
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string prevDir = PrevDir;
        string prevRel = prevDir + "/" + baseName + "_preview.fbx";
        string prevFull = Path.Combine(projRoot, prevRel).Replace('\\', '/');
        sourceRefusal = VehicleLabSourceGuard.Refusal(srcFile, srcFile2, prevFull, "preview FBX");
        if (sourceRefusal != null) { status = sourceRefusal; return; }
        // UNSEEN FACES (2026-11-27; GlbDisconnectedParts.Unseen.cs): a fuse that left out the faces no camera sees counted
        // some parts as standing still and drawn, and left out what they hid. If one of them is now ignored, moving or
        // placed, what it hid can show as a hole: name them, and ask before generating (a headless run only logs it).
        {
            var problems = new List<string>();
            GlbDisconnectedParts.UnseenWarning ReadWarning(string model, string field)
            {
                try { return GlbDisconnectedParts.ReadUnseenWarning(model?.Trim()); }
                catch (Exception e)
                {
                    problems.Add("Could not read the unseen-faces warning for the " + field + ": " + e.Message);
                    return null;
                }
            }
            var warning = ReadWarning(srcFile, "Raw model");
            var warning2 = ReadWarning(srcFile2, "Second model");
            var hiders = warning?.Hiders.ToList();
            var hiders2 = warning2?.Hiders.ToList();
            foreach (var item in new[] { (warning, "Raw model"), (warning2, "Second model") })
                if (item.Item1?.RemovedHiders.Count > 0)
                {
                    var removed = item.Item1.RemovedHiders.OrderBy(n => n, StringComparer.Ordinal).ToList();
                    problems.Add("The " + item.Item2 + " has lost geometry that could hide removed faces: " +
                        string.Join(", ", removed.Take(8)) + (removed.Count > 8 ? $" and {removed.Count - 8} more" : "") + ".");
                }
            // a gun nothing moves stood still at the fuse, and still does (GlbDisconnectedParts.LabGunStands): no warning for it
            bool gunStands = false;
            if ((hiders?.Count > 0 || hiders2?.Count > 0) && ActiveParts.Any(p => GlbDisconnectedParts.UnseenLabRole((int)p.role, true) != (int)p.role))
            {
                string packText = "";
                try { if (File.Exists(ModelRegistry.SourcePath)) packText = File.ReadAllText(ModelRegistry.SourcePath); } catch (Exception e) { Debug.LogWarning("[VehicleLab] could not read the pack for the guns' settings: " + e.Message); }
                gunStands = GlbDisconnectedParts.LabGunStands(ActiveParts.Select(p => (int)p.role), gunDeployElev, recoilDist, GlbDisconnectedParts.PackGunSettings(packText, outGlb, WorkshopRules.SamePath));
            }
            var clash = GlbDisconnectedParts.UnseenConflicts(ActiveParts.Select(p => (p.name, GlbDisconnectedParts.UnseenLabRole((int)p.role, gunStands), IsPlaced(p))), hiders, hiders2);
            if (clash.Count > 0)
                problems.Add("These parts could hide faces then and are now ignored, moving or placed: " + string.Join(", ", clash.Take(8)) + (clash.Count > 8 ? $" and {clash.Count - 8} more" : "") + ".");
            // the fuse refuses a model the Lab turns (its cameras would not be the game's): a turn set after the fuse is as wrong
            bool turned1 = modelRot != Vector3.zero, turned2 = turned1 || model2Rot != Vector3.zero;
            if ((warning != null && turned1) || (warning2 != null && turned2))
                problems.Add("The model is turned now (Orientation" + (warning2 != null ? " or the second model's Rotation" : "") + "), so the game looks at it from directions the fuse did not ask from.");
            if (warning2 != null && GlbDisconnectedParts.UnseenScaleChangesViews(model2Scale.x, model2Scale.y, model2Scale.z))
                problems.Add("The second model is scaled differently by axis, which changes the directions the cameras see in its model space.");
            if (FastPath && (warning != null || warning2 != null))
                problems.Add("The source-skeleton fast path is enabled and can move parts the fuse treated as stationary.");
            if (problems.Count > 0)
            {
                Debug.LogWarning("[VehicleLab] unseen faces: " + string.Join(" ", problems) + " What was hidden may show as a hole. Save the recipe and fuse again from the unpruned model.");
                if (!headless && !EditorUtility.DisplayDialog("Faces the fuse left out",
                        string.Join("\n\n", problems) + "\n\n" +
                        "What was hidden or unseen then may show as a hole. Save the recipe and fuse again from the unpruned model, or generate anyway.", "Generate anyway", "Cancel"))
                { status = "Cancelled — save the recipe, fuse again from the unpruned model, then Generate."; return; }
            }
        }
        // OVERWRITE GUARD: the output path is explicit and user-owned — an existing file (e.g. a HAND-MADE rig like
        // the original Ehrhardt_Spin.glb) is never clobbered without an explicit yes.
        if (!headless && File.Exists(outGlb) && !EditorUtility.DisplayDialog("Overwrite existing file?",
                $"'{outGlb}' already exists.\n\nOverwrite it? (If this is a hand-made rig, pick a different output path instead.)",
                "Overwrite", "Cancel"))
        { status = "Cancelled — pick a different Output GLB path."; return; }
        DestroyPreview();
        lastOutGlb = outGlb.Replace('\\', '/');
        Directory.CreateDirectory(Path.Combine(projRoot, prevDir));
        // Part lists travel via FILE (@path): a thorough marking session is hundreds of shard names — far past
        // the ~32k Windows command-line limit that an inline ;-joined string would hit.
        string wheelsFile = Path.Combine(projRoot, prevDir, baseName + "_wheels.txt").Replace('\\', '/');
        string turretsFile = Path.Combine(projRoot, prevDir, baseName + "_turrets.txt").Replace('\\', '/');
        bool fast = FastPath;          // fast path: spin the marked SOURCE BONES, reuse the artist skeleton (one definition, see ActiveParts)
        var src = ActiveParts;         // the SAME list the UI counts roles from - they cannot disagree
        string ignoreFile = Path.Combine(projRoot, prevDir, baseName + "_ignore.txt").Replace('\\', '/');
        // Rotor + TailRotor travel in their OWN lists (not the wheels file): the rig script fuses each group into ONE
        // hub bone at its centroid so a wide rotor disc spins as one, instead of the wheel path's per-proximity bones
        // that shred the blades into separate pinwheels. Their "rotorcraft-ness" (continuous spin + flyer) is conveyed
        // to the bake step via the success message below.
        bool hasRotor = src.Any(p => p.role == Role.Rotor || p.role == Role.TailRotor);
        File.WriteAllLines(wheelsFile, src.Where(p => p.role == Role.Wheel).Select(p => p.name).ToArray());
        string rotorsFile = Path.Combine(projRoot, prevDir, baseName + "_rotors.txt").Replace('\\', '/');
        string tailrotorsFile = Path.Combine(projRoot, prevDir, baseName + "_tailrotors.txt").Replace('\\', '/');
        File.WriteAllLines(rotorsFile, src.Where(p => p.role == Role.Rotor).Select(p => p.name).ToArray());
        File.WriteAllLines(tailrotorsFile, src.Where(p => p.role == Role.TailRotor).Select(p => p.name).ToArray());
        File.WriteAllLines(turretsFile, src.Where(p => p.role == Role.Turret).Select(p => p.name).ToArray());
        // Ignore = DELETED from the output (static path; unused Sketchfab option meshes). Fast path: bones can't be "deleted" — unused.
        File.WriteAllLines(ignoreFile, src.Where(p => p.role == Role.Ignore).Select(p => p.name).ToArray());
        string tracksFile = Path.Combine(projRoot, prevDir, baseName + "_tracks.txt").Replace('\\', '/');
        File.WriteAllLines(tracksFile, src.Where(p => p.role == Role.Caterpillar).Select(p => p.name).ToArray());
        string gunsFile = Path.Combine(projRoot, prevDir, baseName + "_guns.txt").Replace('\\', '/');
        File.WriteAllLines(gunsFile, src.Where(p => p.role == Role.Gun).Select(p => p.name).ToArray());
        // TRAILS (2026-08-22, the M114 deploy): split-trail arms that swing OPEN when the gun deploys. Each gets a bone
        // hinged at its body end; the rigger authors a separate "Deploy" action that spreads them, so the state
        // machine can use Deploy[N..N] as the deployed stance, Deploy as the unfold and Deploy[N..0] as the fold —
        // while `Spin` keeps the wheels rolling with the legs folded (their rest).
        string trailsFile = Path.Combine(projRoot, prevDir, baseName + "_trails.txt").Replace('\\', '/');
        File.WriteAllLines(trailsFile, src.Where(p => p.role == Role.Trail).Select(p => p.name).ToArray());
        // MUZZLE (2026-08-22): a separately-modelled muzzle brake / flash hider. It gets NO bone of its own — the
        // brake is bolted to the tube, so it must elevate and recoil with it — the rigger just welds it to the Gun
        // bone. What marking it buys is a PRECISE muzzle tip: the breech→muzzle span that Gun pivot measures against
        // stops guessing at the gun bbox's far extreme, and the rigger can report the exact fire origin.
        string muzzlesFile = Path.Combine(projRoot, prevDir, baseName + "_muzzles.txt").Replace('\\', '/');
        File.WriteAllLines(muzzlesFile, src.Where(p => p.role == Role.Muzzle).Select(p => p.name).ToArray());
        // CRADLE (2026-08-22): the frame that HOLDS the tube — trunnions, recoil cylinders, the trough the barrel
        // slides in. It welds to the Gun bone (cradle and tube elevate together about the trunnions) but is kept out
        // of the breech→muzzle span, since a cradle stops well short of the muzzle and would otherwise shrink it.
        // Once recoil exists it is the part that STAYS while the barrel kicks back — the reason it is its own role.
        string cradlesFile = Path.Combine(projRoot, prevDir, baseName + "_cradles.txt").Replace('\\', '/');
        File.WriteAllLines(cradlesFile, src.Where(p => p.role == Role.Cradle).Select(p => p.name).ToArray());
        // OARS (2026-09-04, the Khalandion galley): the merged oar meshes (poles + blades, each spanning both banks).
        // Unlike every other role each marked mesh becomes MANY bones — the rigger clusters it into individual oars and
        // bakes the rowing stroke (sweep + dip) into Spin. Empty file = no oars, and the rig regenerates unchanged.
        string oarsFile = Path.Combine(projRoot, prevDir, baseName + "_oars.txt").Replace('\\', '/');
        File.WriteAllLines(oarsFile, src.Where(p => p.role == Role.Oar).Select(p => p.name).ToArray());
        // SAILS (2026-09-04): marked canvas. One Sail bone, double-sided at export (unless the row's 2-sided box is unticked: saildouble=off), hidden at Spin frame 0.
        string sailsFile = Path.Combine(projRoot, prevDir, baseName + "_sails.txt").Replace('\\', '/');
        File.WriteAllLines(sailsFile, src.Where(p => p.role == Role.Sail).Select(p => p.name).ToArray());
        // RIGGING (2026-09-05): marked rope/line geometry, decimated at the source by riggingReducePct.
        string riggingFile = Path.Combine(projRoot, prevDir, baseName + "_rigging.txt").Replace('\\', '/');
        File.WriteAllLines(riggingFile, src.Where(p => p.role == Role.Rigging).Select(p => p.name).ToArray());
        // STRUCTURE (2026-09-05): dense detail geometry (railings, bow carving), the second reduction tier.
        string structureFile = Path.Combine(projRoot, prevDir, baseName + "_structure.txt").Replace('\\', '/');
        File.WriteAllLines(structureFile, src.Where(p => p.role == Role.Structure).Select(p => p.name).ToArray());
        // BODY reduce (2026-09-05): the third tier — explicitly-marked Body parts, default dial 0 (untouched).
        string bodiesFile = Path.Combine(projRoot, prevDir, baseName + "_bodies.txt").Replace('\\', '/');
        File.WriteAllLines(bodiesFile, src.Where(p => p.role == Role.Body).Select(p => p.name).ToArray());
        // FLAGS (2026-09-05, split from rudders same day): banners fly AT ANCHOR and are struck while moving —
        // the opposite of sails (one Flag bone, held flipped below the keel through Spin). Double-sided at export.
        string flagsFile = Path.Combine(projRoot, prevDir, baseName + "_flags.txt").Replace('\\', '/');
        File.WriteAllLines(flagsFile, src.Where(p => p.role == Role.Flag).Select(p => p.name).ToArray());
        // RUDDERS: the always-visible double-sided treatment (a closed slab with one face-side wound inward
        // scores ~0 in the inside-out flip — the halves cancel — so doubling is the only repair). No bone, no clip.
        // (The row's 2-sided box unticked - rudderdouble=off - ships them as authored: a rudder modelled with both sides.)
        string ruddersFile = Path.Combine(projRoot, prevDir, baseName + "_rudders.txt").Replace('\\', '/');
        File.WriteAllLines(ruddersFile, src.Where(p => p.role == Role.Rudder).Select(p => p.name).ToArray());
        // PRESERVE (2026-09-06): parts shipped byte-identical — exempt from every geometry-mutating export pass.
        string preserveFile = Path.Combine(projRoot, prevDir, baseName + "_preserve.txt").Replace('\\', '/');
        File.WriteAllLines(preserveFile, src.Where(p => p.role == Role.Preserve).Select(p => p.name).ToArray());
        // FLIP (2026-09-08): winding reversed once at export, on top of the inside-out fix; own reduce dial.
        string flipFile = Path.Combine(projRoot, prevDir, baseName + "_flip.txt").Replace('\\', '/');
        File.WriteAllLines(flipFile, src.Where(p => p.role == Role.Flip).Select(p => p.name).ToArray());
        // DEFAULT reduce (2026-09-19): the catch-all tier — every part still unmarked, cut like Body. Passed as a TAGGED
        // argument (the positional block is full at argv[75]), so an older script and a newer Lab still run together.
        string defaultFile = Path.Combine(projRoot, prevDir, baseName + "_default.txt").Replace('\\', '/');
        File.WriteAllLines(defaultFile, defaultReducePct > 0f || defaultReducePct < 0f
            ? src.Where(p => p.role == Role.Default).Select(p => p.name).ToArray()
            : Array.Empty<string>());   // clear the previous list when this run has no Default reduction
        // SHROUD (2026-09-21): the standing rigging's own soup-pass tier — tagged like defaultreduce=. The names file is
        // written and sent at EVERY dial setting (review of PR #89): the script's artifact purge protects a marked part
        // only when its name reaches the script, and a sphere-shaped part still called Icosphere would otherwise be
        // deleted at 0 % despite the mark. Default names are passed only when its reduction dial is active.
        string shroudFile = Path.Combine(projRoot, prevDir, baseName + "_shroud.txt").Replace('\\', '/');
        File.WriteAllLines(shroudFile, src.Where(p => p.role == Role.Shroud).Select(p => p.name).ToArray());
        // WINDOW (2026-09-25): glazing's own weld tier - tagged like shroudreduce=, the names always sent (see above).
        string windowFile = Path.Combine(projRoot, prevDir, baseName + "_window.txt").Replace('\\', '/');
        File.WriteAllLines(windowFile, src.Where(p => p.role == Role.Window).Select(p => p.name).ToArray());
        // RAILING (2026-11-12): deck railings' own soup tier - tagged like windowreduce=, the names always sent (see above).
        string railingFile = Path.Combine(projRoot, prevDir, baseName + "_railing.txt").Replace('\\', '/');
        File.WriteAllLines(railingFile, src.Where(p => p.role == Role.Railing).Select(p => p.name).ToArray());
        // CHAIN (2026-11-25): anchor chains' own soup tier. The file is always written, the tag sent only when a part is marked (VehicleRigArgs.chainMarked).
        string chainFile = Path.Combine(projRoot, prevDir, baseName + "_chain.txt").Replace('\\', '/');
        File.WriteAllLines(chainFile, src.Where(p => p.role == Role.Chain).Select(p => p.name).ToArray());
        // DECK (2026-11-27): the decks' own weld tier. The file is always written, the tag sent only when a part is marked (VehicleRigArgs.deckMarked).
        string deckFile = Path.Combine(projRoot, prevDir, baseName + "_deck.txt").Replace('\\', '/');
        File.WriteAllLines(deckFile, src.Where(p => p.role == Role.Deck).Select(p => p.name).ToArray());
        // SECONDARIES (2026-12-03): the secondary armament's own weld tier. The file is always written, the tag sent only when a part is marked (VehicleRigArgs.secondariesMarked).
        string secondariesFile = Path.Combine(projRoot, prevDir, baseName + "_secondaries.txt").Replace('\\', '/');
        File.WriteAllLines(secondariesFile, src.Where(p => p.role == Role.Secondaries).Select(p => p.name).ToArray());
        // SECONDARY WHEEL (2026-12-06): wheels the tread never wraps. The file is always written, the tag sent only when a part is marked (VehicleRigArgs.secWheelsMarked).
        string secWheelsFile = Path.Combine(projRoot, prevDir, baseName + "_secwheels.txt").Replace('\\', '/');
        File.WriteAllLines(secWheelsFile, src.Where(p => p.role == Role.SecondaryWheel).Select(p => p.name).ToArray());
        // BANNER (2026-12-15): the flags on the Banner bone. The file is always written, the tag sent only when a part is marked (VehicleRigArgs.bannersMarked).
        string bannersFile = Path.Combine(projRoot, prevDir, baseName + "_banners.txt").Replace('\\', '/');
        File.WriteAllLines(bannersFile, src.Where(p => p.role == Role.Banner).Select(p => p.name).ToArray());
        // TWO-SIDED (2026-11-14): the ROLE's list, always written and read back as the role of a part; the twosided= tag names the next file.
        string twoSidedFile = Path.Combine(projRoot, prevDir, baseName + "_twosided.txt").Replace('\\', '/');
        File.WriteAllLines(twoSidedFile, src.Where(p => p.role == Role.TwoSided).Select(p => p.name).ToArray());
        // ...and the file the twosided= tag names (2026-12-03): the role's parts AND those of every group whose Two-sided box is
        // checked. Its own file, because the role lists are read back as "the role of this part" (the probe's role recovery,
        // the Workshop's unseen faces): a Structure part listed under two roles would be undecided there.
        string twoSidedPartsFile = Path.Combine(projRoot, prevDir, baseName + "_twosidedparts.txt").Replace('\\', '/');
        var twoSidedNames = TwoSidedParts(src).Select(p => p.name).ToArray();
        if (twoSidedNames.Length > 0) File.WriteAllLines(twoSidedPartsFile, twoSidedNames);
        else { try { if (File.Exists(twoSidedPartsFile)) File.Delete(twoSidedPartsFile); } catch { } twoSidedPartsFile = null; }   // none: no tag, and no stale list beside the output (one that cannot be deleted is harmless: nothing reads it without the tag)
        string twoSidedUnmarkedFile = Path.Combine(projRoot, prevDir, baseName + "_twosidedunmarked.txt").Replace('\\', '/');
        var unmarkedTwoSided = TwoSidedUnmarkedNames(src);
        if (unmarkedTwoSided.Length > 0) File.WriteAllLines(twoSidedUnmarkedFile, unmarkedTwoSided);
        else { try { File.Delete(twoSidedUnmarkedFile); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        // DETAIL (2026-09-08): a plain reduction tier of its own — welds to the hull like Body.
        string detailFile = Path.Combine(projRoot, prevDir, baseName + "_detail.txt").Replace('\\', '/');
        File.WriteAllLines(detailFile, src.Where(p => p.role == Role.Detail).Select(p => p.name).ToArray());
        string axis = axisChoice == 0 ? "AUTO" : AxisOptions[axisChoice];
        string tailAxis = tailAxisChoice == 0 ? "AUTO" : AxisOptions[tailAxisChoice];
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        // THE COMMAND LINE, FROM ONE PLACE (step (a) of the vehicle_rig port, 2026-10-14): VehicleRigArgLine builds it for the
        // window and for the drill's jobs writer (tools/vehiclerig-drill/VehicleRigJobs.cs, from the saved recipe), so the drill
        // runs vehicle_rig.py on exactly what a Generate runs it on; GenerateHeadless holds the two fillings to the same line.
        var rigArgs = RigArgsFromFields(fast, lastOutGlb, prevFull, new Dictionary<string, string>
        {
            { "wheels", wheelsFile }, { "turrets", turretsFile }, { "ignore", ignoreFile }, { "tracks", tracksFile }, { "guns", gunsFile }, { "rotors", rotorsFile },
            { "tailrotors", tailrotorsFile }, { "trails", trailsFile }, { "muzzles", muzzlesFile }, { "cradles", cradlesFile }, { "oars", oarsFile }, { "sails", sailsFile },
            { "rigging", riggingFile }, { "structure", structureFile }, { "bodies", bodiesFile }, { "flags", flagsFile }, { "rudders", ruddersFile }, { "preserve", preserveFile },
            { "flip", flipFile }, { "detail", detailFile }, { "default", defaultFile }, { "shroud", shroudFile }, { "window", windowFile }, { "railing", railingFile }, { "twosided", twoSidedFile }, { "chain", chainFile }, { "deck", deckFile }, { "secondaries", secondariesFile }, { "secwheels", secWheelsFile }, { "banners", bannersFile },
        }, PartTxFile(projRoot, prevDir, baseName), twoSidedPartsFile);
        rigArgs.twoSidedUnmarkedFile = unmarkedTwoSided.Length > 0 ? twoSidedUnmarkedFile : null;
        lastRigArgLine = VehicleRigArgLine.RigArgLine(rigArgs);
        string measurementKey = TreadMeasurementKey();
        string stdout;
        bool generatedInProcess = false;
        if (BlenderVehicleRigInProcess.UseCSharp(generateRoute, EditorPrefs.GetString(GenerateRouteDefaultPref, BlenderVehicleRigInProcess.FactoryDefaultRoute)))
        {
            var tokens = VehicleRigArgLine.RigArgv(rigArgs).Select(t => t.value).ToList();
            tokens[3] = ""; // HafModelRig previews the generated GLB; no auxiliary FBX is needed.
            var watch = System.Diagnostics.Stopwatch.StartNew(); int step = 0;
            void Checkpoint()
            {
                BakeTestRunnerWindow.Progress.ThrowIfCancelled();
                if (!headless && EditorUtility.DisplayCancelableProgressBar("Vehicle Lab", "Generating in C#…", Mathf.Clamp01(++step / 9f))) throw new OperationCanceledException();
                if (watch.ElapsedMilliseconds > 300000) throw new TimeoutException("Generate exceeded five minutes");
            }
            BlenderVehicleRigInProcess.Outcome result;
            try { result = BlenderVehicleRigInProcess.Run(tokens, Checkpoint); }
            catch (OperationCanceledException) { if (headless) throw; status = "Generate cancelled."; return; }
            finally { if (!headless) EditorUtility.ClearProgressBar(); }
            if (result.Written)
            {
                generatedInProcess = true; lastGenerateRoute = "csharp";
                stdout = string.Join("\n", result.Log) + "\n"; lastStdout = stdout;
                // the time and the kernels on the headline, as the probe's line has them: the Blender route's script prints its own
                // "VEHICLE timing:" lines, the C# route printed nothing a reader could compare (2026-10-27)
                Debug.Log($"[VehicleLab] Generate (C#, in-process)   ({watch.Elapsed.TotalSeconds:0.0}s; kernels {HafNativeKernels.Status})\n" + stdout);
            }
            else if (result.ScriptExit)
            {
                lastGenerateRoute = "csharp"; lastStdout = string.Join("\n", result.Log);
                status = result.ScriptError ?? result.Log.LastOrDefault(l => l.StartsWith("VEHICLE ERROR", StringComparison.Ordinal)) ?? "Generate stopped before export.";
                Debug.LogError("[VehicleLab] Generate failed: " + status + "\n" + lastStdout); return;
            }
            else if (result.Error != null)
            {
                // the deadline or a refused write: reported as a failed Generate (the old output kept), not a Blender run with a fresh
                // five minutes to the same refused place (review of #188: a timeout took ten minutes to fail)
                lastGenerateRoute = "csharp"; lastStdout = string.Join("\n", result.Log);
                status = "Generate FAILED in C#: " + result.Error + ". The previous output is kept; pick Blender as the backend to retry there.";
                Debug.LogError("[VehicleLab] Generate failed: " + status + "\n" + lastStdout); return;
            }
            else
            {
                lastGenerateFallback = result.UseBlender ?? "the C# run did not produce a file";
                lastGenerateRoute = "csharp";
                string staleFallback = GenerateScriptRefusal(src, unmarkedTwoSided.Length > 0, rigArgs);
                if (staleFallback != null) { status = "Generate stopped (the C# backend left this model to Blender: " + lastGenerateFallback + "). " + staleFallback; Debug.LogError("[VehicleLab] " + status); return; }
                if (!RunBlender(lastRigArgLine, out stdout, lastGenerateFallback)) return;
            }
        }
        else
        {
            lastGenerateRoute = "blender";
            // a dial below zero and a project script from before the ADD pass: the old script clamps the dial to 0 and says nothing
            string staleScript = GenerateScriptRefusal(src, unmarkedTwoSided.Length > 0, rigArgs);
            if (staleScript != null) { status = "Generate stopped. " + staleScript; Debug.LogError("[VehicleLab] " + status); return; }
            if (!RunBlender(lastRigArgLine, out stdout)) return;
        }   // argv[41]: double-sided; argv[42..45]: oar parts, sweep, dip, frames; argv[46]: inside-out fix; argv[47]: blade roll; argv[48]: sail parts; argv[49..50]: rigging parts, reduce %; argv[51..52]: structure parts, reduce %; argv[53..54]: body parts, reduce %; argv[55]: flag parts; argv[61..62]: oar reduce %, sail reduce %; argv[63]: preserve parts; argv[64]: rudder reduce %; argv[65]: wheel reduce %; argv[66..67]: flip parts, reduce %; argv[68]: preserve reduce %; argv[69..70]: detail parts, reduce %; argv[71..75]: fold sail at idle, fold frames, curl total, curl reverse, sag
        // SUCCESS = THE SCRIPT'S OWN FINAL MARKER (the documented Blender trap: it exits 0 even when the python
        // script crashes mid-way — without this gate a half-run printed a fake "DONE" with no file on disk).
        string done = stdout.Split('\n').FirstOrDefault(l => l.Contains("VEHICLE RIG DONE"));
        if (done == null || !File.Exists(lastOutGlb))
        {
            status = "Vehicleize FAILED — Blender crashed mid-run (no completion marker" + (File.Exists(lastOutGlb) ? "" : ", no output file") + "). Full Blender output in the Console.";
            Debug.LogError("[VehicleLab] rig run did not complete. Full output:\n" + stdout);
            return;
        }
        {
            var tread = VehicleLabRules.TreadVertsOfLog(stdout);
            treadMeasureKey = measurementKey; treadMeasureAt = DateTime.Now.ToString("HH:mm");
            treadMeasureIn = tread?.inVerts ?? 0; treadMeasureOut = tread?.outVerts ?? 0; treadMeasureCount = tread?.treads ?? 0;
            treadMeasureRigidCount = tread?.rigidTreads ?? 0;
        }
        // THE GUN SPAN SIDECAR (2026-09-26, review of PR #92): the rigger's own breech/muzzle measurement, kept beside
        // the output so the Animation Lab's pivot preview reads it instead of re-deriving a span that disagrees.
        try
        {
            string spanLine = stdout.Split('\n').FirstOrDefault(l => l.StartsWith("VEHICLE GUNSPAN", StringComparison.Ordinal))?.Trim();
            string spanFile = lastOutGlb + ".gun.txt";
            if (!string.IsNullOrEmpty(spanLine)) File.WriteAllText(spanFile, spanLine + "\n");
            else if (File.Exists(spanFile)) File.Delete(spanFile);   // no gun in this rig any more: a stale span would lie
        }
        catch (Exception spanEx) { Debug.LogWarning("[VehicleLab] could not write the gun span sidecar: " + spanEx.Message); }
        string previewProblem = null;
        if (!headless)   // the preview is the window's; a Bake Tests run has no window and writes nothing under Assets/
        {
            if (generatedInProcess)
            {
                try { BuildGlbPreview(lastOutGlb); }
                catch (Exception e) { DestroyPreview(); previewProblem = e.Message; Debug.LogWarning("[VehicleLab] GLB generated, but preview failed: " + e.Message); }
            }
            else
            {
                AssetDatabase.ImportAsset(prevRel, ImportAssetOptions.ForceUpdate);
                var imp = AssetImporter.GetAtPath(prevRel) as ModelImporter;
                if (imp != null && (imp.animationType != ModelImporterAnimationType.Generic || !imp.importAnimation))
                { imp.animationType = ModelImporterAnimationType.Generic; imp.importAnimation = true; imp.SaveAndReimport(); }
                BuildPreview(prevRel);
            }
            // A FRESH RIG PLAYS (2026-11-14, user: "play doesn't work anymore" on a submarine's propeller). The cause was the
            // skin not following the pose (HafModelRig: forceMatrixRecalculationPerRender); this line is what found it - it
            // said the preview held a clip and was playing while the picture stood still. Kept, with the pause cleared: the
            // pause is a saved window setting, and a fresh rig held on its first frame reads as the same fault.
            if (inst != null)
            {
                previewPaused = false; spinT = 0f;
                // Generate blocks editor updates: its elapsed time belongs to the old preview, not the new clip.
                lastTick = EditorApplication.timeSinceStartup;
                Debug.Log("[VehicleLab] preview: " + PreviewPlaybackLine(previewClips?.Select(c => c.name).ToList(), spinClip != null ? spinClip.name : null, spinClip != null ? spinClip.length : 0f));
            }
        }
        // surface the BONE TOTAL prominently (user request): the budget lines are the difference between a
        // clean unit and the bone-index-wall / twitch-ceiling diseases — they were buried in the Console until now
        string bones = stdout.Split('\n').FirstOrDefault(l => l.Contains("VEHICLE armature:"))?.Trim() ?? "";
        string hybrid = string.Join("\n", stdout.Split('\n').Where(l => l.Contains("HYBRID v2") || l.Contains("CELL CLAMP") || l.Contains("RIGID LINKS pace:") || l.Contains("RIGID LINKS circuit:") || l.Contains("RIGID LINKS count:") || l.Contains("no measurable link pitch, so Rigid links did not rebuild it") || l.Contains("(no wrap round it)")).Select(l => l.Trim()).Distinct());
        // a Recoil clip is played only as the Attack clip, and Auto-detect does not assign it: say so where the next step is read
        bool hasRecoilClip = stdout.Contains("VEHICLE RECOIL clip:") || stdout.Contains("VEHICLE ROLLBACK clip:");
        string bakeRecipe = hasRotor
            ? "Animation Lab ▸ State-driven OFF (a rotor spins CONTINUOUSLY), Idle/reference = Spin (full), Convert raw rig ON, " +
              "Fix 100× OFF, Keep bone translations ✓. Bake.  (It is a flyer: the bake grounds it like any model — dial its flying height with Position z.)"
            : "Animation Lab ▸ State-driven, Idle/reference = Spin[0..0], Movement = Spin (full), " + (hasRecoilClip ? "Attack = Recoil, " : "") + "Convert raw rig ON, " +
              "Fix 100× OFF, Keep bone translations ✓. Bake.";
        // The MUZZLE lines are the measured fire origin — the value the Animation Lab's Muzzle offset dial is
        // otherwise found by iterate-and-relaunch. Worth surfacing, not leaving in the Console.
        // WARNINGS ride along too (2026-08-22): the rigger's own safety findings — a recoil stroke that buries the
        // breech, and a split-trail pair that came out un-mirrored — were printed only to the Console, i.e. exactly
        // where a "the rig looks wrong" question does NOT get answered. They are the lines most worth reading.
        string muzzle = string.Join("\n", stdout.Split('\n')
            .Where(l => l.Contains("VEHICLE MUZZLE") || l.Contains("VEHICLE CRADLE") || l.Contains("VEHICLE wheel centre:")   // where Wheel centre = Surface centroid put each bone
                     || l.Contains("VEHICLE wheel grouping:")   // Wheel parts = Every part its own wheel: how many wheels that made
                     || l.Contains("*** WARNING") || l.Contains("DEPLOY gun: SKIPPED"))
            .Select(l => l.Trim()));
        // Native availability is reported separately from the selected route; managed runs must not claim C++ kernels.
        string backend = lastGenerateRoute == "csharp" ? BlenderVehicleRigInProcess.CSharpBackendName(HafNativeKernels.Available) + " (" + HafNativeKernels.Status + ")" : lastGenerateRoute == "csharp-fallback" ? "Blender (C# fallback: " + lastGenerateFallback + ")" : "Blender";
        status = $"DONE → {lastOutGlb}\nBackend: {backend}\n{bones}\n{hybrid}\n{done}\n{muzzle}\n\nNext: Factory ▸ Browse this GLB, Size as usual; " + bakeRecipe;
        if (previewProblem != null) status += "\nPreview unavailable: " + previewProblem;
        if (reprobeNote != null) status += "\n" + reprobeNote;
        if (!headless) EditorGUIUtility.systemCopyBuffer = lastOutGlb;   // ready to paste into the Factory's Browse field
    }

    // The SECOND-MODEL merge argument — TAGGED (merge2=path|off|rot|sx,sy,sz), scanned by the rig script rather
    // than indexed, because probe and rig have different positional layouts and BOTH need the merged scene.
    // '|' is illegal in Windows paths, so the split is unambiguous. Empty when no second model is set.
    // The probe's ORIENTATION argument (review P2, 2026-09-13): the inside-out flip verdicts must be judged in
    // the same straightened frame Generate classifies in, or "re-Probe after straightening" promises a
    // correction that never happens (a 90°-yawed fixture probed 2 flips where Generate reversed 0). Sent only
    // when Orientation is dialed; applied script-side to the classification math alone, never the preview.
    string ProbeRotArg() { var t = ProbeRotText(); return t == null ? "" : $" \"proberot={t}\""; }
    string ProbeRotText()
    {
        if (modelRot == Vector3.zero) return null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return $"{modelRot.x.ToString("0.##", inv)},{modelRot.y.ToString("0.##", inv)},{modelRot.z.ToString("0.##", inv)}";
    }

    // PER-PART PLACEMENT argument (2026-09-20): tagged like merge2= (position-independent in the long argv), travels by
    // FILE like the role lists (hundreds of rows would pass the command-line limit). Only placed parts are written;
    // with none, the stale file is removed and NO argument is passed, so the script never parses an empty list.
    /// <summary>The placement lines' file for the parttx= argument, written when a part is placed; null (and the stale file removed) when none is.</summary>
    string PartTxFile(string projRoot, string prevDir, string baseName)
    {
        string file = Path.Combine(projRoot, prevDir, baseName + "_parttx.txt").Replace('\\', '/');
        var placed = parts.Where(IsPlaced).ToList();
        if (placed.Count == 0) { try { if (File.Exists(file)) File.Delete(file); } catch { } return null; }
        File.WriteAllLines(file, placed.Select(x => VehicleLabRules.PartPlacementLine(x.name, x.offset.x, x.offset.y, x.offset.z, x.scale.x, x.scale.y, x.scale.z)).ToArray());
        return file;
    }

    // THE RIG ARGUMENTS FROM THE WINDOW'S FIELDS: every value the command line is made of, as loaded and normalised here; the
    // same class the drill's jobs writer fills from the recipe's JSON (VehicleRigArgLine.RigArgsFromRecipe).
    VehicleRigArgs RigArgsFromFields(bool fast, string outGlbPath, string previewFbx, Dictionary<string, string> namesFiles, string partTxFile, string twoSidedFile) => new VehicleRigArgs
    {
        fast = fast, srcFile = srcFile, outGlb = outGlbPath, previewFbx = previewFbx, frames = frames, axisChoice = axisChoice, minVerts = minVerts, degrees = degrees,
        treadAdvCells = treadAdvCells, treadCellsPerLink = treadCellsPerLink, tracksStatic = tracksStatic, treadMode = treadMode, treadFollowWheels = treadFollowWheels, treadLinkCount = VehicleLabRules.TreadLinkCount(treadLinkCount), wheelCentre = wheelCentre, wheelGroup = wheelGroup, spinEnabled = spinEnabled,
        waveEnabled = waveEnabled, rockDegrees = rockDegrees, rockFrames = rockFrames, rockAxisChoice = rockAxisChoice, rockHeading = rockHeading, rockPitchDeg = rockPitchDeg,
        rockPitchCycles = rockPitchCycles, rockRollCycles = rockRollCycles, rockPitchPhase = rockPitchPhase, modelRotX = modelRot.x, modelRotY = modelRot.y, modelRotZ = modelRot.z,
        tailAxisChoice = tailAxisChoice, tailYawAdj = tailYawAdj, tailPitchAdj = tailPitchAdj, trailSpreadDeg = trailSpreadDeg, trailFrames = trailFrames,
        gunPivot = gunPivot, gunDeployElev = gunDeployElev, recoilDist = recoilDist, recoilFrames = recoilFrames, recoilLead = recoilLead, rollBack = rollBack, rollFrames = rollFrames, doubleSided = doubleSided, fixInsideOut = fixInsideOut, sailSingleSided = sailSingleSided, rudderSingleSided = rudderSingleSided,
        oarSweepDeg = oarSweepDeg, oarDipDeg = oarDipDeg, oarFrames = oarFrames, oarBladeRollDeg = oarBladeRollDeg, oarLiftDeg = oarLiftDeg, oarRakeDeg = oarRakeDeg, oarPivotPct = oarPivotPct, oarLengthPct = oarLengthPct,
        riggingReducePct = riggingReducePct, structureReducePct = structureReducePct, bodyReducePct = bodyReducePct, oarReducePct = oarReducePct, sailReducePct = sailReducePct, rudderReducePct = rudderReducePct,
        wheelReducePct = wheelReducePct, flipReducePct = flipReducePct, preserveReducePct = preserveReducePct, detailReducePct = detailReducePct, shroudReducePct = shroudReducePct, turretReducePct = turretReducePct, gunReducePct = gunReducePct,
        twoSidedFile = twoSidedFile, chainMarked = ActiveParts.Any(p => p.role == Role.Chain), deckMarked = ActiveParts.Any(p => p.role == Role.Deck), secondariesMarked = ActiveParts.Any(p => p.role == Role.Secondaries),
        secWheelsMarked = ActiveParts.Any(p => p.role == Role.SecondaryWheel),
        bannersMarked = ActiveParts.Any(p => p.role == Role.Banner), bannerHide = bannerHide, keepTexture = keepTexture,
        windowReducePct = windowReducePct, railingReducePct = railingReducePct, chainReducePct = chainReducePct, deckReducePct = deckReducePct, secondariesReducePct = secondariesReducePct, caterpillarReducePct = caterpillarReducePct, defaultReducePct = defaultReducePct, sailFoldIdle = sailFoldIdle, sailFoldFrames = sailFoldFrames, sailFoldAngleDeg = sailFoldAngleDeg, sailFoldReverse = sailFoldReverse, sailFoldSag = sailFoldSag,
        flagFoldOn = flagFoldOn, flagFoldDeg = flagFoldDeg, flagFoldFrames = flagFoldFrames, srcFile2 = srcFile2, model2OffX = model2Off.x, model2OffY = model2Off.y, model2OffZ = model2Off.z,
        model2RotX = model2Rot.x, model2RotY = model2Rot.y, model2RotZ = model2Rot.z, model2ScaleX = model2Scale.x, model2ScaleY = model2Scale.y, model2ScaleZ = model2Scale.z,
        model1Bright = model1Bright, model2Bright = model2Bright, namesFiles = namesFiles, partTxFile = partTxFile,
    };
    internal string lastRigArgLine = "";   // the command line of the last Vehicleize (the Lab gate rows hold it to the recipe reader's)

    /// <summary>The window's fields against the recipe reader (VehicleRigArgLine.RigArgsFromRecipe) on the same recipe file - the
    /// drill's jobs come from the reader, so the two must agree to the character (the names files and placement file aside:
    /// both sides are given placeholders here). Null when they agree, else the first difference.</summary>
    /// <summary>The parity check alone, on a recipe file, without a Generate: a window instance loads it as the Lab does and
    /// its fields are held to the recipe reader's (tools/riganim_unity_import_drill.sh runs this on every saved recipe).</summary>
    internal static string RecipeArgsDisagreement(string recipePath)
    {
        var w = CreateInstance<VehicleLabWindow>();
        try
        {
            w.headless = true; w.headlessDir = "Logs/bake_tests/lab";
            w.LoadRecipeFromPath(recipePath);
            if (!w.recipeReadThisSession) return "the recipe did not load: " + w.status;
            w.lastOutGlb = (w.outGlb ?? "").Replace('\\', '/');
            return w.ArgsDisagreeWithReader(recipePath);
        }
        finally { try { w.DestroyPreview(); } catch { } DestroyImmediate(w); }
    }

    internal string ArgsDisagreeWithReader(string recipePath)
    {
        try
        {
            var reader = VehicleRigArgLine.RigArgsFromRecipe(File.ReadAllText(recipePath));
            var mine = RigArgsFromFields(FastPath, lastOutGlb, "", new Dictionary<string, string>(), null, null);
            var theirs = reader.args; theirs.outGlb = lastOutGlb; theirs.previewFbx = "";
            foreach (var role in VehicleRigArgLine.NamesRoles) { mine.namesFiles[role] = "@" + role; theirs.namesFiles[role] = "@" + role; }
            mine.partTxFile = parts.Any(IsPlaced) ? "placed" : null; theirs.partTxFile = VehicleRigArgLine.PlacementLines(reader).Length > 0 ? "placed" : null;
            var two1 = TwoSidedParts(ActiveParts).Select(x => x.name).ToArray(); var two2 = VehicleRigArgLine.TwoSidedNames(reader);
            mine.twoSidedFile = two1.Length > 0 ? "twosidedparts" : null; theirs.twoSidedFile = two2.Length > 0 ? "twosidedparts" : null;
            var unmarked1 = TwoSidedUnmarkedNames(ActiveParts);
            var unmarked2 = VehicleRigArgLine.TwoSidedUnmarkedNames(reader);
            mine.twoSidedUnmarkedFile = unmarked1.Length > 0 ? "twosidedunmarked" : null;
            theirs.twoSidedUnmarkedFile = unmarked2.Length > 0 ? "twosidedunmarked" : null;
            var a = VehicleRigArgLine.RigArgv(mine).Select(x => x.value).ToList(); var b = VehicleRigArgLine.RigArgv(theirs).Select(x => x.value).ToList();
            for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
                if (i >= a.Count || i >= b.Count || a[i] != b[i]) return $"argument {i}: the window says '{(i < a.Count ? a[i] : "(none)")}', the recipe reader '{(i < b.Count ? b[i] : "(none)")}'";
            foreach (var role in VehicleRigArgLine.NamesRoles)
            {
                var m1 = ActiveParts.Where(x => (int)x.role == VehicleRigArgLine.RoleOfNamesFile[role]).Select(x => x.name).ToArray();
                var m2 = VehicleRigArgLine.NamesOf(reader, role);
                if (!m1.SequenceEqual(m2)) return $"the '{role}' names file: the window lists {m1.Length} name(s), the recipe reader {m2.Length}";
            }
            if (!two1.SequenceEqual(two2)) return $"the two-sided parts file: the window lists {two1.Length} name(s), the recipe reader {two2.Length}";
            if (!unmarked1.SequenceEqual(unmarked2)) return "the two-sided artifact candidates differ";
            var p1 = parts.Where(IsPlaced).Select(x => VehicleLabRules.PartPlacementLine(x.name, x.offset.x, x.offset.y, x.offset.z, x.scale.x, x.scale.y, x.scale.z)).ToArray();
            if (!p1.SequenceEqual(VehicleRigArgLine.PlacementLines(reader))) return "the placement lines differ";
            return null;
        }
        catch (Exception e) { return "the recipe reader failed: " + e.GetType().Name + ": " + e.Message; }
    }

    // The TEXT both paths read - the in-process probe parses these very characters as the script does (VehicleRigArgLine.Merge2Text).
    string Merge2Text() => VehicleRigArgLine.Merge2Text(srcFile2, model2Off.x, model2Off.y, model2Off.z, model2Rot.x, model2Rot.y, model2Rot.z, model2Scale.x, model2Scale.y, model2Scale.z);
    // the probe command's tagged arguments (the rig's come from VehicleRigArgLine.RigArgv, the same texts)
    string Merge2Arg() { var m2 = Merge2Text(); return m2 == null ? "" : $" \"merge2={m2}\""; }
    string BrightArg() { var b = VehicleRigArgLine.BrightText(srcFile2, model1Bright, model2Bright); return b == null ? "" : $" \"bright={b}\""; }
    string PartTxArg(string projRoot, string prevDir, string baseName) { var f = PartTxFile(projRoot, prevDir, baseName); return f == null ? "" : $" \"parttx=@{f}\""; }

    // THE BAKE TESTS' ENTRY (2026-09-25): the saved recipe's source model and the roles it marks, by name - the
    // representative pick and the Workshop row read them without a window (the DTO is private to this one).
    internal static bool ReadRecipe(string recipePath, out string srcFile, out HashSet<string> roles)
    {
        srcFile = ""; roles = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var r = JsonUtility.FromJson<Recipe>(File.ReadAllText(recipePath));
            if (r == null || r.parts == null) return false;
            srcFile = (r.srcFile ?? "").Trim();
            var active = r.useSourceRig && r.boneParts != null && r.boneParts.Count > 0 ? r.boneParts : r.parts;
            foreach (var p in active) roles.Add(p.role.ToString());
            return true;
        }
        catch { return false; }
    }

    // Generate, headless: load the recipe into a window instance that is never shown, point its output at
    // <project>/<workDirRel>/<recipe>_Spin.glb, run the SAME Vehicleize the button runs, hand back the rig script's
    // stdout and the status line. True when the script's completion marker and the file both arrived (the button's
    // own success rule). A cancel from the Bake Tests' bar propagates as OperationCanceledException.
    internal static bool GenerateHeadless(string recipePath, string workDirRel, out string stdout, out string statusText, out string outGlbPath)
        => GenerateHeadless(recipePath, workDirRel, null, out stdout, out statusText, out outGlbPath, out _, out _);

    internal static bool GenerateHeadless(string recipePath, string workDirRel, string routeOverride, out string stdout, out string statusText, out string outGlbPath, out string actualRoute, out string fallback, bool blendersCut = false)
    {
        stdout = ""; statusText = ""; outGlbPath = ""; actualRoute = ""; fallback = "";
        var w = CreateInstance<VehicleLabWindow>();
        try
        {
            w.headless = true; w.headlessDir = (workDirRel ?? "Logs/bake_tests/lab").Replace('\\', '/').TrimEnd('/');
            w.LoadRecipeFromPath(recipePath);
            if (!w.recipeReadThisSession) { statusText = w.status; return false; }
            string projRoot = Directory.GetParent(Application.dataPath).FullName;
            Directory.CreateDirectory(Path.Combine(projRoot, w.headlessDir));
            outGlbPath = Path.Combine(projRoot, w.headlessDir, Path.GetFileNameWithoutExtension(recipePath) + "_Spin.glb").Replace('\\', '/');
            string refusal = VehicleLabSourceGuard.Refusal(w.srcFile, w.srcFile2, outGlbPath);
            if (refusal != null) { statusText = refusal; return false; }   // before deleting any existing output
            try { if (File.Exists(outGlbPath)) File.Delete(outGlbPath); } catch { }
            w.outGlb = outGlbPath;
            if (routeOverride != null) w.generateRoute = BlenderVehicleRigInProcess.NormalizeRoute(routeOverride);
            // blendersCut: a run held against Blender's output. "Keep the texture in place" is the C# route's alone, so a recipe with
            // the box ticked is compared without it - everything else of the recipe still is
            string keepTexture = w.keepTexture; if (blendersCut) w.keepTexture = "";
            w.Vehicleize();
            w.keepTexture = keepTexture;
            actualRoute = w.lastGenerateRoute; fallback = w.lastGenerateFallback;
            stdout = w.lastStdout; statusText = w.status;
            bool ok = w.status.StartsWith("DONE", StringComparison.Ordinal) && File.Exists(outGlbPath);
            // the drill's jobs writer reads the recipe without a window: its arguments must be this window's, to the character
            string disagree = w.ArgsDisagreeWithReader(recipePath);
            if (disagree != null) { statusText = "the rig arguments of the window and of the recipe reader differ - " + disagree; return false; }
            return ok;
        }
        finally { try { w.DestroyPreview(); } catch { } DestroyImmediate(w); }
    }

    // ---- THE PROBE IN C# (2026-10-03, step 3d of replacing Blender). A .glb/.gltf source - with a .glb/.gltf second model or
    // none - is probed in-process by VehicleProbe: the rows Blender's probe would print from the SAME inputs (the merge2, parttx
    // and proberot text this window would hand vehicle_rig.py, parsed as the script parses them), held row for row and bit for
    // bit against Blender's own probe by tools/vehicle_probe_drill.sh, in a fraction of a second instead of 25 s; and the
    // turntable instance is built from the probe's own vertices (VehicleProbePreview) instead of a preview FBX written by
    // Blender, imported and instantiated. OBJ/.blend sources - and a second model of those kinds, or an .fbx the native reader leaves by name - keep the Blender probe.
    // The preview against Unity's import of the Blender preview FBX is a Bake Tests row (VehicleProbePreviewGateTest).
    static bool IsGltf(string p) => HafModelLoader.CanRead(p);   // .glb/.gltf, and .fbx through the native reader (6e)
    bool CanProbeInProcess => IsGltf(srcFile) && (string.IsNullOrWhiteSpace(srcFile2) || IsGltf(srcFile2));

    string TreadMeasurementKey()
    {
        if (FastPath || TreadsStatic || !parts.Any(p => p.role == Role.Caterpillar)) return "";
        // Use the same input fields as Generate, with output paths omitted. The part names, roles and
        // placements normally travel in separate files, so include their contents in the key.
        string inputs = Newtonsoft.Json.JsonConvert.SerializeObject(new
        {
            Sources = CurrentSourceStamp(),
            Args = RigArgsFromFields(false, "", "", new Dictionary<string, string>(), null, null),
            Parts = parts.Select(p => new { p.name, p.role, p.offset.x, p.offset.y, p.offset.z, Scale = new[] { p.scale.x, p.scale.y, p.scale.z } }),
            TwoSided = TwoSidedUnmarkedNames(parts),
        });
        using (var hash = System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(inputs)));
    }

    /// <summary>The source files as they are on disk now, in the shape Probe records (VehicleLabRules.SourceStamp): the Raw
    /// model, and the Second model when one is set. Labels are the fields' names in the window.</summary>
    string CurrentSourceStamp()
    {
        VehicleLabRules.SourceFileState Stat(string label, string path)
        {
            var s = new VehicleLabRules.SourceFileState { Label = label, Path = (path ?? "").Trim() };
            try
            {
                var fi = new FileInfo(s.Path);
                if (s.Path.Length > 0 && fi.Exists) { s.Exists = true; s.WriteTicksUtc = fi.LastWriteTimeUtc.Ticks; s.Length = fi.Length; }
            }
            catch (Exception) { }   // a malformed path reads as missing: the probe then names the real problem
            return s;
        }
        var files = new List<VehicleLabRules.SourceFileState> { Stat("Raw model", srcFile) };
        if (!string.IsNullOrWhiteSpace(srcFile2)) files.Add(Stat("Second model", srcFile2));
        return VehicleLabRules.SourceStamp(files);
    }

    /// <summary>The probe's input from this window's state: the source read, the second model read from the merge2 text, the placed
    /// parts as parttx lines, the Orientation as proberot text - the SAME characters the Blender command line gets, parsed as the
    /// script parses them. False with the script's own VEHICLE ERROR text (a second model that is not on disk).</summary>
    internal bool BuildProbeInput(out VehicleProbe.Input input, out string error)
    {
        error = null;
        input = new VehicleProbe.Input { Model = HafModelLoader.ReadForVehicleOrThrow(srcFile) };   // an .fbx the reader leaves by name throws: the probe takes Blender
        string merge2 = Merge2Text();
        if (merge2 != null && !input.SetSecond(merge2, HafModelLoader.ReadForVehicleOrThrow, out error)) return false;
        input.AddPlacementLines(parts.Where(IsPlaced).Select(x => VehicleLabRules.PartPlacementLine(x.name, x.offset.x, x.offset.y, x.offset.z, x.scale.x, x.scale.y, x.scale.z)));
        string rot = ProbeRotText();
        if (rot != null) input.SetProbeRotation(rot);
        return true;
    }

    HafModel[] PreviewModels(VehicleProbe.Input input) => input.Second != null ? new[] { input.Model, input.Second } : new[] { input.Model };
    float[] PreviewBrightness(VehicleProbe.Input input) => new[] { model1Bright, input.Second != null ? model2Bright : 1f };

    bool ProbeInProcess(out List<string> rows, out GameObject preview, out List<UnityEngine.Object> previewObjects, out bool useBlender)
    {
        rows = null; preview = null; previewObjects = new List<UnityEngine.Object>(); useBlender = false;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // the progress bar moves with the probe's stages (the Blender path's bar stood still for its 25 s): reading, then what
        // VehicleProbe.Run reports as it goes, then the preview
        int stage = 0; const int stages = 9;
        void Bar(string what) { if (!headless) EditorUtility.DisplayProgressBar("Vehicle Lab", "Probing in-process: " + what, Mathf.Clamp01(++stage / (float)stages)); }
        try
        {
            Bar("reading " + Path.GetFileName(srcFile) + (string.IsNullOrWhiteSpace(srcFile2) ? "" : " and " + Path.GetFileName(srcFile2.Trim())));
            if (!BuildProbeInput(out var input, out string error))
            { status = "VEHICLE ERROR: " + error; Debug.LogError("[VehicleLab] probe: " + error); return false; }   // the script's own refusals, word for word
            string fallback = input.InProcessFallbackReason();
            if (fallback != null)
            { useBlender = true; Debug.Log("[VehicleLab] probe: using Blender because " + fallback + "."); return false; }
            input.Progress = Bar;
            var r = VehicleProbe.Run(input);
            // each part's triangles and the quads the game would count for them (Verify's raw counts), before the preview takes the meshes
            probeCounts = new Dictionary<string, (int tris, int quads)>(StringComparer.Ordinal);
            foreach (var part in r.Parts) if (part.Mesh?.Tris != null) probeCounts[part.Name] = (part.Mesh.Tris.Length / 3, QuadEstimate.EstimateQuads(part.Mesh.Tris));
            rows = r.Notes.Select(n => "VEHICLE " + n).Concat(r.RigBones.Select(b => b.Row)).Concat(r.Parts.Select(p => p.Row)).ToList();
            Bar("preview");
            preview = VehicleProbePreview.Build(r, PreviewModels(input), PreviewBrightness(input), previewObjects);
            sw.Stop();
            // console headline = the OUTCOME, as the Blender path logs it (the rows themselves would bury it)
            // the kernels line says whether hafkernels.dll ran (a managed probe is correct, and three times slower: PR #199)
            Debug.Log($"[VehicleLab] probe (C#, in-process): {r.Parts.Count} part(s) found   ({sw.Elapsed.TotalSeconds:0.00}s, read + probe + preview; kernels {HafNativeKernels.Status})\n" + string.Join("\n", r.Notes.Select(n => "VEHICLE " + n)));
            return true;
        }
        catch (Exception e)
        {
            // The C# reader deliberately refuses extensions it cannot interpret (e.g. Draco). Blender can still
            // import those glTFs; choosing the new fast path must not remove the old format support.
            if (e is InvalidDataException || e is NotSupportedException)
            { useBlender = true; Debug.Log("[VehicleLab] probe: using Blender because " + (HafModelLoader.IsNamedFbxLeave(e.Message) ? e.Message : "the C# reader cannot handle this input: " + e.Message)); }
            else
            { status = "Probe failed: " + e.Message; Debug.LogError("[VehicleLab] probe (C#, in-process) failed on " + srcFile + "\n" + e); }
            if (preview != null) { DestroyImmediate(preview); preview = null; }
            foreach (var o in previewObjects) if (o != null) DestroyImmediate(o);
            previewObjects.Clear();
            return false;
        }
        finally { if (!headless) EditorUtility.ClearProgressBar(); }
    }

    // THE BAKE TESTS' ENTRY (VehicleProbePreviewGateTest): the in-process probe and its preview for a saved recipe, in a window
    // instance never shown - the SAME input the Probe parts button builds. False, with the reason, for a recipe the in-process
    // path does not take (OBJ/.blend or a named FBX source/second-model limit) or whose second model is not on disk.
    internal static bool ProbeRecipeHeadless(string recipePath, List<UnityEngine.Object> assets, out VehicleProbe.Result result, out GameObject preview, out string error)
    {
        result = null; preview = null; error = null;
        var w = CreateInstance<VehicleLabWindow>();
        try
        {
            w.headless = true;
            w.LoadRecipeFromPath(recipePath);
            if (!w.recipeReadThisSession) { error = w.status; return false; }
            if (!w.CanProbeInProcess) { error = "an OBJ/.blend source or second model: Blender's probe, not this one"; return false; }
            if (!w.BuildProbeInput(out var input, out error)) return false;
            string fallback = input.InProcessFallbackReason();
            if (fallback != null) { error = "the Lab would use Blender for this recipe: " + fallback; return false; }
            result = VehicleProbe.Run(input);
            preview = VehicleProbePreview.Build(result, w.PreviewModels(input), w.PreviewBrightness(input), assets);
            return true;
        }
        catch (NotSupportedException e) when (HafModelLoader.IsNamedFbxLeave(e.Message))
        { error = e.Message; return false; }   // a named vehicle/import limit is a SKIP in the preview acceptance row
        finally { DestroyImmediate(w); }
    }

    bool RunBlender(string args, out string stdout, string fallbackReason = null)
    {
        stdout = "";
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string script = HafPackageContext.ToolPath("vehicle_rig.py");
        if (!File.Exists(script)) { status = "Tools/vehicle_rig.py missing."; return false; }
        try
        {
            string blender = BlenderExecutablePath(true);
            if (!File.Exists(blender))
            {
                status = string.IsNullOrEmpty(fallbackReason) ? "Blender is unavailable. "
                    : "Blender fallback is unavailable. C# cannot complete this model: " + fallbackReason + ". ";
                status += "Install Blender or set its executable in the Model Factory Settings.";
                return false;
            }
            if (!headless) EditorUtility.DisplayProgressBar("Vehicle Lab", "Running Blender…", 0.4f);   // headless: the Bake Tests' own bar is up
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var p = new System.Diagnostics.Process();
            p.StartInfo.FileName = blender;
            p.StartInfo.Arguments = $"{BakerRules.BlenderScript(script)} -- {args}";
            p.StartInfo.UseShellExecute = false; p.StartInfo.CreateNoWindow = true;
            p.StartInfo.RedirectStandardOutput = true; p.StartInfo.RedirectStandardError = true;
            p.Start();
            if (!string.IsNullOrEmpty(fallbackReason))
            {
                lastGenerateRoute = "csharp-fallback";
                Debug.Log("[VehicleLab] Generate: using Blender because " + fallbackReason);
            }
            if (!UniversalBaker.RunBounded(p, 300000, out stdout, out string stderr)) { status = "Blender timed out (5 min)."; return false; }
            lastStdout = stdout;
            // THE SCRIPT'S OWN DIAGNOSIS FIRST: vehicle_rig says "VEHICLE ERROR: <why>" and sys.exit(1)s - that exit was
            // always 1, so a generic exit check ahead of this would replace the reason with "crashed" (review of PR #107).
            if (stdout.Contains("VEHICLE ERROR"))
            { status = stdout.Split('\n').FirstOrDefault(l => l.Contains("VEHICLE ERROR")) ?? "Blender step failed."; Debug.LogError("[VehicleLab]\n" + stdout + "\n--- stderr ---\n" + stderr); return false; }
            // Then the crash it did NOT diagnose: an uncaught exception exits 1 since BakerRules.BlenderScript. The rig path
            // also gates on its own DONE marker; the probe path did not, and a crash mid-probe handed back a partial PART
            // list as the model's parts.
            if (p.ExitCode != 0)
            { status = $"Blender crashed (exit {p.ExitCode}) — the traceback is in the Console."; Debug.LogError("[VehicleLab] Blender crashed (exit " + p.ExitCode + ").\n" + stdout + "\n--- stderr ---\n" + stderr); return false; }
            sw.Stop();
            // console headline = the OUTCOME (collapsed console shows the first line; the old raw dump buried the
            // DONE line and spammed thousands of PART rows)
            var lines = stdout.Split('\n').Where(l => l.StartsWith("VEHICLE")).Select(l => l.TrimEnd()).ToList();
            int partCount = stdout.Split('\n').Count(l => l.StartsWith("PART|"));
            string headline = lines.LastOrDefault(l => l.Contains("RIG DONE"))
                            ?? (partCount > 0 ? $"probe: {partCount} part(s) found" : lines.LastOrDefault() ?? "run complete");
            Debug.Log($"[VehicleLab] {headline}   ({sw.Elapsed.TotalSeconds:0.0}s)\n" + string.Join("\n", lines));
            return true;
        }
        catch (OperationCanceledException) when (headless) { throw; }   // a Bake Tests cancel (RunBounded killed the step) passes through to the runner
        catch (Exception e) { status = "Blender run failed: " + e.Message; return false; }
        finally { if (!headless) EditorUtility.ClearProgressBar(); }
    }

    // ---- turntable preview: the imported preview FBX rendered as a REAL instance (AddSingleGO — Law 4: never
    // hand-rolled mesh draws), its Spin clip sampled on a loop so the wheels visibly turn. Drag orbits, wheel zooms.
    /// <summary>What a fresh rig preview holds, for the Console: the clips and the one that plays.</summary>
    internal static string PreviewPlaybackLine(List<string> clips, string playing, float seconds)
        => clips == null || clips.Count == 0 || playing == null ? "no clip to play (the rig has no animation)"
         : clips.Count + " clip(s) [" + string.Join(", ", clips) + "], playing '" + playing + "' (" + seconds.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " s)";

    internal void BuildGlbPreview(string glb)
    {
        DestroyPreview(); var owned = new List<UnityEngine.Object>();
        try
        {
            var rig = HafModelRig.Build(GlbReader.Read(glb), owned, forFactory: true);
            var clips = rig.Clips.OrderBy(c => c.name.EndsWith("Spin", StringComparison.Ordinal) ? 0 : 1).ThenBy(c => c.name, StringComparer.Ordinal).ToList();
            AttachPreview(rig.Root, clips, owned);
        }
        catch
        {
            foreach (var asset in owned) if (asset != null) DestroyImmediate(asset);
            throw;
        }
    }

    void BuildPreview(string prevRel)
    {
        DestroyPreview();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prevRel);
        if (prefab == null) return;
        // Spin FIRST (2026-09-05 user request): plain OrderBy put "Furl" alphabetically ahead of "Spin", so the
        // preview opened on the sail stance instead of the motion everyone actually judges. Spin is the primary
        // clip everywhere else in the pipeline — it leads here too; the rest stay alphabetical after it.
        previewClips = AssetDatabase.LoadAllAssetsAtPath(prevRel).OfType<AnimationClip>()
                                    .Where(c => c != null && !c.name.StartsWith("__preview"))
                                    .OrderBy(c => c.name.EndsWith("Spin") ? 0 : 1).ThenBy(c => c.name).ToList();
        AttachPreview(Instantiate(prefab), previewClips, null);
    }
    // The turntable instance - the preview FBX's, or the one the in-process probe built from its own parts (VehicleProbePreview;
    // `assets` are the meshes, materials and textures made for it, destroyed with it). Spin FIRST in the clip list, as above.
    void AttachPreview(GameObject go, List<AnimationClip> clips, List<UnityEngine.Object> assets)
    {
        previewClips = clips ?? new List<AnimationClip>(); previewAssets = assets;
        if (previewClipIdx >= previewClips.Count) previewClipIdx = 0;
        spinClip = previewClips.Count > 0 ? previewClips[previewClipIdx] : null;
        if (pru == null) pru = new PreviewRenderUtility();
        inst = go;
        pru.AddSingleGO(inst);
        checkerOriginals = null;
        if (previewChecker) ApplyChecker(true);   // fresh instance: repaint it
        boundsValid = false; spinT = 0f;
        // REFRAME on every fresh preview (2026-07-27 user request): a leftover pan/zoom from inspecting the
        // previous rig can frame empty space ("I lost the item from view" after re-Vehicleize). Orbit angle is
        // kept — it's a viewing preference, not a framing offset.
        previewPan = Vector2.zero; zoom = 1.5f;
    }
    // Paint (or unpaint) the live preview instance with the checker skin. Originals are remembered per renderer so
    // toggling off restores exactly what the import gave us. Clears any part highlight first: the highlight stores
    // "the materials that were there" to restore later, and swapping underneath it would strand stale entries.
    void ApplyChecker(bool on)
    {
        if (inst == null) return;
        if (highlightedRenderers != null) SelectPart(null);
        if (on)
        {
            if (checkerTex == null)
            {
                const int N = 64, CELL = 8;   // 8-px squares: reads clearly at any turntable zoom
                checkerTex = new Texture2D(N, N) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                        checkerTex.SetPixel(x, y, ((x / CELL + y / CELL) & 1) == 0
                            ? new Color(0.82f, 0.82f, 0.80f) : new Color(0.20f, 0.22f, 0.26f));
                checkerTex.Apply();
            }
            if (checkerMat == null)
            {
                checkerMat = new Material(Shader.Find("Standard")) { hideFlags = HideFlags.HideAndDontSave, mainTexture = checkerTex };
                checkerMat.SetFloat("_Glossiness", 0.05f);
                checkerMat.mainTextureScale = new Vector2(4f, 4f);   // a few squares per part, whatever the UV layout
            }
            checkerOriginals = new Dictionary<Renderer, Material[]>();
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                checkerOriginals[r] = r.sharedMaterials;
                r.sharedMaterials = Enumerable.Repeat(checkerMat, Mathf.Max(1, r.sharedMaterials.Length)).ToArray();
            }
        }
        else if (checkerOriginals != null)
        {
            foreach (var kv in checkerOriginals)
                try { if (kv.Key != null) kv.Key.sharedMaterials = kv.Value; } catch { }
            checkerOriginals = null;
        }
    }

    void DestroyPreview()
    {
        if (inst != null) { DestroyImmediate(inst); inst = null; }
        if (previewAssets != null) { foreach (var o in previewAssets) if (o != null) DestroyImmediate(o); previewAssets = null; }   // the in-process preview's meshes, materials, textures
        boneShards = null; highlightedRenderers = null; highlightedOriginals = null;   // per-instance caches die with it
        spinClip = null; previewClips = null; boundsValid = false;
        selectedPart = ""; highlightedRenderers = null; highlightedOriginals = null;
    }
    void HandlePreviewInput(Rect rect)
    {
        var e = Event.current;
        if (!rect.Contains(e.mousePosition)) return;
        // zoom-out ceiling 50 (was 5): with a TINY part focused, distance scales off its bounds — seeing the part
        // in the context of the whole vehicle needs an order of magnitude more headroom.
        // zoom-in floor 0.1 (was 0.2; 2026-09-21, user: "zoom in twice as much" — placing a floating prop against
        // its deck wants the seam filling the view). dist = radius*2*zoom, so the camera sits 0.2 radius from the
        // focus centre; the near plane is a fixed 0.01 and the radius floor is 0.1, so nothing clips even then.
        if (e.type == EventType.ScrollWheel) { zoom = Mathf.Clamp(zoom * Mathf.Pow(1.12f, e.delta.y > 0 ? 1f : -1f), 0.1f, 50f); e.Use(); }
        else if (e.type == EventType.MouseDrag && e.button == 0) { orbit += new Vector2(e.delta.x, -e.delta.y) * 0.7f; orbit.y = Mathf.Clamp(orbit.y, -89f, 89f); e.Use(); }
        else if (e.type == EventType.MouseDrag && (e.button == 1 || e.button == 2))
        {
            // middle/right-drag pans in the camera plane (ported from the Factory preview, 2026-07-27 user
            // request — inspecting corner details like the spoke wheels); scaled by radius at render time
            previewPan += new Vector2(-e.delta.x, e.delta.y) * 0.0035f;
            e.Use();
        }
    }
    void RenderPreview(Rect rect)
    {
        if (inst == null || pru == null) return;
        if (spinClip != null && spinClip.length > 0.01f)
            spinClip.SampleAnimation(inst, spinT % spinClip.length);
        if (!boundsValid)
        {
            bool first = true;
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
            { if (r == null) continue; if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds); }
            boundsValid = !first;
            if (boundsValid) fullRadius = bounds.extents.magnitude;
        }
        if (!boundsValid) return;
        pru.BeginPreview(rect, GUIStyle.none);
        var cam = pru.camera;
        float radius = Mathf.Max(bounds.extents.magnitude, 0.1f);
        float dist = radius * 2f * zoom;
        var rot = Quaternion.Euler(-orbit.y, orbit.x, 0f);
        // pan shifts the look target along the camera's right/up axes (× dist so it tracks the cursor at any zoom)
        var lookAt = bounds.center + rot * new Vector3(previewPan.x, previewPan.y, 0f) * dist;
        cam.transform.position = lookAt + rot * (Vector3.back * dist);
        cam.transform.rotation = Quaternion.LookRotation(lookAt - cam.transform.position);
        // far-plane margin uses the WHOLE model's radius: with a tiny part focused, `radius` is that part's — a
        // part-scaled margin put the far plane just behind the shard and visibly carved the vehicle away on zoom-out.
        cam.nearClipPlane = 0.01f; cam.farClipPlane = dist + Mathf.Max(radius, fullRadius) * 4f; cam.fieldOfView = 30f;
        pru.lights[0].intensity = 1.3f;
        pru.lights[0].transform.rotation = Quaternion.Euler(45f, 45f, 0f);
        if (pru.lights.Length > 1) pru.lights[1].intensity = 0.6f;
        pru.ambientColor = new Color(0.3f, 0.3f, 0.3f);
        SubmitWaterline(radius);   // queued for THIS render — DrawMesh must precede cam.Render()
        SubmitLevelLine(radius);   // the horizontal reference at rotor height
        cam.Render();
        GUI.DrawTexture(rect, pru.EndPreview(), ScaleMode.StretchToFill, false);
    }
}
