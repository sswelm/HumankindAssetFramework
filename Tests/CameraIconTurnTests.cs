using System;
using HumankindAssetFramework;
using UnityEngine;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The yield icons turned with the map (Patches/CameraIconTurn.cs), its pure half: the frame the game's icon shader
    // is given. The shader does  clip = M * (decode(encoding camera) + offset);  with the encoding camera turned back
    // and M times the turn that has to equal  M * (world + turn(offset)):  the icon turned about its own centre.
    public class CameraIconTurnTests
    {
        static Matrix4x4 SomeMatrix()
        {
            var m = new Matrix4x4();
            float v = 0.37f;
            for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) { v = v * 1.618f % 3.1f - 1.3f; m[r, c] = v; }
            return m;
        }

        static Vector3 V3(Vector4 v) => new Vector3(v.x, v.y, v.z);

        static Vector4 Mul(Matrix4x4 m, Vector3 p) => new Vector4(
            m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03, m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13,
            m.m20 * p.x + m.m21 * p.y + m.m22 * p.z + m.m23, m.m30 * p.x + m.m31 * p.y + m.m32 * p.z + m.m33);

        [Theory]
        [InlineData(0f)]
        [InlineData(37f)]
        [InlineData(90f)]
        [InlineData(180f)]
        [InlineData(-135f)]
        [InlineData(-0.5f)]
        public void The_turned_frame_turns_the_offset_and_leaves_the_place(float heading)
        {
            IconFrame.SinCos(heading, out float sin, out float cos);
            var m = SomeMatrix();
            // an encoding camera as the game hands it over (four-component values: its place and three axes, tilted and
            // turned), and a particle decoded in it. The frame is the one the plugin's writer puts on the materials
            // (IconFrame.For): all four values and the matrix, so one of them left unturned fails here.
            Vector4 position = new Vector4(812.5f, 61f, 433.25f, 1f), x = new Vector4(0.6f, 0f, -0.8f, 0f), y = new Vector4(0.48f, 0.8f, 0.36f, 0f), z = new Vector4(0.64f, -0.6f, 0.48f, 0f);
            float a = 73.5f, b = -12.25f, c = 4.75f;
            Vector3 world = V3(position) + V3(x) * a + V3(y) * b + V3(z) * c;
            Vector3 offset = new Vector3(0.8f, 0f, -1.2f);   // a corner of an icon lying on the map

            var frame = IconFrame.For(position, x, y, z, m, heading);
            Vector3 turnedWorld = V3(frame.Position) + V3(frame.X) * a + V3(frame.Y) * b + V3(frame.Z) * c;
            Vector4 got = Mul(frame.Clip, turnedWorld + offset);
            Vector4 want = Mul(m, world + IconFrame.Turn(offset, sin, cos));
            for (int i = 0; i < 4; i++) Assert.True(Math.Abs(got[i] - want[i]) < 2e-2f, $"heading {heading}, component {i}: {got[i]} against {want[i]}");
        }

        // The icon's up (the map's +z) goes to where a camera of that heading looks along the map, its right (+x) to
        // that camera's right: the icon is upright on the screen.
        [Theory]
        [InlineData(0f, 0f, 1f, 1f, 0f)]
        [InlineData(90f, 1f, 0f, 0f, -1f)]
        [InlineData(180f, 0f, -1f, -1f, 0f)]
        [InlineData(-90f, -1f, 0f, 0f, 1f)]
        public void Up_goes_to_the_cameras_forward_and_right_to_its_right(float heading, float upX, float upZ, float rightX, float rightZ)
        {
            IconFrame.SinCos(heading, out float sin, out float cos);
            var up = IconFrame.Turn(new Vector3(0f, 0f, 1f), sin, cos);
            var right = IconFrame.Turn(new Vector3(1f, 0f, 0f), sin, cos);
            Assert.Equal(upX, up.x, 5); Assert.Equal(upZ, up.z, 5); Assert.Equal(0f, up.y, 5);
            Assert.Equal(rightX, right.x, 5); Assert.Equal(rightZ, right.z, 5);
        }

        // With nothing to turn HAF still writes the materials it has written before: those values must be the game's
        // own to the bit, or the icons would drift from the map. A heading under the threshold counts as north.
        [Theory]
        [InlineData(0f)]
        [InlineData(0.009f)]
        [InlineData(-0.009f)]
        public void The_plain_frame_is_the_games_own_to_the_bit(float heading)
        {
            var m = SomeMatrix();
            Vector4 p = new Vector4(812.53125f, -61.000004f, 0.33333334f, 7f), x = new Vector4(0.6f, 0f, -0.8f, 0f), y = new Vector4(0.48f, 0.8f, 0.36f, 0f), z = new Vector4(0.64f, -0.6f, 0.48f, 0f);
            Assert.Equal(m, IconFrame.TimesTurn(m, 0f, 1f));
            Assert.Equal(p, IconFrame.TurnBack(p, 0f, 1f));
            var frame = IconFrame.For(p, x, y, z, m, heading);
            Assert.Equal(m, frame.Clip);
            Assert.Equal(p, frame.Position); Assert.Equal(x, frame.X); Assert.Equal(y, frame.Y); Assert.Equal(z, frame.Z);
        }

        // Each of the four camera values is turned (one left as it was would move every icon in the game, where the
        // camera is tilted): at a heading well off north none of them is the game's own.
        [Fact]
        public void A_turned_frame_changes_all_four_camera_values_and_the_matrix()
        {
            var m = SomeMatrix();
            Vector4 p = new Vector4(812.5f, 61f, 433.25f, 1f), x = new Vector4(0.6f, 0f, -0.8f, 0f), y = new Vector4(0.48f, 0.8f, 0.36f, 0f), z = new Vector4(0.64f, -0.6f, 0.48f, 0f);
            var frame = IconFrame.For(p, x, y, z, m, 70f);
            Assert.NotEqual(p, frame.Position); Assert.NotEqual(x, frame.X); Assert.NotEqual(y, frame.Y); Assert.NotEqual(z, frame.Z);
            Assert.NotEqual(m, frame.Clip);
            // and each is the turn undone: turning it forward again gives the game's own
            IconFrame.SinCos(70f, out float sin, out float cos);
            foreach (var pair in new[] { (p, frame.Position), (x, frame.X), (y, frame.Y), (z, frame.Z) })
            {
                var again = IconFrame.Turn(V3(pair.Item2), sin, cos);
                Assert.True(Math.Abs(again.x - pair.Item1.x) < 1e-3f && Math.Abs(again.y - pair.Item1.y) < 1e-3f && Math.Abs(again.z - pair.Item1.z) < 1e-3f, $"({again.x}, {again.y}, {again.z}) against ({pair.Item1.x}, {pair.Item1.y}, {pair.Item1.z})");   // by component: Unity's own ToString needs a module the tests do not load
                Assert.Equal(pair.Item1.w, pair.Item2.w);
            }
        }

        // The heading the icons are given is the camera's own yaw, with its sign: a camera turned to the right (Unity
        // counts that up, 0..360) gives a positive heading, one turned to the left a negative one. A flipped sign
        // would look right at north and with the map turned right round, and wrong everywhere between.
        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(90f, 90f)]
        [InlineData(270f, -90f)]
        [InlineData(180f, 180f)]
        [InlineData(359.5f, -0.5f)]
        [InlineData(37f, 37f)]
        [InlineData(-90f, -90f)]
        [InlineData(450f, 90f)]
        [InlineData(-180f, 180f)]
        public void The_heading_is_the_cameras_yaw_with_its_sign(float cameraYaw, float heading)
        {
            Assert.Equal(heading, IconFrame.Heading(cameraYaw), 4);
        }

        // A camera with that yaw looks along the map where the turn puts the icon's up: the two agree in direction.
        [Theory]
        [InlineData(90f)]
        [InlineData(270f)]
        [InlineData(37f)]
        [InlineData(200f)]
        public void An_icons_up_is_where_the_camera_of_that_yaw_looks(float cameraYaw)
        {
            IconFrame.SinCos(IconFrame.Heading(cameraYaw), out float sin, out float cos);
            var up = IconFrame.Turn(new Vector3(0f, 0f, 1f), sin, cos);
            // Unity: a transform turned by `yaw` about +y looks along (sin yaw, 0, cos yaw)
            double a = cameraYaw * Math.PI / 180.0;
            Assert.Equal((float)Math.Sin(a), up.x, 4); Assert.Equal((float)Math.Cos(a), up.z, 4);
        }

        [Fact]
        public void Turning_back_undoes_the_turn_and_the_fourth_component_is_kept()
        {
            IconFrame.SinCos(123.4f, out float sin, out float cos);
            var v = new Vector3(3f, -2f, 5f);
            var turned = IconFrame.Turn(v, sin, cos);
            Assert.True(Math.Abs(turned.z - v.z) > 1f, "the turn moved nothing: the check below would pass for a function that does nothing");
            var back = IconFrame.TurnBack(new Vector4(turned.x, turned.y, turned.z, 9.5f), sin, cos);
            Assert.Equal(v.x, back.x, 4); Assert.Equal(v.y, back.y, 4); Assert.Equal(v.z, back.z, 4);
            Assert.Equal(9.5f, back.w);
        }
    }
}
