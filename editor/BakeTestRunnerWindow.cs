// BakeTestRunnerWindow.cs — THE central testing suite (Tools ▸ HAF ▸ Bake Tests…).
//
// Seven bare menu items ("Bake Conversion Gate Test (litmus)"?) meant nobody could tell what a test did — or which
// to run — without reading source (user, 2026-08-20: "this looks ridiculous… we need a specialized testing dialog
// with clear explanation what we are testing… the center testing suite with clear UI feedback"). This window
// replaces ALL of them:
//   * every bake integration test is one ROW — a plain-language what-it-tests, what it costs, a checkbox,
//   * Quick/Everything presets and ONE Run button,
//   * FIRE AND FORGET: the whole selected set runs in ONE synchronous call behind a cancellable progress bar, so it
//     completes with the editor unfocused/minimised (an editor-tick queue silently STOPPED when you alt-tabbed away),
//     and the report is rewritten after every test so an interrupted run still leaves what finished,
//   * per-row expandable detail (the full per-model lines, in the window — the Console keeps the deep errors),
//   * one durable report per run: Logs/haf_bake_tests_report.txt (the editor twin of the runtime's
//     haf_smoke_report.txt), so "did the tests pass before this release?" has an answer after the window closes.
// The tests themselves live unchanged in BakeSmokeTest / BakeFeatureTest / ConversionGateTest — they just return a
// BakeTestSection now instead of each talking to its own dialog.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// What every bake test hands back: counts + the human-readable detail its dialog used to show.
public class BakeTestSection
{
    public string title;
    public int pass, fail, skip;
    public double seconds;      // wall time for this row — filled by the runner, shown per row and in the report
    public string body;
}

public class BakeTestRunnerWindow : EditorWindow
{
    class TestRow
    {
        public string name;            // row title (also the report section title)
        public string what;            // plain language: WHAT is being tested and how
        public string cost;            // what running it costs (time / dependencies)
        public bool needsBlender;      // auto-skipped when Blender is missing
        public bool quick;             // part of the "Quick" preset
        public string group;           // rows sharing a group are mutually exclusive (radio behavior)
        public bool thorough;          // the group member the "Everything" preset picks
        public bool on;                // checkbox state
        public Func<BakeTestSection> run;
        public BakeTestSection last;   // result of the most recent run (this session)
        public bool open;              // detail foldout
        public bool kernels;           // its pipeline can reach a C++ kernel (HafNativeKernels): the Kernels dropdown applies to it
        public List<BakeTestSection> results = new List<BakeTestSection>();   // this run's passes - two under "Both", else one
    }

    // Set for the duration of a run: true when the converted-rigs row is part of THIS run, which is the only
    // condition under which the catalog row may hand its converted models over (see BakeSmokeTest.RunAllSection).
    // A field rather than a parameter because each row is a plain Func — the runner owns the cross-row knowledge.
    static bool ConversionRowSelected;

    List<TestRow> rows;
    Vector2 scroll;
    string lastReportPath, lastVerdict;
    GUIStyle wrap, mono, wrapBold;

    // Run state. `pending` is what's left to do; it exists so OnGUI can say so, NOT to drive the run — the run is one
    // synchronous loop (see StartRun), which is what lets it finish while the editor sits unfocused.
    Queue<TestRow> pending;
    TestRow current;
    List<BakeTestSection> collected;
    System.Diagnostics.Stopwatch runWatch;
    bool blenderAtRunStart;
    // WHICH CODE THE ROWS EXERCISE (2026-10-28, user: "it should now also test with c++" / "make it configurable with a
    // combobox"): the C++ kernels or their C# twins, a process-wide switch (HafNativeKernels.Available). The window used
    // to run whatever the switch held and the report never said which - a stale DLL made every row a managed run that
    // still passed. The dropdown (EditorPrefs) picks the mode, BakeTestKernelPlan turns it into passes per row, the loader
    // row at the top fails when the DLL did not load, and the report header names mode and loaded status.
    BakeTestKernelMode kernelMode;
    static string kernelHeader;   // the report's "Kernels:" line for the run on the stack (static: WriteReport is)
    // WHICH COMMIT THE RUN EXERCISED (2026-12-28, review 10: the report named no code, and four reviews in a row had to
    // dig the answer out of golden headers). The checkout's id when the run started, set beside the id Unity loaded
    // the code at and the id at the end: the report's "Code:" line and the run record (BakeTestRunRecord).
    static string revAtRunStart;
    bool runEverything; int runRowsTicked;   // what was ticked when Run was pressed: the record says whether it was the Everything set
    struct Planned { public TestRow row; public BakeTestKernelPlan.Pass pass; }

    [MenuItem("Tools/HAF/Bake Tests…", false, 30)]
    static void Open() => GetWindow<BakeTestRunnerWindow>("Bake Tests");

    void OnEnable()
    {
        kernelMode = BakeTestKernelPlan.ParseMode(EditorPrefs.GetInt(BakeTestKernelPlan.PrefsKey, 0));
        rows = new List<TestRow>
        {
            new TestRow { name = "Do the C++ kernels load? (hafkernels.dll in this editor process)", quick = true, on = true,
                cost = "instant",
                what = "Reads HafNativeKernels.LoadStatus: PASS when the native DLL loaded with the version this editor expects, FAIL when " +
                       "the editor fell back to the C# twins (a stale DLL after an update - restart Unity - or a missing plugin), SKIP " +
                       "only for the deliberate HAF_NATIVE_KERNELS=0. The Kernels dropdown above decides what the rows marked " +
                       "'C++ kernels' run: the kernels, the C# twins, or both in turn under distinct titles - each pass against the " +
                       "same goldens and Blender comparisons, with each pass judged by that row's existing checks. The kernel mode keeps the row's Blender/C# backend choice; select the in-process or Generate acceptance rows for explicit C# coverage.",
                run = () => { BakeTestKernelPlan.Loader(HafNativeKernels.LoadStatus, kernelMode, out int p, out int f, out int sk, out string body);
                              return new BakeTestSection { pass = p, fail = f, skip = sk, body = body }; } },

            new TestRow { name = "Does the baker still work? (one model per path)", kernels = true, quick = true, on = true, needsBlender = true, group = "smoke",
                cost = "a handful of real bakes (~minutes)",
                what = "Re-bakes ONE representative model per bake path (static / animated / rig-converted, per material " +
                       "mode) under a throwaway name and checks the baked assets exist and are not empty stubs. The " +
                       "quick \"did I break the baker?\" check after baker changes. (The 'smoke test'.)",
                run = BakeSmokeTest.RunRepresentativesSection },

            new TestRow { name = "Does every model still bake? (whole catalog)", kernels = true, needsBlender = true, group = "smoke", thorough = true,
                cost = "one full bake per registry model — slow",
                what = "The same check as the row above, but for EVERY registry entry, not just representatives. " +
                       "Mutually exclusive with that row (this one already covers everything it bakes). Run before a release. " +
                       "When the converted-rigs row is also selected, those models are baked once there rather than twice — " +
                       "it asserts these same assets, so nothing is lost and a full run is minutes shorter.",
                run = () => BakeSmokeTest.RunAllSection(skipConverted: ConversionRowSelected) },

            new TestRow { name = "Do the bake options do what they claim? (synthetic cubes)", quick = true, on = true,
                cost = "~15 fast cube bakes, no Blender",
                what = "Bakes tiny synthetic cubes with one baker option toggled at a time — double-sided, normal modes, " +
                       "heightUV, atlas size cap, size, position offset, winding fix, multi-material, brightness/" +
                       "saturation — and asserts each one measurably changed the baked result. Also proves the rollback " +
                       "safety net restores your assets after a FAILED re-bake. (The 'feature test', Tier 1.)",
                run = BakeFeatureTest.RunTier1Section },

            new TestRow { name = "Do the Blender + animation options work? (real rigs)", kernels = true, needsBlender = true,
                cost = "real Blender bakes — slow",
                what = "The options a cube can't exercise: triangle-budget decimation (targetTris), removing a named " +
                       "part (stripParts), and the full ANIMATED pipeline end-to-end on two real rigged models borrowed " +
                       "from the registry (skeleton + clip must come out). (The 'feature test', Tier 2.)",
                run = BakeFeatureTest.RunTier2Section },

            new TestRow { name = "Is rig conversion still correct? (control rig)", kernels = true, quick = true, on = true, needsBlender = true,
                cost = "one synthetic rig bake (fast after the first run)",
                what = "Synthesizes a known 12-bone test rig (the 'litmus'), bakes it through the raw-rig conversion, " +
                       "and checks the four invariants the game silently requires: every bone scale exactly 1, parents " +
                       "sorted before children, rotation-only clips, and the animation actually baked. Each invariant " +
                       "was once violated and cost hours of in-game diagnosis. This is the CONTROL for the row below: " +
                       "a synthetic rig separates 'the pipeline broke' from 'this model broke'.",
                run = ConversionGateTest.RunLitmusSection },

            new TestRow { name = "Do the real rigs still convert correctly? (every converted model)", kernels = true, needsBlender = true,
                cost = "a full conversion bake per converted model — slow",
                what = "The same four invariants, but on every REAL converted rig in the registry (animated + 'Convert " +
                       "raw rig', e.g. the Combine soldier's 62-bone auto-rig). The strongest net; needs each source " +
                       "model file on disk. COMPLEMENTS the control-rig row (different fixtures, nothing baked twice): a " +
                       "real rig failing while the control passes points at the model, not the pipeline.",
                run = ConversionGateTest.RunRegistryConvertedSection },

            new TestRow { name = "Did a deploy model change unexpectedly? (golden snapshot)", needsBlender = true,
                cost = "one Blender conversion + bone dump per deploy model",
                what = "Re-runs the deploy conversion for every deploy-converted model (the m114 howitzers, T-62) and " +
                       "diffs the resulting bone poses against a blessed golden snapshot. Catches the per-model " +
                       "regressions the invariant checks can't (the crossed-legs class of bug). NO overlap with the two " +
                       "rows above — they SKIP deploy-convert models entirely.",
                run = ConversionGateTest.RunDeployGoldenSection },

            // THE WORKSHOP AND THE VEHICLE LAB (2026-09-25, user: "could you add fuse and split and extra generate test
            // to the bake test"): the two tools no row exercised - split/tear/fuse on real ships, and the Lab's Generate.
            new TestRow { name = "Does the Model Workshop still split, tear and fuse? (every recipe's source)", kernels = true, quick = true, on = true,
                cost = "in-memory Workshop passes over every Vehicle Lab recipe's source GLB — no Blender, minutes",
                what = "Runs the Workshop's split (every multi-island part; no merge, and the 1% default), a tear (the " +
                       "smallest multi-island part — a tear costs minutes on a large one) and a fuse of the largest parts " +
                       "up to 150k triangles into one shell, on every GLB a Vehicle Lab recipe names as its source, in " +
                       "memory (nothing on disk is touched), and checks: no " +
                       "triangle is lost by a split or a tear, every split child is one island, node names stay unique, " +
                       "the fused shell is in the output with the reported triangle count, and every source triangle is " +
                       "in it or counted as a hidden twin left out. Then diffs the counts — parts, islands, children, welded vertices, faces rewound — " +
                       "against a blessed golden (Tools/workshop_golden/<file>.txt; the first run captures it). A " +
                       "rewound-faces count that moves on a ship nobody touched is a direction-pass regression.",
                run = WorkshopGateTest.RunSection },

            // THE glTF CLIP PLAYER (2026-10-03, step 4): the Clip Range picker's in-process rig, every registry model, Unity's own
            // skinning against the reader's posed vertices - the check the push gate cannot run (it needs Unity's runtime).
            new TestRow { name = "Does the glTF clip player match the reader? (every registry model, in Unity)", quick = true, on = true,
                cost = "the reader and a live rig per registry .glb, in memory - seconds to a minute, no Blender",
                what = "Builds the Clip Range picker's in-process rig (HafModelRig: hierarchy, skinned meshes, one legacy clip per " +
                       "animation) for every registry .glb/.gltf and the fixtures, samples each clip at its first frame and at " +
                       "its middle frame, bakes every skinned mesh through Unity's own skinning and sets every vertex beside the " +
                       "reader's posed world position (HafTransforms, the Blender-drilled chain) in the preview frame, within 1e-4 " +
                       "of the model's extent; static meshes through their transforms likewise; the clip names must be Blender's " +
                       "track names. A leaked Unity mesh fails.",
                run = HafModelRigHeadlessTest.RunSection },

            // THE MODEL PREP IN C# (2026-10-08, step 5): the push gate holds the in-process prep to Blender's outside Unity; that
            // it gives the same file under Unity's own Mono is this row's to show - and it needs Blender for the other side.
            new TestRow { name = "Does the in-process model prep match Blender's? (every registry model that reduces, in Unity)", kernels = true, quick = false, on = false,
                cost = "Blender's prep and the converter twice per registry .glb with a reduce target - minutes",
                what = "For every registry entry that preps a .glb/.gltf (a reduce target, with its strip list), prepares the file " +
                       "in process (BlenderPrep) AND with Blender's prep_model.py, runs the Factory's converter on both at the " +
                       "entry's own grid and compares its two output folders file by file, byte for byte. An entry the C# prep " +
                       "leaves to Blender is a SKIP that says why (an animated file, a JPEG whose alpha is read, ...). A " +
                       "difference here and none in the push gate means Unity's runtime computes something differently.",
                run = BlenderPrepHeadlessTest.RunSection },

            // THE DISTRICT FRAME (2026-11-02): the static Factory bakes in the baker's Z-up frame since 2026-09-12, and the district
            // wrapper had drawn that frame as Y-up ever since - every district baked after the change lay on its side.
            new TestRow { name = "Does the district draw the baker's frame upright? (a box through BakeFxMesh, as the game draws it)", quick = true, on = true,
                cost = "three tiny compositions and three FxMesh bakes of an eight-vertex box - a second",
                what = "Bakes a box authored in the baker's Z-up frame through the real BakeFxMesh with the draw angles the District " +
                       "Factory writes (DistrictBaker.DrawAngles: legacy import angles, the frame stood up, then Facing), reads the FxMesh " +
                       "back and measures the box under the asset's own angles - as the game draws it: standing on its footprint, floor on " +
                       "the tile, centred; Facing 90 turns it; a legacy roll about the baker's up turns it too. Also checks an asymmetric " +
                       "part and its copy: upright, grounded and placed by their own Facing, with normals/tangents in the same frame. SKIP without the SDK.",
                run = DistrictFrameHeadlessTest.RunSection },

            // THE DEPLOY CONVERSION IN C# (2026-10-13, after parts 1-8c of replacing Blender): wired into the Factory on 2026-10-11
            // and never run in Unity until this row; the push gate holds it to the script outside Unity and never on the T-62.
            new TestRow { name = "Does the in-process deploy conversion match Blender's? (every registry model that deploys, in Unity)", kernels = true, quick = false, on = true, needsBlender = true,
                cost = "the port and deploy_convert.py once per deploying registry entry - the T-62 alone is minutes",
                what = "For every registry entry with deployConvert on, builds the argv the Factory hands both paths (UniversalBaker.DeployArgv), " +
                       "converts the raw source in process (BlenderDeployInProcess) AND with Blender's deploy_convert.py, and compares the two " +
                       "written GLBs byte for byte (a difference is read back and named field by field). A shape the port leaves to Blender by " +
                       "name is a SKIP that says why; a port that CRASHES is a FAIL here - the Factory would quietly let Blender convert.",
                run = BlenderDeployHeadlessTest.RunSection },

            // THE RIG SLIM IN C# (2026-10-14, step (g) of the rig_anim port): the Factory's GLB rig route, opt-in per recipe until this
            // row has passed on every animated registry rig; the push gate holds the port to rig_anim.py outside Unity.
            new TestRow { name = "Does the in-process rig slim match Blender's GLB export? (every animated registry rig with a glTF or FBX source, in Unity)", kernels = true, quick = false, on = true, needsBlender = true,
                cost = "the port and Blender's rig_anim_glb.py once per animated registry entry - a minute or two each in Blender",
                what = "For every animated registry entry with a .glb/.gltf/.fbx source (a deploying entry's converted rig, from its cache; an .fbx is read by the native reader, Blender's side runs on Blender's own GLB export of it), builds the argv the " +
                       "Factory hands both routes (UniversalBaker.RigAnimArgv), slims the rig in process (BlenderRigAnimInProcess, the GLB route) AND with " +
                       "Blender's Tools/rig_anim_glb.py (rig_anim.py cut before its FBX export, then one glTF export), and compares the two written GLBs byte " +
                       "for byte (a difference is read back and named field by field) and the extracted albedo. A shape the port leaves to Blender by name is a " +
                       "SKIP that says why; a port that CRASHES is a FAIL here - the Factory would quietly take the FBX route. The GLB route becomes the editor " +
                       "default only once this row is green.",
                run = BlenderRigAnimHeadlessTest.RunSection },

            // THE RIG ROUTE ACCEPTANCE (2026-10-14, step (h) of the rig_anim port): the backlog's gate before the GLB route becomes the
            // editor default - every animated glTF entry baked BOTH ways under throwaway names, the Factory's outputs compared in Unity.
            new TestRow { name = "Does the GLB rig route bake what the FBX route bakes? (every animated glTF entry, both routes, in Unity)", kernels = true, quick = false, on = false, needsBlender = true,
                cost = "two full animated bakes per animated glTF registry entry (Blender's slim, the atlas, the Amplitude skeleton and clips) - an hour or more for the whole registry",
                what = "For every animated registry entry with a .glb/.gltf source, bakes it twice under throwaway names - once on the Blender FBX route, once on " +
                       "the C# in-process GLB route - and compares what the Factory made: the Amplitude outputs present on both, the rig Unity imported at its clip's first frame (the bones " +
                       "by name, the skinned mesh's triangles, bounds and vertex positions, the placement), every role's clip (its length, and the skinned " +
                       "vertices and bone world transforms at every clip frame and curve key), and each role's non-empty baked collection and pose stream (the same bones and bytes per frame; " +
                       "frame counts equal or one apart, the SDK's rounding of length x frame rate). An entry the port leaves " +
                       "to Blender by name is a SKIP that says why (the bake then took the FBX route twice); a crash is a FAIL. This row green on every entry, " +
                       "plus the in-game check of each model playing its roles, is what flips the editor default to the GLB route.",
                run = RigRouteAcceptanceTest.RunSection },

            // THE IN-PROCESS PROBE PREVIEW (2026-10-03, step 3d): the C# probe's rows are held to Blender's by the push gate; the PREVIEW
            // it builds in Unity - the frame, the facing, the lifecycle of its objects - can only be judged in Unity, against the
            // preview FBX files Blender left under Assets/FactorySource/VehicleLab and Unity imported.
            new TestRow { name = "Does the in-process probe preview match the Blender preview? (every recipe with a preview FBX)", kernels = true, quick = true, on = true,
                cost = "the C# probe on every recipe's source, in memory - seconds to a minute, no Blender",
                what = "For every saved recipe whose source is a .glb/.gltf/.fbx and whose Blender preview FBX exists " +
                       "(Assets/FactorySource/VehicleLab/<source>_probe.fbx, left by the last Blender probe of that source), builds " +
                       "the in-process probe preview for the recipe's inputs - second model, placements, orientation - and sets it " +
                       "beside Unity's import of the FBX part for part by NAME: world bounds centre and size within 1e-3 of the " +
                       "model's extent, and the facing of the faces (the sign of the area-weighted normals against the part centre). " +
                       "A wrong frame or winding moves every part; a stale FBX a few - over 5 % of the matched parts off fails. " +
                       "Parts on one side only are counted, not held. A leaked Unity mesh fails.",
                run = VehicleProbePreviewGateTest.RunSection },

            // THE PARITY DRILLS (2026-10-30; user: "for pushes to github it should no longer use any blender!!! ... it should only be
            // part of the bake test"): the nine drills that hold the C# ports to Blender's own output left the push gate for good;
            // this row is where they run, with Blender, through the gate's own parity mode (tools/check.sh HAF_GATE=parity).
            new TestRow { name = "Do the C# ports still match Blender? (the nine parity drills, with Blender, outside Unity)", needsBlender = true, on = false,
                cost = "the gate's parity mode in Git's bash: Blender's dumps and the C# ports on every drill's sample - about 25 minutes; it holds the gate lock, so a push waits for it",
                what = "Runs tools/check.sh with HAF_GATE=parity from the package's repository checkout: the GLB reader and writer drills, the Workshop compaction " +
                       "drill, the vehicle probe drill, the mesh layout and prep drills, the deploy drill, the rig_anim drill and the vehicle_rig drill - each " +
                       "runs Blender on its sample of registry sources, recipes and fixtures and holds the C# port to Blender's rows, bytes and folders, with " +
                       "the drill's own tamper and rejection checks. Every gate step is a line here with its PASS, FAIL or SKIP; a SKIP (the modding " +
                       "project, a recipe set or Blender missing for a shard) fails the row as it fails the gate. The push gate no longer runs these.",
                run = BlenderParityGateTest.RunSection },

            // THE UNITY DRILLS (2026-12-21, review 8: 21 of 45 drills were run by no gate, five of that month's eight new ones
            // among them): the gate's Unity mode (tools/check.sh HAF_GATE=unity) runs them one after another; this row is that run.
            new TestRow { name = "Do the Unity drills still pass? (twenty Unity drills and the .max reader, outside this editor)", on = false,
                cost = "the gate's Unity mode in Git's bash: every drill boots its own Unity on a throwaway project, one after another - about an hour; it holds the gate lock, so a push waits for it",
                what = "Runs tools/check.sh with HAF_GATE=unity from the package's repository checkout: the Vehicle Lab's Save, filters, stale " +
                       "probe and Verify-report place, Vehicle Generate in Unity, the Model Workshop's group ticks, the empire flag tint step, the " +
                       "Nation Flags, Tech Requires All, Units and Yield Icons windows, the Animation Lab previews, the definition caches, the bake " +
                       "commit and source guards, the Bake Tests kernel, the parity row's verdicts, the rig_anim native import, the map view " +
                       "against the game's assemblies and the .max reader and door. Two of them open real windows for a moment and put those " +
                       "windows' saved places back. Every gate step is a line here; a SKIP (no game, no .max files, one screen) fails the row.",
                run = UnityDrillGateTest.RunSection },

            new TestRow { name = "Vehicle Generate backend acceptance (every recipe)", kernels = true, needsBlender = true, thorough = true,
                cost = "Generate twice per saved recipe — slow",
                what = "Forces Blender and C# through the same Generate entry point. Compares the written GLB bytes, read-back rig, diagnostics, gun span sidecars and existing Lab goldens. Named fallbacks are reported separately and never count as C# acceptance. C# is the Vehicle Lab's default since 2026-10-27.",
                run = VehicleGenerateAcceptanceTest.RunSection },

            new TestRow { name = "Does the Vehicle Lab still generate? (representative recipes)", quick = true, on = true, needsBlender = true, group = "lab",
                cost = "one Blender rig run per representative recipe (up to six) — minutes",
                what = "Runs the Vehicle Lab's Generate — the SAME code the button runs, headless: no dialogs, no " +
                       "preview, everything under Logs/bake_tests/lab and nothing under Assets/ — on the first saved " +
                       "recipe that marks oars, a gun, wheels, sails, a rotor and tracks. Requires the rig script's " +
                       "completion marker and an output GLB with a rigged mesh (positions, joints, weights, a skin) within " +
                       "the 256-joint cap, and diffs the run's " +
                       "summary lines (bones, wheel clusters, clip frames, every reduce tier's vertex counts) against a " +
                       "blessed golden (Tools/lab_golden/<recipe>.txt; the first run captures it). A lost bone or a " +
                       "changed reduction fails here without anyone reading the log.",
                run = VehicleLabGateTest.RunRepresentativesSection },

            new TestRow { name = "Does every Vehicle Lab recipe still generate? (every recipe)", needsBlender = true, group = "lab", thorough = true,
                cost = "one Blender rig run per saved recipe — slow",
                what = "The same check as the row above on EVERY saved recipe (Assets/FactorySource/VehicleLab/Recipes), " +
                       "not just the representatives. Mutually exclusive with that row. Run before a release, or after " +
                       "touching vehicle_rig.py.",
                run = VehicleLabGateTest.RunAllSection },
        };
    }

    // The run is synchronous, so closing the window cannot interrupt it mid-suite; this just clears the transient state.
    void OnDisable() { pending = null; current = null; }

    bool Running => pending != null;

    void OnGUI()
    {
        if (wrap == null) wrap = new GUIStyle(EditorStyles.label) { wordWrap = true };
        if (mono == null) mono = new GUIStyle(EditorStyles.miniLabel) { wordWrap = false, font = EditorStyles.miniFont };
        if (wrapBold == null) wrapBold = new GUIStyle(EditorStyles.boldLabel) { wordWrap = true };   // titles WRAP, never clip
        bool blender = UniversalBaker.BlenderAvailable();

        EditorGUILayout.Space(4);
        EditorGUILayout.HelpBox(
            "Integration tests that run REAL bakes. All of them are non-destructive: everything bakes under throwaway " +
            "names — your models, assets and registry are never touched. Results appear on each row (expand for " +
            "detail), in the Console, and in Logs/haf_bake_tests_report.txt.\n" +
            "Fire and forget: a run finishes on its own — you can alt-tab away or minimise Unity, and the report is " +
            "rewritten after every test, so even a cancelled run leaves what finished. To stop a run, press Cancel on " +
            "the progress bar: it takes effect within seconds (between models; a running Blender step is killed).", MessageType.Info);

        // THE TWO IN-WINDOW BARS — run level and step level — live during a run via Progress.RepaintNow().
        // They freeze only while Unity's own native dialogs (Importing…, Hold on…) hold the screen; the run
        // position keeps showing there too, ridden into the fixture filenames those dialogs display.
        if (Running && Progress.Active)
        {
            EditorGUILayout.Space(2);
            var r1 = EditorGUILayout.GetControlRect(false, 18);
            EditorGUI.ProgressBar(r1, Progress.OverallFrac, "Run:  " + Progress.RowLabel);
            var r2 = EditorGUILayout.GetControlRect(false, 18);
            EditorGUI.ProgressBar(r2, Progress.InnerFrac, Progress.InnerLabel);
            // STOP, IN THE WINDOW (2026-09-17, user: "why not put the cancel button here instead" — the modal bar's
            // Cancel kept vanishing under Unity's Importing dialog). The run blocks the main thread, so this button
            // never receives a click the IMGUI way; instead its screen rectangle is recorded here and the runner asks
            // the OS at every poll whether the mouse button is down over it (or Esc is held) — NativeCancel below.
            // Hold it for a moment: the poll runs at every phase boundary and every 250 ms during a Blender step.
            var r3 = EditorGUILayout.GetControlRect(false, 26);
            GUI.Button(r3, Progress.CancelRequested ? "Stopping after the current step…" : "STOP the run  —  hold the button (or hold Esc) until it says 'Stopping'");
            if (Event.current.type == EventType.Repaint) Progress.StopRect = GUIUtility.GUIToScreenRect(r3);
            EditorGUILayout.Space(2);
        }
        if (!blender)
            EditorGUILayout.HelpBox("Blender not found — rows marked 'needs Blender' will be skipped.", MessageType.Warning);

        using (new EditorGUI.DisabledScope(Running))
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Select:", GUILayout.Width(44));
            if (GUILayout.Button("Quick set", GUILayout.Width(90))) foreach (var r in rows) r.on = r.quick;
            // "Everything" honors the exclusive groups: it picks the thorough member (ALL models), not both scopes.
            if (GUILayout.Button("Everything", GUILayout.Width(90))) foreach (var r in rows) r.on = BakeTestRunRecord.EverythingPicks(r.group, r.thorough);
            if (GUILayout.Button("None", GUILayout.Width(60))) foreach (var r in rows) r.on = false;
        }
        using (new EditorGUI.DisabledScope(Running))
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("Kernels:", GUILayout.Width(52));
            var mode = BakeTestKernelPlan.ParseMode(EditorGUILayout.Popup((int)kernelMode, BakeTestKernelPlan.Labels, GUILayout.Width(220)));
            if (mode != kernelMode) { kernelMode = mode; EditorPrefs.SetInt(BakeTestKernelPlan.PrefsKey, (int)mode); }
        }
        EditorGUILayout.LabelField("Loaded in this editor process: " + HafNativeKernels.LoadStatus, wrap);   // own line: a long path must wrap, not widen the window
        if (kernelMode != BakeTestKernelMode.Managed && !BakeTestKernelPlan.IsNative(HafNativeKernels.LoadStatus))
        {
            bool disabled = BakeTestKernelPlan.SwitchedOff(HafNativeKernels.LoadStatus);
            EditorGUILayout.HelpBox(disabled
                ? "The C++ kernels are disabled for this editor process (HAF_NATIVE_KERNELS=0). Kernel rows run the C# twins; the loader row is skipped."
                : "The C++ kernels did not load - the rows marked 'C++ kernels' will run the C# twins and say so in their " +
                  "titles, and the loader row fails. A stale DLL after an update needs a Unity restart.", disabled ? MessageType.Info : MessageType.Warning);
        }
        EditorGUILayout.Space(2);

        scroll = EditorGUILayout.BeginScrollView(scroll);
        foreach (var r in rows)
        {
            using (new EditorGUILayout.VerticalScope("box"))
            {
                // Title, status, description each get their OWN full-width line: a shared horizontal row made the
                // layout demand the title's full unwrapped width, which pushed the whole scroll content wider than a
                // narrow window and CLIPPED every label at the window edge ("…(c" — user-caught, 2026-08-20).
                using (new EditorGUI.DisabledScope(Running))
                using (new EditorGUILayout.HorizontalScope())
                {
                    // Checkbox + a label-styled BUTTON as the title. NOT ToggleLeft: with a word-wrapping style it
                    // mis-sizes itself (a ~180px column, too little height — the "even worse" round, 2026-08-20).
                    // The button takes ALL remaining width, wraps properly, and clicking the text still toggles.
                    bool was = r.on, v = EditorGUILayout.Toggle(r.on, GUILayout.Width(16));
                    if (GUILayout.Button(r.name, wrapBold, GUILayout.ExpandWidth(true))) v = !v;
                    r.on = v;
                    if (r.on && !was && r.group != null)   // radio behavior inside a group: checking one unchecks the rest
                        foreach (var other in rows)
                            if (other != r && other.group == r.group) other.on = false;
                }
                string status = null; var col = GUI.color; var keep = GUI.color;
                if (Running && r == current) { status = "RUNNING…"; col = new Color(0.5f, 0.8f, 1f); }
                else if (Running && pending.Contains(r)) { status = "queued"; col = new Color(0.7f, 0.7f, 0.7f); }
                if (status != null)
                { GUI.color = col; EditorGUILayout.LabelField(status, wrapBold); GUI.color = keep; }
                // one status line per PASS (two under "Both": the kernels, then the C# twins), each named by its title suffix
                foreach (var s in r.results)
                {
                    string suffix = s.title != null && s.title.StartsWith(r.name, StringComparison.Ordinal) ? s.title.Substring(r.name.Length).Trim() : "";
                    GUI.color = s.fail > 0 ? new Color(1f, 0.45f, 0.45f) : s.pass > 0 ? new Color(0.45f, 1f, 0.45f) : new Color(1f, 0.85f, 0.4f);
                    EditorGUILayout.LabelField((suffix.Length > 0 ? suffix + "  " : "") + ResultLabel(s), wrapBold);
                    GUI.color = keep;
                }
                EditorGUILayout.LabelField(r.what, wrap);
                EditorGUILayout.LabelField("Costs: " + r.cost + (r.needsBlender ? "  •  needs Blender" : "") + (r.kernels ? "  •  C++ kernels" : ""), EditorStyles.miniLabel);
                if (r.results.Any(s => !string.IsNullOrEmpty(s.body)))
                {
                    r.open = EditorGUILayout.Foldout(r.open, "details", true);
                    if (r.open)
                        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                            foreach (var s in r.results)
                            {
                                if (string.IsNullOrEmpty(s.body)) continue;
                                if (r.results.Count > 1) EditorGUILayout.LabelField(s.title, wrapBold);
                                foreach (var line in s.body.Split('\n'))
                                    EditorGUILayout.LabelField(line, mono);
                            }
                }
            }
        }
        EditorGUILayout.EndScrollView();

        EditorGUILayout.Space(2);
        int selected = rows.Count(x => x.on);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(Running || selected == 0))
                if (GUILayout.Button(Running ? "Running…" : selected == 0 ? "Run (nothing selected)" : $"Run {selected} selected test(s)", GUILayout.Height(28)))
                    StartRun(blender);
            if (!string.IsNullOrEmpty(lastReportPath))
                if (GUILayout.Button("Open report", GUILayout.Width(100), GUILayout.Height(28)))
                    EditorUtility.OpenWithDefaultApp(lastReportPath);
        }
        if (Running)
            EditorGUILayout.LabelField($"Running {current?.name}…  ({collected.Count} done, {pending.Count} to go — the editor is busy until the whole run ends — you can leave it, minimise it, or alt-tab away)", EditorStyles.boldLabel);
        else if (!string.IsNullOrEmpty(lastVerdict))
            EditorGUILayout.LabelField(lastVerdict, EditorStyles.boldLabel);
        EditorGUILayout.Space(2);
    }

    // FIRE AND FORGET (2026-08-22, user: "you need to be in the dialog active for it to complete everything, which is
    // extremely annoying, it should be fire and forget"). The run used to be a chain of `EditorApplication.delayCall`
    // ticks — one test per tick, so each row could paint its result live. But the editor only TICKS while the Unity
    // window has OS focus: alt-tab away from a 28-minute suite and the queue simply stops between tests, and you come
    // back to a run that never finished. A synchronous loop on the main thread has no such dependency — nothing
    // interrupts a method that is already executing — so the whole suite now runs in ONE call and completes with the
    // editor in the background, minimised, or on another desktop.
    //
    // What replaces the live rows: a CANCELLABLE progress bar (drawn by the editor itself, so it updates while
    // unfocused) naming the running test and the count, and — the part that makes it fire-and-forget rather than
    // fire-and-hope — the report is REWRITTEN AFTER EVERY TEST, so a cancel, a crash, or a domain reload still leaves
    // Logs/haf_bake_tests_report.txt with everything that finished. The per-row PASS/FAIL detail is all still there
    // when the run ends; it just arrives at the end instead of one at a time. (Each individual test already froze the
    // editor while it baked, so almost no interactivity is lost — only the gaps between tests.)
    void StartRun(bool blender)
    {
        var selected = rows.Where(x => x.on).ToList();
        // one entry per PASS: a kernel row under "Both" is queued twice (kernels, then the C# twins); the switch is set per
        // entry, between rows, on the main thread - no row's worker threads are alive at that moment - and restored after.
        // Capability is the immutable loader finding; the incoming switch may be deliberately off in a caller.
        // Apply the selected mode to kernel rows, preserve that incoming state on other rows, and restore it at exit.
        bool previousAvailable = HafNativeKernels.Available;
        bool loaded = BakeTestKernelPlan.IsNative(HafNativeKernels.LoadStatus);
        var queue = new List<Planned>();
        foreach (var r in selected) foreach (var p in BakeTestKernelPlan.Passes(kernelMode, r.kernels, loaded)) queue.Add(new Planned { row = r, pass = p });
        kernelHeader = BakeTestKernelPlan.HeaderLine(kernelMode, HafNativeKernels.LoadStatus);
        revAtRunStart = HafPackageContext.RevNow();
        runEverything = BakeTestRunRecord.IsEverything(rows.Select(x => (x.on, x.group, x.thorough)));
        runRowsTicked = selected.Count;
        pending = new Queue<TestRow>(queue.Select(q => q.row));   // keeps `Running` true for OnGUI while the loop is on the stack
        collected = new List<BakeTestSection>();
        current = null;
        blenderAtRunStart = blender;
        runWatch = System.Diagnostics.Stopwatch.StartNew();
        Progress.Attach(this);   // the in-window bars need the instance to force synchronous repaints
        lastVerdict = null;
        foreach (var r in selected) { r.last = null; r.results.Clear(); }
        ConversionRowSelected = selected.Any(x => x.run.Method.Name.Contains("RunRegistryConvertedSection")
                                               || x.name.StartsWith("Do the real rigs"));
        bool cancelled = false;
        try
        {
            // No modal per fixture, for EVERY row (2026-09-13 round 2: the first QuietDialogs pass covered only
            // the feature-test sections — the smoke test's over-ceiling NuclearWarheads still raised the dialog).
            // The runner owns the whole run, so the runner owns the flag; console warnings still log per bake.
            UniversalBaker.QuietDialogs = true;
            for (int i = 0; i < queue.Count; i++)
            {
                var r = queue[i].row;
                string title = r.name + queue[i].pass.suffix;
                current = r;
                if (EditorUtility.DisplayCancelableProgressBar(
                        "Bake Tests — safe to leave running",
                        FormattableString.Invariant($"{title}  ({i + 1} of {queue.Count}, {runWatch.Elapsed.TotalMinutes:0.0} min elapsed)"),
                        (float)i / Math.Max(1, queue.Count)))
                { cancelled = true; break; }
                Progress.BeginRow(title, i, queue.Count, runWatch);   // sections compose their step into this row's context
                HafNativeKernels.Available = r.kernels ? queue[i].pass.native : previousAvailable;
                RunOne(r, title);
                collected.Add(r.last);
                if (r.last.fail > 0) r.open = true;   // failures unfold themselves — the detail is the point
                pending.Dequeue();
                // durable after EVERY test: an interrupted run still leaves a report of what did finish
                lastReportPath = WriteReport(collected, InterimVerdict(collected, runWatch, finished: false));
                if (Progress.CancelRequested) { cancelled = true; r.open = true; break; }   // Cancel pressed inside the row: the section stopped early and says so in its body
            }
        }
        finally { HafNativeKernels.Available = previousAvailable; UniversalBaker.QuietDialogs = false; EditorUtility.ClearProgressBar(); Progress.EndRun(); }
        FinishRun(cancelled, queue.Count);
    }

    // TWO-LEVEL PROGRESS IN THE ONE BAR THE EDITOR HAS (2026-08-24, user: "why doesn't it use 2 progress bars?").
    // It can't — EditorUtility's modal is title + one line + one float, and Unity's own Importing dialog covers
    // everything during synchronous imports regardless. But the run DOES know both levels internally: the runner
    // knows row i/N and elapsed, each section knows model j/M and the step. This composes them into the one bar:
    // title carries the RUN level, the info line carries the SECTION level, and the fraction is overall progress
    // (rows weighted equally). Sections call Step() instead of DisplayProgressBar; run standalone (no runner on
    // the stack) they degrade to the plain single-level bar they always had.
    internal static class Progress
    {
        static string rowName; static int rowIndex, rowCount; static System.Diagnostics.Stopwatch watch;
        static BakeTestRunnerWindow window;                 // the open window, for the IN-WINDOW bars below
        static System.Reflection.MethodInfo repaintNow;     // EditorWindow.RepaintImmediately (internal)

        // Read by OnGUI to draw the two bars INSIDE the window while a run is on the stack.
        internal static bool Active => rowName != null;
        internal static string RowLabel => rowName == null ? "" : $"{rowIndex + 1}/{rowCount} · {rowName}";
        internal static string InnerText { get; private set; }
        internal static float InnerFrac { get; private set; }
        internal static float OverallFrac => rowName == null ? 0f : (rowIndex + Mathf.Clamp01(InnerFrac)) / Math.Max(1, rowCount);
        internal static string InnerLabel => watch == null || InnerText == null ? (InnerText ?? "")
            : FormattableString.Invariant($"{InnerText}   ({watch.Elapsed.TotalMinutes:0.0} min)");

        // CANCEL ANYWHERE (2026-09-17, user: "I have no way to stop it"): the run blocks the main thread, so the modal
        // bar's Cancel button is the only input there is — and it existed only on the between-rows bar, while a row is
        // a whole section of bakes lasting many minutes. Every bar this class draws is cancelable now; a click sets
        // CancelRequested, and the sections stop between models, the runner stops between rows, and RunBounded kills
        // a running Blender within its next 250 ms slice. Nothing already baked is lost: the report is rewritten
        // after every row, and a section reports what it finished plus a CANCELLED line.
        internal static bool CancelRequested { get; private set; }
        internal static Rect StopRect;   // the in-window STOP button, in screen points (recorded at each repaint)
        internal static void Attach(BakeTestRunnerWindow w) { window = w; CancelRequested = false; StopRect = default; NativeCancel.Reset(); }
        // the OS-level check: the mouse held down over the STOP button, or Esc held — works while the main thread is blocked
        // and while Unity's own Importing modal covers every bar (the bars only need to be drawn for the RECT to be current)
        static void PollNative() { if (!CancelRequested && NativeCancel.Pressed(StopRect)) CancelRequested = true; }
        internal static void BeginRow(string name, int index, int count, System.Diagnostics.Stopwatch w)
        { rowName = name; rowIndex = index; rowCount = count; watch = w; Step("starting…", 0f); }   // the bar is up from the first second (2026-09-17: "it takes a long time for something to appear")
        // Polled from the BAKER at its phase boundaries (UniversalBaker.TestPoll): Unity's own Importing modal covers
        // every bar during a synchronous import and eats the clicks; the runner's bar returns the moment the import
        // ends, and a click then is honoured at the next boundary instead of the next model. Throws out of the bake.
        internal static void Poll() { Heartbeat(); }
        internal static void ThrowIfCancelled() { if (CancelRequested) throw new OperationCanceledException("Bake Tests: cancelled by the user"); }
        internal static void EndRun() { rowName = null; watch = null; window = null; CancelRequested = false; }
        // the modal's width is Unity's and fixed: the title carries only the run position and the row name (the cancel
        // hint lives in the window, which is as wide as the user makes it — 2026-09-17: the long title was clipped)
        // …and Unity appends its own " (busy for 34s)…" once a step runs long, so the row's parenthetical detail is
        // dropped from the title too ("Does every model still bake?" — the window shows the full name)
        static string ShortRow => rowName == null ? "" : (rowName.IndexOf(" (", StringComparison.Ordinal) > 0 ? rowName.Substring(0, rowName.IndexOf(" (", StringComparison.Ordinal)) : rowName);
        static string Title(string plain) => rowName == null ? plain : FormattableString.Invariant($"Bake Tests {rowIndex + 1}/{rowCount} · {ShortRow}");
        /// Re-render the bars with live elapsed time while a SUBPROCESS runs (RunBounded's sliced wait calls this
        /// every 250 ms). Text and fraction stay put — only the elapsed figure and the modal repaint move, which
        /// is exactly the "still alive" signal a minutes-long Blender step was missing. No-op outside a run.
        internal static void Heartbeat()
        {
            if (rowName == null || InnerText == null) return;
            if (EditorUtility.DisplayCancelableProgressBar(Title("HAF Bake Tests"),
                    FormattableString.Invariant($"{InnerText}   ({watch.Elapsed.TotalMinutes:0.0} min elapsed)"),
                    OverallFrac)) CancelRequested = true;
            PollNative();
            RepaintNow();
        }

        internal static void Step(string inner, float innerFrac)
        {
            InnerText = inner; InnerFrac = Mathf.Clamp01(innerFrac);
            if (rowName == null) { if (EditorUtility.DisplayCancelableProgressBar("HAF Bake Tests", inner, innerFrac)) CancelRequested = true; return; }
            if (EditorUtility.DisplayCancelableProgressBar(Title("HAF Bake Tests"),
                    FormattableString.Invariant($"{inner}   ({watch.Elapsed.TotalMinutes:0.0} min elapsed)"),
                    OverallFrac)) CancelRequested = true;
            PollNative();
            RepaintNow();
        }

        // THE ONLY WAY AN EDITOR WINDOW UPDATES DURING A SYNCHRONOUS RUN (2026-08-24, user: "no progress bar in
        // the test dialog as I asked you to add"). The run blocks the main thread by design (the fire-and-forget
        // decision — a tick-driven queue silently stopped when the editor lost focus), and a blocked main thread
        // never services Repaint() — an in-window bar drawn the normal way would sit frozen at 0% for the whole
        // run, which lies. EditorWindow.RepaintImmediately() paints synchronously but is INTERNAL; reflected here,
        // pinned to Unity 2021.3.1f1 like every other internal this project reaches. If Unity ever removes it the
        // catch degrades to a queued Repaint: the bars freeze instead of erroring, and the modal bar still works.
        static void RepaintNow()
        {
            if (window == null) return;
            try
            {
                if (repaintNow == null)
                    repaintNow = typeof(EditorWindow).GetMethod("RepaintImmediately",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (repaintNow != null) repaintNow.Invoke(window, null); else window.Repaint();
            }
            catch { try { window.Repaint(); } catch { } }
        }
    }

    // OS-LEVEL CANCEL (Windows editor only; a no-op elsewhere). GetAsyncKeyState reports a key's state without any
    // message pump: bit 15 = down right now, bit 0 = pressed since the last call (sticky, so a short click between two
    // polls is still seen — unless something else queried the key first, which is why the advice says HOLD).
    // The mouse counts only over the STOP button's screen rect; Esc counts anywhere. Screen points vs physical pixels:
    // GetCursorPos is physical, GUIToScreenRect is points — divided by the editor's pixelsPerPoint.
    static class NativeCancel
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
        static readonly int ownPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Point { public int X, Y; }
        const int VK_LBUTTON = 0x01, VK_ESCAPE = 0x1B;
        static bool unavailable;

        internal static void Reset()
        {   // drain the "pressed since last call" bits so a click from before the run cannot cancel it
            if (unavailable || Application.platform != RuntimePlatform.WindowsEditor) return;
            try { GetAsyncKeyState(VK_LBUTTON); GetAsyncKeyState(VK_ESCAPE); } catch { unavailable = true; }
        }

        internal static bool Pressed(Rect stopScreenRect)
        {
            if (unavailable || Application.platform != RuntimePlatform.WindowsEditor) return false;
            try
            {
                // only while UNITY owns the foreground window: the key state is global, and Esc or a click in another
                // application over the button's stored coordinates must not stop a background run (review of 8cff051)
                GetWindowThreadProcessId(GetForegroundWindow(), out uint fgPid);
                if (fgPid != (uint)ownPid) { GetAsyncKeyState(VK_ESCAPE); GetAsyncKeyState(VK_LBUTTON); return false; }   // drain the sticky bits too
                if ((GetAsyncKeyState(VK_ESCAPE) & 0x8001) != 0) return true;
                bool mouse = (GetAsyncKeyState(VK_LBUTTON) & 0x8001) != 0;
                if (!mouse || stopScreenRect.width <= 0 || !GetCursorPos(out Point p)) return false;
                float scale = Mathf.Max(0.5f, EditorGUIUtility.pixelsPerPoint);
                return stopScreenRect.Contains(new Vector2(p.X / scale, p.Y / scale));
            }
            catch { unavailable = true; return false; }
        }
    }

    void RunOne(TestRow r, string title)
    {
        if (r.needsBlender && !blenderAtRunStart)
        { r.last = new BakeTestSection { title = title, skip = 1, body = "SKIP — Blender not found." }; r.results.Add(r.last); return; }
        Debug.Log("[BakeTests] running: " + title + "…");
        // PER-ROW DURATION (2026-08-22): the suite is minutes long and only ever reported one total, so "which row
        // costs the time?" could not be answered from the report — the same blind spot the per-phase probe timers
        // closed. Now every row carries its own, in the window and in the durable report.
        var w = System.Diagnostics.Stopwatch.StartNew();
        try { r.last = r.run(); r.last.title = title; }
        catch (OperationCanceledException)
        { r.last = new BakeTestSection { title = title, skip = 1, body = "CANCELLED by the user before this row finished — nothing counted; the rows above are complete." }; }
        catch (Exception ex)
        { r.last = new BakeTestSection { title = title, fail = 1, body = "harness exception: " + ex.GetType().Name + ": " + ex.Message }; }
        w.Stop();
        r.last.seconds = w.Elapsed.TotalSeconds;
        r.results.Add(r.last);
        Debug.Log("[BakeTests] " + title + ": " + ResultLabel(r.last) + "\n" + r.last.body);
    }

    // ONE interpolated string per Invariant() call: concatenating two of them yields a plain `string`, which the
    // overload can't take (the Roslyn gate caught exactly that).
    // ZERO FAILURES IS NOT SUCCESS WHEN NOTHING RAN (2026-08-22 review). The verdict read `fail == 0 ? PASS : FAIL`,
    // so an all-skipped run wrote "PASS — 0 passed, 0 failed, 1 skipped" into the window headline AND into
    // Logs/haf_bake_tests_report.txt — the durable artifact whose whole job is answering "did the tests pass before
    // this release?". Reachable on any machine without Blender (select only Blender-dependent rows), or by cancelling
    // after a skip. The per-row label already said SKIPPED for a zero-pass section; the summary never learned the same
    // rule, which is the "a check that can pass while nothing was checked" shape this project treats as its worst sin.
    static string VerdictWord(int pass, int fail) => fail > 0 ? "FAIL" : pass > 0 ? "PASS" : "NOTHING VERIFIED";

    static string InterimVerdict(List<BakeTestSection> done, System.Diagnostics.Stopwatch w, bool finished)
        => FormattableString.Invariant(
               $"{VerdictWord(done.Sum(s => s.pass), done.Sum(s => s.fail))} — {done.Sum(s => s.pass)} passed, {done.Sum(s => s.fail)} failed, {done.Sum(s => s.skip)} skipped, in {w.Elapsed.TotalMinutes:0.0} min")
           + (finished ? "" : "  (run in progress…)");

    void FinishRun(bool cancelled, int planned)
    {
        runWatch.Stop();
        lastVerdict = InterimVerdict(collected, runWatch, finished: true)
                    + (cancelled ? FormattableString.Invariant($"  — CANCELLED after {collected.Count} of {planned} test(s)") : "");
        lastReportPath = WriteReport(collected, lastVerdict);
        // THE RUN RECORD: one line per finished run, appended beside the report and never rewritten, so the push gate
        // can say how far the last complete run is behind master (tools/slow_tiers.py). A cancelled or partial run
        // leaves its line too, marked as such; a run that could not write it says so here and in the Console.
        string recordLine = BakeTestRunRecord.Line(DateTime.UtcNow, HafPackageContext.LoadedRev, revAtRunStart, HafPackageContext.RevNow(),
            collected.Sum(s => s.pass), collected.Sum(s => s.fail), collected.Sum(s => s.skip), runWatch.Elapsed.TotalMinutes,
            runEverything, runRowsTicked, rows.Count, collected.Count, planned, cancelled, kernelMode.ToString());
        string recordError = BakeTestRunRecord.Append(LogsDir(), recordLine);
        if (recordError != null)
        {
            lastVerdict += "  — the run record could not be written: " + recordError;
            Debug.LogWarning("[BakeTests] the run record (" + BakeTestRunRecord.FileName + ") could not be written: " + recordError);
        }
        // A run that verified nothing must not read as success in the Console either — same rule as the verdict word.
        string line = "[BakeTests] " + lastVerdict + " — report: " + lastReportPath;
        if (collected.Sum(s => s.fail) > 0 || collected.Sum(s => s.pass) == 0) Debug.LogWarning(line);
        else Debug.Log(line);
        pending = null; current = null;
        Repaint();
    }

    static string ResultLabel(BakeTestSection s) =>
        (s.fail > 0 ? $"FAIL — {s.fail} failed, {s.pass} passed"
         : s.pass > 0 ? $"PASS — {s.pass} passed" + (s.skip > 0 ? $", {s.skip} skipped" : "")
         : "SKIPPED")
        + (s.seconds > 0 ? FormattableString.Invariant($"   ({s.seconds / 60.0:0.0} min)") : "");

    // One durable record per run (overwritten each run — git/backup history is not the job of a test artifact).
    static string LogsDir() => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs");
    static string WriteReport(List<BakeTestSection> sections, string verdict)
    {
        string dir = LogsDir();
        string path = Path.Combine(dir, "haf_bake_tests_report.txt");
        try
        {
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder();
            sb.AppendLine(FormattableString.Invariant($"HAF bake-test report — {DateTime.Now:yyyy-MM-dd HH:mm:ss}"));
            sb.AppendLine(verdict);
            if (kernelHeader != null) sb.AppendLine(kernelHeader);
            sb.AppendLine(BakeTestRunRecord.CodeLine(HafPackageContext.LoadedRev, revAtRunStart, HafPackageContext.RevNow()));
            sb.AppendLine();
            foreach (var s in sections)
            {
                sb.AppendLine("== " + s.title + ": " + ResultLabel(s));
                if (!string.IsNullOrEmpty(s.body)) sb.AppendLine(s.body.TrimEnd());
                sb.AppendLine();
            }
            File.WriteAllText(path, sb.ToString());
            return path;
        }
        catch (Exception ex) { Debug.LogWarning("[BakeTests] could not write the report: " + ex.Message); return null; }
    }
}
