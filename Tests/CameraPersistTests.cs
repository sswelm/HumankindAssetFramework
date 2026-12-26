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

        // ---- the SAVE side and the sessions (Patches/CameraSessions.cs, 2026-12-26) ----
        // What the hooks keep between a load, a start, a sample and a save. Until this date the lines stood in the
        // hooks and only the Unity-mode game drill ran them (not on a push): each of the three rules below could be
        // broken with the unit suite green.
        sealed class Game { }   // stands for the game's Sandbox: a session is kept per instance, by reference

        static readonly CameraView Here = new CameraView(null, 650f, 450f, 0.35f), There = new CameraView(null, 1200f, 700f, 0.35f);

        // The game appears and the tick samples a view: what the hooks do between OnGameStarted and a save.
        static CameraSessions.Session StartAndSample(CameraSessions views, object game, CameraView view)
        {
            var session = views.Start(game, out _, out _);
            Assert.True(views.TryGeneration(out long generation));
            views.SetLive(session, view, generation);
            return session;
        }

        [Fact]
        public void A_save_publishes_the_view_sampled_before_it()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            StartAndSample(views, game, Here);

            var capture = views.CaptureFor(game);

            Assert.NotNull(capture);
            Assert.Same(Here, capture.View);
            Assert.True(views.MayPublish(capture));
            int written = 0;
            Assert.True(views.Publish(capture, () => written++));
            Assert.Equal(1, written);
        }

        [Fact]
        public void A_capture_begun_before_the_switch_never_publishes_after_it()
        {
            // The F8 box ticked off and on again WHILE a save runs: the setting reads "on" when the save comes to
            // write, and only the generation knows that the view was captured before the user said no.
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            StartAndSample(views, game, Here);
            var capture = views.CaptureFor(game);
            Assert.NotNull(capture);

            on = false; views.Invalidate();
            on = true; views.Invalidate();

            Assert.True(on);
            Assert.False(views.MayPublish(capture));
            int written = 0;
            Assert.False(views.Publish(capture, () => written++));
            Assert.Equal(0, written);                           // nothing moved onto the side-file
        }

        [Fact]
        public void Nothing_is_captured_or_published_while_the_setting_is_off()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            StartAndSample(views, game, Here);
            var capture = views.CaptureFor(game);

            on = false;                                         // read at the moment of the write, whatever the generation says
            Assert.False(views.MayPublish(capture));
            Assert.False(views.Publish(capture, () => throw new InvalidOperationException("published with the setting off")));
            Assert.Null(views.CaptureFor(game));
            Assert.False(views.TryGeneration(out _));           // and the tick does not sample
        }

        [Fact]
        public void A_view_sampled_before_the_switch_is_not_captured_after_it_and_the_next_sample_is()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            var session = StartAndSample(views, game, Here);

            views.Invalidate();                                 // off and on between two saves
            views.Invalidate();
            Assert.Null(views.CaptureFor(game));                // "a save before the next capture keeps no view from before the switch"

            Assert.True(views.TryGeneration(out long now));
            views.SetLive(session, There, now);
            Assert.Same(There, views.CaptureFor(game).View);
        }

        [Fact]
        public void A_load_drops_the_session_the_game_had_and_a_second_one_finds_nothing_to_drop()
        {
            // Sandbox.Load into a game that was running: its sampled view is of the presentation before the load. A save
            // that comes before the new start must keep nothing of it ("an early save during reload").
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            var before = StartAndSample(views, game, Here);
            Assert.NotNull(views.CaptureFor(game));

            views.Load(game, () => null);                       // no side-file for this save

            Assert.Null(views.CaptureFor(game));
            Assert.False(views.TryGet(game, out _));            // which is what stops the tick sampling into it
            views.Load(game, () => null);                       // again: nothing there, nothing thrown
            Assert.False(views.TryGet(game, out _));

            // With a side-file: a NEW session with the view to open on, and still nothing of the old one to save.
            StartAndSample(views, game, Here);
            views.Load(game, () => There);
            Assert.True(views.TryGet(game, out var after));
            Assert.NotSame(before, after);
            Assert.Null(views.CaptureFor(game));
            Assert.Same(There, views.PendingFor(game));
        }

        [Fact]
        public void A_side_file_read_that_throws_still_leaves_the_game_without_its_old_session()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            StartAndSample(views, game, Here);

            Assert.Throws<System.IO.IOException>(() => views.Load(game, () => throw new System.IO.IOException("locked")));

            Assert.False(views.TryGet(game, out _));            // the drop comes first
        }

        [Fact]
        public void The_view_a_load_found_waits_for_the_start_and_opens_one_start_only()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();
            var other = new Game();

            views.Load(game, () => Here);

            Assert.Same(Here, views.PendingFor(game));          // the move behind the loading screen
            Assert.Same(Here, views.PendingFor(game));          // ... reads it and leaves it for the start
            Assert.Null(views.PendingFor(other));               // another game (a reload makes a new Sandbox) has none
            Assert.Null(views.PendingFor(null));                // no game at all

            var session = views.Start(game, out var opened, out long generation);
            Assert.Same(Here, opened);
            Assert.Null(views.PendingFor(game));                // taken: gone after the start
            var again = views.Start(game, out var second, out _);
            Assert.Same(session, again);
            Assert.Null(second);

            // The restored view is what a save before the first sample keeps ("loaded and saved again before the first capture").
            views.SetLive(session, opened, generation);
            Assert.Same(Here, views.CaptureFor(game).View);
        }

        [Fact]
        public void A_new_game_starts_with_no_view_to_open_on_and_nothing_to_save_until_sampled()
        {
            bool on = true;
            var views = new CameraSessions(() => on);
            var game = new Game();

            var session = views.Start(game, out var opened, out long generation);
            Assert.Null(opened);
            views.SetLive(session, null, generation);           // Restore gave nothing: the game's own opening view stays
            Assert.Null(views.CaptureFor(game));
        }
    }
}
