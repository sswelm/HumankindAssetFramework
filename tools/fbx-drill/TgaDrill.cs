// TgaDrill.cs - BlenderTga (editor/FbxMaterials.cs) against Blender 5.1's own reading of TGA files (tools/tga_drill.sh).
// Input: the oracle.jsonl tga_oracle.py wrote - per file, whether Blender holds pixels, its size and depth, and the PNG its
// glTF exporter's happy-path encoder saved. Per file: Blender held no pixels -> BlenderTga must refuse; else the size, the
// planes (image.depth) and the PNG the FBX reader would write (PngCodec: grey for 8 planes, RGBA for 32, else RGB) must
// equal Blender's PNG in colour type and in every decoded pixel.
using System;
using System.IO;
using Newtonsoft.Json.Linq;

static class TgaDrill
{
    static int Main(string[] args)
    {
        int pass = 0, fail = 0;
        foreach (string line in File.ReadAllLines(args[0]))
        {
            if (line.Trim().Length == 0) continue;
            var r = JObject.Parse(line);
            string name = (string)r["name"], file = (string)r["file"];
            bool blenderHas = (bool?)r["has_data"] == true && r["png"] != null;
            bool ok = BlenderTga.Decode(File.ReadAllBytes(file), out int w, out int h, out byte[] rgba, out int planes, out string why);
            string verdict;
            if (!blenderHas) verdict = ok ? "the reader decoded " + w + "x" + h + " where Blender holds no pixels" : null;
            else if (!ok) verdict = "the reader refused it (" + why + ") where Blender holds " + r["size"];
            else
            {
                int bw = (int)r["size"][0], bh = (int)r["size"][1], bd = (int)r["depth"];
                if (w != bw || h != bh) verdict = $"size {w}x{h} vs Blender's {bw}x{bh}";
                else if (planes != bd) verdict = $"planes {planes} vs Blender's depth {bd}";
                else if (HeldDiff(rgba, File.ReadAllBytes((string)r["rgba"]), w) is string held) verdict = held;
                else
                {
                    byte[] mine = planes == 8 ? PngCodec.EncodeGrey(w, h, rgba) : PngCodec.Encode(w, h, rgba, planes == 32);
                    var px = PngCodec.Decode(mine, out var ix, out string wx);
                    var py = PngCodec.Decode(File.ReadAllBytes((string)r["png"]), out var iy, out string wy);
                    verdict = null;
                    if (px == null) verdict = "the reader's PNG does not decode (" + wx + ")";
                    else if (py == null) verdict = "Blender's PNG does not decode (" + wy + ")";
                    else if (ix.ColorType != iy.ColorType) verdict = $"PNG colour type {ix.ColorType} vs Blender's {iy.ColorType}";
                    else for (int k = 0; k < px.Length && verdict == null; k++)
                            if (px[k] != py[k]) verdict = $"pixel ({k / 4 % w}, {k / 4 / w}) channel {k % 4}: {px[k]} vs Blender's {py[k]}";
                }
            }
            if (verdict == null) { pass++; Console.WriteLine("PASS " + name + (blenderHas ? $" : {w}x{h}, {planes} planes" : " : refused, as Blender (" + why + ")")); }
            else { fail++; Console.WriteLine("DIFF " + name + " : " + verdict); }
        }
        Console.WriteLine("RESULT passed=" + pass + " failed=" + fail);
        return fail != 0 ? 1 : pass == 0 ? 3 : 0;
    }

    /// <summary>The buffer Blender holds (image.pixels as bytes, rows top-down) against the reader's: what a composition reads.</summary>
    static string HeldDiff(byte[] mine, byte[] theirs, int w)
    {
        if (mine.Length != theirs.Length) return $"held buffer {mine.Length} bytes vs Blender's {theirs.Length}";
        for (int k = 0; k < mine.Length; k++)
            if (mine[k] != theirs[k]) return $"held pixel ({k / 4 % w}, {k / 4 / w}) channel {k % 4}: {mine[k]} vs Blender's {theirs[k]}";
        return null;
    }
}
