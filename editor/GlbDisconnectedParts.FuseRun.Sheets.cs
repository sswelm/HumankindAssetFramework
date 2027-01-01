// GlbDisconnectedParts.FuseRun.Sheets.cs — stage 4 of a fuse run (GlbDisconnectedParts.FuseRun.cs): the orientation sheets
// and their consistency by majority.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        // 4) ORIENTATION SHEETS, and consistency by MAJORITY within each. Parity (which way a face is wound relative to
        // its neighbour) propagates across TWO-face edges only. An edge shared by three or more faces — a deck meeting
        // a hull side in the middle of the plate, a lap strip stitched onto plating — is a junction no two faces own, so
        // an island (stage 3, connectivity through ANY shared edge) can hold several parity-connected SHEETS joined only
        // at such junctions, each sheet's winding relative to the others being whatever the seeds assigned. Until
        // 2026-09-18 ONE majority flip and ONE direction verdict covered the whole island, and for the SS Romanic's
        // group D (hull shell + decks + bulwarks, one 25,000-face island of 19 % boundary) they fell on either side of a
        // coin: the starboard deck rendered transparent with 12 parts in the group and solid with 14. Sheets are the
        // units now: the majority is taken within a sheet (the minimal correction that makes it consistent), the
        // orientability test is the sheet's own, and stage 5 judges each sheet's direction by its own volume, twins
        // and score. A manifold island is one sheet, so hulls, boats and decks read exactly as before. Partnering the
        // two faces that geometrically CONTINUE each other at a junction was tried and rejected the same day: the
        // Romanic's Object_4 alone went from 0 to 3 non-orientable sheets (its inner and outer skins meet its decks at
        // three-face rims, and a continuation pair there closes odd cycles); a branch at a junction starts its own sheet.
        void FindSheets()
        {
            fileCache.Belly(nodes, meshes, reader, pos, realCount, ghostWeight, out lengthAxis, out widthAxis, out centreW, out bellyY, out floorY);   // the file's frame, read once per fuse
            ghostWeight = null;
            flip = new bool[faceCount];
            sideJoinsKept = 0;
            islandsMadeConsistent = 0; islandsNotOrientable = 0; asAuthoredSheets = 0; doubleWallsTurned = 0; doubleWallsLeft = 0; fromAboveKept = 0; reversalsVetoed = 0; sideReversalsVetoed = 0; undersidesKept = 0;
            // the partner of every face-edge: the face across a two-face edge, -1 at a rim or a junction
            partner = new int[faceCount * 3]; for (int k = 0; k < partner.Length; k++) partner[k] = -1;
            for (int f = 0; f < faceCount; f++) for (int e = 0; e < 3; e++)
            {
                long key = fEdgeKeys[f * 3 + e]; if (key < 0) continue;
                List<int> lf = fEdgeFaces[key]; if (lf.Count != 2) continue;
                partner[f * 3 + e] = lf[0] == f ? lf[1] : lf[0];
            }
            sheets = new List<List<int>>();
            sheetOf = new int[faceCount]; for (int f = 0; f < faceCount; f++) sheetOf[f] = -1;
            parityOf = new int[faceCount];
            edgeSame = new Dictionary<long, bool>(PairKeyComparer.Instance);   // every partnered pair walked (keyed by the pair): were its faces walking the edge the same way (after the lap rule)?
            foreach (List<int> islandFaces in allIslands)
                foreach (int seed in islandFaces)
                {
                    if (sheetOf[seed] >= 0) continue;
                    int sid = sheets.Count; var members = new List<int>();
                    sheetOf[seed] = sid; parityOf[seed] = 0; var stack = new Stack<int>(); stack.Push(seed);
                    while (stack.Count > 0)
                    {
                        int fa = stack.Pop(); members.Add(fa);
                        for (int e = 0; e < 3; e++)
                        {
                            long key = fEdgeKeys[fa * 3 + e]; if (key < 0) continue;
                            int fb = partner[fa * 3 + e];
                            if (fb < 0 || fb == fa || sheetOf[fb] >= 0) continue;
                            bool same = SameWay(fa, e, fb, key);
                            edgeSame[PairKey(fa, fb)] = same;
                            parityOf[fb] = parityOf[fa] ^ (same ? 1 : 0);
                            sheetOf[fb] = sid; stack.Push(fb);
                        }
                    }
                    sheets.Add(members);
                }
            allIslands = null;   // the direction pass reads the sheets built by this walk
        }

        // Do two partnered faces walk their shared edge the SAME way (inconsistent neighbours)? Both walking it the
        // same way = inconsistent... unless they are a LAP: the Teutonic's Object_8 is 671 riveted lap strips lying ON
        // the plates, stitched to them along one edge and authored facing the SAME way as the plate beneath. In
        // manifold terms a face folded back over its neighbour must face the opposite way (a thin solid's lip), so the
        // plain rule "corrected" every strip to face inward and they rendered as dark lines (2026-09-15). Same
        // traversal AND authored normals already agreeing = the two faces sit on the same side of the edge on purpose:
        // consistent as authored, parity equal, nothing to correct. Applied on the walk's tree edges; the cycle-closing
        // edges keep the raw traversal (see the count below for why).
        bool SameWay(int fa, int e, int fb, long key)
        {
            bool same = fEdgeDir[fa * 3 + e] == DirOf(fb, key);
            if (same)
            {
                Vec3 na = FaceNormal(fa), nb = FaceNormal(fb);
                double la = FLen(na), lb = FLen(nb);
                if (la > 1e-12 && lb > 1e-12 && FDot(na, nb) / (la * lb) > 0.9) same = false;
            }
            return same;
        }

        void MakeSheetsConsistent()
        {
            islandConflict = new string[sheets.Count];   // per sheet: same-traversal edges before, still unsatisfied after the flip (the "largest islands" line)
            joinMinor = new int[sheets.Count]; for (int k = 0; k < joinMinor.Length; k++) joinMinor[k] = -1;   // the parity colour of a minority kept as a join (below), else -1: the direction pass leaves those faces alone
            notOrientable = new bool[sheets.Count];      // a sheet the parity pass refused is left alone by the direction pass too (review of 0097bd5)
            for (int ii = 0; ii < sheets.Count; ii++)
            {
                List<int> isl = sheets[ii];
                int ones = 0; foreach (int f in isl) ones += parityOf[f];
                // every 2-face edge (tree or not), each once, with the lap-aware relation the walk used: same-traversal
                // count before, and after the WALK's parity assignment how many edges are still unsatisfied — a
                // 2-colourable sheet (the hull: one seam, one region) resolves to zero, a non-orientable construction (a
                // propeller blade with fins) cannot. The walk's count is what decides orientability below (PR #81 review):
                // the repair lowers it, and a genuinely non-orientable sheet pushed under the threshold by a repair would be
                // majority-flipped — the exact damage the threshold exists to prevent.
                var sheetEdges = new List<(int a, int b, bool same)>();
                int sameBefore = 0, unsatisfied = 0, twoFaceEdges = 0;
                var conflicts = new Dictionary<string, int>();   // "partA~partB (n-face edge)" -> unsatisfied pairs there: WHERE a sheet fails to orient
                {
                    foreach (int f in isl) for (int e = 0; e < 3; e++)
                    {
                        long key = fEdgeKeys[f * 3 + e]; int g = partner[f * 3 + e];
                        if (key < 0 || g < 0 || g < f) continue;   // each partnered pair once
                        twoFaceEdges++;
                        // a cycle-closing edge the walk never traversed reads the RAW traversal, without the lap exemption.
                        // Applying the exemption here was tried (PR #81 review) and measured: 35 faces moved on the Romanic
                        // and one turned see-through, because this count is what decides orientability and that decision
                        // was tuned on the Romanic's three-face rims. The repair votes with the same relation as the count.
                        bool sm; if (!edgeSame.TryGetValue(PairKey(f, g), out sm)) sm = fEdgeDir[f * 3 + e] == DirOf(g, key);
                        sheetEdges.Add((f, g, sm));
                        if (sm) sameBefore++;
                        if ((parityOf[f] ^ parityOf[g]) != (sm ? 1 : 0))
                        {
                            unsatisfied++;
                            int pa = partOf[tris[f * 3]], pb = partOf[tris[g * 3]];
                            string ck = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}~{1} ({2}-face edge)", partNames[Math.Min(pa, pb)], partNames[Math.Max(pa, pb)], fEdgeFaces[key].Count);
                            conflicts[ck] = conflicts.TryGetValue(ck, out int cc) ? cc + 1 : 1;
                        }
                    }
                }
                bool orientable = !(unsatisfied > 0 && unsatisfied * 20 > sameBefore && ones > 0 && ones < isl.Count);
                // THE REPAIR, on accepted sheets only: a face's colour becomes the one most of its own edges support (the
                // bridge case, RepairParity). Each recolouring strictly lowers the sheet's unsatisfied count, so the count
                // reported after it can only be lower than the walk's.
                int repaired = 0, unsatisfiedAfter = unsatisfied;
                if (orientable && unsatisfied > 0 && ones > 0 && ones < isl.Count)
                {
                    repaired = RepairParity(parityOf, isl, sheetEdges);
                    if (repaired > 0)
                    {
                        ones = 0; foreach (int f in isl) ones += parityOf[f];
                        unsatisfiedAfter = 0; foreach (var ed in sheetEdges) if ((parityOf[ed.a] ^ parityOf[ed.b]) != (ed.same ? 1 : 0)) unsatisfiedAfter++;
                    }
                }
                islandConflict[ii] = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} of {1} edges same-way, {2} unsatisfied after{3}", sameBefore, twoFaceEdges, unsatisfied,
                    repaired > 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, " ({0} recoloured, {1} left)", repaired, unsatisfiedAfter) : "");
                if (conflicts.Count > 0)   // the reader's next question is WHERE: the four heaviest part pairs
                    islandConflict[ii] += " at " + string.Join(", ", conflicts.OrderByDescending(kv => kv.Value).Take(4).Select(kv => kv.Key + " ×" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                // NOT ORIENTABLE BY TRAVERSAL (2026-09-17, the Teutonic's propellers): a blade renders right yet 32 of its
                // 1,287 edges are walked the same way by both faces, and after the parity assignment 138 edges are still
                // unsatisfied — the surface has odd cycles (fins, fillets, a twisted rim) and no winding satisfies it. The
                // majority rule then turned 198 faces per blade, jagged holes at every tip. Every real hull, deck and boat
                // sheet measured reaches exactly 0 unsatisfied edges; anything above is a guess, and a guess is not made.
                // "0 unsatisfied" was the first rule; the SS Romanic's 41,799-face hull reached 1 unsatisfied of 92 same-way
                // edges (one stray edge in 59,000) and the whole hull was refused. Tolerance: the pass must resolve at least
                // 95 % of the same-way edges — a blade (138 left of 32) is still refused, one stray edge is not.
                if (!orientable) { islandsNotOrientable++; notOrientable[ii] = true; islandConflict[ii] += " — not orientable, kept as authored"; }
                else if (ones > 0 && ones < isl.Count)
                {
                    int minor = ones * 2 <= isl.Count ? 1 : 0;
                    // SEEN FROM ABOVE BEFORE RECOLOURED (2026-09-24, the Wespe's deck plating round the hatch, after the
                    // user's regrouping): the hull sheet, 10,713 faces, 2-colourable, walked to a 255-face minority that
                    // the size rule turned whole - the deck strip round the hatch among them, 146 ray cells of deck
                    // see-through from above. Measured from far outside the model, 22 of the 255 are exposed on their
                    // authored front (the deck strip) and 6 on their back; the 89 majority faces across the seam are all
                    // exposed on their authored front. Both sides are right as authored; what joins them is a game rip's
                    // join (a deck welded to the bottom edge of the wall above it, a deck top abutting a ceiling in one
                    // plane), which no winding satisfies and which the size rule "satisfied" by turning the smaller side.
                    // No local reading of the seam tells a join from an error - a deck top meeting a ceiling in one plane
                    // looks exactly like a reversed patch (a seam classifier was tried and measured wrong) - so the
                    // evidence is the one the census uses: the view from above, against the WHOLE model. Every level face
                    // of both classes is asked whether anything sits above it; the recolouring that leaves the most
                    // exposed faces showing their front wins, and on a tie the size rule stands. A reversed patch in a
                    // plate shows its back to the sky and is turned as before; a deck welded to the walls above it shows
                    // its front and stays. Only the MINORITY is asked, and only ever to be kept: turning the majority on the
                    // same evidence was tried and measured wrong on the frigate's boats - an open boat shows its backs to
                    // the sky as authored, and the majority rule's assumption that the larger side is right stands.
                    int minFront = 0, minBack = 0;
                    foreach (int f in isl)
                    {
                        if (parityOf[f] != minor) continue;
                        Vec3 nf = FaceNormal(f); double nl = FLen(nf); if (nl < 1e-12 || Math.Abs(nf.Y) < 0.5 * nl) continue;
                        if (!ExposedFromAbove(f)) continue;
                        if (nf.Y > 0) minFront++; else minBack++;
                    }
                    // A vertical wall can be the same authored join as a deck. The Protected Cruiser's stair wall
                    // belonged to the minority of a folded sheet and was turned inward before the direction pass.
                    // Only exposed broadside faces vote, by area; an inward patch shows its back and still flips.
                    double sideFrontArea = 0, sideBackArea = 0; int sideFronts = 0, sideBacks = 0;
                    if (minBack >= minFront) foreach (int f in isl)
                    {
                        if (parityOf[f] != minor) continue;
                        Vec3 nf = FaceNormal(f); double nl = FLen(nf), nw = Horizontal(nf, widthAxis);
                        if (nl < 1e-12 || Math.Abs(nw) < 0.5 * nl) continue;
                        Vec3 c = FScale(FAdd(FAdd(P(f, 0), P(f, 1)), P(f, 2)), 1.0 / 3.0);
                        double side = Horizontal(c, widthAxis) - centreW;
                        if (Math.Abs(side) < 1e-9 || !ExposedFromSide(f, widthAxis, side > 0)) continue;
                        if (nw * side > 0) { sideFrontArea += nl; sideFronts++; }
                        else { sideBackArea += nl; sideBacks++; }
                    }
                    bool sideJoin = sideFrontArea > 0 && sideFrontArea >= 3 * sideBackArea;
                    if (minBack >= minFront && !sideJoin)
                    {
                        foreach (int f in isl) if (parityOf[f] == minor) flip[f] = true;
                        islandsMadeConsistent++;
                    }
                    else
                    {
                        joinMinor[ii] = minor;
                        if (sideJoin)
                        {
                            sideJoinsKept++;
                            islandConflict[ii] += string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                " — seen from the side the minority shows {0} fronts and {1} backs, at least 3:1 by area: a join, left as authored", sideFronts, sideBacks);
                        }
                        else
                        {
                            fromAboveKept++;
                            islandConflict[ii] += string.Format(System.Globalization.CultureInfo.InvariantCulture, " — seen from above the minority shows its front ({0} up-facing exposed, {1} down-facing): a join, not an error, left as authored", minFront, minBack);
                        }
                    }
                }
            }

            fEdgeFaces = null; edgeSame = null;   // likewise: the edge tables have no reader after the sheets
            Mark("sheets");
        }
    }
}
