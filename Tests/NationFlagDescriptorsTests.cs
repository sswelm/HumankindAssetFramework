using System;
using System.Collections.Generic;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The arithmetic behind "this unit shows its owner's flag": whose pawn it is by its three colours, the variant of a
    // descriptor with one entry changed, where a variant's id lives, and whether the base has changed since. Driven
    // with test structs shaped like the game's (PawnManager.GPUPawnDescriptorEntry: two Vector3, three uint; the four
    // uint of GPUPawnDescriptorFragmentEntry), the way DescriptorRepointTests drives the repoint.
    public class NationFlagDescriptorsTests
    {
        struct Desc { public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ; public uint BonesCount; public uint StartFragment; public uint FragmentCount; }
        struct GFrag { public uint SkinnedMeshIndex; public uint EncodedMeshAndVisualParticleCountFxMeshIndex; public uint BoneIndex; public uint FxOutputLayerIndex; }

        static object Frag(uint enc, uint layer = 3) => new GFrag { EncodedMeshAndVisualParticleCountFxMeshIndex = enc, FxOutputLayerIndex = layer };
        static GFrag At(Array a, int i) => (GFrag)a.GetValue(i);

        // descriptor 2 owns fragments 10..12 (enc 100..102, layer 3); the flag piece is entry 1; the tail is 20
        static (Array gfrags, Array descs) Fixture(int fragments = 64, int descriptors = 8)
        {
            var g = (Array)new GFrag[fragments];
            for (int i = 0; i < 3; i++) g.SetValue(Frag(100u + (uint)i), 10 + i);
            var d = (Array)new Desc[descriptors];
            d.SetValue(new Desc { MinX = -1f, MaxY = 2f, BonesCount = 5, StartFragment = 10, FragmentCount = 3 }, 2);
            return (g, d);
        }

        static NationFlagDescriptors.Owner Owner(uint p, uint s, uint t, string nation) =>
            new NationFlagDescriptors.Owner { Primary = p, Secondary = s, Third = t, Nation = nation };

        // ---- whose pawn is it

        [Fact]
        public void The_three_colours_name_the_empires_nation()
        {
            var t = NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "Civilization_Era4_Holland"), Owner(4, 5, 6, "Civilization_Era5_RussianEmpire") });
            Assert.Equal("Civilization_Era4_Holland", t.NationAt(t.Find(1, 2, 3)));
            Assert.Equal("Civilization_Era5_RussianEmpire", t.NationAt(t.Find(4, 5, 6)));
            Assert.Equal(-1, t.Find(1, 2, 6));          // all three decide: one colour off is nobody
            Assert.Null(t.NationAt(-1));
            Assert.Empty(t.Shared);
        }

        [Fact]
        public void Colours_shared_by_two_nations_name_neither_and_both_are_reported()
        {
            var t = NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(9, 9, 9, "C"), Owner(1, 2, 3, "B"), Owner(1, 2, 3, "D") });
            int row = t.Find(1, 2, 3);
            Assert.True(row >= 0);
            Assert.Null(t.NationAt(row));               // not the first one's flag on the other one's ships
            Assert.Equal(new[] { "A", "B", "D" }, t.Shared);
            Assert.Equal("C", t.NationAt(t.Find(9, 9, 9)));
        }

        [Fact]
        public void The_same_nation_twice_is_still_one_answer_and_an_empire_without_a_nation_takes_part()
        {
            var twice = NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(1, 2, 3, "A") });
            Assert.Equal("A", twice.NationAt(twice.Find(1, 2, 3)));
            Assert.Empty(twice.Shared);
            // an empire with no nation on the same colours: its units must not fly the other's flag
            var mixed = NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(1, 2, 3, null) });
            Assert.Null(mixed.NationAt(mixed.Find(1, 2, 3)));
            var none = NationFlagDescriptors.BuildOwners(new[] { Owner(7, 7, 7, null) });
            Assert.Equal("", none.NationAt(none.Find(7, 7, 7)));
        }

        [Fact]
        public void A_table_is_the_same_as_another_only_row_for_row()
        {
            var a = NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(4, 5, 6, "B") });
            Assert.True(a.SameAs(NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(4, 5, 6, "B") })));
            Assert.False(a.SameAs(NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(4, 5, 6, "C") })));   // a nation changed its culture
            Assert.False(a.SameAs(NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A"), Owner(4, 5, 7, "B") })));   // a colour changed
            Assert.False(a.SameAs(NationFlagDescriptors.BuildOwners(new[] { Owner(1, 2, 3, "A") })));
            Assert.False(a.SameAs(null));
        }

        // ---- where a variant's descriptor lives

        [Fact]
        public void The_variants_start_far_above_the_games_own_descriptors()
        {
            Assert.Equal(40 + NationFlagDescriptors.ZoneGap, NationFlagDescriptors.ZoneStart(40));
            Assert.Equal(900 + NationFlagDescriptors.ZoneGap, NationFlagDescriptors.ZoneStart(900));
            // above what is REGISTERED, not above the table's length: a table left long by an earlier session's variants
            // must not push the next session's another 8,192 up (review of PR #381)
            Assert.Equal(NationFlagDescriptors.ZoneGap, NationFlagDescriptors.ZoneStart(-1));
        }

        [Fact]
        public void The_table_grows_to_hold_an_id_and_keeps_what_it_held()
        {
            var (_, d) = Fixture();
            var same = NationFlagDescriptors.EnsureLength(d, 7, out bool grown);
            Assert.Same(d, same); Assert.False(grown);
            var bigger = NationFlagDescriptors.EnsureLength(d, 8, out grown);
            Assert.True(grown);
            Assert.Equal(8 + 1 + NationFlagDescriptors.ZoneSlack, bigger.Length);
            Assert.Equal(10u, ((Desc)bigger.GetValue(2)).StartFragment);
        }

        // ---- the variant block

        [Fact]
        public void A_variant_is_the_base_block_with_the_flag_entry_changed_at_the_tail()
        {
            var (g, d) = Fixture();
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900, layer: 7), 20, -1, 0, out var o, out string err), err);
            Assert.Equal(20, o.Start); Assert.Equal(3, o.Count); Assert.Equal(23, o.NextFree); Assert.False(o.Grown);
            Assert.Equal(100u, At(g, 20).EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(900u, At(g, 21).EncodedMeshAndVisualParticleCountFxMeshIndex);     // the picture copy in the flag piece's place
            Assert.Equal(7u, At(g, 21).FxOutputLayerIndex);                                 // on the nation's layer
            Assert.Equal(102u, At(g, 22).EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(3u, At(g, 22).FxOutputLayerIndex);                                 // the rest on the model's own
            Assert.Equal(0u, At(g, 23).EncodedMeshAndVisualParticleCountFxMeshIndex);       // nothing past the new tail
            var v = (Desc)d.GetValue(5);
            Assert.Equal(20u, v.StartFragment); Assert.Equal(3u, v.FragmentCount);
            Assert.Equal(5u, v.BonesCount); Assert.Equal(-1f, v.MinX); Assert.Equal(2f, v.MaxY);   // bones and box ride along
            var b = (Desc)d.GetValue(2);
            Assert.Equal(10u, b.StartFragment);                                             // the base is not touched
            Assert.Equal(101u, At(g, 11).EncodedMeshAndVisualParticleCountFxMeshIndex);
        }

        [Fact]
        public void A_rewrite_goes_over_the_variants_own_block_and_leaves_the_tail_alone()
        {
            var (g, d) = Fixture();
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), 20, -1, 0, out var first, out _));
            g.SetValue(Frag(555), 10);   // the base changed: its first piece was encoded again
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), first.NextFree, first.Start, first.Count, out var again, out _));
            Assert.Equal(20, again.Start); Assert.Equal(23, again.NextFree);
            Assert.Equal(555u, At(g, 20).EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(900u, At(g, 21).EncodedMeshAndVisualParticleCountFxMeshIndex);
        }

        [Fact]
        public void A_base_that_grew_sends_the_variant_to_a_new_block_at_the_tail()
        {
            var (g, d) = Fixture();
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), 20, -1, 0, out var first, out _));
            // the base is repointed to a block of four at 30 (a hand prop appended): the old three no longer fit
            for (int i = 0; i < 4; i++) g.SetValue(Frag(200u + (uint)i), 30 + i);
            d.SetValue(new Desc { BonesCount = 5, StartFragment = 30, FragmentCount = 4 }, 2);
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), 34, first.Start, first.Count, out var o, out _));
            Assert.Equal(34, o.Start); Assert.Equal(4, o.Count); Assert.Equal(38, o.NextFree);
            Assert.Equal(900u, At(g, 35).EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(203u, At(g, 37).EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(34u, ((Desc)d.GetValue(5)).StartFragment);
        }

        [Fact]
        public void The_fragment_array_grows_when_the_tail_block_does_not_fit()
        {
            var (g, d) = Fixture(fragments: 21);
            var before = g;
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), 20, -1, 0, out var o, out _));
            Assert.True(o.Grown); Assert.NotSame(before, g);
            Assert.Equal(23 + DescriptorRepoint.GrowSlack, g.Length);
            Assert.Equal(102u, At(g, 22).EncodedMeshAndVisualParticleCountFxMeshIndex);
        }

        [Theory]
        [InlineData(2, 5, 3, 20, "the flag piece is entry 3 of a block of 3")]
        [InlineData(2, 5, -1, 20, "the flag piece is entry -1 of a block of 3")]
        [InlineData(2, 2, 1, 20, "the variant is the base")]
        [InlineData(2, 8, 1, 20, "variant descriptor 8 is outside the table (8)")]
        [InlineData(9, 5, 1, 20, "base descriptor 9 is outside the table (8)")]
        [InlineData(3, 5, 0, 20, "base descriptor 3 draws nothing yet")]                    // allocated, not registered yet
        [InlineData(2, 5, 1, -1, "negative fragment allocation cursor -1")]
        [InlineData(2, 5, 1, 9, "the variant would overwrite the base block")]
        public void A_write_that_cannot_be_right_is_refused_and_writes_nothing(int baseId, int variantId, int flagIndex, int tail, string expected)
        {
            var (g, d) = Fixture();
            var gBefore = (GFrag[])((GFrag[])g).Clone(); var dBefore = (Desc[])((Desc[])d).Clone();
            Assert.False(NationFlagDescriptors.WriteVariant(ref g, d, baseId, variantId, flagIndex, Frag(900), tail, -1, 0, out _, out string err));
            Assert.Equal(expected, err);
            Assert.Equal(gBefore, (GFrag[])g); Assert.Equal(dBefore, (Desc[])d);
        }

        [Fact]
        public void An_entry_of_another_type_is_refused_and_a_block_over_the_base_is_never_reused()
        {
            var (g, d) = Fixture();
            Assert.False(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, new Desc(), 20, -1, 0, out _, out string err));
            Assert.Equal("the flag entry is not a fragment entry", err);
            // "own block" 11..13 overlaps the base's 10..12: it goes to the tail, the base keeps its own entries
            Assert.True(NationFlagDescriptors.WriteVariant(ref g, d, 2, 5, 1, Frag(900), 20, 11, 3, out var o, out _));
            Assert.Equal(20, o.Start);
            Assert.Equal(101u, At(g, 11).EncodedMeshAndVisualParticleCountFxMeshIndex);
        }

        // ---- has the base changed

        [Fact]
        public void A_snapshot_is_the_descriptor_and_its_block_and_changes_with_either()
        {
            var (g, d) = Fixture();
            int[] a = null, b = null;
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref a, out int an));
            Assert.Equal(9 + 3 * 4, an);                                    // nine words of descriptor, three entries of four
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out int bn));
            Assert.True(NationFlagDescriptors.Same(a, an, b, bn));

            g.SetValue(Frag(100, layer: 4), 10);                            // one piece moved to another layer
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out bn));
            Assert.False(NationFlagDescriptors.Same(a, an, b, bn));
            g.SetValue(Frag(100), 10);

            g.SetValue(Frag(777), 13);                                      // an entry just past the block: not the base's
            g.SetValue(Frag(777), 9);
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out bn));
            Assert.True(NationFlagDescriptors.Same(a, an, b, bn));

            var grownBox = (Desc)d.GetValue(2); grownBox.MaxY = 3f; d.SetValue(grownBox, 2);   // the bounding box (a scale)
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out bn));
            Assert.False(NationFlagDescriptors.Same(a, an, b, bn));
        }

        [Fact]
        public void A_block_that_moved_or_grew_is_a_change_even_with_the_same_entries()
        {
            var (g, d) = Fixture();
            int[] a = null, b = null;
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref a, out int an));
            for (int i = 0; i < 3; i++) g.SetValue(g.GetValue(10 + i), 40 + i);
            var moved = (Desc)d.GetValue(2); moved.StartFragment = 40; d.SetValue(moved, 2);
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out int bn));
            Assert.False(NationFlagDescriptors.Same(a, an, b, bn));         // the variant's copy must follow a repoint
            var grown = (Desc)d.GetValue(2); grown.FragmentCount = 4; d.SetValue(grown, 2);
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 2, g, ref b, out bn));
            Assert.Equal(9 + 4 * 4, bn);
            Assert.False(NationFlagDescriptors.Same(a, an, b, bn));
        }

        [Fact]
        public void A_long_block_grows_the_buffer_and_a_block_outside_the_array_is_no_snapshot()
        {
            var g = (Array)new GFrag[200];
            for (int i = 0; i < 60; i++) g.SetValue(Frag(1000u + (uint)i), 100 + i);
            var d = (Array)new Desc[4];
            d.SetValue(new Desc { StartFragment = 100, FragmentCount = 60 }, 1);
            int[] buf = null;
            Assert.True(NationFlagDescriptors.TrySnapshot(d, 1, g, ref buf, out int n));
            Assert.Equal(9 + 60 * 4, n);
            Assert.Equal(1059, buf[9 + 59 * 4 + 1]);                        // the last entry's encoded word
            d.SetValue(new Desc { StartFragment = 190, FragmentCount = 60 }, 1);
            Assert.False(NationFlagDescriptors.TrySnapshot(d, 1, g, ref buf, out _));
            Assert.False(NationFlagDescriptors.TrySnapshot(d, 4, g, ref buf, out _));
            Assert.False(NationFlagDescriptors.TrySnapshot(null, 1, g, ref buf, out _));
        }

        struct OddDesc { public string Name; public uint StartFragment; public uint FragmentCount; }

        [Fact]
        public void Structs_that_cannot_be_read_raw_give_no_snapshot_so_the_caller_falls_back()
        {
            var g = (Array)new GFrag[8];
            var d = (Array)new OddDesc[2];
            int[] buf = null;
            Assert.False(NationFlagDescriptors.TrySnapshot(d, 0, g, ref buf, out _));
            // and the ordinary pair still reads after it: the layout is kept per pair of types
            var (g2, d2) = Fixture();
            Assert.True(NationFlagDescriptors.TrySnapshot(d2, 2, g2, ref buf, out _));
        }

        [Fact]
        public void Same_needs_equal_lengths_and_two_buffers()
        {
            Assert.False(NationFlagDescriptors.Same(null, 0, new int[1], 0));
            Assert.False(NationFlagDescriptors.Same(new[] { 1, 2 }, 2, new[] { 1, 2 }, 1));
            Assert.True(NationFlagDescriptors.Same(new[] { 1, 2, 9 }, 2, new[] { 1, 2, 8 }, 2));   // only the stated length counts
        }

        // ---- the names the bake and the plugin meet on

        [Fact]
        public void The_flag_piece_is_an_overflow_chunk_by_its_name_and_the_picture_copy_is_not()
        {
            const string model = "SailFrigate";
            string chunk = NationFlagRules.FlagChunkOf(model), picture = NationFlagRules.PictureMeshOf(model);
            Assert.Equal("SailFrigate_ModelMesh_Flag", chunk);
            Assert.Equal("SailFrigate_NationFlagMesh", picture);
            // the plugin draws every mesh whose name starts with <name>_ModelMesh_ (InjectExtraMeshFragments) and renames
            // onto the donor's body the one that ENDS with _ModelMesh (RenameBodyMesh)
            Assert.StartsWith(model + "_ModelMesh_", chunk);
            Assert.False(picture.StartsWith(model + "_ModelMesh_", StringComparison.OrdinalIgnoreCase));
            Assert.False(chunk.EndsWith("_ModelMesh", StringComparison.OrdinalIgnoreCase));
            Assert.False(picture.EndsWith("_ModelMesh", StringComparison.OrdinalIgnoreCase));
        }
    }
}
