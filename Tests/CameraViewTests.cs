using System;
using System.Globalization;
using System.Threading;
using HumankindAssetFramework;
using UnityEngine;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The map view kept beside a save (Patches/CameraView.cs): the point it stores must bring the camera back to where it
    // was through the game's own focus, and the file must survive a comma-decimal PC and refuse anything else.
    public class CameraViewTests
    {
        // The game's AbstractMercuryCameraMover.ComputeTranslationToDo for the centre of the screen, from a camera at the
        // origin: the camera goes to the target, then along the view direction to the height of the zoom.
        static Vector3 GameFocus(Vector3 target, Vector3 direction, float altitude)
        {
            float t = (altitude - target.y) / direction.y;
            return new Vector3(target.x + direction.x * t, altitude, target.z + direction.z * t);
        }

        static Vector3 Looking(double downDegrees, double headingDegrees)
        {
            double d = downDegrees * Math.PI / 180, h = headingDegrees * Math.PI / 180;
            return new Vector3((float)(Math.Cos(d) * Math.Sin(h)), (float)-Math.Sin(d), (float)(Math.Cos(d) * Math.Cos(h)));
        }

        [Theory]
        [InlineData(28, 0, 12f)]      // the flattest and the steepest tilt the game uses
        [InlineData(55, 0, 60f)]
        [InlineData(80, 0, 300f)]
        [InlineData(40, 25, 30f)]     // the geometry holds for a turned map too
        public void TheStoredPointBringsTheCameraBack(double down, double heading, float altitude)
        {
            var position = new Vector3(431.5f, altitude, 87.25f);
            var forward = Looking(down, heading);
            Assert.True(CameraView.TryFromCamera(position, forward, 0.4f, out var view));
            Assert.Equal(0.4f, view.Zoom);
            var back = GameFocus(view.Point, forward, altitude);
            Assert.Equal(position.x, back.x, 2);
            Assert.Equal(position.z, back.z, 2);
        }

        // The game straightens the map on a load. The stored point is then still the one at the centre, at map height 0.
        [Fact]
        public void SavedOnATurnedMap_TheSamePointIsAtTheCentreOfTheStraightOne()
        {
            Assert.True(CameraView.TryFromCamera(new Vector3(431.5f, 30f, 87.25f), Looking(40, 25), 0.2f, out var view));
            var straight = Looking(40, 0);
            Assert.True(CameraView.TryFromCamera(GameFocus(view.Point, straight, 30f), straight, 0.2f, out var after));
            Assert.Equal(view.X, after.X, 2);
            Assert.Equal(view.Z, after.Z, 2);
        }

        [Fact]
        public void ACameraThatDoesNotLookAtTheMapGivesNoView()
        {
            var at = new Vector3(0f, 50f, 0f);
            Assert.False(CameraView.TryFromCamera(at, new Vector3(0f, 0f, 1f), 0.5f, out _));                  // level
            Assert.False(CameraView.TryFromCamera(at, new Vector3(0f, 0.5f, 0.8f), 0.5f, out _));              // up
            Assert.False(CameraView.TryFromCamera(at, new Vector3(0f, float.NaN, 1f), 0.5f, out _));
            Assert.False(CameraView.TryFromCamera(new Vector3(float.NaN, 50f, 0f), Looking(45, 0), 0.5f, out _));
            Assert.False(CameraView.TryFromCamera(new Vector3(0f, -1f, 0f), Looking(45, 0), 0.5f, out _));     // below the map
            Assert.False(CameraView.TryFromCamera(at, Looking(45, 0), float.NaN, out _));
        }

        [Fact]
        public void TheFileRoundTripsToTheBit_OnACommaDecimalPc()
        {
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("nl-NL");
                var view = new CameraView("56d608ec23d3475ba528c79ca6511265:5258722082427387905", -1234.5678f, 0.1f, 1f / 3f);
                Assert.True(CameraView.TryParse(view.Format() + "\r\n", out var read));
                Assert.Equal(view.Save, read.Save);
                Assert.Equal(view.X, read.X);
                Assert.Equal(view.Z, read.Z);
                Assert.Equal(view.Zoom, read.Zoom);
            }
            finally { Thread.CurrentThread.CurrentCulture = before; }
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("id,1,2")]          // cut off
        [InlineData("id,1,2,0.5,9")]
        [InlineData(",1,2,0.5")]        // no save time
        [InlineData("id,one,2,0.5")]
        [InlineData("id,NaN,2,0.5")]
        [InlineData("id,1,Infinity,0.5")]
        [InlineData("id,1,2,-0.1")]     // the game reads a negative zoom as "keep the current one"
        [InlineData("id,1,2,1.5")]
        public void AnythingElseIsRefused(string text) => Assert.False(CameraView.TryParse(text, out _));
    }
}
