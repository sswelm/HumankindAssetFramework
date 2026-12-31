// BlenderVehicleRig.Stage4.cs - vehicle_rig.py's stage 4, the ACTIONS (from the Spin action to the purge), in C# (step (e) of the vehicle_rig port,
// 2026-10-17; docs/Review-Backlog.md item (5)). Parts e1 to e3:
//   - the Spin action (bpy.data.actions.new: a name the existing actions take is made unique; bpy.data.actions stays sorted by name),
//     the armature's active action; its slot (OB<armature>) appears with the first key;
//   - the shared clip: frame_start 0, frame_end the longest period (the Spin frames, the rock's when it is on, the oars' stroke - e2), each subsystem
//     repeating a whole number of times over it (_fitted_cycle_count: max(1, int(round(clip / period))));
//   - the WAVE ROCK on the body bone: the roll axis (forced X/Y, else the meshes' longer horizontal extent), turned by the heading,
//     the pitch axis across it; per sample Quaternion(roll axis, A sin) @ Quaternion(pitch axis, B sin(... + phase)), to_euler('XYZ'),
//     keyed at int(round(t * clip)) (a sample on a frame already keyed moves that key);
//   - the WHEELS: rolling contact - a ground wheel turns at degrees x (the largest wheel / its own), snapped to its spoke symmetry
//     (the angular autocorrelation of its mesh's rim vertices: CPython's cos/sin sums, compensated, and hypot), an airborne wheel
//     keeps the dial, the idler (static tracks: the rearmost cluster per side) the dial x the idler speed, snapped; keys at 0 and the
//     clip on rotation_euler (XYZ); a ROTOR keyed every frame on rotation_quaternion about its local axle (Y, a tail X);
//   - the ROWING stroke on Spin: the mirrored sweep and the lifted dip about each oar's local axes, keyed every frame;
//   - the TREADS (d6): a link bone per wrap cell carried along the measured path, every frame keyed, or carriers and wrap bones with
//     two keys each;
//   - Furl: the sail struck or curled with drape, the flag flying or folded; explicit raised-sail and struck/folded-flag holds on Spin;
//   - Deploy: trails swung about world up, a signed gun elevation on the same frames, and the same-direction warning;
//   - Recoil: the far arm rotates for the kick and return, an optional lead-in, the deployed trails/gun held throughout; the
//     ROLL-BACK beside it or alone: the RootRoll arm turned back and forward, the wheels on the ground rolling with it;
//   - every authored key made LINEAR; the objects that are neither the rig's meshes nor the armature removed; the actions not named
//     Spin/Deploy/Recoil/Furl purged (a line each); every non-armature object's animation data cleared.
// The original pose keeps channels assigned after the last frame_set; other keyed channels take their curves at that frame. Evaluated
// mesh bounds retain the pose from frame_set, before any subsequent assignment to the original pose.
// Named limits: non-finite rowing/Deploy angles and clips longer than 100,000 frames. The breech clearance (the script's block,
// fixed 2026-11-07 to measure Mesh_Barrel) is modelled: the lowest static vertex against the barrel deployed and slid back.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

public static partial class BlenderVehicleRig
{
    /// <summary>What stage 3 hands stage 4: the wheel clusters and their bones, the joined meshes (objs), the body bone, and the branches
    /// a later part of step (e) ports.</summary>
    public sealed class RigState
    {
        public List<(double m, float[] c, float[] sz, List<string> names, float[] axle, bool rotor, bool tail)> Clusters;
        public HashSet<int> OffTrack = new HashSet<int>();   // the Secondary wheels' clusters (cl["offtrack"]): they carry no tread
        public double TreadDriveDiameter;                  // largest tread-eligible wheel, for the conveyor and ground-wheel speed
        public List<string> ClusterBones = new List<string>();
        public List<BlenderRigAnim.SceneObject> Objs;
        public BlenderRigAnim.SceneObject Arm;
        public string BodyBone;
        public Dictionary<string, int> BoneId = new Dictionary<string, int>(StringComparer.Ordinal);
        public int OarBones, TrailBones;
        public bool SailClip, FlagClip, Recoil;
        public bool BannersShown;   // banners marked and not hidden (bannerhide=on): they stay while the Flag bone's riders are struck - the flag clip's log line names the flags then
        public List<(string bone, float side, float[] dip)> Oars = new List<(string, float, float[])>();
        public float[] SailYard = { 1f, 0f, 0f }, FlagAxis = { 1f, 0f, 0f };
        public List<(string bone, float[] hinge, float[] spade)> Trails = new List<(string, float[], float[])>();
        public float[][] GunAxis, GunBore;
        public float[] RecoilPivot, RecoilAxis, RecoilBore, RecoilCentre;
        public double RecoilSlide, RecoilRadius;
        public float[] RollPivot, RollAxis, RollDir, RollAnchor;   // the roll-back arm (rollback=), null when none was placed: its pivot, the arc's axis, the way back and the anchor that travels
        public double RollDist, RollRadius;
        public HashSet<string> FlagMeshes = new HashSet<string>(StringComparer.Ordinal);   // joined Flag and Banner meshes, even when skinned to sail fold bands
        public HashSet<string> OnTurret = new HashSet<string>(StringComparer.Ordinal);      // the meshes on the Turret bone, by object name: stage 5 closes their open undersides (TurretFloor)
        public HashSet<string> TwoOnBarrel = new HashSet<string>(StringComparer.Ordinal);   // the two-sided meshes on the Barrel bone (a checked Gun group's tube parts), by object name
        public Dictionary<int, float[]> EvaluatedPose;
        public List<float[]> WheelAxes = new List<float[]>();
        public List<TrackInfo> Tracks = new List<TrackInfo>();   // the live treads, in track_infos' order
    }

    const int MaxClipFrames = 100000;

    // Each authored action owns its curves, insertion order and replacement lookup. Only Spin uses frame_set;
    // Recoil later forces a view-layer update at the current frame, while its own action is active.
    sealed class VehicleActionKeys
    {
        public BlenderRigAnim.ActionData Data;
        public readonly Dictionary<(string bone, string prop, int index), List<BlenderDeploy.ArmKey>> Curves = new Dictionary<(string, string, int), List<BlenderDeploy.ArmKey>>();
        public readonly List<(string bone, string prop, int index)> Order = new List<(string, string, int)>();
        public readonly HashSet<(string bone, string prop, int index)> Dirty = new HashSet<(string, string, int)>();
        readonly Dictionary<(string bone, string prop, int index), Dictionary<int, BlenderDeploy.ArmKey>> keyAt = new Dictionary<(string, string, int), Dictionary<int, BlenderDeploy.ArmKey>>();

        public VehicleActionKeys(BlenderRigAnim.Stage1 s, BlenderNames.NamePool pool, string name)
        {
            Data = new BlenderRigAnim.ActionData { Name = pool.Unique(name) }; s.Actions.Add(Data);
            BlenderExportTree.StableSort(s.Actions, (x, y) => BlenderDeploy.IdNameCmp(x.Name, y.Name));
        }

        public void Insert(BlenderRigAnim.SceneObject arm, string bone, string prop, float[] values, int frame)
        {
            if (Data.Slots.Count == 0) Data.Slots.Add(new BlenderRigAnim.SlotData { Identifier = "OB" + arm.Name, Object = arm });
            arm.Slot = Data.Slots[0].Identifier;
            for (int i = 0; i < values.Length; i++)
            {
                var k3 = (bone, prop, i);
                if (!Curves.TryGetValue(k3, out var list)) { Curves[k3] = list = new List<BlenderDeploy.ArmKey>(); keyAt[k3] = new Dictionary<int, BlenderDeploy.ArmKey>(); Order.Add(k3); }
                // replace_bezt_keyframe_ypos moves the value by its float delta, rather than assigning the new value.
                if (keyAt[k3].TryGetValue(frame, out var key)) { float dy = (float)(values[i] - key.Value); key.Value = (float)(key.Value + dy); }
                else
                {
                    key = new BlenderDeploy.ArmKey { Frame = frame, Value = values[i] }; keyAt[k3][frame] = key;
                    if (list.Count == 0 || list[list.Count - 1].Frame < frame) list.Add(key); else { list.Add(key); list.Sort((p, q) => p.Frame.CompareTo(q.Frame)); }
                }
                Dirty.Add(k3);
            }
        }

        public void Recalc() { foreach (var k in Dirty) BlenderFCurve.RecalcHandles(Curves[k]); Dirty.Clear(); }
        public void Recalc((string bone, string prop, int index) k) { if (Dirty.Remove(k)) BlenderFCurve.RecalcHandles(Curves[k]); }
        public void Linear(Func<(string bone, string prop, int index), bool> select = null)
        {
            Recalc(); // changing interpolation leaves the auto-clamped handles in place
            foreach (var k in Order) if (select == null || select(k)) foreach (var key in Curves[k]) key.Interpolation = "LINEAR";
        }
        public void Finish()
        {
            Linear();
            foreach (var k in Order)
            {
                var fc = new BlenderRigAnim.FCurveData { DataPath = "pose.bones[\"" + k.bone + "\"]." + k.prop, Index = k.index, Bone = k.bone, Prop = k.prop };
                foreach (var key in Curves[k]) fc.Keys.Add(new BlenderRigAnim.KeyData { Frame = key.Frame, Value = key.Value, LeftX = key.LeftX, LeftY = key.LeftY, RightX = key.RightX, RightY = key.RightY, Interpolation = key.Interpolation });
                Data.Slots[0].FCurves.Add(fc);
            }
            Data.FrameStart = Order.Count == 0 ? 0f : Curves.Values.Min(l => l[0].Frame);
            Data.FrameEnd = Order.Count == 0 ? 0f : Curves.Values.Max(l => l[l.Count - 1].Frame);
        }
    }

    public static void RunStage4(BlenderRigAnim.Stage1 s, Args a) => RunStage4(s, a, null);

    // A rigid circuit can key every link over thousands of frames; poll within that loop.
    public static void RunStage4(BlenderRigAnim.Stage1 s, Args a, Action checkpoint)
    {
        new Stage4Run(s, a, checkpoint).Run();   // the actions, stage by stage: the class below (one method here until 2026-12-30)
    }

    // THE ACTIONS, STAGE BY STAGE (2026-12-30). Stage 4 was ONE method, RunStage4, of 810 lines: the parts of the head comment.
    // They are methods now, run by Run() in the order they always ran, and what they share is the fields below, each listed
    // under the stage that FIRST sets it. Three are set again by later stages: `active` (Activate) and `anyFrameSet` (FrameSet)
    // through their helpers, `evaluatedGroundPose` by the wave rock. A list or a set may be made in one stage and filled in the
    // next (`carrier`, `idler`), which no test sees. The code was MOVED by the script that split stage 3. It rewrote two things: the declaration
    // of what became a field (`var arm = ...` is `arm = ...`), and the method's own `return;` - the run ends there - which is
    // `return false;` in a stage. The statements and their order are the method's, and so are their comments, but for
    // the heads: nine stages had none, and four spoke for more than the stage under them (wheels, rowing, roll-back, purge). The fourteen local functions are methods of the same names, each after the stage it
    // stood in: a declaration runs nothing, so no statement changed its turn.
    sealed class Stage4Run
    {
        readonly BlenderRigAnim.Stage1 s; readonly Args a; readonly Action checkpoint;   // the arguments of the run: never set again
        // CheckScene
        RigState st; bool deployOn; bool recoilOn; bool rollOn;
        // FitSharedClip
        BlenderRigAnim.ArmatureData ad; BlenderRigAnim.SceneObject arm; int clip; int spinRepeats; int rockRepeats; int oarRepeats;
        // StartSpin
        BlenderNames.NamePool pool; VehicleActionKeys spin; List<VehicleActionKeys> authored; VehicleActionKeys active;
        Dictionary<(string bone, string prop, int index), List<BlenderDeploy.ArmKey>> curves; List<(string bone, string prop, int index)> curveOrder;
        bool anyFrameSet; Dictionary<int, float[]> evaluatedGroundPose; HashSet<(string bone, string prop)> assignedSince; List<int> frameHistory;
        Dictionary<(string bone, string prop), int> assignedAt; Dictionary<(string bone, string prop, int index), int> evaluatedAt;
        // MeasureWheelDrive
        List<(double m, float[] c, float[] sz, List<string> names, float[] axle, bool rotor, bool tail)> clusters; bool hadStatic; double ddRef;
        HashSet<int> carrier; HashSet<int> idler; double beltAdv; List<(TrackInfo track, double advance)> rigidAdvances;
        // MeasureGroundBand
        double gzMin; double gzH;
        // DecideWheelTurns
        Dictionary<string, double> finalDeg; List<string> finalOrder; List<string> airborne; double degrees;
        // KeyDeploy
        List<(string bone, float[] q)> deployed; float[] gunWorldQ;

        internal Stage4Run(BlenderRigAnim.Stage1 s, Args a, Action checkpoint) { this.s = s; this.a = a; this.checkpoint = checkpoint; }

        // The stages, in the order the one method ran them. A stage returns false where the one method returned (s.Fallback says
        // which shape is left to Blender, or an earlier stage had ended the job), and true to go on.
        internal bool Run()
        {
            return CheckScene()            // a job this part does not model is left to Blender by name
                && FitSharedClip()         // the clip every subsystem repeats over
                && StartSpin()             // the Spin action; the pose state its keys are read back from
                && KeyWaveRock()           // the body bone under the wave rock
                && KeyRowing()             // the oars' stroke
                && KeyFurl()               // sail and flag in their own action
                && HoldSailAndFlag()       // sail and flag through Spin
                && MeasureWheelDrive()     // what the wheels turn by: the drive wheel, each tread's advance
                && FindWrapCarriers()      // the wheels a tread wraps; the idlers
                && MeasureGroundBand()     // the band above the ground a rolling wheel stands in
                && DecideWheelTurns()      // degrees per wheel, snapped to its spokes
                && KeyWheels()             // the wheels and rotors
                && KeyTreads()             // link bones along the path, or carriers and wrap bones
                && SettleSpin()            // the pose at the last frame set
                && RemoveLeftovers()       // objects that are not the rig's
                && KeyDeploy()             // trails and gun
                && KeyRecoil()             // barrel and roll-back; the breech clearance
                && FinishActions()         // the authored actions' curves
                && PurgeSourceActions();   // the actions of other names; other objects' animation data
        }

        // ---- which of the Deploy and Recoil clips this rig gets, and what is left to Blender by name: no rig from stage 3, angles that are
        // no finite number, clips past the frame limit, a stale evaluated copy
        bool CheckScene()
        {
            if (s.Fallback != null || s.Exits || s.Dies != null) return false;
            st = s.VehicleState as RigState;
            if (st == null) { s.Fallback = "stage 4: no rig from stage 3"; return false; }
            deployOn = st.Trails.Count > 0 && a.TrailSpread > 0.01;
            recoilOn = st.Recoil && st.GunAxis != null;
            rollOn = st.RollPivot != null;   // roll_geom: the roll-back arm was placed in stage 3
            if (deployOn && (double.IsInfinity(a.TrailSpread) || float.IsInfinity((float)(a.TrailSpread * (Math.PI / 180.0)))
                || (st.GunAxis != null && (double.IsNaN(a.GunDeployElev) || double.IsInfinity(a.GunDeployElev) || float.IsInfinity((float)(a.GunDeployElev * (Math.PI / 180.0)))))))
            { s.Fallback = "stage 4: the Deploy clip of non-finite angles is not modelled yet"; return false; }
            if ((deployOn && a.TrailFrames > MaxClipFrames) || (recoilOn && a.RecoilLead + a.RecoilFrames + (rollOn ? 1 : 0) > MaxClipFrames) || (rollOn && a.RecoilLead + a.RollFrames + 1 > MaxClipFrames))
            { s.Fallback = "stage 4: the Deploy or Recoil clip of more than 100,000 frames is not modelled yet"; return false; }
            if (double.IsNaN(a.Degrees) || double.IsInfinity(a.Degrees) || double.IsNaN(a.RockHeading) || double.IsInfinity(a.RockHeading)
                || double.IsNaN(a.RockPitchPhase) || double.IsInfinity(a.RockPitchPhase))
            { s.Fallback = "stage 4: the clip of a non-finite Spin angle, rock heading or rock phase is not modelled yet"; return false; }   // round()/sin() raise in Python
            if (s.Objects.Any(o => o.EvalStale)) { s.Fallback = "stage 4: the evaluation of an object with a stale evaluated copy is not modelled yet"; return false; }
            if (st.Oars.Count > 0 && new[] { a.OarSweep, a.OarDip, a.OarLift, a.OarRake }.Any(v => double.IsNaN(v) || double.IsInfinity(v) || float.IsInfinity((float)(v * (Math.PI / 180.0)))))
            { s.Fallback = "stage 4: the rowing stroke of non-finite angles is not modelled yet"; return false; }
            if ((st.SailClip && a.SailFold && a.SailFoldFrames > MaxClipFrames) || (st.FlagClip && a.FlagFoldOn && a.FlagFoldFrames > MaxClipFrames))
            { s.Fallback = "stage 4: the Furl clip of more than 100,000 frames is not modelled yet"; return false; }
            return true;
        }

        // ---- the length of the shared clip, and how often each subsystem repeats over it
        bool FitSharedClip()
        {
            ad = s.Armature; arm = st.Arm;
            st.EvaluatedPose = VehiclePoseMats(ad);
            // the shared clip
            BigInteger frames = a.Frames;
            var periods = new List<BigInteger> { frames };
            if (a.RockOn) periods.Add(a.RockFrames);
            if (st.Oars.Count > 0) periods.Add(a.OarFrames);
            // rigid links: the whole loop in a whole number of spin cycles - every link is back at its own place on the last frame
            if (a.TreadLinks && st.Tracks.Any(t => t.Job != null)) periods.Add(frames * st.Tracks.Where(t => t.Job != null).Max(t => t.Job.CircuitCycles));
            BigInteger clipBig = periods.Max();
            if (clipBig > MaxClipFrames) { s.Fallback = "stage 4: the clip of more than 100,000 frames is not modelled yet"; return false; }
            clip = (int)clipBig;
            spinRepeats = Fitted(frames);
            rockRepeats = a.RockOn ? Fitted(a.RockFrames) : 0;
            oarRepeats = st.Oars.Count > 0 ? Fitted(a.OarFrames) : 0;
            return true;
        }

        int Fitted(BigInteger period) { double r = PyRound((double)clip / (double)BigInteger.Max(BigInteger.One, period)); return (int)Math.Max(1.0, r); }

        // bpy.data.actions.new("Spin"): unique among the actions there are; the armature's active action
        bool StartSpin()
        {
            pool = new BlenderNames.NamePool();
            foreach (var x in s.Actions) pool.Unique(x.Name);
            spin = new VehicleActionKeys(s, pool, "Spin"); authored = new List<VehicleActionKeys> { spin }; active = spin;
            Activate(spin);
            s.FrameStart = 0; s.FrameEnd = clip;
            curves = spin.Curves; curveOrder = spin.Order;
            anyFrameSet = false;
            evaluatedGroundPose = null;
            // frame_set(f) writes every keyed channel's curve value into the pose; a property the script assigns afterwards holds the assigned
            // value until the next frame_set. Only the states something reads are materialised: the channels assigned since the last frame_set
            // are kept, the rest take their curves at that frame (any key added since went to an assigned channel)
            assignedSince = new HashSet<(string bone, string prop)>();
            frameHistory = new List<int>();
            assignedAt = new Dictionary<(string bone, string prop), int>();
            evaluatedAt = new Dictionary<(string bone, string prop, int index), int>();
            return true;
        }

        void Activate(VehicleActionKeys x) { active = x; arm.Action = x.Data.Name; arm.Slot = x.Data.Slots.FirstOrDefault()?.Identifier; }

        void Insert(string bone, string prop, float[] values, int frame) => active.Insert(arm, bone, prop, values, frame);

        void FrameSet(int f) { anyFrameSet = true; s.FrameCurrent = f; frameHistory.Add(f); assignedSince.Clear(); }

        // frame_set(f) for the armature: every keyed channel takes its curve's value at f (BKE_fcurve evaluation of the BEZIER keys)
        // `only`: the bones whose state is read now - a channel left out keeps its place in the history and is evaluated when
        // something does read it (a link bone keyed on every frame of a long circuit is never read between its keys: evaluating
        // every curve at every frame recalculated each curve's handles once per key, the square of the clip)
        void EvaluatePose(int f, HashSet<string> only = null)
        {
            if (only == null) spin.Recalc();
            foreach (var k3 in curveOrder)
            {
                if (only != null) { if (!only.Contains(k3.bone)) continue; spin.Recalc(k3); }
                float v = BlenderFCurve.Evaluate(curves[k3], f, constant: true);
                int id = st.BoneId[k3.bone];
                if (assignedSince.Contains((k3.bone, k3.prop))) continue;
                var values = k3.prop == "rotation_euler" ? (ad.PoseEuler.TryGetValue(id, out var pe) ? (float[])pe.Clone() : new float[3])
                           : k3.prop == "location" ? (float[])ad.PoseProps[id][0].Clone() : (float[])ad.PoseProps[id][1].Clone();
                // animsys_write_orig_anim_rna writes only unequal values. For a zero, intervening frame_set evaluations
                // matter: a constant -0 channel preserves an original +0, while a nonzero sample followed by -0 writes it.
                // Replay only that ambiguity, after the last assignment/materialization; ordinary values need only the end.
                if (v == 0f)
                {
                    assignedAt.TryGetValue((k3.bone, k3.prop), out int assigned);
                    evaluatedAt.TryGetValue(k3, out int evaluated);
                    int start = Math.Max(assigned, evaluated);
                    int zeroBits = BitConverter.ToInt32(BitConverter.GetBytes(v), 0);
                    bool constantZero = curves[k3].All(k => BitConverter.ToInt32(BitConverter.GetBytes(k.Value), 0) == zeroBits);
                    if (constantZero) { if (values[k3.index] == 0f) v = values[k3.index]; }
                    else
                    {
                        float held = values[k3.index];
                        for (int h = start; h < frameHistory.Count; h++)
                        {
                            float next = BlenderFCurve.Evaluate(curves[k3], frameHistory[h], constant: true);
                            if (held != next) held = next;
                        }
                        v = held;
                    }
                }
                values[k3.index] = v;
                if (k3.prop == "rotation_euler") ad.PoseEuler[id] = values; else if (k3.prop == "location") ad.PoseProps[id][0] = values; else ad.PoseProps[id][1] = values;
                evaluatedAt[k3] = frameHistory.Count;
            }
        }

        void SetPose(string bone, string mode, float[] eul, float[] quat)
        {
            int id = st.BoneId[bone];
            if (eul != null) { assignedSince.Add((bone, "rotation_euler")); assignedAt[(bone, "rotation_euler")] = frameHistory.Count; }
            if (quat != null) { assignedSince.Add((bone, "rotation_quaternion")); assignedAt[(bone, "rotation_quaternion")] = frameHistory.Count; }
            ad.RotMode[id] = mode;
            if (eul != null) ad.PoseEuler[id] = eul;
            if (quat != null) ad.PoseProps[id][1] = quat;
        }

        // ---- the WAVE ROCK on the body bone
        bool KeyWaveRock()
        {
            if (a.RockOn)
            {
                if (a.RockAxisArg == "X" || a.RockAxisArg == "Y") Note(s, "the rock's axis forced");
                int rollI = HullLengthAxis(a.RockAxisArg, st.Objs.Select(ro =>
                {
                    LocalBox(ro.Mesh, out var lmn, out var lmx);
                    VehicleProbe.WorldBox(VehicleProbe.ToRowMajor(ro.World), lmn, lmx, out var rc, out var rs);
                    return (rc, rs);
                }), out string why);
                var rollAx = new float[3]; rollAx[rollI] = 1f;
                if (Math.Abs(a.RockHeading) > 1e-6) Note(s, "the rock turned by a heading");
                if (Math.Abs(a.RockHeading) > 1e-6) rollAx = RotateQt(rollAx, BlenderDeploy.QuaternionAxisAngle(new[] { 0f, 0f, 1f }, a.RockHeading * (Math.PI / 180.0)));
                var pitchAx = Normalized(Cross(new[] { 0f, 0f, 1f }, rollAx));
                string hull = st.BodyBone;
                SetPose(hull, "XYZ", null, null);
                BigInteger stepsBig = BigInteger.Max(BigInteger.Max(clip, 24 * rockRepeats), 16 * BigInteger.Max(a.RockRollCycles, a.RockPitchCycles) * rockRepeats);
                if (stepsBig > 10 * MaxClipFrames) { s.Fallback = "stage 4: the rock of more than 1,000,000 samples is not modelled yet"; return false; }
                int steps = (int)stepsBig;
                if (steps > clip) Note(s, "the rock sampled past one key per frame (keys replaced)");
                if (rockRepeats > 1 || spinRepeats > 1) Note(s, "a subsystem repeating over the shared clip");
                double rollAmp = a.RockDeg * (Math.PI / 180.0), pitchAmp = a.RockPitchDeg * (Math.PI / 180.0), phase = a.RockPitchPhase * (Math.PI / 180.0);
                double rc2 = (double)a.RockRollCycles, pc2 = (double)a.RockPitchCycles;
                for (int i = 0; i <= steps; i++)
                {
                    double t = i / (double)steps;
                    int f = (int)PyRound(t * clip);
                    FrameSet(f);
                    // The ground test reads the evaluated mesh left by this frame_set, before the final rock sample is assigned.
                    // At the clip's end the curves still hold the preceding sample (also when several samples share that frame).
                    // Keep that evaluated pose separately: the original pose below must retain the final assigned sample.
                    if (i == steps) { EvaluatePose(f); evaluatedGroundPose = VehiclePoseMats(ad); st.EvaluatedPose = evaluatedGroundPose; }
                    var q1 = BlenderDeploy.QuaternionAxisAngle(rollAx, rollAmp * BlenderTrig.Sin(2.0 * Math.PI * rc2 * rockRepeats * t));
                    var q2 = BlenderDeploy.QuaternionAxisAngle(pitchAx, pitchAmp * BlenderTrig.Sin(2.0 * Math.PI * pc2 * rockRepeats * t + phase));
                    var eul = BlenderDeploy.QuatToEulXYZ((float[])BlenderPosedState.MulQtQt(q1, q2).Clone());   // to_euler('XYZ'): normalize_qt_qt, quat_to_eul
                    SetPose(hull, "XYZ", eul, null);
                    Insert(hull, "rotation_euler", eul, f);
                }
                s.Logs4.Add("VEHICLE wave rock: roll " + BlenderRigAnim.PyFixed(a.RockDeg, 1) + " deg x" + a.RockRollCycles + " about (" + P2(rollAx[0]) + "," + P2(rollAx[1]) + "," + P2(rollAx[2])
                    + ") | pitch " + BlenderRigAnim.PyFixed(a.RockPitchDeg, 1) + " deg x" + a.RockPitchCycles + " phase " + BlenderRigAnim.PyFixed(a.RockPitchPhase, 0) + " about (" + P2(pitchAx[0]) + ","
                    + P2(pitchAx[1]) + "," + P2(pitchAx[2]) + ") | " + clip + " frames, " + (steps + 1) + " keys on '" + hull + "' — " + why
                    + (Math.Abs(a.RockHeading) > 1e-6 ? ", heading " + PySigned(BlenderRigAnim.PyFixed(a.RockHeading, 0)) + " deg" : ""));
                Note(s, "the wave rock keys");
                if (!EvaluateObjects(s, s.FrameCurrent)) return false;
            }
            return true;
        }

        void SetLoc(string bone, float[] loc)
        {
            assignedSince.Add((bone, "location")); assignedAt[(bone, "location")] = frameHistory.Count;
            ad.PoseProps[st.BoneId[bone]][0] = loc;
        }

        float[] LocalAxis(string bone, float[] axis)
        {
            var m = MulMat4Row(VehicleProbe.ToRowMajor(arm.World), ad.Rest.MatrixLocal[st.BoneId[bone]]);
            var m3 = new[] { m[0], m[1], m[2], m[4], m[5], m[6], m[8], m[9], m[10] };
            var inv = VehicleProbe.Inverted3(m3);
            if (inv == null) { s.Fallback = "stage 4: the stance axis of a bone with no inverse is not modelled yet"; return null; }
            var v = new float[3];
            for (int r = 0; r < 3; r++) { double d = 0.0; for (int k = 0; k < 3; k++) d += (double)(float)(inv[3 * r + k] * axis[k]); v[r] = (float)d; }
            return Normalized(v);
        }

        void KeyQ(string bone, float[] q, int f) { SetPose(bone, "QUATERNION", null, q); Insert(bone, "rotation_quaternion", q, f); }

        float[] IdentityQ() => new[] { 1f, 0f, 0f, 0f };

        // ---- ROWING: the oars' stroke on Spin
        bool KeyRowing()
        {
            if (st.Oars.Count > 0)
            {
                double sweep = -a.OarSweep * (Math.PI / 180.0) * 0.5, dip = a.OarDip * (Math.PI / 180.0);
                double lift = a.OarLift * (Math.PI / 180.0), rake = a.OarRake * (Math.PI / 180.0);
                for (int oi = 0; oi < st.Oars.Count; oi++)
                {
                    var oar = st.Oars[oi];
                    var lz = LocalAxis(oar.bone, new[] { 0f, 0f, 1f }); var ld = LocalAxis(oar.bone, oar.dip);
                    if (lz == null || ld == null) return false;
                    SetPose(oar.bone, "QUATERNION", null, null);
                    for (int f = 0; f <= clip; f++)
                    {
                        double t = f / (double)clip, phi = 2.0 * Math.PI * oarRepeats * t;
                        double ths = (rake + sweep * (-BlenderTrig.Cos(phi))) * oar.side;
                        double thd = -lift + dip * BlenderTrig.Sin(phi); // dip axis already mirrors: no second side factor
                        var q = BlenderPosedState.MulQtQt(BlenderDeploy.QuaternionAxisAngle(lz, ths), BlenderDeploy.QuaternionAxisAngle(ld, thd));
                        if (q.Any(v => float.IsNaN(v) || float.IsInfinity(v))) { s.Fallback = "stage 4: the rowing stroke of non-finite angles is not modelled yet"; return false; }
                        KeyQ(oar.bone, q, f);
                    }
                }
                spin.Linear(k => k.bone.StartsWith("Oar_", StringComparison.Ordinal));
                s.Logs4.Add("VEHICLE ROWING clip: " + st.Oars.Count + " oars sweep " + BlenderRigAnim.PyFixed(Math.Abs(a.OarSweep), 0)
                    + " deg total arc (" + BlenderRigAnim.PyFixed(Math.Abs(a.OarSweep) * 0.5, 0) + " each way of centre) + dip " + BlenderRigAnim.PyFixed(a.OarDip, 0)
                    + " deg, lift " + BlenderRigAnim.PyFixed(a.OarLift, 0) + " deg, rake " + BlenderRigAnim.PyFixed(a.OarRake, 0) + " deg, pivot " + BlenderRigAnim.PyFixed(a.OarPivot, 0)
                    + "%, length " + BlenderRigAnim.PyFixed(a.OarLength, 0) + "%, " + oarRepeats + " cycle(s) over shared " + clip + "-frame 'Spin'");
                Note(s, "the rowing stroke keys");
            }
            return true;
        }

        // ---- FURL: the sail struck or curled, the flag flying or folded, in an action of its own
        bool KeyFurl()
        {
            int furlFrames = st.SailClip && a.SailFold ? (int)a.SailFoldFrames : 1;
            if (st.SailClip || st.FlagClip)
            {
                var furl = new VehicleActionKeys(s, pool, "Furl"); authored.Add(furl); Activate(furl);
                if (st.SailClip)
                {
                    var flipAxis = LocalAxis("Sail", new[] { 1f, 0f, 0f }); if (flipAxis == null) return false;
                    KeyQ("Sail", IdentityQ(), 0);
                    if (a.SailFold && st.BoneId.ContainsKey("SailF1"))
                    {
                        KeyQ("Sail", IdentityQ(), furlFrames);
                        double squash = BlenderTrig.Pow(1.0 - PyMin(0.98, a.SailFoldSag), 2.0);
                        double jbase = (a.SailFoldAngle / 3.0) * (Math.PI / 180.0), previous = 0.0;
                        for (int k = 1; k <= 3; k++)
                        {
                            double th = jbase * k, draped = PyAtan2(BlenderTrig.Sin(th) * squash, BlenderTrig.Cos(th));
                            while (draped < th - Math.PI) draped += 2.0 * Math.PI;
                            while (draped > th + Math.PI) draped -= 2.0 * Math.PI;
                            double delta = (draped - previous) * (a.SailFoldFlip ? -1.0 : 1.0); previous = draped;
                            string bone = "SailF" + k;
                            var axis = LocalAxis(bone, st.SailYard); if (axis == null) return false;
                            KeyQ(bone, IdentityQ(), 0); KeyQ(bone, BlenderDeploy.QuaternionAxisAngle(axis, delta), furlFrames);
                            SetPose(bone, "QUATERNION", null, IdentityQ());
                        }
                        Note(s, "the sail curled in Furl");
                    }
                    else { KeyQ("Sail", BlenderDeploy.QuaternionAxisAngle(flipAxis, Math.PI), furlFrames); Note(s, "the sail struck in Furl"); }
                    SetPose("Sail", "QUATERNION", null, IdentityQ());
                }
                if (st.FlagClip)
                {
                    KeyQ("Flag", IdentityQ(), 0);
                    if (a.FlagFoldOn)
                    {
                        var axis = LocalAxis("Flag", st.FlagAxis); if (axis == null) return false;
                        KeyQ("Flag", BlenderDeploy.QuaternionAxisAngle(axis, a.FlagFoldDeg * (Math.PI / 180.0)), (int)a.FlagFoldFrames);
                        SetPose("Flag", "QUATERNION", null, IdentityQ()); Note(s, "the flag folded in Furl");
                    }
                    else KeyQ("Flag", IdentityQ(), furlFrames);
                }
                furl.Linear(); Activate(spin);
                if (a.FlagFoldOn && st.FlagClip && !st.SailClip)
                    s.Logs4.Add("VEHICLE 'Furl' stance: flags FOLD " + BlenderRigAnim.PyFixed(a.FlagFoldDeg, 0) + " deg at the top hinge over " + a.FlagFoldFrames
                        + " frame(s) — Idle/reference Furl[0..0] (deployed), Movement Spin (folded), Pre-move Furl[0.." + a.FlagFoldFrames
                        + "] (folds — the unit waits), After-move Furl[" + a.FlagFoldFrames + "..0] (redeploys), Keep bone translations OFF");
                else
                {
                    string description = st.SailClip ? (a.SailFold ? "sails CURLED to the yard (hand-close roll, " + furlFrames + " frame(s), "
                        + BlenderRigAnim.PyFixed(a.SailFoldAngle, 0) + " deg total, sag " + BlenderRigAnim.PyFixed(a.SailFoldSag, 2) + ")" : "sails FLIPPED below the keel")
                        + (st.FlagClip ? ", flags keyed flying" : "") : "flags keyed flying (no sails)";
                    s.Logs4.Add("VEHICLE 'Furl' stance: " + description + " — Idle/reference Furl[0..0] (deployed), "
                        + (st.SailClip ? "Idle stance (override) Furl[" + furlFrames + ".." + furlFrames + "] (furled at anchor), " : "") + "Movement Spin, "
                        + (a.SailFold && st.SailClip ? "Pre-move Furl[" + furlFrames + "..0] / After-move Furl[0.." + furlFrames + "] to PLAY the gather (or EMPTY for a one-tick swap)" : "After-move/Pre-move EMPTY")
                        + ", Keep bone translations OFF");
                }
                Note(s, "the Furl stance");
            }
            return true;
        }

        // ---- through Spin the sail stays raised, the flag struck or folded
        bool HoldSailAndFlag()
        {
            if (st.SailClip)
                foreach (string bone in a.SailFold ? new[] { "Sail", "SailF1", "SailF2", "SailF3" } : new[] { "Sail" })
                    if (st.BoneId.ContainsKey(bone)) { KeyQ(bone, IdentityQ(), 0); KeyQ(bone, IdentityQ(), clip); }
            if (st.FlagClip)
            {
                var axis = LocalAxis("Flag", a.FlagFoldOn ? st.FlagAxis : new[] { 1f, 0f, 0f }); if (axis == null) return false;
                var q = BlenderDeploy.QuaternionAxisAngle(axis, a.FlagFoldOn ? a.FlagFoldDeg * (Math.PI / 180.0) : Math.PI);
                KeyQ("Flag", q, 0); KeyQ("Flag", q, clip); SetPose("Flag", "QUATERNION", null, IdentityQ());
                string description = a.FlagFoldOn ? "held FOLDED (" + BlenderRigAnim.PyFixed(a.FlagFoldDeg, 0) + " deg at the top hinge)" : "held below the keel";
                s.Logs4.Add("VEHICLE FLAG clip: " + (st.BannersShown ? "flags " : "banners ") + description + " through Spin 0.." + clip + " — visible/deployed at idle only" + (st.BannersShown ? " (the banners stay shown)" : ""));
            }
            return true;
        }

        // ---- the WHEELS, from here to KeyWheels. What they turn by: the clusters, the drive wheel's diameter, each belt's advance per
        // spin cycle; and the empty sets of wrap carriers and idlers the next stage fills
        bool MeasureWheelDrive()
        {
            clusters = st.Clusters;
            hadStatic = a.TracksStatic && a.Names.TryGetValue("tracks", out var tl) && tl.Count > 0;
            ddRef = (st.Tracks.Count > 0 || hadStatic) && st.TreadDriveDiameter > 1e-6
                ? st.TreadDriveDiameter : PyMaxOf(clusters.Select(cl => cl.m));
            carrier = new HashSet<int>(); idler = new HashSet<int>();
            beltAdv = 0.0;
            rigidAdvances = new List<(TrackInfo track, double advance)>();
            // what the ground wheels roll against: each belt's advance per spin cycle AS KEYED (rigid links: LinkAdvance - the job's own
            // figure only while the clip is that track's one circuit, which keeps every file from before 2026-12-08 as it was)
            foreach (var tr in st.Tracks)
                if (tr.Job != null)
                {
                    double keyed = tr.Job.AdvCells * tr.Job.CellL;
                    if (a.TreadLinks)
                    {
                        double advance = LinkAdvance(tr.Job, spinRepeats, out int circuits);
                        if (circuits != 1 || tr.Job.CircuitCycles != Math.Max(1, spinRepeats)) keyed = advance;
                        rigidAdvances.Add((tr, keyed));
                    }
                    beltAdv = PyMax(beltAdv, keyed);
                }
            return true;
        }

        double WheelBeltAdvance(int ci)
        {
            double advance = beltAdv, nearest = double.PositiveInfinity;
            if (rigidAdvances.Count < 2) return advance;
            var centre = clusters[ci].c;
            foreach (var belt in rigidAdvances)
            {
                if (!belt.track.SideCls.Contains(ci)) continue;
                double dx = (double)centre[0] - belt.track.Centre[0], dy = (double)centre[1] - belt.track.Centre[1];
                double distance = dx * dx + dy * dy;
                if (distance >= nearest) continue;
                nearest = distance;
                advance = belt.advance;
            }
            return advance;
        }

        // the live treads' wrap carriers: each tread's frontmost and rearmost cluster, the rear one the idler
        bool FindWrapCarriers()
        {
            foreach (var tr in st.Tracks)
            {
                if (tr.Front >= 0) carrier.Add(tr.Front);
                if (tr.Rear >= 0) { carrier.Add(tr.Rear); idler.Add(tr.Rear); }
            }
            if (hadStatic && carrier.Count == 0 && clusters.Count > 0)
            {
                foreach (bool sidePos in new[] { true, false })
                {
                    var scls = Enumerable.Range(0, clusters.Count).Where(i => (clusters[i].c[1] >= 0) == sidePos && !st.OffTrack.Contains(i)).ToList();   // Secondary wheels carry no tread
                    if (scls.Count == 0) continue;
                    int fcl = scls[0], rcl = scls[0];
                    foreach (int i in scls) { if (clusters[i].c[0] > clusters[fcl].c[0]) fcl = i; if (clusters[i].c[0] < clusters[rcl].c[0]) rcl = i; }
                    carrier.Add(fcl); carrier.Add(rcl); idler.Add(rcl);
                }
                s.Logs4.Add("VEHICLE wrap carriers classified geometrically (static tracks): " + carrier.Count + " carrier(s), " + idler.Count + " idler(s)");
                Note(s, "static tracks: the wrap carriers classified");
            }
            return true;
        }

        // the ground band: every scene mesh's bound_box corners in the world - Object.bound_box is the last evaluation's: after the rock's
        // frame_set the meshes skinned to the rig are deformed by its evaluated pose, before the final rock assignment
        bool MeasureGroundBand()
        {
            var poseMats = evaluatedGroundPose;
            gzMin = 0.0; gzH = 1.0; bool anyG = false; double gzMax = 0.0;
            foreach (var o in s.Objects)
            {
                if (o.Type != "MESH" || o.Mesh == null || o.Mesh.Vertices == 0) continue;
                var corners = poseMats != null && o.Mesh.ArmatureModifier == arm.Name ? DeformedCorners(o, arm, ad, poseMats, st) : WorldCorners(o);
                if (poseMats != null && o.Mesh.ArmatureModifier == arm.Name) Note(s, "the ground band on the rock-deformed meshes");
                foreach (var p in corners)
                {
                    if (!anyG || p[2] < gzMin) gzMin = p[2];
                    if (!anyG || p[2] > gzMax) gzMax = p[2];
                    anyG = true;
                }
            }
            if (anyG) gzH = gzMax - gzMin;
            return true;
        }

        bool Grounded(int ci) => (clusters[ci].c[2] - 0.5 * clusters[ci].sz[2]) <= gzMin + 0.15 * PyMax(gzH, 1e-6);

        // ---- how far each wheel turns over one spin cycle: a wheel on the ground by rolling contact (snapped to its spokes at a road
        // speed of 1), an idler by the dial x the idler speed, snapped; a rotor, an airborne wheel and a tread's front carrier keep the dial
        bool DecideWheelTurns()
        {
            finalDeg = new Dictionary<string, double>(StringComparer.Ordinal); finalOrder = new List<string>();
            airborne = new List<string>();
            degrees = a.Degrees;
            for (int bi = 0; bi < st.ClusterBones.Count; bi++)
            {
                string bname = st.ClusterBones[bi];
                double degI = degrees;
                if (idler.Contains(bi))
                {
                    degI = degrees * a.IdlerSpeedMul;
                    int nsym = WheelSymmetry(s, st, bname);
                    if (nsym > 0)
                    {
                        double stepd = 360.0 / nsym, snap = PyRound(degI / stepd) * stepd;
                        if (Math.Abs(snap) < 1e-6) snap = stepd * (degI >= 0 ? 1.0 : -1.0);
                        s.Logs4.Add("VEHICLE idler " + bname + ": symmetry " + nsym + "-fold (" + BlenderRigAnim.PyFixed(stepd, 1) + " deg steps), auto pop-free " + BlenderRigAnim.PyFixed(snap, 1)
                                    + " deg (target " + BlenderRigAnim.PyFixed(degI, 1) + ")");
                        degI = snap; Note(s, "an idler snapped to its spoke symmetry");
                    }
                }
                else if (ddRef > 1e-6 && bi < clusters.Count && clusters[bi].m > 1e-6 && !carrier.Contains(bi) && !clusters[bi].rotor && !Grounded(bi))
                    airborne.Add(bname);
                else if (ddRef > 1e-6 && bi < clusters.Count && clusters[bi].m > 1e-6 && !carrier.Contains(bi) && !clusters[bi].rotor)
                {
                    // against a belt of link bones the wheels roll at the belt's advance per loop; without one, the drive wheel's rim ratio
                    double advance = WheelBeltAdvance(bi);
                    if (advance > 1e-6) degI = (advance / (clusters[bi].m * 0.5)) * (180.0 / Math.PI) * (degrees >= 0 ? 1.0 : -1.0);
                    else degI = degrees * (ddRef / clusters[bi].m);
                    degI *= a.RoadSpeedMul;
                    if (Math.Abs(a.RoadSpeedMul - 1.0) < 1e-6)
                    {
                        int nsym = WheelSymmetry(s, st, bname);
                        if (nsym > 0)
                        {
                            double stepd = 360.0 / nsym, snap = PyRound(degI / stepd) * stepd;
                            if (Math.Abs(snap) < 1e-6) snap = stepd * (degI >= 0 ? 1.0 : -1.0);
                            degI = snap; Note(s, "a ground wheel snapped to its spoke symmetry");
                        }
                        else Note(s, "a ground wheel without a spoke symmetry");
                    }
                    else Note(s, "a ground wheel at a road speed off 1 (no snap)");
                }
                if (!finalDeg.ContainsKey(bname)) finalOrder.Add(bname);
                finalDeg[bname] = degI;
            }
            return true;
        }

        // ---- the wheels and rotors keyed by those turns
        bool KeyWheels()
        {
            foreach (string bname in st.ClusterBones)
            {
                int ci = int.Parse(bname.Split('_')[1], CultureInfo.InvariantCulture);
                double dg = finalDeg.TryGetValue(bname, out var fdv) ? fdv : degrees;
                if (ci < clusters.Count && clusters[ci].rotor)
                {
                    double tot = (dg * spinRepeats) * (Math.PI / 180.0);
                    var lax = clusters[ci].tail ? new[] { 1f, 0f, 0f } : new[] { 0f, 1f, 0f };
                    SetPose(bname, "QUATERNION", null, null);
                    for (int f = 0; f <= clip; f++)
                    {
                        FrameSet(f);
                        if (bname == st.ClusterBones.Last() && f == clip) { EvaluatePose(f); st.EvaluatedPose = VehiclePoseMats(ad); }
                        var q = BlenderDeploy.QuaternionAxisAngle(lax, tot * (f / (double)clip));
                        SetPose(bname, "QUATERNION", null, q);
                        Insert(bname, "rotation_quaternion", q, f);
                    }
                    Note(s, "a rotor keyed every frame");
                    continue;
                }
                SetPose(bname, "XYZ", new float[3], null);
                FrameSet(0);
                SetPose(bname, "XYZ", new float[3], null);
                Insert(bname, "rotation_euler", new float[3], 0);
                FrameSet(clip);
                if (bname == st.ClusterBones.Last()) { EvaluatePose(clip); st.EvaluatedPose = VehiclePoseMats(ad); }
                var e = new[] { 0f, (float)((dg * spinRepeats) * (Math.PI / 180.0)), 0f };
                SetPose(bname, "XYZ", e, null);
                Insert(bname, "rotation_euler", e, clip);
            }
            if (st.ClusterBones.Count > 0) Note(s, "the wheels keyed");
            var chg = finalOrder.Where(b => Math.Abs(finalDeg[b] - degrees) > 0.5).OrderBy(b => b, StringComparer.Ordinal).ToList();
            if (finalOrder.Count > 0 && chg.Count > 0)
                s.Logs4.Add("VEHICLE rolling-contact speeds (largest wheel keeps " + BlenderRigAnim.PyFixed(degrees, 0) + " deg): " + string.Join(", ", chg.Select(b => b + "=" + BlenderRigAnim.PyFixed(finalDeg[b], 1))));
            if (airborne.Count > 0)
            {
                s.Logs4.Add("VEHICLE rolling-contact: " + airborne.Count + " wheel(s) above the ground band keep the dialed " + BlenderRigAnim.PyFixed(degrees, 0) + " deg (propellers/fans do not roll): "
                            + string.Join(", ", airborne.OrderBy(b => b, StringComparer.Ordinal)));
                Note(s, "an airborne wheel");
            }
            return true;
        }

        // ---- the TREADS (d6): a link bone per wrap cell carried along the measured path, every frame keyed; or the conveyor: the wrap
        // bones turn by the advance over the band's radius and the carriers slide by the advance along their region's flow, in the
        // bone's own frame, two keys each, 0 and the clip's end
        bool KeyTreads()
        {
            if (st.Tracks.Count > 0 && clusters.Count > 0)
            {
                double driveD = st.TreadDriveDiameter, convDeg = degrees / 3.0;
                double advance = Math.PI * driveD * (Math.Abs(convDeg) / 360.0);
                float flow = degrees >= 0 ? 1f : -1f; double sign = degrees >= 0 ? 1.0 : -1.0;
                // the evaluated pose stage 5 of the rig reads is the one of the LAST frame_set, before what is assigned after it (a barrel recoil sets it again)
                int treadSets = st.Tracks.Sum(t => t.Job != null ? clip + 1 + 2 * t.Job.Runs.Count : 18), treadSet = 0;
                void TreadFrameSet(int f)
                {
                    FrameSet(f);
                    if (++treadSet == treadSets) { EvaluatePose(f); st.EvaluatedPose = VehiclePoseMats(ad); }
                }
                void ToXyz(string bone)   // rotation_mode = 'XYZ': a bone still in QUATERNION reads its identity as the Euler (0, -0, 0)
                {
                    bool wasQuat = !ad.RotMode.TryGetValue(st.BoneId[bone], out var oldMode) || oldMode == "QUATERNION";
                    SetPose(bone, "XYZ", null, null);
                    if (wasQuat) ad.PoseEuler[st.BoneId[bone]] = new[] { 0f, -0f, 0f };
                }
                for (int ti = 0; ti < st.Tracks.Count; ti++)
                {
                    var t = st.Tracks[ti];
                    if (t.Job != null)
                    {
                        // LINK BONES: every frame each wrap cell's bone is carried along the measured path - its pose matrix set whole
                        // (rna_PoseChannel_matrix_set: into the bone's own space under its parent's pose at that frame, then location,
                        // Euler and scale read back from it), location and rotation keyed; a straight run's shuttle bone slides
                        var job = t.Job; string L2(int ci) => job.Prefix + "L" + ci.ToString("00", CultureInfo.InvariantCulture);
                        double advLink = -job.AdvCells * job.CellL * (degrees >= 0 ? 1.0 : -1.0);
                        int circuits = 1;
                        if (a.TreadLinks) advLink = -LinkAdvance(job, spinRepeats, out circuits) * (degrees >= 0 ? 1.0 : -1.0);
                        var qprev = new Dictionary<int, float[]>();
                        var names2 = job.Cells.Select(L2).Concat(job.Runs.Select((r, ri) => job.Prefix + "S" + ri.ToString("00", CultureInfo.InvariantCulture))).ToList();
                        if (names2.Any(n => !st.BoneId.ContainsKey(n))) { s.Fallback = "stage 4: the tread's link bone under another name is not modelled yet"; return false; }
                        var p0s = new Dictionary<int, float[]>(); var t0s = new Dictionary<int, float[]>();
                        foreach (int ci in job.Cells)
                        {
                            ToXyz(L2(ci));
                            PathEval(job, job.SRest[ci], out var p0, out var t0); p0s[ci] = p0; t0s[ci] = t0;
                        }
                        // what a link's pose is set against: its parent chain's pose at the frame (the body bone under the wave rock)
                        var parentChain = new HashSet<string>(StringComparer.Ordinal);
                        foreach (int ci in job.Cells) for (int pb = ad.Rest.Parent[st.BoneId[L2(ci)]]; pb >= 0; pb = ad.Rest.Parent[pb]) parentChain.Add(s.Names.BoneOfJoint[pb]);
                        for (int f = 0; f <= clip; f++)
                        {
                            checkpoint?.Invoke();
                            TreadFrameSet(f);
                            EvaluatePose(f, parentChain); var poseNow = VehiclePoseMats(ad);
                            foreach (int ci in job.Cells)
                            {
                                string bn = L2(ci); int id = st.BoneId[bn];
                                int parent = ad.Rest.Parent[id];
                                var rotscale = parent >= 0 ? VehicleProbe.MulM4(poseNow[parent], ad.Rest.OffsBone[id]) : ad.Rest.ArmMat[id];
                                if (a.TreadLinks)
                                {
                                    // a RIGID link: the chord between the cell's two ends, at rest and now - turned by the chords' angle about Y,
                                    // carried from the rest chord's middle to this one's; the pose read back as a quaternion kept on one side
                                    double h = 0.5 * job.CellL, s0 = job.SRest[ci], s1 = s0 + advLink * spinRepeats * f / clip;
                                    PathEval(job, s0 - h, out var a0, out _); PathEval(job, s0 + h, out var b0, out _);
                                    PathEval(job, s1 - h, out var a1, out _); PathEval(job, s1 + h, out var b1, out _);
                                    var c0 = Sub(b0, a0); var c1 = Sub(b1, a1);
                                    double th = BlenderTrig.Atan2(-(double)c1[2], c1[0]) - BlenderTrig.Atan2(-(double)c0[2], c0[0]);
                                    var mid1 = Scale(Add(a1, b1), 0.5f); var mid0 = Scale(Add(a0, b0), 0.5f);
                                    var rm = VehicleProbe.MatMulMathutils(LinkTranslation(mid1[0], mid1[1], mid1[2]), VehicleProbe.MatRotation(th, 'Y'));
                                    rm = VehicleProbe.MatMulMathutils(VehicleProbe.MatMulMathutils(rm, LinkTranslation(-mid0[0], -mid0[1], -mid0[2])), ad.Rest.MatrixLocal[id]);
                                    var rbasis = BlenderDeploy.PoseFromChannel(BlenderEigen.InvertM4(rotscale), VehicleProbe.ToColumnMajor(rm));
                                    VehicleProbe.Mat4ToLocRotSize(rbasis, out var rloc, out var rrot, out var rsize);
                                    var qn = VehicleProbe.Mat3NormalizedToQuat(rrot);
                                    if (qprev.TryGetValue(ci, out var qp) && VehicleProbe.DotQt(qp, qn) < 0.0f) qn = new[] { (float)(qn[0] * -1.0f), (float)(qn[1] * -1.0f), (float)(qn[2] * -1.0f), (float)(qn[3] * -1.0f) };
                                    qprev[ci] = qn;
                                    SetLoc(bn, rloc); SetPose(bn, "QUATERNION", null, qn); ad.PoseProps[id][2] = rsize;
                                    Insert(bn, "location", rloc, f); Insert(bn, "rotation_quaternion", qn, f);
                                    continue;
                                }
                                PathEval(job, job.SRest[ci] + advLink * spinRepeats * f / clip, out var p1, out var t1);
                                var poseM = VehicleProbe.ToColumnMajor(LinkPoseMatrix(p0s[ci], t0s[ci], p1, t1, ad.Rest.MatrixLocal[id]));
                                var basis = BlenderDeploy.PoseFromChannel(BlenderEigen.InvertM4(rotscale), poseM);
                                VehicleProbe.Mat4ToLocRotSize(basis, out var loc, out var rot, out var size);
                                var eul = BlenderDeploy.Mat3ToEulXYZ(rot);
                                SetLoc(bn, loc); SetPose(bn, "XYZ", eul, null); ad.PoseProps[id][2] = size;
                                Insert(bn, "location", loc, f); Insert(bn, "rotation_euler", eul, f);
                            }
                        }
                        for (int ri = 0; ri < job.Runs.Count; ri++)
                        {
                            string bn = job.Prefix + "S" + ri.ToString("00", CultureInfo.InvariantCulture); var run = job.Runs[ri];
                            PathEval(job, job.SRest[run[run.Count / 2]], out _, out var tm);
                            var worldVec = Scale(tm, (float)advLink);
                            var bm = MulMat4Row(VehicleProbe.ToRowMajor(arm.World), ad.Rest.MatrixLocal[st.BoneId[bn]]);
                            var inv3 = VehicleProbe.Inverted3(new[] { bm[0], bm[1], bm[2], bm[4], bm[5], bm[6], bm[8], bm[9], bm[10] });
                            if (inv3 == null) { s.Fallback = "stage 4: the tread's shuttle bone with no inverse is not modelled yet"; return false; }
                            var local = new float[3];
                            for (int r = 0; r < 3; r++) { double dsum = 0.0; for (int k = 0; k < 3; k++) dsum += (double)(float)(inv3[3 * r + k] * worldVec[k]); local[r] = (float)dsum; }
                            ToXyz(bn);
                            TreadFrameSet(0);
                            SetLoc(bn, new float[3]);
                            Insert(bn, "location", new float[3], 0);
                            TreadFrameSet(clip);
                            var endLoc = Scale(local, (float)spinRepeats);
                            SetLoc(bn, endLoc);
                            Insert(bn, "location", endLoc, clip);
                        }
                        if (a.TreadLinks)
                        {
                            s.Logs4.Add("VEHICLE tread '" + t.Part + "' RIGID LINKS circuit: " + job.Cells.Count + " link bones, the whole loop " + BlenderRigAnim.PyFixed(job.L, 2) + (circuits > 1 ? " " + circuits + " times" : "") + " in " + clip + " frames (" + BlenderRigAnim.PyFixed(Math.Abs(advLink), 3) + " per spin cycle)");
                            Note(s, "rigid links: every link keyed round the whole loop");
                            continue;
                        }
                        s.Logs4.Add("VEHICLE tread '" + t.Part + "' HYBRID conveyor: " + job.Cells.Count + " link bones on wraps + " + job.Runs.Count + " shuttle(s), advance " + BlenderRigAnim.PyFixed(Math.Abs(advLink), 3) + "/loop");
                        Note(s, "the tread's link bones carried along the path, every frame keyed");
                        continue;
                    }
                    double pMeas = t.Pitch, adv = 0.04 <= pMeas && pMeas <= 0.3 ? pMeas : advance;
                    s.Logs4.Add("VEHICLE tread '" + t.Part + "' advance: " + BlenderRigAnim.PyFixed(adv, 3) + "/loop ("
                                + (adv == pMeas ? "= measured link pitch" : "quantum fallback, pitch " + BlenderRigAnim.PyFixed(pMeas, 3) + " rejected") + ")");
                    var wrapCl = new[] { t.Front, t.Rear, t.RoadF, t.RoadR };
                    for (int k = 0; k < 4; k++)
                    {
                        string wbn = t.Bones[5 + k];
                        double R = t.BandRot.TryGetValue(wbn, out var br) ? br : 0.0;
                        if (R <= 1e-6) { double dOwn = wrapCl[k] >= 0 && clusters[wrapCl[k]].m > 1e-6 ? clusters[wrapCl[k]].m : driveD; R = dOwn * 0.5; }
                        double theta = (adv / R) * (180.0 / Math.PI) * sign;
                        SetPose(wbn, "XYZ", null, null);
                        FrameSet(0);
                        SetPose(wbn, "XYZ", new float[3], null);
                        Insert(wbn, "rotation_euler", new float[3], 0);
                        FrameSet(clip);
                        var we = new[] { 0f, (float)((theta * spinRepeats) * (Math.PI / 180.0)), 0f };
                        SetPose(wbn, "XYZ", we, null);
                        Insert(wbn, "rotation_euler", we, clip);
                    }
                    var moves = new (string bone, float[] dir)[]
                    {
                        (t.Bones[0], Scale(new[] { -1f, 0f, 0f }, flow)), (t.Bones[1], Scale(new[] { 1f, 0f, 0f }, flow)),
                        (t.Bones[2], Scale(t.FDir, flow)), (t.Bones[3], Scale(t.RDir, flow)), (t.Bones[4], Scale(t.RtDir, flow)),
                    };
                    for (int k = 0; k < moves.Length; k++)
                    {
                        var (bname, dir) = moves[k];
                        var unit = LocalAxis(bname, dir); if (unit == null) { s.Fallback = "stage 4: a tread carrier bone with no inverse is not modelled yet"; return false; }
                        var local = Scale(unit, (float)adv);
                        // rotation_mode = 'XYZ' on a bone still in QUATERNION converts its rotation (BKE_rotMode_change_values): the identity
                        // quaternion's XYZ Euler is (0, -0, 0) - atan2f(-m[0][2], cy) of a zero
                        bool wasQuat = !ad.RotMode.TryGetValue(st.BoneId[bname], out var oldMode) || oldMode == "QUATERNION";
                        SetPose(bname, "XYZ", null, null);
                        if (wasQuat) ad.PoseEuler[st.BoneId[bname]] = new[] { 0f, -0f, 0f };
                        FrameSet(0);
                        SetLoc(bname, new float[3]);
                        Insert(bname, "location", new float[3], 0);
                        FrameSet(clip);
                        if (ti == st.Tracks.Count - 1 && k == moves.Length - 1) { EvaluatePose(clip); st.EvaluatedPose = VehiclePoseMats(ad); }
                        var end = Scale(local, (float)spinRepeats);
                        SetLoc(bname, end);
                        Insert(bname, "location", end, clip);
                    }
                }
                s.Logs4.Add("VEHICLE tread conveyor v5: " + st.Tracks.Count + " tread(s), tread quantum " + BlenderRigAnim.PyFixed(convDeg, 1) + " deg (wheels " + BlenderRigAnim.PyFixed(degrees, 1)
                            + "), advance " + BlenderRigAnim.PyFixed(advance, 3) + "/loop (drive d=" + BlenderRigAnim.PyFixed(driveD, 2) + "): wraps ride DEDICATED wrap bones, ramps slide their slope, straights shuttle");
                Note(s, "the tread conveyor keyed on its carrier and wrap bones");
            }
            return true;
        }

        // ---- the pose the keys leave at the scene's frame; Spin's keys made linear
        bool SettleSpin()
        {
            if (anyFrameSet && !EvaluateObjects(s, s.FrameCurrent)) return false;
            if (anyFrameSet) { EvaluatePose(s.FrameCurrent); ad.PoseMats = VehiclePoseMats(ad); }
            spin.Linear();
            return true;
        }

        // strip the leftovers: every object that is neither a kept mesh nor the armature
        bool RemoveLeftovers()
        {
            var keep = new HashSet<BlenderRigAnim.SceneObject>(st.Objs) { arm };
            foreach (var o in s.Objects.ToList())
                if (!keep.Contains(o)) { s.Objects.Remove(o); s.Names.ObjectPool.Remove(o.Name); Note(s, "a leftover object removed before export"); }
            return true;
        }

        // Deploy inserts keys without frame_set: the original trails and gun keep their deployed assignments.
        bool KeyDeploy()
        {
            deployed = new List<(string bone, float[] q)>();
            gunWorldQ = null;   // the gun's deploy lift as a WORLD rotation about the trunnion (the script's deployed_world), for the clearance
            if (deployOn)
            {
                var dep = new VehicleActionKeys(s, pool, "Deploy"); authored.Add(dep); Activate(dep);
                var opened = new List<string>(); var signs = new List<double>();
                var up = new[] { 0f, 0f, 1f };
                foreach (var trail in st.Trails)
                {
                    var test = RotateQt(Sub(trail.spade, trail.hinge), BlenderDeploy.QuaternionAxisAngle(up, 5.0 * (Math.PI / 180.0)));
                    double sign = Math.Abs(Add(trail.hinge, test)[0]) > Math.Abs(trail.spade[0]) ? 1.0 : -1.0;
                    var local = LocalAxis(trail.bone, up); if (local == null) return false;
                    KeyQ(trail.bone, IdentityQ(), 0);
                    var q = BlenderDeploy.QuaternionAxisAngle(local, a.TrailSpread * (Math.PI / 180.0) * sign);
                    KeyQ(trail.bone, q, (int)a.TrailFrames); deployed.Add((trail.bone, (float[])q.Clone()));
                    opened.Add(PyStrRepr(trail.bone) + ": " + PyStrRepr((sign > 0 ? "out" : "in") + " " + BlenderRigAnim.PyFixed(a.TrailSpread, 0) + " deg")); signs.Add(sign);
                }
                if (a.GunDeployElev != 0.0 && st.GunAxis != null)
                {
                    // At a muzzle pivot GunAxis has zero length (or float32 residue). Elevation, like recoil, follows
                    // the complete bore; GunAxis still supplies the trunnion's position for the clearance below.
                    var bore = st.GunBore ?? st.GunAxis;
                    var bar = Sub(bore[1], bore[0]); var axis = Cross(bar, up);
                    if (VecLength(axis) < 1e-4) axis = new[] { 1f, 0f, 0f };
                    axis = Normalized(axis);
                    var test = RotateQt(bar, BlenderDeploy.QuaternionAxisAngle(axis, 5.0 * (Math.PI / 180.0)));
                    double sign = test[2] > bar[2] ? 1.0 : -1.0;
                    var local = LocalAxis("Gun", axis); if (local == null) return false;
                    KeyQ("Gun", IdentityQ(), 0);
                    var q = BlenderDeploy.QuaternionAxisAngle(local, Math.Abs(a.GunDeployElev) * (Math.PI / 180.0) * sign * (a.GunDeployElev > 0 ? 1.0 : -1.0));
                    KeyQ("Gun", q, (int)a.TrailFrames); deployed.Add(("Gun", (float[])q.Clone()));
                    gunWorldQ = BlenderDeploy.QuaternionAxisAngle(axis, Math.Abs(a.GunDeployElev) * (Math.PI / 180.0) * sign * (a.GunDeployElev > 0 ? 1.0 : -1.0));
                    s.Logs4.Add("VEHICLE DEPLOY gun: elevate " + BlenderRigAnim.PyFixed(a.GunDeployElev, 1) + " deg about world (" + P2(axis[0]) + ", " + P2(axis[1]) + ", " + P2(axis[2]) + ") over 0.." + a.TrailFrames + " frames");
                }
                dep.Linear(); Activate(spin);
                s.Logs4.Add("VEHICLE DEPLOY clip: " + opened.Count + " trail(s) {" + string.Join(", ", opened) + "} over 0.." + a.TrailFrames + " frames");
                if (signs.Count == 2 && signs[0] == signs[1])
                    s.Logs4.Add("VEHICLE TRAIL *** WARNING: both trails were given the SAME swing direction (" + (signs[0] > 0 ? "out" : "in") + ") — a split-trail carriage must MIRROR, so one of these is sweeping INWARD through the other. The sign test assumes the gun is square to an axis; straighten it with the Orientation dials (yaw to a multiple of 90) and re-generate, then check the Deploy clip on the turntable.");
                Note(s, "the Deploy clip");
                if (deployed.Any(d => d.bone == "Gun")) Note(s, "the gun raised through Deploy");
                if (signs.Count == 2 && signs[0] == signs[1]) Note(s, "the same-direction trail warning");
            }
            return true;
        }

        // _roll_travel(f): back over the first 3/10 of the frames (1 - (1 - x)^2), held to 4/10, forward over the rest (1 - x^2 (3 - 2x));
        // the frame splits whole-number arithmetic, the curve products and sums of doubles in the script's order.
        double RollTravel(int f, int n)
        {
            int fb = Math.Max(1, (n * 3) / 10), fh = Math.Max(fb, (n * 4) / 10);
            if (f >= n) return 0.0;   // the last frame, and the one more at rest after it (the game's importer never samples a clip's last key)
            if (f <= fb) { double x = (double)f / fb; return 1.0 - (1.0 - x) * (1.0 - x); }
            if (f <= fh) return 1.0;
            double y = (double)(f - fh) / (n - fh);
            return 1.0 - y * y * (3.0 - 2.0 * y);
        }

        // the ROLL-BACK, keyed into the Recoil clip (the active action): the RootRoll arm turned by distance / radius times the travel
        // curve, the wheels on the ground by distance / their radius times the same curve, the way a wheel pushed back rolls; every frame keyed.
        // Insert alone, no SetPose: the script assigns each key's value to the pose bone and puts back what the bone held.
        bool KeyRollBack(VehicleActionKeys rec, int start)
        {
            int n = a.RollFrames;
            var local = LocalAxis("RootRoll", st.RollAxis); if (local == null) return false;
            double theta = st.RollDist / st.RollRadius;
            double sign = -1.0;   // fixed by the construction (axis = back x up, the anchor straight above the pivot): a positive turn carries the anchor forward
            if (start > 0) Insert("RootRoll", "rotation_quaternion", IdentityQ(), 0);
            for (int f = 0; f <= n + 1; f++)
            {
                double g = RollTravel(f, n);
                Insert("RootRoll", "rotation_quaternion", g == 0.0 ? IdentityQ() : BlenderDeploy.QuaternionAxisAngle(local, theta * g * sign), start + f);
            }
            var turned = new List<string>(); var tooFast = new List<string>();
            bool tracked = st.Tracks.Count > 0 || hadStatic;
            if (!tracked)
                for (int bi = 0; bi < st.ClusterBones.Count; bi++)
                {
                    string bname = st.ClusterBones[bi];
                    if (bi >= clusters.Count || clusters[bi].rotor || !(clusters[bi].m > 1e-6) || !Grounded(bi)) continue;
                    // by rolling contact, not by the Spin dial: the turn about the axle a is (distance / r) (a x up) . back (wheel_axes[bname], Python floats)
                    var wa = st.WheelAxes[bi];
                    double turn = st.RollDist / (clusters[bi].m * 0.5) * ((double)wa[1] * (double)st.RollDir[0] - (double)wa[0] * (double)st.RollDir[1]);
                    if (start > 0) Insert(bname, "rotation_euler", new float[3], 0);
                    for (int f = 0; f <= n + 1; f++)
                    {
                        double g = RollTravel(f, n);
                        Insert(bname, "rotation_euler", g == 0.0 ? new float[3] : new[] { 0f, (float)(turn * g), 0f }, start + f);
                    }
                    turned.Add(bname + "=" + BlenderRigAnim.PyFixed(turn * (180.0 / Math.PI), 1));
                    double first = Math.Abs((turn * RollTravel(1, n)) * (180.0 / Math.PI));   // the fastest frame: past half a turn the baked quaternions play it backwards
                    if (first > 170.0) tooFast.Add(bname + "=" + BlenderRigAnim.PyFixed(first, 0));
                }
            rec.Linear();
            int fb = Math.Max(1, (n * 3) / 10), fh = Math.Max(fb, (n * 4) / 10);
            s.Logs4.Add("VEHICLE ROLLBACK clip: the carriage rolls " + BlenderRigAnim.PyFixed(st.RollDist, 2) + " units back over " + fb + " frame(s), stands " + (fh - fb) + ", rolls forward over " + (n - fh)
                + ", from frame " + start + " of 'Recoil'; "
                + (turned.Count > 0 ? turned.Count + " wheel(s) turn with it (deg): " + string.Join(", ", turned)
                   : tracked ? "the wheels and tracks stay still (a tracked vehicle)" : "no wheel on the ground to turn"));
            if (tooFast.Count > 0)
            {
                s.Logs4.Add("VEHICLE ROLLBACK *** WARNING: a wheel turns more than 170 degrees in the first frame (deg: " + string.Join(", ", tooFast) + ") and will play backwards there — raise Roll-back frames or lower Roll back");
                Note(s, "the roll-back's too-fast wheel warning");
            }
            Note(s, turned.Count > 0 ? "the roll-back's wheels turned" : tracked ? "the roll-back of a tracked vehicle" : "the roll-back with no wheel on the ground");
            return true;
        }

        // ---- RECOIL: the barrel's kick with the roll-back beside it, or the roll-back alone
        bool KeyRecoil()
        {
            if (recoilOn)
            {
                var rec = new VehicleActionKeys(s, pool, "Recoil"); authored.Add(rec); Activate(rec);
                var local = LocalAxis("RecoilArm", st.RecoilAxis); if (local == null) return false;
                // a zero span never reaches here: stage 3 makes no arm for it (the script's warning since 2026-11-07), so st.Recoil is false
                double theta = st.RecoilSlide / st.RecoilRadius;
                var test = RotateQt(Sub(st.RecoilCentre, st.RecoilPivot), BlenderDeploy.QuaternionAxisAngle(st.RecoilAxis, theta));
                double sign = Dot(Sub(Add(st.RecoilPivot, test), st.RecoilCentre), st.RecoilBore) < 0 ? 1.0 : -1.0;
                int kick = (int)Math.Max(1.0, PyRound((double)a.RecoilFrames * 0.15));
                int lead = (int)a.RecoilLead, total = (int)(a.RecoilLead + a.RecoilFrames);
                KeyQ("RecoilArm", IdentityQ(), 0);
                if (lead > 0) KeyQ("RecoilArm", IdentityQ(), lead);
                KeyQ("RecoilArm", BlenderDeploy.QuaternionAxisAngle(local, theta * sign), lead + kick);
                KeyQ("RecoilArm", IdentityQ(), total);
                // If barrel recoil sets the combined clip's end, give it a sampled frame at rest too.
                if (rollOn && a.RecoilFrames > a.RollFrames) Insert("RecoilArm", "rotation_quaternion", IdentityQ(), total + 1);
                foreach (var d in deployed) { KeyQ(d.bone, (float[])d.q.Clone(), 0); Insert(d.bone, "rotation_quaternion", d.q, total); }
                rec.Linear();
                double length = st.GunBore != null ? VecLength(Sub(st.GunBore[1], st.GunBore[0])) : st.RecoilSlide;
                s.Logs4.Add("VEHICLE RECOIL clip: 'RecoilArm' slides " + BlenderRigAnim.PyFixed(a.RecoilDist, 2) + " of a " + BlenderRigAnim.PyFixed(length, 1) + "-unit tube (" + BlenderRigAnim.PyFixed(length * a.RecoilDist, 2)
                    + " units) back over " + kick + " frame(s), returns over " + (a.RecoilFrames - kick) + " after a " + lead + "-frame lead-in, holding the deployed pose ("
                    + (deployed.Count == 0 ? "nothing to hold" : string.Join(", ", deployed.Select(d => d.bone).OrderBy(b => b, StringComparer.Ordinal))) + ") — needs Keep bone translations at bake");
                // view_layer.update evaluates the active Recoil action at the current frame, without changing that frame.
                // RNA writeback only changes unequal values (in particular, constant -0 keeps an original +0).
                // This is an armature action-change update, not a time change. Unrelated object actions are not
                // evaluated here; without an earlier frame_set their matrices still hold the stage-three values.
                foreach (var k in rec.Order)
                {
                    float v = BlenderFCurve.Evaluate(rec.Curves[k], s.FrameCurrent, constant: true);
                    var q = ad.PoseProps[st.BoneId[k.bone]][1]; if (q[k.index] != v) q[k.index] = v;
                }
                ad.PoseMats = VehiclePoseMats(ad);
                st.EvaluatedPose = ad.PoseMats;
                // BREECH CLEARANCE, the script's block (fixed 2026-11-07: it searched Mesh_RecoilArm while the tube rides Barrel as
                // Mesh_Barrel, so no rig printed one): the lowest static vertex against the barrel's lowest point, deployed (the lift
                // about the trunnion as a world rotation) and slid fully back. The vector maths in float32 as mathutils does it -
                // (world @ co) - trun + back, rotated, + trun -; the difference and its print in double.
                // A tube part of a Gun group whose Two-sided box is checked is a mesh of its own on the same bone (Mesh___two__<part>,
                // st.TwoOnBarrel): it slides with the tube, so it is measured with it and is not ground (2026-12-03).
                bool OnBarrel(BlenderRigAnim.SceneObject o) => o.Name == "Mesh_Barrel" || st.TwoOnBarrel.Contains(o.Name);
                var statics = s.Objects.Where(o => o.Type == "MESH" && o.Mesh != null && o.Mesh.Vertices > 0 && !OnBarrel(o)).ToList();
                var barrels = s.Objects.Where(o => o.Type == "MESH" && o.Mesh != null && OnBarrel(o)).ToList();
                if (statics.Count > 0 && barrels.Count > 0)
                {
                    float ground = float.PositiveInfinity;
                    foreach (var o in statics)
                    {
                        var it = VehicleProbe.ToRowMajor(o.World); var P = o.Mesh.Positions;
                        for (int v = 0; v < o.Mesh.Vertices; v++) { float z = MulPointRow(it, 2, P[3 * v], P[3 * v + 1], P[3 * v + 2]); if (z < ground) ground = z; }
                    }
                    var trun = st.GunAxis[0]; var back = Scale(st.RecoilBore, -(float)st.RecoilSlide);   // -_bore_d * _slide: the negation exact, the product float32
                    float lowest = float.PositiveInfinity;
                    foreach (var o in barrels)
                    {
                        var it = VehicleProbe.ToRowMajor(o.World); var P = o.Mesh.Positions;
                        for (int v = 0; v < o.Mesh.Vertices; v++)
                        {
                            float x = P[3 * v], y = P[3 * v + 1], z = P[3 * v + 2];
                            var p = new[] { MulPointRow(it, 0, x, y, z), MulPointRow(it, 1, x, y, z), MulPointRow(it, 2, x, y, z) };
                            p = Add(Sub(p, trun), back);
                            if (gunWorldQ != null) p = RotateQt(p, gunWorldQ);
                            p = Add(p, trun);
                            if (p[2] < lowest) lowest = p[2];
                        }
                    }
                    double clear = (double)lowest - ground;
                    if (clear < 0)
                    {
                        s.Logs4.Add("VEHICLE RECOIL *** WARNING: at full recoil the breech reaches Z " + BlenderRigAnim.PyFixed(lowest, 2) + ", " + BlenderRigAnim.PyFixed(-clear, 2) + " BELOW the model's lowest static point (Z " + BlenderRigAnim.PyFixed(ground, 2)
                            + ") — it will punch through the ground. Lower the recoil fraction (a real gun shortens its stroke as it elevates, for this exact reason) or lower the deploy elevation.");
                        Note(s, "the breech clearance warning");
                    }
                    else { s.Logs4.Add("VEHICLE RECOIL breech clearance at full recoil: " + BlenderRigAnim.PyFixed(clear, 2) + " above the model's lowest static point (Z " + BlenderRigAnim.PyFixed(ground, 2) + ")"); Note(s, "the breech clearance line"); }
                }
                if (rollOn) { if (!KeyRollBack(rec, lead)) return false; Note(s, "the roll-back keyed beside the barrel's recoil"); }
                Activate(spin); Note(s, "the Recoil clip");
                if (lead > 0) Note(s, "the recoil lead-in hold");
                if (deployed.Count > 0) Note(s, "the deployed pose held through Recoil");
            }
            else if (rollOn)
            {
                // the roll-back without a barrel recoil: the Recoil clip holds the carriage's travel alone, and the deployed pose through it.
                // The pose bones keep what they held (the script puts each back after its keys): only curves are added.
                var rec = new VehicleActionKeys(s, pool, "Recoil"); authored.Add(rec); Activate(rec);
                int lead = (int)a.RecoilLead;
                foreach (var d in deployed) { Insert(d.bone, "rotation_quaternion", d.q, 0); Insert(d.bone, "rotation_quaternion", d.q, lead + a.RollFrames + 1); }
                if (!KeyRollBack(rec, lead)) return false;
                Activate(spin); Note(s, "the roll-back alone in the Recoil clip");
                if (lead > 0) Note(s, "the roll-back lead-in hold");
                if (deployed.Count > 0) Note(s, "the deployed pose held through the roll-back");
            }
            return true;
        }

        // ---- the authored curves into their actions
        bool FinishActions()
        {
            ad.PoseMats = VehiclePoseMats(ad);
            foreach (var x in authored) x.Finish();
            return true;
        }

        // the actions not named Spin, Deploy, Recoil or Furl, and the animation data of every object but the armature
        bool PurgeSourceActions()
        {
            foreach (var x in s.Actions.ToList())
            {
                if (x.Name == "Spin" || x.Name == "Deploy" || x.Name == "Recoil" || x.Name == "Furl") continue;
                s.Logs4.Add("VEHICLE purged leftover source clip '" + x.Name + "' (only 'Spin'/'Deploy'/'Recoil'/'Furl' are authored here)");
                s.Actions.Remove(x); Note(s, "a leftover source clip purged");
                foreach (var o in s.Objects) if (o.Action == x.Name) { o.Action = null; o.Slot = null; }   // bpy.data.actions.remove unlinks its users
            }
            foreach (var o in s.Objects) if (o.Type != "ARMATURE" && o.Action != null) { o.Action = null; o.Slot = null; Note(s, "an object's animation data cleared"); }
            if (!anyFrameSet) Note(s, "no frame set in stage 4 (the scene's current frame kept)");
            return true;
        }
    }

    /// <summary>scene.frame_set(f)'s depsgraph evaluation for the objects (the armature's pose: EvaluatePose): every
    /// non-armature object's active slot evaluated at f - the original's property written only where the value differs
    /// (animsys_write_orig_anim_rna) -, its local matrix and its world (its parent's world, the parent inverse, the local). False, with the
    /// job left to Blender, for a shape this does not model (a bone parent, an evaluated copy left stale).</summary>
    static bool EvaluateObjects(BlenderRigAnim.Stage1 s, int f)
    {
        bool any = false;
        foreach (var o in s.Objects)
        {
            if (o.Type == "ARMATURE" || o.Action == null) continue;
            var act = s.Actions.FirstOrDefault(x => x.Name == o.Action);
            var slot = act?.Slots.FirstOrDefault(sl => sl.Identifier == o.Slot);
            if (slot == null) continue;
            if (o.ParentBone != null || o.EvalStale) { s.Fallback = "stage 4: the evaluation of an animated object under a bone or with a stale copy is not modelled yet"; return false; }
            var props = BlenderRigAnim.CloneProps(o.Props); var stored = BlenderRigAnim.CloneProps(o.Props);
            foreach (var fc in slot.FCurves)
            {
                if (fc.Keys.Count == 0 || fc.Bone != null) continue;
                float v = BlenderRigAnim.EvaluateCurve(fc.Keys, f);
                int ci = BlenderRigAnim.ChannelIndex(fc.Prop);
                props[ci][fc.Index] = v; if (stored[ci][fc.Index] != v) stored[ci][fc.Index] = v;
                any = true;
            }
            o.Props = stored; o.Local = VehicleProbe.ObjectMatrix(props[0], props[1], props[2]);
        }
        var memo = new Dictionary<BlenderRigAnim.SceneObject, float[]>();
        float[] Eval(BlenderRigAnim.SceneObject o)
        {
            if (memo.TryGetValue(o, out var w)) return w;
            if (o.Parent == null) w = o.Local;
            else { var pm = Eval(o.Parent); if (o.ParentInverse != null) pm = VehicleProbe.MulM4(pm, o.ParentInverse); w = VehicleProbe.MulM4(pm, o.Local); }
            memo[o] = w; return w;
        }
        foreach (var o in s.Objects) { o.World = Eval(o); o.Dirty = false; }
        if (any) Note(s, "an animated object evaluated by frame_set");
        return true;
    }

    /// <summary>BKE_pose_where_is for the vehicle armature: each bone's channel matrix from its location, rotation (the Euler's
    /// eulO_to_mat3 for an XYZ bone, the quaternion's otherwise) and scale, composed under its parent as VehicleProbe.PoseMatrices does.</summary>
    static Dictionary<int, float[]> VehiclePoseMats(BlenderRigAnim.ArmatureData ad)
    {
        var arm = ad.Rest; var pose = new Dictionary<int, float[]>();
        foreach (int b in arm.Bones)
        {
            var p = ad.PoseProps[b];
            var chan = ad.RotMode.TryGetValue(b, out var rm) && rm == "XYZ"
                ? BlenderChannelExport.PchanToMat4(p[0], BlenderChannelExport.EulXyzToMat3(ad.PoseEuler.TryGetValue(b, out var e) ? e : new float[3]), p[2])
                : VehicleProbe.ObjectMatrix(p[0], p[1], p[2], true);
            int parent = arm.Parent[b];
            var rotscale = parent >= 0 ? VehicleProbe.MulM4(pose[parent], arm.OffsBone[b]) : arm.ArmMat[b];
            var outm = VehicleProbe.MulM4(rotscale, chan);
            float x = chan[12], y = chan[13], z = chan[14];
            for (int k = 0; k < 3; k++)
                outm[12 + k] = (float)((float)((float)((float)(x * rotscale[k]) + (float)(y * rotscale[4 + k])) + (float)(z * rotscale[8 + k])) + rotscale[12 + k]);
            for (int k = 0; k < 12; k++) if (k % 4 != 3) outm[k] = (float)(outm[k] * 1f);
            pose[b] = outm;
        }
        return pose;
    }

    /// <summary>The evaluated mesh's bound_box corners in the world: the Armature modifier's linear deform (BKE_armature_deform_coords:
    /// each weighted bone's pose_mat times the inverse of its arm_mat, the vertex in the armature's space and back, the weighted sum over
    /// the contribution), the positions' min and max, the eight corners through matrix_world.</summary>
    static List<float[]> DeformedCorners(BlenderRigAnim.SceneObject mo, BlenderRigAnim.SceneObject armO, BlenderRigAnim.ArmatureData ad, Dictionary<int, float[]> poseMats, RigState st)
    {
        var d = mo.Mesh;
        var armatureToTarget = VehicleProbe.MulM4(BlenderEigen.InvertM4(mo.World), armO.World);
        var targetToArmature = BlenderEigen.InvertM4(armatureToTarget);
        var chan = new Dictionary<int, float[]>(); var groupBone = new int[d.Groups.Count];
        for (int g = 0; g < d.Groups.Count; g++)
        {
            int b = st.BoneId.TryGetValue(d.Groups[g], out var id) ? id : -1; groupBone[g] = b;
            if (b >= 0 && !chan.ContainsKey(b)) chan[b] = VehicleProbe.MulM4(poseMats[b], BlenderEigen.InvertM4(ad.Rest.ArmMat[b]));
        }
        var mn = new[] { float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity }; var mx = new[] { float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity };
        for (int v = 0; v < d.Vertices; v++)
        {
            var co = BlenderRigAnim.TransformPoint(targetToArmature, new[] { d.Positions[3 * v], d.Positions[3 * v + 1], d.Positions[3 * v + 2] });
            float contrib = 0f; var delta = new float[3];
            if (d.DefNr != null && d.DefNr[v] != null)
                for (int i = 0; i < d.DefNr[v].Count; i++)
                {
                    int g = d.DefNr[v][i]; if (g < 0 || g >= groupBone.Length || groupBone[g] < 0) continue;
                    float w = d.DefWeight[v][i];
                    if (w != 0f)
                    {
                        var tp = BlenderRigAnim.TransformPoint(chan[groupBone[g]], co);
                        for (int k = 0; k < 3; k++) delta[k] = (float)(delta[k] + (float)(w * (float)(tp[k] - co[k])));
                    }
                    contrib = (float)(contrib + w);
                }
            if (contrib > 0.0001f) { float sf = (float)(1.0f / contrib); for (int k = 0; k < 3; k++) co[k] = (float)(co[k] + (float)(delta[k] * sf)); }
            co = BlenderRigAnim.TransformPoint(armatureToTarget, co);
            for (int k = 0; k < 3; k++) { if (co[k] < mn[k]) mn[k] = co[k]; if (co[k] > mx[k]) mx[k] = co[k]; }
        }
        var it = VehicleProbe.ToRowMajor(mo.World); var r = new List<float[]>(8);
        for (int c = 0; c < 8; c++)
        {
            float x = (c & 4) == 0 ? mn[0] : mx[0], y = (c & 2) == 0 ? mn[1] : mx[1], z = (c & 1) == 0 ? mn[2] : mx[2];
            r.Add(new[] { MulPointRow(it, 0, x, y, z), MulPointRow(it, 1, x, y, z), MulPointRow(it, 2, x, y, z) });
        }
        return r;
    }

    /// <summary>_hull_length_axis: the hull's LENGTH axis (0 = X, 1 = Y) and why - the Lab's 'Hull length axis' dial when it forces
    /// one, else the longer horizontal extent of the meshes' world boxes (centre, size), gathered into float32 vectors as the script
    /// does; X on a tie and with no box. One rule for the wave rock's roll axis (stage 4, every mesh) and the oars' banks (stage 3,
    /// the meshes that are not oars).</summary>
    internal static int HullLengthAxis(string forced, IEnumerable<(float[] c, float[] size)> boxes, out string why)
    {
        if (forced == "X" || forced == "Y") { why = "forced " + forced; return forced == "X" ? 0 : 1; }
        var rmn = new[] { 1e18f, 1e18f, 1e18f }; var rmx = new[] { -1e18f, -1e18f, -1e18f };
        foreach (var (rc, rs) in boxes)
            for (int k = 0; k < 3; k++)
            {
                double lo = rc[k] - rs[k] / 2.0, hi = rc[k] + rs[k] / 2.0;
                if (lo < rmn[k]) rmn[k] = (float)lo;   // min(_rmn[k], ...) into the float32 Vector
                if (hi > rmx[k]) rmx[k] = (float)hi;
            }
        var span = Sub(rmx, rmn);
        int i = span[0] >= span[1] ? 0 : 1;
        double hiS = span[1] > span[0] ? span[1] : span[0], loS = span[1] < span[0] ? span[1] : span[0];
        why = "auto (" + "XYZ"[i] + " longer: " + BlenderRigAnim.PyFixed(hiS, 2) + " vs " + BlenderRigAnim.PyFixed(loS, 2) + ")";
        return i;
    }

    /// <summary>_tread_runs_along_y: a LIVE tread must run along X - the tread rig reads x as the way the band travels and y as
    /// its side, everywhere (2026-12-26, the Sd.Kfz. 251/22, a half-track whose hull imports along Y: the path went round the
    /// band's own cross-section and the links fanned out under the hull). True = the part's world box (size) is longer along Y
    /// than along X and no shorter than it is high (a band on end is another fault, not named here), unless the tread's wheels
    /// are spread wider along X than along Y AND the part is as long along X as they are spread: both tracks of a short, wide
    /// hull in one part still run along X. A band of one side along Y is narrower than its hull's gauge, so two sprockets on
    /// one axle do not clear it; no wheel, or one, has no spread and leaves it to the box. Stage 3 refuses such a tread by name.</summary>
    internal static bool TreadRunsAlongY(float sizeX, float sizeY, float sizeZ, IReadOnlyList<float[]> wheelCentres)
    {
        if (!(sizeY > sizeX && sizeY >= sizeZ)) return false;
        if (wheelCentres.Count == 0) return true;
        float x0 = wheelCentres[0][0], x1 = x0, y0 = wheelCentres[0][1], y1 = y0;
        foreach (var c in wheelCentres)
        {
            if (c[0] < x0) x0 = c[0]; if (c[0] > x1) x1 = c[0];
            if (c[1] < y0) y0 = c[1]; if (c[1] > y1) y1 = c[1];
        }
        double spreadX = (double)x1 - x0, spreadY = (double)y1 - y0;   // as Python takes them: doubles of the float32 centres
        return !(spreadX > spreadY && sizeX >= spreadX);
    }

    /// <summary>The Vehicle Lab's reading of TreadRunsAlongY BEFORE a Generate, from the part list's boxes (centre and size, in
    /// the model file's axes) turned by the Orientation dial the way the script turns the model (Rotation X @ Y @ Z, degrees):
    /// the name of the first track whose turned box runs along Y, or null. A reading BEFORE the rig, not the rig's: the wheels
    /// here are the box centres of the parts marked Wheel, where the rig asks its wheel clusters (a group's anchor; a rotor's hub
    /// is a cluster too), and under a turn that is no quarter turn the box of a turned box is larger than the turned mesh's own.
    /// The boxes are exact for quarter turns, and with every part its own wheel the wheels are the rig's. The refusal at Generate
    /// (stage 3, on the meshes) decides.</summary>
    internal static string TrackAlongYInLab(IReadOnlyList<(string name, float[] size)> tracks, IReadOnlyList<float[]> wheelCentres,
                                            float rotX, float rotY, float rotZ)
    {
        var r = LabTurn(rotX, rotY, rotZ);
        var turned = new List<float[]>(wheelCentres.Count);
        foreach (var c in wheelCentres)
            turned.Add(new[] { (float)(r[0] * c[0] + r[1] * c[1] + r[2] * c[2]), (float)(r[3] * c[0] + r[4] * c[1] + r[5] * c[2]), 0f });
        foreach (var (name, size) in tracks)
        {
            var t = LabTurnedSize(r, size);
            if (TreadRunsAlongY(t[0], t[1], t[2], turned)) return name;
        }
        return null;
    }

    /// <summary>The Orientation dial as a matrix, rows of Rx @ Ry @ Rz (degrees): the yaw is applied first, as vehicle_rig.py's
    /// _orient does.</summary>
    static double[] LabTurn(float rotX, float rotY, float rotZ)
    {
        double rx = rotX * (Math.PI / 180.0), ry = rotY * (Math.PI / 180.0), rz = rotZ * (Math.PI / 180.0);
        double cx = Math.Cos(rx), sx = Math.Sin(rx), cy = Math.Cos(ry), sy = Math.Sin(ry), cz = Math.Cos(rz), sz = Math.Sin(rz);
        return new[]
        {
            cy * cz, -cy * sz, sy,
            cx * sz + sx * sy * cz, cx * cz - sx * sy * sz, -sx * cy,
            sx * sz - cx * sy * cz, sx * cz + cx * sy * sz, cx * cy,
        };
    }

    /// <summary>The extents of a box of `size` after the turn `r`: the box of the turned box (exact for quarter turns).</summary>
    static float[] LabTurnedSize(double[] r, float[] size) => new[]
    {
        (float)(Math.Abs(r[0]) * size[0] + Math.Abs(r[1]) * size[1] + Math.Abs(r[2]) * size[2]),
        (float)(Math.Abs(r[3]) * size[0] + Math.Abs(r[4]) * size[1] + Math.Abs(r[5]) * size[2]),
        (float)(Math.Abs(r[6]) * size[0] + Math.Abs(r[7]) * size[1] + Math.Abs(r[8]) * size[2]),
    };

    /// <summary>Whether adding 90 degrees to Yaw Z clears the along-Y check without newly standing a track on end.
    /// Both poses must map each file axis to a rig axis so the probed boxes give the rotated mesh bounds.
    /// Wheel centres can clear a wide track only when the caller can use one rig wheel per marked part.</summary>
    internal static bool QuarterYawCuresInLab(IReadOnlyList<(string name, float[] size)> tracks, IReadOnlyList<float[]> wheelCentres,
                                              float rotX, float rotY, float rotZ, out float yaw, bool useWheelCentres = false)
    {
        yaw = rotZ + 90f + 180f;
        yaw -= 360f * (float)Math.Floor(yaw / 360f);
        yaw -= 180f;
        double[] now = LabTurn(rotX, rotY, rotZ), then = LabTurn(rotX, rotY, yaw);
        if (!LabAxesAligned(now) || !LabAxesAligned(then)) return false;
        if (TrackAlongYInLab(tracks, useWheelCentres ? wheelCentres : Array.Empty<float[]>(), rotX, rotY, yaw) != null) return false;
        foreach (var (_, size) in tracks)
            if (OnEnd(LabTurnedSize(then, size)) && !OnEnd(LabTurnedSize(now, size))) return false;
        return true;
    }

    // For a rotation, entries of 0 or ±1 mean every row and column has exactly one nonzero entry.
    static bool LabAxesAligned(double[] turn) => turn.All(v => Math.Abs(v) < 1e-12 || Math.Abs(v) > 1.0 - 1e-12);

    static bool OnEnd(float[] t) => t[2] > t[0] && t[2] > t[1];

    /// <summary>Python's round() of a float to an int: half to even.</summary>
    static double PyRound(double x) => Math.Round(x, MidpointRounding.ToEven);

    /// <summary>A rigid-link belt's advance per spin cycle as the clip keys it. Every link must be back at its own place on the
    /// last frame, so the belt runs a WHOLE number of circuits over the clip: the number nearest the pace that was asked, one at
    /// least and one per spin cycle at most. One circuit is the clip of a tread alone (the clip is then as long as its circuit);
    /// more when something else made the clip longer - a wave rock of 120 frames over a 45-frame circuit ran the belt at 38 % of
    /// the wheels' pace (review, 2026-12-08) - or when a second, longer track did.</summary>
    internal static double LinkAdvance(TreadJob job, int spinRepeats, out int circuits)
    {
        int R = Math.Max(1, spinRepeats);
        double cx = R * job.Pace / PyMax2(1e-9, job.L);
        circuits = cx >= R ? R : (cx > 1.0 ? (int)PyRound(cx) : 1);
        return circuits == 1 ? job.L / R : job.L * circuits / R;
    }

    /// <summary>'%+.0f': the sign always shown.</summary>
    static string PySigned(string fixedText) => fixedText.StartsWith("-", StringComparison.Ordinal) ? fixedText : "+" + fixedText;

    /// <summary>_wheel_symmetry: the spoke count of the wheel bone's joined mesh (Mesh_<bone>, by name - bpy.data.objects; the model's
    /// objects are all of them) from the
    /// angular autocorrelation of its rim vertices about the bone's axle: every max(1, n // 1500)-th vertex in the plane across the
    /// axle (math.hypot, math.atan2), those beyond 0.45 of the largest radius; for n = 2..24 the mean resultant of cos/sin(n theta)
    /// (sum(): compensated); 0 below 24 rim vertices or a best score under 0.4, else the smallest n scoring 0.8 of the best.</summary>
    static int WheelSymmetry(BlenderRigAnim.Stage1 s, RigState st, string bname)
    {
        var o2 = s.Objects.FirstOrDefault(o => o.Name == "Mesh_" + bname);
        if (o2 == null || o2.Type != "MESH" || o2.Mesh == null || o2.Mesh.Vertices == 0) return 0;
        var ad = s.Armature; int b = st.BoneId[bname];
        var ml = ad.Rest.MatrixLocal[b];   // row-major item layout
        var am = VehicleProbe.ToRowMajor(st.Arm.World);
        var w = MulMat4Row(am, ml);        // arm.matrix_world @ bone.matrix_local
        var ctr = new[] { w[3], w[7], w[11] };
        var ax = Normalized(new[] { MulM3Row(w, 0, 0f, 1f, 0f), MulM3Row(w, 1, 0f, 1f, 0f), MulM3Row(w, 2, 0f, 1f, 0f) });
        var u = Cross(ax, new[] { 0f, 0f, 1f });
        if (VecLength(u) < 1e-3) u = Cross(ax, new[] { 1f, 0f, 0f });
        u = Normalized(u);
        var w2 = Cross(ax, u);
        var d = o2.Mesh; int n = d.Vertices, stp = Math.Max(1, n / 1500);
        var it = VehicleProbe.ToRowMajor(o2.World);
        double rmax = 0.0; var tmp = new List<(double t, double r)>();
        for (int i = 0; i < n; i += stp)
        {
            float px = d.Positions[3 * i], py = d.Positions[3 * i + 1], pz = d.Positions[3 * i + 2];
            var wp = new[] { MulPointRow(it, 0, px, py, pz), MulPointRow(it, 1, px, py, pz), MulPointRow(it, 2, px, py, pz) };
            var rel = Sub(wp, ctr);
            double xr = Dot(rel, u), yr = Dot(rel, w2), rr = PyHypot(xr, yr);
            if (rr > rmax) rmax = rr;
            tmp.Add((PyAtan2(yr, xr), rr));
        }
        var pts = tmp.Where(x => x.r > 0.45 * rmax).Select(x => x.t).ToList();
        if (pts.Count < 24) return 0;
        double bestR = 0.0; var scores = new List<(int n, double R)>();
        for (int k = 2; k < 25; k++)
        {
            double sr = PySum(pts.Select(t => BlenderTrig.Cos(k * t))), si = PySum(pts.Select(t => BlenderTrig.Sin(k * t)));
            double R = PyHypot(sr, si) / pts.Count;
            scores.Add((k, R));
            if (R > bestR) bestR = R;
        }
        if (bestR < 0.4) return 0;
        foreach (var (k, R) in scores) if (R >= 0.8 * bestR) return k;
        return 0;
    }

    /// <summary>mathutils Matrix(4x4) @ Matrix(4x4), row-major items: per entry the float32 products summed in double, rounded once.</summary>
    static float[] MulMat4Row(float[] A, float[] B)
    {
        var r = new float[16];
        for (int row = 0; row < 4; row++)
            for (int col = 0; col < 4; col++)
            {
                double dot = 0.0;
                for (int k = 0; k < 4; k++) dot += (double)(float)(A[row * 4 + k] * B[k * 4 + col]);
                r[row * 4 + col] = (float)dot;
            }
        return r;
    }

    /// <summary>One row of Matrix.to_3x3() @ Vector: the float32 products summed in double.</summary>
    static float MulM3Row(float[] m, int row, float x, float y, float z)
    {
        double d = 0.0; d += (double)(float)(m[row * 4] * x); d += (double)(float)(m[row * 4 + 1] * y); d += (double)(float)(m[row * 4 + 2] * z);
        return (float)d;
    }

    /// <summary>CPython's math.atan2 (m_atan2): NaN in, NaN out; the infinities and the zeros by C99 Annex F; else the C runtime's.</summary>
    static double PyAtan2(double y, double x)
    {
        if (double.IsNaN(x) || double.IsNaN(y)) return BitConverter.Int64BitsToDouble(0x7ff8000000000000L);
        if (double.IsInfinity(y))
        {
            if (double.IsInfinity(x)) return CopySign(x > 0 ? 0.25 * Math.PI : 0.75 * Math.PI, y);
            return CopySign(0.5 * Math.PI, y);
        }
        if (double.IsInfinity(x) || y == 0.0)
        {
            if (CopySign(1.0, x) == 1.0) return CopySign(0.0, y);
            return CopySign(Math.PI, y);
        }
        return BlenderTrig.Atan2(y, x);
    }

    static double CopySign(double v, double s) => (BitConverter.DoubleToInt64Bits(s) < 0) == (BitConverter.DoubleToInt64Bits(v) < 0) ? v : -v;
}
