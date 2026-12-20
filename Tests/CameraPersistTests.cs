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
            public StorageSlot StorageContainerInfo;
        }

        sealed class Sandbox { public Descriptor LastAutoSave; }

        // the game's StorageContainerInfo is a struct with no Equals of its own: every read is a fresh box, equal by value
        struct StorageSlot { public string Name; public int Kind; }
        static StorageSlot Slot => new StorageSlot { Name = "Autosave 1", Kind = 1 };
        static readonly Guid Campaign = new Guid("6f1d2c3b-4a59-4e8f-9d7c-0b1a2c3d4e5f");
        static readonly DateTime Written = new DateTime(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc).AddTicks(1234567);
        const string SaveIdentity = "6f1d2c3b4a594e8f9d7c0b1a2c3d4e5f:5251019882428622471";
        const string Sidecar = SaveIdentity + ",10,-20,0.25\n";

        static CameraView Load(string text, StorageSlot slot, Descriptor saved, out bool unreadable) =>
            CameraPersist.ViewForLoad(text, slot, new Sandbox { LastAutoSave = saved }, out unreadable);

        [Fact]
        public void A_map_view_opens_the_save_it_was_written_for()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            Assert.Equal(SaveIdentity, CameraPersist.SaveIdentity(saved));
            var view = Load(Sidecar, Slot, saved, out bool unreadable);
            Assert.False(unreadable);
            Assert.NotNull(view);
            Assert.Equal((10f, -20f, 0.25f), (view.X, view.Z, view.Zoom));
        }

        [Fact]
        public void A_map_view_does_not_open_another_save_under_the_same_name()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            // the slot written again a tick later (the autosave rotation, a save the side-file missed)
            var later = new Descriptor { GUID = Campaign, DateTime = Written.AddTicks(1), StorageContainerInfo = Slot };
            Assert.Null(Load(Sidecar, Slot, later, out bool unreadable)); Assert.False(unreadable);
            // a new campaign saved under the old name, at the same second
            var other = new Descriptor { GUID = new Guid("7f1d2c3b-4a59-4e8f-9d7c-0b1a2c3d4e5f"), DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(Load(Sidecar, Slot, other, out unreadable)); Assert.False(unreadable);
            // the descriptor the sandbox holds belongs to another storage slot than the one being loaded
            Assert.Null(Load(Sidecar, new StorageSlot { Name = Slot.Name, Kind = 2 }, saved, out unreadable)); Assert.False(unreadable);
        }

        [Fact]
        public void A_save_without_a_campaign_matches_no_map_view()
        {
            // a descriptor with no campaign has no identity, so not even a file written for "the empty campaign" at
            // that time opens it (the game fills GUID for every campaign it saves)
            var blank = new Descriptor { GUID = Guid.Empty, DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(CameraPersist.SaveIdentity(blank));
            string emptyCampaign = Guid.Empty.ToString("N") + ":" + Written.ToBinary().ToString(System.Globalization.CultureInfo.InvariantCulture);
            string file = new CameraView(null, 10f, -20f, 0.25f).ForSave(emptyCampaign).Format();
            Assert.Null(Load(file, Slot, blank, out bool unreadable)); Assert.False(unreadable);
        }

        [Fact]
        public void A_file_that_is_not_a_map_view_says_so()
        {
            var saved = new Descriptor { GUID = Campaign, DateTime = Written, StorageContainerInfo = Slot };
            Assert.Null(Load("not a view", Slot, saved, out bool unreadable));
            Assert.True(unreadable);
        }
    }
}
