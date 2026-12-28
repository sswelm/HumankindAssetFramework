// EmpireFlagMask.cs - which texels of a baked atlas belong to the model's flag, with no Unity (UniversalBaker calls these;
// Tests/EmpireFlagMaskTests.cs locks them). In a file of its own: EditorRules.cs is read by the Blender-parity drills,
// and the flag mask is none of their business.
//
// WHY (2026-12-13). The same ship model serves every empire, so a national flag on it is wrong for most of them and was
// deleted in the Vehicle Lab. The game can colour a texel by its owner: its unit shader multiplies the texture by the
// owner's first colour where a mask texture says so (Patches/EmpireTintRules.cs; seen working in the game with the F8
// empire tint test). So the bake writes that mask for the faces skinned to the rig's Flag bone, and turns those texels
// PALE in the atlas - a multiply over a red ensign would be mud; over a pale flag it is a flag in the owner's colour.
//
// A BANNER IS PLAIN (2026-12-27). The pale grey keeps a trace of the flag's own picture, by design: fine for a flag the
// owner asked to tint, wrong for a part marked Banner, which carries the owner's colour and nothing else. Seen in the
// game on the Motor Torpedo Boat: its banner, a textured naval ensign, showed that ensign in every empire's colour. So a
// banner's texels are made WHITE (`Plain`, `PlainSet`): the multiply over white is the owner's colour with nothing under it, and the
// cloth's folds are the lighting's to draw.
//
// The mask is in TEXTURE space. A texel that a flag face and another part both use cannot be tinted for one and not
// the other, so it is left alone and counted (`shared`): a flag that samples a flat colour swatch other parts use is
// the case, and the bake log says so.
using System;

/// <summary>Flag texels of an atlas: coverage, the pale set, the half-size mask (UniversalBaker calls these).</summary>
public static class EmpireFlagMask
{
    /// <summary>The Flag bone the Vehicle Lab's rig makes: "Flag", or "b012_Flag" / "A012_Flag" after the rig is converted.</summary>
    public static bool IsFlagBone(string name) =>
        name != null && (name == "Flag" || name.EndsWith("_Flag", StringComparison.Ordinal));

    /// <summary>The Banner bone the rig makes for the parts marked Banner (2026-12-15) - a child of the body bone, or of the Flag
    /// bone under the Lab's "Hide banners while moving" (2026-12-26); told by its name alone, never by its parent: "Banner", or
    /// "b012_Banner" after the rig is converted. A banner is a flag to the rig; the bake tells the two apart by this bone:
    /// a Banner is always eligible for the owner's first colour. A Flag is eligible when Flag tint is enabled.</summary>
    public static bool IsBannerBone(string name)
    {
        if (name == "Banner") return true;
        if (name == null || !name.EndsWith("_Banner", StringComparison.Ordinal)) return false;
        int at = 0, end = name.Length - "Banner".Length;
        while (at < end)
        {
            if (name[at] != 'b' && name[at] != 'A') return false;
            int digits = ++at;
            while (at < end && name[at] >= '0' && name[at] <= '9') at++;
            if (at - digits < 3 || at == end || name[at++] != '_') return false;
        }
        return true;
    }

    /// <summary>A bone whose faces this bake tints: the Banner bone always, the Flag bone when `flags` (the Factory's box).</summary>
    public static bool IsTintBone(string name, bool flags) => IsBannerBone(name) || (flags && IsFlagBone(name));

    /// <summary>Coverage bit: a face whose three vertices are all on the Flag bone touches this texel.</summary>
    public const byte Flag = 1;
    /// <summary>Coverage bit: any other face touches this texel.</summary>
    public const byte Other = 2;

    /// <summary>
    /// Adds one mesh's faces to a coverage raster of w x h texels (call once per mesh, same raster). `uv` holds u, v per
    /// vertex; `tris` three vertex indices per face. A texel counts when the face OVERLAPS it (not only its centre),
    /// so a thin flag edge is not lost. UVs outside 0..1 wrap, as the sampler does.
    /// </summary>
    public static void Rasterize(float[] uv, int[] tris, bool[] flagVertex, int w, int h, byte[] cov)
    {
        if (uv == null || tris == null || flagVertex == null || cov == null) throw new ArgumentNullException();
        if (w <= 0 || h <= 0 || cov.Length != w * h) throw new ArgumentException("coverage raster is not w x h");
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
            int a = tris[t], b = tris[t + 1], c = tris[t + 2];
            int vertices = Math.Min(uv.Length / 2, flagVertex.Length);
            if ((uint)a >= (uint)vertices || (uint)b >= (uint)vertices || (uint)c >= (uint)vertices) continue;
            byte bit = flagVertex[a] && flagVertex[b] && flagVertex[c] ? Flag : Other;
            double ax = uv[2 * a], ay = uv[2 * a + 1], bx = uv[2 * b], by = uv[2 * b + 1], cx = uv[2 * c], cy = uv[2 * c + 1];
            if (double.IsNaN(ax + ay + bx + by + cx + cy) || double.IsInfinity(ax + ay + bx + by + cx + cy)) continue;
            // fold: move the face so its lowest corner lies in the first tile; what sticks out wraps below
            double su = Math.Floor(Math.Min(ax, Math.Min(bx, cx))), sv = Math.Floor(Math.Min(ay, Math.Min(by, cy)));
            ax = (ax - su) * w; bx = (bx - su) * w; cx = (cx - su) * w;
            ay = (ay - sv) * h; by = (by - sv) * h; cy = (cy - sv) * h;
            if (Math.Max(ax, Math.Max(bx, cx)) > 4.0 * w || Math.Max(ay, Math.Max(by, cy)) > 4.0 * h)
            {
                // The work per face is bounded. An outlier on another part may sample anywhere.
                if (bit == Other)
                    for (int i = 0; i < cov.Length; i++) cov[i] |= Other;
                continue;
            }
            double area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
            if (Math.Abs(area) < 1e-9)
            {
                // No area in texture space (a flat-colour swatch pins every vertex to one point; a line is the other
                // case): mark the texels the three edges pass through.
                Line(ax, ay, bx, by, w, h, bit, cov); Line(bx, by, cx, cy, w, h, bit, cov); Line(cx, cy, ax, ay, w, h, bit, cov);
                continue;
            }
            if (area < 0) { double tx = bx, ty = by; bx = cx; by = cy; cx = tx; cy = ty; }   // counter-clockwise: inside = left of every edge
            int x0 = (int)Math.Floor(Math.Min(ax, Math.Min(bx, cx))), x1 = (int)Math.Ceiling(Math.Max(ax, Math.Max(bx, cx))) - 1;
            int y0 = (int)Math.Floor(Math.Min(ay, Math.Min(by, cy))), y1 = (int)Math.Ceiling(Math.Max(ay, Math.Max(by, cy))) - 1;
            if (x1 < x0) x1 = x0; if (y1 < y0) y1 = y0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (EdgeReaches(ax, ay, bx, by, x, y) && EdgeReaches(bx, by, cx, cy, x, y) && EdgeReaches(cx, cy, ax, ay, x, y))
                        cov[Mod(x, w) + Mod(y, h) * w] |= bit;
        }
    }

    // Does the texel square [x, x+1] x [y, y+1] reach the inner side of the edge p -> q (counter-clockwise face)?
    // With the bounding-box loop this is the separating-axis test of a triangle against a box. Touching is not reaching.
    static bool EdgeReaches(double px, double py, double qx, double qy, int x, int y)
    {
        double ea = -(qy - py), eb = qx - px;                    // E(s) = ea * (sx - px) + eb * (sy - py), > 0 inside
        double sx = ea > 0 ? x + 1 : x, sy = eb > 0 ? y + 1 : y; // the square's corner furthest inside
        return ea * (sx - px) + eb * (sy - py) > 0;
    }

    static void Line(double px, double py, double qx, double qy, int w, int h, byte bit, byte[] cov)
    {
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(qx - px), Math.Abs(qy - py)) * 2) + 1;
        for (int i = 0; i <= steps; i++)
        {
            double f = steps == 0 ? 0 : (double)i / steps;
            // A face with no area is sampled AT its points, and a filtered sample at a point reads the texels round it:
            // two along an axis unless the point is on a texel's centre. A flat-colour swatch is the case - every vertex on
            // the cell's centre, which is the corner four texels share (2026-12-15: one texel was marked, the mask over
            // it was read at a quarter or in full by the cell's position in the atlas).
            double x = px + (qx - px) * f - 0.5, y = py + (qy - py) * f - 0.5;
            int x0 = (int)Math.Floor(x), x1 = (int)Math.Ceiling(x), y0 = (int)Math.Floor(y), y1 = (int)Math.Ceiling(y);
            for (int ty = y0; ty <= y1; ty++)
                for (int tx = x0; tx <= x1; tx++)
                    cov[Mod(tx, w) + Mod(ty, h) * w] |= bit;
        }
    }

    static int Mod(int v, int m) { int r = v % m; return r < 0 ? r + m : r; }

    /// <summary>
    /// Coverage of a PACKED atlas whose cells each belong to one material (a static bake): a flag material's cell is
    /// Flag, every other cell is Other, the padding between cells is unused. `cells` holds x, y, width, height per cell
    /// as fractions of the atlas. A cell that does not land on whole texels (an atlas resized after packing) gives the
    /// flag only the texels it covers whole and another part every texel it touches, so a texel two cells share is
    /// never the flag's alone.
    /// </summary>
    public static byte[] CellCoverage(float[] cells, bool[] flagCell, int w, int h)
    {
        if (cells == null || flagCell == null) throw new ArgumentNullException();
        if (w <= 0 || h <= 0 || cells.Length != 4 * flagCell.Length) throw new ArgumentException("four numbers per cell, on a raster of w x h");
        const double Slack = 1e-3;   // of a texel: a packed cell's edge is a whole texel, written as a float fraction
        var cov = new byte[w * h];
        for (int i = 0; i < flagCell.Length; i++)
        {
            double left = (double)cells[4 * i] * w, bottom = (double)cells[4 * i + 1] * h;
            double right = left + (double)cells[4 * i + 2] * w, top = bottom + (double)cells[4 * i + 3] * h;
            if (double.IsNaN(left + bottom + right + top) || double.IsInfinity(left + bottom + right + top)) continue;
            int x0, x1, y0, y1;
            if (flagCell[i])
            {
                x0 = (int)Math.Ceiling(left - Slack); x1 = (int)Math.Floor(right + Slack);
                y0 = (int)Math.Ceiling(bottom - Slack); y1 = (int)Math.Floor(top + Slack);
            }
            else
            {
                x0 = (int)Math.Floor(left + Slack); x1 = (int)Math.Ceiling(right - Slack);
                y0 = (int)Math.Floor(bottom + Slack); y1 = (int)Math.Ceiling(top - Slack);
            }
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(w, x1); y1 = Math.Min(h, y1);
            byte bit = flagCell[i] ? Flag : Other;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    cov[x + y * w] |= bit;
        }
        return cov;
    }

    /// <summary>
    /// The texels to turn pale and tint: those only flag faces use, grown by `grow` texels into texels NO face uses (the
    /// gutter round an island, so a filtered sample at the flag's edge is still flag). Never into another part's texels.
    /// `flagOnly` = texels only the flag uses; `shared` = texels the flag shares with another part (left alone).
    /// </summary>
    public static bool[] PaleSet(byte[] cov, int w, int h, int grow, out int flagOnly, out int shared)
    {
        if (cov == null) throw new ArgumentNullException(nameof(cov));
        if (w <= 0 || h <= 0 || cov.Length != w * h) throw new ArgumentException("coverage raster is not w x h");
        var pale = new bool[cov.Length];
        flagOnly = 0; shared = 0;
        for (int i = 0; i < cov.Length; i++)
        {
            if (cov[i] == Flag) { pale[i] = true; flagOnly++; }
            else if (cov[i] == (Flag | Other)) shared++;
        }
        for (int pass = 0; pass < grow; pass++)
        {
            var next = (bool[])pale.Clone();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = x + y * w;
                    if (pale[i] || cov[i] != 0) continue;   // only an unused texel can be grown into
                    if (pale[Mod(x - 1, w) + y * w] || pale[Mod(x + 1, w) + y * w] ||
                        pale[x + Mod(y - 1, h) * w] || pale[x + Mod(y + 1, h) * w]) next[i] = true;
                }
            pale = next;
        }
        return pale;
    }

    /// <summary>
    /// A mask texel turns on when its 2x2 block contains a flag texel and its full bilinear footprint is clear
    /// of other parts. The neighbouring texels across a UV seam count because the sampler repeats.
    /// </summary>
    public static byte[] HalfMask(byte[] cov, int w, int h)
    {
        if (cov == null) throw new ArgumentNullException(nameof(cov));
        if (w <= 0 || h <= 0 || (w & 1) != 0 || (h & 1) != 0 || cov.Length != w * h) throw new ArgumentException("the raster must be w x h with both even");
        int mw = w / 2, mh = h / 2;
        var mask = new byte[mw * mh];
        for (int y = 0; y < mh; y++)
            for (int x = 0; x < mw; x++)
            {
                int left = 2 * x, bottom = 2 * y, i = left + bottom * w;
                if (cov[i] != Flag && cov[i + 1] != Flag && cov[i + w] != Flag && cov[i + w + 1] != Flag) continue;
                bool other = false;
                for (int dy = -1; dy <= 2 && !other; dy++)
                    for (int dx = -1; dx <= 2 && !other; dx++)
                        other = (cov[Mod(left + dx, w) + Mod(bottom + dy, h) * w] & Other) != 0;
                if (!other) mask[x + y * mw] = 255;
            }
        return mask;
    }

    /// <summary>
    /// A flag texel made pale: a grey between 0.65 and 1 by the texel's brightness (sRGB bytes in, one grey byte out).
    /// White stays white and the darkest field stops at 65 %, so the flag's folds and a faint trace of its pattern
    /// remain as shades of the owner's colour. A FLAG's texel under the box; a banner's is `Plain`.
    /// </summary>
    public static byte Pale(byte r, byte g, byte b)
    {
        double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
        return (byte)Math.Round(255.0 * (PaleFloor + (1.0 - PaleFloor) * lum));
    }

    /// <summary>The grey the darkest flag texel becomes (0..1).</summary>
    public const double PaleFloor = 0.65;

    /// <summary>What every colour channel of a BANNER texel becomes: white, so the game's multiply gives the owner's colour and
    /// nothing of the picture the cloth came with.</summary>
    public const byte Plain = 255;

    /// <summary>The grey a tinted texel is written as (all three channels): `Plain` for a banner's, whatever it held, and
    /// `Pale` of its own colour for a tinted flag's. The bake's one write (EmpireFlagBake.Bake) asks here.</summary>
    public static byte TintBase(byte r, byte g, byte b, bool plain) => plain ? Plain : Pale(r, g, b);

    /// <summary>
    /// Of the texels `PaleSet` chose (`pale`), those made plain: the ones a banner face uses, and the gutter round them.
    /// `bannerCov` is a coverage raster of the same size in which the Flag bit means "a BANNER face touches this texel"
    /// (the banners alone; `cov` is the raster `pale` came from, banners and tinted flags together). A texel a banner and
    /// a tinted flag both use is plain. The nearest tinted face supplies each unused gutter texel, up to `grow` texels
    /// away. Banners win ties, so a shared gutter reads white where both cloth edges are equally close.
    /// </summary>
    public static bool[] PlainSet(byte[] cov, byte[] bannerCov, bool[] pale, int w, int h, int grow)
    {
        if (cov == null || bannerCov == null || pale == null) throw new ArgumentNullException();
        if (w <= 0 || h <= 0 || cov.Length != w * h || bannerCov.Length != w * h || pale.Length != w * h)
            throw new ArgumentException("the rasters are not w x h");
        const byte flagOwner = 1, bannerOwner = 2;
        var owners = new byte[cov.Length];
        for (int i = 0; i < owners.Length; i++)
            if (pale[i] && cov[i] == Flag)
                owners[i] = (bannerCov[i] & Flag) != 0 ? bannerOwner : flagOwner;

        // Grow both colours one texel at a time. Once assigned, a gutter texel keeps its closest colour.
        var next = new byte[owners.Length];
        for (int pass = 0; pass < grow; pass++)
        {
            for (int y = 0; y < h; y++)
            {
                int row = y * w, below = Mod(y - 1, h) * w, above = Mod(y + 1, h) * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    byte owner = owners[i];
                    if (owner == 0 && pale[i] && cov[i] == 0)
                    {
                        int neighbours = owners[row + Mod(x - 1, w)] | owners[row + Mod(x + 1, w)] |
                                         owners[below + x] | owners[above + x];
                        owner = (neighbours & bannerOwner) != 0 ? bannerOwner : (byte)neighbours;
                    }
                    next[i] = owner;
                }
            }
            (owners, next) = (next, owners);
        }

        var plain = new bool[cov.Length];
        for (int i = 0; i < plain.Length; i++) plain[i] = owners[i] == bannerOwner;
        return plain;
    }

    /// <summary>The mask's size for an atlas side, rounded down to at least one texel.</summary>
    public static int MaskSide(int atlasSide) => Math.Max(1, atlasSide / 2);
}
