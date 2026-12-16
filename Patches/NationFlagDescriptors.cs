using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace HumankindAssetFramework
{
    // NATION FLAGS AT RUN TIME, the arithmetic (2026-12-16). The game draws a pawn by its DESCRIPTOR: a block of
    // fragments, each a mesh on an output layer (a material). The unit shader has no per-pawn texture, but
    // PawnDescriptorId is per pawn and the GPU honours a write to it (UniversalInject.Pose.cs, proven 2026-07-19). So
    // a unit shows its owner's flag by wearing a VARIANT of its model's descriptor: the same block with one entry
    // changed - the flag piece, drawn with the picture-mapped copy of the mesh on the layer that holds the nation's
    // picture. This file is the part of that with numbers in it:
    //
    //   - whose pawn it is: the three owner colours the game writes into every pawn come from the same record
    //     (Interop.EmpireInfo) that names the empire's current nation, so the colours are the key;
    //   - the variant block: a copy of the base block with one entry replaced, allocated from its own fragment
    //     range or written over its earlier block;
    //   - where a variant's descriptor lives: far above the game's own, because the game numbers a definition by
    //     the count of its definition LIST while it writes the descriptor at the count of the TABLE - an entry
    //     slipped in between would move every later unit onto another unit's fragments;
    //   - whether the base has changed since the variant was written (a reload of the fragments, a hide, a hand
    //     prop, a scale): a raw comparison of the descriptor and its block, cheap enough for once a frame.
    //
    // Pure over Array and the structs' fields, like DescriptorRepoint: the tests drive it with their own structs.
    internal static class NationFlagDescriptors
    {
        // ---------------------------------------------------------------- whose pawn is it

        internal struct Owner
        {
            public uint Primary, Secondary, Third;   // as PawnEntry.EncodeColorUint packs them
            public string Nation;                    // the empire's current faction definition name; "" when it has none
        }

        /// <summary>The owner colours of every empire, each with its nation. Colours that two empires of DIFFERENT
        /// nations share name no nation: such a pawn keeps the flag it was baked with, and the pair is in
        /// <see cref="Shared"/> for the log.</summary>
        internal sealed class OwnerTable
        {
            readonly uint[] primary, secondary, third;
            readonly string[] nation;                 // null = shared by different nations
            public readonly List<string> Shared = new List<string>();
            public int Count => nation.Length;

            internal OwnerTable(uint[] p, uint[] s, uint[] t, string[] n) { primary = p; secondary = s; third = t; nation = n; }

            /// <summary>The row of these colours, or -1. A row may still name no nation: <see cref="NationAt"/>.</summary>
            public int Find(uint p, uint s, uint t)
            {
                for (int i = 0; i < primary.Length; i++)
                    if (primary[i] == p && secondary[i] == s && third[i] == t) return i;
                return -1;
            }

            /// <summary>The nation of a row: null when the colours are shared by different nations, "" when the
            /// empire has none.</summary>
            public string NationAt(int row) => row >= 0 && row < nation.Length ? nation[row] : null;

            public bool SameAs(OwnerTable other)
            {
                if (other == null || other.nation.Length != nation.Length) return false;
                for (int i = 0; i < nation.Length; i++)
                    if (primary[i] != other.primary[i] || secondary[i] != other.secondary[i] || third[i] != other.third[i]
                        || !string.Equals(nation[i], other.nation[i], StringComparison.Ordinal)) return false;
                return true;
            }
        }

        internal static OwnerTable BuildOwners(IList<Owner> owners)
        {
            var p = new List<uint>(); var s = new List<uint>(); var t = new List<uint>(); var n = new List<string>();
            var shared = new List<string>();
            if (owners != null)
                foreach (var o in owners)
                {
                    string nation = o.Nation ?? "";
                    int at = -1;
                    for (int i = 0; i < p.Count; i++) if (p[i] == o.Primary && s[i] == o.Secondary && t[i] == o.Third) { at = i; break; }
                    if (at < 0) { p.Add(o.Primary); s.Add(o.Secondary); t.Add(o.Third); n.Add(nation); continue; }
                    if (n[at] == null) { shared.Add(nation); continue; }                       // a third empire on the same colours
                    if (string.Equals(n[at], nation, StringComparison.Ordinal)) continue;       // the same nation twice: still one answer
                    shared.Add(n[at]); shared.Add(nation);
                    n[at] = null;
                }
            var table = new OwnerTable(p.ToArray(), s.ToArray(), t.ToArray(), n.ToArray());
            foreach (string name in shared) if (!table.Shared.Contains(name)) table.Shared.Add(name);
            return table;
        }

        // ---------------------------------------------------------------- where a variant's descriptor lives

        /// <summary>How far above the game's own descriptors the variants start. The game registers a few hundred pawn
        /// definitions in a session; the table costs 36 bytes an entry.</summary>
        internal const int ZoneGap = 8192;
        internal const int ZoneSlack = 64;

        /// <summary>The first entry reserved for variants, above the number of entries the game is using.
        /// Starting from the used count also lets a new session reuse the space in an already grown array.</summary>
        internal static int ZoneStart(int registered) => Math.Max(0, registered) + ZoneGap;

        /// <summary>The table, long enough to hold `index`. A longer copy when it was not: the caller writes it back.</summary>
        internal static Array EnsureLength(Array table, int index, out bool grown)
        {
            grown = false;
            if (table == null || index < table.Length) return table;
            var bigger = Array.CreateInstance(table.GetType().GetElementType(), index + 1 + ZoneSlack);
            Array.Copy(table, bigger, table.Length);
            grown = true;
            return bigger;
        }

        // ---------------------------------------------------------------- the variant block

        internal struct VariantOutcome
        {
            public int Start, Count;   // the variant's block now
            public int NextFree;       // the variant allocator's cursor after the write
            public bool Grown;         // `gfrags` was replaced - the caller must write it back
        }

        /// <summary>Writes descriptor `variantId` as descriptor `baseId` with entry `flagIndex` of its block replaced
        /// by `flagEntry`. The block goes over the variant's own earlier block when that has the same length
        /// (`ownStart`, `ownCount`), else at `nextFree`, which can be beyond the current array.
        /// Nothing is written when it returns false.</summary>
        internal static bool WriteVariant(ref Array gfrags, Array descs, int baseId, int variantId, int flagIndex, object flagEntry,
                                          int nextFree, int ownStart, int ownCount, out VariantOutcome o, out string error)
        {
            o = default; error = null;
            if (gfrags == null || descs == null) { error = "descriptor arrays unreadable"; return false; }
            if (baseId < 0 || baseId >= descs.Length) { error = $"base descriptor {baseId} is outside the table ({descs.Length})"; return false; }
            if (variantId < 0 || variantId >= descs.Length) { error = $"variant descriptor {variantId} is outside the table ({descs.Length})"; return false; }
            if (variantId == baseId) { error = "the variant is the base"; return false; }
            if (flagEntry == null || !gfrags.GetType().GetElementType().IsInstanceOfType(flagEntry)) { error = "the flag entry is not a fragment entry"; return false; }
            if (nextFree < 0) { error = $"negative fragment allocation cursor {nextFree}"; return false; }
            var baseDesc = descs.GetValue(baseId);
            if (baseDesc == null) { error = $"descriptor {baseId} is null"; return false; }
            var dT = baseDesc.GetType();
            var startF = dT.GetField("StartFragment"); var countF = dT.GetField("FragmentCount");
            if (startF == null || countF == null) { error = dT.Name + " has no StartFragment/FragmentCount (game update?)"; return false; }
            int start = Convert.ToInt32(startF.GetValue(baseDesc));
            int count = Convert.ToInt32(countF.GetValue(baseDesc));
            if (count == 0) { error = $"base descriptor {baseId} draws nothing yet"; return false; }
            if (start < 0 || count < 0 || (long)start + count > gfrags.Length) { error = $"base block {start}+{count} is outside the fragment array ({gfrags.Length})"; return false; }
            if (flagIndex < 0 || flagIndex >= count) { error = $"the flag piece is entry {flagIndex} of a block of {count}"; return false; }

            bool reuse = ownStart >= 0 && ownCount == count && (long)ownStart + ownCount <= gfrags.Length
                         && (ownStart + ownCount <= start || ownStart >= start + count);   // never over the base itself
            int target = reuse ? ownStart : nextFree;
            if (target < start + count && (long)target + count > start)
            { error = "the variant would overwrite the base block"; return false; }
            int newNextFree = reuse ? nextFree : checked(nextFree + count);
            bool grown = false;
            if (gfrags.Length < newNextFree)
            {
                var bigger = Array.CreateInstance(gfrags.GetType().GetElementType(), checked(newNextFree + DescriptorRepoint.GrowSlack));
                Array.Copy(gfrags, bigger, gfrags.Length);
                gfrags = bigger; grown = true;
            }
            for (int k = 0; k < count; k++) gfrags.SetValue(k == flagIndex ? flagEntry : gfrags.GetValue(start + k), target + k);
            // GetValue boxed a COPY of the base: bounding box and bone count ride along, only the block moves
            startF.SetValue(baseDesc, Convert.ChangeType(target, startF.FieldType));
            descs.SetValue(baseDesc, variantId);
            o = new VariantOutcome { Start = target, Count = count, NextFree = newNextFree, Grown = grown };
            return true;
        }

        // ---------------------------------------------------------------- has the base changed

        // The raw layout of the two structs, read once per pair of types. Not a collection: two types and four ints.
        static Type layoutDesc, layoutFrag;
        static int descInts, fragInts, startAt, countAt;
        static bool layoutOk;

        static bool Layout(Type desc, Type frag)
        {
            if (desc == layoutDesc && frag == layoutFrag) return layoutOk;
            layoutDesc = desc; layoutFrag = frag; layoutOk = false;
            try
            {
                int ds = Marshal.SizeOf(desc), fs = Marshal.SizeOf(frag);
                if (ds % 4 != 0 || fs % 4 != 0) return false;
                int so = (int)Marshal.OffsetOf(desc, "StartFragment"), co = (int)Marshal.OffsetOf(desc, "FragmentCount");
                if (so % 4 != 0 || co % 4 != 0) return false;
                descInts = ds / 4; fragInts = fs / 4; startAt = so / 4; countAt = co / 4;
                layoutOk = true;
            }
            catch { layoutOk = false; }   // a struct that cannot be laid out raw: the caller compares the slow way
            return layoutOk;
        }

        static bool Raw(Array arr, int index, int count, int[] dst, int dstAt, int elemInts)
        {
            GCHandle h;
            try { h = GCHandle.Alloc(arr, GCHandleType.Pinned); }
            catch (ArgumentException) { return false; }
            try { Marshal.Copy(Marshal.UnsafeAddrOfPinnedArrayElement(arr, index), dst, dstAt, count * elemInts); }
            finally { h.Free(); }
            return true;
        }

        /// <summary>The base descriptor and its block as raw words into `buffer` (grown when short). False when the
        /// structs cannot be read raw or the block is outside the array: the caller then rebuilds on a timer.</summary>
        internal static bool TrySnapshot(Array descs, int baseId, Array gfrags, ref int[] buffer, out int length)
        {
            length = 0;
            if (descs == null || gfrags == null || baseId < 0 || baseId >= descs.Length) return false;
            if (!Layout(descs.GetType().GetElementType(), gfrags.GetType().GetElementType())) return false;
            if (buffer == null || buffer.Length < descInts) buffer = new int[descInts + 16 * fragInts];
            if (!Raw(descs, baseId, 1, buffer, 0, descInts)) { layoutOk = false; return false; }
            int start = buffer[startAt], count = buffer[countAt];
            if (start < 0 || count < 0 || (long)start + count > gfrags.Length) return false;
            int need = descInts + count * fragInts;
            if (buffer.Length < need) { var bigger = new int[need + 4 * fragInts]; Array.Copy(buffer, bigger, descInts); buffer = bigger; }
            if (count > 0 && !Raw(gfrags, start, count, buffer, descInts, fragInts)) { layoutOk = false; return false; }
            length = need;
            return true;
        }

        internal static bool Same(int[] a, int aLength, int[] b, int bLength)
        {
            if (a == null || b == null || aLength != bLength) return false;
            for (int i = 0; i < aLength; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
