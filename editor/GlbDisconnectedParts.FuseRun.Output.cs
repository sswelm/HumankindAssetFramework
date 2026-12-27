// GlbDisconnectedParts.FuseRun.Output.cs — the end of a fuse run (GlbDisconnectedParts.FuseRun.cs): the report lines, stage 6
// (normals) and stage 7 (the vertices written).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

public static partial class GlbDisconnectedParts
{
    sealed partial class FuseRun
    {
        void Report()
        {
            {
                // the sheets the deck-wound-down rule turned (each marked where its verdict was final)
                int decksTurned = 0; foreach (bool turnedDeck in deckDownSheet) if (turnedDeck) decksTurned++;
                if (decksTurned > 0) plan.DeckDownLine = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "decks wound down: {0} level sheet(s) facing down were turned up - their backs lay open to the sky with the model beneath them", decksTurned);
            }
            for (int f = 0; f < faceCount; f++) if (flip[f] && !drop[f]) result.FacesRewound++;
            // MIRRORED PARTS STILL REVERSED (option off; review of the first cut, 2026-11-24). Counting the parts the box would
            // un-reverse said "846 parts face inward" for parts the passes above had already turned back: two mirrored closed
            // boxes were announced as see-through in an output byte-identical to the box-on one. What can be see-through is a
            // face the gather reversed and nothing turned back - flip false - on a part the box would un-reverse.
            // A doubled pair contributes to the part's output face count. Its faces show from both sides, so they
            // contribute nothing to the reversed count. Exclude flat and dropped faces from both counts.
            if (boxWouldUnreverse != null)
            {
                var facesOfPart = new int[partNames.Count]; var stillOfPart = new int[partNames.Count];
                for (int f = 0; f < faceCount; f++)
                {
                    int pp = partOf[tris[f * 3]];
                    if (!boxWouldUnreverse[pp] || drop[f] || !(FaceArea(f, pos) > 0)) continue;
                    facesOfPart[pp]++;
                    if (!flip[f] && !twinFace[f]) stillOfPart[pp]++;
                }
                for (int pp = 0; pp < facesOfPart.Length; pp++)
                {
                    plan.MirroredStillFaces += stillOfPart[pp];
                    if ((long)stillOfPart[pp] * 2 > facesOfPart[pp]) plan.MirroredStillParts++;
                }
                if (ownVerdictOff)
                {
                    result.MirroredStillReversedParts = plan.MirroredStillParts;
                    result.MirroredStillReversedFaces = plan.MirroredStillFaces;
                    if (plan.MirroredStillFaces > 0)
                        result.Warnings.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "{0} of {1} mirrored part(s) that touch plain parts disagree with them: this file stores its mirrored parts already facing outward. {2} mirrored face(s) are still reversed in the output (see-through), and {3} part(s) have a majority of reversed faces. Try 'Check mirrored parts' and fuse again.",
                            plan.MirroredJudgedUndo, plan.MirroredJudgedUndo + plan.MirroredJudgedKeep, plan.MirroredStillFaces, plan.MirroredStillParts));
                }
            }
            // ...and the same count for the parts whose own normals say they are stored facing outward, in a file with no
            // plain part (see 3b): what the box would un-reverse there.
            if (normalsWouldUnreverse != null)
            {
                var facesOfPart = new int[partNames.Count]; var stillOfPart = new int[partNames.Count];
                for (int f = 0; f < faceCount; f++)
                {
                    int pp = partOf[tris[f * 3]];
                    if (!normalsWouldUnreverse[pp] || drop[f] || !(FaceArea(f, pos) > 0)) continue;
                    facesOfPart[pp]++;
                    if (!flip[f] && !twinFace[f]) stillOfPart[pp]++;
                }
                int stillParts = 0, stillFaces = 0;
                for (int pp = 0; pp < facesOfPart.Length; pp++)
                {
                    stillFaces += stillOfPart[pp];
                    if ((long)stillOfPart[pp] * 2 > facesOfPart[pp]) stillParts++;
                }
                result.MirroredStillReversedParts = stillParts; result.MirroredStillReversedFaces = stillFaces;
                if (stillFaces > 0) result.Warnings.Add(MirroredNormalsWarning(result.MirroredCheckWouldUndo, stillFaces, stillParts));
            }
            // per PART: how many of its faces were turned — the reader's question after "why does my port side still render
            // inside out" is which part the pass left alone (2026-09-18, the Romanic's group D)
        
            {
                var facesOf = new int[picked.Count]; var turnedOf = new int[picked.Count];
                for (int f = 0; f < faceCount; f++) { if (drop[f]) continue; int pp = partOf[tris[f * 3]]; facesOf[pp]++; if (flip[f]) turnedOf[pp]++; }   // of the faces WRITTEN: a hidden twin left out is in neither number
                rewoundByPart = "rewound by part: " + string.Join("; ", Enumerable.Range(0, picked.Count).Select(pp => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1}/{2}", partNames[pp], turnedOf[pp], facesOf[pp])));
            }
            // the largest islands, so a reader can see WHAT was judged (faces, boundary share, how many faces the majority
            // rule turned) — the Teutonic's hole was a 1,613-face minority inside a 4,013-face island. Details[0] stays
            // the one-line summary (the Workshop's status reads it); this is Details[1].
        
            {
                var rows = new List<string>();
                // (third review: ordered by the faces WRITTEN, and the parts counted over them - a sheet all of whose faces were
                // left out stood among the six largest as "0 faces ... parts: House ×2")
                var writtenOf = new int[sheets.Count];
                for (int i = 0; i < sheets.Count; i++) foreach (int f in sheets[i]) if (!drop[f]) writtenOf[i]++;
                foreach (int ii in Enumerable.Range(0, sheets.Count).OrderByDescending(i => writtenOf[i]))
                {
                    List<int> isl = sheets[ii];
                    var keys = new HashSet<long>(PairKeyComparer.Instance); int boundary = 0, turned = 0;
                    foreach (int f in isl) { if (flip[f]) turned++; for (int e = 0; e < 3; e++) { long key = fEdgeKeys[f * 3 + e]; if (key < 0) continue; keys.Add(key); if (partner[f * 3 + e] < 0) boundary++; } }
                    // WHICH PARTS make up the sheet (2026-09-19, the Romanic's bridge deck: a 39-face roof region welded into a
                    // deckhouse sheet took the deckhouse's verdict — the reader needs to see the mixture): the heaviest four
                    var byPart = new Dictionary<int, int>();
                    foreach (int f in isl) { if (drop[f]) continue; int pp = partOf[tris[f * 3]]; byPart[pp] = byPart.TryGetValue(pp, out int pc) ? pc + 1 : 1; }
                    string parts = string.Join(", ", byPart.OrderByDescending(kv => kv.Value).Take(4).Select(kv => partNames[kv.Key] + " ×" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                                 + (byPart.Count > 4 ? ", +" + (byPart.Count - 4).ToString(System.Globalization.CultureInfo.InvariantCulture) + " more" : "");
                    if (byPart.Count == 0) parts = "none written";
                    int leftOut = 0; foreach (int f in isl) if (drop[f]) { leftOut++; if (flip[f]) turned--; }   // the row counts the faces WRITTEN, as the lines above do
                    string line = string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} faces ({1:0}% boundary, {2}, {3} rewound; {4}) — parts: {5}" + (leftOut > 0 ? " — " + leftOut.ToString(System.Globalization.CultureInfo.InvariantCulture) + " more left out as hidden twins" : ""), isl.Count - leftOut, keys.Count > 0 ? 100.0 * boundary / keys.Count : 100.0, islandRule[ii], turned, islandConflict[ii], parts);
                    result.IslandLines.Add(line);   // all of them, for the report (review of 0097bd5: the report promised every island and carried six)
                    if (rows.Count < 6) rows.Add(line);
                }
                largestIslands = "largest islands: " + string.Join("; ", rows);
            }

            Mark("report");
        }

        // 6) vertex normals follow the final winding
        void SignVertexNormals()
        {
            incident = new List<int>[pos.Count];
            for (int f = 0; f < faceCount; f++) if (!drop[f]) for (int c = 0; c < 3; c++) { int v = tris[f * 3 + c]; (incident[v] ?? (incident[v] = new List<int>())).Add(f); }   // a face left out shapes no normal and keeps no vertex
            // The authored normal is kept (its smoothing is the artist's) with its SIGN chosen to agree with the final winding:
            // the sum of the incident faces' geometric normals. "Negate it when every incident face was flipped" was the
            // first rule, and it assumed the authored normal agreed with the authored winding — a mirrored instance (the
            // Romanic's whole port side) ships normals pointing UP over a winding that renders DOWN, so turning the winding
            // right and negating the normal left the deck lit from below (2026-09-18: visible from above at last, and dark).
            finalNormal = new Vec3[pos.Count];
            for (int v = 0; v < pos.Count; v++)
            {
                List<int> faces = incident[v];
                var acc = new Vec3 { X = 0, Y = 0, Z = 0 };
                if (faces != null) foreach (int f in faces) acc = FAdd(acc, FaceNormal(f));
                Vec3? authored = nrm[v];
                if (authored.HasValue && FLen(acc) > 1e-18) finalNormal[v] = FDot(authored.Value, acc) < 0 ? FScale(authored.Value, -1.0) : authored.Value;
                else if (authored.HasValue) { int flipped = 0; if (faces != null) foreach (int f in faces) if (flip[f]) flipped++; finalNormal[v] = faces != null && flipped == faces.Count ? FScale(authored.Value, -1.0) : authored.Value; }   // degenerate fan: the old rule
                else finalNormal[v] = FLen(acc) > 1e-18 ? FUnit(acc) : new Vec3 { X = 0, Y = 1, Z = 0 };
            }
            nrm = null;
        }

        // A CORNER'S NORMAL FOLLOWS ITS OWN FACE (2026-12-25, the Heavy Xebec's lateen sails; user: "after fusion some of
        // the vertices seem to get reverse lighting on the sail"). The sign above is ONE per vertex, by the sum of its
        // faces - and a vertex can be shared by faces that end up facing opposite ways. Each of that ship's sails is a
        // thin pillow, two skins a hair apart authored facing EACH OTHER, pinched shut at the tack and the clew: there
        // the two skins' last triangles lie in one place, wound opposite ways, a doubled pair, and each shares two of
        // its three vertices with the next face of its own skin. The direction pass turned the pillow's 428 faces
        // outward; the pair kept its authored winding, as a pair wound both ways does; and at the two shared vertices
        // the larger tip outvoted its neighbour. That neighbour was written with the normal of the far side at two of
        // its three corners: 12 such faces over the three sails, a triangle at each end of every foot lit from behind
        // (drawn with back faces culled, as the editor's previews and the game draw: 1,293 of 179,634 sail pixels from
        // either side). Turning the pair with its skins instead was tried and withdrawn the same day: over the 56 fused
        // models on the user's disk it turned doubled faces on 25 (9,229 on HMS Roberts), moved what the hidden-twin
        // pass leaves out on 9, and on a model whose every face is doubled it turns which copy - which material - shows.
        // So the winding stays and the NORMAL is given per corner: a corner whose vertex normal points more than 120
        // degrees away from its own face's final winding carries that normal turned over, on an output vertex of its
        // own. Short of that the corner is left alone: a normal near a right angle to its face is what a smooth normal
        // on a sharp crease looks like from both of its faces, and turning one side over would cut the crease in two
        // (of the corners with a normal behind their face in those 25 models, 40,836 are beyond 120 degrees - 29,159
        // of them within 26 degrees of dead opposite - and 25,568 short of it). Over the 56 models every face stays
        // where it was, wound as it was; 48 change, by 45,456 corners in all, and the corners of faces with any area
        // to speak of that stand beyond 120 degrees go from 30,997 to 2, both within rounding of the line.
        // Not only where the passes turned part of a vertex's faces: the rule above already reads the final winding and
        // nothing else (a mirrored instance ships normals against its winding), and a face drawn with a normal that
        // looks behind it is lit from behind whoever wound it. The report says how many corners are of which kind.
        // A BOX, OFF BY DEFAULT (the same day; user: "can't you just make an checkbox option?"). Always on, the change
        // moved the fused vertex count of 52 of the 61 Workshop goldens, each to be captured again by hand in Unity.
        // The corners are counted and reported either way; they are turned over only with `cornerNormals` (the Fuser's
        // "Fix corners lit from behind"). Without it the fuse writes the file it always wrote, byte for byte.
        // A NEEDLE HAS NO SIDE (review of the first cut, before its push). Three vertices in a line under a node that
        // scales come through the matrix a rounding apart, and the cross product of the two edges is then some 1e-20
        // long and looks anywhere: too short to sign its vertex above, long enough to stand "more than 120 degrees"
        // from it. On one model 32 corners of 11 such faces were turned over and 17 vertices were left in the file that
        // no face named. Two tests, each with its own reason. A face too small to sign its vertex above (the same
        // 1e-18) does not overrule it: with that, a vertex whose every corner is turned over cannot exist - the faces
        // that would do it are the faces whose sum gave the vertex its sign - and no vertex is written unnamed. And a
        // face a million times longer than it is high has no side: its normal is the rounding of its vertices, in
        // doubles here and more so in the floats that are written. (Tried first, on the reviewer's word and mine: the
        // height against the fuse's own rounding, a millionth of the GROUP. On a finely modelled ship of 527,704
        // faces in groups 2 to 16 long that put well-shaped faces under the line, and 2,470 corners of real faces
        // stayed lit from behind where the unguarded rule had left none. A needle is a shape, not a size.)
        void TurnCornerNormals()
        {
            otherSide = null;   // per face corner: the corner carries its vertex's normal turned over
            byte[] turnedInPart = null;   // per vertex, once: 1 = the passes turned some of its written faces and not others, 2 = all or none
            int cornersOtherSide = 0, facesOtherSide = 0, cornersOfPartTurned = 0;
            for (int f = 0; f < faceCount; f++)
            {
                if (drop[f]) continue;
                Vec3 faceNormal = FaceNormal(f); double faceLength = FLen(faceNormal);
                double longestEdge = Math.Max(FLen(FSub(P(f, 1), P(f, 0))), Math.Max(FLen(FSub(P(f, 2), P(f, 1))), FLen(FSub(P(f, 0), P(f, 2)))));
                if (!(faceLength > 1e-18) || !(faceLength > 1e-6 * longestEdge * longestEdge)) continue;
                bool any = false;
                for (int c = 0; c < 3; c++)
                {
                    int v = tris[f * 3 + c]; Vec3 n = finalNormal[v]; double length = FLen(n);
                    if (!(length > 1e-18) || !(FDot(n, faceNormal) < -0.5 * length * faceLength)) continue;
                    if (otherSide == null) { otherSide = new bool[3 * faceCount]; turnedInPart = new byte[pos.Count]; }
                    otherSide[f * 3 + c] = true; cornersOtherSide++; any = true;
                    // did the passes turn some of this vertex's written faces and not others? Asked once per vertex: at the
                    // hub of a fan every corner would walk every face again (120,000 faces: 23 s where master took 18 ms)
                    if (turnedInPart[v] == 0)
                    {
                        bool turned = false, kept = false;
                        foreach (int g in incident[v]) { if (flip[g]) turned = true; else kept = true; }
                        turnedInPart[v] = (byte)(turned && kept ? 1 : 2);
                    }
                    if (turnedInPart[v] == 1) cornersOfPartTurned++;
                }
                if (any) facesOtherSide++;
            }
            if (cornersOtherSide > 0) plan.CornerNormalsLine = string.Format(System.Globalization.CultureInfo.InvariantCulture, cornerNormals
                ? "normals: {0} corner(s) of {1} face(s) carry their vertex's normal turned over - it stood more than 120 degrees from the face, which would be lit from behind ({2} at a vertex the winding passes turned some faces of and not others, {3} that stood so in the source)"
                : "normals: {0} corner(s) of {1} face(s) are written with a normal more than 120 degrees from their face and are lit from behind ({2} at a vertex the winding passes turned some faces of and not others, {3} that stood so in the source) - tick 'Fix corners lit from behind' and fuse again to give each a normal of its own",
                cornersOtherSide, facesOtherSide, cornersOfPartTurned, cornersOtherSide - cornersOfPartTurned);
            if (!cornerNormals) otherSide = null;   // counted, reported, and written as they always were

            Mark("normals");
        }

        // 7) output vertices: one per welded class + material + matching UV + matching normal; one primitive per material
        void EmitVertices()
        {
            primitiveOf = new Dictionary<int, FusePrimitive>();
            vertexMap = new int[pos.Count];
            vertexMapOther = null;   // the output vertex that carries v's normal turned over (see "a corner's normal follows its own face"); -1 where no corner asks for it
            // (class, material) -> representative original vertices already emitted. A representative that stands for its
            // vertex with the normal turned over is held as ~v (negative): only the second pass below adds those.
            reps = new Dictionary<long, List<int>>(PairKeyComparer.Instance);
            for (int v = 0; v < pos.Count; v++)
            {
                if (incident[v] == null) { vertexMap[v] = -1; continue; }   // unreferenced source vertex: dropped
                vertexMap[v] = EmitVertex(v, false);
            }
            if (otherSide != null)
            {
                // ...then the turned-over normals, after every vertex the file had before, so a fused part without one is
                // written as it always was
                vertexMapOther = new int[pos.Count]; for (int v = 0; v < pos.Count; v++) vertexMapOther[v] = -1;
                var wanted = new bool[pos.Count];
                for (int k = 0; k < otherSide.Length; k++) if (otherSide[k]) wanted[tris[k]] = true;
                for (int v = 0; v < pos.Count; v++) if (wanted[v]) vertexMapOther[v] = EmitVertex(v, true);
            }
            for (int f = 0; f < faceCount; f++)
            {
                if (drop[f]) continue;
                FusePrimitive prim = primitiveOf[mat[tris[f * 3]]];
                int i0 = OutputVertex(f, 0), i1 = OutputVertex(f, 1), i2 = OutputVertex(f, 2);
                if (flip[f]) { int t = i1; i1 = i2; i2 = t; }
                prim.Indices.Add((uint)i0); prim.Indices.Add((uint)i1); prim.Indices.Add((uint)i2);
                result.OutputTriangles++;
            }
            if (result.OutputTriangles + result.HiddenFacesRemoved != result.SourceTriangles)
                throw new InvalidDataException("Triangle preservation check failed: source " + result.SourceTriangles + ", output " + result.OutputTriangles + ", hidden twins left out " + result.HiddenFacesRemoved + ".");
            foreach (FusePrimitive prim in primitiveOf.Values) result.VerticesAfter += prim.Positions.Count / 3;

            Mark("vertices");
        }

        bool ExtrasSame(int a, int b)   // every extra attribute carried by both within 1e-4, or by neither
        {
            for (int k = 0; k < extraNames.Count; k++)
            {
                List<bool> has = extraHas[k];
                if (!has[a] && !has[b]) continue;
                if (!has[a] || !has[b]) return false;
                List<double> values = extraValues[k]; int comps = extraComps[k];
                for (int c = 0; c < comps; c++) if (Math.Abs(values[a * comps + c] - values[b * comps + c]) >= 1e-4) return false;
            }
            return true;
        }

        int EmitVertex(int v, bool turnedOver)
        {
            int material = mat[v];
            if (!primitiveOf.TryGetValue(material, out FusePrimitive prim)) primitiveOf.Add(material, prim = new FusePrimitive { Material = material });
            long groupKey = ((long)classes[v] << 32) | (uint)(material + 1);
            if (!reps.TryGetValue(groupKey, out List<int> group)) reps.Add(groupKey, group = new List<int>());
            Vec3 nn = turnedOver ? FScale(finalNormal[v], -1.0) : finalNormal[v];
            foreach (int held in group)
            {
                int r = held < 0 ? ~held : held;
                Vec3 rn = held < 0 ? FScale(finalNormal[r], -1.0) : finalNormal[r];
                bool uvSame = (!hasUv[v] && !hasUv[r]) || (hasUv[v] && hasUv[r] && Math.Abs(uv[2 * v] - uv[2 * r]) < 1e-4 && Math.Abs(uv[2 * v + 1] - uv[2 * r + 1]) < 1e-4);
                bool shiftSame = layerShift == null || (layerShift[3 * v] == layerShift[3 * r] && layerShift[3 * v + 1] == layerShift[3 * r + 1] && layerShift[3 * v + 2] == layerShift[3 * r + 2]);   // a lifted vertex and one that stayed are two places now
                if (uvSame && shiftSame && FDot(nn, rn) > 0.999 && ExtrasSame(v, r)) return held < 0 ? vertexMapOther[r] : vertexMap[r];
            }
            group.Add(turnedOver ? ~v : v);
            int index = prim.Positions.Count / 3;
            Vec3 p = pos[v];
            prim.Positions.Add((float)p.X); prim.Positions.Add((float)p.Y); prim.Positions.Add((float)p.Z);
            prim.Normals.Add((float)nn.X); prim.Normals.Add((float)nn.Y); prim.Normals.Add((float)nn.Z);
            // a vertex from a part without UVs is padded (0,0) — the primitive used to drop TEXCOORD_0 for EVERY part of the
            // material when one contributor lacked it (review of 82088d4); only a primitive no vertex of which had UVs ships without
            if (hasUv[v]) { prim.Uvs.Add((float)uv[2 * v]); prim.Uvs.Add((float)uv[2 * v + 1]); prim.UvSeen = true; } else { prim.Uvs.Add(0f); prim.Uvs.Add(0f); }
            for (int k = 0; k < extraNames.Count; k++)
            {
                if (!prim.Extras.TryGetValue(extraNames[k], out List<float> list)) prim.Extras.Add(extraNames[k], list = new List<float>());
                bool carried = extraHas[k][v]; List<double> values = extraValues[k]; int comps = extraComps[k];
                if (carried) prim.ExtrasSeen.Add(extraNames[k]);
                // a vertex from a part without the attribute: white for a colour, zero for anything else
                for (int c = 0; c < comps; c++) list.Add(carried ? (float)values[v * comps + c] : extraNames[k].StartsWith("COLOR_", StringComparison.Ordinal) ? 1f : 0f);
            }
            return index;
        }

        int OutputVertex(int f, int c) { int v = tris[f * 3 + c]; return otherSide != null && otherSide[f * 3 + c] ? vertexMapOther[v] : vertexMap[v]; }

        void FillPlan()
        {
            plan.Primitives = primitiveOf; plan.ExtraNames = extraNames; plan.ExtraComps = extraComps; plan.Picked = picked; plan.FusedMeshes = fusedMeshes;
            plan.BaseName = string.IsNullOrEmpty(fusedName) ? partNames[0] + "_Fused" : fusedName;
            plan.Weld = weld; plan.WeldFraction = weldFraction; plan.Longest = longest;
            plan.MadeConsistent = islandsMadeConsistent; plan.OpenJudged = openJudged; plan.OpenReversed = openReversed; plan.ClosedReversed = closedReversed;
            plan.FaceCount = faceCount - result.HiddenFacesRemoved; plan.CollapsedFaces = collapsedFaces; plan.NotOrientable = islandsNotOrientable;
            plan.LargestIslands = largestIslands; plan.StitchedLine = stitchedLine; plan.RewoundByPart = rewoundByPart;
            plan.Timing = string.Join("; ", timing);
            plan.FrameLine = string.Format(System.Globalization.CultureInfo.InvariantCulture, "frame: length along {0}, side centre {1:0.##}, belly height {2:0.##} (the model's, fused or not)", lengthAxis == 0 ? "X" : "Z", centreW, bellyY);
        }
    }
}
