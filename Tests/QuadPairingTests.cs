using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The Factory's "Pack mesh for the game" (editor/QuadPairing.cs, 2026-12-24): the port of the SDK's quad pass, the
    // order that makes it pair more triangles, the merge of exact-copy vertices, and the guard that keeps a mesh as it
    // was whenever the result is not smaller or does not draw the same triangles. Model Factory's second box of that
    // day, "Disable in game", is checked at the end by its wiring.
    public class QuadPairingTests
    {
        // ---- the port of the SDK's pass -------------------------------------------------------------------------

        [Fact]
        public void The_port_counts_what_the_SDK_stored_for_three_baked_meshes()
        {
            // Tests/sdk_quad_counts.txt: real index lists beside the quadCount the SDK wrote into the baked skeleton
            var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "sdk_quad_counts.txt")).Where(l => !l.StartsWith("#")).ToArray();
            Assert.Equal(6, lines.Length);
            int meshes = 0;
            for (int i = 0; i < lines.Length; i += 2)
            {
                var head = lines[i].Split(' ');
                Assert.Equal("mesh", head[0]);
                int verts = int.Parse(head[3]), sdkQuads = int.Parse(head[5]);
                int[] tris = lines[i + 1].Split(' ').Select(int.Parse).ToArray();
                Assert.True(QuadPairing.GameQuads(verts, tris) == sdkQuads, $"{head[1]}: the port counts {QuadPairing.GameQuads(verts, tris)}, the SDK stored {sdkQuads}");
                meshes++;
                // and on real meshes the new order is never worse, draws the same triangles, and is what was predicted
                var r = QuadPairing.Reorder(verts, tris);
                Assert.True(r.QuadsAfter <= r.QuadsBefore);
                Assert.Equal(sdkQuads, r.QuadsBefore);
                Assert.True(r.NotDrawnAfter <= r.NotDrawnBefore);
                Assert.Equal(Sorted(tris), Sorted(r.Triangles));
                if (r.Applied) Assert.Equal(r.QuadsAfter, QuadPairing.GameQuads(verts, r.Triangles));
            }
            Assert.Equal(3, meshes);
        }

        [Fact]
        public void A_pair_is_one_quad_drawn_as_a_strip_and_a_lone_triangle_carries_the_cut_mark()
        {
            int[] pair = { 0, 1, 2,  2, 1, 3 };                       // share the edge 1-2, facing the same way
            Assert.Equal(new[] { 0, 1, 2, 3 }, QuadPairing.GameQuadList(4, pair));   // (0,1,2) and (2,1,3)
            Assert.Equal(0, QuadPairing.NotDrawn(pair, QuadPairing.GameQuadList(4, pair)));
            int[] lone = { 0, 1, 2 };
            Assert.Equal(new[] { 0, 1, 2, QuadPairing.CutStripIndex }, QuadPairing.GameQuadList(3, lone));
            Assert.Equal(0, QuadPairing.NotDrawn(lone, QuadPairing.GameQuadList(3, lone)));
            Assert.Empty(QuadPairing.GameQuadList(0, new int[0]));
            // each of the three edges of the first triangle: the first triangle is always drawn as stored
            foreach (var first in new[] { new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 0, 1, 2 } })
            {
                int[] t = first.Concat(new[] { 2, 1, 3 }).ToArray();
                Assert.Equal(1, QuadPairing.GameQuads(4, t));
                Assert.Equal(0, QuadPairing.NotDrawn(t, QuadPairing.GameQuadList(4, t)));
            }
        }

        [Fact]
        public void The_pass_takes_the_lowest_later_triangle_whatever_a_later_one_needed()
        {
            // a strip of four: A-B-C-D. Stored B, C, A, D: B takes C (the lowest that shares an edge), A and D stay alone
            int[] a = { 0, 1, 2 }, b = { 2, 1, 3 }, c = { 2, 3, 4 }, d = { 4, 3, 5 };
            int[] stored = b.Concat(c).Concat(a).Concat(d).ToArray();
            Assert.Equal(3, QuadPairing.GameQuads(6, stored));
            var r = QuadPairing.Reorder(6, stored);
            Assert.True(r.Applied);
            Assert.Equal(2, r.QuadsAfter);
            Assert.Equal(2, r.Pairs);
            Assert.Equal(2, QuadPairing.GameQuads(6, r.Triangles));
            Assert.Equal(Sorted(stored), Sorted(r.Triangles));           // the same triangles, corner for corner
            Assert.Equal(0, r.NotDrawnAfter);
            Assert.True(r.Maximum);
        }

        [Fact]
        public void The_SDK_flips_a_partner_that_faces_the_other_way_and_the_new_order_never_makes_such_a_pair()
        {
            // two triangles on the edge 1-2 that both run it the same way: the second faces the other side
            int[] t = { 0, 1, 2,  1, 2, 3 };
            var quads = QuadPairing.GameQuadList(4, t);
            Assert.Equal(4, quads.Length);                               // the SDK pairs them all the same
            Assert.Equal(1, QuadPairing.NotDrawn(t, quads));             // and draws (2,1,3) where the mesh says (1,2,3)
            var r = QuadPairing.Reorder(4, t);
            Assert.Equal(0, r.Pairs);                                    // not a pair of ours
            Assert.False(r.Applied);                                     // nothing to gain: the stored order stays
            Assert.Same(t, r.Triangles);
        }

        [Fact]
        public void A_triangle_and_its_own_back_are_not_a_pair()
        {
            int[] t = { 0, 1, 2,  2, 1, 0 };                             // the same three corners, turned over
            var r = QuadPairing.Reorder(3, t);
            Assert.Equal(0, r.Pairs);
            Assert.False(r.Applied);
        }

        [Fact]
        public void A_degenerate_triangle_swallows_a_real_one_in_the_SDK_whatever_the_order_and_the_guard_counts_it()
        {
            // (0,0,1) stored first takes (0,1,2) as its partner; the quad is refused as degenerate and (0,1,2) is gone
            int[] lost = { 0, 0, 1,  0, 1, 2 };
            Assert.Empty(QuadPairing.GameQuadList(3, lost));
            Assert.Equal(1, QuadPairing.NotDrawn(lost, QuadPairing.GameQuadList(3, lost)));
            // the other way round the real one takes the degenerate one, and the quad is refused all the same
            int[] turned = { 0, 1, 2,  0, 0, 1 };
            Assert.Empty(QuadPairing.GameQuadList(3, turned));
            // beside two scattered strips the order gains, and it does not make the loss worse
            int[] Strip(int o) => new[] { o + 2, o + 1, o + 3,  o + 2, o + 3, o + 4,  o, o + 1, o + 2,  o + 4, o + 3, o + 5 };   // B, C, A, D
            int[] t = lost.Concat(Strip(10)).Concat(Strip(20)).ToArray();
            var r = QuadPairing.Reorder(26, t);
            Assert.Equal(6, r.QuadsBefore);                              // three a strip, none for the swallowed pair
            Assert.Equal(1, r.NotDrawnBefore);
            Assert.True(r.Applied);
            Assert.Equal(4, r.QuadsAfter);                               // two a strip
            Assert.Equal(1, r.NotDrawnAfter);
            int last = r.Triangles.Length - 3;
            Assert.Equal(new[] { 0, 0, 1 }, new[] { r.Triangles[last], r.Triangles[last + 1], r.Triangles[last + 2] });   // degenerate ones go last
        }

        [Fact]
        public void A_fourth_vertex_numbered_65535_is_the_cut_mark_and_the_guard_sees_the_lost_triangle()
        {
            // the SDK's cut mark is a plain index: a quad whose fourth vertex is vertex 65,535 loses its second triangle
            int big = 65536;
            int[] t = { 0, 1, 2,  2, 1, 65535 };
            var quads = QuadPairing.GameQuadList(big, t);
            Assert.Equal(new[] { 0, 1, 2, 65535 }, quads);
            Assert.Equal(1, QuadPairing.NotDrawn(t, quads));
        }

        // ---- the order ------------------------------------------------------------------------------------------

        [Fact]
        public void Shuffled_grids_with_split_corners_come_out_no_worse_and_draw_the_same_triangles()
        {
            var rng = new Random(20261224);
            int gained = 0;
            for (int round = 0; round < 40; round++)
            {
                int w = rng.Next(2, 9), h = rng.Next(2, 9);
                var tris = new List<int>();
                int verts = (w + 1) * (h + 1);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int a = y * (w + 1) + x, b = a + 1, c = a + w + 1, d = c + 1;
                        tris.AddRange(new[] { a, b, c,  c, b, d });
                    }
                // some corners get a vertex of their own (a seam or a hard edge): those triangles lose neighbours
                for (int i = 0; i < tris.Count; i++) if (rng.Next(6) == 0) tris[i] = verts++;
                // and the triangles are stored in a scattered order
                var order = Enumerable.Range(0, tris.Count / 3).OrderBy(_ => rng.Next()).ToArray();
                int[] stored = order.SelectMany(t => new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] }).ToArray();

                var r = QuadPairing.Reorder(verts, stored);
                Assert.True(r.Maximum);
                Assert.Equal(QuadPairing.GameQuads(verts, stored), r.QuadsBefore);
                Assert.True(r.QuadsAfter <= r.QuadsBefore);
                Assert.Equal(0, r.NotDrawnBefore);
                Assert.Equal(0, r.NotDrawnAfter);
                Assert.Equal(Sorted(stored), Sorted(r.Triangles));
                Assert.Equal(r.QuadsAfter, QuadPairing.GameQuads(verts, r.Triangles));
                if (r.Applied)
                {
                    gained++;
                    Assert.Equal(r.TriangleCount - r.Pairs, r.QuadsAfter);   // every pair of ours is a pair of the SDK's, and no other
                    // the pairs come first, two consecutive triangles each, and the SDK's quad i is exactly pair i
                    var quads = QuadPairing.GameQuadList(verts, r.Triangles);
                    for (int i = 0; i < r.Pairs; i++)
                    {
                        var pair = new HashSet<int>(r.Triangles.Skip(i * 6).Take(6));
                        Assert.Equal(4, pair.Count);
                        Assert.True(pair.SetEquals(quads.Skip(i * 4).Take(4)), $"round {round}: quad {i} is not the pair stored at triangles {i * 2} and {i * 2 + 1}");
                    }
                }
            }
            Assert.True(gained >= 20, $"only {gained} of 40 scattered grids gained");
        }

        [Fact]
        public void A_new_order_replaces_the_stored_one_only_for_fewer_quads_and_no_more_triangles_drawn_wrongly()
        {
            Assert.Null(QuadPairing.WhyNot(100, 99, 0, 0));
            Assert.Null(QuadPairing.WhyNot(100, 90, 3, 3));
            Assert.Null(QuadPairing.WhyNot(100, 90, 3, 1));
            Assert.Contains("already pairs as well", QuadPairing.WhyNot(100, 100, 0, 0));   // nothing gained: the bake stays byte for byte what it was
            Assert.Contains("already pairs as well", QuadPairing.WhyNot(100, 101, 0, 0));
            Assert.Contains("4 triangle(s) wrongly against 3", QuadPairing.WhyNot(100, 90, 3, 4));   // fewer quads never buy a triangle drawn wrongly
        }

        [Fact]
        public void The_matching_is_a_maximum_one_on_small_graphs_with_odd_cycles()
        {
            var rng = new Random(7);
            for (int round = 0; round < 400; round++)
            {
                int n = rng.Next(1, 11);
                var edges = new List<int[]>();
                for (int a = 0; a < n; a++)
                    for (int b = a + 1; b < n; b++)
                        if (rng.Next(100) < 35) edges.Add(new[] { a, b });
                Build(n, edges, out var start, out var adj);
                var mate = QuadPairing.MaximumMatching(n, start, adj, long.MaxValue, out bool maximum);
                Assert.True(maximum);
                int size = 0;
                for (int v = 0; v < n; v++)
                    if (mate[v] >= 0) { Assert.Equal(v, mate[mate[v]]); Assert.Contains(edges, e => (e[0] == v && e[1] == mate[v]) || (e[1] == v && e[0] == mate[v])); size++; }
                Assert.Equal(Brute(n, edges, 0, new bool[n]), size / 2);
            }
            // two triangles joined by a path: the path must cross both odd cycles
            var odd = new List<int[]> { new[] { 0, 1 }, new[] { 1, 2 }, new[] { 2, 0 }, new[] { 2, 3 }, new[] { 3, 4 }, new[] { 4, 5 }, new[] { 5, 6 }, new[] { 6, 4 }, new[] { 0, 7 }, new[] { 6, 8 }, new[] { 8, 9 } };
            Build(10, odd, out var s2, out var a2);
            var m2 = QuadPairing.MaximumMatching(10, s2, a2, long.MaxValue, out _);
            Assert.Equal(Brute(10, odd, 0, new bool[10]), m2.Count(x => x >= 0) / 2);
        }

        [Fact]
        public void The_matching_is_as_large_as_a_plain_reference_on_dense_and_on_mesh_like_graphs()
        {
            // the kernel's search resets only what it touched and drops the tree of a failed search; the reference below
            // does neither (Edmonds as it is usually written, every array reset for every root)
            var rng = new Random(99);
            for (int round = 0; round < 300; round++)
            {
                int n = rng.Next(2, 70);
                var edges = new List<int[]>();
                int kind = round % 3;
                if (kind == 0)        // any density
                {
                    int percent = rng.Next(2, 60);
                    for (int a = 0; a < n; a++) for (int b = a + 1; b < n; b++) if (rng.Next(100) < percent) edges.Add(new[] { a, b });
                }
                else if (kind == 1)   // at most three neighbours, as triangles have, with many odd cycles
                {
                    var deg = new int[n];
                    for (int tries = 0; tries < n * 4; tries++)
                    {
                        int a = rng.Next(n), b = rng.Next(n);
                        if (a == b || deg[a] >= 3 || deg[b] >= 3 || edges.Any(e => (e[0] == a && e[1] == b) || (e[0] == b && e[1] == a))) continue;
                        edges.Add(new[] { a, b }); deg[a]++; deg[b]++;
                    }
                }
                else                  // cliques joined by single edges: blossoms inside blossoms
                {
                    for (int a = 0; a < n; a++) for (int b = a + 1; b < n; b++) if (a / 5 == b / 5 || (b == a + 1 && rng.Next(3) == 0)) edges.Add(new[] { a, b });
                }
                Build(n, edges, out var start, out var adj);
                var mate = QuadPairing.MaximumMatching(n, start, adj, long.MaxValue, out bool maximum);
                Assert.True(maximum);
                for (int v = 0; v < n; v++) if (mate[v] >= 0) Assert.Equal(v, mate[mate[v]]);
                int reference = ReferenceMatching(n, start, adj);
                Assert.True(mate.Count(x => x >= 0) / 2 == reference, $"round {round} (kind {kind}, {n} vertices, {edges.Count} edges): {mate.Count(x => x >= 0) / 2} pairs, the reference finds {reference}");
            }
        }

        [Fact]
        public void A_search_out_of_budget_still_returns_pairs_that_are_real()
        {
            var rng = new Random(11);
            int n = 400;
            var edges = new List<int[]>();
            for (int i = 0; i < 900; i++) { int a = rng.Next(n), b = rng.Next(n); if (a != b) edges.Add(new[] { Math.Min(a, b), Math.Max(a, b) }); }
            edges = edges.GroupBy(e => e[0] * n + e[1]).Select(g => g.First()).ToList();
            Build(n, edges, out var start, out var adj);
            var full = QuadPairing.MaximumMatching(n, start, adj, long.MaxValue, out bool whole);
            var cut = QuadPairing.MaximumMatching(n, start, adj, 0, out bool wholeCut);
            Assert.True(whole);
            Assert.False(wholeCut);
            Assert.True(cut.Count(x => x >= 0) <= full.Count(x => x >= 0));
            for (int v = 0; v < n; v++) if (cut[v] >= 0) Assert.Equal(v, cut[cut[v]]);
        }

        // ---- the copies -----------------------------------------------------------------------------------------

        [Fact]
        public void Copies_are_merged_bit_for_bit_and_the_first_of_each_keeps_its_place()
        {
            float[] rec = { 1f, 2f,   3f, 4f,   1f, 2f,   0f, 5f,   -0f, 5f,   3f, 4f,   3f, 4.5f,   2f, 4f };
            var map = QuadPairing.WeldRecords(rec, 2, out var kept);
            // +0 and -0 are not the same bits: kept apart. A vertex that differs in its LAST float, or only in its first, is no copy.
            Assert.Equal(new[] { 0, 1, 0, 2, 3, 1, 4, 5 }, map);
            Assert.Equal(new[] { 0, 1, 3, 4, 6, 7 }, kept);
            float[] nan = { float.NaN, 1f,   float.NaN, 1f };
            QuadPairing.WeldRecords(nan, 2, out var keptNan);
            Assert.Single(keptNan);                                       // the same bits are the same vertex, a NaN too
        }

        [Fact]
        public void When_hashes_collide_the_comparison_decides_which_vertices_are_copies()
        {
            // every vertex in one bucket: the hash only narrows the search, `same` is the rule
            int[] value = { 5, 7, 5, 9, 7, 5, 9 };
            var map = QuadPairing.WeldMap(value.Length, v => 0L, (a, b) => value[a] == value[b], out var kept);
            Assert.Equal(new[] { 0, 1, 0, 2, 1, 0, 2 }, map);
            Assert.Equal(new[] { 0, 1, 3 }, kept);
            // and nothing is merged that the comparison refuses, whatever the hash says
            var apart = QuadPairing.WeldMap(4, v => 0L, (a, b) => false, out var all);
            Assert.Equal(new[] { 0, 1, 2, 3 }, apart);
            Assert.Equal(4, all.Length);
        }

        [Fact]
        public void Two_triangles_on_copied_corners_become_one_quad_when_packed()
        {
            // a flat square as two triangles that share no index: its diagonal is stored twice
            int[] tris = { 0, 1, 2,  3, 4, 5 };
            float[] rec = { 0, 0,   1, 0,   0, 1,     0, 1,   1, 0,   1, 1 };   // vertex 3 = vertex 2, vertex 4 = vertex 1
            Assert.Equal(2, QuadPairing.GameQuads(6, tris));
            var p = QuadPairing.Pack(6, tris, rec, 2);
            Assert.True(p.Changed);
            Assert.Equal(2, p.QuadsBefore);
            Assert.Equal(1, p.QuadsAfter);
            Assert.Equal(6, p.VerticesBefore);
            Assert.Equal(4, p.VerticesAfter);
            Assert.Equal(new[] { 0, 1, 2, 5 }, p.Kept);
            Assert.Equal(1, QuadPairing.GameQuads(4, p.Triangles));
            Assert.Null(p.Note);
            // every triangle still has the attributes it had at its corners
            Assert.Equal(Corners(tris, rec, 2, null), Corners(p.Triangles, rec, 2, p.Kept));
            // without records only the order is at stake: nothing to gain here
            var q = QuadPairing.Pack(6, tris, null, 0);
            Assert.False(q.Changed);
            Assert.Same(tris, q.Triangles);
        }

        [Fact]
        public void A_merge_never_makes_a_degenerate_triangle_of_a_sliver_whose_corners_are_copies()
        {
            // a real triangle and a sliver of no area beside it: the sliver's first two corners are copies of vertex 0
            int[] tris = { 0, 1, 2,  3, 4, 5 };
            float[] rec = { 0, 0,   1, 0,   0, 1,     0, 0,   0, 0,   1, 0 };
            var plain = QuadPairing.WeldRecords(rec, 2, out var keptPlain);
            Assert.Equal(new[] { 0, 1, 2, 0, 0, 1 }, plain);             // merged blindly the sliver is (0,0,1): degenerate
            var map = QuadPairing.WeldRecords(rec, 2, out var kept, tris);
            Assert.Equal(new[] { 0, 1, 2, 0, 3, 1 }, map);               // vertex 4 keeps a place of its own
            Assert.Equal(new[] { 0, 1, 2, 4 }, kept);
            var p = QuadPairing.Pack(6, tris, rec, 2);
            Assert.True(p.Changed);
            Assert.Equal(4, p.VerticesAfter);
            Assert.Equal(1, p.QuadsAfter);                               // the sliver pairs with the real triangle instead of swallowing it
            Assert.Equal(0, p.NotDrawnAfter);
            Assert.Equal(Corners(tris, rec, 2, null), Corners(p.Triangles, rec, 2, p.Kept));
        }

        [Fact]
        public void A_merge_that_would_draw_a_face_twice_over_is_refused_and_says_so()
        {
            // the same face stored twice on copied vertices: merged, the SDK pairs the two and draws one of them from behind
            int[] tris = { 0, 1, 2,  3, 4, 5 };
            float[] rec = { 0, 0,   1, 0,   0, 1,     0, 0,   1, 0,   0, 1 };
            var p = QuadPairing.Pack(6, tris, rec, 2);
            Assert.False(p.Changed);
            Assert.Same(tris, p.Triangles);
            Assert.Null(p.Kept);
            Assert.Equal(6, p.VerticesAfter);
            Assert.NotNull(p.Note);
            Assert.Contains("left alone", p.Note);
        }

        [Fact]
        public void Pack_refuses_records_that_do_not_cover_the_vertices()
        {
            Assert.Throws<ArgumentException>(() => QuadPairing.Pack(3, new[] { 0, 1, 2 }, new float[5], 2));
            Assert.Throws<ArgumentException>(() => QuadPairing.Pack(3, new[] { 0, 1 }, null, 0));
            Assert.Throws<ArgumentException>(() => QuadPairing.Reorder(3, new[] { 0, 1 }));
        }

        // ---- the wiring -----------------------------------------------------------------------------------------

        [Fact]
        public void Both_bake_paths_pack_only_with_the_box_and_the_SDK_count_is_checked_against_the_prediction()
        {
            string baker = Source("editor", "UniversalBaker.cs");
            Assert.Contains("public bool    packMesh;", baker);
            // static: the body pieces, before the flag piece joins them and before anything becomes an asset
            int pack = baker.IndexOf("if (cfg.packMesh) { packedQuads = PackForGame(chunks, bodyChunks, name); Lap(\"pack mesh for the game\"); }", StringComparison.Ordinal);
            int flag = baker.IndexOf("if (flagPieces != null) chunks.Add(flagPieces.Chunk);", StringComparison.Ordinal);
            int asset = baker.IndexOf("AssetDatabase.CreateAsset(chunk, \"Assets/Resources/\" + chunk.name + \".asset\");", StringComparison.Ordinal);
            Assert.True(pack > 0 && pack < flag && flag < asset);
            // animated: the fragments of a split, before they become assets
            int packAnim = baker.IndexOf("if (cfg.packMesh) packedQuads = PackForGame(chunks, chunks.Count, name);", StringComparison.Ordinal);
            int assetAnim = baker.IndexOf("foreach (var ch in chunks) AssetDatabase.CreateAsset(ch, \"Assets/Resources/\" + ch.name + \".asset\");", StringComparison.Ordinal);
            Assert.True(packAnim > 0 && packAnim < assetAnim);
            Assert.Contains("if (cfg.packMesh && packedQuads == null)", baker);
            // both reports are handed the prediction
            Assert.Contains("int animChunksOver = ReportBakedQuads(skelType, skel, name, packedQuads);", baker);
            Assert.Contains("int chunksOverCeiling = ReportBakedQuads(skelType, skel, name, packedQuads);", baker);
            Assert.Contains("if (predicted == qc) Debug.Log(", baker);
            // a mesh with a channel the rebuild does not copy keeps its vertices
            Assert.Contains("float[] records = null;", baker);
            Assert.Contains("var p = QuadPairing.Pack(v.Length, tris, records, stride);", baker);

            string window = Source("editor", "ModelFactoryWindow.cs");
            Assert.Contains("cur.packMesh = EditorGUILayout.Toggle(new GUIContent(\"Pack mesh for the game\",", window);
            Assert.Contains("packMesh = cur.packMesh,", window);
            Assert.Contains("cur.packMesh = form.packMesh;", window);
            Assert.Contains("public bool packMesh = false;", Source("editor", "ModelRegistry.cs"));
        }

        [Fact]
        public void Model_Factory_shows_and_saves_the_switch_that_keeps_a_model_out_of_the_game()
        {
            string window = Source("editor", "ModelFactoryWindow.cs");
            Assert.Contains("cur.disabled = EditorGUILayout.Toggle(new GUIContent(\"Disable in game\",", window);
            Assert.Contains("cur.disabled = form.disabled;", window);     // "Save settings" rebases on the registry and re-applies the Factory's own fields
            Assert.Contains("clone.bakeLocked = false; clone.disabled = false;", window);   // a clone starts enabled
            // the plugin drops a disabled entry before it loads anything of it
            string plugin = Source("Patches", "UniversalInjectPatch.cs");
            int skip = plugin.IndexOf("if (e.disabled)", StringComparison.Ordinal);
            int built = plugin.IndexOf("r.Built.Add(e);", StringComparison.Ordinal);
            Assert.True(skip > 0 && skip < built);
        }

        // ---- helpers --------------------------------------------------------------------------------------------

        // the triangles as a sorted list of "a,b,c" with the lowest corner first: order-free, winding kept
        static List<string> Sorted(int[] tris)
        {
            var list = new List<string>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                if (b < a && b <= c) { int x = a; a = b; b = c; c = x; }
                else if (c < a && c < b) { int x = a; a = c; c = b; b = x; }
                list.Add(a + "," + b + "," + c);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        // the triangles by the ATTRIBUTES of their corners (kept: new index -> old index, null = unchanged)
        static List<string> Corners(int[] tris, float[] rec, int stride, int[] kept)
        {
            var list = new List<string>();
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                var corner = new string[3];
                for (int k = 0; k < 3; k++)
                {
                    int v = kept == null ? tris[t + k] : kept[tris[t + k]];
                    corner[k] = string.Join("/", Enumerable.Range(0, stride).Select(i => rec[v * stride + i].ToString("R")));
                }
                int low = Array.IndexOf(corner, corner.OrderBy(x => x, StringComparer.Ordinal).First());
                list.Add(corner[low] + " " + corner[(low + 1) % 3] + " " + corner[(low + 2) % 3]);
            }
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static void Build(int n, List<int[]> edges, out int[] start, out int[] adj)
        {
            var lists = Enumerable.Range(0, n).Select(_ => new List<int>()).ToArray();
            foreach (var e in edges) { lists[e[0]].Add(e[1]); lists[e[1]].Add(e[0]); }
            start = new int[n + 1];
            for (int v = 0; v < n; v++) start[v + 1] = start[v] + lists[v].Count;
            adj = lists.SelectMany(l => l).ToArray();
        }

        // the size of a maximum matching, by trying everything
        static int Brute(int n, List<int[]> edges, int from, bool[] used)
        {
            int best = 0;
            for (int i = from; i < edges.Count; i++)
            {
                var e = edges[i];
                if (used[e[0]] || used[e[1]]) continue;
                used[e[0]] = used[e[1]] = true;
                best = Math.Max(best, 1 + Brute(n, edges, i + 1, used));
                used[e[0]] = used[e[1]] = false;
            }
            return best;
        }

        // Edmonds' blossom algorithm as it is usually written: no greedy start, every array reset for every root, nothing dropped
        static int ReferenceMatching(int n, int[] start, int[] adj)
        {
            var match = Enumerable.Repeat(-1, n).ToArray();
            var p = new int[n]; var bas = new int[n]; var used = new bool[n]; var blossom = new bool[n];
            int Lca(int a, int b)
            {
                var seen = new bool[n];
                for (; ; ) { a = bas[a]; seen[a] = true; if (match[a] == -1) break; a = p[match[a]]; }
                for (; ; ) { b = bas[b]; if (seen[b]) return b; b = p[match[b]]; }
            }
            void MarkPath(int v, int b, int child)
            {
                while (bas[v] != b) { blossom[bas[v]] = blossom[bas[match[v]]] = true; p[v] = child; child = match[v]; v = p[match[v]]; }
            }
            int FindPath(int root)
            {
                for (int i = 0; i < n; i++) { used[i] = false; p[i] = -1; bas[i] = i; }
                var q = new Queue<int>(); q.Enqueue(root); used[root] = true;
                while (q.Count > 0)
                {
                    int v = q.Dequeue();
                    for (int e = start[v]; e < start[v + 1]; e++)
                    {
                        int to = adj[e];
                        if (bas[v] == bas[to] || match[v] == to) continue;
                        if (to == root || (match[to] != -1 && p[match[to]] != -1))
                        {
                            int cur = Lca(v, to);
                            Array.Clear(blossom, 0, n);
                            MarkPath(v, cur, to); MarkPath(to, cur, v);
                            for (int i = 0; i < n; i++) if (blossom[bas[i]]) { bas[i] = cur; if (!used[i]) { used[i] = true; q.Enqueue(i); } }
                        }
                        else if (p[to] == -1)
                        {
                            p[to] = v;
                            if (match[to] == -1) return to;
                            to = match[to]; used[to] = true; q.Enqueue(to);
                        }
                    }
                }
                return -1;
            }
            for (int root = 0; root < n; root++)
            {
                if (match[root] != -1) continue;
                int v = FindPath(root);
                while (v != -1) { int pv = p[v], ppv = match[pv]; match[v] = pv; match[pv] = v; v = ppv; }
            }
            return match.Count(x => x >= 0) / 2;
        }

        static string Source(params string[] parts)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "QuadPairing.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return File.ReadAllText(Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray()));
        }
    }
}
