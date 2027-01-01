using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public partial class GlbFuseTests
{
    /// <summary>The fuse with the native kernels against the fuse with their managed twins. These flip
    /// HafNativeKernels.Available, so they run with every other test stopped (NativeKernelsSwitch); the other fuse tests do not.</summary>
    [Collection(NativeKernelsSwitch.Name)]
    public class KernelSwitch
    {
        // ---- the native column and twin kernels (native/hafcolumn.cpp, native/haftwin.cpp, 2026-10-25) ----

        // Every fixture here fused twice - with the native kernels, then with the managed twins - and the written bytes
        // compared. The set reaches both kernels: the deck that asks the column from above (with a frame of other nodes as
        // occluders), the doubled and open boxes the twin census pairs, inward and outward boxes, and a broadside.
        [Fact]
        public void The_native_column_and_twin_kernels_write_the_managed_fuse_byte_for_byte()
        {
            Assert.True(HafNativeKernels.Available, HafNativeKernels.Status);
            var cases = new List<(byte[] src, int[] nodes, double weld)>
            {
                (BuildGlb(Box("Hull", 400, -200, -450, -200, inward: false),
                          Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false),
                          Level("Tub", 0, 10, 0, 10, 0, down: false)), new[] { 1, 2 }, 0.0),
                (BuildGlb(OpenBox("Outer", 2, 0, 0, 0, inward: false), OpenBox("Inner", 1.9f, 0.05f, 0.05f, 0.05f, inward: true)), new[] { 0, 1 }, 0.001),
                (BuildGlb(Box("A", 2, 0, 0, 0, inward: true), Box("B", 2, 3, 0, 0, inward: false)), new[] { 0, 1 }, 0.001),
                (BuildGlb(Box("Roof", 50, -20, 20, -20, inward: false), OpenBox("Tray", 4, 0, 0, 0, inward: true)), new[] { 1 }, 0.001),
            };
            long columnBefore = HafNativeKernels.ColumnIndex.QueryCalls, twinBefore = HafNativeKernels.TwinTicks;
            int builtBefore = HafNativeKernels.ColumnIndex.Built, disposedBefore = HafNativeKernels.ColumnIndex.Disposed;
            long sideBefore = HafNativeKernels.SideIndex.QueryCalls, weldBefore = HafNativeKernels.WeldCalls;
            int sideBuiltBefore = HafNativeKernels.SideIndex.Built, sideDisposedBefore = HafNativeKernels.SideIndex.Disposed;
            foreach (var (src, nodes, weld) in cases)
            {
                byte[] native = GlbDisconnectedParts.FuseNodes(src, nodes, weld).Bytes, managed = null;
                bool was = HafNativeKernels.Available;
                HafNativeKernels.Available = false;
                try { managed = GlbDisconnectedParts.FuseNodes(src, nodes, weld).Bytes; }
                finally { HafNativeKernels.Available = was; }
                Assert.NotNull(native);
                Assert.Equal(managed, native);
            }
            Assert.True(HafNativeKernels.ColumnIndex.QueryCalls > columnBefore, "no fixture asked the native column");
            // every plan released its index on the way out - counted only on the owner's Dispose, so a finalizer that happens to run
            // first cannot stand in for it (a plant that never registered the index passed a live-instance count)
            Assert.True(HafNativeKernels.ColumnIndex.Built > builtBefore, "no column index was built");
            Assert.Equal(HafNativeKernels.ColumnIndex.Built - builtBefore, HafNativeKernels.ColumnIndex.Disposed - disposedBefore);
            Assert.True(HafNativeKernels.TwinTicks > twinBefore, "the native twin census never ran");
            // the weld (native/hafweld.cpp) and the side ladder (hafcolumn.cpp, 2026-10-27) are on the same native path and released the same way
            Assert.True(HafNativeKernels.WeldCalls > weldBefore, "the native weld never ran");
            Assert.True(HafNativeKernels.SideIndex.QueryCalls > sideBefore, "no fixture asked the native side view");
            Assert.True(HafNativeKernels.SideIndex.Built > sideBuiltBefore, "no side index was built");
            Assert.Equal(HafNativeKernels.SideIndex.Built - sideBuiltBefore, HafNativeKernels.SideIndex.Disposed - sideDisposedBefore);
        }

        // Several groups planned at once through one cache fuse to the same bytes as each group planned alone (its own read).
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Groups_sharing_one_occluder_read_fuse_as_groups_reading_for_themselves(bool nativeKernels)
        {
            bool was = HafNativeKernels.Available;
            Assert.True(was, HafNativeKernels.Status);
            HafNativeKernels.Available = nativeKernels;
            try
            {
                var hull = Box("Hull", 400, -200, -450, -200, inward: false);
                var walls = Wall("Tub", new (float x, float z)[] { (0f, 0f), (0f, 10f), (10f, 10f), (10f, 0f), (0f, 0f) }, 0, 10, 1, new[] { 1, 1, 1, 1 }, flip: false);
                var floor = Level("Tub", 0, 10, 0, 10, 0, down: false);
                var lid = OpenBox("Lid", 4, 20, 0, 20, inward: true);
                var src = BuildGlb(hull, walls, floor, lid);
                var jobs = new List<GlbDisconnectedParts.FuseJob> {
                    new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 1, 2 }, Name = "Tub_Fused" },
                    new GlbDisconnectedParts.FuseJob { NodeIndices = new[] { 3 }, Name = "Lid_Fused" } };
                var counts = GlbDisconnectedParts.CountsOf(src); int parsesBefore = counts.Parses, bellyBefore = counts.BellyReads;
                byte[] together = GlbDisconnectedParts.FuseGroups(src, jobs, 0.0, out var results);
                // the source is parsed twice whatever the group count - the groups' shared read and the apply's own (the written
                // file's validation parses the output, another array) - and the model's frame is read once (2026-10-27: every
                // group used to parse the file and sample the frame for itself)
                Assert.Equal(2, counts.Parses - parsesBefore);
                Assert.Equal(1, counts.BellyReads - bellyBefore);
                var aloneTub = GlbDisconnectedParts.FuseNodes(src, new[] { 1, 2 }, 0.0, "Tub_Fused");
                var aloneLid = GlbDisconnectedParts.FuseNodes(src, new[] { 3 }, 0.0, "Lid_Fused");
                Assert.Equal(aloneTub.FacesRewound, results[0].FacesRewound); Assert.Equal(aloneLid.FacesRewound, results[1].FacesRewound);
                Assert.Equal(FusedFaces(aloneTub, "Tub_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList(),
                             FusedFaces(new GlbDisconnectedParts.Result { Bytes = together }, "Tub_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList());
                Assert.Equal(FusedFaces(aloneLid, "Lid_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList(),
                             FusedFaces(new GlbDisconnectedParts.Result { Bytes = together }, "Lid_Fused").Select(f => string.Join(",", f.n.Select(v => v.ToString("R")))).ToList());
                Assert.Equal(aloneTub.Bytes, GlbDisconnectedParts.FuseGroups(src, new[] { jobs[0] }, 0.0, out _));
                Assert.Equal(aloneLid.Bytes, GlbDisconnectedParts.FuseGroups(src, new[] { jobs[1] }, 0.0, out _));
            }
            finally { HafNativeKernels.Available = was; }
        }

        [Fact]
        public void Shared_buffers_are_fused_to_the_same_bytes_by_the_managed_weld_and_the_native_one()
        {
            // the kept vertices go to the weld as positions like any other, and Unity welds with the native kernel
            // (hafkernels.dll): the fixtures of this section through both, to the byte
            Assert.True(HafNativeKernels.Available, HafNativeKernels.Status);
            var b = Quad("B", 5.2f, 6.2f, 0, 1, 0); b.Translation = new double[] { -4, 0, 0 };
            var cases = new List<(byte[] src, int[] nodes, double weld)>
            {
                (BuildSharedGlb(FiveQuadsInARow()), new[] { 0, 1, 2, 3, 4 }, 0.0),
                (BuildSharedGlb(FiveQuadsInARow()), new[] { 1, 3 }, 0.001),
                (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), Quad("B", 1.2f, 2.2f, 0, 1, 0)), new[] { 0, 2 }, 0.07),
                (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("Sliver", 1.05f, 1.10f, 0, 1, 0), b, Quad("C", 0, 1, 3, 4, 0)), new[] { 0, 2, 3 }, 0.015),
                (BuildSharedGlb(Quad("A", 0, 1, 0, 1, 0), Quad("B", 1.3f, 2.3f, 0, 1, 0), Quad("Far", 99, 100, 0, 1, 0)), new[] { 0, 1 }, 0.005),
            };
            long weldBefore = HafNativeKernels.WeldCalls;
            foreach (var (src, nodes, weld) in cases)
            {
                var native = GlbDisconnectedParts.FuseNodes(src, nodes, weld); GlbDisconnectedParts.Result managed = null;
                Assert.True(native.GhostVertices > 0);
                bool was = HafNativeKernels.Available;
                HafNativeKernels.Available = false;
                try { managed = GlbDisconnectedParts.FuseNodes(src, nodes, weld); }
                finally { HafNativeKernels.Available = was; }
                Assert.Equal(managed.Bytes, native.Bytes);
                Assert.Equal(DetailsWithoutTimings(managed), DetailsWithoutTimings(native));
            }
            Assert.True(HafNativeKernels.WeldCalls >= weldBefore + cases.Count, "the native weld did not run");
        }
    }
}
