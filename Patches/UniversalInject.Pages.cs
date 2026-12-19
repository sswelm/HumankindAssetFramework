using System;
using System.Collections.Generic;

namespace HumankindAssetFramework
{
    // FULL-SIZE PICTURES AT RUN TIME (2026-12-19). The Model Factory's "Full-size pictures" box (static bakes) keeps a
    // large picture of a model as a texture of its own instead of shrinking it into the atlas, and cuts the faces that
    // use it into draw pieces of their own (editor/TexturePageRules.cs, compiled into this plugin: one source for the
    // names and the numbers).
    //
    // WHAT THE BAKE SHIPS: beside the body and its atlas ({name}_ModelMesh.., {name}_Atlas) the draw pieces
    // {name}_ModelMesh_P{slot}[_B..] - overflow chunks by their name, in the model's own collection - and the textures
    // {name}_Atlas_P{slot}, named in the registry's `pageAtlas` (four numbers per slot from 1 on).
    //
    // WHAT HAPPENS HERE: where the overflow chunks are appended (InjectExtraMeshFragments) a chunk of slot 1.. is given
    // a layer of its own - a clone of the model's layer, as the hand prop and the nation flag have one - and that layer
    // is painted with the slot's texture, on the body's clock (TickTexture). The texture coordinates of such a piece
    // run over its whole picture, so on the body's atlas it would show the wrong picture: a slot whose texture does
    // not load is said so in the log, once, and drawn on the body's layer for want of anything better.
    //
    // A plugin without this file draws those pieces on the body's layer: the model is whole and wrongly textured.
    internal static partial class UniversalInject
    {
        [ProcessLived("once-per-name log dedup")] static readonly HashSet<string> pictureLogged = new HashSet<string>();

        /// <summary>The textures the registry names for this model's slots, loaded once a session.</summary>
        static void LoadPageTextures(ModelEntry e)
        {
            if (e.pageTexTried) return;
            e.pageTexTried = true;
            int slots = e.pageGuids != null ? e.pageGuids.Length / 4 : 0;
            e.pageTex = new UnityEngine.Texture2D[slots];
            for (int slot = 1; slot <= slots; slot++)
            {
                var guid = TexturePageRules.PageGuid(e.pageGuids, slot);
                if (guid == null) continue;
                var tex = LoadAtlas(guid[0], guid[1], guid[2], guid[3], e.resourceName + " picture " + slot);
                e.pageTex[slot - 1] = tex;
                if (tex != null) Plugin.Log.LogInfo($"[Pictures] {e.resourceName}: full-size picture {slot} loaded, {tex.width}x{tex.height} {tex.format}");
                else Plugin.Log.LogWarning($"[Pictures] {e.resourceName}: the registry names a full-size picture {slot} but it did not load (bake newer than the mod build?)");
            }
        }

        /// <summary>The layer an overflow chunk draws on: the body's, or - for a chunk of slot 1.. whose texture
        /// loaded - this model's clone of it that shows that texture (made on first use, kept on the entry).</summary>
        static object PageLayer(ModelEntry e, string chunkName, object bodyLayer, object renderer)
        {
            string prefix = e.resourceName + "_ModelMesh_";
            if (chunkName == null || chunkName.Length <= prefix.Length || !chunkName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return bodyLayer;
            int slot = TexturePageRules.SlotOfChunk(chunkName.Substring(prefix.Length));
            if (slot <= 0) return bodyLayer;
            LoadPageTextures(e);
            var tex = slot <= e.pageTex.Length ? e.pageTex[slot - 1] : null;
            if (tex == null)
            {
                if (pictureLogged.Add("missing:" + e.resourceName + ":" + slot))
                    Plugin.Log.LogWarning($"[Pictures] {e.resourceName}: the draw piece '{chunkName}' shows full-size picture {slot}, which " +
                        (slot * 4 > (e.pageGuids?.Length ?? 0) ? "the registry does not name (registry older than the bake?)" : "did not load") +
                        " - it is drawn with the body's texture and will look wrong. Bake the model again and rebuild the mod.");
                return bodyLayer;
            }
            if (e.pageLayers == null || e.pageLayers.Length != e.pageTex.Length) e.pageLayers = new object[e.pageTex.Length];
            var existing = e.pageLayers[slot - 1] as UnityEngine.Object;
            if (existing && MemberBool(existing, "Loaded", false)) return existing;
            if (ReachedOutputLayerLimit(renderer, out int limit))
            {
                if (pictureLogged.Add("layer-limit:" + e.resourceName + ":" + slot))
                    Plugin.Log.LogWarning($"[Pictures] {e.resourceName}: the renderer already uses its {limit} output layers; slot {slot} will draw with the body's texture.");
                return bodyLayer;
            }
            if (existing) return existing;
            if (!(bodyLayer is UnityEngine.Object host) || !host) return bodyLayer;
            var clone = UnityEngine.Object.Instantiate(host);
            clone.name = e.resourceName + "_PictureLayer" + slot;
            e.pageLayers[slot - 1] = clone;
            Plugin.Log.LogInfo($"[Pictures] {e.resourceName}: picture {slot} ({tex.name}) is drawn on its own layer '{clone.name}'");
            return clone;
        }

        static bool ReachedOutputLayerLimit(object renderer, out int limit)
        {
            limit = 0;
            if (!(GetMember(renderer, "fxOutputLayers") is Array layers) ||
                !(CachedField(renderer.GetType(), "GIRRenderMaxLayerCount")?.GetValue(null) is int maxLayers))
                return false;
            limit = maxLayers;
            return layers.Length >= limit;
        }

        /// <summary>Paints every picture layer of the model with its texture. A layer has its materials only once a
        /// fragment on it was loaded; until then, and for a layer the game took down, there is nothing to paint.
        /// PaintLayer skips a material whose bindings are still ours, so in the steady state this is a few compares.</summary>
        static void PaintPages(ModelEntry e)
        {
            if (e.pageLayers == null || e.pageTex == null) return;
            for (int i = 0; i < e.pageLayers.Length && i < e.pageTex.Length; i++)
                if (e.pageTex[i] != null && e.pageLayers[i] is UnityEngine.Object layer && layer && MemberBool(layer, "Loaded", false))
                    PaintLayer(e.pageLayers[i], e.pageTex[i], e.resourceName + " picture " + (i + 1));
        }

        /// <summary>A new session: the layers are clones of the last session's layer (ours to destroy), the textures
        /// are bundle assets (dropped, never destroyed) and are loaded again with the next session's atlas.</summary>
        internal static void DropPages(ModelEntry e)
        {
            if (e.pageLayers != null)
                foreach (var layer in e.pageLayers)
                    if (layer is UnityEngine.Object clone && clone) UnityEngine.Object.Destroy(clone);
            e.pageLayers = null; e.pageTex = null; e.pageTexTried = false;
        }
    }
}
