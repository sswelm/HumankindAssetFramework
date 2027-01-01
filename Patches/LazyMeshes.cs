using System;
using System.Collections.Generic;

namespace HumankindAssetFramework
{
    // [Buffers] LoadOnFirstUse (2027-01-01): a model's meshes enter the pawn layer when its unit first appears, not at start.
    //
    // WHY. The pawn layer's index buffer ends at 2^24 (BufferRules.IndexCeiling) and the layer only ever appends: a mesh can
    // be left out, it cannot be taken out again while the game lasts. Registration stored every model of the pack, units that are in no game
    // included. Docs: docs/Vertex-Budget.md, "Load a model when its unit first appears".
    //
    // HOW. The game's Skeleton.Load does two things: it stores the meshes (MeshCollection.Load) and it takes the skeleton's
    // number. The bones go to the GPU elsewhere (AnimationManager.Apply, from BoneInfos). For a skeleton that is HELD here the
    // hook (Hk_LazyMeshes) does the second half only. It sits on Load, not on our registration, because the game loads
    // every registered skeleton again whenever its pawn manager comes back (FxUnload, then FxLoad: a second game in one run).
    // UniversalInject.EnsureUploaded releases the skeleton when a pawn definition that uses it is loaded.
    //
    // THE NEXT GAME IN THE SAME RUN. The layer belongs to the presentation, which goes when its game is left: its Unload gives
    // the buffers back and the next game fills new ones. So that is where a model waits again (Hk_LazyMeshLayerGone). Not at our
    // registration: it runs more than once in one game, on a layer that still holds the meshes.
    //
    // Separate from the Harmony-attributed adapter so ordinary tests can drive it with engine-shaped records.
    internal static class LazyMeshes
    {
        sealed class ByReference : IEqualityComparer<object>   // a destroyed Unity object compares equal to null; the reference does not change
        {
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        [ProcessLived("skeleton assets are loaded once per process; every registration decides again about each of them")]
        static readonly HashSet<object> held = new HashSet<object>(new ByReference());
        // Kept until the layer goes: it cannot give the room back before that, so holding such a model again would free nothing.
        [ProcessLived("a layer keeps a stored mesh for as long as it exists: emptied by LayerGone, not by the session re-arm, which runs mid-game too")]
        static readonly HashSet<object> used = new HashSet<object>(new ByReference());

        [ProcessLived("the setting as the last registration read it")]
        static bool holding;

        /// <summary>Models whose meshes the layer does not hold yet (one that could not be held back leaves this set, see Skip).</summary>
        internal static int HeldCount => held.Count;
        internal static bool IsHeld(object skeleton) => skeleton != null && held.Contains(skeleton);

        /// <summary>Before a skeleton is registered: hold its meshes back, unless the setting is off or its unit already appeared.</summary>
        internal static void Registering(object skeleton, bool on)
        {
            if (skeleton == null) return;
            holding = on;
            if (on && !used.Contains(skeleton)) held.Add(skeleton); else held.Remove(skeleton);
        }

        /// <summary>A unit that draws this skeleton is being loaded. True = its meshes were held back until now.</summary>
        internal static bool Release(object skeleton)
        {
            if (skeleton == null) return false;
            used.Add(skeleton);
            return held.Remove(skeleton);
        }

        /// <summary>The pawn layer is unloaded with everything in it: what was stored waits for its unit again. Returns how many.</summary>
        internal static int LayerGone()
        {
            int n = 0;
            if (holding) foreach (var s in used) if (held.Add(s)) n++;
            used.Clear();
            awaitedLayer = null; awaitedModels = 0;
            return n;
        }

        /// <summary>In place of the game's Skeleton.Load. True = handled: numbered, no mesh stored. False = let the game load it.</summary>
        internal static bool Skip(object skeleton, int skeletonIndex)
        {
            if (!IsHeld(skeleton)) return false;
            bool done = false;
            try { return done = NumberOnly(skeleton, skeletonIndex); }
            finally { if (!done) held.Remove(skeleton); }   // the game loads it after all: the log and F8 must not call it waiting
        }

        static bool NumberOnly(object skeleton, int skeletonIndex)
        {
            // Skeleton.Unload does not clear the mesh numbers (MeshCollection.Unload does, and is not called): a number left from
            // an earlier layer would draw whatever mesh has that number now. 0 is the game's own "no mesh".
            if (!(UniversalInject.GetMember(skeleton, "skinnedMeshInfos") is Array infos)) return false;
            for (int i = 0; i < infos.Length; i++)
            {
                object info = infos.GetValue(i);   // a struct: changed in its box, then put back
                if (!UniversalInject.SetMember(info, "MeshIndex", 0u)) return false;
                infos.SetValue(info, i);
            }
            return UniversalInject.SetMember(skeleton, "SkeletonId", skeletonIndex);
        }

        // ---- what a first use costs: the layer sends its WHOLE content to the GPU again, once per frame in which a mesh was added
        static object awaitedLayer;
        static int awaitedModels;

        internal static void AwaitUpload(object layer)
        {
            if (layer == null) return;
            if (!ReferenceEquals(layer, awaitedLayer)) { awaitedLayer = layer; awaitedModels = 0; }
            awaitedModels++;
        }

        internal static bool Awaits(object layer) => awaitedLayer != null && ReferenceEquals(layer, awaitedLayer);

        /// <summary>The awaited layer went to the GPU: how many models it carried for the first time. 0 = not awaited.</summary>
        internal static int Uploaded(object layer)
        {
            if (!Awaits(layer)) return 0;
            int n = awaitedModels;
            awaitedLayer = null; awaitedModels = 0;
            return n;
        }
    }
}
