using System;
using System.IO;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // Which faces of a baked mesh are its Flag part, and where a flag picture lies on them (editor/NationFlagCut.cs,
    // the kernel of the Model Factory's "Nation flag on the Flag part"). The fixture is an atlas of three cells: the
    // hull's, the flag's, and a second flag material's.
    public class NationFlagCutTests
    {
        // x, y, width, height
        static readonly float[] Cells = { 0f, 0f, 0.5f, 0.5f,   0.6f, 0.6f, 0.2f, 0.1f,   0.1f, 0.8f, 0.1f, 0.1f };
        static readonly bool[] FlagCells = { false, true, true };

        static float[] InCell(int cell, params float[] fractions)
        {
            var uv = new float[fractions.Length];
            for (int i = 0; i < fractions.Length; i += 2)
            {
                uv[i] = Cells[cell * 4] + fractions[i] * Cells[cell * 4 + 2];
                uv[i + 1] = Cells[cell * 4 + 1] + fractions[i + 1] * Cells[cell * 4 + 3];
            }
            return uv;
        }

        static float[] Join(params float[][] parts)
        {
            int n = 0; foreach (var p in parts) n += p.Length;
            var all = new float[n]; int at = 0;
            foreach (var p in parts) { Array.Copy(p, 0, all, at, p.Length); at += p.Length; }
            return all;
        }

        [Fact]
        public void A_face_is_a_flag_face_when_all_three_corners_lie_in_a_flag_cell()
        {
            // vertices 0-2 in the hull's cell, 3-5 in the flag's (on its very edge), 6 in the hull's again
            float[] uv = Join(InCell(0, 0.1f, 0.1f, 0.9f, 0.1f, 0.5f, 0.9f), InCell(1, 0f, 0f, 1f, 0f, 1f, 1f), InCell(0, 0.5f, 0.5f));
            int[] tris = { 0, 1, 2,   3, 4, 5,   3, 4, 6,   5, 4, 3 };
            int[] cellOf = NationFlagCut.Classify(uv, tris, Cells, FlagCells, out int flagFaces);
            Assert.Equal(new[] { -1, 1, -1, 1 }, cellOf);       // the face with one corner on the hull stays with the body
            Assert.Equal(2, flagFaces);
        }

        [Fact]
        public void A_cell_that_is_not_marked_is_never_a_flags_and_each_flag_cell_keeps_its_own_faces()
        {
            float[] uv = Join(InCell(1, 0.2f, 0.2f, 0.8f, 0.2f, 0.5f, 0.8f), InCell(2, 0.2f, 0.2f, 0.8f, 0.2f, 0.5f, 0.8f));
            int[] tris = { 0, 1, 2, 3, 4, 5 };
            Assert.Equal(new[] { 1, 2 }, NationFlagCut.Classify(uv, tris, Cells, FlagCells, out int both));
            Assert.Equal(2, both);
            Assert.Equal(new[] { -1, 2 }, NationFlagCut.Classify(uv, tris, Cells, new[] { false, false, true }, out int one));
            Assert.Equal(1, one);
            Assert.Equal(new[] { -1, -1 }, NationFlagCut.Classify(uv, tris, Cells, new[] { false, false, false }, out int none));
            Assert.Equal(0, none);
        }

        [Fact]
        public void A_corner_just_outside_the_cell_is_outside()
        {
            float[] uv = InCell(1, 0f, 0f, 1f, 0f, 1f, 1f);
            uv[2] += 1e-4f;                                     // a tenth of a texel past the edge on a 2048 atlas: another material's
            Assert.Equal(new[] { -1 }, NationFlagCut.Classify(uv, new[] { 0, 1, 2 }, Cells, FlagCells, out _));
        }

        [Fact]
        public void The_picture_follows_the_flags_own_mapping_inside_its_cell()
        {
            // a quad over the whole cell: corners (0,0) (1,0) (1,1) (0,1)
            float[] uv = InCell(1, 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f);
            int[] tris = { 0, 1, 2, 0, 2, 3 };
            int[] cellOf = NationFlagCut.Classify(uv, tris, Cells, FlagCells, out _);
            var picture = new float[uv.Length];
            Assert.True(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, picture, 1));
            float[] expected = { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f };
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], picture[i], 4);
        }

        [Fact]
        public void A_flag_mapped_onto_a_part_of_its_texture_still_shows_the_whole_picture_and_keeps_its_direction()
        {
            // the flag uses the middle of the cell, and its mapping runs right to left (a mirrored island)
            float[] uv = InCell(1, 0.75f, 0.25f, 0.25f, 0.25f, 0.25f, 0.5f, 0.75f, 0.5f);
            int[] tris = { 0, 1, 2, 0, 2, 3 };
            int[] cellOf = NationFlagCut.Classify(uv, tris, Cells, FlagCells, out _);
            var picture = new float[uv.Length];
            Assert.True(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, picture, 1));
            float[] expected = { 1f, 0f, 0f, 0f, 0f, 1f, 1f, 1f };   // stretched to the box of its corners, the mirror kept
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], picture[i], 3);
        }

        [Fact]
        public void Body_vertices_are_left_alone_and_each_flag_material_shows_the_whole_picture_on_its_own()
        {
            // the hull, an ensign mapped over its whole cell, and a pennant that uses a thin band of its own cell (the
            // frigate this was measured on: v 0.46..0.54). Stretched TOGETHER the pennant would get the band 0.46..0.54
            // of the picture - the white stripe of a tricolour and nothing else.
            float[] uv = Join(InCell(0, 0.1f, 0.1f, 0.9f, 0.1f, 0.5f, 0.9f),
                              InCell(1, 0f, 0f, 1f, 0f, 0f, 1f), InCell(2, 0f, 0.46f, 1f, 0.46f, 0f, 0.54f));
            int[] tris = { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
            int[] cellOf = NationFlagCut.Classify(uv, tris, Cells, FlagCells, out _);
            var picture = new float[uv.Length];
            for (int i = 0; i < picture.Length; i++) picture[i] = -7f;
            Assert.True(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, picture, 1));
            for (int i = 0; i < 6; i++) Assert.Equal(-7f, picture[i]);              // the hull's
            for (int i = 12; i < 18; i++) Assert.Equal(-7f, picture[i]);            // the pennant's, not yet
            Assert.True(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, picture, 2));
            for (int i = 0; i < 6; i++) Assert.Equal(-7f, picture[i]);
            float[] corner = { 0f, 0f, 1f, 0f, 0f, 1f };
            for (int i = 0; i < 6; i++) { Assert.Equal(corner[i], picture[6 + i], 3); Assert.Equal(corner[i], picture[12 + i], 3); }
            Assert.False(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, picture, 0));   // the hull's cell holds no flag face
        }

        [Fact]
        public void A_flag_with_no_mapping_of_its_own_has_no_picture_from_its_cell()
        {
            float[] point = InCell(1, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);          // a flat colour: every corner at the centre
            float[] line = InCell(1, 0f, 0.5f, 1f, 0.5f, 0.5f, 0.5f);               // a strip with no height
            int[] tris = { 0, 1, 2 };
            foreach (var uv in new[] { point, line })
            {
                int[] cellOf = NationFlagCut.Classify(uv, tris, Cells, FlagCells, out _);
                Assert.False(NationFlagCut.PictureFromCells(uv, tris, cellOf, Cells, new float[uv.Length], 1));
            }
            // and no flag face at all is no picture
            Assert.False(NationFlagCut.PictureFromCells(point, tris, new[] { -1 }, Cells, new float[6], 1));
        }

        [Fact]
        public void A_projected_picture_stands_upright_across_the_flags_longest_side()
        {
            // a flag 3 long (along y) and 2 high (up = z), at x = 5: the picture's width is y, its height z
            float[] pos = { 5, 1, 10,   5, 4, 10,   5, 4, 12,   5, 1, 12 };
            int[] tris = { 0, 1, 2, 0, 2, 3 }; int[] cellOf = { 1, 1 };
            var picture = new float[8];
            Assert.True(NationFlagCut.PictureFromProjection(pos, tris, cellOf, picture, 2, 1));
            float[] expected = { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f };
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], picture[i], 4);
        }

        [Fact]
        public void A_flag_at_an_angle_is_projected_along_its_own_direction_towards_the_larger_coordinate()
        {
            // the flag runs diagonally in the ground plane, from (0,0) to (-3,3): mostly... equally x and y; x decides at a tie
            float[] pos = { 0, 0, 0,   -3, 3, 0,   -3, 3, 2,   0, 0, 2 };
            int[] tris = { 0, 1, 2, 0, 2, 3 }; int[] cellOf = { 7, 7 };
            var picture = new float[8];
            Assert.True(NationFlagCut.PictureFromProjection(pos, tris, cellOf, picture, 2, 7));
            Assert.Equal(1f, picture[0], 4);       // the corner with the larger x is the picture's far side
            Assert.Equal(0f, picture[2], 4);
            Assert.Equal(0f, picture[1], 4); Assert.Equal(1f, picture[5], 4);   // height is height
            // a body face among them is not read and not written
            float[] pos2 = { 0, 0, 0,   -3, 3, 0,   -3, 3, 2,   900, 900, 900 };
            var picture2 = new float[8]; picture2[6] = -7f;
            Assert.True(NationFlagCut.PictureFromProjection(pos2, new[] { 0, 1, 2, 0, 2, 3 }, new[] { 7, -1 }, picture2, 2, 7));
            Assert.Equal(-7f, picture2[6]);
        }

        [Fact]
        public void Two_flags_far_apart_are_each_projected_on_their_own()
        {
            // an ensign at the stern and a jack at the bow, each two wide and one high, twenty apart: together they
            // would each show a sliver of one picture stretched over the whole ship
            float[] pos = { 0, 0, 5,   2, 0, 5,   2, 0, 6,   0, 0, 6,      20, 0, 9,   22, 0, 9,   22, 0, 10,   20, 0, 10 };
            int[] tris = { 0, 1, 2, 0, 2, 3,   4, 5, 6, 4, 6, 7 }; int[] cellOf = { 1, 1, 2, 2 };
            var picture = new float[16];
            Assert.True(NationFlagCut.PictureFromProjection(pos, tris, cellOf, picture, 2, 1));
            Assert.True(NationFlagCut.PictureFromProjection(pos, tris, cellOf, picture, 2, 2));
            float[] expected = { 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f };
            for (int i = 0; i < 8; i++) { Assert.Equal(expected[i], picture[i], 4); Assert.Equal(expected[i], picture[8 + i], 4); }
        }

        // a cloth of 2 x 1 standing at height 2 (z up), x 0..2, its picture mapped left to right and bottom to top, and one
        // face of the model: a pole of 3 high at x = `pole`
        static NationFlagCut.StaffSide AtPole(float pole, float[] picture, out float[] turned)
        {
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   pole, 0.01f, 0, pole, 0.01f, 3, pole, 0.02f, 3 };
            int[] tris = { 0, 1, 2, 0, 2, 3, 4, 5, 6 };
            turned = new float[14];
            Array.Copy(picture, turned, 8);
            for (int i = 8; i < 14; i++) turned[i] = 7f;     // the body's: never touched
            var side = NationFlagCut.AtStaff(pos, tris, new[] { 1, 1, -1 }, turned, 2, 1);
            for (int i = 8; i < 14; i++) Assert.Equal(7f, turned[i]);
            return side;
        }

        static readonly float[] AsMapped = { 0, 0, 1, 0, 1, 1, 0, 1 }, Mirrored = { 1, 0, 0, 0, 0, 1, 1, 1 }, Turned = { 0, 1, 1, 1, 1, 0, 0, 0 };

        static void Is(float[] expected, float[] got) { for (int i = 0; i < 8; i++) Assert.Equal(expected[i], got[i], 5); }

        [Fact]
        public void A_picture_whose_left_edge_is_at_the_staff_stays_as_mapped()
        {
            var side = AtPole(0f, AsMapped, out var picture);
            Assert.True(side.Known); Assert.False(side.Mirrored); Assert.False(side.UpsideDown);
            Is(AsMapped, picture);
        }

        [Fact]
        public void A_picture_whose_left_edge_is_at_the_loose_end_is_mirrored_to_the_staff()
        {
            var side = AtPole(2f, AsMapped, out var picture);
            Assert.True(side.Known); Assert.True(side.Mirrored); Assert.False(side.UpsideDown);
            Is(Mirrored, picture);
            Assert.True(side.Near < 0.05f && side.Far > 1.9f);
            // and the other way about: a mapping that runs from the loose end is right for a staff on the left once mirrored
            AtPole(0f, Mirrored, out picture);
            Is(AsMapped, picture);
        }

        [Fact]
        public void A_picture_upside_down_on_its_staff_is_turned()
        {
            var side = AtPole(0f, Turned, out var picture);
            Assert.True(side.Known); Assert.False(side.Mirrored); Assert.True(side.UpsideDown);
            Is(AsMapped, picture);
        }

        [Fact]
        public void Where_neither_side_is_clearly_at_a_staff_the_mapping_stays()
        {
            // a pole in the middle, one far away on the right, and a model with no other face at all
            foreach (float pole in new[] { 1f, 9f })
            {
                var side = AtPole(pole, Turned, out var picture);
                Assert.False(side.Known); Assert.False(side.Mirrored); Assert.False(side.UpsideDown);
                Is(Turned, picture);
            }
            var alone = (float[])Turned.Clone();
            Assert.False(NationFlagCut.AtStaff(new float[] { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3 }, new[] { 0, 1, 2, 0, 2, 3 }, new[] { 1, 1 }, alone, 2, 1).Known);
            Is(Turned, alone);
        }

        [Fact]
        public void The_distance_to_the_staff_is_to_its_faces_not_to_its_corners()
        {
            // the pole's corners lie 3 below and 10 above the cloth's height: nearer corner-wise to neither side by half
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   2, 0.01f, -9, 2, 0.01f, 14, 2, 0.02f, 14 };
            var picture = new float[14]; Array.Copy(AsMapped, picture, 8);
            var side = NationFlagCut.AtStaff(pos, new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6 }, new[] { 1, 1, -1 }, picture, 2, 1);
            Assert.True(side.Known && side.Mirrored);
            Assert.True(side.Near < 0.05f, side.Near.ToString());
        }

        [Fact]
        public void The_back_of_the_cloth_on_a_material_of_its_own_is_no_staff()
        {
            // front (cell 1) and back (cell 2) 0.02 apart, the staff 0.1 off the cloth's right side: each face of the cloth
            // is nearer to the other than to the staff, on both edges alike
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   0, 0.02f, 2, 2, 0.02f, 2, 2, 0.02f, 3, 0, 0.02f, 3,   2.1f, 0, 0, 2.1f, 0, 4, 2.1f, 0.01f, 4 };
            int[] tris = { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6, 8, 9, 10 }, cellOf = { 1, 1, 2, 2, -1 };
            var picture = new float[22]; Array.Copy(AsMapped, 0, picture, 0, 8); Array.Copy(AsMapped, 0, picture, 8, 8);
            foreach (int cell in new[] { 1, 2 })
            {
                var side = NationFlagCut.AtStaff(pos, tris, cellOf, picture, 2, cell);
                Assert.True(side.Known && side.Mirrored, "cell " + cell);
            }
            for (int i = 0; i < 8; i++) { Assert.Equal(Mirrored[i], picture[i], 5); Assert.Equal(Mirrored[i], picture[8 + i], 5); }
        }

        [Fact]
        public void A_flag_of_one_quad_hung_by_its_top_corner_is_measured_along_its_edge()
        {
            // the body is a spar that ends at the cloth's upper right corner: the edge's two corners are 0 and 1 away from it,
            // the middle of the edge half
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   2, 0, 3, 5, 0, 3, 5, 0, 3.01f };
            var picture = new float[14]; Array.Copy(AsMapped, picture, 8);
            var side = NationFlagCut.AtStaff(pos, new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6 }, new[] { 1, 1, -1 }, picture, 2, 1);
            Assert.True(side.Known && side.Mirrored, side.Near + " / " + side.Far);
            Assert.InRange(side.Near, 0.4f, 0.6f);
        }

        [Fact]
        public void Staff_detection_does_not_interpolate_across_a_gap_in_the_cloth()
        {
            // Two cloths reuse one material. The pole is between them, near only the imaginary right edge
            // that would connect their two UV islands.
            float[] pos =
            {
                0, 0, 0, 2, 0, 0, 2, 0, 1, 0, 0, 1,
                0, 0, 5, 2, 0, 5, 2, 0, 6, 0, 0, 6,
                2, 0.01f, 2, 2, 0.01f, 4, 2, 0.02f, 4
            };
            int[] tris = { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7, 8, 9, 10 };
            int[] cellOf = { 1, 1, 1, 1, -1 };
            float[] picture = { 0, 0, 1, 0, 1, 0.2f, 0, 0.2f, 0, 0.8f, 1, 0.8f, 1, 1, 0, 1, 0, 0, 0, 0, 0, 0 };
            var original = (float[])picture.Clone();

            var side = NationFlagCut.AtStaff(pos, tris, cellOf, picture, 2, 1);

            Assert.False(side.Known);
            Assert.Equal(original, picture);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Staff_detection_requires_agreement_between_surfaces_sharing_a_mapping(bool conflicting)
        {
            // A front and back use the same material. Offset the two surfaces by the cloth's thickness.
            float[] pos =
            {
                2, 0.03f, 0, 0, 0.03f, 0, 0, 0, 0, 2, 0, 0,
                2, 0, 1, 0, 0, 1, 0, 0.03f, 1, 2, 0.03f, 1,
                2, 0.05f, 0, 2, 0.05f, 1, 2, 0.06f, 1
            };
            int[] tris = { 2, 3, 4, 2, 4, 5, 0, 6, 1, 0, 7, 6, 8, 9, 10 };
            int[] cellOf = { 1, 1, 1, 1, -1 };
            float[] picture = { 0, 0, 1, 0, 0, 0, 1, 0, 1, 1, 0, 1, 1, 1, 0, 1, 0, 0, 0, 0, 0, 0 };
            if (!conflicting)
                foreach (int i in new[] { 0, 2, 12, 14 }) picture[i] = 1f - picture[i];
            var expected = (float[])picture.Clone();
            if (!conflicting)
                for (int i = 0; i < 16; i += 2) expected[i] = 1f - expected[i];

            var side = NationFlagCut.AtStaff(pos, tris, cellOf, picture, 2, 1);

            Assert.Equal(!conflicting, side.Known);
            Assert.Equal(expected, picture);
        }

        [Fact]
        public void Two_sides_that_both_lie_on_the_body_name_no_staff()
        {
            // a cloth lying 0.001 and 0.01 from a wall along its whole width: ten times nearer, and no staff
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   -1, -0.0145f, 0, 3, 0.0035f, 0, 3, 0.0035f, 9, -1, -0.0145f, 9 };
            var picture = new float[16]; Array.Copy(AsMapped, picture, 8);
            var side = NationFlagCut.AtStaff(pos, new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, new[] { 1, 1, -1, -1 }, picture, 2, 1);
            Assert.True(side.Near < side.Far * 0.5f);
            Assert.False(side.Known);
            Is(AsMapped, picture);
        }

        [Theory]
        [InlineData(4, 4, 5)] [InlineData(4, 5, 5)] [InlineData(4, 5, 4)]
        public void A_staff_of_a_face_collapsed_to_a_line_is_measured_as_that_line(int a, int b, int c)
        {
            float[] pos = { 0, 0, 2, 2, 0, 2, 2, 0, 3, 0, 0, 3,   2, 0.05f, -9, 2, 0.05f, 14 };
            var picture = new float[12]; Array.Copy(AsMapped, picture, 8);
            var side = NationFlagCut.AtStaff(pos, new[] { 0, 1, 2, 0, 2, 3, a, b, c }, new[] { 1, 1, -1 }, picture, 2, 1);
            Assert.True(side.Known && side.Mirrored);
            Assert.Equal(0.05f, side.Near, 4);
        }

        [Fact]
        public void A_flag_with_nothing_to_project_on_is_refused()
        {
            float[] flatOnTheDeck = { 0, 0, 1,   3, 0, 1,   3, 2, 1 };          // no height
            float[] aPoint = { 2, 2, 2,   2, 2, 2,   2, 2, 2 };
            foreach (var pos in new[] { flatOnTheDeck, aPoint })
                Assert.False(NationFlagCut.PictureFromProjection(pos, new[] { 0, 1, 2 }, new[] { 1 }, new float[6], 2, 1));
            Assert.False(NationFlagCut.PictureFromProjection(aPoint, new[] { 0, 1, 2 }, new[] { -1 }, new float[6], 2, 1));   // no flag face
            Assert.False(NationFlagCut.PictureFromProjection(flatOnTheDeck, new[] { 0, 1, 2 }, new[] { 1 }, new float[6], 2, 2));   // none in that cell
            Assert.Throws<ArgumentOutOfRangeException>(() => NationFlagCut.PictureFromProjection(aPoint, new[] { 0, 1, 2 }, new[] { 1 }, new float[6], 3, 1));
        }

        [Theory]
        [InlineData(0f, 1f, true)]          // a flag mapped exactly 0..1
        [InlineData(0.2f, 0.6f, true)]      // a part of a texture sheet
        [InlineData(1f, 2f, true)]          // one tile up
        [InlineData(-3f, -2.5f, true)]
        [InlineData(0.5f, 0.5f, true)]      // a point is inside a tile too: it has no extent, which PictureFromCells finds
        [InlineData(0.9f, 1.1f, false)]     // across a tile edge: the fold breaks the island in two
        [InlineData(0f, 1.2f, false)]
        [InlineData(2f, 1f, false)]         // no vertex at all
        public void A_mapping_lies_in_one_tile_or_crosses_an_edge(float min, float max, bool expected)
            => Assert.Equal(expected, NationFlagCut.WithinOneTile(min, max));

        [Fact]
        public void A_place_in_the_tile_keeps_the_far_edge_at_the_far_edge()
        {
            Assert.Equal(1f, NationFlagCut.PlaceInTile(1f, 0f));        // the bake's fold (u - floor(u)) gives 0 here: the flag's far edge on its near edge
            Assert.Equal(0f, NationFlagCut.PlaceInTile(0f, 0f));
            Assert.Equal(0.25f, NationFlagCut.PlaceInTile(0.25f, 0.1f));    // and every other value where the fold puts it
            Assert.Equal(0.25f, NationFlagCut.PlaceInTile(3.25f, 3f), 5);
            Assert.Equal(1f, NationFlagCut.PlaceInTile(4f, 3f));
            Assert.Equal(0.5f, NationFlagCut.PlaceInTile(-2.5f, -3f), 5);
        }

        [Fact]
        public void The_cells_and_the_marks_must_agree_in_number()
        {
            Assert.Throws<ArgumentException>(() => NationFlagCut.Classify(new float[6], new[] { 0, 1, 2 }, Cells, new[] { true }, out _));
            Assert.Throws<ArgumentNullException>(() => NationFlagCut.Classify(null, new[] { 0, 1, 2 }, Cells, FlagCells, out _));
        }

        // ---- the bake's use of it, held as text: the Unity half cannot run here (tools/flag_tint_unity_drill.sh runs it)

        static string Editor(string file)
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && !File.Exists(Path.Combine(dir, "editor", file)); i++) dir = Path.GetDirectoryName(dir);
            return File.ReadAllText(Path.Combine(dir, "editor", file));
        }

        [Fact]
        public void The_static_bake_marks_the_flag_for_either_box_and_tints_it_for_one()
        {
            string baker = BakerSource.StaticBake();
            Assert.Contains("            wantFlags = cfg.empireFlags || cfg.nationFlags;", baker);
            Assert.Contains("(cfg.empireFlags && EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials))).ToArray();", baker);   // the tint is the first box's alone
            Assert.Contains("EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials) && !EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners)).ToArray();", baker);   // a banner is never a nation's flag
            Assert.Contains("if (nationHere) flat = false;", baker);                                                           // the flag's mapping is carried through the bake
            Assert.Contains("if (!ts0.TiledU && NationFlagCut.WithinOneTile(ts0.RawU0, ts0.RawU1)) inCell.x = r.x + NationFlagCut.PlaceInTile(u.x, ts0.RawU0) * r.width;", baker);   // and unfolded
            int cut = baker.IndexOf("flagPieces = NationFlagBake.Cut(mesh, name, atlasRects, nationCells, flatSwatch, nationOwnMapping, EngineQuadCeiling, cfg.nationFlagMirror);", StringComparison.Ordinal);
            int tangents = baker.IndexOf("mesh.RecalculateTangents();", baker.IndexOf("// --- 6) rig + bake skeleton", StringComparison.Ordinal), StringComparison.Ordinal);
            int split = baker.IndexOf("            chunks = pagePlan != null ? SplitTexturePages(mesh, name, pagePlan.Slots, cfg.multiMesh, out chunkSlot, out pageRefusal)", StringComparison.Ordinal);
            Assert.True(tangents > 0 && tangents < cut && cut < split, "the Flag part leaves the body after the last step that moves vertices and before the split");
            Assert.Contains("else NationFlagBake.PinFlatCells(mesh, atlasRects, nationCells, flatSwatch);", baker);                 // a refused cut leaves the bake's own mesh
            Assert.Contains("            nationCells = matList.Select(m => cfg.nationFlags && canTint && !facesWithoutMaterial &&", baker);  // decided before anything is un-pinned
            Assert.Contains("\"_ModelMesh_Flag.asset\", \"_NationFlagMesh.asset\",", BakerSource.Main());                       // swept and restored with the other outputs
            Assert.Contains("            prefab = AssetDatabase.LoadAssetAtPath<GameObject>(skeletonPrefabPath);", baker);              // the picture copy reaches the skeleton, not the preview's prefab
        }

        [Fact]
        public void The_factory_keeps_the_box_and_hands_it_to_the_bake()
        {
            string window = Editor("ModelFactoryWindow.cs"), registry = Editor("ModelRegistry.cs");
            Assert.Contains("cur.nationFlags = EditorGUILayout.Toggle(", window);
            Assert.Contains("nationFlags = cur.nationFlags,", window);                 // ConfigFor: the entry into the bake
            Assert.Contains("nationFlagMirror = cur.nationFlagMirror,", window);
            Assert.Contains("cur.nationFlagMirror = form.nationFlagMirror;", window);
            Assert.Contains("public bool nationFlagMirror = false;", registry);
            Assert.Contains("cur.nationFlags = form.nationFlags;", window);            // RebaseLabOwnedOnRegistry: the Factory owns it
            Assert.Contains("public bool nationFlags = false;", registry);             // an entry saved before the box reads off
        }
    }
}
