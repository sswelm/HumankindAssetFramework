// BlenderVehicleRig.Tread.cs - vehicle_rig.py's TREAD rig in C# (part d6 of the vehicle_rig port, 2026-11-16).
// This file: the skinning of one live tread part (vehicle_rig.py 2333-2980, the `if o.name in _track_by_name` branch):
//   - the link pitch: the bottom run's vertex x's against every period 0.04 .. 0.5 in steps of 0.002 (a circular
//     autocorrelation in Python doubles: math.cos / math.sin are the C library's, sum() is compensated - PySum);
//   - the subdivision: up to three passes of bmesh.ops.subdivide_edges over the edges longer than the target
//     (BlenderSubdivide), after which the mesh holds polygons (MeshData.PolyStart);
//   - the wrap bands around the sprocket, the idler and the first and last road wheel, each measured on the tread's
//     own vertices; the weight of every vertex on the wrap bones and its shuttle region; one smoothing pass over the
//     edges; the vertex groups (one per carrier bone, by name), written in the order the script's dicts hold them.
//   - a tread whose link pitch IS found (every real tank): the link cells (TreadLinkCells: the belt path round the band circles,
//     512 samples pulled onto the tread's centre line, the cut phase, a bone per wrap cell and a shuttle bone per straight run)
//     and the pose a link bone takes along the path (LinkPoseMatrix; the keys are Stage4's).
//   - RIGID LINKS (treadmode=links): one bone per molded link within the bone wall's budget, the band rebuilt from copies of ONE
//     source link laid into every cell's frame (TreadInstanceLinks: bmesh.ops.duplicate per link, the originals deleted, the
//     custom normals dropped); the script's two errors - no four bones left for a track, the finished rig past 126 bones - are
//     its own deaths (TrackInfo.Death, Stage5).
// What is NOT here, left to Blender by name: the script's own crash on a tread with no sprocket or idler cluster.
using System;
using System.Collections.Generic;
using System.Linq;

public static partial class BlenderVehicleRig
{
    /// <summary>One live tread: track_infos' tuple, and what the skinning leaves for the keys.</summary>
    public sealed class TrackInfo
    {
        public string Part;
        public string[] Bones;                      // Bot, Top, RampF, RampR, RampRT, WrapF, WrapR, WrapGF, WrapGR
        public int Front = -1, Rear = -1, RoadF = -1, RoadR = -1;   // cluster indices, -1 for None
        public float[] Centre;                      // the part's world box centre at bone time
        public List<int> SideCls;                   // this track's wheel clusters (_track_cls): its side's that reach into its length
        public double Pitch, Fund;                 // _link_pitch, _link_fund
        public float[] FDir = { -1f, 0f, 0f }, RDir = { -1f, 0f, 0f }, RtDir = { 1f, 0f, 0f };   // _tread_dirs
        public Dictionary<string, double> BandRot = new Dictionary<string, double>(StringComparer.Ordinal);   // _band_rot by wrap bone
        public bool Skinned;                        // the skinning ran (a part the scene no longer holds never does)
        public TreadJob Job;                        // the link job, when the tread's link pitch was found (_link_jobs)
        public string Death;                        // the script's own exception in this tread's skinning (its VEHICLE ERROR line is the last logged)
    }

    /// <summary>_link_jobs' entry: the measured ring path and the cells cut along it.</summary>
    public sealed class TreadJob
    {
        public string Prefix;                       // the carrier names' stem: Track_00_L_
        public int NC; public double CellL, L, Off; // the cells, a cell's length, the loop's length, the cut phase
        public double[] S; public float[][] Pts;    // the path: 512 samples (x, 0, z) and their running length (513 entries)
        public List<int> Cells = new List<int>();   // the cells with a bone of their own (the wrap arcs and their margin)
        public List<List<int>> Runs = new List<List<int>>();   // the straight runs: one shuttle bone each
        public int[] CellOf; public double[] SRest; // per vertex its cell; per cell its place along the path at rest
        public double AdvCells;                     // the advance per loop, in cells
        public int CircuitCycles = 1;               // rigid links: the spin cycles the whole loop takes
        public double Pace;                         // rigid links: the advance per spin cycle that was asked (the dial's or the wheels'), before the fit to whole cycles
        public string[] Aux;                        // the nine carrier bones, removed for the link bones
    }

    /// <summary>A Python dict of group -> weight: insertion order kept, a repeated key overwrites in place.</summary>
    sealed class WeightDict
    {
        public readonly List<string> Keys = new List<string>(4); public readonly List<double> Values = new List<double>(4);
        public void Set(string k, double v) { int i = Keys.IndexOf(k); if (i < 0) { Keys.Add(k); Values.Add(v); } else Values[i] = v; }
        public double Get(string k) { int i = Keys.IndexOf(k); return i < 0 ? 0.0 : Values[i]; }
    }

    static double PyMax2(double a, double b) => b > a ? b : a;   // max(a, b): the first unless the second is greater
    static double PyMin2(double a, double b) => b < a ? b : a;

    /// <summary>The skinning of one tread part. Returns null, or why the part is left to Blender. The part's mesh is replaced
    /// by the subdivided one, its groups and weights set; t receives the pitch, the flow directions and the band radii.</summary>
    static string TreadSkin(BlenderRigAnim.Stage1 s, BlenderRigAnim.SceneObject o, TrackInfo t, IList<(double m, float[] c)> clusters,
                            double driveDiameter, Args a, List<string> log,
                            int clusterBones, bool turrets, bool guns, int trackCount, int rigidBudget, Action checkpoint)
    {
        checkpoint?.Invoke();
        var d0 = o.Mesh; int nv0 = d0.Vertices;
        string botb = t.Bones[0], topb = t.Bones[1], rampfb = t.Bones[2], ramprb = t.Bones[3], ramprtb = t.Bones[4];
        string wrapfb = t.Bones[5], wraprb = t.Bones[6], wrapgfb = t.Bones[7], wrapgrb = t.Bones[8];
        bool hasF = t.Front >= 0, hasR = t.Rear >= 0;
        float[] tc = t.Centre;

        // ---- the link pitch, before the subdivision
        var zs = new double[nv0]; var xsAll = new double[nv0];
        for (int v = 0; v < nv0; v++) { xsAll[v] = d0.Positions[3 * v]; zs[v] = d0.Positions[3 * v + 2]; }
        double zlo = PyMinOf(zs), zhi = PyMaxOf(zs), xlo = PyMinOf(xsAll), xhi = PyMaxOf(xsAll), xspan = xhi - xlo;
        var xs = new List<double>();
        for (int v = 0; v < nv0; v++)
            if (zs[v] < zlo + 0.12 * (zhi - zlo) && xlo + 0.25 * xspan < xsAll[v] && xsAll[v] < xhi - 0.25 * xspan) xs.Add(xsAll[v]);
        double pitch = 0.0, fund = 0.0, best = 0.0;
        if (xs.Count >= 24)
        {
            var scores = new List<(double pc, double R)>();
            double pc = 0.04;
            while (pc <= 0.5)
            {
                checkpoint?.Invoke();
                double p = pc;
                double sr = PySum(xs.Select(x => BlenderTrig.Cos(2 * Math.PI * x / p)));
                double si = PySum(xs.Select(x => BlenderTrig.Sin(2 * Math.PI * x / p)));
                double R = Math.Sqrt(sr * sr + si * si) / xs.Count;
                scores.Add((pc, R));
                best = PyMax2(best, R);
                pc += 0.002;
            }
            if (best > 0.3)
            {
                bool any = false;
                foreach (var (p, R) in scores) if (R >= 0.95 * best) { if (!any || p < pitch) pitch = p; any = true; }
                for (int i = scores.Count - 1; i >= 0; i--) if (scores[i].R >= 0.85 * best) { fund = scores[i].pc; break; }
            }
        }
        t.Pitch = pitch; t.Fund = fund;
        log.Add("VEHICLE tread '" + o.Name + "' link pitch: " + Py(pitch, 3) + ", physical link " + Py(fund, 3) + " (from " + xs.Count + " bottom-run verts)");
        // The script unpacks three values from _wrap_band's two when a wheel is missing.
        // Decline before subdividing geometry Blender would have to build again.
        if (!hasF || !hasR || clusters[t.Front].m <= 0.0 || clusters[t.Rear].m <= 0.0)
            return "the tread without a sprocket or an idler cluster (d6: the script's own ValueError) is not modelled yet";

        // ---- the subdivision
        var wrapRs = new List<double>();
        foreach (int k in new[] { t.Front, t.Rear }) if (k >= 0 && clusters[k].m > 1e-6) wrapRs.Add(clusters[k].m * 0.5);
        double thr = wrapRs.Count > 0 ? PyMax2(0.06, 0.35 * PyMinOf(wrapRs)) : 0.15;
        var layers = new BlenderWeld.Layers();
        var bm = FromMeshData(d0, layers, faceNormals: false, vertexNormals: false);
        for (int pass = 0; pass < 3; pass++)
        {
            checkpoint?.Invoke();
            var lng = new List<int>();
            for (int e = 0; e < bm.EdgeCount; e++)
            {
                if (!bm.EAlive[e]) continue;
                int v1 = bm.EV1[e], v2 = bm.EV2[e];
                var dv = new[] { (float)(bm.VCo[3 * v1] - bm.VCo[3 * v2]), (float)(bm.VCo[3 * v1 + 1] - bm.VCo[3 * v2 + 1]), (float)(bm.VCo[3 * v1 + 2] - bm.VCo[3 * v2 + 2]) };
                if (VecLength(dv) > thr) lng.Add(e);
            }
            if (lng.Count == 0) break;
            BlenderSubdivide.SubdivideEdges(bm, layers, lng);
        }
        var d = ToMeshDataPolygons(bm, layers, d0);
        int nv = d.Vertices;
        log.Add("VEHICLE tread '" + o.Name + "' subdivided: " + nv0 + " -> " + nv + " verts (edge target " + Py(thr, 3) + ")");
        Note(s, "a tread subdivided for its wrap arcs");
        if (d.PolyStart != null) Note(s, "a tread mesh of polygons");
        checkpoint?.Invoke();

        // ---- the regions
        var sideCls = t.SideCls;   // this track's wheels, chosen at bone time (vehicle_rig.py _track_cls)
        string sprb = hasF ? wrapfb : botb, idlb = hasR ? wraprb : botb;
        int roadF = t.RoadF, roadR = t.RoadR;
        float[] RimDir(int ca, int cb, double asign, double bsign)
        {
            double az = clusters[ca].c[2] + asign * clusters[ca].m * 0.5, bz = clusters[cb].c[2] + bsign * clusters[cb].m * 0.5;
            var v = new[] { (float)((double)clusters[cb].c[0] - (double)clusters[ca].c[0]), 0f, (float)(bz - az) };
            return VecLength(v) > 1e-6 ? Normalized(v) : new[] { -1f, 0f, 0f };
        }
        t.FDir = hasF && roadF >= 0 && roadF != t.Front ? RimDir(t.Front, roadF, -1, -1) : new[] { -1f, 0f, 0f };
        t.RDir = hasR && roadR >= 0 && roadR != t.Rear ? RimDir(roadR, t.Rear, -1, -1) : new[] { -1f, 0f, 0f };
        var highCls = sideCls.Where(k => clusters[k].c[2] > tc[2] && k != t.Front && k != t.Rear).ToList();
        int rollR = -1; foreach (int k in highCls) if (rollR < 0 || clusters[k].c[0] < clusters[rollR].c[0]) rollR = k;
        t.RtDir = hasR && rollR >= 0 ? RimDir(t.Rear, rollR, 1, 1) : new[] { 1f, 0f, 0f };
        var groupNames = new SortedSet<string>(new[] { botb, topb, rampfb, ramprb, ramprtb, sprb, idlb, wrapgfb, wrapgrb }, StringComparer.Ordinal).ToList();
        var far = new[] { 1e9f, 1e9f, 1e9f };
        float[] sprC = hasF ? clusters[t.Front].c : far; double sprR = hasF ? clusters[t.Front].m * 0.5 : 0.0;
        float[] idlC = hasR ? clusters[t.Rear].c : far; double idlR = hasR ? clusters[t.Rear].m * 0.5 : 0.0;
        float[] P(int v) => new[] { d.Positions[3 * v], d.Positions[3 * v + 1], d.Positions[3 * v + 2] };
        double Dist(float[] p, float[] c) => VecLength(Sub(p, c));
        (double full, double fade, double rot) WrapBand(float[] wc, double r0, double sgn)
        {
            var ds = new List<double>();
            for (int v = 0; v < nv; v++)
            {
                var p = P(v);
                if (sgn * ((double)p[0] - wc[0]) < 0.3 * r0) continue;
                if (p[2] < wc[2] - r0 * 2.2 || p[2] > wc[2] + r0 * 2.2) continue;
                double dd = Dist(p, wc);
                if (dd < 2.4 * r0) ds.Add(dd);
            }
            if (ds.Count < 8) return (r0 * 1.15, r0 * 1.4, r0 * 1.1);
            ds.Sort();
            double lo = ds[(int)(0.05 * (ds.Count - 1))], hi = ds[(int)(0.95 * (ds.Count - 1))];
            return (hi * 1.02, hi * 1.02 + 0.4 * r0, 0.5 * (lo + hi));
        }
        var (fullF, fadeF, rotF) = WrapBand(sprC, sprR, 1.0);
        var (fullR, fadeR, rotR) = WrapBand(idlC, idlR, -1.0);
        (float[] c, double r, double full, double fade, double rot) UnderBand(int cl)
        {
            if (cl < 0 || cl == t.Front || cl == t.Rear) return (far, 0.0, 0.0, 0.0, 0.0);
            var c = clusters[cl].c; double r = clusters[cl].m * 0.5;
            var ds = new List<double>();
            for (int v = 0; v < nv; v++)
            {
                var p = P(v);
                if (Math.Abs((double)p[0] - c[0]) < 0.6 * r && p[2] < c[2])
                {
                    double dd = Dist(p, c);
                    if (dd < 2.4 * r) ds.Add(dd);
                }
            }
            if (ds.Count < 8) return (c, r, r * 1.15, r * 1.5, r * 1.1);
            ds.Sort();
            double lo = ds[(int)(0.05 * (ds.Count - 1))], hi = ds[(int)(0.95 * (ds.Count - 1))];
            return (c, r, hi * 1.02, hi * 1.02 + 0.7 * r, 0.5 * (lo + hi));
        }
        var (rfC, rfR, fullGf, fadeGf, rotGf) = UnderBand(roadF);
        var (rrC, rrR, fullGr, fadeGr, rotGr) = UnderBand(roadR);
        double advEst = 0.04 <= pitch && pitch <= 0.3 ? pitch : Math.PI * driveDiameter * (Math.Abs(a.Degrees) / 3.0) / 360.0;
        t.BandRot[wrapfb] = rotF; t.BandRot[wraprb] = rotR; t.BandRot[wrapgfb] = rotGf; t.BandRot[wrapgrb] = rotGr;
        log.Add("VEHICLE tread '" + o.Name + "' wrap bands: sprocket " + Py(fullF, 2) + "/" + Py(fadeF, 2) + " (r=" + Py(sprR, 2) + "), idler " + Py(fullR, 2) + "/" + Py(fadeR, 2) + " (r=" + Py(idlR, 2)
                    + "), roadF " + Py(fullGf, 2) + "/" + Py(fadeGf, 2) + " (r=" + Py(rfR, 2) + "), roadR " + Py(fullGr, 2) + "/" + Py(fadeGr, 2) + " (r=" + Py(rrR, 2) + ")");

        string ShuttleRegion(float[] p)
        {
            if (roadF >= 0 && p[0] > clusters[roadF].c[0] && p[2] > clusters[roadF].c[2] && (!hasF || p[2] < clusters[t.Front].c[2])) return rampfb;
            if (roadR >= 0 && p[0] < clusters[roadR].c[0] && hasR && p[2] > clusters[t.Rear].c[2]) return ramprtb;
            if (roadR >= 0 && p[0] < clusters[roadR].c[0] && p[2] > clusters[roadR].c[2]) return ramprb;
            return p[2] > tc[2] ? topb : botb;
        }

        // ---- the weight of every vertex: the wrap bones that hold it, the rest on its shuttle region
        var wmap = new WeightDict[nv];
        var wraps = new (float[] wc, double r0, string wb, double sd, double full, double fade, bool road)[]
        {
            (sprC, sprR, sprb, 1.0, fullF, fadeF, false), (idlC, idlR, idlb, -1.0, fullR, fadeR, false),
            (rfC, rfR, wrapgfb, 1.0, fullGf, fadeGf, true), (rrC, rrR, wrapgrb, -1.0, fullGr, fadeGr, true),
        };
        for (int v = 0; v < nv; v++)
        {
            var p = P(v); double px = p[0], pz = p[2];
            var caps = new List<(string b, double w)>();
            foreach (var (wc, r0, wb, sd, full, fade, road) in wraps)
            {
                double dist0 = Dist(p, wc);
                if (r0 <= 0.0 || full <= 0.0) continue;
                double hz = (pz - (wc[2] - fade)) / (0.2 * r0);
                if (hz <= 0.0) continue;
                double fa = PyMin2(1.0, hz);
                if (road)
                {
                    if (pz > wc[2] + 0.4 * r0) continue;
                    if (pz > wc[2]) fa *= 1.0 - (pz - wc[2]) / (0.4 * r0);
                    double sx = sd * (px - wc[0]);
                    if (sx <= 0.0) continue;
                    if (sx < advEst) fa *= sx / advEst;
                    if (fa <= 0.0) continue;
                }
                else if (pz > wc[2])
                {
                    double mrg = sd > 0 ? 0.35 * r0 : PyMax2(-0.4 * r0, 0.35 * r0 - advEst);
                    double ex = -(sd * (px - wc[0])) - mrg;
                    if (ex > 0.0)
                    {
                        fa *= 1.0 - ex / (0.5 * r0);
                        if (fa <= 0.0) continue;
                    }
                }
                double w; bool has = false;
                if (dist0 <= full) { w = fa; has = true; }
                else if (dist0 <= fade) { double tt = (dist0 - full) / PyMax2(1e-6, fade - full); w = (1.0 - tt * tt) * fa; has = true; }
                else w = 0.0;
                if (has && w > 0.001) caps.Add((wb, w));
            }
            var pairs = new List<(string b, double w)>();
            if (caps.Count == 0) pairs.Add((ShuttleRegion(p), 1.0));
            else
            {
                double tot = PySum(caps.Select(c => c.w));
                if (tot >= 0.999) foreach (var (b, w) in caps) pairs.Add((b, w / tot));
                else { pairs.AddRange(caps); pairs.Add((ShuttleRegion(p), 1.0 - tot)); }
            }
            var wd = new WeightDict();
            foreach (var (b, w) in pairs) if (w > 0.001) wd.Set(b, w);
            wmap[v] = wd;
        }
        // one smoothing pass over the edges: half the vertex's own weights, half its neighbours' mean
        var nbr = new List<int>[nv]; for (int v = 0; v < nv; v++) nbr[v] = new List<int>();
        for (int e = 0; e < d.Edges.Length / 2; e++) { int ea = d.Edges[2 * e], eb = d.Edges[2 * e + 1]; nbr[ea].Add(eb); nbr[eb].Add(ea); }
        var smoothed = new WeightDict[nv];
        for (int v = 0; v < nv; v++)
        {
            if (nbr[v].Count == 0) { smoothed[v] = wmap[v]; continue; }
            var acc = new WeightDict();
            for (int i = 0; i < wmap[v].Keys.Count; i++) acc.Set(wmap[v].Keys[i], acc.Get(wmap[v].Keys[i]) + 0.5 * wmap[v].Values[i]);
            double sh = 0.5 / nbr[v].Count;
            foreach (int nb in nbr[v])
                for (int i = 0; i < wmap[nb].Keys.Count; i++) acc.Set(wmap[nb].Keys[i], acc.Get(wmap[nb].Keys[i]) + sh * wmap[nb].Values[i]);
            double tt = PySum(acc.Values); if (tt == 0.0) tt = 1.0;   // `sum(...) or 1.0`
            var nw = new WeightDict();
            for (int i = 0; i < acc.Keys.Count; i++) if (acc.Values[i] / tt > 0.005) nw.Set(acc.Keys[i], acc.Values[i] / tt);
            smoothed[v] = nw;
        }
        wmap = smoothed;

        bool counted = a.TreadLinkCount > 0;   // treadlinks=: the loop is that many links long, measured pitch or none
        if (fund > 0.03 || counted)
        {
            // the wheels' pace is taken from THIS tread's carriers, the wheels that keep the dialed degrees - not from the largest
            // cluster of the vehicle, which can be a part marked Rotor on the roof (review, 2026-12-08)
            double paceDiameter = PyMax2(hasF ? clusters[t.Front].m : 0.0, hasR ? clusters[t.Rear].m : 0.0);
            if (!(paceDiameter > 0.0)) paceDiameter = driveDiameter;
            var why = TreadLinkCells(o, t, clusters, a, log, d0, d, fund, paceDiameter, clusterBones, turrets, guns, trackCount, highCls,
                                     hasF, hasR, sprC, sprR, idlC, idlR, rotF, rotR, rrC, rrR, rotGr, rfC, rfR, rotGf, rigidBudget, out var instanced, checkpoint);
            if (why != null) return why;
            if (t.Death != null) return null;   // the script died here: its lines are logged, nothing after them counts
            if (instanced != null) { d = instanced; nv = d.Vertices; Note(s, "rigid links: the band rebuilt from copies of one link"); }
            if (instanced != null && CaterpillarReduce(a) > 0.5) Note(s, "the caterpillar dial: a rigid link's template link reduced");
            if (instanced != null && counted) Note(s, fund > 0.03 ? "rigid links cut by a link count, over a measured link" : "rigid links cut by a link count on a band without a link pitch");
            // the carrier groups stay empty in link mode and are dropped; each vertex goes whole to its cell's bone - the run's
            // shuttle or the cell's own link -, the groups made in the order their first vertex comes
            var job = t.Job; var runOf = new Dictionary<int, int>();
            for (int ri = 0; ri < job.Runs.Count; ri++) foreach (int ci in job.Runs[ri]) runOf[ci] = ri;
            d.Groups = new List<string>(); var linkIx = new Dictionary<string, int>(StringComparer.Ordinal);
            d.DefNr = new List<int>[nv]; d.DefWeight = new List<float>[nv];
            for (int v = 0; v < nv; v++)
            {
                int ci = job.CellOf[v];
                string bn = runOf.TryGetValue(ci, out int ri) ? job.Prefix + "S" + ri.ToString("00", System.Globalization.CultureInfo.InvariantCulture) : job.Prefix + "L" + ci.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                if (!linkIx.TryGetValue(bn, out int g)) { linkIx[bn] = g = d.Groups.Count; d.Groups.Add(bn); }
                d.DefNr[v] = new List<int> { g }; d.DefWeight[v] = new List<float> { 1f };
            }
            Note(s, "a tread cut into link cells: link bones on the wraps, shuttle bones on the runs");
            o.Mesh = d; t.Skinned = true;
            return null;
        }

        // ---- the groups: one per carrier bone by name; a vertex's weights in its dict's order
        d.Groups = groupNames; var groupIx = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int g = 0; g < groupNames.Count; g++) groupIx[groupNames[g]] = g;
        d.DefNr = new List<int>[nv]; d.DefWeight = new List<float>[nv];
        var stats = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (int v = 0; v < nv; v++)
        {
            d.DefNr[v] = new List<int>(); d.DefWeight[v] = new List<float>();
            for (int i = 0; i < wmap[v].Keys.Count; i++)
            {
                string g = wmap[v].Keys[i];
                d.DefNr[v].Add(groupIx[g]); d.DefWeight[v].Add((float)wmap[v].Values[i]);
                stats[g] = (stats.TryGetValue(g, out int n) ? n : 0) + 1;
            }
        }
        log.Add("VEHICLE tread '" + o.Name + "' skinned (carrier blend fallback): " + string.Join(", ", stats.Select(kv => kv.Key + "=" + kv.Value)));
        if (a.TreadLinks && rigidBudget >= 4)
        {
            // rigid links were asked and this band has no link to measure: said, with the setting that cuts it all the same
            // (not where the bone wall leaves a track fewer than the 4 links a loop needs: a count would end in that error)
            log.Add("VEHICLE tread '" + o.Name + "': no measurable link pitch, so Rigid links did not rebuild it - the band rides the carriers. Set 'Links per track' to cut it into that many links (the bone wall leaves "
                    + rigidBudget + " per track).");
            Note(s, "rigid links asked of a tread without a link pitch: the Links per track hint");
        }
        if (a.TreadLinks && CaterpillarReduce(a) > 0.5)
        {
            // rigid links were asked, but this band has no link pitch to cut a link by: said, so the dial is never silently without effect
            log.Add("VEHICLE CATERPILLAR '" + o.Name + "': the reduce dial (" + Py(CaterpillarReduce(a), 0) + "%) is not applied - this tread has no measurable link pitch, so it is not rebuilt from one link and keeps its band on the carriers");
            Note(s, "the caterpillar dial not applied to a tread without a link pitch");
        }
        Note(s, "a tread skinned on its carrier bones (no link pitch)");
        o.Mesh = d; t.Skinned = true;
        return null;
    }
    static double PyMod(double a, double b) { double r = a % b; if (r != 0.0) { if ((b < 0) != (r < 0)) r += b; } else r = 0.0; return r; }   // Python's float %: the divisor's sign
    static int BisectLeft(double[] a, double x) { int lo = 0, hi = a.Length; while (lo < hi) { int mid = (lo + hi) / 2; if (a[mid] < x) lo = mid + 1; else hi = mid; } return lo; }
    static int BisectRight(double[] a, double x) { int lo = 0, hi = a.Length; while (lo < hi) { int mid = (lo + hi) / 2; if (x < a[mid]) hi = mid; else lo = mid + 1; } return lo; }
    /// <summary>Vector.lerp(other, fac): interp_vn_vn(other, self, 1.0f - fac) - t = 1.0f - fac, s = 1.0f - t, each component s * other + t * self.</summary>
    static float[] VecLerp(float[] self, float[] other, double fac)
    {
        float t = (float)(1.0f - (float)fac), sw = (float)(1.0f - t); var r = new float[3];
        for (int i = 0; i < 3; i++) r[i] = (float)((float)(sw * other[i]) + (float)(t * self[i]));
        return r;
    }

    /// <summary>_path_eval(job, s): the point on the ring path at s and the path's direction there.</summary>
    internal static void PathEval(TreadJob job, double sAt, out float[] p, out float[] dir)
    {
        int n = job.Pts.Length;
        sAt = PyMod(sAt, job.L);
        int b = Math.Min(n - 1, Math.Max(0, BisectRight(job.S, sAt) - 1)), b2 = (b + 1) % n;
        double seg = job.S[b + 1] - job.S[b], f = seg > 1e-9 ? (sAt - job.S[b]) / seg : 0.0;
        p = VecLerp(job.Pts[b], job.Pts[b2], f);
        var tv = Sub(job.Pts[b2], job.Pts[b]);
        if (VecLength(tv) < 1e-9) tv = Sub(job.Pts[(b2 + 1) % n], job.Pts[b]);
        dir = Normalized(tv);
    }

    /// <summary>The link cells of a tread whose link pitch was found (vehicle_rig.py 2625-2970, the conveyor: no rigid links): the
    /// belt path round the wheels' band circles (tangent to tangent, arcs sampled every 0.02), resampled to 512 points, pulled onto
    /// the tread's own centre line (the vertices' mean per sample, smoothed over one link each side); the loop cut into cells at
    /// the phase that crosses the fewest edges; the cells on a wrap arc (and the advance's margin around it) each get a bone, the
    /// straight runs one shuttle bone. Python doubles; the path's points are float32 Vectors.</summary>
    static string TreadLinkCells(BlenderRigAnim.SceneObject o, TrackInfo t, IList<(double m, float[] c)> clusters, Args a, List<string> log, BlenderRigAnim.MeshData d0, BlenderRigAnim.MeshData d, double fund, double driveDiameter,
                                 int clusterBones, bool turrets, bool guns, int trackCount, List<int> highCls, bool hasF, bool hasR,
                                 float[] sprC, double sprR, float[] idlC, double idlR, double rotF, double rotR, float[] rrC, double rrR, double rotGr, float[] rfC, double rfR, double rotGf,
                                 int rigidBudget, out BlenderRigAnim.MeshData instanced, Action checkpoint)
    {
        instanced = null;
        int nv = d.Vertices;
        double sto = PyMax2(0.03, idlR > 0.0 && rotR > idlR ? rotR - idlR : 0.08);
        var circ = new List<(double x, double z, double r)>(); var kind = new List<int>();   // kind: 0 = a carrier (kept), 1 = a top roller, 2 = a road wheel
        if (hasF && rotF > 0.02) { circ.Add((sprC[0], sprC[2], rotF)); kind.Add(0); }
        foreach (int k in highCls.Select((k, i) => (k, i)).OrderBy(q => -(double)clusters[q.k].c[0]).ThenBy(q => q.i).Select(q => q.k))   // the top rollers, front to rear (a stable sort)
        { circ.Add((clusters[k].c[0], clusters[k].c[2], clusters[k].m * 0.5 + sto)); kind.Add(1); }
        if (hasR && rotR > 0.02) { circ.Add((idlC[0], idlC[2], rotR)); kind.Add(0); }
        if (rrR > 0.0 && rotGr > 0.02) { circ.Add((rrC[0], rrC[2], rotGr)); kind.Add(2); }
        if (rfR > 0.0 && rotGf > 0.02) { circ.Add((rfC[0], rfC[2], rotGf)); kind.Add(2); }
        int ncr = circ.Count;
        if (ncr < 2) return "the tread's link-cell rig on fewer than two band circles (d6) is not modelled yet";
        (double x, double z)[] norms;
        while (true)
        {
            norms = new (double x, double z)[ncr];
            for (int i = 0; i < ncr; i++)
            {
                var (x1, z1, r1) = circ[i]; var (x2, z2, r2) = circ[(i + 1) % ncr];
                double dxb = x2 - x1, dzb = z2 - z1, db = PyHypot(dxb, dzb); if (db == 0.0) db = 1e-9;
                double exb = dxb / db, ezb = dzb / db;
                double cpb = PyMax2(-1.0, PyMin2(1.0, (r1 - r2) / db)), spb = Math.Sqrt(1.0 - cpb * cpb);
                norms[i] = (exb * cpb + ezb * spb, ezb * cpb - exb * spb);
            }
            // A TOP ROLLER THE BELT CANNOT BEAR ON (2026-12-07, a T-28: "something weird going on at some of the wheels"):
            // a roller under the line between its neighbours' tops asks the belt for a bend the other way, and the arc
            // below, which only turns one way, answers with all but a full turn - a loop of links round the roller. Such a
            // roller is left out of the belt, the one with the longest turn first (leaving it out moves its neighbours'
            // lines); the band's own centre line, which the path is pulled onto further down, still dips to it. A road wheel
            // that does not reach the band's line is the same case from below (review, 2026-12-08: a small wheel under the
            // track's centre made the same loop); the two carriers are never left out.
            int reflex = -1; double reflexSweep = Math.PI;
            for (int i = 0; i < ncr && ncr > 2; i++)
            {
                if (kind[i] == 0) continue;
                var na = norms[(i - 1 + ncr) % ncr]; var nd = norms[i];
                double a0b = BlenderTrig.Atan2(na.z, na.x), a1b = BlenderTrig.Atan2(nd.z, nd.x);
                while (a1b < a0b - 1e-9) a1b += 2 * Math.PI;
                if (a1b - a0b > reflexSweep) { reflex = i; reflexSweep = a1b - a0b; }
            }
            if (reflex < 0) break;
            log.Add("VEHICLE tread '" + o.Name + (kind[reflex] == 1 ? "' top roller at x=" : "' road wheel at x=") + Py(circ[reflex].x, 2)
                    + (kind[reflex] == 1 ? " lies under the belt's line between its neighbours: the path passes over it (no wrap round it)"
                                         : " does not reach the belt's line between its neighbours: the path passes under it (no wrap round it)"));
            circ.RemoveAt(reflex); kind.RemoveAt(reflex); ncr = circ.Count;
        }
        var raw = new List<float[]>(); var cum = new List<double> { 0.0 }; var arcRaw = new List<(double a, double b)>();
        void RawAdd(float[] p) { if (raw.Count > 0) cum.Add(cum[cum.Count - 1] + VecLength(Sub(p, raw[raw.Count - 1]))); raw.Add(p); }
        for (int i = 0; i < ncr; i++)
        {
            var (xc, zc, rc2) = circ[i]; var na = norms[(i - 1 + ncr) % ncr]; var nd = norms[i];
            double a0b = BlenderTrig.Atan2(na.z, na.x), a1b = BlenderTrig.Atan2(nd.z, nd.x);
            while (a1b < a0b - 1e-9) a1b += 2 * Math.PI;
            double stepsD = (a1b - a0b) * rc2 / 0.02;
            if (double.IsNaN(stepsD) || stepsD > 1e7) return "the tread's link-cell rig on a band circle without a finite arc (d6) is not modelled yet";
            int steps = Math.Max(1, (int)stepsD);
            double arcS0 = 0.0; bool started = false;
            for (int k = 0; k < steps; k++)
            {
                if ((k & 255) == 0) checkpoint?.Invoke();
                double ab = a0b + (a1b - a0b) * k / steps;
                RawAdd(new[] { (float)(xc + rc2 * BlenderTrig.Cos(ab)), 0f, (float)(zc + rc2 * BlenderTrig.Sin(ab)) });
                if (!started) { arcS0 = cum[cum.Count - 1]; started = true; }   // after the first sample: the jump before it stays outside the arc
            }
            RawAdd(new[] { (float)(xc + rc2 * nd.x), 0f, (float)(zc + rc2 * nd.z) });
            arcRaw.Add((arcS0, cum[cum.Count - 1]));
        }
        int nr = raw.Count; var SP = new double[nr + 1];
        for (int k = 0; k < nr; k++) SP[k + 1] = SP[k] + VecLength(Sub(raw[(k + 1) % nr], raw[k]));
        double LP = SP[nr];
        const int M = 512;
        var pts = new float[M][];
        for (int m = 0; m < M; m++)
        {
            double sT = m / (double)M * LP;
            int k = Math.Min(nr - 1, Math.Max(0, BisectRight(SP, sT) - 1));
            double seg = SP[k + 1] - SP[k], fr = seg > 1e-9 ? (sT - SP[k]) / seg : 0.0;
            pts[m] = VecLerp(raw[k], raw[(k + 1) % nr], fr);
        }
        double[] RunningLength(float[][] P) { var r = new double[M + 1]; for (int i = 0; i < M; i++) r[i + 1] = r[i] + VecLength(Sub(P[(i + 1) % M], P[i])); return r; }
        double[] Project(float[][] P, double[] SS)
        {
            var res = new double[nv];
            for (int v = 0; v < nv; v++)
            {
                if ((v & 255) == 0) checkpoint?.Invoke();
                double vx = d.Positions[3 * v], vz = d.Positions[3 * v + 2], bd = 1e18; int bmi = 0;
                for (int m = 0; m < M; m++)
                {
                    double ax = P[m][0] - vx, az = P[m][2] - vz, dd = ax * ax + az * az;
                    if (dd < bd) { bd = dd; bmi = m; }
                }
                res[v] = SS[bmi];
            }
            return res;
        }
        var S = RunningLength(pts); double L = S[M];
        bool counted = a.TreadLinkCount > 0;
        if (counted)
        {
            // said, with what the band measures: a count over a molded link is a choice, and the log should show it
            log.Add("VEHICLE tread '" + o.Name + "' RIGID LINKS count: " + a.TreadLinkCount + " link(s) asked by 'Links per track'; the measured link "
                    + (fund > 0.03 ? "is " + Py(fund, 3) : "was not found"));
            // the link the count makes, on the belt round the wheels: a loop has at least 4 links and at most what the bone wall
            // leaves (the smoothing window below reads this length)
            fund = L / Math.Max(4, Math.Min(a.TreadLinkCount, rigidBudget));
        }
        var sOf = Project(pts, S);
        // the centre line: the vertices' mean per sample, a gap filled between its neighbours; the offset smoothed over one link each side
        var cbx = new double[M]; var cbz = new double[M]; var cbc = new int[M];
        for (int v = 0; v < nv; v++)
        {
            double binD = sOf[v] / L * M;
            if (double.IsNaN(binD)) return "the tread's link-cell rig on a path without a length (d6) is not modelled yet";
            int bi = Math.Min(M - 1, (int)binD);
            cbx[bi] += d.Positions[3 * v]; cbz[bi] += d.Positions[3 * v + 2]; cbc[bi]++;
        }
        var ctr = new float[M][];
        for (int i = 0; i < M; i++) if (cbc[i] != 0) ctr[i] = new[] { (float)(cbx[i] / cbc[i]), 0f, (float)(cbz[i] / cbc[i]) };
        if (counted)
        {
            // A COUNTED TREAD'S CENTRE LINE IS THE MIDDLE OF THE BAND'S THICKNESS (vehicle_rig.py, 2026-12-25), not the vertices' mean:
            // the mean follows whichever vertices a sample happens to hold, and on a band with few of them it wanders by centimetres
            // over a few links. Per sample the lowest and the highest vertex above the belt, taken over the samples within the band's
            // longest edge each side, and the point half way between them; a sample with no vertex in its window is filled below.
            var nrm = new float[M][];
            for (int m = 0; m < M; m++)
            {
                var tp = Sub(pts[(m + 1) % M], pts[((m - 1) % M + M) % M]);
                tp = VecLength(tp) > 1e-9 ? Normalized(tp) : new[] { 1f, 0f, 0f };
                nrm[m] = new[] { -tp[2], 0f, tp[0] };
            }
            // STRAYS ARE CLIPPED FIRST (vehicle_rig.py, the second review 2026-12-25): a height below the fifth percentile or above the
            // ninety-fifth of all the tread's vertices counts as that percentile, so a few vertices off the band move nothing
            var hof = new double[nv]; var binOf = new int[nv];
            for (int v = 0; v < nv; v++)
            {
                if ((v & 255) == 0) checkpoint?.Invoke();
                int bi = Math.Min(M - 1, (int)(sOf[v] / L * M));
                double vx = d.Positions[3 * v], vz = d.Positions[3 * v + 2];
                hof[v] = Dot(new[] { (float)(vx - pts[bi][0]), 0f, (float)(vz - pts[bi][2]) }, nrm[bi]);
                binOf[v] = bi;
            }
            if (nv == 0) return "the tread's link-cell rig on a counted band without a vertex (d6) is not modelled yet";
            var srt = (double[])hof.Clone(); Array.Sort(srt);
            int clip = (int)(0.05 * (nv - 1));
            double qlo = srt[clip] + 0.0, qhi = srt[nv - 1 - clip] + 0.0;   // + 0.0: a zero is +0 whichever of equal zeros the sort put there
            var hlo = new double[M]; var hhi = new double[M]; var held = new bool[M];
            for (int v = 0; v < nv; v++)
            {
                int bi = binOf[v];
                double h = hof[v] < qlo ? qlo : hof[v]; h = h > qhi ? qhi : h;   // min(max(h, qlo), qhi)
                if (!held[bi] || h < hlo[bi]) hlo[bi] = h;
                if (!held[bi] || h > hhi[bi]) hhi[bi] = h;
                held[bi] = true;
            }
            double wn = 0.0; bool anyEdge = false;
            for (int e = 0; e < d.Edges.Length / 2; e++)
            {
                int ea = d.Edges[2 * e], eb = d.Edges[2 * e + 1];
                double len = VecLength(Sub(new[] { d.Positions[3 * ea], d.Positions[3 * ea + 1], d.Positions[3 * ea + 2] }, new[] { d.Positions[3 * eb], d.Positions[3 * eb + 1], d.Positions[3 * eb + 2] }));
                if (!anyEdge || len > wn) { wn = len; anyEdge = true; }
            }
            if (!anyEdge) return "the tread's link-cell rig on a counted band without an edge (d6) is not modelled yet";   // max() of nothing raises in the script
            double kwD = wn / (L / M);
            if (double.IsNaN(kwD) || kwD > 1e7) return "the tread's link-cell rig on a counted band without a finite edge (d6) is not modelled yet";
            int kw = Math.Min(M, (int)kwD + 1);
            for (int m = 0; m < M; m++)
            {
                bool any = false; double lo = 0.0, hi = 0.0;
                for (int k = -kw; k <= kw; k++)
                {
                    int b = ((m + k) % M + M) % M;
                    if (!held[b]) continue;
                    if (!any || hlo[b] < lo) lo = hlo[b];
                    if (!any || hhi[b] > hi) hi = hhi[b];
                    any = true;
                }
                ctr[m] = any ? Add(pts[m], Scale(nrm[m], (float)(0.5 * (lo + hi)))) : null;
            }
        }
        for (int i = 0; i < M; i++)
        {
            if (ctr[i] != null) continue;
            int j = 1; while (ctr[(i + j) % M] == null) j++;
            int k2 = 1; while (ctr[((i - k2) % M + M) % M] == null) k2++;
            ctr[i] = VecLerp(ctr[((i - k2) % M + M) % M], ctr[(i + j) % M], k2 / (double)(k2 + j));
        }
        var delta = new float[M][]; for (int m = 0; m < M; m++) delta[m] = Sub(ctr[m], pts[m]);
        int hw2 = Math.Max(4, (int)PyRound(fund / (L / M)));
        float invCount = (float)(1.0f / (float)(2 * hw2 + 1.0));
        float[][] Smoothed(float[][] src)
        {
            var r = new float[M][];
            for (int m = 0; m < M; m++)
            {
                var acc = new float[3];
                for (int k = -hw2; k <= hw2; k++) acc = Add(acc, src[((m + k) % M + M) % M]);
                r[m] = Scale(acc, invCount);
            }
            return r;
        }
        var dsm = Smoothed(delta);
        var moved = new float[M][];
        for (int m = 0; m < M; m++) moved[m] = Add(pts[m], dsm[m]);
        pts = moved; S = RunningLength(pts); L = S[M];
        sOf = Project(pts, S);
        double cpl = a.TreadCellsPerLink;
        double ncD = PyRound(L / (fund / cpl));
        if (double.IsNaN(ncD) || ncD > 1e7) return "the tread's link-cell rig on a path without a finite length (d6) is not modelled yet";
        int NC = Math.Max(8, (int)ncD);
        int nonLink = clusterBones + 1 + (turrets ? 1 : 0) + (guns ? 1 : 0);
        int linkBudget = Math.Max(8, (int)Math.Floor((240 - nonLink) / (double)Math.Max(1, trackCount)));
        int nl = 0, kph = 0;
        if (a.TreadLinks)
        {
            // RIGID LINKS: one bone per molded link, as many links as the bone wall leaves this track
            linkBudget = rigidBudget;
            if (linkBudget < 4)
            {
                string err = "rigid links need at least 4 bones per track; the 126-bone budget leaves " + linkBudget + ". Mark fewer separate animated parts.";
                log.Add("VEHICLE ERROR: " + err); t.Death = "RuntimeError: " + err; return null;
            }
            double nlD = PyRound(L / fund);
            nl = Math.Max(4, counted ? a.TreadLinkCount : (int)nlD);
            if (nl > linkBudget)
            {
                if (counted)
                    log.Add("VEHICLE *** WARNING: tread '" + o.Name + "' RIGID LINKS count: the bone limit reduces " + nl + " requested links to " + linkBudget + " per track.");
                else
                    log.Add("VEHICLE *** WARNING: tread '" + o.Name + "' has " + nl + " links, the bone wall leaves " + linkBudget + " per track - links are merged (" + linkBudget + " bones), the molded pattern will not repeat exactly");
                nl = linkBudget;
            }
            if (counted) fund = L / nl;
            kph = Math.Max(1, Math.Min((int)PyRound(cpl), linkBudget / nl));
            NC = nl * kph;
        }
        if (NC > linkBudget)
        {
            log.Add("VEHICLE tread '" + o.Name + "' CELL CLAMP: " + NC + " cells -> " + linkBudget + " (" + clusterBones + " wheels+aux leave " + linkBudget
                    + " cells/track) — cells grow accordingly; lower Tread detail to regain smoothness headroom");
            NC = linkBudget;
        }
        double cellL = L / NC;
        // the cut phase: of 24 offsets, the first that crosses the fewest edges
        double bestOff = 0.0; int bestCross = -1; int ne = d.Edges.Length / 2;
        for (int k = 0; k < 24; k++)
        {
            double off = k / 24.0 * cellL; int cross = 0;
            for (int e = 0; e < ne; e++)
                if ((int)(PyMod(sOf[d.Edges[2 * e]] + off, L) / cellL) != (int)(PyMod(sOf[d.Edges[2 * e + 1]] + off, L) / cellL)) cross++;
            if (bestCross < 0 || cross < bestCross) { bestOff = off; bestCross = cross; }
        }
        var cellOf = new int[nv];
        for (int v = 0; v < nv; v++) cellOf[v] = Math.Min(NC - 1, (int)(PyMod(sOf[v] + bestOff, L) / cellL));
        if (a.TreadLinks)
        {
            instanced = TreadInstanceLinks(o, d0, d, log, pts, S, L, NC, nl, kph, cellL, bestOff, out cellOf, checkpoint, CaterpillarReduce(a), counted);
            if (instanced == null)
            {
                string problem = counted ? "an incomplete" : "an empty";
                string err = "tread '" + o.Name + "' has " + problem + " rigid-link template. Check the band geometry, lower Tread detail, or use Conveyor.";
                log.Add("VEHICLE ERROR: " + err); t.Death = "RuntimeError: " + err; return null;
            }
            nv = instanced.Vertices;
        }
        var arcs = arcRaw.Select(r => (a: r.a * L / LP, b: r.b * L / LP)).Where(r => r.b - r.a >= cellL).ToList();
        double margin = a.TreadAdvCells * cellL;
        bool InArcs(double sq)
        {
            foreach (var (a0r, a1r) in arcs)
            {
                double lo2 = a0r - margin, hi2 = a1r + margin, sw = sq;
                if (lo2 < 0 && sw > L + lo2) sw -= L;
                if (hi2 > L && sw < hi2 - L) sw += L;
                if (lo2 <= sw && sw <= hi2) return true;
            }
            return false;
        }
        var job = new TreadJob { Prefix = t.Bones[0].Substring(0, t.Bones[0].Length - 3), NC = NC, CellL = cellL, L = L, S = S, Pts = pts, Off = bestOff, CellOf = cellOf, AdvCells = a.TreadAdvCells, Aux = (string[])t.Bones.Clone() };
        var shuttle = new List<int>();
        foreach (int ci in new SortedSet<int>(cellOf))
            (a.TreadLinks || InArcs(PyMod((ci + 0.5) * cellL - bestOff, L)) ? job.Cells : shuttle).Add(ci);
        foreach (int ci in shuttle)
        {
            if (job.Runs.Count > 0 && ci == job.Runs[job.Runs.Count - 1].Last() + 1) job.Runs[job.Runs.Count - 1].Add(ci);
            else job.Runs.Add(new List<int> { ci });
        }
        if (job.Runs.Count > 1 && job.Runs[0][0] == 0 && job.Runs[job.Runs.Count - 1].Last() == NC - 1)
        {
            job.Runs[0] = job.Runs[job.Runs.Count - 1].Concat(job.Runs[0]).ToList(); job.Runs.RemoveAt(job.Runs.Count - 1);
        }
        job.SRest = new double[NC]; for (int ci = 0; ci < NC; ci++) job.SRest[ci] = PyMod((ci + 0.5) * cellL - bestOff, L);
        t.Job = job;
        if (a.TreadLinks)
        {
            // the whole loop in a whole number of spin cycles, each advancing about what the conveyor's dial asks (quarter links)
            // - or, under treadpace=wheels, what the drive wheel's rim travels in a cycle at the dialed Spin degrees
            // (2026-12-07, a T-28 at the dial's top: "the tracks even at highest speed are moving at a snail pace" - the
            // dial counts quarter MOLDED links, 0.40 a cycle on a 0.202 link, beside a rim that travels 5.2), never
            // slower than the dial's first step
            double pace = a.TreadAdvCells * fund / 4.0;
            double wheelPace = a.TreadFollowWheels ? Math.PI * driveDiameter * (Math.Abs(a.Degrees) / 360.0) : 0.0;
            if (wheelPace > 0.0) pace = PyMax2(wheelPace, fund / 4.0);
            job.Pace = pace;
            // In dial mode a counted loop is exactly nl links. Keep half-cycle rounding independent of the model's units.
            job.CircuitCycles = counted && wheelPace <= 0.0
                ? (int)PyRound(4.0 * nl / a.TreadAdvCells)
                : TreadCircuitCycles(L, pace, wheelPace > 0.0);
            job.AdvCells = (L / job.CircuitCycles) / cellL;
            log.Add("VEHICLE tread '" + o.Name + "' RIGID LINKS: " + job.Cells.Count + " link bones, one per link, no shuttles (link " + Py(cellL, 3) + ", loop " + Py(L, 2) + ", cut phase " + Py(bestOff, 3) + ")");
            if (wheelPace > 0.0)
                log.Add("VEHICLE tread '" + o.Name + "' RIGID LINKS pace: the wheels' (drive d=" + Py(driveDiameter, 2) + " at " + Py(a.Degrees, 1) + " deg: " + Py(wheelPace, 3)
                        + " per spin cycle)");
            return null;
        }
        log.Add("VEHICLE tread '" + o.Name + "' HYBRID v2: " + job.Cells.Count + " link bones on wraps + " + job.Runs.Count + " shuttle run(s) covering " + shuttle.Count + " cells (cell "
                + Py(cellL, 3) + ", loop " + Py(L, 2) + ", cut phase " + Py(bestOff, 3) + ")");
        return null;
    }

    internal static int TreadCircuitCycles(double length, double pace, bool wheelPace)
    {
        pace = PyMax2(1e-6, pace);
        double cycles = length / pace;
        if (cycles <= 1.0) return 1;
        if (cycles >= int.MaxValue) return int.MaxValue;   // Stage 4 applies the clip limit before it allocates keys.
        int rounded = (int)PyRound(cycles);
        if (!wheelPace) return rounded;   // Keep the speed dial's existing cycle fit.
        int fewer = (int)Math.Floor(cycles), more = fewer + 1;
        // The advances at adjacent cycle counts are not evenly spaced. Compare speed errors directly.
        double fastError = length / fewer - pace, slowError = pace - length / more;
        return fastError < slowError ? fewer : slowError < fastError ? more : rounded;
    }
    /// <summary>normalize_v3_v3 in float32: the length (0 for a vector whose squared length is not above 1e-35, which becomes zero).</summary>
    static float NormalizeF(float[] v)
    {
        float d = (float)((float)((float)(v[0] * v[0]) + (float)(v[1] * v[1])) + (float)(v[2] * v[2]));
        if (d > 1.0e-35f)
        {
            d = (float)Math.Sqrt((double)d); float f = (float)(1.0f / d);
            v[0] = (float)(v[0] * f); v[1] = (float)(v[1] * f); v[2] = (float)(v[2] * f);
            return d;
        }
        v[0] = v[1] = v[2] = 0f; return 0f;
    }

    /// <summary>Vector.rotation_difference(other): both normalized (float32), then rotation_between_vecs_to_quat - the axis their
    /// cross product, the angle angle_normalized_v3v3 (2 asinf(|a - b| / 2), from pi on the far side), the quaternion
    /// (cosf(angle / 2), axis sinf(angle / 2)); a pair with no cross product is the identity, or half a turn about ortho_v3_v3.</summary>
    internal static float[] RotationDifference(float[] self, float[] other)
    {
        var va = (float[])self.Clone(); var vb = (float[])other.Clone(); NormalizeF(va); NormalizeF(vb);
        var axis = Cross(va, vb);
        float Dotf(float[] x, float[] y) => (float)((float)((float)(x[0] * y[0]) + (float)(x[1] * y[1])) + (float)(x[2] * y[2]));
        float SafeAsin(float x) => x <= -1.0f ? (float)(-Math.PI / 2.0) : x >= 1.0f ? (float)(Math.PI / 2.0) : BlenderTrig.Asinf(x);
        float Len(float[] x, float[] y) { var dd = new[] { (float)(x[0] - y[0]), (float)(x[1] - y[1]), (float)(x[2] - y[2]) }; return (float)Math.Sqrt((double)Dotf(dd, dd)); }
        if (NormalizeF(axis) > 1.1920929e-7f)   // FLT_EPSILON
        {
            float angle;
            if (Dotf(va, vb) >= 0.0f) angle = (float)(2.0f * SafeAsin((float)(Len(va, vb) / 2.0f)));
            else { var nb = new[] { -vb[0], -vb[1], -vb[2] }; angle = (float)((float)Math.PI - (float)(2.0f * SafeAsin((float)(Len(va, nb) / 2.0f)))); }
            float phi = (float)(0.5f * angle), si = BlenderTrig.Sinf(phi), co = BlenderTrig.Cosf(phi);
            return new[] { co, (float)(axis[0] * si), (float)(axis[1] * si), (float)(axis[2] * si) };
        }
        if (Dotf(va, vb) > 0.0f) return new[] { 1f, 0f, 0f, 0f };
        // opposed: half a turn about a vector square to the first (ortho_v3_v3 by its dominant axis; axis_angle_to_quat normalizes it)
        float ax = Math.Abs(va[0]), ay = Math.Abs(va[1]), az = Math.Abs(va[2]);
        int dom = ax > ay ? (ax > az ? 0 : 2) : (ay > az ? 1 : 2);
        float[] o = dom == 0 ? new[] { (float)(-va[1] - va[2]), va[0], va[0] } : dom == 1 ? new[] { va[1], (float)(-va[0] - va[2]), va[1] } : new[] { va[2], va[2], (float)(-va[0] - va[1]) };
        if (NormalizeF(o) == 0.0f) return new[] { 1f, 0f, 0f, 0f };
        float phiH = (float)(0.5f * (float)Math.PI), siH = BlenderTrig.Sinf(phiH), coH = BlenderTrig.Cosf(phiH);
        return new[] { coH, (float)(o[0] * siH), (float)(o[1] * siH), (float)(o[2] * siH) };
    }

    /// <summary>Matrix.Translation(v): the identity with v in its last column (row-major, as MatMulMathutils takes it).</summary>
    internal static float[] LinkTranslation(float x, float y, float z) => TranslationRow(x, y, z);
    static float[] TranslationRow(float x, float y, float z) { var m = new float[16]; m[0] = m[5] = m[10] = m[15] = 1f; m[3] = x; m[7] = y; m[11] = z; return m; }

    /// <summary>The pose matrix of a link bone carried along the path: Translation(P1) @ q.to_matrix().to_4x4() @ Translation(-P0) @
    /// rest (mathutils products, row-major) with q = t0.rotation_difference(t1).</summary>
    internal static float[] LinkPoseMatrix(float[] p0, float[] t0, float[] p1, float[] t1, float[] restRowMajor)
    {
        var q = RotationDifference(t0, t1);
        var m3 = BlenderChannelExport.QuatToMat3(q);   // Blender's mat[column][row]
        var r4 = new float[16]; r4[15] = 1f;
        for (int row = 0; row < 3; row++) for (int col = 0; col < 3; col++) r4[4 * row + col] = m3[col][row];
        var m = VehicleProbe.MatMulMathutils(TranslationRow(p1[0], p1[1], p1[2]), r4);
        m = VehicleProbe.MatMulMathutils(m, TranslationRow(-p0[0], -p0[1], -p0[2]));
        return VehicleProbe.MatMulMathutils(m, restRowMajor);
    }
    /// <summary>bmesh.ops.duplicate(bm, geom=faces) for a list of faces (bmo_dupe.cc bmo_mesh_copy): the faces in the mesh's own order;
    /// per face its vertices in corner order copied where not yet copied, then its edges likewise (between the copies of the
    /// edge's own v1 and v2), then the face with every corner's data. Returns vert_map: the vertex -> its copy.</summary>
    static Dictionary<int, int> DuplicateFaces(BMesh bm, BlenderWeld.Layers layers, List<int> faces, Action checkpoint)
    {
        var flagged = new HashSet<int>(faces); var vmap = new Dictionary<int, int>(); var emap = new Dictionary<int, int>();
        int faceCount = bm.FaceCount; var loops = new List<int>(); var newLoops = new List<int>();
        for (int f = 0; f < faceCount; f++)
        {
            if ((f & 255) == 0) checkpoint?.Invoke();
            if (!bm.FAlive[f] || !flagged.Contains(f)) continue;
            loops.Clear(); bm.LoopsOfFace(f, loops);
            foreach (int l in loops)
            {
                int v = bm.LV[l];
                if (vmap.ContainsKey(v)) continue;
                int nv = bm.VertCreate(bm.VCo[3 * v], bm.VCo[3 * v + 1], bm.VCo[3 * v + 2]);
                bm.VFlag[nv] = bm.VFlag[v]; bm.VNo[3 * nv] = bm.VNo[3 * v]; bm.VNo[3 * nv + 1] = bm.VNo[3 * v + 1]; bm.VNo[3 * nv + 2] = bm.VNo[3 * v + 2];
                for (int i = 0; i < layers.PointColor.Count; i++)
                {
                    var c = layers.PointColor[i];
                    if (4 * nv + 3 >= c.Length) { Array.Resize(ref c, Math.Max(4 * nv + 4, c.Length * 2)); layers.PointColor[i] = c; }
                    Array.Copy(c, 4 * v, c, 4 * nv, 4);
                }
                vmap[v] = nv;
            }
            foreach (int l in loops)
            {
                int e = bm.LE[l];
                if (emap.ContainsKey(e)) continue;
                int ne = bm.EdgeCreate(vmap[bm.EV1[e]], vmap[bm.EV2[e]]);
                bm.EFlag[ne] = bm.EFlag[e]; emap[e] = ne;
            }
            int n = loops.Count; var vs = new int[n]; var es = new int[n];
            for (int k = 0; k < n; k++) { vs[k] = vmap[bm.LV[loops[k]]]; es[k] = emap[bm.LE[loops[k]]]; }
            int nf = bm.FaceCreate(vs, es, n);
            bm.FFlag[nf] = bm.FFlag[f]; bm.FMat[nf] = bm.FMat[f];
            for (int k = 0; k < 3; k++) bm.FNo[3 * nf + k] = bm.FNo[3 * f + k];
            newLoops.Clear(); bm.LoopsOfFace(nf, newLoops);
            for (int k = 0; k < n; k++) layers.CopyLoop(loops[k], newLoops[k]);
        }
        return vmap;
    }

    /// <summary>Meshes of triangles appended one after another, each with its own positions (bmesh.from_mesh on a bmesh that
    /// already holds the earlier ones): vertices, edges and faces follow in order, every index moved past what came before. The
    /// layers are the first mesh's by position - the copies are all cut from one band, so they hold the same ones.</summary>
    static BlenderRigAnim.MeshData AppendedLinks(List<(BlenderRigAnim.MeshData mesh, float[] positions)> copies, BlenderRigAnim.MeshData names)
    {
        var first = copies[0].mesh;
        int nv = 0, ne = 0, nc = 0, nf = 0; bool anySharp = false, normals = true;
        foreach (var (m, _) in copies) { nv += m.Vertices; ne += m.Edges.Length / 2; nc += m.Faces.Length; nf += m.Faces.Length / 3; anySharp |= m.EdgeSharp != null; normals &= m.CustomNormal != null; }
        var r = new BlenderRigAnim.MeshData
        {
            Vertices = nv, Positions = new float[3 * nv], Faces = new int[nc], FaceMaterial = new int[nf], FaceSharp = new bool[nf], Edges = new int[2 * ne],
            EdgeSharp = anySharp ? new bool[ne] : null, CustomNormal = normals ? new short[2 * nc] : null,
            Materials = new List<string>(names.Materials), Groups = new List<string>(), ActiveColor = names.ActiveColor,
        };
        foreach (var _ in first.UvAll) r.UvAll.Add(new float[2 * nc]);
        foreach (var c in first.Colors) r.Colors.Add((c.name, c.point, new byte[4 * (c.point ? nv : nc)]));
        int v0 = 0, e0 = 0, c0 = 0, f0 = 0;
        foreach (var (m, pos) in copies)
        {
            if (m.PolyStart != null) throw new NotSupportedException("a reduced link that is not a mesh of triangles");
            int mc = m.Faces.Length, mf = mc / 3, me = m.Edges.Length / 2;
            Array.Copy(pos, 0, r.Positions, 3 * v0, 3 * m.Vertices);
            for (int i = 0; i < mc; i++) r.Faces[c0 + i] = m.Faces[i] + v0;
            for (int i = 0; i < 2 * me; i++) r.Edges[2 * e0 + i] = m.Edges[i] + v0;
            Array.Copy(m.FaceMaterial, 0, r.FaceMaterial, f0, mf);
            if (m.FaceSharp != null) Array.Copy(m.FaceSharp, 0, r.FaceSharp, f0, mf);
            if (m.EdgeSharp != null) Array.Copy(m.EdgeSharp, 0, r.EdgeSharp, e0, me);
            if (r.CustomNormal != null) Array.Copy(m.CustomNormal, 0, r.CustomNormal, 2 * c0, 2 * mc);
            for (int i = 0; i < r.UvAll.Count; i++) Array.Copy(m.UvAll[i], 0, r.UvAll[i], 2 * c0, 2 * mc);
            for (int i = 0; i < r.Colors.Count; i++) Array.Copy(m.Colors[i].bytes, 0, r.Colors[i].bytes, 4 * (r.Colors[i].point ? v0 : c0), 4 * (r.Colors[i].point ? m.Vertices : mc));
            v0 += m.Vertices; e0 += me; c0 += mc; f0 += mf;
        }
        r.Uv = r.UvAll.Count > 0 ? r.UvAll[0] : null;
        return r;
    }

    /// <summary>RIGID LINKS' instancing (vehicle_rig.py 2801-2905): every link of the band becomes a copy of ONE source link. Each
    /// cell gets a frame on the path (its chord's middle, direction and normal); the faces go to cells by their median centre; the
    /// link with the most faces whose chord is a cell long (the lowest of those) is the source; its vertices, measured in their own
    /// cell's frame, are laid into every cell's frame on a duplicate of the faces; the original vertices are deleted. The result
    /// has no custom normals (the source's describe the bent band).</summary>
    internal static BlenderRigAnim.MeshData TreadInstanceLinks(BlenderRigAnim.SceneObject o, BlenderRigAnim.MeshData d0, BlenderRigAnim.MeshData d, List<string> log, float[][] pts, double[] S, double L,
                                                      int NC, int nl, int kph, double cellL, double bestOff, out int[] cellOf, Action checkpoint, double catPct = 0.0, bool counted = false)
    {
        const int M = 512;
        cellOf = null;
        var layers = new BlenderWeld.Layers(); var bm = FromMeshData(d, layers, faceNormals: false, vertexNormals: false);   // the subdivided band: measures
        // the band as modelled (vehicle_rig.py's _band0, taken before the subdivision): the template is CUT from it
        var layersO = new BlenderWeld.Layers(); var bo = FromMeshData(d0, layersO, faceNormals: false, vertexNormals: false);
        double hl = 0.5 * cellL;
        float[] Pe(double sq)
        {
            sq = PyMod(sq, L);
            int b = Math.Min(M - 1, Math.Max(0, BisectRight(S, sq) - 1)), b2 = (b + 1) % M;
            double sg = S[b + 1] - S[b], fq = sg > 1e-9 ? (sq - S[b]) / sg : 0.0;
            return VecLerp(pts[b], pts[b2], fq);
        }
        double SAt(double x, double z)
        {
            double bd = 1e18; int bmi = 0;
            for (int m = 0; m < M; m++) { double ax = pts[m][0] - x, az = pts[m][2] - z, dd = ax * ax + az * az; if (dd < bd) { bd = dd; bmi = m; } }
            return S[bmi];
        }
        var fSc0 = new double[NC]; var fMid = new float[NC][]; var fDc = new float[NC][]; var fNc = new float[NC][]; var fChord = new double[NC];
        for (int ci = 0; ci < NC; ci++)
        {
            checkpoint?.Invoke();
            double sc0 = PyMod((ci + 0.5) * cellL - bestOff, L);
            var pa = Pe(sc0 - hl); var pb = Pe(sc0 + hl);
            var dc = Sub(pb, pa); fChord[ci] = VecLength(dc);
            dc = VecLength(dc) > 1e-9 ? Normalized(dc) : new[] { 1f, 0f, 0f };
            fSc0[ci] = sc0; fMid[ci] = Scale(Add(pa, pb), 0.5f); fDc[ci] = dc; fNc[ci] = new[] { -dc[2], 0f, dc[0] };
        }
        var facesOf = new Dictionary<int, List<int>>(); var loops = new List<int>();
        for (int f = 0; f < bm.FaceCount; f++)
        {
            if ((f & 255) == 0) checkpoint?.Invoke();
            if (!bm.FAlive[f]) continue;
            loops.Clear(); bm.LoopsOfFace(f, loops);
            float cx = 0f, cz = 0f;   // BM_face_calc_center_median: the corners summed in float32, times 1.0f / len
            foreach (int l in loops) { cx = (float)(cx + bm.VCo[3 * bm.LV[l]]); cz = (float)(cz + bm.VCo[3 * bm.LV[l] + 2]); }
            float inv = (float)(1.0f / (float)loops.Count); cx = (float)(cx * inv); cz = (float)(cz * inv);
            int cell = Math.Min(NC - 1, (int)(PyMod(SAt(cx, cz) + bestOff, L) / cellL));
            if (!facesOf.TryGetValue(cell, out var list)) facesOf[cell] = list = new List<int>();
            list.Add(f);
        }
        int FacesIn(int cell) => facesOf.TryGetValue(cell, out var l0) ? l0.Count : 0;
        var nfl = new int[nl]; for (int j = 0; j < nl; j++) for (int q = 0; q < kph; q++) nfl[j] += FacesIn(j * kph + q);
        int maxN = nfl.Max();
        var cand = Enumerable.Range(0, nl).Where(j => nfl[j] >= 0.9 * maxN && Enumerable.Range(0, kph).All(q => Math.Abs(fChord[j * kph + q] - cellL) <= 0.005 * cellL)).ToList();
        if (cand.Count == 0) cand = Enumerable.Range(0, nl).Where(j => nfl[j] >= 0.9 * maxN).ToList();
        int tj = cand[0]; double tz = 0.0; bool first = true;
        foreach (int j in cand)   // min by (the frames' height summed, the link's number)
        {
            double z = PySum(Enumerable.Range(0, kph).Select(q => (double)fMid[j * kph + q][2]));
            if (first || z < tz) { tz = z; tj = j; first = false; }
        }
        var facesReach = new Dictionary<int, List<int>>();
        void Reach(int cell, int face) { if (!facesReach.TryGetValue(cell, out var rl0)) facesReach[cell] = rl0 = new List<int>(); rl0.Add(face); }
        if (counted)
        {
            // A COUNTED TREAD'S TEMPLATE (vehicle_rig.py, 2026-12-25): a band cut by a count need not have links at all, so "the most
            // faces" finds no complete link (on a half-track's smooth band it found the cell where the rear ramp meets the idler). The
            // template comes from the middle of the GROUND RUN. The run is read off the PATH: the longest stretch of neighbouring
            // links in the lowest tenth of the loop's height, the first such stretch when two are as long - not off the faces (a link
            // shorter than a face holds no face centre, and a run of links "with faces" broke into fragments that ended on a wheel).
            // What a link holds is read off what the band COVERS along the path: every face covers the path's samples from the first
            // to the last its vertices project to (across the loop's seam when they lie more than half the loop apart) and REACHES
            // every cell those samples lie in. A link is WHOLE when the band covers every sample of its cells, so a link beside a gap
            // in the band is not. The template is the whole link of the run nearest its middle; when the run holds no whole link, its
            // nearest link with some coverage in every cell.
            var scell = new int[M];
            for (int m = 0; m < M; m++) scell[m] = Math.Min(NC - 1, (int)(PyMod(S[m] + bestOff, L) / cellL));
            var sOfV = new double[bm.VertCount];
            for (int v = 0; v < bm.VertCount; v++)
            {
                if ((v & 255) == 0) checkpoint?.Invoke();
                if (bm.VAlive[v]) sOfV[v] = SAt(bm.VCo[3 * v], bm.VCo[3 * v + 2]);
            }
            var cov = new bool[M];
            for (int f = 0; f < bm.FaceCount; f++)
            {
                if ((f & 255) == 0) checkpoint?.Invoke();
                if (!bm.FAlive[f]) continue;
                loops.Clear(); bm.LoopsOfFace(f, loops);
                double s0 = double.MaxValue, s1 = double.MinValue;
                foreach (int l in loops) { double sv = sOfV[bm.LV[l]]; if (sv < s0) s0 = sv; if (sv > s1) s1 = sv; }
                int last = -1;
                void Cover(int from, int to)   // the samples from..to-1
                {
                    for (int m = from; m < to; m++)
                    {
                        cov[m] = true;
                        if (scell[m] != last) { last = scell[m]; Reach(last, f); }
                    }
                }
                if (s1 - s0 > 0.5 * L)
                {
                    // across the loop's seam: up to the last sample, and on from the first
                    double above = double.MaxValue, below = double.MinValue;
                    foreach (int l in loops) { double sv = sOfV[bm.LV[l]]; if (sv > 0.5 * L) { if (sv < above) above = sv; } else if (sv > below) below = sv; }
                    Cover(BisectLeft(S, above), M);
                    Cover(0, Math.Min(BisectRight(S, below), M));
                }
                else Cover(BisectLeft(S, s0), Math.Min(BisectRight(S, s1), M));
            }
            var nIn = new int[NC]; var nCov = new int[NC];
            for (int m = 0; m < M; m++) { nIn[scell[m]]++; if (cov[m]) nCov[scell[m]]++; }
            var whole = new bool[nl]; var covered = new bool[nl];
            for (int j = 0; j < nl; j++)
            {
                whole[j] = true;
                covered[j] = true;
                for (int q = 0; q < kph; q++)
                {
                    int c = j * kph + q;
                    if (!(nIn[c] > 0 && nCov[c] == nIn[c])) whole[j] = false;
                    if (nCov[c] == 0) covered[j] = false;
                }
            }
            var zs = new double[nl];
            for (int j = 0; j < nl; j++) zs[j] = PySum(Enumerable.Range(0, kph).Select(q => (double)fMid[j * kph + q][2]));
            double zlo = zs.Min(), zhi = zs.Max();
            var low = new bool[nl];
            for (int j = 0; j < nl; j++) low[j] = zs[j] <= zlo + 0.1 * (zhi - zlo);
            int runN = low.All(x => x) ? nl : 0, run0 = 0;
            for (int j = 0; j < nl; j++)
            {
                if (runN == nl || !low[j] || low[((j - 1) % nl + nl) % nl]) continue;
                int n = 1;
                while (low[(j + n) % nl]) n++;
                if (n > runN) { runN = n; run0 = j; }
            }
            int im = (runN - 1) / 2;
            var zone = Enumerable.Range(0, runN).Where(i => whole[(run0 + i) % nl]).ToList();
            if (zone.Count == 0) zone = Enumerable.Range(0, runN).Where(i => covered[(run0 + i) % nl]).ToList();
            if (zone.Count > 0)
            {
                int it = zone[0];
                foreach (int i in zone) if (Math.Abs(i - im) < Math.Abs(it - im)) it = i;   // min by (the distance to the middle, the place in the run)
                tj = (run0 + it) % nl;
            }
            else if (!covered[tj])
            {
                // The measured fallback can also have an empty cell. Look for a usable link elsewhere on the loop.
                tj = Enumerable.Range(0, nl).Where(j => covered[j])
                    .OrderByDescending(j => whole[j]).ThenBy(j => zs[j]).DefaultIfEmpty(-1).First();
                if (tj < 0) return null;
            }
        }
        int nf0 = bo.TotFace, nv0 = bo.TotVert;
        var vcell = new Dictionary<int, int>();
        // THE CATERPILLAR DIAL (vehicle_rig.py, 2026-12-24): the template link is cut (ReduceLink) and its copies are gathered in a
        // mesh of their own, one append per link (the script's _bn); the band stays as it is for the next cell's cut
        bool catOn = catPct > 0.5;
        var linkCopies = new List<(BlenderRigAnim.MeshData mesh, float[] positions)>(); var linkCells = new List<int>();
        for (int q = 0; q < kph; q++)
        {
            // A CLEAN CELL (vehicle_rig.py, 2026-12-06): the template takes its cell's faces and its two neighbours', keeps those reaching
            // inside the cell, levels the band's own slope and pulls every vertex back to the cell's two ends - every copy spans its cell exactly
            int sci = tj * kph + q; double sc0 = fSc0[sci];
            var src = new List<int>();
            foreach (int cq in new[] { ((sci - 1) % NC + NC) % NC, sci, (sci + 1) % NC }) if (facesOf.TryGetValue(cq, out var cl)) src.AddRange(cl);
            // a counted link can be shorter than the band's faces: none need have its centre in this cell or the next ones. The faces
            // that reach the cell, as counted above
            if (counted) src = facesReach.TryGetValue(sci, out var rs) ? new List<int>(rs) : new List<int>();
            if (src.Count == 0) continue;
            // Restrict projection to the nearby path so a vertex cannot jump to the opposite run.
            var near0 = new List<int>();
            for (int m = 0; m < M; m++) if (Math.Abs(PyMod(S[m] - sc0 + 0.5 * L, L) - 0.5 * L) <= 2.5 * cellL) near0.Add(m);
            // _plocal: a vertex in path coordinates - along the path from the cell's centre, above it (the nearest path point near the cell)
            (double ds, double hv) PLocal(BMesh mb, int v)
            {
                double vx = mb.VCo[3 * v], vz = mb.VCo[3 * v + 2], bd = 1e18; int bmi = 0;
                foreach (int m in near0) { double ax = pts[m][0] - vx, az = pts[m][2] - vz, dd = ax * ax + az * az; if (dd < bd) { bd = dd; bmi = m; } }
                var tp = Sub(pts[(bmi + 1) % M], pts[((bmi - 1) % M + M) % M]);
                tp = VecLength(tp) > 1e-9 ? Normalized(tp) : new[] { 1f, 0f, 0f };
                var rel = new[] { (float)(vx - pts[bmi][0]), 0f, (float)(vz - pts[bmi][2]) };
                double ds = PyMod(S[bmi] + Dot(rel, tp) - sc0 + 0.5 * L, L) - 0.5 * L;
                return (ds, Dot(rel, new[] { -tp[2], 0f, tp[0] }));
            }
            var local = new List<(int v, double ds, double hv)>(); var seen = new HashSet<int>();
            foreach (int f in src)
            {
                loops.Clear(); bm.LoopsOfFace(f, loops);
                foreach (int l in loops)
                {
                    int v = bm.LV[l];
                    if (!seen.Add(v)) continue;
                    var pl = PLocal(bm, v);
                    local.Add((v, pl.ds, pl.hv));
                }
            }
            // A neighbouring face can span the whole cell with every vertex outside it.
            var own = facesOf.TryGetValue(sci, out var ownList) ? new HashSet<int>(ownList) : new HashSet<int>();
            var dsOf = local.ToDictionary(x => x.v, x => x.ds);
            src = src.Where(f =>
            {
                if (own.Contains(f)) return true;
                loops.Clear(); bm.LoopsOfFace(f, loops);
                return loops.Min(l => dsOf[bm.LV[l]]) < hl && loops.Max(l => dsOf[bm.LV[l]]) > -hl;
            }).ToList();
            if (src.Count == 0) continue;
            var keptVerts = new HashSet<int>();
            foreach (int f in src) { loops.Clear(); bm.LoopsOfFace(f, loops); foreach (int l in loops) keptVerts.Add(bm.LV[l]); }
            local = local.Where(x => keptVerts.Contains(x.v)).ToList();
            // LEVEL: the band's own slope against the path, fitted over the vertices inside the cell (Python's sum: PySum)
            var ins = local.Where(x => Math.Abs(x.ds) <= hl).ToList();
            double slope = 0.0;
            // a counted tread levels by its own template, below, and until then takes the band as level: fitted here, the slope also
            // skews the height limit that says which faces are this run's
            if (ins.Count > 0 && !counted)
            {
                double mds = PySum(ins.Select(x => x.ds)) / ins.Count, mhv = PySum(ins.Select(x => x.hv)) / ins.Count;
                double sxx = PySum(ins.Select(x => (x.ds - mds) * (x.ds - mds)));
                slope = sxx > 1e-12 ? PySum(ins.Select(x => (x.ds - mds) * (x.hv - mhv))) / sxx : 0.0;
            }
            // the band's height range over the cell, levelled: what lies past it (plus a quarter cell) is another run
            double hlim = local.Max(x => Math.Abs(x.hv - slope * x.ds)) + 0.25 * cellL;
            // A LEAN LINK (vehicle_rig.py, 2026-12-07): the template is cut from the band as modelled. Each end of the cell is the plane
            // through the path's point there, square to the path; a face crossing it is split exactly on it (BM_edge_split, BM_face_split),
            // the pieces between the two planes are the link, measured in path coordinates; the cut vertices sit on the ends exactly.
            var ends = new List<(int k, float[] p, float[] t)>();
            foreach (int k in new[] { 1, -1 })
            {
                double sq = PyMod(sc0 + k * hl, L);
                int b = Math.Min(M - 1, Math.Max(0, BisectRight(S, sq) - 1)), b2 = (b + 1) % M;
                var tq = Sub(pts[b2], pts[b]);
                tq = VecLength(tq) > 1e-9 ? Normalized(tq) : new[] { 1f, 0f, 0f };
                ends.Add((k, Pe(sc0 + k * hl), tq));
            }
            (double o, double h) Side(int v, (int k, float[] p, float[] t) end)   // (past the end: > 0, height above the path at the end)
            {
                double rx = (double)bo.VCo[3 * v] - end.p[0], rz = (double)bo.VCo[3 * v + 2] - end.p[2];
                return (end.k * (rx * end.t[0] + rz * end.t[2]), rz * end.t[0] - rx * end.t[2]);
            }
            var endl = new Dictionary<int, (double ds, double hv)>();
            int ncut = 0;
            foreach (var end in ends)
            {
                checkpoint?.Invoke();
                var sd = new Dictionary<int, (double o, double h)>();
                var on = new HashSet<int>();
                for (int v = 0; v < bo.VertCount; v++)
                {
                    if (!bo.VAlive[v] || vcell.ContainsKey(v)) continue;
                    var x = Side(v, end); sd[v] = x;
                    if (Math.Abs(x.o) <= 1e-5 && Math.Abs(x.h - slope * end.k * hl) <= hlim) { on.Add(v); endl[v] = (end.k * hl, x.h); }
                }
                bool Crosses(double a, double b) => (a > 1e-5 && b < -1e-5) || (a < -1e-5 && b > 1e-5);
                // One face can meet the plane in several disjoint segments. Triangulate just those
                // faces before cutting their edges, so each piece has at most one segment to split.
                int baseFaces = bo.FaceCount;
                for (int f = 0; f < baseFaces; f++)
                {
                    if ((f & 255) == 0) checkpoint?.Invoke();
                    if (!bo.FAlive[f] || bo.FLen[f] < 4 || !sd.ContainsKey(bo.LV[bo.FLFirst[f]])) continue;
                    loops.Clear(); bo.LoopsOfFace(f, loops);
                    int contacts = 0; bool positive = false, negative = false;
                    foreach (int l in loops)
                    {
                        int v = bo.LV[l], next = bo.LV[bo.LNext[l]];
                        double side = sd[v].o;
                        positive |= side > 1e-5; negative |= side < -1e-5;
                        if (Math.Abs(side) <= 1e-5 || Crosses(side, sd[next].o)) contacts++;
                    }
                    if (positive && negative && contacts > 2)
                    {
                        BlenderDissolve.FaceNormalUpdate(bo, f);
                        BlenderPolyfill.TriangulateFace(bo, layersO, f);
                    }
                }
                int nE = bo.EdgeCount;
                for (int e = 0; e < nE; e++)
                {
                    if (!bo.EAlive[e]) continue;
                    int va = bo.EV1[e], vb = bo.EV2[e];
                    if (!sd.TryGetValue(va, out var a) || !sd.TryGetValue(vb, out var b)) continue;
                    var (oa, ha) = a; var (ob, hb) = b;
                    if (!Crosses(oa, ob)) continue;
                    double t = oa / (oa - ob);
                    double hc = ha + (hb - ha) * t;
                    if (Math.Abs(hc - slope * end.k * hl) > hlim) continue;
                    int nvx = BlenderSubdivide.EdgeSplit(bo, layersO, e, va, (float)t, out _);
                    on.Add(nvx); endl[nvx] = (end.k * hl, hc); ncut++;
                }
                int nF = bo.FaceCount;
                for (int f = 0; f < nF; f++)
                {
                    if (!bo.FAlive[f]) continue;
                    loops.Clear(); bo.LoopsOfFace(f, loops);
                    var lo = loops.Where(l => on.Contains(bo.LV[l])).ToList();
                    if (lo.Count == 2 && !bo.LoopIsAdjacent(lo[0], lo[1])) BlenderSubdivide.FaceSplit(bo, layersO, f, lo[0], lo[1]);
                }
            }
            var lb = new Dictionary<int, (double ds, double hv)>();
            for (int v = 0; v < bo.VertCount; v++)
            {
                if (!bo.VAlive[v] || vcell.ContainsKey(v) || Side(v, ends[0]).o > 1e-5 || Side(v, ends[1]).o > 1e-5) continue;
                lb[v] = endl.TryGetValue(v, out var ev) ? ev : PLocal(bo, v);
            }
            var keep = new List<int>();
            for (int f = 0; f < bo.FaceCount; f++)
            {
                if (!bo.FAlive[f]) continue;
                loops.Clear(); bo.LoopsOfFace(f, loops);
                if (loops.All(l => lb.TryGetValue(bo.LV[l], out var x) && Math.Abs(x.hv - slope * x.ds) <= hlim)) keep.Add(f);
            }
            if (counted && keep.Count > 0)
            {
                // LEVEL BY THE LINK ITSELF (vehicle_rig.py, 2026-12-25): the fit above reads the subdivided band's vertices, each placed by
                // the path's direction between two neighbouring samples - noise on a band with few vertices. A counted tread fits the slope
                // on the template's own vertices (each once, in the faces' order): the cut ones lie on the cell's two ends exactly.
                var fit = new List<(double ds, double hv)>(); var fitSeen = new HashSet<int>();
                foreach (int f in keep)
                {
                    loops.Clear(); bo.LoopsOfFace(f, loops);
                    foreach (int l in loops) if (fitSeen.Add(bo.LV[l])) fit.Add(lb[bo.LV[l]]);
                }
                double mds = PySum(fit.Select(x => x.ds)) / fit.Count, mhv = PySum(fit.Select(x => x.hv)) / fit.Count;
                double sxx = PySum(fit.Select(x => (x.ds - mds) * (x.ds - mds)));
                slope = sxx > 1e-12 ? PySum(fit.Select(x => (x.ds - mds) * (x.hv - mhv))) / sxx : 0.0;
            }
            log.Add("VEHICLE tread '" + o.Name + "' rigid template cell " + sci + ": " + keep.Count + " face(s) cut from the band at the cell's ends (" + ncut
                    + " edge(s) cut), slope " + Py(slope, 4) + " levelled");
            if (keep.Count == 0) continue;
            var lv = new List<(int v, double ds, double hv)>(); var lvSeen = new HashSet<int>();
            foreach (int f in keep)
            {
                loops.Clear(); bo.LoopsOfFace(f, loops);
                foreach (int l in loops)
                {
                    int v = bo.LV[l];
                    if (!lvSeen.Add(v)) continue;
                    var (dd, hh) = lb[v];
                    lv.Add((v, Math.Max(-hl, Math.Min(hl, dd)), hh - slope * dd));
                }
            }
            if (catOn)
            {
                checkpoint?.Invoke();
                var red = ReduceLink(bo, layersO, d0, keep, lv, catPct, out int rraw, out int rmid, out int rtarget);
                log.Add("VEHICLE CATERPILLAR '" + o.Name + "' link cell " + sci + ": " + rmid + " -> " + red.Vertices + " verts (welded from " + rraw + " raw; dial " + Py(catPct, 0)
                        + "% = target " + rtarget + ")");
                for (int j = 0; j < nl; j++)
                {
                    int ci = j * kph + q;
                    checkpoint?.Invoke();
                    var pos = (float[])red.Positions.Clone();
                    for (int v = 0; v < red.Vertices; v++)
                    {
                        // the collapse may not carry a vertex past the cell's ends: every copy spans its cell exactly
                        double ds = Math.Max(-hl, Math.Min(hl, (double)pos[3 * v])), hv = pos[3 * v + 2];
                        var p = Add(Add(fMid[ci], Scale(fDc[ci], (float)ds)), Scale(fNc[ci], (float)hv));
                        pos[3 * v] = p[0]; pos[3 * v + 2] = p[2];
                        linkCells.Add(ci);
                    }
                    linkCopies.Add((red, pos));
                }
                continue;
            }
            // Emit this cell before another plane can split its source faces. The remaining cuts
            // skip vertices belonging to completed copies.
            for (int j = 0; j < nl; j++)
            {
                int ci = j * kph + q;
                checkpoint?.Invoke();
                var vm = DuplicateFaces(bo, layersO, keep, checkpoint);
                foreach (var (v, ds, hv) in lv)
                {
                    int nv = vm[v];
                    var p = Add(Add(fMid[ci], Scale(fDc[ci], (float)ds)), Scale(fNc[ci], (float)hv));
                    bo.VCo[3 * nv] = p[0]; bo.VCo[3 * nv + 2] = p[2];
                    vcell[nv] = ci;
                }
            }
        }
        if (catOn ? linkCells.Count == 0 : vcell.Count == 0) return null;
        if (counted && (catOn ? linkCells.Distinct().Count() : vcell.Values.Distinct().Count()) != NC) return null;
        BlenderRigAnim.MeshData r; int nf1, nv1;
        if (catOn)
        {
            // `_bn.from_mesh(link)` once per copy, then `_bn.to_mesh(o.data)`: the copies one after another, through a bmesh
            var joined = AppendedLinks(linkCopies, d0);
            var layersN = new BlenderWeld.Layers(); var bn = FromMeshData(joined, layersN, faceNormals: false, vertexNormals: false, checkpoint);
            cellOf = linkCells.ToArray();
            nf1 = bn.TotFace; nv1 = bn.TotVert;
            r = ToMeshDataPolygons(bn, layersN, joined);
        }
        else
        {
            for (int v = 0; v < bo.VertCount; v++)
            {
                if ((v & 255) == 0) checkpoint?.Invoke();
                if (bo.VAlive[v] && !vcell.ContainsKey(v)) bo.VertKill(v);
            }
            var cells = new List<int>(); for (int v = 0; v < bo.VertCount; v++) if (bo.VAlive[v]) cells.Add(vcell[v]);
            cellOf = cells.ToArray();
            nf1 = bo.TotFace; nv1 = bo.TotVert;
            r = ToMeshDataPolygons(bo, layersO, d0);
        }
        r.CustomNormal = null;   // the custom_normal attribute is removed
        log.Add("VEHICLE tread '" + o.Name + "' RIGID LINKS instanced: " + nl + " link(s) x " + kph + " cell(s), each a copy of link " + tj + "; the band as modelled "
                + nv0 + " -> " + nv1 + " verts, " + nf0 + " -> " + nf1 + " faces");
        return r;
    }
}
