using System;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // Which save a map view side-file opens (Patches/CameraPersistPatch.cs, CameraPersist.ViewForLoad): only the one it
    // was written for. The file is found by the save's NAME, and names are reused - the autosave slots rotate, a new
    // campaign can be saved under an old name - so the view also carries the campaign and the exact time of its write.
    public class CameraPersistTests
    {
        // the members of the game's SaveGameDescriptor the patch reads (by reflection, as it reads the game's)
        sealed class Descriptor
        {
            public Guid GUID;
            public DateTime DateTime;
            public object StorageContainerInfo;
        }

        static readonly object Slot = "Autosave 1";
        static readonly Guid Campaign = new Guid("6f1d2c3b-4a59-4e8f-9d7c-0b1a2c3d4e5f");
        static readonly DateTime Written = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc).AddTicks(1234567);

        // the side-file a save writes (CameraPersist.OnSave: the live view, for the descriptor the save wrote)
        static string FileFor(Descriptor saved) => new CameraView(null, 10f, -20f, 0.25f).ForSave(CameraPersist.SaveIdentity(saved)).Format();

        [Fact]
        public void A_map_view_opens_the_save_it_was_written_for()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            var view = CameraPersist.ViewForLoad(FileFor(saved), Slot, saved, out bool unreadable);
            Assert.False(unreadable);
            Assert.NotNull(view);
            Assert.Equal((10f, -20f, 0.25f), (view.X, view.Z, view.Zoom));
        }

        [Fact]
        public void A_map_view_does_not_open_another_save_under_the_same_name()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            string file = FileFor(saved);
            // the slot written again a tick later (the autosave rotation, a save the side-file missed)
            var later = new Descriptor { GUID = Campaign, DateTime = Written.AddTicks(1), StorageContainerInfo = Slot };
            Assert.Null(CameraPersist.ViewForLoad(file, Slot, later, out bool unreadable)); Assert.False(unreadable);
            // a new campaign saved under the old name, at the same second
            var other = new Descriptor { GUID = Guid.NewGuid(), DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(CameraPersist.ViewForLoad(file, Slot, other, out unreadable)); Assert.False(unreadable);
            // the descriptor the sandbox holds belongs to another storage slot than the one being loaded
            Assert.Null(CameraPersist.ViewForLoad(file, "Autosave 2", saved, out unreadable)); Assert.False(unreadable);
            // a descriptor without an identity (no campaign) never matches
            var blank = new Descriptor { GUID = Guid.Empty, DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(CameraPersist.ViewForLoad(file, Slot, blank, out unreadable)); Assert.False(unreadable);
        }

        [Fact]
        public void A_file_that_is_not_a_map_view_says_so()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(CameraPersist.ViewForLoad("not a view", Slot, saved, out bool unreadable));
            Assert.True(unreadable);
        }
    }
}
