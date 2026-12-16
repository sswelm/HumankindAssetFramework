using System;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // A WebP picture through Windows' own decoder (editor/WebpImage.cs), as the Nation Flags window reads one. The decoder
    // is a Windows component a build server may lack: the pixel test then holds the sentence the user would read instead,
    // and the pixels are held by the window's drill (tools/nation_flags_unity_drill.sh), which accepts no such excuse.
    public class WebpImageTests
    {
        // 4 x 2, lossless: top row red .. green, bottom row blue .. yellow at alpha 64
        const string Four = "UklGRkoAAABXRUJQVlA4TD4AAAAvA0AAECegpm0DpndhlT+KiYkg22Ycwxn4mY4gFkx2548SoECAsKZcmgD+05YGNlDINgKc2j0Ah3AR/Y+8Aw==";

        [Fact]
        public void The_pixels_are_the_pictures_bottom_row_first()
        {
            byte[] px = WebpImage.Decode(Convert.FromBase64String(Four), out int w, out int h, out string why);
            if (px == null) { Assert.Contains("WebP Image Extensions", why); return; }
            Assert.Null(why);
            Assert.Equal(4, w); Assert.Equal(2, h); Assert.Equal(32, px.Length);
            byte[] At(int x, int rowFromBottom) { var p = new byte[4]; Array.Copy(px, (rowFromBottom * 4 + x) * 4, p, 0, 4); return p; }
            Assert.Equal(new byte[] { 10, 20, 200, 255 }, At(0, 0));
            Assert.Equal(new byte[] { 240, 230, 10, 64 }, At(3, 0));     // not multiplied by its alpha
            Assert.Equal(new byte[] { 200, 10, 20, 255 }, At(0, 1));
            Assert.Equal(new byte[] { 10, 200, 20, 255 }, At(3, 1));
        }

        [Theory]
        [InlineData(12)]
        [InlineData(24)]
        public void A_truncated_webp_is_reported_as_incomplete(int length)
        {
            byte[] cut = Convert.FromBase64String(Four); Array.Resize(ref cut, length);
            Assert.True(WebpImage.IsWebp(cut));
            Assert.Null(WebpImage.Decode(cut, out int w, out int h, out string why));
            Assert.Equal(0, w); Assert.Equal(0, h);
            Assert.Contains("damaged or incomplete", why);
        }

        [Fact]
        public void A_webp_is_known_by_its_first_bytes()
        {
            Assert.True(WebpImage.IsWebp(Convert.FromBase64String(Four)));
            Assert.False(WebpImage.IsWebp(null));
            Assert.False(WebpImage.IsWebp(new byte[8]));
            var wav = Convert.FromBase64String(Four); wav[8] = (byte)'W'; wav[9] = (byte)'A'; wav[10] = (byte)'V';   // another RIFF file
            Assert.False(WebpImage.IsWebp(wav));
            Assert.Null(WebpImage.Decode(wav, out _, out _, out string why));
            Assert.Contains("not a WebP", why);
        }
    }
}
