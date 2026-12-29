// HafYieldShaderDrill.cs — builds HAF's yield icon shader into its bundle and draws with it, beside the game's
// own shader, in a temporary Unity project (tools/yield_shader_build.sh). No game is started: the game's shader
// is read from the installed game's bundle, and both shaders are given the same made-up particles in the
// layout the game's kernels write (read from the game's compiled vertex program on 2026-12-10).
//
//   -hafYieldShaderOutput <file>   the rows, one a line, and "TOTAL passed N failed M"
//   -hafYieldShaderBundle <dir>    where the built bundle goes
//   -hafYieldShaderGame <dir>      the game's install folder ("" = the rows that need the game's shader are SKIPPED)
//   -hafYieldShaderImages <dir>    optional: PNGs of what was drawn, to look at
//   -hafYieldShaderIcons <dir>     optional: seven PNGs (Food.png ...) for the look pictures, else plain shapes
//   -hafYieldShaderUse <file>      the bundle the plugin carries: the shader then comes through the PLUGIN'S OWN
//                                  loader, from the plugin's own resource ("" = draw with the bundle just built)
//
// The plugin's DLL is in the project: its rules paint the real sheet (YieldClusterRules, by reflection: they are
// internal), and its own code puts the shader on a material and takes it off (YieldIconShader.Swap).

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

/// <summary>A render pipeline that runs one given frame: the game draws through a ScriptableRenderContext.</summary>
public class HafDrillPipelineAsset : RenderPipelineAsset
{
    protected override RenderPipeline CreatePipeline() => new HafDrillPipeline();
}

public class HafDrillPipeline : RenderPipeline
{
    internal static Action<ScriptableRenderContext> Frame;
    protected override void Render(ScriptableRenderContext context, Camera[] cameras) { if (Frame != null) Frame(context); }
}

public static class HafYieldShaderDrill
{
    const string Folder = "Assets/HafYieldShader/";
    const string BundleName = "haf_yield_icons.bundle";
    const string ShaderName = "HAF/YieldIcons";
    const string GameShaderName = "Amplitude/ParticleRenderFeedback Implementation";
    const int W = 512, H = 384;
    // The turned frame against turned particles. The two reach a corner by different sums, and a particle's turned
    // directions are stored in 16 bits a component, so along an edge one of a pixel's six samples may fall the other
    // side: a step of a sixth of the colour (42 of 255), seen up to 60 in the first runs (2026-12-29: 24 to 822 pixels
    // of 4,800 to 6,900 drawn; most, 822 of 4,767 with a largest step of 13, in the row whose reference particles
    // are moved, a particle's place being stored in 16 bits across and 24 in depth of a tilted encoding camera).
    // What decides is the first limit: a picture that is NOT turned differs by whole icons, hundreds to thousands of
    // pixels beyond one sample, and every row draws that control. The second only stops a picture that is a little
    // off everywhere.
    const int TurnSampleStep = 64;          // more than one sample of a pixel, less than two: no pixel may differ by more
    const float TurnEdgeShare = 0.2f;       // of the pixels drawn, how many may differ at all

    /// <summary>How many pixels differ by more than one sample's worth.</summary>
    static int Beyond(Color32[] a, Color32[] b)
    {
        int n = 0;
        for (int i = 0; i < a.Length; i++)
            if (Mathf.Max(Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g)), Mathf.Max(Mathf.Abs(a[i].b - b[i].b), Mathf.Abs(a[i].a - b[i].a))) > TurnSampleStep) n++;
        return n;
    }

    /// <summary>The same picture but for an edge sample here and there.</summary>
    static bool SameButEdges(Color32[] want, Color32[] got, out string line)
    {
        line = Compare(want, got, out int _, out int differing) + $"; {Beyond(want, got)} beyond one sample";
        return Covered(want) > 500 && Beyond(want, got) == 0 && differing <= Covered(want) * TurnEdgeShare;
    }

    static readonly StringBuilder report = new StringBuilder();
    static int passed, failed, skipped;
    static string imageDir;

    static string Arg(string name)
    {
        var a = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < a.Length; i++) if (a[i] == name) return a[i + 1].StartsWith("-haf") || a[i + 1] == "-logFile" ? "" : a[i + 1];
        return null;
    }

    static void Row(bool ok, string what, string detail = "")
    {
        if (ok) passed++; else failed++;
        report.AppendLine((ok ? "[PASS] " : "[FAIL] ") + what + (detail.Length > 0 ? " — " + detail : ""));
    }

    static void Skip(string what, string why) { skipped++; report.AppendLine("[SKIP] " + what + " — " + why); }

    public static void Run()
    {
        string output = Arg("-hafYieldShaderOutput");
        int code = 1;
        try { Body(); code = failed == 0 ? 0 : 1; }
        catch (Exception ex) { Row(false, "the drill ran to its end", ex.ToString().Replace("\r", "").Replace("\n", " | ")); }
        report.AppendLine($"TOTAL passed {passed} failed {failed} skipped {skipped}");
        File.WriteAllText(output, report.ToString());
        EditorApplication.Exit(code);
    }

    // ---- the made-up scene ----

    sealed class Particle
    {
        public Vector3 At; public float SizeX = 1.6f, SizeY = 1.6f; public int Cell; public int Amount = 3;
        public Color32 Tint = new Color32(255, 255, 255, 255); public byte Strength = 255; public int District;
        /// <summary>The depth step the kernel may set (bits 27 and 28 of the first word): the vertex program pushes the depth range by 2.5 + 5 * step * step.</summary>
        public int Step;
        /// <summary>Directions of the particle's own, in place of the two a yield always has.</summary>
        public bool OwnAxes; public Vector3 Up, Right;
    }

    // The game's two-word direction, written the way its vertex program reads it: an octahedral code, 16 bits a
    // component, the lower half of the sphere folded outwards.
    static uint DirectionWord(Vector3 n, float inv16)
    {
        n.Normalize();
        float sum = Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z);
        float px = n.x / sum, py = n.y / sum, pz = n.z / sum;
        float ex = px, ey = py;
        if (pz < 0f) { ex = (1f - Mathf.Abs(py)) * (px >= 0f ? 1f : -1f); ey = (1f - Mathf.Abs(px)) * (py >= 0f ? 1f : -1f); }
        uint lo = (uint)Mathf.Clamp(Mathf.RoundToInt((ex + 1f) / inv16), 0, 65535), hi = (uint)Mathf.Clamp(Mathf.RoundToInt((ey + 1f) / inv16), 0, 65535);
        return lo | (hi << 16);
    }

    sealed class Sheet
    {
        public int Size; public byte[] Rgba; public Vector4[] Cells; public Vector4[] Digits = new Vector4[10];
        public Vector4 Number; public float IconWindow; public float Mark; public float DigitBox = 64f / 85f;
    }

    // The game's two fixed directions of a yield particle, as its kernel writes them: along the map's z, along its x.
    const uint UpWord = 0x80008000u, RightWord = 0x8000ffffu;
    const int TexShift = 8, TexWidth = 1 << TexShift, TexHeight = 32, DataStart = 1024, LayerIndex = 3;
    static readonly Vector4 EncNearFar = new Vector4(1f, 101f, 0.5f, 1f);
    static readonly Vector3 EncPos = new Vector3(0f, 50f, 0f);
    // The encoding camera in use: its place and its three axes (right, up, forward). The default looks straight down
    // from over the middle. The rows of the turned frame stand it ASIDE and TILTED, as the game's is (there it is the
    // map camera's own transform): from over the middle turning the place back changes nothing, and straight down
    // turning the forward axis back changes nothing, so a turned frame that left either alone would pass.
    static Vector3 encPos = EncPos, encX = new Vector3(1f, 0f, 0f), encY = new Vector3(0f, 0f, 1f), encZ = new Vector3(0f, -1f, 0f);
    static readonly Vector3 EncAsideBy = new Vector3(9f, 0f, -6f);
    const float EncAsideTilt = 52f, EncAsideTurn = 23f, EncAsideDistance = 50f;

    static void EncodingCameraAside()
    {
        var r = Quaternion.Euler(EncAsideTilt, EncAsideTurn, 0f);
        encX = r * Vector3.right; encY = r * Vector3.up; encZ = r * Vector3.forward;
        encPos = EncAsideBy - encZ * EncAsideDistance;
    }

    static void EncodingCameraDefault()
    {
        encPos = EncPos; encX = new Vector3(1f, 0f, 0f); encY = new Vector3(0f, 0f, 1f); encZ = new Vector3(0f, -1f, 0f);
    }

    static uint[] Words(IList<Particle> ps)
    {
        var w = new uint[TexWidth * TexHeight];
        float inv16 = BitConverter.ToSingle(BitConverter.GetBytes(0x38000080u), 0);
        float inv24 = BitConverter.ToSingle(BitConverter.GetBytes(0x34000001u), 0);
        for (int i = 0; i < ps.Count; i++)
        {
            var p = ps[i];
            int at = DataStart + i * 12;
            w[i * 2] = (uint)at;
            float push = 2.5f + 5f * p.Step * p.Step;
            Vector3 from = p.At - encPos;
            float far = Vector3.Dot(from, encZ) + push;
            float range = (EncNearFar.y - EncNearFar.x) + push;
            uint depth = (uint)Mathf.RoundToInt((far - EncNearFar.x) / range / inv24);
            float nx = Vector3.Dot(from, encX) / (far * EncNearFar.z * EncNearFar.w), ny = Vector3.Dot(from, encY) / (far * EncNearFar.z);
            uint ex = (uint)Mathf.Clamp(Mathf.RoundToInt((nx + 1f) / inv16), 0, 65535), ey = (uint)Mathf.Clamp(Mathf.RoundToInt((ny + 1f) / inv16), 0, 65535);
            w[at + 0] = (depth & 0x00ffffffu) | ((uint)p.Step << 27);
            w[at + 1] = ex | (ey << 16);
            w[at + 2] = (uint)Mathf.RoundToInt(p.SizeY / 250f * 65535f) << 16;
            w[at + 3] = (uint)p.Cell | ((uint)p.Tint.a << 24);
            w[at + 4] = p.OwnAxes ? DirectionWord(p.Up, inv16) : UpWord;
            w[at + 5] = p.OwnAxes ? DirectionWord(p.Right, inv16) : RightWord;
            w[at + 6] = p.Tint.r | ((uint)p.Tint.g << 8) | ((uint)p.Tint.b << 16) | ((uint)p.Strength << 24);
            w[at + 7] = (uint)Mathf.RoundToInt(p.SizeX / 250f * 65535f) << 16;
            w[at + 8] = (uint)(p.Amount + 100);
            w[at + 9] = 100u;
            w[at + 10] = (uint)p.District;
            w[at + 11] = 0u;
        }
        return w;
    }

    sealed class Scene : IDisposable
    {
        public RenderTexture Content; public ComputeBuffer Index, Rects, Raw; public Texture2D SheetTex; public int Count;
        public void Dispose()
        {
            if (Content != null) Content.Release();
            Index?.Release(); Rects?.Release(); Raw?.Release();
            if (SheetTex != null) UnityEngine.Object.DestroyImmediate(SheetTex);
        }
    }

    static Scene MakeScene(IList<Particle> ps, Sheet sheet, ComputeShader fill)
    {
        var s = new Scene { Count = ps.Count };
        var words = Words(ps);
        s.Raw = new ComputeBuffer(words.Length, 4);
        s.Raw.SetData(words);
        s.Content = new RenderTexture(TexWidth, TexHeight, 0, GraphicsFormat.R32_UInt) { enableRandomWrite = true, filterMode = FilterMode.Point, name = "HafDrillContent" };
        s.Content.Create();
        int k = fill.FindKernel("Fill");
        fill.SetTexture(k, "_Out", s.Content);
        fill.SetBuffer(k, "_In", s.Raw);
        fill.SetInt("_Width", TexWidth);
        fill.Dispatch(k, TexWidth / 8, TexHeight / 8, 1);

        var index = new uint[512];
        index[LayerIndex * 4 + 256] = 0u;                         // where the layer's particle list starts
        index[LayerIndex * 4 + 257] = (uint)(ps.Count * 2);        // two entries a particle
        s.Index = new ComputeBuffer(index.Length, 4);
        s.Index.SetData(index);
        s.Rects = new ComputeBuffer(sheet.Cells.Length, 16);
        s.Rects.SetData(sheet.Cells);
        s.SheetTex = new Texture2D(sheet.Size, sheet.Size, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        s.SheetTex.LoadRawTextureData(sheet.Rgba);
        s.SheetTex.Apply(false, false);
        return s;
    }

    static MaterialPropertyBlock Block(Scene s, Matrix4x4 clip)
    {
        var b = new MaterialPropertyBlock();
        b.SetInt("_VisualLayerIndex", LayerIndex);                 // SetInt, as the game sets it
        b.SetTexture("_VisualContent", s.Content);
        b.SetVector("_VisualContent_TexelInfo", new Vector4(TexShift, TexWidth, TexHeight, 0f));
        b.SetBuffer("_GlobalIndex", s.Index);
        b.SetBuffer("_AtlasTexCoords", s.Rects);
        b.SetVector("_EncodingCamera0NearFarFovAspect", EncNearFar);
        b.SetVector("_EncodingCamera0Position", encPos);
        b.SetVector("_EncodingCamera0XAxis", new Vector4(encX.x, encX.y, encX.z, 0f));
        b.SetVector("_EncodingCamera0YAxis", new Vector4(encY.x, encY.y, encY.z, 0f));
        b.SetVector("_EncodingCamera0ZAxis", new Vector4(encZ.x, encZ.y, encZ.z, 0f));
        b.SetMatrix("_CameraWorldToClipMatrix", clip);
        return b;
    }

    // As in the game: the encoding camera and the camera matrix are GLOBALS, everything else is on the block. A value
    // on the material then has to shadow its global (Patches/CameraIconTurn.cs stands on that).
    static void CameraGlobals(Matrix4x4 clip)
    {
        Shader.SetGlobalVector("_EncodingCamera0NearFarFovAspect", EncNearFar);
        Shader.SetGlobalVector("_EncodingCamera0Position", encPos);
        Shader.SetGlobalVector("_EncodingCamera0XAxis", new Vector4(encX.x, encX.y, encX.z, 0f));
        Shader.SetGlobalVector("_EncodingCamera0YAxis", new Vector4(encY.x, encY.y, encY.z, 0f));
        Shader.SetGlobalVector("_EncodingCamera0ZAxis", new Vector4(encZ.x, encZ.y, encZ.z, 0f));
        Shader.SetGlobalMatrix("_CameraWorldToClipMatrix", clip);
    }

    static Color32[] DrawWithGlobals(Material m, Scene s) => Draw(m, s, ContentBlock(s));

    static MaterialPropertyBlock ContentBlock(Scene s)
    {
        var b = new MaterialPropertyBlock();
        b.SetInt("_VisualLayerIndex", LayerIndex);
        b.SetTexture("_VisualContent", s.Content);
        b.SetVector("_VisualContent_TexelInfo", new Vector4(TexShift, TexWidth, TexHeight, 0f));
        b.SetBuffer("_GlobalIndex", s.Index);
        b.SetBuffer("_AtlasTexCoords", s.Rects);
        return b;
    }

    /// <summary>One frame in the game's order: the draw is RECORDED first (the game does that in the camera's pre-cull),
    /// the matrix is bound, HAF writes the material, and only then is the recorded buffer executed, through a
    /// ScriptableRenderContext. The other rows write first and record after.</summary>
    static Color32[] DrawInTheGamesOrder(Material m, Scene s, Matrix4x4 clip, Action write)
    {
        var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var recorded = new CommandBuffer { name = "HafDrillRecorded" };
        recorded.DrawProcedural(Matrix4x4.identity, m, 0, MeshTopology.Triangles, 6 * s.Count, 1, ContentBlock(s));
        var go = new GameObject("HafDrillPipelineCamera");
        var pipelineWas = GraphicsSettings.renderPipelineAsset;
        var asset = ScriptableObject.CreateInstance<HafDrillPipelineAsset>();
        bool drawn = false;
        HafDrillPipeline.Frame = context =>
        {
            var bind = new CommandBuffer { name = "HafDrillBind" };
            bind.SetRenderTarget(rt);
            bind.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
            bind.SetGlobalMatrix("_CameraWorldToClipMatrix", clip);
            context.ExecuteCommandBuffer(bind);
            bind.Release();
            write();
            context.ExecuteCommandBuffer(recorded);
            context.Submit();
            drawn = true;
        };
        try
        {
            GraphicsSettings.renderPipelineAsset = asset;
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.targetTexture = rt;
            cam.Render();
            if (!drawn) throw new InvalidOperationException("the drill's render pipeline did not run");
            return Read(rt);
        }
        finally
        {
            HafDrillPipeline.Frame = null;
            GraphicsSettings.renderPipelineAsset = pipelineWas;
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(asset);
            recorded.Release();
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    /// <summary>The camera the game's map camera is like: looking down at the middle from the south, tilt in degrees below the horizon.</summary>
    static Matrix4x4 Clip(float tilt, float turn, float distance, bool flipY, float offX = 0f, float offY = 0f)
    {
        var go = new GameObject("HafDrillCamera");
        try
        {
            var cam = go.AddComponent<Camera>();
            cam.enabled = false; cam.fieldOfView = 35f; cam.aspect = W / (float)H; cam.nearClipPlane = 0.3f; cam.farClipPlane = 500f;
            go.transform.rotation = Quaternion.Euler(tilt, turn, 0f);
            go.transform.position = -(go.transform.forward * distance);
            // off its centre, as the game's projection is with a jitter or with a part of the screen magnified
            var projection = cam.projectionMatrix;
            projection[0, 2] = offX; projection[1, 2] = offY;
            return GL.GetGPUProjectionMatrix(projection, flipY) * cam.worldToCameraMatrix;
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    static Color32[] Draw(Material m, Scene s, Matrix4x4 clip) => Draw(m, s, Block(s, clip));

    static Color32[] Draw(Material m, Scene s, MaterialPropertyBlock block)
    {
        var rt = RenderTexture.GetTemporary(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var cb = new CommandBuffer { name = "HafDrill" };
        cb.SetRenderTarget(rt);
        cb.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
        cb.DrawProcedural(Matrix4x4.identity, m, 0, MeshTopology.Triangles, 6 * s.Count, 1, block);
        Graphics.ExecuteCommandBuffer(cb);
        cb.Release();
        var px = Read(rt);
        RenderTexture.ReleaseTemporary(rt);
        return px;
    }

    static Color32[] Read(RenderTexture rt)
    {
        var was = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
        tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
        tex.Apply(false, false);
        RenderTexture.active = was;
        var px = tex.GetPixels32();
        UnityEngine.Object.DestroyImmediate(tex);
        return px;
    }

    // ---- reading what was drawn ----

    static void Save(string name, Color32[] px)
    {
        if (string.IsNullOrEmpty(imageDir)) return;
        // over the green of a map, so what is see-through shows as it would in the game (colours are premultiplied)
        var shown = new Color32[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            float rest = 1f - px[i].a / 255f;
            shown[i] = new Color32((byte)Mathf.Min(255f, px[i].r + 86f * rest), (byte)Mathf.Min(255f, px[i].g + 122f * rest), (byte)Mathf.Min(255f, px[i].b + 70f * rest), 255);
        }
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
        tex.SetPixels32(shown);
        File.WriteAllBytes(Path.Combine(imageDir, name + ".png"), tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
    }

    static int Covered(Color32[] px) { int n = 0; foreach (var c in px) if (c.a > 0) n++; return n; }

    static string Compare(Color32[] a, Color32[] b, out int worst, out int differing)
    {
        worst = 0; differing = 0;
        for (int i = 0; i < a.Length; i++)
        {
            int d = Mathf.Max(Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g)), Mathf.Max(Mathf.Abs(a[i].b - b[i].b), Mathf.Abs(a[i].a - b[i].a)));
            if (d > 0) differing++;
            if (d > worst) worst = d;
        }
        return $"{differing} of {a.Length} pixels differ, the largest step {worst} of 255; {Covered(a)} and {Covered(b)} pixels drawn";
    }

    static bool Box(Color32[] px, out int x0, out int y0, out int x1, out int y1)
    {
        x0 = W; y0 = H; x1 = -1; y1 = -1;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (px[y * W + x].a > 127) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
        return x1 >= 0;
    }

    static Color32[] FlipRows(Color32[] px)
    {
        var o = new Color32[px.Length];
        for (int y = 0; y < H; y++) Array.Copy(px, y * W, o, (H - 1 - y) * W, W);
        return o;
    }

    // ---- a sheet of its own: plain shapes, so a wrong cell or a wrong digit is a wrong picture ----

    const int Grid = 7, CellPx = 256, Gutter = 8, Pitch = CellPx + 2 * Gutter;

    static Vector4 CellRect(int cell)
    {
        float s = Grid * Pitch;
        int x = (cell % Grid) * Pitch + Gutter, y = (cell / Grid) * Pitch + Gutter;
        return new Vector4(x / s, y / s, (x + CellPx) / s, (y + CellPx) / s);
    }

    static Sheet PlainSheet()
    {
        int size = Grid * Pitch;
        var sheet = new Sheet { Size = size, Rgba = new byte[size * size * 4], Cells = new Vector4[Grid * Grid], IconWindow = CellPx / (float)size, Mark = 900f, Number = new Vector4(0.5f, 0.3f, 0.4f, 0.68f) };
        for (int cell = 0; cell < Grid * Grid; cell++)
        {
            sheet.Cells[cell] = CellRect(cell);
            int ox = (cell % Grid) * Pitch + Gutter, oy = (cell / Grid) * Pitch + Gutter;
            var tint = Color.HSVToRGB((cell * 0.137f) % 1f, 0.75f, 1f);
            for (int y = 0; y < CellPx; y++)
                for (int x = 0; x < CellPx; x++)
                {
                    float dx = x + 0.5f - CellPx / 2f, dy = y + 0.5f - CellPx / 2f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(CellPx * 0.42f - d);                    // a disc with a soft edge of one pixel
                    bool notch = y > CellPx * 0.72f && Mathf.Abs(dx) < CellPx * 0.06f;   // a notch at the top: which way is up
                    bool frame = x < 3 || y < 3 || x >= CellPx - 3 || y >= CellPx - 3;      // the cell's own edge
                    int o = ((oy + y) * size + ox + x) * 4;
                    Color c = notch ? Color.black : tint;
                    if (frame) { c = Color.white; a = 0.5f; }
                    sheet.Rgba[o] = (byte)(c.r * 255f); sheet.Rgba[o + 1] = (byte)(c.g * 255f); sheet.Rgba[o + 2] = (byte)(c.b * 255f); sheet.Rgba[o + 3] = (byte)(a * 255f);
                }
        }
        // the digits: one cell, four boxes a row; digit d is d + 1 white bars on black
        int digitCell = Grid * Grid - 1;
        var r = CellRect(digitCell);
        int dox = (digitCell % Grid) * Pitch + Gutter, doy = (digitCell / Grid) * Pitch + Gutter;
        for (int d = 0; d < 10; d++)
        {
            int bx = (d % 4) * 64, by = (d / 4) * 85;
            sheet.Digits[d] = new Vector4(r.x + bx / (float)size, r.y + by / (float)size, r.x + (bx + 64) / (float)size, r.y + (by + 85) / (float)size);
            for (int y = 0; y < 85; y++)
                for (int x = 0; x < 64; x++)
                {
                    int o = ((doy + by + y) * size + dox + bx + x) * 4;
                    bool bar = y < (d + 1) * 8 && (y / 4) % 2 == 0 && x > 6 && x < 58;
                    byte v = bar ? (byte)255 : (byte)0;
                    sheet.Rgba[o] = v; sheet.Rgba[o + 1] = v; sheet.Rgba[o + 2] = v; sheet.Rgba[o + 3] = 255;
                }
        }
        return sheet;
    }

    // ---- the plugin's own rules and loader ----

    const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static Type PluginType(string name)
    {
        foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "HumankindAssetFramework") return a.GetType("HumankindAssetFramework." + name, true);
        throw new Exception("the plugin's assembly is not in the project");
    }

    static object Rules(string method, params object[] args) => PluginType("YieldClusterRules").GetMethod(method, Any).Invoke(null, args);
    static T RulesConst<T>(string name) => (T)PluginType("YieldClusterRules").GetField(name, Any).GetRawConstantValue();

    static Vector4 Rect(string method, int index)
    {
        var args = new object[] { index, 0f, 0f, 0f, 0f };
        Rules(method, args);
        return new Vector4((float)args[1], (float)args[2], (float)args[3], (float)args[4]);
    }

    static readonly string[] YieldNames = { "Food", "Industry", "Money", "Science", "Influence", "PublicOrder", "Faith" };

    // A picture as a paint tool writes one: a shape with soft edges on nothing. Rows from the bottom.
    static byte[] PlainIcon(int yield, int size)
    {
        var px = new byte[size * size * 4];
        var tint = Color.HSVToRGB(yield / 7f, 0.7f, 0.95f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f;
                float edge = yield % 2 == 0 ? Mathf.Sqrt(dx * dx + dy * dy) : Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) * 1.1f;
                float a = Mathf.Clamp01(size * 0.46f - edge);
                float shade = 0.75f + 0.25f * (y / (float)size);
                int o = (y * size + x) * 4;
                px[o] = (byte)(tint.r * shade * 255f); px[o + 1] = (byte)(tint.g * shade * 255f); px[o + 2] = (byte)(tint.b * shade * 255f); px[o + 3] = (byte)(a * 255f);
            }
        return px;
    }

    /// <summary>The sheet as the plugin paints it for the game, with what the plugin gives the shader about it.</summary>
    static Sheet RealSheet(string iconDir, out string line)
    {
        var icons = new byte[7][]; var widths = new int[7]; var heights = new int[7];
        int read = 0;
        for (int t = 0; t < 7; t++)
        {
            string file = string.IsNullOrEmpty(iconDir) ? "" : Path.Combine(iconDir, YieldNames[t] + ".png");
            if (file.Length > 0 && File.Exists(file))
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                if (tex.LoadImage(File.ReadAllBytes(file)))
                {
                    var c = tex.GetPixels32();
                    icons[t] = new byte[c.Length * 4];
                    for (int i = 0; i < c.Length; i++) { icons[t][i * 4] = c[i].r; icons[t][i * 4 + 1] = c[i].g; icons[t][i * 4 + 2] = c[i].b; icons[t][i * 4 + 3] = c[i].a; }
                    widths[t] = tex.width; heights[t] = tex.height; read++;
                }
                UnityEngine.Object.DestroyImmediate(tex);
            }
            if (icons[t] == null) { icons[t] = PlainIcon(t, 128); widths[t] = 128; heights[t] = 128; }
        }
        var settings = Activator.CreateInstance(PluginType("YieldClusterRules+Settings"), true);
        settings.GetType().GetField("Shader").SetValue(settings, true);     // the large icons are painted for HAF's shader only
        var paint = new object[] { icons, widths, heights, settings, -1 };
        var rgba = Rules("PaintSheet", paint) as byte[];
        int size = RulesConst<int>("SheetPx"), types = RulesConst<int>("TypeCount");
        line = rgba == null ? "no sheet, yield " + paint[4] : $"{size} px, {types} cells and the digits, {read} of 7 pictures from files";
        if (rgba == null) return null;
        var sheet = new Sheet { Size = size, Rgba = rgba, Cells = new Vector4[types], IconWindow = RulesConst<float>("IconSizeLook"), Mark = RulesConst<int>("Mark"), DigitBox = RulesConst<float>("DigitBoxAspect") };
        for (int cell = 0; cell < types; cell++) sheet.Cells[cell] = Rect("CellUv", cell);
        for (int d = 0; d < 10; d++) sheet.Digits[d] = Rect("DigitUv", d);
        var place = new object[] { settings, 0f, 0f, 0f, 0f };
        Rules("NumberPlace", place);
        sheet.Number = new Vector4((float)place[1], (float)place[2], (float)place[3], (float)place[4]);
        return sheet;
    }

    static int ClusterCell(int yield, int count) => (int)Rules("Cell", yield, count);
    static int BigCell(int yield) => (int)Rules("BigCell", yield);

    // Three tiles of a map, their yields in the ring the game's kernel lays them in (radius 1 + n/7 for n yields).
    static List<Particle> Tiles(int mark)
    {
        var ps = new List<Particle>();
        var tiles = new[]
        {
            new[] { 0, 2, 1, 3, 2, 12 },             // food 2, industry 3, money 12
            new[] { 0, 5, 3, 1, 6, 7, 4, 104 },      // food 5, science 1, faith 7, influence 104
            new[] { 1, 4, 0, 28 },                   // industry 4, food 28
        };
        for (int t = 0; t < tiles.Length; t++)
        {
            int n = tiles[t].Length / 2;
            float radius = 1f + n / 7f;
            for (int i = 0; i < n; i++)
            {
                int yield = tiles[t][i * 2], amount = tiles[t][i * 2 + 1];
                float a = Mathf.PI / 2f + i * Mathf.PI * 2f / n;
                bool cluster = amount <= 5;
                float sizeOf = 1.6f * (1f - Mathf.Exp(-1.038741f * (cluster ? mark : amount)));
                ps.Add(new Particle
                {
                    At = new Vector3((t - 1) * 6.9f + Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius),
                    Cell = cluster ? ClusterCell(yield, amount) : BigCell(yield), Amount = cluster ? mark : amount, SizeX = sizeOf, SizeY = sizeOf,
                });
            }
        }
        return ps;
    }

    static string Sha(byte[] bytes)
    {
        using (var sha = System.Security.Cryptography.SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }

    static List<Particle> Ring()
    {
        var ps = new List<Particle>();
        // a tile's worth and more: sizes, tints and amounts the kernel would write, around the middle
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.PI * 2f / 9f;
            ps.Add(new Particle
            {
                At = new Vector3(Mathf.Cos(a) * 5.2f, 0.4f * (i % 3), Mathf.Sin(a) * 4.1f), Cell = (i * 5) % 35, Amount = 1 + i,
                SizeX = 1.6f * (1f - Mathf.Exp(-1.038741f * (1 + i))), SizeY = 1.6f * (1f - Mathf.Exp(-1.038741f * (1 + i))),
                Tint = new Color32((byte)(255 - i * 9), 255, (byte)(200 + i * 5), (byte)(255 - i * 20)), Strength = (byte)(255 - i * 6),
            });
        }
        ps.Add(new Particle { At = new Vector3(0f, 0f, 0f), Cell = 7, Amount = 4 });
        ps.Add(new Particle { At = new Vector3(1.9f, 0f, 0.3f), Cell = 8, Amount = 0 });          // no amount: not drawn
        return ps;
    }

    // What a yield particle never is, and the game's vertex program still has a path for: the other depth steps,
    // the wider quad of the district placement preview (drawn even at an amount of 0), directions of its own, some
    // of them pointing under the map (the folded half of the code), a width that is not its height.
    static List<Particle> Others()
    {
        var ps = new List<Particle>();
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI * 2f / 12f;
            var p = new Particle
            {
                At = new Vector3(Mathf.Cos(a) * 5.6f, 0.3f * (i % 4), Mathf.Sin(a) * 4.4f), Cell = (i * 3 + 1) % 35, Amount = i % 5 == 4 ? 0 : 2 + i,
                SizeX = 0.7f + 0.07f * i, SizeY = 1.55f - 0.06f * i, Step = i % 4, District = i % 5 == 4 || i == 2 ? 1 : 0,
                Tint = new Color32(255, (byte)(255 - i * 7), 230, 255),
            };
            if (i % 3 != 0)
            {
                p.OwnAxes = true;
                p.Up = new Vector3(0.3f * Mathf.Sin(i), i % 2 == 0 ? 0.5f : -0.4f, i < 6 ? 0.8f : -0.7f);
                p.Right = new Vector3(i % 4 < 2 ? 0.9f : -0.8f, 0.2f * Mathf.Cos(i), i % 2 == 0 ? -0.35f : 0.3f);
            }
            ps.Add(p);
        }
        return ps;
    }

    // Real Unity textures and the production repaint debounce, without a renderer or a game session.
    static void SheetTransitionRows()
    {
        var k = PluginType("YieldIconClusters");
        var rules = PluginType("YieldClusterRules");
        var settingsType = rules.GetNestedType("Settings", Any);
        var settings = Activator.CreateInstance(settingsType);
        var icons = new byte[7][];
        for (int i = 0; i < icons.Length; i++) icons[i] = new byte[] { 255, 255, 255, 255 };
        k.GetField("icons", Any).SetValue(null, icons);
        k.GetField("iconWidths", Any).SetValue(null, new[] { 1, 1, 1, 1, 1, 1, 1 });
        k.GetField("iconHeights", Any).SetValue(null, new[] { 1, 1, 1, 1, 1, 1, 1 });
        k.GetField("sheetLogged", Any).SetValue(null, true);
        var ensure = k.GetMethod("EnsureSheet", Any);
        var texture = k.GetField("sheet", Any);
        ensure.Invoke(null, new[] { settings });
        var flat = (Texture2D)texture.GetValue(null);
        settingsType.GetField("Shader").SetValue(settings, true);
        ensure.Invoke(null, new[] { settings });
        var numbered = (Texture2D)texture.GetValue(null);
        Row(!ReferenceEquals(flat, numbered), "enabling the shader paints its large icons before the repaint delay can return an old sheet");
        settingsType.GetField("BigSize").SetValue(settings, 0.6f);
        ensure.Invoke(null, new[] { settings });
        Row(ReferenceEquals(numbered, texture.GetValue(null)), "a size slider still waits for the repaint delay");
        settingsType.GetField("Shader").SetValue(settings, false);
        ensure.Invoke(null, new[] { settings });
        Row(!ReferenceEquals(numbered, texture.GetValue(null)), "disabling the shader changes the sheet mode without waiting for a slider");
        UnityEngine.Object.DestroyImmediate((Texture2D)texture.GetValue(null));
        texture.SetValue(null, null);
    }

    // ---- the drill ----

    static void Body()
    {
        string bundleDir = Arg("-hafYieldShaderBundle");
        string gameDir = Arg("-hafYieldShaderGame") ?? "";
        string use = Arg("-hafYieldShaderUse") ?? "";
        string iconDir = Arg("-hafYieldShaderIcons") ?? "";
        imageDir = Arg("-hafYieldShaderImages");
        if (!string.IsNullOrEmpty(imageDir)) Directory.CreateDirectory(imageDir);
        report.AppendLine($"graphics: {SystemInfo.graphicsDeviceType} on {SystemInfo.graphicsDeviceName}; Unity {Application.unityVersion}");
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11) { Row(false, "the editor runs on Direct3D 11 (the game's own)", SystemInfo.graphicsDeviceType.ToString()); return; }

        // 1. build
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var source = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "HafYieldIcons.shader");
        var fill = AssetDatabase.LoadAssetAtPath<ComputeShader>(Folder + "HafFill.compute");
        string messages = "";
        if (source != null) foreach (var m in ShaderUtil.GetShaderMessages(source)) messages += $"{m.severity}: {m.message} ({m.file}:{m.line}) ";
        Row(source != null && !ShaderUtil.ShaderHasError(source), "the shader's source compiles", messages);
        Row(messages.Length == 0, "without a warning", messages);
        if (source == null || fill == null) return;
        Directory.CreateDirectory(bundleDir);
        var build = new AssetBundleBuild { assetBundleName = BundleName, assetNames = new[] { Folder + "HafYieldIcons.shader" } };
        var manifest = BuildPipeline.BuildAssetBundles(bundleDir, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, BuildTarget.StandaloneWindows64);
        string bundlePath = Path.Combine(bundleDir, BundleName);
        Row(manifest != null && File.Exists(bundlePath), "the bundle is built", File.Exists(bundlePath) ? new FileInfo(bundlePath).Length + " bytes" : "no file");
        if (!File.Exists(bundlePath)) return;

        // 2. the shader, the way the game gets it
        var loaderType = PluginType("YieldIconShader");
        Shader haf = null;
        AssetBundle bundle = null;
        if (use.Length > 0)
        {
            // the bundle the plugin carries, through the plugin's own loader
            var carried = loaderType.GetMethod("Read", Any).Invoke(null, null) as byte[];
            Row(carried != null && Sha(carried) == Sha(File.ReadAllBytes(use)), "the plugin carries the bundle in Patches/Resources", carried == null ? "no resource in the DLL" : carried.Length + " bytes");
            var ready = new object[] { null };
            bool ok = (bool)loaderType.GetMethod("Ready", Any).Invoke(null, ready);
            haf = loaderType.GetProperty("Shader", Any).GetValue(null) as Shader;
            Row(ok && haf != null && haf.isSupported, "the plugin's own loader gives the shader from it, and this graphics card supports it", ok ? "" : "refused: " + ready[0]);
            bool same = carried != null && Sha(carried) == Sha(File.ReadAllBytes(bundlePath));
            report.AppendLine("      a build from the source now is " + (same ? "byte for byte the bundle the plugin carries" : "not byte for byte the carried bundle (the stamp holds the source it was built from)"));
        }
        else
        {
            // a new build: read from memory by the shader's name, as the plugin's loader does, and handed to the plugin
            bundle = AssetBundle.LoadFromMemory(File.ReadAllBytes(bundlePath));
            Row(bundle != null, "the new bundle is read from memory");
            if (bundle != null) foreach (var s in bundle.LoadAllAssets<Shader>()) if (s.name == ShaderName) haf = s;
            Row(haf != null && haf.isSupported, "it gives the shader, and this graphics card supports it", haf == null ? "not in the bundle" : "isSupported " + haf.isSupported);
            if (haf != null)
            {
                loaderType.GetField("shader", Any).SetValue(null, haf);
                loaderType.GetField("tried", Any).SetValue(null, true);
                loaderType.GetField("markId", Any).SetValue(null, Shader.PropertyToID("_HafMark"));
            }
        }
        if (haf == null) return;
        Row(haf.passCount == 1, "one pass (the game draws pass 0 of whatever the material holds)", haf.passCount.ToString());
        SheetTransitionRows();

        var sheet = PlainSheet();
        var ring = Ring();
        var views = new[] { Clip(50f, 0f, 30f, true), Clip(30f, 25f, 34f, true), Clip(78f, -140f, 26f, false) };
        string[] viewNames = { "tilt 50", "tilt 30 turned 25", "tilt 78 turned -140, rows the other way up" };

        var exact = new Material(haf); exact.EnableKeyword("HAF_EXACT");
        var own = new Material(haf);
        foreach (var m in new[] { exact, own })
        {
            m.SetFloat("_IconSize", sheet.IconWindow); m.SetFloat("_IconAltitude", 0.08f);
            m.SetFloat("_HafStand", 0f); m.SetFloat("_HafMark", sheet.Mark); m.SetVector("_HafNumber", sheet.Number); m.SetVectorArray("_HafDigits", sheet.Digits); m.SetFloat("_HafDigitBox", sheet.DigitBox);
        }

        using (var scene = MakeScene(ring, sheet, fill))
        {
            exact.SetTexture("_MainTex", scene.SheetTex); own.SetTexture("_MainTex", scene.SheetTex);

            // 3. against the game's own shader
            Shader game = null;
            AssetBundle gameBundle = null;
            string gamePath = gameDir.Length > 0 ? Path.Combine(gameDir, "AssetBundles/InstancingAndFx/instancingandfx.assetbundle") : "";
            if (gamePath.Length > 0 && File.Exists(gamePath))
            {
                gameBundle = AssetBundle.LoadFromFile(gamePath);
                // the shader is no named asset of that bundle: it comes in with what names it
                int named = 0, shaders = 0;
                if (gameBundle != null)
                {
                    named = gameBundle.LoadAllAssets().Length;
                    foreach (var s in Resources.FindObjectsOfTypeAll<Shader>()) { shaders++; if (s.name == GameShaderName) game = s; }
                }
                report.AppendLine($"      the game's bundle: {(gameBundle == null ? "not read" : named + " named assets")}, {shaders} shaders in memory, '{GameShaderName}' {(game != null ? "found" : "NOT found")}");
            }
            if (game == null) Skip("HAF's exact variant draws what the game's shader draws, and the plugin's swap on the game's material", gamePath.Length == 0 ? "no game folder given" : "the game's shader was not found in " + gamePath);
            else
            {
                var theirs = new Material(game); theirs.EnableKeyword("ICON");
                theirs.SetTexture("_MainTex", scene.SheetTex); theirs.SetFloat("_IconSize", sheet.IconWindow); theirs.SetFloat("_IconAltitude", 0.08f);
                for (int v = 0; v < views.Length; v++)
                {
                    var a = Draw(theirs, scene, views[v]);
                    var b = Draw(exact, scene, views[v]);
                    Save("game_" + v, a); Save("exact_" + v, b);
                    string line = Compare(a, b, out int worst, out int differing);
                    Row(Covered(a) > 2000, $"the game's shader draws the made-up particles ({viewNames[v]})", Covered(a) + " pixels");
                    Row(differing == 0 && Covered(a) > 2000, $"HAF's exact variant draws what the game's shader draws, to the last step of every pixel ({viewNames[v]})", line);
                }
                // a narrower window, as the restyle sets one: the other branch of the icon program
                theirs.SetFloat("_IconSize", sheet.IconWindow * 0.6f); exact.SetFloat("_IconSize", sheet.IconWindow * 0.6f);
                {
                    var a = Draw(theirs, scene, views[0]); var b = Draw(exact, scene, views[0]);
                    string line = Compare(a, b, out int _, out int differing);
                    Row(differing == 0 && Covered(a) > 500, "the same with a narrower icon window", line);
                }
                // and with the particles a yield never is, in a scene of their own
                using (var others = MakeScene(Others(), sheet, fill))
                {
                    theirs.SetTexture("_MainTex", others.SheetTex); exact.SetTexture("_MainTex", others.SheetTex);
                    theirs.SetFloat("_IconSize", sheet.IconWindow); exact.SetFloat("_IconSize", sheet.IconWindow);
                    int most = 0, least = int.MaxValue; string lines = "";
                    for (int v = 0; v < 2; v++)
                    {
                        var a = Draw(theirs, others, views[v]); var b = Draw(exact, others, views[v]);
                        Save("others_game_" + v, a);
                        lines += Compare(a, b, out int _, out int differing) + (v == 0 ? " | " : "");
                        most = Mathf.Max(most, differing); least = Mathf.Min(least, Covered(a));
                    }
                    Row(most == 0 && least > 1000, "the same for particles a yield never is: other depth steps, the district preview's wider quad (drawn at an amount of 0 too), directions of their own and under the map, a width that is not the height", lines);
                    theirs.SetTexture("_MainTex", scene.SheetTex); exact.SetTexture("_MainTex", scene.SheetTex);
                    theirs.SetFloat("_IconSize", sheet.IconWindow * 0.6f);
                }
                exact.SetFloat("_IconSize", sheet.IconWindow);

                // 3b. the yield icons turned with the map (Patches/CameraIconTurn.cs). The plugin's own writer puts the
                // turned frame on a material; the game's shader then has to draw what particles with turned directions
                // would draw from the same camera. Both passes of the game's shader: the icon, and the disc with the number.
                EncodingCameraAside();
                try
                {
                using (var aside = MakeScene(ring, sheet, fill))
                {
                    var write = PluginType("CameraIconTurn").GetMethod("WriteFrame", Any);
                    theirs.SetFloat("_IconSize", sheet.IconWindow);
                    float[] headings = { 90f, 180f, -135f, 37f };
                    Func<float, List<Particle>> turnedRing = heading =>
                    {
                        float sin = Mathf.Sin(heading * Mathf.Deg2Rad), cos = Mathf.Cos(heading * Mathf.Deg2Rad);
                        var ps = Ring();
                        foreach (var p in ps) { p.OwnAxes = true; p.Up = new Vector3(sin, 0f, cos); p.Right = new Vector3(cos, 0f, -sin); }
                        return ps;
                    };
                    int plainDiffers = 0; string plainLine = "";
                    foreach (string keyword in new[] { "ICON", "BACKGROUND" })
                    {
                        var untouched = new Material(theirs); untouched.DisableKeyword("ICON"); untouched.EnableKeyword(keyword); untouched.SetFloat("_IconAltitude", 0f);
                        bool all = true; int leastControl = int.MaxValue; string lines = "";
                        foreach (float heading in headings)
                        {
                            var clip = Clip(45f, heading, 30f, true);
                            Color32[] want;
                            using (var turned = MakeScene(turnedRing(heading), sheet, fill)) { untouched.SetTexture("_MainTex", turned.SheetTex); want = Draw(untouched, turned, clip); }
                            untouched.SetTexture("_MainTex", aside.SheetTex);
                            CameraGlobals(clip);
                            var control = DrawWithGlobals(untouched, aside);            // north-facing icons from the turned camera: what the game draws today
                            // two materials, as a layer has (its run-time one and its full-size one): the SECOND is drawn with
                            var first = new Material(untouched); var written = new Material(untouched);
                            write.Invoke(null, new object[] { new List<Material> { first, written }, heading, clip });
                            var got = DrawWithGlobals(written, aside);
                            UnityEngine.Object.DestroyImmediate(first); UnityEngine.Object.DestroyImmediate(written);
                            Save("turn_" + keyword.ToLowerInvariant() + "_" + heading + "_want", want); Save("turn_" + keyword.ToLowerInvariant() + "_" + heading + "_got", got); Save("turn_" + keyword.ToLowerInvariant() + "_" + heading + "_north", control);
                            all &= SameButEdges(want, got, out string atHeading);
                            int controlBeyond = Beyond(want, control);
                            leastControl = Mathf.Min(leastControl, controlBeyond);
                            lines += $"heading {heading}: {atHeading}; without HAF's values {controlBeyond} beyond one sample | ";
                        }
                        // the plain frame (nothing to turn): the game's own picture to the last step
                        {
                            var clip = Clip(45f, 0f, 30f, true);
                            CameraGlobals(clip);
                            var a = DrawWithGlobals(untouched, aside);
                            var written = new Material(untouched);
                            write.Invoke(null, new object[] { new List<Material> { written }, 0f, clip });
                            var b = DrawWithGlobals(written, aside);
                            UnityEngine.Object.DestroyImmediate(written);
                            plainLine += keyword + ": " + Compare(a, b, out int _, out int d) + "; "; plainDiffers += d + (Covered(a) > 500 ? 0 : 1);
                        }
                        UnityEngine.Object.DestroyImmediate(untouched);
                        Row(all && leastControl > 200,
                            $"the turned frame on the material: the game's shader ({(keyword == "ICON" ? "the icon pass" : "the disc and number pass")}) draws what turned icons would draw, at four headings; without HAF's values the same camera draws them facing north", lines);
                    }
                    Row(plainDiffers == 0, "the plain frame (heading 0) on the material is the game's own picture, to the last step of every pixel, in both passes", plainLine);

                    // the icon's shift along the map (_IconAltitude) turns with the icon: it is along the icon's own up
                    {
                        float heading = 90f, shift = 0.6f;
                        var clip = Clip(45f, heading, 30f, true);
                        var moved = turnedRing(heading); foreach (var p in moved) p.At += p.Up * shift;
                        var untouched = new Material(theirs); untouched.SetFloat("_IconAltitude", 0f);
                        Color32[] want;
                        using (var turned = MakeScene(moved, sheet, fill)) { untouched.SetTexture("_MainTex", turned.SheetTex); want = Draw(untouched, turned, clip); }
                        untouched.SetTexture("_MainTex", aside.SheetTex); untouched.SetFloat("_IconAltitude", shift);
                        CameraGlobals(clip);
                        write.Invoke(null, new object[] { new List<Material> { untouched }, heading, clip });
                        var got = DrawWithGlobals(untouched, aside);
                        UnityEngine.Object.DestroyImmediate(untouched);
                        bool same = SameButEdges(want, got, out string line);
                        // the control: the same shift along the map's z, where the game puts it for an icon facing north
                        Color32[] alongZ;
                        var north = turnedRing(heading); foreach (var p in north) p.At += new Vector3(0f, 0f, shift);
                        var plainNorth = new Material(theirs); plainNorth.SetFloat("_IconAltitude", 0f);
                        using (var turned = MakeScene(north, sheet, fill)) { plainNorth.SetTexture("_MainTex", turned.SheetTex); alongZ = Draw(plainNorth, turned, clip); }
                        UnityEngine.Object.DestroyImmediate(plainNorth);
                        int apart = Beyond(want, alongZ);
                        Row(same && apart > 200, "the icon's shift along the map turns with the icon (it runs along the icon's own up, not along the map's z)", line + $"; shifted along z instead: {apart} beyond one sample");
                    }

                    // the game's order: a draw recorded BEFORE HAF writes the material has to show what was written after.
                    // Were a material's values taken when the draw is recorded, the icons would be drawn with the last
                    // frame's camera and swim over the map while it moves.
                    {
                        const float heading = 37f, last = 90f;
                        Matrix4x4 clip = Clip(45f, heading, 30f, true), lastClip = Clip(45f, last, 30f, true);
                        Func<Material> fresh = () => { var n = new Material(theirs); n.SetFloat("_IconAltitude", 0f); n.SetTexture("_MainTex", aside.SheetTex); return n; };
                        Material writtenFirst = fresh(), carrying = fresh(), never = fresh();
                        CameraGlobals(lastClip);
                        write.Invoke(null, new object[] { new List<Material> { carrying }, last, lastClip });
                        var stale = DrawWithGlobals(carrying, aside);
                        CameraGlobals(clip);
                        write.Invoke(null, new object[] { new List<Material> { writtenFirst }, heading, clip });
                        var want = DrawWithGlobals(writtenFirst, aside);
                        var untouched = DrawWithGlobals(never, aside);
                        var afterStale = DrawInTheGamesOrder(carrying, aside, clip, () => write.Invoke(null, new object[] { new List<Material> { carrying }, heading, clip }));
                        var firstTime = DrawInTheGamesOrder(never, aside, clip, () => write.Invoke(null, new object[] { new List<Material> { never }, heading, clip }));
                        foreach (var n in new[] { writtenFirst, carrying, never }) UnityEngine.Object.DestroyImmediate(n);
                        string staleLine = Compare(want, afterStale, out int _, out int staleDiffers), firstLine = Compare(want, firstTime, out int _, out int firstDiffers);
                        int staleApart = Beyond(want, stale), northApart = Beyond(want, untouched);
                        Row(Covered(want) > 500 && staleDiffers == 0 && firstDiffers == 0 && staleApart > 200 && northApart > 200,
                            "the game's order: a draw recorded before the material is written, executed after it through a render pipeline, shows the values written last",
                            $"over the last frame's values: {staleLine}; on a material never written: {firstLine}; the last frame's values themselves: {staleApart} beyond one sample, none written: {northApart}");
                    }

                    // HAF's own shader on the cluster layer reads the same values: flat icons turn, standing ones stay as they were
                    {
                        float heading = -135f;
                        var clip = Clip(45f, heading, 30f, true);
                        own.SetFloat("_HafStand", 0f); own.SetFloat("_IconAltitude", 0f);
                        Color32[] want;
                        using (var turned = MakeScene(turnedRing(heading), sheet, fill)) { own.SetTexture("_MainTex", turned.SheetTex); want = Draw(own, turned, clip); }
                        own.SetTexture("_MainTex", aside.SheetTex);
                        CameraGlobals(clip);
                        var written = new Material(own);
                        written.SetVectorArray("_HafDigits", sheet.Digits);     // an array is not copied with a material
                        write.Invoke(null, new object[] { new List<Material> { written }, heading, clip });
                        var got = DrawWithGlobals(written, aside);
                        bool flatSame = SameButEdges(want, got, out string flatLine);
                        int flatControl = Beyond(want, DrawWithGlobals(own, aside));
                        Row(flatSame && flatControl > 200, "HAF's own shader, flat: the turned frame draws what turned icons would draw", flatLine + $"; without HAF's values {flatControl} beyond one sample");
                        own.SetFloat("_HafStand", 1f); written.SetFloat("_HafStand", 1f);
                        var standing = DrawWithGlobals(own, aside);
                        var standingWritten = DrawWithGlobals(written, aside);
                        UnityEngine.Object.DestroyImmediate(written);
                        own.SetFloat("_HafStand", 0f); own.SetFloat("_IconAltitude", 0.08f);
                        bool standSame = SameButEdges(standing, standingWritten, out string standLine);
                        Row(standSame, "HAF's own shader, standing: icons that face the camera are drawn as before under the turned frame", standLine);
                    }
                    theirs.SetFloat("_IconSize", sheet.IconWindow * 0.6f);
                    theirs.SetTexture("_MainTex", scene.SheetTex); own.SetTexture("_MainTex", scene.SheetTex);
                }
                }
                finally { EncodingCameraDefault(); }

                // the plugin's own swap: HAF's shader on the game's material, and off again
                theirs.SetFloat("_IconSize", sheet.IconWindow);
                var before = Draw(theirs, scene, views[0]);
                var swap = loaderType.GetMethod("Swap", Any);
                bool on = (bool)swap.Invoke(null, new object[] { theirs, haf });
                theirs.SetFloat("_HafStand", 0f); theirs.SetFloat("_HafMark", sheet.Mark); theirs.SetVector("_HafNumber", sheet.Number); theirs.SetVectorArray("_HafDigits", sheet.Digits); theirs.SetFloat("_HafDigitBox", sheet.DigitBox);
                var during = Draw(theirs, scene, views[0]);
                Row(on && theirs.shader == haf && Covered(during) > 2000 && game.passCount == haf.passCount, "the plugin puts HAF's shader on the game's material, and it draws; the game's shader has one pass too", Covered(during) + " pixels, " + game.passCount + " pass");
                bool stillOn = (bool)swap.Invoke(null, new object[] { theirs, null });
                var after = Draw(theirs, scene, views[0]);
                string swapLine = Compare(before, after, out int swapWorst, out int _);
                Row(!stillOn && theirs.shader == game && swapWorst == 0 && theirs.IsKeywordEnabled("ICON"), "and takes it off again: the game's shader draws what it drew before, the icon pass's keyword on", swapLine + "; keywords " + string.Join(" ", theirs.shaderKeywords));
                UnityEngine.Object.DestroyImmediate(theirs);
            }

            // 4. HAF's own variant, flat: the same places as the exact one, the edges not darkened
            {
                // every amount a cluster cell for this one (no number), as the exact variant knows no number
                own.SetFloat("_HafMark", 0f);
                var a = Draw(exact, scene, views[0]);
                var b = Draw(own, scene, views[0]);
                own.SetFloat("_HafMark", sheet.Mark);
                Save("own_flat", b);
                int solid = 0, solidOff = 0, lost = 0, gained = 0, darker = 0, brighter = 0;
                string firstOff = "";
                for (int i = 0; i < a.Length; i++)
                {
                    int sa = a[i].r + a[i].g + a[i].b, sb = b[i].r + b[i].g + b[i].b;
                    // The ring's tints fade, so "solid" is not alpha 255: a pixel inside a shape is one whose eight
                    // neighbours hold its own alpha and its own colour (no edge of cover or of colour nearby).
                    bool inside = a[i].a > 0 && i % W > 0 && i % W < W - 1 && i >= W && i < a.Length - W;
                    for (int dy = -1; dy <= 1 && inside; dy++)
                        for (int dx = -1; dx <= 1 && inside; dx++)
                        {
                            var n = a[i + dy * W + dx];
                            inside = n.a == a[i].a && n.r == a[i].r && n.g == a[i].g && n.b == a[i].b;
                        }
                    if (inside) { solid++; if (Mathf.Abs(b[i].a - a[i].a) > 1 || Mathf.Abs(sa - sb) > 3) { solidOff++; if (firstOff.Length == 0) firstOff = $"pixel {i % W},{i / W}: the game {a[i]}, HAF {b[i]}"; } }
                    if (a[i].a > 0 && b[i].a == 0) lost++;
                    if (a[i].a == 0 && b[i].a > 0) gained++;     // the game draws a pixel only when its MIDDLE is in the cell; ours takes every sample for itself
                    if (sb + 3 < sa) darker++; else if (sb > sa + 3) brighter++;
                }
                Row(solid > 1000 && solidOff == 0 && lost == 0, "HAF's own variant, flat: inside every shape the exact variant's pixel (the game's, by the rows above), and no pixel it draws is left out", $"{solid} pixels inside shapes, {solidOff} off, {lost} left out, {gained} more along the cells' edges. {firstOff}");
                Row(brighter > 300 && darker * 20 < brighter, "and its soft edges are brighter than the game's (the game multiplies an averaged colour by an averaged alpha)", $"{brighter} brighter, {darker} darker");
            }
        }

        // 5. standing: one particle, a cell that is a disc
        var one = new List<Particle> { new Particle { At = new Vector3(0f, 0f, 0f), Cell = 3, Amount = 900 } };
        using (var scene = MakeScene(one, sheet, fill))
        {
            own.SetTexture("_MainTex", scene.SheetTex);
            var view = Clip(40f, 30f, 18f, true);
            own.SetFloat("_HafStand", 0f); var flat = Draw(own, scene, view);
            own.SetFloat("_HafStand", 1f); var up = Draw(own, scene, view);
            own.SetFloat("_HafStand", 0.5f); var half = Draw(own, scene, view);
            Save("stand_0", flat); Save("stand_1", up); Save("stand_half", half);
            bool f = Box(flat, out int fx0, out int fy0, out int fx1, out int fy1), u = Box(up, out int ux0, out int uy0, out int ux1, out int uy1), hb = Box(half, out int hx0, out int hy0, out int hx1, out int hy1);
            Row(f && u && hb, "a particle is drawn flat, half way and standing");
            if (f && u && hb)
            {
                float uw = ux1 - ux0 + 1, uh = uy1 - uy0 + 1, fh = fy1 - fy0 + 1, hh = hy1 - hy0 + 1;
                Row(Mathf.Abs(uw - uh) <= 2f, "standing, the disc is round on the screen (it faces the camera)", $"{uw} by {uh} pixels");
                Row(fh < uh * 0.8f, "flat, it is seen from the side: lower than wide", $"flat {fx1 - fx0 + 1} by {fh}");
                Row(hh > fh + 2f && hh < uh - 2f, "half way is between the two", $"heights {fh}, {hh}, {uh}");
                float fcx = (fx0 + fx1) / 2f, fcy = (fy0 + fy1) / 2f, ucx = (ux0 + ux1) / 2f, ucy = (uy0 + uy1) / 2f;
                Row(Mathf.Abs(fcx - ucx) <= 2f && Mathf.Abs(fcy - ucy) <= 2f, "and it stands where it lay", $"middle {fcx},{fcy} flat, {ucx},{ucy} standing");
                // the notch at the disc's top is at the top of the screen
                int dark = 0, darkLow = 0;
                for (int y = uy0; y <= uy1; y++)
                    for (int x = ux0; x <= ux1; x++)
                    {
                        var c = up[y * W + x];
                        if (c.a > 200 && c.r + c.g + c.b < 60) { if (y > (uy0 + uy1) / 2) dark++; else darkLow++; }
                    }
                Row(dark > 20 && darkLow == 0, "its top is at the top of the screen", $"{dark} notch pixels in the upper half, {darkLow} in the lower");
            }
            // the same camera with the rows of its matrix flipped (a render target the other way up): the same picture, upside down
            own.SetFloat("_HafStand", 1f);
            var flipped = Draw(own, scene, Clip(40f, 30f, 18f, false));
            // the same picture, upside down; the samples inside a pixel are taken the other way round, so an edge
            // pixel may differ by a part of one step of cover, a body pixel not at all
            string line = Compare(up, FlipRows(flipped), out int worst, out int _);
            bool fb = Box(FlipRows(flipped), out int bx0, out int by0, out int bx1, out int by1);
            Row(fb && worst <= 64 && Mathf.Abs(bx0 - ux0) <= 1 && Mathf.Abs(bx1 - ux1) <= 1 && Mathf.Abs(by0 - uy0) <= 1 && Mathf.Abs(by1 - uy1) <= 1, "a camera matrix with its rows the other way up stands the icon the same way up", line);
            // and looked at from the other side of the map
            var back = Draw(own, scene, Clip(40f, 210f, 18f, true));
            Save("stand_from_north", back);
            line = Compare(up, back, out worst, out int _);
            bool bb = Box(back, out int kx0, out int ky0, out int kx1, out int ky1);
            Row(bb && worst <= 24 && Mathf.Abs(kx0 - ux0) <= 1 && Mathf.Abs(kx1 - ux1) <= 1 && Mathf.Abs(ky0 - uy0) <= 1 && Mathf.Abs(ky1 - uy1) <= 1, "from the far side of the map it looks the same: it turns with the camera", line);
        }

        // 5b. a projection off its centre: the icon still faces the camera squarely (as wide and as tall as with a
        // centred one), it only lands elsewhere on the screen
        using (var scene = MakeScene(one, sheet, fill))
        {
            own.SetTexture("_MainTex", scene.SheetTex); own.SetFloat("_HafStand", 1f);
            var centred = Draw(own, scene, Clip(40f, 30f, 7f, true));
            var off = Draw(own, scene, Clip(40f, 30f, 7f, true, 0.6f, -0.3f));
            Save("stand_off_centre", off);
            bool cb = Box(centred, out int cx0, out int cy0, out int cx1, out int cy1), ob = Box(off, out int ox0, out int oy0, out int ox1, out int oy1);
            Row(cb && ob && Mathf.Abs((ox1 - ox0) - (cx1 - cx0)) <= 1 && Mathf.Abs((oy1 - oy0) - (cy1 - cy0)) <= 1 && Mathf.Abs(ox0 - cx0) > 40,
                "a projection off its centre (a jitter, a magnified part of the screen) stands the icon just as squarely", cb && ob ? $"centred {cx1 - cx0 + 1} by {cy1 - cy0 + 1} pixels, off its centre {ox1 - ox0 + 1} by {oy1 - oy0 + 1}, {ox0 - cx0} pixels aside" : "not drawn");
        }

        // 6. the number
        var amounts = new List<Particle>();
        int[] shown = { 7, 12, 345, 900 };
        for (int i = 0; i < shown.Length; i++) amounts.Add(new Particle { At = new Vector3(-4.5f + i * 3f, 0f, 0f), Cell = 10 + i, Amount = shown[i] });
        using (var scene = MakeScene(amounts, sheet, fill))
        {
            own.SetTexture("_MainTex", scene.SheetTex);
            own.SetFloat("_HafStand", 1f);
            var view = Clip(45f, 0f, 14f, true);
            var with = Draw(own, scene, view);
            own.SetVector("_HafNumber", new Vector4(0.5f, 0.3f, 0f, 0.68f));
            var without = Draw(own, scene, view);
            own.SetVector("_HafNumber", sheet.Number);
            Save("numbers", with); Save("numbers_off", without);
            // per particle: the columns of the screen it covers, and how many pixels the number changed there
            var changed = new int[shown.Length];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var a = with[y * W + x]; var b = without[y * W + x];
                    if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) > 8) changed[Mathf.Clamp(x * shown.Length / W, 0, shown.Length - 1)]++;
                }
            Row(changed[0] > 30 && changed[1] > changed[0] && changed[2] > changed[1], "an amount is written over its icon, wider with every digit", $"pixels changed by the number: {changed[0]}, {changed[1]}, {changed[2]}");
            Row(changed[3] == 0, "a cluster cell (the amount is the mark) gets no number", changed[3] + " pixels");
        }

        // 7. the plugin's own sheet: what the game will be given
        var real = RealSheet(iconDir, out string sheetLine);
        Row(real != null, "the plugin's rules paint the sheet HAF's shader draws from", sheetLine);
        if (real != null)
        {
            own.SetFloat("_HafMark", real.Mark); own.SetVector("_HafNumber", real.Number); own.SetVectorArray("_HafDigits", real.Digits); own.SetFloat("_HafDigitBox", real.DigitBox);
            // every digit: ten amounts of one yield, one particle each time, close up
            var pictures = new List<Color32[]>();
            var whites = new int[10];
            int ex0 = W, ex1 = -1, ey0 = H, ey1 = -1;
            for (int d = 0; d < 10; d++)
            {
                var single = new List<Particle> { new Particle { At = Vector3.zero, Cell = BigCell(2), Amount = d == 0 ? 10 : d } };
                using (var scene = MakeScene(single, real, fill))
                {
                    own.SetTexture("_MainTex", scene.SheetTex); own.SetFloat("_HafStand", 1f);
                    var px = Draw(own, scene, Clip(45f, 0f, 7f, true));
                    foreach (var c in px) if (c.a == 255 && c.r > 235 && c.g > 235 && c.b > 235) whites[d]++;
                    pictures.Add(px);
                    if (d == 8)
                    {
                        Save("digit_8", px);
                        // the 8's white strokes, as wide and as tall as the plugin drew them (the plain icon under it is not white)
                        for (int y = 0; y < H; y++)
                            for (int x = 0; x < W; x++)
                            {
                                var c = px[y * W + x];
                                if (c.a == 255 && c.r > 235 && c.g > 235 && c.b > 235) { if (x < ex0) ex0 = x; if (x > ex1) ex1 = x; if (y < ey0) ey0 = y; if (y > ey1) ey1 = y; }
                            }
                    }
                }
            }
            int alike = 0;
            for (int i = 0; i < 10; i++) for (int j = i + 1; j < 10; j++) { Compare(pictures[i], pictures[j], out int w, out int _); if (w < 40) alike++; }
            Row(alike == 0, "ten amounts, ten different pictures: every digit has its own place on the sheet", alike + " pairs alike");
            Row(whites[8] > whites[1] + 150 && whites[1] > 150, "the digits are the plugin's: an 8 has more white than a 1", $"white pixels: 1 = {whites[1]}, 8 = {whites[8]}, 10 = {whites[0]}");
            // the 8 as drawn in its picture: strokes 0.13 of the height, two rings 0.38 wide and 0.80 tall together, at 0.85
            float shape = ex1 >= 0 ? (ex1 - ex0 + 1) / (float)(ey1 - ey0 + 1) : 0f;
            Row(shape > 0.50f && shape < 0.62f, "a digit keeps its own proportions on the map (an 8 is 0.56 as wide as tall)", $"{ex1 - ex0 + 1} by {ey1 - ey0 + 1} pixels, {shape.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}");

            // the order of the digits, and no mirror: 18 has its thin 1 on the left and 81 on the right, lying and standing
            var sides = new int[4];
            for (int n = 0; n < 4; n++)
            {
                var single = new List<Particle> { new Particle { At = Vector3.zero, Cell = BigCell(2), Amount = n % 2 == 0 ? 18 : 81 } };
                using (var scene = MakeScene(single, real, fill))
                {
                    own.SetTexture("_MainTex", scene.SheetTex); own.SetFloat("_HafStand", n < 2 ? 0f : 1f);
                    var px = Draw(own, scene, Clip(60f, 0f, 7f, true));
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            var c = px[y * W + x];
                            if (c.a == 255 && c.r > 235 && c.g > 235 && c.b > 235) sides[n] += x < W / 2 ? 1 : -1;
                        }
                    if (n == 2) Save("number_18", px);
                    if (n == 3)
                    {
                        // for a person: two digits whose rims meet (the 4's bar reaches into its neighbour's step)
                        var pair = new List<Particle> { new Particle { At = Vector3.zero, Cell = BigCell(2), Amount = 44 } };
                        using (var close = MakeScene(pair, real, fill)) { own.SetTexture("_MainTex", close.SheetTex); Save("number_44", Draw(own, close, Clip(60f, 0f, 3.5f, true))); }
                    }
                }
            }
            Row(sides[0] < -40 && sides[1] > 40 && sides[2] < -40 && sides[3] > 40, "a number reads from left to right, lying and standing: 18 has its thin 1 on the left, 81 on the right", $"white pixels left minus right: 18 lying {sides[0]}, 81 lying {sides[1]}, 18 standing {sides[2]}, 81 standing {sides[3]}");

            // the look: three tiles, flat and standing, for a person to judge
            using (var scene = MakeScene(Tiles((int)real.Mark), real, fill))
            {
                own.SetTexture("_MainTex", scene.SheetTex);
                own.SetFloat("_HafStand", 0f); var flat = Draw(own, scene, Clip(50f, 0f, 24f, true));
                own.SetFloat("_HafStand", 1f); var up = Draw(own, scene, Clip(50f, 0f, 24f, true));
                var low = Draw(own, scene, Clip(30f, 20f, 24f, true));
                own.SetFloat("_HafStand", 0.5f); var lean = Draw(own, scene, Clip(50f, 0f, 24f, true));
                Save("look_flat", flat); Save("look_standing", up); Save("look_standing_low_camera", low); Save("look_leaning", lean);
                Row(Covered(flat) > 3000 && Covered(up) > Covered(flat), "three tiles' yields are drawn, and standing they cover more of the screen than lying", $"{Covered(flat)} pixels flat, {Covered(up)} standing");
            }
        }

        UnityEngine.Object.DestroyImmediate(exact); UnityEngine.Object.DestroyImmediate(own);
        if (bundle != null) bundle.Unload(true);
    }
}
