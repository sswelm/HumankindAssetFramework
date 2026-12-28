using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // Free map rotation (Patches/CameraFreeRotate.cs), its pure half: the turn back to north and the test that says the
    // game's own turn limit can go back on. The mover's heading is in (-180, 180]; the camera's transform, which the
    // plugin reads, reports the same heading in 0..360, so -170 arrives as 190.
    public class CameraFreeRotateTests
    {
        [Theory]
        [InlineData(0f, 0f)]
        [InlineData(20f, -20f)]
        [InlineData(-20f, 20f)]
        [InlineData(170f, -170f)]
        [InlineData(-170f, 170f)]
        [InlineData(190f, 170f)]      // the transform's name for -170: the short way is 170 on, not 190 back
        [InlineData(340f, 20f)]       // the transform's name for -20
        [InlineData(350.5f, 9.5f)]
        [InlineData(180f, 180f)]      // straight behind: either way is as long, one is chosen
        [InlineData(-180f, 180f)]
        [InlineData(360f, 0f)]
        [InlineData(540f, 180f)]
        [InlineData(-350f, -10f)]
        public void North_is_the_short_way_round(float yaw, float turn)
        {
            Assert.Equal(turn, CameraTurn.ToNorth(yaw), 3);
        }

        [Theory]
        [InlineData(0f, true)]
        [InlineData(30f, true)]
        [InlineData(-30f, true)]
        [InlineData(330f, true)]      // -30 as the transform reports it
        [InlineData(30.5f, false)]
        [InlineData(329f, false)]
        [InlineData(153f, false)]     // the heading the one-frame clamp was measured at
        [InlineData(180f, false)]
        public void The_games_limit_goes_back_on_only_inside_it(float yaw, bool inside)
        {
            Assert.Equal(inside, CameraTurn.InsideLimit(yaw, 30f));
        }

        // After a cinematic: from where the camera is, back to the heading the player had, the short way.
        [Theory]
        [InlineData(0f, 150f, 150f)]
        [InlineData(10f, 150f, 140f)]
        [InlineData(0f, -150f, -150f)]
        [InlineData(170f, -170f, 20f)]     // across the back: 20 on, not 340 round
        [InlineData(-170f, 170f, -20f)]
        [InlineData(350f, 10f, 20f)]       // the transform's name for -10
        [InlineData(90f, 90f, 0f)]
        public void Between_two_headings_is_the_short_way_round(float from, float to, float turn)
        {
            Assert.Equal(turn, CameraTurn.Between(from, to), 3);
        }

        [Fact]
        public void A_turn_never_leaves_the_half_circle()
        {
            for (float yaw = -720f; yaw <= 720f; yaw += 0.25f)
            {
                float turn = CameraTurn.ToNorth(yaw);
                Assert.True(turn > -180f && turn <= 180f, $"heading {yaw}: turn {turn}");
                float rest = (yaw + turn) % 360f;
                Assert.True(System.Math.Abs(rest) < 1e-3f, $"heading {yaw} + turn {turn} is not north");
            }
        }
    }
}
