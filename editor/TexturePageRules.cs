// TexturePageRules.cs - FULL-SIZE PICTURES (2026-12-19, the Galeoncete: "in the Vehicle Lab I can count the year rings in
// the wood, on the baked model it is just a blur"). An atlas holds every picture of a model in one texture, so three
// 8192 px pictures get 3456 px each in an 8192 atlas. With the Model Factory's "Full-size pictures" box a large picture
// gets a texture of its own instead (a PAGE), at its own size up to the Atlas size, and the faces that use it become draw
// pieces of their own; the plugin draws each piece on an output layer that shows its page. What must stay in the atlas
// stays there: flat colours, tinted and nation flag cells, shaded and tiled materials.
// Pure rules (no UnityEngine): compiled by the editor assembly, by the plugin and by the tests - the names and the
// numbers here are what the bake writes and the plugin reads.
using System;
using System.Collections.Generic;

public static class TexturePageRules
{
    /// <summary>Most pictures of one model that get a texture of their own. Each is an output layer in the game.</summary>
    public const int MaxPages = 8;
    /// <summary>A picture with a longest side under this stays in the atlas: it is not the atlas that makes it small.</summary>
    public const int MinPictureSide = 1024;

    /// <summary>The plan for one bake. Slot 0 is the texture the unit's body piece shows, `{name}_Atlas`: the atlas when
    /// any material needs one, else the first full-size picture. Slots 1.. are the further pictures, `{name}_Atlas_P{slot}`.</summary>
    public sealed class Plan
    {
        /// <summary>Per material: the slot whose texture it reads.</summary>
        public int[] Slot;
        /// <summary>Per material: true = its picture is a slot's whole texture; false = it has a cell in the atlas (slot 0).</summary>
        public bool[] WholeTexture;
        /// <summary>Slots in all, the body's included.</summary>
        public int Slots;
        /// <summary>Is slot 0 an atlas (true) or the first full-size picture (false)?</summary>
        public bool Atlas;
        /// <summary>Distinct pictures that asked for a texture of their own and went into the atlas, for want of room.</summary>
        public int Refused;
    }

    /// <summary>Which materials get a texture of their own. `keys`: per material, the identity of its picture
    /// (AtlasCellRules.CellShareKey), null for a material that must have an atlas cell. `longSide`: the picture's longest
    /// side in pixels. Materials with equal keys share a slot. More pictures than `maxPages`: the largest keep a texture
    /// (ties: the first in material order), the others go to the atlas. When only nation flag cells would be left
    /// in the atlas, keep the smallest eligible body picture there so its primary fragment still has faces.</summary>
    public static Plan PlanPages(IList<string> keys, IList<int> longSide, int minSide = MinPictureSide, int maxPages = MaxPages,
                                 IList<bool> nationCells = null)
    {
        int n = keys?.Count ?? 0;
        var plan = new Plan { Slot = new int[n], WholeTexture = new bool[n] };
        var first = new Dictionary<string, int>(StringComparer.Ordinal);   // picture -> its first material
        var order = new List<string>();
        for (int i = 0; i < n; i++)
        {
            if (keys[i] == null || longSide == null || i >= longSide.Count || longSide[i] < minSide) continue;
            if (!first.ContainsKey(keys[i])) { first.Add(keys[i], i); order.Add(keys[i]); }
        }
        var keep = new HashSet<string>(order, StringComparer.Ordinal);
        if (order.Count > Math.Max(0, maxPages))
        {
            var bySize = new List<string>(order);
            // largest first; List.Sort is not stable, so the material order is part of the comparison
            bySize.Sort((a, b) => longSide[first[a]] != longSide[first[b]] ? longSide[first[b]].CompareTo(longSide[first[a]]) : first[a].CompareTo(first[b]));
            keep = new HashSet<string>(bySize.GetRange(0, Math.Max(0, maxPages)), StringComparer.Ordinal);
            plan.Refused = order.Count - keep.Count;
        }
        for (int i = 0; i < n; i++)
            if (keys[i] == null || !keep.Contains(keys[i])) plan.Atlas = true;
        if (plan.Atlas && nationCells != null && nationCells.Count == n && keep.Count > 0)
        {
            bool bodyUsesAtlas = false;
            for (int i = 0; i < n; i++)
                if (!nationCells[i] && (keys[i] == null || !keep.Contains(keys[i]))) { bodyUsesAtlas = true; break; }
            if (!bodyUsesAtlas)
            {
                string smallest = null;
                foreach (string key in order)
                    if (keep.Contains(key) && (smallest == null || longSide[first[key]] < longSide[first[smallest]]))
                        smallest = key;
                keep.Remove(smallest);
            }
        }
        var slotOf = new Dictionary<string, int>(StringComparer.Ordinal);
        int next = plan.Atlas ? 1 : 0;
        foreach (string key in order)
            if (keep.Contains(key)) slotOf.Add(key, next++);
        for (int i = 0; i < n; i++)
            if (keys[i] != null && slotOf.TryGetValue(keys[i], out int slot)) { plan.Slot[i] = slot; plan.WholeTexture[i] = true; }
        plan.Slots = n == 0 ? 0 : Math.Max(next, 1);
        return plan;
    }

    // WHERE A SLOT'S FACES SIT WHILE THE BAKE WORKS ON ONE MESH. The static bake joins every part into one mesh with one
    // set of texture coordinates, and several later steps copy or add vertices (faceted shading, parted twins, the nation
    // flag cut). The atlas's faces lie in the unit square. A slot's faces lie in the unit square moved 2 x slot to the
    // right, so a face still says which texture it reads after all of those steps - the way a flag's faces are told from
    // the body by their cell - and the split moves them back.
    /// <summary>The distance between two slots' squares along U.</summary>
    public const float SlotStride = 2f;
    public static float SlotOffset(int slot) => slot * SlotStride;
    /// <summary>The slot of a texture coordinate placed with <see cref="SlotOffset"/>: u in [2s, 2s + 1], with half a
    /// square of room on either side for a coordinate that lies a hair outside it.</summary>
    public static int SlotOfU(float u) => Math.Max(0, (int)Math.Floor((u + 0.5f) / SlotStride));

    // NAMES. A slot's draw pieces are overflow chunks by their name ({name}_ModelMesh_...), so every step that handles
    // chunks handles them; the tag tells the plugin which texture a chunk shows.
    /// <summary>What follows `{name}_ModelMesh` in the names of a slot's draw pieces: "" for slot 0, "_P{slot}" after.</summary>
    public static string MeshTag(int slot) => slot <= 0 ? "" : "_P" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
    /// <summary>The name of a slot's texture asset: `{name}_Atlas` for slot 0, `{name}_Atlas_P{slot}` after.</summary>
    public static string TextureName(string name, int slot) => name + "_Atlas" + MeshTag(slot);
    /// <summary>The name of a slot's editor material: `{name}_Mat` for slot 0, `{name}_Mat_P{slot}` after.</summary>
    public static string MaterialName(string name, int slot) => name + "_Mat" + MeshTag(slot);

    /// <summary>The slot a draw piece shows, from what follows `{name}_ModelMesh_` in its name: "P3" and "P3_B" are slot 3.
    /// 0 for every other chunk (B..H, Flag): those show the body's texture.</summary>
    public static int SlotOfChunk(string afterPrefix)
    {
        if (string.IsNullOrEmpty(afterPrefix) || afterPrefix[0] != 'P') return 0;
        int i = 1, slot = 0;
        while (i < afterPrefix.Length && afterPrefix[i] >= '0' && afterPrefix[i] <= '9' && i <= 4) { slot = slot * 10 + (afterPrefix[i] - '0'); i++; }
        if (i == 1 || slot <= 0) return 0;
        if (i == afterPrefix.Length) return slot;
        // a quad-ceiling piece of the slot: one more letter
        return afterPrefix.Length == i + 2 && afterPrefix[i] == '_' && afterPrefix[i + 1] >= 'A' && afterPrefix[i + 1] <= 'Z' ? slot : 0;
    }

    /// <summary>The registry's `pageAtlas`: four numbers (an Amplitude GUID) per slot from 1 on. The GUID of `slot`, or
    /// null when the registry does not hold it.</summary>
    public static int[] PageGuid(IList<int> pageAtlas, int slot)
    {
        if (pageAtlas == null || slot < 1 || slot > pageAtlas.Count / 4) return null;
        var guid = new[] { pageAtlas[(slot - 1) * 4], pageAtlas[(slot - 1) * 4 + 1], pageAtlas[(slot - 1) * 4 + 2], pageAtlas[(slot - 1) * 4 + 3] };
        return (guid[0] | guid[1] | guid[2] | guid[3]) == 0 ? null : guid;
    }
}
