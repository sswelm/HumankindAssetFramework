using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;

namespace HumankindAssetFramework
{
    // NATION FLAGS AT RUN TIME (2026-12-16): a unit's Flag part shows the flag of the nation that owns the unit, when
    // the pack's flags/ folder holds a picture for that nation (the editor's Nation Flags window writes them); else
    // the flag stays as the bake made it.
    //
    // WHAT THE BAKE SHIPS (the Model Factory's "Nation flag on the Flag part"): the Flag part cut out of the body as a
    // draw piece of its own, <name>_ModelMesh_Flag - an overflow chunk like any other, so a plugin without this file
    // draws the model unchanged - and a second copy of the same faces, <name>_NationFlagMesh, whose texture
    // coordinates run 0..1 across a flag picture. Nothing in the registry: both are found in the model's collection.
    //
    // WHAT HAPPENS HERE, per pawn (the pose hook): the owner's three colours in the pawn entry name the empire, the
    // empire's record names its nation (NationFlagDescriptors.OwnerTable, refreshed once a second), and the pawn's
    // descriptor id is written to a VARIANT of its model's descriptor in which the flag piece is the picture copy on
    // the nation's own output layer (a clone of the model's layer, painted with the picture). Only the copy of the
    // entry in the manager's array is changed: the game's own pawn keeps its descriptor, so everything else in the
    // plugin goes on identifying the pawn as before.
    //
    // A variant is derived state. Once a frame per base descriptor in use - and before another variant is built on
    // it - the base is compared, raw, with what its variants were written from; a reload of the fragments, a hide, a
    // hand prop or a formation scale rewrites every one of them, the picture copy encoded again.
    internal static partial class UniversalInject
    {
        /// <summary>The model's draw piece that is its Flag part, as the bake names it. An overflow chunk by its name.</summary>
        internal static string NationFlagChunkName(ModelEntry e) => NationFlagRules.FlagChunkOf(e.resourceName);
        /// <summary>The copy of the Flag part whose texture coordinates run across a flag picture.</summary>
        internal static string NationFlagPictureName(ModelEntry e) => NationFlagRules.PictureMeshOf(e.resourceName);

        // THE SEAMS (Tests/NationFlagRuntimeTests.cs drives everything below on stand-ins of the game's types): the
        // engine's clock, and the one step that needs a live Unity - cloning a layer and reading a picture file.
        internal static Func<float> NationClock = () => UnityEngine.Time.time;
        internal static Func<int> NationFrame = () => UnityEngine.Time.frameCount;
        internal static Func<ModelEntry, string, NationLayer> NationLayerSource = NationLayerFromPack;

        internal sealed class NationLayer
        {
            public object Layer;                   // our clone of a model's output layer, painted with the picture
            public UnityEngine.Texture2D Picture;
            public string Tag, Nation;
        }

        sealed class NationBase
        {
            public ModelEntry Entry;
            public WeakReference Addon;            // the definition add-on this descriptor was registered from (the game owns it)
            public int BaseDesc, FlagIndex;
            public int[] Snapshot; public int SnapshotLength;
            public int CheckedFrame = -1; public bool Ok;
            public float SlowCheckAt;              // the comparison's fallback clock, when the structs cannot be read raw
            public readonly List<NationVariant> Variants = new List<NationVariant>();
        }

        sealed class NationVariant
        {
            public NationBase Base;
            public string Nation;
            public int Desc = -1;                  // the descriptor id its pawns are given; -1 = none (no picture, or not possible yet)
            public int Id = -1;                    // the id kept for it in the table, from its first write on: a variant dropped and built again takes no second one
            public float RetryAt;                  // when a variant that is none is tried again
            public NationLayer Layer;
            public int Start = -1, Count;          // its own block in the fragment array
        }

        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static readonly Dictionary<string, NationLayer> nationLayers = new Dictionary<string, NationLayer>(StringComparer.OrdinalIgnoreCase);   // picture file -> its layer
        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static readonly Dictionary<long, NationVariant> nationVariants = new Dictionary<long, NationVariant>();   // (base descriptor, nation number) -> variant
        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static readonly Dictionary<int, NationBase> nationBases = new Dictionary<int, NationBase>();           // base descriptor -> its state
        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static readonly Dictionary<int, int> nationVariantBase = new Dictionary<int, int>();                  // variant descriptor -> its base descriptor
        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static readonly Dictionary<string, int> nationNumbers = new Dictionary<string, int>(StringComparer.Ordinal);   // nation id -> a small number for the session
        [ProcessLived("flag pictures by file; a picture is read again when its file changes")] static readonly Dictionary<string, NationPicture> nationPictures = new Dictionary<string, NationPicture>(StringComparer.OrdinalIgnoreCase);
        [ProcessLived("once-per-name log dedup")] static readonly HashSet<string> nationLogged = new HashSet<string>();

        sealed class NationPicture { public UnityEngine.Texture2D Texture; public DateTime Stamp; public long Size; public bool Unreadable; }

        /// <summary>A flag picture is a few hundred kilobytes at most (the editor stores 1,024 pixels a side); a file
        /// dropped in by hand that is far larger is not read inside the pawn hook.</summary>
        const long NationPictureMaxBytes = 16L * 1024 * 1024;

        static bool anyNationFlag;                              // a model with the two pieces has been repointed this session
        static NationFlagDescriptors.OwnerTable nationOwners;   // whose colours are whose; replaced whole, once a second
        [SessionScoped(Manual = "UniversalInject.ResetNationFlags")] static int[] nationOfRow = new int[0];   // owner table row -> nation number, -1 = none; replaced whole with the table
        static float nationOwnersAt = -10f, nationPicturesAt;
        static object nationPm;                                 // the pawn manager whose tables hold the variants
        static int nationZoneStart = -1, nationZoneNext;        // the variants' descriptor ids
        static int nationFragmentStart, nationFragmentNext;     // the variants' fragment blocks
        static bool nationOff;                                  // the session's tables left no room: stop, loudly, once
        static Array nationDescs, nationFrags;                  // the manager's two tables as NationArrays last read them: read again at every use, the game replaces them when they grow
        [ProcessLived("scratch for one comparison of a base descriptor; nothing is read from it later")] static int[] nationScratch;
        static FieldInfo nfDescs, nfFrags, nfTail, nfRegistered, nfTemporaryDescs, nfTemporaryFrags, nfDirty;
        static Type nfFor;

        const float NationRetrySeconds = 10f;   // a nation without a picture is looked for again: the editor can copy one in while the game runs

        // ---------------------------------------------------------------- discovery (the add-on Load hook)

        /// <summary>After the overflow chunks are appended: does this model carry the two flag pieces?</summary>
        internal static void DiscoverNationFlag(object addon, ModelEntry e)
        {
            try
            {
                if (e == null || e.skeleton == null) return;
                string chunk = NationFlagChunkName(e), picture = NationFlagPictureName(e);
                bool hasPicture = false, hasChunk = false;
                if (GetMember(e.skeleton, "skinnedMeshInfos") is Array smis)
                    foreach (var smi in smis)
                    {
                        string mn = GetMember(smi, "MeshName")?.ToString() ?? "";
                        if (string.Equals(mn, picture, StringComparison.Ordinal)) hasPicture = true;
                        else if (string.Equals(mn, chunk, StringComparison.Ordinal)) hasChunk = true;
                    }
                if (!hasPicture && !hasChunk) return;
                if (hasPicture != hasChunk)
                {
                    if (nationLogged.Add("half:" + e.resourceName))
                        Plugin.Log.LogWarning($"[NationFlag] {e.resourceName}: the bake shipped '{(hasPicture ? picture : chunk)}' without '{(hasPicture ? chunk : picture)}' - bake the model again; its flag stays as baked");
                    return;
                }
                if (AppendedChunkIndex(e, addon, chunk) < 0)
                {
                    if (nationLogged.Add("nochunk:" + e.resourceName))
                        Plugin.Log.LogWarning($"[NationFlag] {e.resourceName}: the flag piece '{chunk}' was not appended to the unit's draw list - its flag stays as baked");
                    return;
                }
                if (string.IsNullOrEmpty(e.assetDir))
                {
                    // the base registry's models belong to no pack folder: there is no flags folder to read for them
                    if (nationLogged.Add("nopack:" + e.resourceName))
                        Plugin.Log.LogWarning($"[NationFlag] {e.resourceName}: flag piece found, but the model is not in a pack folder, so there is no flags folder to read - its flag stays as baked");
                    return;
                }
                e.nationFlagReady = true; anyNationFlag = true;
                if (nationLogged.Add("ready:" + e.resourceName))
                    Plugin.Log.LogInfo($"[NationFlag] {e.resourceName}: flag piece found - its units show their owner's nation flag when {Path.Combine(e.assetDir, NationFlagRules.FolderName)} holds a picture for that nation");
            }
            catch (Exception ex) { Plugin.LogOnceWarning("nationflag:discover", "[NationFlag] discovery: " + ex.Message); }
        }

        // ---------------------------------------------------------------- per pawn (the pose hook)

        /// <summary>Called for every pawn of ours, after the skeleton is forced: one bool test for a model without the pieces.</summary>
        static void ApplyNationFlag(object pawnManager, PawnCtx ctx, ModelEntry e)
        {
            if (!e.nationFlagReady || nationOff || ctx.descId < 0) return;
            ApplyNationFlag(pawnManager, ctx.entry, ctx.descId, e);
        }

        /// <summary>`entry`: the boxed pawn entry the hook is working on; `descId`: the descriptor the game gave it.</summary>
        internal static void ApplyNationFlag(object pawnManager, object entry, int descId, ModelEntry e)
        {
            if (!e.nationFlagReady || nationOff || descId < 0) return;
            long t0 = FrameCost.Begin();
            try
            {
                var owners = nationOwners;
                if (owners == null) return;
                // the variants sit in ONE manager's tables. A pawn of another manager is settled here, before anything
                // of a base is read or marked for this frame: either the first still lives (this pawn keeps its base)
                // or it is gone and everything was just forgotten (the next pawn builds anew).
                if (nationZoneStart >= 0 && !ReferenceEquals(pawnManager, nationPm) && !NationTablesStand(pawnManager)) return;
                PawnFast.EnsureInit(entry);   // a type test in the game, where the hook has built the accessors already
                ReadOwnerColours(entry, out uint c1, out uint c2, out uint c3);
                int row = owners.Find(c1, c2, c3);
                int nation = row >= 0 && row < nationOfRow.Length ? nationOfRow[row] : -1;
                if (nation < 0) return;
                long key = ((long)descId << 32) | (uint)nation;
                if (!nationVariants.TryGetValue(key, out var v) || (v.Desc < 0 && NationClock() >= v.RetryAt))
                {
                    try { v = BuildNationVariant(pawnManager, descId, e, owners.NationAt(row), key, v); }
                    catch (Exception ex)
                    {
                        // a renamed member, a clone that fails: one attempt per retry time, never one per pawn per frame
                        nationVariants.TryGetValue(key, out v);
                        v = NoNationVariant(key, v, null, owners.NationAt(row));
                        Plugin.LogOnceWarning("nationflag:build:" + e.resourceName, $"[NationFlag] {e.resourceName}: a flag variant could not be built ({ex.GetType().Name}: {ex.Message}) - its units show the baked flag; tried again every {NationRetrySeconds:0} s (logged once)");
                    }
                }
                if (v == null || v.Desc < 0) return;
                var b = v.Base;
                int frame = NationFrame();
                if (b.CheckedFrame != frame) { b.CheckedFrame = frame; b.Ok = SyncNationBase(pawnManager, b); }
                if (!b.Ok || v.Desc < 0) return;
                WriteDescId(entry, v.Desc);   // the box only: every branch of the hook writes it back to the array
            }
            catch (Exception ex) { Plugin.LogOnceWarning("nationflag:pawn", "[NationFlag] per-pawn switch failed (logged once): " + ex); }
            finally { FrameCost.End(FrameCost.NationFlag, t0); }
        }

        /// <summary>The descriptor a live slot draws with, as the rest of the plugin knows it: a variant reads as its base.</summary>
        internal static int NationBaseDescriptor(object manager, int desc) =>
            ReferenceEquals(manager, nationPm) && desc >= nationZoneStart && nationVariantBase.TryGetValue(desc, out int b) ? b : desc;

        // ---------------------------------------------------------------- the manager's tables

        static bool NationFields(object pm)
        {
            var t = pm.GetType();
            if (t != nfFor)
            {
                nfFor = t;
                nfDescs = AccessTools.Field(t, "gpuPawnDescriptorEntries");
                nfFrags = AccessTools.Field(t, "gpuPawnDescriptorFragmentEntries");
                nfTail = AccessTools.Field(t, "persistentFragmentEntryCount");
                nfRegistered = AccessTools.Field(t, "persistentPawnDefinitionCount");
                nfTemporaryDescs = AccessTools.Field(t, "temporaryPawnDefinitionCount");
                nfTemporaryFrags = AccessTools.Field(t, "temporaryFragmentEntryCount");
                nfDirty = AccessTools.Field(t, "descriptorBufferDirty");
            }
            return nfDescs != null && nfFrags != null && nfTail != null && nfRegistered != null &&
                   nfTemporaryDescs != null && nfTemporaryFrags != null && nfDirty != null;
        }

        // NEVER kept from one call to the next: a definition registered between two pawns of the same frame can make
        // the game replace either table with a longer copy, and a write through the old one would be lost - or, written
        // back, would undo the game's.
        static bool NationArrays(object pm)
        {
            nationDescs = null; nationFrags = null;
            if (pm == null || !NationFields(pm)) return false;
            nationDescs = nfDescs.GetValue(pm) as Array; nationFrags = nfFrags.GetValue(pm) as Array;
            return nationDescs != null && nationFrags != null;
        }

        /// <summary>Is this the manager and the tables the variants were written into? A new session makes new
        /// tables before the re-arm runs: every variant is then forgotten and the pawns keep their base.</summary>
        static bool NationTablesStand(object pm)
        {
            if (nationZoneStart < 0) return true;   // nothing written yet
            if (ReferenceEquals(pm, nationPm))
            {
                if (nationDescs != null && nationDescs.Length > nationZoneStart) return true;
                ForgetNationVariants("the pawn manager's tables were replaced");
                return false;
            }
            // ANOTHER manager. The game loads one at a time, so this is the next session's - unless the one that holds
            // the variants is still alive with its tables, and then its variants must not be thrown away and rebuilt
            // pawn by pawn as the two take turns: this manager's pawns keep their base.
            bool gone = nationPm == null || (nationPm is UnityEngine.Object dead && !dead);
            if (!gone)
            {
                var held = AccessTools.Field(nationPm.GetType(), "gpuPawnDescriptorEntries")?.GetValue(nationPm) as Array;
                gone = held == null || held.Length <= nationZoneStart;
            }
            if (!gone)
            {
                Plugin.LogOnceWarning("nationflag:secondmanager", "[NationFlag] a second pawn manager is adding pawns while the first still holds the flag variants - its units show the baked flag");
                return false;
            }
            ForgetNationVariants("a new pawn manager replaced the one that held them");
            return false;
        }

        // RegisterTemporaryPawnDefinition writes after the persistent entries in both tables. Moving the
        // game's fragment tail would overwrite temporary fragments already referenced by this frame's pawns.
        static bool CheckNationRoom(object pm)
        {
            int descriptors = (int)nfRegistered.GetValue(pm) + (int)nfTemporaryDescs.GetValue(pm);
            int fragments = (int)nfTail.GetValue(pm) + (int)nfTemporaryFrags.GetValue(pm);
            if (nationZoneStart < 0)
            {
                nationZoneStart = nationZoneNext = NationFlagDescriptors.ZoneStart(descriptors);
                nationFragmentStart = nationFragmentNext = NationFlagDescriptors.ZoneStart(fragments);
                nationPm = pm;
                return true;
            }
            if (descriptors < nationZoneStart && fragments < nationFragmentStart) return true;
            NationOff($"the game used {descriptors} descriptor slots and {fragments} fragment slots, reaching the flag variants ({nationZoneStart} and {nationFragmentStart})");
            return false;
        }

        // ---------------------------------------------------------------- building a variant

        static NationVariant NoNationVariant(long key, NationVariant v, NationBase b, string nation)
        {
            if (v == null) { v = new NationVariant { Base = b, Nation = nation }; nationVariants[key] = v; }
            v.Desc = -1; v.RetryAt = NationClock() + NationRetrySeconds;
            return v;
        }

        static NationVariant BuildNationVariant(object pm, int baseDesc, ModelEntry e, string nation, long key, NationVariant v)
        {
            if (string.IsNullOrEmpty(nation) || !NationArrays(pm) || !NationTablesStand(pm)) return NoNationVariant(key, v, null, nation);
            // 1. the picture, and the layer that holds it
            var layer = NationLayerSource(e, nation);
            if (layer == null) return NoNationVariant(key, v, null, nation);
            // 2. the base: which add-on this descriptor was registered from, and where its flag piece sits.
            // A base that already has variants is brought up to date FIRST (review of PR #381): this build ends by
            // taking the base's snapshot, and a change the older variants had not followed yet would be hidden by it
            // for good - they would draw the old block until the base changed again.
            if (nationBases.TryGetValue(baseDesc, out var b) && b.Addon.Target is object && b.Variants.Count > 0)
            {
                b.CheckedFrame = NationFrame(); b.Ok = SyncNationBase(pm, b);
                if (!NationArrays(pm)) return NoNationVariant(key, v, null, nation);   // the sync read the tables again; so does everything below
            }
            if (!nationBases.TryGetValue(baseDesc, out b) || !(b.Addon.Target is object))
            {
                b = FindNationBase(e, baseDesc);
                if (b == null)
                {
                    if (nationLogged.Add("nobase:" + e.resourceName + ":" + baseDesc))
                        Plugin.Log.LogWarning($"[NationFlag] {e.resourceName}: descriptor {baseDesc} has no flag piece appended by this session - its flag stays as baked");
                    return NoNationVariant(key, v, null, nation);
                }
                nationBases[baseDesc] = b;
            }
            // 3. room for the descriptor and fragments
            if (nationOff || !CheckNationRoom(pm)) return NoNationVariant(key, v, b, nation);
            if (v == null) { v = new NationVariant(); nationVariants[key] = v; }
            v.Base = b; v.Nation = nation; v.Layer = layer;
            int id = v.Id >= 0 ? v.Id : nationZoneNext;
            var grownDescs = NationFlagDescriptors.EnsureLength(nationDescs, id, out bool descsGrown);
            if (descsGrown) { nfDescs.SetValue(pm, grownDescs); nationDescs = grownDescs; }
            // 4. the picture copy as a fragment on the nation's layer, and the block. The id becomes the pawns' only
            // once its descriptor is written: until then (and if the write throws) they keep the base.
            v.Desc = -1;
            if (!WriteNationVariant(pm, v, id, out string why))
            {
                if (nationLogged.Add("write:" + e.resourceName + ":" + nation + ":" + why))
                    Plugin.Log.LogWarning($"[NationFlag] {e.resourceName}: no flag of {nation} on descriptor {baseDesc} - {why}");
                return NoNationVariant(key, v, b, nation);
            }
            if (id == nationZoneNext) nationZoneNext++;
            v.Id = id; v.Desc = id;
            if (!b.Variants.Contains(v)) b.Variants.Add(v);
            nationVariantBase[id] = baseDesc;
            StoreNationSnapshot(b);
            b.CheckedFrame = NationFrame(); b.Ok = true;
            if (nationLogged.Add("shown:" + e.resourceName + ":" + nation))
                Plugin.Log.LogInfo($"[NationFlag] {e.resourceName}: units of {nation} show its flag (descriptor {baseDesc} -> variant {id}, layer '{layer.Tag}')");
            return v;
        }

        static NationBase FindNationBase(ModelEntry e, int baseDesc)
        {
            string chunk = NationFlagChunkName(e);
            foreach (var rec in e.appended)
            {
                if (rec.HandProp || !string.Equals(rec.Name, chunk, StringComparison.Ordinal)) continue;
                var addon = rec.Addon.Target;
                if (addon == null || MemberInt(addon, "PawnDefinitionId", -1) != baseDesc) continue;
                return new NationBase { Entry = e, Addon = new WeakReference(addon), BaseDesc = baseDesc, FlagIndex = rec.Index };
            }
            return null;
        }

        /// <summary>Writes a variant from the current base and encodes the picture against the current collection and layer.</summary>
        static bool WriteNationVariant(object pm, NationVariant v, int id, out string why)
        {
            why = null;
            var b = v.Base;
            var addon = b.Addon.Target;
            if (addon == null) { why = "the unit's definition was unloaded"; return false; }
            var frags = GetMember(addon, "FragmentEntries") as Array;
            if (frags == null || b.FlagIndex < 0 || b.FlagIndex >= frags.Length) { why = "the unit's draw list no longer holds the flag piece"; return false; }
            var baseFrag = frags.GetValue(b.FlagIndex);
            var fragType = frags.GetType().GetElementType();
            string chunk = NationFlagChunkName(b.Entry);
            if (!string.Equals(CachedField(fragType, "meshName")?.GetValue(baseFrag) as string, chunk, StringComparison.Ordinal))
            { why = "the unit's draw list was rebuilt without the flag piece"; return false; }
            if (!DescriptorRepoint.TryReadBlock(nationDescs, b.BaseDesc, out int baseStart, out int baseCount) || baseCount != frags.Length)
            { why = $"the descriptor draws {baseCount} piece(s) and the unit's draw list holds {frags.Length}"; return false; }
            if ((long)baseStart + baseCount > nationFrags.Length) { why = $"the descriptor's block {baseStart}+{baseCount} lies outside the fragment table ({nationFrags.Length})"; return false; }
            var feType = nationFrags.GetType().GetElementType();
            var encGpuF = feType.GetField("EncodedMeshAndVisualParticleCountFxMeshIndex");
            uint liveEnc = Convert.ToUInt32(encGpuF.GetValue(nationFrags.GetValue(baseStart + b.FlagIndex)));
            uint addonEnc = MemberUInt(baseFrag, "EncodedMeshAndVisualParticleCount", 0);
            if (liveEnc == 0 || liveEnc != addonEnc) { why = "the flag piece is not what the descriptor draws at its place"; return false; }

            object coll = CachedField(fragType, "meshCollection")?.GetValue(baseFrag) ?? GetMember(addon, "Skeleton");
            var entry = EncodeNationPicture(addon, b, v.Layer, fragType, baseFrag, coll, feType, out why);
            if (entry == null) return false;
            var gfrags = nationFrags;
            if (!NationFlagDescriptors.WriteVariant(ref gfrags, nationDescs, b.BaseDesc, id, b.FlagIndex, entry, nationFragmentNext, v.Start, v.Count, out var o, out why)) return false;
            if (o.Grown) { nfFrags.SetValue(pm, gfrags); nationFrags = gfrags; }
            nationFragmentNext = o.NextFree;
            nfDirty.SetValue(pm, true);
            v.Start = o.Start; v.Count = o.Count;
            return true;
        }

        /// <summary>The picture copy of the Flag part as a GPU fragment entry on the nation's layer: built and loaded
        /// the way the game loads a fragment, from the same collection and on the same bone as the baked flag piece.</summary>
        static object EncodeNationPicture(object addon, NationBase b, NationLayer layer, Type fragType, object baseFrag, object coll, Type feType, out string why)
        {
            why = null;
            var animMgr = animMgrRef;
            if (animMgr == null) { why = "the animation manager is not known yet"; return null; }
            string picture = NationFlagPictureName(b.Entry);
            var skel = GetMember(addon, "Skeleton");
            var ctor5 = fragType.GetConstructors(BF).FirstOrDefault(c => c.GetParameters().Length == 5);
            var load = AccessTools.Method(fragType, "Load");
            if (ctor5 == null || load == null || skel == null) { why = "the game's fragment entry could not be built (game update?)"; return null; }
            string boneName = CachedField(fragType, "boneName")?.GetValue(baseFrag) as string ?? "";
            var item = ctor5.Invoke(new object[] { 0, coll, picture, layer.Layer, boneName });
            var renderer = GetMember(animMgr, "FxComponentRenderer");
            if (renderer == null) { why = "the animation renderer is not ready"; return null; }
            if (!Equals(GetMember(layer.Layer, "Loaded"), true) && ReachedOutputLayerLimit(renderer, out int layerLimit))
            {
                why = $"the renderer already uses its {layerLimit} output layers";
                return null;
            }
            var mcm = GetMember(animMgr, "FxComponentMeshContentManager");
            var layerObj = GetMember(animMgr, "FXMeshLayerIndex");
            int meshLayer = layerObj is int li ? li : Convert.ToInt32(layerObj ?? 0);
            try { load.Invoke(item, new object[] { skel, renderer, mcm, meshLayer }); }
            catch (Exception ex) { why = "loading the picture piece failed: " + (ex.InnerException ?? ex).Message; return null; }
            uint enc = MemberUInt(item, "EncodedMeshAndVisualParticleCount", 0);
            if (enc == 0) { why = $"the picture piece '{picture}' is not in the unit's mesh collection"; return null; }
            int layerIndex = MemberInt(GetMember(item, "FxOutputLayer"), "LayerIndex", -1);
            if (layerIndex < 0) { why = "the nation's layer was not given a place by the renderer"; return null; }
            uint smiIndex = 0;
            if (GetMember(coll, "skinnedMeshInfos") is Array smis)
                for (int i = 0; i < smis.Length; i++)
                    if (string.Equals(GetMember(smis.GetValue(i), "MeshName")?.ToString(), picture, StringComparison.Ordinal)) { smiIndex = (uint)i; break; }
            var ge = Activator.CreateInstance(feType);
            feType.GetField("SkinnedMeshIndex").SetValue(ge, smiIndex);
            feType.GetField("EncodedMeshAndVisualParticleCountFxMeshIndex").SetValue(ge, enc);
            feType.GetField("BoneIndex").SetValue(ge, MemberUInt(item, "BoneIndex", 0));
            feType.GetField("FxOutputLayerIndex").SetValue(ge, (uint)layerIndex);
            PaintLayer(layer.Layer, layer.Picture, layer.Tag);   // the layer has its materials only once the load above registered it
            return ge;
        }

        // ---------------------------------------------------------------- keeping a variant true to its base

        static void StoreNationSnapshot(NationBase b)
        {
            if (NationFlagDescriptors.TrySnapshot(nationDescs, b.BaseDesc, nationFrags, ref nationScratch, out int n))
            {
                if (b.Snapshot == null || b.Snapshot.Length < n) b.Snapshot = new int[n];
                Array.Copy(nationScratch, b.Snapshot, n); b.SnapshotLength = n;
            }
            else b.SnapshotLength = -1;   // the structs cannot be read raw: SyncNationBase rewrites on its slow clock
        }

        /// <summary>Once a frame per base descriptor in use: are the variants still a copy of it?</summary>
        static bool SyncNationBase(object pm, NationBase b)
        {
            if (!NationArrays(pm) || !NationTablesStand(pm) || !CheckNationRoom(pm)) return false;
            if (b.Addon.Target == null) { DropNationBase(b, "the unit's definition was unloaded"); return false; }
            bool changed;
            if (b.SnapshotLength >= 0 && NationFlagDescriptors.TrySnapshot(nationDescs, b.BaseDesc, nationFrags, ref nationScratch, out int n))
                changed = !NationFlagDescriptors.Same(nationScratch, n, b.Snapshot, b.SnapshotLength);
            else
            {
                // no raw read on this build: rewrite twice a second, which is what the comparison would have allowed at most
                float now = NationClock();
                changed = now >= b.SlowCheckAt;
                if (changed) b.SlowCheckAt = now + 0.5f;
            }
            if (!changed) return true;
            // A variant that cannot follow, or a write that throws half way, must not leave pawns on a descriptor that
            // is no longer a copy of its base: the base is dropped whole and its pawns go back to it until it is rebuilt.
            string why = null;
            try
            {
                foreach (var v in b.Variants)
                    if (v.Desc >= 0 && !WriteNationVariant(pm, v, v.Desc, out why)) break;
            }
            catch (Exception ex) { why = "it failed: " + ex.Message; }
            if (why != null)
            {
                if (nationLogged.Add("sync:" + b.Entry.resourceName + ":" + why))
                    Plugin.Log.LogWarning($"[NationFlag] {b.Entry.resourceName}: descriptor {b.BaseDesc} changed and its flag variants could not follow ({why}) - its units show the baked flag until it can");
                DropNationBase(b, null);
                return false;
            }
            StoreNationSnapshot(b);
            return true;
        }

        /// <summary>The base no longer carries its variants: they go back to "none" and are tried again later. Their
        /// descriptor ids and blocks are left where they are, unused.</summary>
        static void DropNationBase(NationBase b, string why)
        {
            foreach (var v in b.Variants)
            {
                if (v.Desc >= 0) nationVariantBase.Remove(v.Desc);
                v.Desc = -1; v.RetryAt = NationClock() + 1f;
            }
            b.Variants.Clear();
            nationBases.Remove(b.BaseDesc);
            if (why != null) Plugin.Diag($"[NationFlag] {b.Entry.resourceName}: descriptor {b.BaseDesc} dropped ({why})");
        }

        static void NationOff(string why)
        {
            if (nationOff) return;
            nationOff = true;
            nationVariantBase.Clear();
            Plugin.Log.LogError($"[NationFlag] switched off for this session: {why}. Every unit shows its baked flag.");
        }

        // ---------------------------------------------------------------- pictures and layers

        internal static string NationPicturePath(ModelEntry e, string nation)
        {
            if (string.IsNullOrEmpty(e.assetDir) || !NationFlagRules.IsNationId(nation)) return null;
            return Path.Combine(e.assetDir, NationFlagRules.FolderName, NationFlagRules.FileOf(nation));
        }

        static NationLayer NationLayerFromPack(ModelEntry e, string nation)
        {
            string path = NationPicturePath(e, nation);
            if (path == null) return null;
            if (nationLayers.TryGetValue(path, out var have)) return have;
            var picture = LoadNationPicture(path, nation);
            if (picture == null) return null;
            if (!(e.isolatedLayer is UnityEngine.Object host) || !host) return null;   // the model's own layer is not there yet: tried again
            var clone = UnityEngine.Object.Instantiate(host);
            clone.name = "HAF_NationFlag_" + nation;
            var made = new NationLayer { Layer = clone, Picture = picture, Tag = clone.name, Nation = nation };
            nationLayers[path] = made;
            Plugin.Diag($"[NationFlag] layer '{clone.name}' cloned from {e.resourceName}'s, picture {picture.width}x{picture.height} from {path}");
            return made;
        }

        static UnityEngine.Texture2D LoadNationPicture(string path, string nation)
        {
            UnityEngine.Texture2D candidate = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length == 0) return null;
                bool same = nationPictures.TryGetValue(path, out var have) && have.Stamp == info.LastWriteTimeUtc && have.Size == info.Length;
                if (same && have.Unreadable) return have.Texture ? have.Texture : null;   // judged once per version of the file: not read again on every retry
                if (same && have.Texture) return have.Texture;
                bool kept = have != null && have.Texture;
                if (info.Length > NationPictureMaxBytes)
                {
                    if (nationLogged.Add("bigpng:" + path)) Plugin.Log.LogWarning($"[NationFlag] {path} is {info.Length / (1024 * 1024)} MB, far more than a flag picture - not read; that nation's units keep {(kept ? "the picture read before" : "the baked flag")}");
                    nationPictures[path] = new NationPicture { Texture = kept ? have.Texture : null, Stamp = info.LastWriteTimeUtc, Size = info.Length, Unreadable = true };
                    return kept ? have.Texture : null;
                }
                // into a texture of its own first: a file that cannot be decoded must not spoil the picture already shown
                byte[] bytes = File.ReadAllBytes(path);
                candidate = new UnityEngine.Texture2D(2, 2, UnityEngine.TextureFormat.RGBA32, true) { name = "HAF_NationFlag_" + nation };
                if (!UnityEngine.ImageConversion.LoadImage(candidate, bytes))
                {
                    if (nationLogged.Add("badpng:" + path)) Plugin.Log.LogWarning($"[NationFlag] {path} is not a picture the game can read - that nation's units keep {(kept ? "the picture read before" : "the baked flag")}");
                    nationPictures[path] = new NationPicture { Texture = kept ? have.Texture : null, Stamp = info.LastWriteTimeUtc, Size = info.Length, Unreadable = true };
                    return kept ? have.Texture : null;
                }
                // Refresh the existing texture so the materials keep their binding.
                var texture = kept ? have.Texture : candidate;
                if (kept && !UnityEngine.ImageConversion.LoadImage(texture, bytes)) return texture;
                texture.wrapMode = UnityEngine.TextureWrapMode.Clamp;
                nationPictures[path] = new NationPicture { Texture = texture, Stamp = info.LastWriteTimeUtc, Size = info.Length };
                if (!kept) candidate = null; // the cache owns it now
                return texture;
            }
            catch (Exception ex)
            {
                if (nationLogged.Add("readpng:" + path)) Plugin.Log.LogWarning($"[NationFlag] {path} could not be read ({ex.Message}) - that nation's units keep the baked flag");
                return null;
            }
            finally
            {
                if (candidate) UnityEngine.Object.Destroy(candidate);
            }
        }

        // ---------------------------------------------------------------- the tick (Plugin.Update, with the texture tick)

        /// <summary>Every fifth frame from TickTexture: the nation layers' paint is held like every other layer's;
        /// once a second the owner table; every five seconds the pictures' files.</summary>
        static void TickNationFlags()
        {
            if (!anyNationFlag || nationOff) return;
            foreach (var nl in nationLayers.Values)
                if (nl.Layer is UnityEngine.Object lo && lo && nl.Picture) PaintLayer(nl.Layer, nl.Picture, nl.Tag);
            float now = NationClock();
            if (now - nationOwnersAt >= 1f) { nationOwnersAt = now; RefreshNationOwners(); }
            if (now - nationPicturesAt >= 5f)
            {
                nationPicturesAt = now;
                foreach (var kv in nationLayers)   // a picture replaced on disk is read into the SAME texture: the materials keep their binding
                    LoadNationPicture(kv.Key, kv.Value.Nation);
            }
        }

        /// <summary>Reads the game's presentation copy of the empires: three colours and the current nation each.</summary>
        static void RefreshNationOwners()
        {
            try
            {
                var snaps = GameBinding.InteropSnapshots;
                var game = snaps == null ? null : AccessTools.Field(snaps, "GameSnapshot")?.GetValue(null);
                var data = game == null ? null : GetMember(game, "PresentationData");
                var owners = data == null ? null : OwnersOf(data);
                SetNationOwners(owners);
            }
            catch (Exception ex)
            {
                SetNationOwners(null);
                Plugin.LogOnceWarning("nationflag:owners", "[NationFlag] the empires could not be read (logged once): " + ex.Message);
            }
        }

        /// <summary>The colours and the nation of every empire, as the game's presentation has them; null when they cannot be read.
        /// The independent peoples come after the players' empires. All of them wear one colour set, also one that is called after a
        /// nation (`Civilization_Era5_BritishEmpire`): that name is no claim on the flag, and no nation on the colours of the other independents.</summary>
        internal static List<NationFlagDescriptors.Owner> OwnersOf(object data)
        {
            var infos = GetMember(data, "EmpireInfo") as Array;
            if (infos == null) return null;
            int nations = MemberInt(data, "NumberOfMajorEmpires", int.MaxValue);
            var owners = new List<NationFlagDescriptors.Owner>(infos.Length);
            for (int i = 0; i < infos.Length; i++)
            {
                object info = infos.GetValue(i);
                if (info == null) continue;
                if (!(GetMember(info, "PrimaryColor") is UnityEngine.Color c1) || !(GetMember(info, "SecondaryColor") is UnityEngine.Color c2) || !(GetMember(info, "TertiaryColor") is UnityEngine.Color c3))
                {
                    Plugin.LogOnceWarning("nationflag:colours", "[NationFlag] an empire's colours could not be read (game update?) - no nation flags");
                    return null;
                }
                owners.Add(new NationFlagDescriptors.Owner
                {
                    Primary = PackOwnerColour(c1), Secondary = PackOwnerColour(c2), Third = PackOwnerColour(c3),
                    Nation = i < nations ? GetMember(info, "CurrentFactionDefinitionName")?.ToString() ?? "" : "",
                });
            }
            return owners;
        }

        /// <summary>The empires as read from the game: whose colours are whose, and a number for each nation.</summary>
        internal static void SetNationOwners(IList<NationFlagDescriptors.Owner> owners)
        {
            if (owners == null)
            {
                nationOwners = null;
                nationOfRow = Array.Empty<int>();
                return;
            }

            // Only the game's nations are nations here. Every other faction (the independent peoples, which all
            // wear one colour set) is "none": together they are one row, not a collision among themselves - but
            // a nation on the SAME colours as one of them still names nobody, since the pawns cannot be told apart.
            var known = new List<NationFlagDescriptors.Owner>(owners.Count);
            foreach (var o in owners)
                known.Add(new NationFlagDescriptors.Owner { Primary = o.Primary, Secondary = o.Secondary, Third = o.Third, Nation = NationFlagRules.IsNationId(o.Nation) ? o.Nation : "" });
            var table = NationFlagDescriptors.BuildOwners(known);
            if (table.SameAs(nationOwners)) return;
            var rows = new int[table.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                string nation = table.NationAt(i);
                if (string.IsNullOrEmpty(nation) || !NationFlagRules.IsNationId(nation)) { rows[i] = -1; continue; }
                if (!nationNumbers.TryGetValue(nation, out int number)) { number = nationNumbers.Count; nationNumbers[nation] = number; }
                rows[i] = number;
            }
            nationOfRow = rows; nationOwners = table;   // rows first: a row past the old array reads as none
            foreach (string shared in table.Shared)
                if (!string.IsNullOrEmpty(shared) && nationLogged.Add("shared:" + shared))
                    Plugin.Log.LogWarning($"[NationFlag] {shared} shares all three of its colours with another empire (of another nation, or of none) - the units of both keep the baked flag");
            Plugin.Diag($"[NationFlag] owners: {table.Count} colour set(s), nations [{string.Join(", ", Enumerable.Range(0, table.Count).Select(i => table.NationAt(i) ?? "(shared)"))}]");
        }

        /// <summary>The game's PawnEntry.EncodeColorUint, through the same Color -> Color32 conversion.</summary>
        internal static uint PackOwnerColour(UnityEngine.Color colour)
        {
            UnityEngine.Color32 c = colour;
            return (c.r & 0xFFu) | (uint)((c.g & 0xFF) << 8) | (uint)((c.b & 0xFF) << 16) | (uint)((c.a & 0xFF) << 24);
        }

        // ---------------------------------------------------------------- the session's end

        static void ForgetNationVariants(string why)
        {
            if (nationVariants.Count > 0 || nationBases.Count > 0) Plugin.Diag($"[NationFlag] {nationVariants.Count} variant(s) forgotten: {why}");
            nationVariants.Clear(); nationBases.Clear(); nationVariantBase.Clear();
            nationZoneStart = -1; nationZoneNext = 0; nationFragmentStart = nationFragmentNext = 0; nationPm = null;
            nationDescs = null; nationFrags = null;
        }

        /// <summary>The re-arm: the layers were clones of the last session's and the tables are the game's new ones.
        /// The pictures stay (they are files, not session objects).</summary>
        internal static void ResetNationFlags()
        {
            foreach (var nl in nationLayers.Values)
                if (nl.Layer is UnityEngine.Object lo && lo) { try { UnityEngine.Object.Destroy(lo); } catch { } }
            nationLayers.Clear();
            ForgetNationVariants("session re-arm");
            nationNumbers.Clear();
            nationOwners = null; nationOfRow = new int[0]; nationOwnersAt = -10f;
            anyNationFlag = false; nationOff = false;
            var list = entries;
            if (list != null) foreach (var e in list) e.nationFlagReady = false;
        }

        /// <summary>The F8 window's line, or null while no model with a flag piece is on the map.</summary>
        internal static string NationFlagStatus()
        {
            int models = NationFlagModels();
            if (models == 0) return null;
            if (nationOff) return $"Nation flags: {models} model(s) carry a flag piece - switched off for this session (the log says why)";
            int wearing = 0;
            foreach (var v in nationVariants.Values) if (v.Desc >= 0) wearing++;
            return $"Nation flags: {models} model(s) carry a flag piece; {nationLayers.Count} nation picture(s) loaded, {wearing} unit type(s) showing one";
        }

        /// <summary>Models whose units can show a nation's flag this session.</summary>
        internal static int NationFlagModels()
        {
            var list = entries; int n = 0;
            if (list != null) foreach (var e in list) if (e.nationFlagReady) n++;
            return n;
        }
    }
}
