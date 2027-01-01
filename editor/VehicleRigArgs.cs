// VehicleRigArgs.cs - the Vehicle Lab's rig command line, built in ONE place (step (a) of the vehicle_rig port, 2026-10-14;
// docs/Review-Backlog.md item (5)). VehicleLabWindow.Vehicleize fills VehicleRigArgs from its fields and hands Blender
// RigArgLine's text; tools/vehiclerig-drill/VehicleRigJobs.cs fills it from a saved recipe's JSON (RigArgsFromRecipe, the
// window's load normalisations repeated here) and writes the drill's jobs from RigArgv's tokens - so the drill runs
// vehicle_rig.py on exactly the arguments a Generate runs it on. The Lab's gate rows hold the two fillings to the same
// line on every saved recipe (VehicleLabWindow.GenerateHeadless), the unit tests hold the template to the script's
// argv table (argv[1..75] positional, then the tagged merge2= bright= flagfold= defaultreduce= shroudreduce= gunreduce=
// windowreduce= railingreduce= chainreduce= deckreduce= secondariesreduce= caterpillarreduce= twosided= secwheels= banners= treadmode= treadlinks= treadpace= wheelcentre= wheelgroup= saildouble= rudderdouble= bannerhide= rollback= parttx= arguments, each quoted as one token).
// twosided= names its OWN file (VehicleRigArgs.twoSidedFile): the Two-sided role's parts and those of every group whose box is checked.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;

/// <summary>Every value the rig command line is made of, as the window holds it after a recipe load.</summary>
public sealed class VehicleRigArgs
{
    public bool fast;                                   // rigfast (the source-skeleton fast path) or rig
    public string srcFile = "", outGlb = "", previewFbx = "";
    public int frames = 15, axisChoice, minVerts = 1; public float degrees = -360f;
    public int treadAdvCells = 3; public float treadCellsPerLink = 4f; public bool tracksStatic, spinEnabled = true;
    /// <summary>The tread's kind: 0 = the hybrid conveyor (link bones on the wraps, shuttles on the straights, a short loop),
    /// 1 = rigid links (every link a copy of one template link on its own bone, a full circuit - the T-62's shape).
    /// Reaches the script as the tagged argument <c>treadmode=links</c>, only when the tracks run at all.</summary>
    public int treadMode;
    /// <summary>Rigid links only: the belt runs at the rim speed of the tread's own front or rear wheel (the larger) at the
    /// dialed Spin degrees, where the speed dial counts quarter molded links per spin cycle. Reaches the script as the
    /// tagged argument <c>treadpace=wheels</c>, only beside <c>treadmode=links</c>; absent (every recipe before
    /// 2026-12-07) the dial sets the pace.</summary>
    public bool treadFollowWheels;
    /// <summary>Rigid links only: each track is cut into this many links, whatever the band measures (0 = the measured
    /// link, every recipe before 2026-12-25). For a band whose links are only painted on - nothing to measure, so Rigid
    /// links left it on the carriers -, a model that is not in metres (the pitch search reads 0.04 to 0.5 units), or a
    /// measured count that is off by one. Reaches the script as the tagged argument <c>treadlinks=n</c>, only beside
    /// <c>treadmode=links</c>; 0, or 4 to 126 (<see cref="VehicleLabRules.TreadLinkCount"/>), and the bone wall still caps it.</summary>
    public int treadLinkCount;
    /// <summary>Where a wheel bone sits across its axle: 0 = the anchor part's box centre (every recipe before 2026-11-23),
    /// 1 = the cluster's surface centroid - a screw or propeller with an odd number of blades, whose box is not centred on
    /// its shaft. Reaches the script as the tagged argument <c>wheelcentre=area</c>; absent at 0 and on the source-skeleton
    /// fast path, where the source's own bones are the pivots.</summary>
    public int wheelCentre;
    /// <summary>How the parts marked Wheel become wheels: 0 = grouped by distance (a part joins the first hub whose anchor
    /// centre lies within 3/4 of the anchor's largest extent - a wheel in shards; every recipe before 2026-12-14), 1 = every
    /// part its own wheel on its own bone - parts that are whole wheels already and stand closer together than they are
    /// long, such as an axle fused with both its wheels. Reaches the script as the tagged argument <c>wheelgroup=part</c>;
    /// absent at 0 and on the source-skeleton fast path, where the source's own bones are the wheels.</summary>
    public int wheelGroup;
    /// <summary>THE SAIL AND RUDDER ROWS' 2-SIDED BOX, UNTICKED (2026-12-18, user: "sometimes the sails are already double
    /// sided so there should be an ability to untick the double sided checkbox so it won't get an extra layer wasting quads
    /// and vertices"). The Sail and the Rudder role double EVERY face at export; true here = that role's parts ship as
    /// authored instead, also under the Double-sided switch. Everything else the role does stays (the Sail bone, the Furl
    /// stance, the fold; a rudder's own mesh). Reach the script as the tagged arguments <c>saildouble=off</c> and
    /// <c>rudderdouble=off</c>; absent at false (every recipe before, whose rows showed the box ticked and greyed) and on
    /// the source-skeleton fast path, which doubles nothing. The fields name the UNTICKED state so an absent recipe key
    /// is the doubling every earlier recipe got.</summary>
    public bool sailSingleSided, rudderSingleSided;

    /// <summary>Does this Generate keep a Sail or Rudder part single-sided (a row's 2-sided box unticked, a part of that
    /// role marked, not the fast path)? `weld`: and that role's reduce dial welds, which can take away a face lying on
    /// another (the weld warning). The Vehicle Lab asks before a Blender run, whose script must know saildouble= /
    /// rudderdouble= (VehicleLabRules.RoleSingleSidedScriptRefusal): an older one would double the parts all the same.
    /// `roles`: the role (RoleOfNamesFile's number) of every part of the Generate.</summary>
    public static bool RoleSingleSidedAsked(VehicleRigArgs a, IEnumerable<int> roles, out bool weld)
    {
        weld = false;
        if (a.fast || (!a.sailSingleSided && !a.rudderSingleSided)) return false;
        var marked = new HashSet<int>(roles);
        bool sail = a.sailSingleSided && marked.Contains(VehicleRigArgLine.RoleOfNamesFile["sails"]);
        bool rudder = a.rudderSingleSided && marked.Contains(VehicleRigArgLine.RoleOfNamesFile["rudders"]);
        weld = (sail && VehicleLabRules.ReduceDialActive(false, a.sailReducePct)) || (rudder && VehicleLabRules.ReduceDialActive(false, a.rudderReducePct));
        return sail || rudder;
    }
    public bool waveEnabled; public float rockDegrees; public int rockFrames = 120, rockAxisChoice; public float rockHeading, rockPitchDeg = 2.4f;
    public int rockPitchCycles = 1, rockRollCycles = 1; public float rockPitchPhase = 90f;
    public float modelRotX, modelRotY, modelRotZ;
    public int tailAxisChoice; public float tailYawAdj, tailPitchAdj;
    public float trailSpreadDeg = 35f; public int trailFrames = 12;
    public float gunPivot = 0.5f, gunDeployElev; public float recoilDist; public int recoilFrames = 16, recoilLead;
    public bool doubleSided, fixInsideOut;
    /// <summary>The file naming every two-sided part - the parts of the Two-sided role and the parts of every group whose
    /// Two-sided box is checked (VehicleRigArgLine.TwoSidedNames) -, sent as the tagged argument <c>twosided=@file</c>.
    /// Null when no part is two-sided: the tag is absent, so such a recipe keeps its argument line. Not the role's own
    /// names file (namesFiles["twosided"]): that one is read back as "the role of this part" and lists the role alone.</summary>
    public string twoSidedFile;
    /// <summary>Default targets that look like possible bone-shape placeholders by name. Their geometry still
    /// decides whether the rig keeps them, as it would without the group checkbox.</summary>
    public string twoSidedUnmarkedFile;
    /// <summary>A part is marked Chain: the chainreduce= tag (its names file and the dial) is sent only then, so a recipe
    /// without the role keeps its argument line.</summary>
    public bool chainMarked;
    /// <summary>A part is marked Deck: the deckreduce= tag (its names file and the dial) is sent only then, so a recipe
    /// without the role keeps its argument line.</summary>
    public bool deckMarked;
    /// <summary>A part is marked Secondaries: the secondariesreduce= tag (its names file and the dial) is sent only then, so a
    /// recipe without the role keeps its argument line.</summary>
    public bool secondariesMarked;
    /// <summary>A part is marked Secondary wheel (2026-12-06): the secwheels= tag (its names file) is sent only then, so a recipe
    /// without the role keeps its argument line. The script spins those parts as wheels and keeps them out of every tread.</summary>
    public bool secWheelsMarked;
    /// <summary>A part is marked Banner (2026-12-15): the banners= tag (its names file) is sent only then, so a recipe
    /// without the role keeps its argument line. The script treats those parts as flags and puts them on the Banner bone.</summary>
    public bool bannersMarked;
    /// <summary>THE DEPLOY SECTION'S "HIDE BANNERS WHILE MOVING" BOX (2026-12-26, user: "a checkbox (in the Vehicle Lab Deploy
    /// section) that will explicitly hide the banner while moving, meaning by default it will always show at the same
    /// location"). False - the default, and every recipe saved before, whose banners were struck with the flags until
    /// then - = the Banner bone hangs from the body bone and no clip keys it: a banner is always shown where the model has
    /// it, and takes no part in the Flag bone's box, hinge, strike or fold. True = the Banner bone is a child of the Flag
    /// bone, as it always was before: struck below the keel while moving, or folded with the flags in Fold mode. Reaches
    /// the script as the tagged argument <c>bannerhide=on</c>, only beside a marked Banner part and never on the
    /// source-skeleton fast path, which builds no Banner bone.</summary>
    public bool bannerHide;
    /// <summary>THE "TEXTURE" BOXES of Vertices control (2027-01-01, user, on the Iowa: a "detailed texture on a
    /// surface that gets reduced tends to get distorted quite ugly"). A group named here cuts with HAF's own collapse
    /// (TextureReduce), which weighs how far the texture slides beside the shape and carries the file's shading; the others, and
    /// every recipe before, with Blender's. Per group because its cost is (the hard edges it keeps need vertices, and the game
    /// pairs fewer triangles over them): on the Iowa Body, Deck and Detail give nearly all of the gain for a sixth of the
    /// quads, Secondaries three quarters of the quads for none. The names of KeepTextureGroups in that order, by commas; empty =
    /// none. Reaches Generate as the tagged argument <c>reducetexture=bodies,deck</c>, never on the source-skeleton fast path,
    /// which reduces nothing. The C# Generate only: the Blender script says in a warning that it cuts with its own.</summary>
    public string keepTexture = "";
    /// <summary>The Gun section's "Roll back (fraction of tube)" and "Roll-back frames" (2026-12-28): when the gun fires, the
    /// whole carriage rolls back by that fraction of the tube's length and forward again to where it stood, over that many
    /// frames of the Recoil clip, the wheels on the ground turning by the distance. 0 (every recipe before) = no roll-back:
    /// no RootRoll arm, no RootRollBody bone, no key. Reaches the script as the tagged argument
    /// <c>rollback=&lt;permille&gt;|&lt;frames&gt;</c> (<see cref="VehicleLabRules.RollBackPermille"/>,
    /// <see cref="VehicleLabRules.RollFrames"/>), only while the fraction rounds to a permille above 0 and never on the
    /// source-skeleton fast path, which builds no bone.</summary>
    public float rollBack; public int rollFrames = VehicleLabRules.RollFramesDefault;
    public float oarSweepDeg = 24f, oarDipDeg = 18f; public int oarFrames = 24; public float oarBladeRollDeg, oarLiftDeg, oarRakeDeg, oarPivotPct = 30f, oarLengthPct = 100f;
    public float riggingReducePct = 75f, structureReducePct = 50f, bodyReducePct, oarReducePct, sailReducePct, rudderReducePct, wheelReducePct, flipReducePct, preserveReducePct, detailReducePct, shroudReducePct, gunReducePct, turretReducePct, windowReducePct, railingReducePct, chainReducePct, deckReducePct, secondariesReducePct, defaultReducePct;
    /// <summary>The Caterpillar parts' reduce dial (2026-12-24), 0..95: sent as <c>caterpillarreduce=&lt;percent&gt;</c> only when it acts (above 0.5), so
    /// every recipe without it keeps its argument line. The script cuts static tracks as a weld tier and, on rigid links, the
    /// one template link every link is a copy of; on the conveyor it says the dial is not applied.</summary>
    public float caterpillarReducePct;
    public bool sailFoldIdle; public int sailFoldFrames = 12; public float sailFoldAngleDeg = 270f; public bool sailFoldReverse; public float sailFoldSag;
    public bool flagFoldOn; public float flagFoldDeg; public int flagFoldFrames = 12;
    public string srcFile2 = ""; public float model2OffX, model2OffY, model2OffZ, model2RotX, model2RotY, model2RotZ, model2ScaleX = 1f, model2ScaleY = 1f, model2ScaleZ = 1f;
    public float model1Bright = 1f, model2Bright = 1f;
    /// <summary>The names files by role key: wheels, turrets, ignore, tracks, guns, rotors, tailrotors, trails, muzzles, cradles,
    /// oars, sails, rigging, structure, bodies, flags, rudders, preserve, flip, detail, default, shroud, window, railing, twosided, chain, deck, secondaries, secwheels, banners - the "@path"
    /// arguments. The window writes them under its preview folder, the jobs writer under the drill's work folder.</summary>
    public Dictionary<string, string> namesFiles = new Dictionary<string, string>(StringComparer.Ordinal);
    public string partTxFile;                           // the placement lines' file, or null when no part is placed
}

public static class VehicleRigArgLine
{
    public static readonly string[] AxisOptions = { "AUTO", "X", "Y", "Z" };
    public static readonly string[] NamesRoles = { "wheels", "turrets", "ignore", "tracks", "guns", "rotors", "tailrotors", "trails", "muzzles", "cradles", "oars", "sails", "rigging",
                                                   "structure", "bodies", "flags", "rudders", "preserve", "flip", "detail", "default", "shroud", "window", "railing", "twosided", "chain", "deck", "secondaries", "secwheels", "banners" };

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static string F1(float v) => v.ToString("0.#", Inv);
    static string F2(float v) => v.ToString("0.##", Inv);
    static string F3(float v) => v.ToString("0.###", Inv);
    static string Names(VehicleRigArgs a, string role) => "@" + (a.namesFiles.TryGetValue(role, out var p) ? p : throw new ArgumentException("no names file for the role '" + role + "'"));

    /// <summary>The argv tokens after `--`, in the script's order: [0] the mode, [1..75] the positional block, then the tagged
    /// arguments. `quoted` says which the window wraps in quotes on its command line (every path, "@file", the rotation and
    /// the tagged arguments; never a number or a word).</summary>
    public static List<(string value, bool quoted)> RigArgv(VehicleRigArgs a)
    {
        var t = new List<(string, bool)>();
        void U(string v) => t.Add((v, false));
        void Q(string v) => t.Add((v, true));
        U(a.fast ? "rigfast" : "rig"); Q(a.srcFile); Q(a.outGlb); Q(a.previewFbx); Q(Names(a, "wheels")); Q(Names(a, "turrets"));
        U(a.axisChoice == 0 ? "AUTO" : AxisOptions[a.axisChoice]); U(a.frames.ToString(Inv)); U(F1(a.spinEnabled ? a.degrees : 0f));
        Q(Names(a, "ignore")); Q(Names(a, "tracks")); Q(Names(a, "guns"));
        U(a.treadAdvCells.ToString(Inv)); U("1"); U("1"); U(F2(a.treadCellsPerLink)); U(VehicleLabRules.TreadsStatic(a.tracksStatic, a.spinEnabled) ? "1" : "0");
        U(F2(a.waveEnabled ? a.rockDegrees : 0f)); U(a.rockFrames.ToString(Inv)); U(a.rockAxisChoice == 1 ? "X" : a.rockAxisChoice == 2 ? "Y" : "AUTO");
        U(F2(a.rockHeading)); U(F2(a.waveEnabled ? a.rockPitchDeg : 0f)); U(a.rockPitchCycles.ToString(Inv));
        Q(F2(a.modelRotX) + "," + F2(a.modelRotY) + "," + F2(a.modelRotZ)); U(F2(a.rockPitchPhase)); U(a.rockRollCycles.ToString(Inv));
        Q(Names(a, "rotors")); Q(Names(a, "tailrotors")); U(a.tailAxisChoice == 0 ? "AUTO" : AxisOptions[a.tailAxisChoice]); U(F2(a.tailYawAdj)); U(F2(a.tailPitchAdj));
        Q(Names(a, "trails")); U(F2(a.trailSpreadDeg)); U(a.trailFrames.ToString(Inv)); U(F3(a.gunPivot)); U(F2(a.gunDeployElev));
        Q(Names(a, "muzzles")); Q(Names(a, "cradles")); U(F3(a.recoilDist)); U(a.recoilFrames.ToString(Inv)); U(a.recoilLead.ToString(Inv)); U(a.doubleSided ? "1" : "0");
        Q(Names(a, "oars")); U(F2(a.oarSweepDeg)); U(F2(a.oarDipDeg)); U(a.oarFrames.ToString(Inv)); U(a.fixInsideOut ? "1" : "0"); U(F2(a.oarBladeRollDeg));
        Q(Names(a, "sails")); Q(Names(a, "rigging")); U(F1(a.riggingReducePct)); Q(Names(a, "structure")); U(F1(a.structureReducePct)); Q(Names(a, "bodies")); U(F1(a.bodyReducePct));
        Q(Names(a, "flags")); U(F2(a.oarLiftDeg)); U(F2(a.oarRakeDeg)); U(F1(a.oarPivotPct)); U(F1(a.oarLengthPct));
        Q(Names(a, "rudders")); U(F1(a.oarReducePct)); U(F1(a.sailReducePct)); Q(Names(a, "preserve")); U(F1(a.rudderReducePct)); U(F1(a.wheelReducePct));
        Q(Names(a, "flip")); U(F1(a.flipReducePct)); U(F1(a.preserveReducePct)); Q(Names(a, "detail")); U(F1(a.detailReducePct));
        U(a.sailFoldIdle ? "1" : "0"); U(Math.Max(1, a.sailFoldFrames).ToString(Inv)); U(F1(a.sailFoldAngleDeg)); U(a.sailFoldReverse ? "1" : "0"); U(F2(a.sailFoldSag));
        // the tagged arguments, in the window's order; each absent on its own terms
        string merge2 = Merge2Text(a.srcFile2, a.model2OffX, a.model2OffY, a.model2OffZ, a.model2RotX, a.model2RotY, a.model2RotZ, a.model2ScaleX, a.model2ScaleY, a.model2ScaleZ);
        if (merge2 != null) Q("merge2=" + merge2);
        string bright = BrightText(a.srcFile2, a.model1Bright, a.model2Bright);
        if (bright != null) Q("bright=" + bright);
        if (a.flagFoldOn) Q("flagfold=" + F1(a.flagFoldDeg) + "|" + Math.Max(1, a.flagFoldFrames).ToString(Inv));
        if (a.defaultReducePct > 0f || a.defaultReducePct < 0f) Q("defaultreduce=" + Names(a, "default") + "|" + F1(a.defaultReducePct));
        Q("shroudreduce=" + Names(a, "shroud") + "|" + F1(a.shroudReducePct));
        if (a.gunReducePct > 0f || a.gunReducePct < 0f) Q("gunreduce=" + F1(a.gunReducePct));
        if (a.turretReducePct > 0f || a.turretReducePct < 0f) Q("turretreduce=" + F1(a.turretReducePct));
        Q("windowreduce=" + Names(a, "window") + "|" + F1(a.windowReducePct));
        Q("railingreduce=" + Names(a, "railing") + "|" + F1(a.railingReducePct));   // sent at every dial setting, like the two above: the names must reach the script's marked set
        if (a.chainMarked) Q("chainreduce=" + Names(a, "chain") + "|" + F1(a.chainReducePct));   // only when a part is marked, like twosided= (2026-11-25): every other recipe keeps its line
        if (a.deckMarked) Q("deckreduce=" + Names(a, "deck") + "|" + F1(a.deckReducePct));   // the same: only when a part is marked Deck (2026-11-27)
        if (a.secondariesMarked) Q("secondariesreduce=" + Names(a, "secondaries") + "|" + F1(a.secondariesReducePct));   // the same: only when a part is marked Secondaries (2026-12-03)
        // percent alone, like gunreduce= (the names travel at argv[10]). Sent only when the dial ACTS - above 0.5 as it is sent, one
        // decimal (VehicleLabRules.ReduceDialActive: reduce only, like a rope tier) -, so every recipe before 2026-12-24 keeps its line;
        // never on the fast path, which rebuilds no tread
        float caterpillarPct = VehicleLabRules.CaterpillarReducePercent(a.caterpillarReducePct);
        if (!a.fast && VehicleLabRules.ReduceDialActive(true, caterpillarPct)) Q("caterpillarreduce=" + F1(caterpillarPct));
        if (a.twoSidedFile != null) Q("twosided=@" + a.twoSidedFile);   // only when a part is two-sided, by its role or by its group's box: every other recipe keeps its line (2026-11-14; the groups 2026-12-03)
        if (a.twoSidedFile != null && a.twoSidedUnmarkedFile != null) Q("twosidedunmarked=@" + a.twoSidedUnmarkedFile);
        if (a.secWheelsMarked) Q("secwheels=" + Names(a, "secwheels"));   // only when a part is marked Secondary wheel (2026-12-06): every other recipe keeps its line
        if (a.bannersMarked) Q("banners=" + Names(a, "banners"));   // only when a part is marked Banner (2026-12-15): every other recipe keeps its line
        if (VehicleLabRules.RigidLinksRun(a.treadMode, a.tracksStatic, a.spinEnabled)) Q("treadmode=links");   // absent = the conveyor, as every recipe before 2026-11-10
        if (VehicleLabRules.TreadLinksSent(a.treadMode, a.treadLinkCount, a.tracksStatic, a.spinEnabled)) Q("treadlinks=" + VehicleLabRules.TreadLinkCount(a.treadLinkCount).ToString(Inv));   // absent = the measured link, as every recipe before 2026-12-25; rigid links only
        if (VehicleLabRules.TreadPaceSent(a.treadMode, a.treadFollowWheels, a.tracksStatic, a.spinEnabled)) Q("treadpace=wheels");   // absent = the speed dial, as every recipe before 2026-12-07; rigid links only
        if (a.wheelCentre == 1 && !a.fast) Q("wheelcentre=area");   // absent = the box centre, as every recipe before 2026-11-23; never on the fast path, which places no wheel bone
        if (a.wheelGroup == 1 && !a.fast) Q("wheelgroup=part");   // absent = grouped by distance, as every recipe before 2026-12-14; never on the fast path, which groups no wheel part
        if (a.sailSingleSided && !a.fast) Q("saildouble=off");   // absent = the Sail role doubles its canvas, as every recipe before 2026-12-18; never on the fast path, which doubles nothing
        if (a.rudderSingleSided && !a.fast) Q("rudderdouble=off");   // the same for the Rudder role
        if (a.bannerHide && a.bannersMarked && !a.fast) Q("bannerhide=on");   // absent = the banners always shown (2026-12-26); only beside a marked Banner part, never on the fast path, which builds no Banner bone
        if (!string.IsNullOrEmpty(a.keepTexture) && !a.fast) Q("reducetexture=" + a.keepTexture);   // absent = Blender's collapse, as every recipe before 2027-01-01
        int rollPermille = VehicleLabRules.RollBackPermille(a.rollBack);
        if (rollPermille > 0 && !a.fast) Q("rollback=" + rollPermille.ToString(Inv) + "|" + VehicleLabRules.RollFrames(a.rollFrames).ToString(Inv));   // absent = no roll-back, as every recipe before 2026-12-28; never on the fast path, which builds no bone
        if (a.partTxFile != null) Q("parttx=@" + a.partTxFile);
        return t;
    }

    /// <summary>The command line after the script: what the window hands Blender.</summary>
    public static string RigArgLine(VehicleRigArgs a) => string.Join(" ", RigArgv(a).Select(x => x.quoted ? "\"" + x.value + "\"" : x.value));

    /// <summary>The merge2= text, the characters both the probe and the rig parse (five decimals, the per-axis scale); null without a second model.</summary>
    public static string Merge2Text(string srcFile2, float ox, float oy, float oz, float rx, float ry, float rz, float sx, float sy, float sz)
    {
        if (string.IsNullOrWhiteSpace(srcFile2)) return null;
        string F(float v) => v.ToString("0.#####", Inv);
        return $"{srcFile2.Trim().Replace('\\', '/')}|{F(ox)},{F(oy)},{F(oz)}|{F(rx)},{F(ry)},{F(rz)}|{VehicleLabRules.Merge2ScaleField(sx, sy, sz)}";
    }

    /// <summary>The bright= text; null when both factors are 1 (an untouched recipe sends nothing).</summary>
    public static string BrightText(string srcFile2, float model1Bright, float model2Bright)
    {
        bool b1 = Math.Abs(model1Bright - 1f) > 0.005f;
        bool b2 = !string.IsNullOrWhiteSpace(srcFile2) && Math.Abs(model2Bright - 1f) > 0.005f;
        if (!b1 && !b2) return null;
        return F3(model1Bright) + "|" + F3(b2 ? model2Bright : 1f);
    }

    // ---- a saved recipe's JSON, read as the window loads it (JsonUtility: an absent key keeps the field initializer;
    //      then LoadRecipeFromPath's guards) ----

    public sealed class RecipePart { public string name = ""; public int role; public float offX, offY, offZ, scaleX = 1f, scaleY = 1f, scaleZ = 1f; }

    public sealed class Recipe
    {
        public VehicleRigArgs args = new VehicleRigArgs();
        public List<RecipePart> parts = new List<RecipePart>(), boneParts = new List<RecipePart>();
        public bool useSourceRig;
        /// <summary>The roles (the window's Role ints) whose group has its Two-sided box checked (TwoSidedGroups).</summary>
        public HashSet<int> twoSidedGroups = new HashSet<int>();
        public bool FastPath => useSourceRig && boneParts.Count > 0;
        public List<RecipePart> ActiveParts => FastPath ? boneParts : parts;
    }

    /// <summary>Body 0, Wheel 1, Turret 2, Ignore 3, Default 4, Edgecase 5, Caterpillar 6, Gun 7, Rotor 8, TailRotor 9, Trail 10, Muzzle 11,
    /// Cradle 12, Oar 13, Sail 14, Rigging 15, Structure 16, Flag 17, Rudder 18, Preserve 19, Flip 20, Detail 21, Shroud 22, Window 23, Railing 24,
    /// TwoSided 25, Chain 26, Deck 27, Secondaries 28, SecondaryWheel 29, Banner 30
    /// - the window's Role enum, whose ints the saved recipes hold.</summary>
    public static readonly Dictionary<string, int> RoleOfNamesFile = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        { "wheels", 1 }, { "turrets", 2 }, { "ignore", 3 }, { "tracks", 6 }, { "guns", 7 }, { "rotors", 8 }, { "tailrotors", 9 }, { "trails", 10 }, { "muzzles", 11 },
        { "cradles", 12 }, { "oars", 13 }, { "sails", 14 }, { "rigging", 15 }, { "structure", 16 }, { "bodies", 0 }, { "flags", 17 }, { "rudders", 18 },
        { "preserve", 19 }, { "flip", 20 }, { "detail", 21 }, { "default", 4 }, { "shroud", 22 }, { "window", 23 }, { "railing", 24 }, { "twosided", 25 }, { "chain", 26 }, { "deck", 27 }, { "secondaries", 28 }, { "secwheels", 29 }, { "banners", 30 },
    };

    /// <summary>TWO-SIDED AS A PROPERTY OF A GROUP (2026-12-03, user: "right now 2 sided is a separate group but I would like
    /// it to become a property per group which can be enabled with a checkbox after the reduce percentage"). The recipe key
    /// of each group's box and the role it stands for. A checked group's parts KEEP their role - its bone and its reduce
    /// dial - and are named in the twosided= file as well, so the rig doubles the faces whose back shows on them exactly as
    /// on a part of the Two-sided role (which stays, for the recipes that hold it and for one part on its own).
    /// Only groups the rig carries through that pass unchanged in everything else are here: their parts sit on the body
    /// bone, the Turret bone or the gun's bones and nothing later looks their mesh up by its bone's name. Gun joined them
    /// the same day (user: "the gun should definitely be able to be 2 sided, but only on the inside of the barrel which is
    /// visible from outside" - which is the pass's own rule: only a face whose back shows): the recoil's breech clearance
    /// read Mesh_Barrel alone and now counts the two-sided meshes on the Barrel bone with it (vehicle_rig.py
    /// _two_on_barrel, RigState.TwoOnBarrel). Left out on purpose: Wheel (the spoke snap reads Mesh_&lt;wheel bone&gt;),
    /// Rigging (on the Sail bone the canvas rule would double every face of it), Oar/Sail/Rudder (the role already decides
    /// both sides - Sail and Rudder have a box of ANOTHER kind since 2026-12-18, the role's own doubling of every face on
    /// or off: VehicleRigArgs.sailSingleSided), Flip and Preserve (the role is a promise about the winding).</summary>
    public static readonly (string key, int role)[] TwoSidedGroups =
    {
        ("defaultTwoSided", 4), ("shroudTwoSided", 22), ("railingTwoSided", 24), ("chainTwoSided", 26), ("turretTwoSided", 2),
        ("windowTwoSided", 23), ("structureTwoSided", 16), ("bodyTwoSided", 0), ("deckTwoSided", 27), ("detailTwoSided", 21),
        ("gunTwoSided", 7), ("secondariesTwoSided", 28),
    };

    /// <summary>The groups whose dial has a "texture" box, every one of them: the name of each tier's names file, and what the window
    /// calls it. In a rope tier (the four of RopeTextureGroups) a part with a texture is then welded
    /// first, where it is else cut as loose lines; one without is cut as ever.</summary>
    public static readonly (string key, string label)[] KeepTextureGroups =
    {
        ("default", "default"), ("rigging", "rigging"), ("shroud", "shroud"), ("railing", "railing"), ("chain", "chain"), ("turrets", "turret"), ("guns", "gun"), ("secondaries", "secondaries"), ("window", "window"), ("structure", "structure"), ("bodies", "body"), ("deck", "deck"),
        ("oars", "oar"), ("sails", "sail"), ("rudders", "rudder"), ("wheels", "wheel"), ("tracks", "caterpillar"), ("flip", "flip"), ("detail", "detail"), ("preserve", "preserve"),
    };
    static readonly string[] RopeTextureGroups = { "rigging", "shroud", "railing", "chain" };
    /// <summary>What the window's All button ticks: every group but the ropes, where the cut is a gain on some models and a loss on others.</summary>
    public static string AllKeepTexture => string.Join(",", KeepTextureGroups.Select(g => g.key).Except(RopeTextureGroups));
    /// <summary>A recipe's two keys as one list: the groups named, known names only, in the window's order. everyGroup is
    /// "reduceKeepTexture", the one box for the whole vehicle of the feature's first day (2027-01-01): the groups it reached,
    /// which are AllKeepTexture's, unless groups are named.</summary>
    public static string KeepTextureOf(string named, bool everyGroup = false)
    {
        var asked = new HashSet<string>((named ?? "").Split(',').Select(x => x.Trim()), StringComparer.Ordinal);
        string list = string.Join(",", KeepTextureGroups.Where(g => asked.Contains(g.key)).Select(g => g.key));
        return list.Length == 0 && everyGroup ? AllKeepTexture : list;
    }

    /// <summary>Is a part of this role two-sided? Its role is Two-sided, or its group's box is checked - the box counts on
    /// the mesh path only: the source-skeleton fast path exports the source geometry as it is, where the boxes are as
    /// inert as the reduce dials (a part MARKED Two-sided there is refused, VehicleLabRules.TwoSidedFastPathRefusal).</summary>
    public static bool IsTwoSided(int role, bool fastPath, ICollection<int> checkedGroups)
        => role == RoleOfNamesFile["twosided"] || (!fastPath && checkedGroups != null && checkedGroups.Contains(role));

    /// <summary>THE ROLES THAT ARE RIG WORK ON THEIR OWN (2026-12-12, user, on a ship with only its sails marked: "I cannot
    /// generate rig yet I have marked something as sail so it should become available"). The Lab's Generate gate asked for
    /// a spinner, an oar, wave rock, geometry work or a sail WITH the fold box, and refused a plain marked sail - whose
    /// mark alone makes the rig author the Sail bone, the doubled canvas and the Furl stance. Each role here is one the
    /// mesh path builds something for from the mark alone (vehicle_rig.py): Sail and Flag a bone and the Furl clip, Banner a bone
    /// and a mesh of its own (with the Flag bone and the Furl clip only under the Deploy section's "Hide banners while moving"), Rudder
    /// a doubled mesh, Trail a bone (and the Deploy clip at a spread above 0), Turret a bone, Gun / Muzzle / Cradle the one Gun bone.
    /// Caterpillar is NOT here: a tread without a wheel was not looked at. Mesh path only: the source-skeleton fast path
    /// spins the source's wheel bones and builds none of these.
    /// A RUDDER WHOSE 2-SIDED BOX IS UNTICKED (2026-12-18) is no rig work: the doubled mesh was all the mark built, and
    /// without it the part ships as the source has it (<paramref name="rudderDoubled"/> false). A Sail stays rig work
    /// with its box unticked: the Sail bone and the Furl stance do not depend on the doubling.</summary>
    public static readonly string[] RigWorkNamesFiles = { "sails", "flags", "banners", "rudders", "trails", "turrets", "guns", "muzzles", "cradles" };
    public static bool IsRigWorkAlone(int role, bool fastPath, bool rudderDoubled = true)
        => !fastPath && RigWorkNamesFiles.Any(n => RoleOfNamesFile[n] == role) && (rudderDoubled || role != RoleOfNamesFile["rudders"]);

    /// <summary>The names of every two-sided part among the active list, in the recipe's order - the twosided= file's lines.</summary>
    public static string[] TwoSidedNames(Recipe r) => r.ActiveParts.Where(p => IsTwoSided(p.role, r.FastPath, r.twoSidedGroups)).Select(p => p.name).ToArray();

    public static bool IsTwoSidedUnmarked(int role, string name)
        => role == RoleOfNamesFile["default"] && name != null &&
            (name.StartsWith("Icosphere", StringComparison.Ordinal) || name.StartsWith("B_Icosphere", StringComparison.Ordinal));

    public static string[] TwoSidedUnmarkedNames(Recipe r) => r.ActiveParts.Where(p =>
        IsTwoSided(p.role, r.FastPath, r.twoSidedGroups) && IsTwoSidedUnmarked(p.role, p.name)).Select(p => p.name).ToArray();

    public static bool IsPlaced(RecipePart p) => p.offX * p.offX + p.offY * p.offY + p.offZ * p.offZ > 1e-10f ||
        (p.scaleX - 1f) * (p.scaleX - 1f) + (p.scaleY - 1f) * (p.scaleY - 1f) + (p.scaleZ - 1f) * (p.scaleZ - 1f) > 1e-10f;

    static float Flt(JObject o, string key, float dflt) => o[key] is JValue v && v.Type != JTokenType.Null ? Convert.ToSingle(v.Value, Inv) : dflt;
    static int Int(JObject o, string key, int dflt) => o[key] is JValue v && v.Type != JTokenType.Null ? Convert.ToInt32(v.Value, Inv) : dflt;
    static bool Bool(JObject o, string key, bool dflt) => o[key] is JValue v && v.Type == JTokenType.Boolean ? (bool)v.Value : dflt;
    static string Str(JObject o, string key, string dflt) => o[key] is JValue v && v.Type == JTokenType.String ? (string)v.Value : dflt;
    static float[] Vec(JObject o, string key, float dx, float dy, float dz)
    {
        if (!(o[key] is JObject v)) return new[] { dx, dy, dz };
        return new[] { Flt(v, "x", dx), Flt(v, "y", dy), Flt(v, "z", dz) };
    }

    public static Recipe RigArgsFromRecipe(string json)
    {
        var o = JObject.Parse(json);
        if (!(o["parts"] is JArray)) throw new InvalidDataException("not a Vehicle Lab recipe: parts must be an array");
        var r = new Recipe(); var a = r.args;
        a.srcFile = Str(o, "srcFile", ""); a.outGlb = Str(o, "outGlb", "");
        a.frames = Int(o, "frames", 0); a.axisChoice = Int(o, "axisChoice", 0); a.minVerts = Int(o, "minVerts", 0); a.degrees = Flt(o, "degrees", 0f);
        int tac = Int(o, "treadAdvCells", 3); a.treadAdvCells = tac > 0 ? tac : 3;
        float tcl = Flt(o, "treadCellsPerLink", 4f); a.treadCellsPerLink = tcl > 0f ? tcl : 4f;
        a.treadMode = Int(o, "treadMode", 0) == 1 ? 1 : 0;
        a.treadFollowWheels = Bool(o, "treadFollowWheels", false);
        a.treadLinkCount = VehicleLabRules.TreadLinkCount(Int(o, "treadLinkCount", 0));
        a.wheelCentre = Int(o, "wheelCentre", 0) == 1 ? 1 : 0;
        a.wheelGroup = Int(o, "wheelGroup", 0) == 1 ? 1 : 0;
        a.sailSingleSided = Bool(o, "sailSingleSided", false); a.rudderSingleSided = Bool(o, "rudderSingleSided", false);
        a.bannerHide = Bool(o, "bannerHide", false);
        a.keepTexture = KeepTextureOf(Str(o, "keepTexture", ""), Bool(o, "reduceKeepTexture", false));
        var mr = Vec(o, "modelRot", 0, 0, 0); a.modelRotX = mr[0]; a.modelRotY = mr[1]; a.modelRotZ = mr[2];
        a.tracksStatic = Bool(o, "tracksStatic", false); a.spinEnabled = Bool(o, "spinEnabled", true); a.doubleSided = Bool(o, "doubleSided", false); a.fixInsideOut = Bool(o, "fixInsideOut", false);
        a.oarSweepDeg = Flt(o, "oarSweepDeg", 24f); a.oarDipDeg = Flt(o, "oarDipDeg", 18f); a.oarFrames = Int(o, "oarFrames", 24);
        a.oarBladeRollDeg = Flt(o, "oarBladeRollDeg", 0f); a.oarLiftDeg = Flt(o, "oarLiftDeg", 0f); a.oarRakeDeg = Flt(o, "oarRakeDeg", 0f);
        a.oarPivotPct = Flt(o, "oarPivotPct", 30f); a.oarLengthPct = Flt(o, "oarLengthPct", 100f);
        a.riggingReducePct = Flt(o, "riggingReducePct", 75f); a.structureReducePct = Flt(o, "structureReducePct", 50f); a.bodyReducePct = Flt(o, "bodyReducePct", 0f);
        a.oarReducePct = Flt(o, "oarReducePct", 0f); a.sailReducePct = Flt(o, "sailReducePct", 0f); a.rudderReducePct = Flt(o, "rudderReducePct", 0f); a.wheelReducePct = Flt(o, "wheelReducePct", 0f);
        a.flipReducePct = Flt(o, "flipReducePct", 0f); a.defaultReducePct = Flt(o, "defaultReducePct", 0f); a.shroudReducePct = Flt(o, "shroudReducePct", 0f); a.gunReducePct = Flt(o, "gunReducePct", 0f); a.turretReducePct = Flt(o, "turretReducePct", 0f);
        a.windowReducePct = Flt(o, "windowReducePct", 0f); a.railingReducePct = Flt(o, "railingReducePct", 0f); a.chainReducePct = Flt(o, "chainReducePct", 0f); a.deckReducePct = Flt(o, "deckReducePct", 0f); a.secondariesReducePct = Flt(o, "secondariesReducePct", 0f); a.caterpillarReducePct = Flt(o, "caterpillarReducePct", 0f); a.preserveReducePct = Flt(o, "preserveReducePct", 0f); a.detailReducePct = Flt(o, "detailReducePct", 0f);
        a.sailFoldIdle = Bool(o, "sailFoldIdle", false);
        int sff = Int(o, "sailFoldFrames", 12); a.sailFoldFrames = sff <= 0 ? 12 : sff;
        float sfa = Flt(o, "sailFoldAngleDeg", 270f); a.sailFoldAngleDeg = sfa <= 0f ? 270f : sfa;
        a.sailFoldReverse = Bool(o, "sailFoldReverse", false); a.sailFoldSag = Math.Min(1f, Math.Max(0f, Flt(o, "sailFoldSag", 0f)));
        a.flagFoldOn = Bool(o, "flagFoldOn", false); a.flagFoldDeg = Math.Min(175f, Math.Max(-175f, Flt(o, "flagFoldDeg", 0f)));
        int fff = Int(o, "flagFoldFrames", 12); a.flagFoldFrames = fff <= 0 ? 12 : fff;
        a.srcFile2 = (Str(o, "srcFile2", "") ?? "").Trim();
        var off = Vec(o, "model2Off", 0, 0, 0); a.model2OffX = off[0]; a.model2OffY = off[1]; a.model2OffZ = off[2];
        var rot = Vec(o, "model2Rot", 0, 0, 0); a.model2RotX = rot[0]; a.model2RotY = rot[1]; a.model2RotZ = rot[2];
        var sxyz = Vec(o, "model2ScaleXYZ", 1, 1, 1);
        var m2s = VehicleLabRules.Model2ScaleOnLoad(Flt(o, "model2Scale", 1f), sxyz[0], sxyz[1], sxyz[2]); a.model2ScaleX = m2s[0]; a.model2ScaleY = m2s[1]; a.model2ScaleZ = m2s[2];
        float b1 = Flt(o, "model1Bright", 1f), b2 = Flt(o, "model2Bright", 1f); a.model1Bright = b1 <= 0f ? 1f : b1; a.model2Bright = b2 <= 0f ? 1f : b2;
        a.tailAxisChoice = Int(o, "tailAxisChoice", 0); a.tailYawAdj = Flt(o, "tailYawAdj", 0f); a.tailPitchAdj = Flt(o, "tailPitchAdj", 0f);
        a.trailSpreadDeg = Flt(o, "trailSpreadDeg", 35f); a.trailFrames = Int(o, "trailFrames", 12); a.gunPivot = Flt(o, "gunPivot", 0.5f); a.gunDeployElev = Flt(o, "gunDeployElev", 0f);
        a.recoilDist = Flt(o, "recoilDist", 0f); a.recoilFrames = Int(o, "recoilFrames", 16); a.recoilLead = Int(o, "recoilLead", 0);
        a.rollBack = Flt(o, "rollBack", 0f); a.rollFrames = VehicleLabRules.RollFrames(Int(o, "rollFrames", VehicleLabRules.RollFramesDefault));   // absent keys = no roll-back
        a.waveEnabled = Bool(o, "waveEnabled", false); a.rockDegrees = Flt(o, "rockDegrees", 0f); a.rockAxisChoice = Int(o, "rockAxisChoice", 0); a.rockHeading = Flt(o, "rockHeading", 0f);
        a.rockPitchDeg = Flt(o, "rockPitchDeg", 2.4f); a.rockPitchPhase = Flt(o, "rockPitchPhase", 90f);
        int rf = Int(o, "rockFrames", 120); a.rockFrames = rf > 0 ? rf : 120;
        int rrc = Int(o, "rockRollCycles", 1); a.rockRollCycles = rrc > 0 ? rrc : 1;
        int rpc = Int(o, "rockPitchCycles", 1); a.rockPitchCycles = rpc > 0 ? rpc : 1;
        r.parts = Parts(o["parts"]); r.boneParts = Parts(o["boneParts"]);
        r.useSourceRig = Bool(o, "useSourceRig", false) && r.boneParts.Count > 0;
        a.fast = r.FastPath;
        foreach (var (key, role) in TwoSidedGroups) if (Bool(o, key, false)) r.twoSidedGroups.Add(role);
        a.chainMarked = r.ActiveParts.Any(p => p.role == RoleOfNamesFile["chain"]);
        a.deckMarked = r.ActiveParts.Any(p => p.role == RoleOfNamesFile["deck"]);
        a.secondariesMarked = r.ActiveParts.Any(p => p.role == RoleOfNamesFile["secondaries"]);
        a.secWheelsMarked = r.ActiveParts.Any(p => p.role == RoleOfNamesFile["secwheels"]);
        a.bannersMarked = r.ActiveParts.Any(p => p.role == RoleOfNamesFile["banners"]);
        return r;
    }

    static List<RecipePart> Parts(JToken t)
    {
        var list = new List<RecipePart>();
        if (t == null || t.Type == JTokenType.Null) return list;
        if (!(t is JArray arr)) throw new InvalidDataException("recipe parts must be an array");
        foreach (var item in arr)
        {
            if (!(item is JObject p)) throw new InvalidDataException("a recipe part must be an object");
            var off = Vec(p, "offset", 0, 0, 0); var sc = Vec(p, "scale", 1, 1, 1);
            list.Add(new RecipePart { name = Str(p, "name", "") ?? "", role = Int(p, "role", 0), offX = off[0], offY = off[1], offZ = off[2], scaleX = sc[0], scaleY = sc[1], scaleZ = sc[2] });
        }
        return list;
    }

    /// <summary>The names of a role's parts among the active list, in the recipe's order - a names file's lines.</summary>
    public static string[] NamesOf(Recipe r, string namesRole) => r.ActiveParts.Where(p => p.role == RoleOfNamesFile[namesRole]).Select(p => p.name).ToArray();

    /// <summary>The placement lines (VehicleLabRules.PartPlacementLine) of every placed part, in the recipe's order; empty when none is placed.</summary>
    public static string[] PlacementLines(Recipe r) => r.parts.Where(IsPlaced).Select(p => VehicleLabRules.PartPlacementLine(p.name, p.offX, p.offY, p.offZ, p.scaleX, p.scaleY, p.scaleZ)).ToArray();
}
