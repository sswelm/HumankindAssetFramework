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
            // an encoding camera: its place and three axes, and a particle decoded in it
            Vector3 position = new Vector3(812.5f, 61f, 433.25f), x = new Vector3(0.6f, 0f, -0.8f), y = new Vector3(0.48f, 0.8f, 0.36f), z = new Vector3(0.64f, -0.6f, 0.48f);
            float a = 73.5f, b = -12.25f, c = 4.75f;
            Vector3 world = position + x * a + y * b + z * c;
            Vector3 offset = new Vector3(0.8f, 0f, -1.2f);   // a corner of an icon lying on the map

            Vector3 turnedWorld = IconFrame.TurnBack(position, sin, cos) + IconFrame.TurnBack(x, sin, cos) * a + IconFrame.TurnBack(y, sin, cos) * b + IconFrame.TurnBack(z, sin, cos) * c;
            Vector4 got = Mul(IconFrame.TimesTurn(m, sin, cos), turnedWorld + offset);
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
        // own to the bit, or the icons would drift from the map.
        [Fact]
        public void The_plain_frame_is_the_games_own_to_the_bit()
        {
            var m = SomeMatrix();
            var v = new Vector4(812.53125f, -61.000004f, 0.33333334f, 7f);
            Assert.Equal(m, IconFrame.TimesTurn(m, 0f, 1f));
            Assert.Equal(v, IconFrame.TurnBack(v, 0f, 1f));
        }

        [Fact]
        public void Turning_back_undoes_the_turn_and_the_fourth_component_is_kept()
        {
            IconFrame.SinCos(123.4f, out float sin, out float cos);
            var v = new Vector3(3f, -2f, 5f);
            var back = IconFrame.TurnBack(IconFrame.Turn(v, sin, cos), sin, cos);
            Assert.Equal(v.x, back.x, 4); Assert.Equal(v.y, back.y, 4); Assert.Equal(v.z, back.z, 4);
            Assert.Equal(9.5f, IconFrame.TurnBack(new Vector4(1f, 2f, 3f, 9.5f), sin, cos).w);
        }
    }
}
