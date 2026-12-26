using System;
using Haf.Schema;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // "Disable in game" through a save (editor/SharedSwitchRules.cs, ninth review 2026-12-26). Model Factory and the
    // Animation Lab share the switch; a save restores the registry's entry and THEN writes the form's value, and only
    // when the box was toggled in that window. The review moved the write above the restore: the suite stayed green
    // and the box would never have been saved. The restore and the write are one function now, run here.
    public class SharedSwitchRulesTests
    {
        // Model Factory's restore: the registry's entry written over the form's own object, in place
        static HafModelSchema InPlace(HafModelSchema cur, bool stored) { cur.disabled = stored; cur.scale = 7f; return cur; }

        [Theory]
        [InlineData(false, true)]    // the user ticked the box: the registry says enabled, the saved entry is disabled
        [InlineData(true, false)]    // the user cleared it: the registry says disabled, the saved entry is enabled
        [InlineData(true, true)]
        [InlineData(false, false)]
        public void A_box_toggled_in_this_window_is_what_the_save_writes_whatever_the_registry_holds(bool stored, bool shown)
        {
            // the Factory's shape: `form` is a snapshot, the restore overwrites the window's own object
            var cur = new HafModelSchema { disabled = shown };
            var form = new HafModelSchema { disabled = shown };
            var saved = SharedSwitchRules.RestoreThenApply(form, true, () => InPlace(cur, stored));
            Assert.Same(cur, saved);
            Assert.Equal(shown, saved.disabled);
            Assert.Equal(7f, saved.scale);                   // the restore ran: the rest of the entry is the registry's

            // the Lab's shape: the restore makes a NEW object and the form is the old one
            var mine = new HafModelSchema { disabled = shown };
            var fresh = SharedSwitchRules.RestoreThenApply(mine, true, () => new HafModelSchema { disabled = stored, scale = 7f });
            Assert.NotSame(mine, fresh);
            Assert.Equal(shown, fresh.disabled);
            Assert.Equal(7f, fresh.scale);
        }

        [Theory]
        [InlineData(false, true)]    // a stale form that still shows "disabled": the other window enabled the model since, and that stands
        [InlineData(true, false)]    // a stale form that still shows "enabled": the other window disabled the model since, and that stands
        [InlineData(true, true)]
        [InlineData(false, false)]
        public void A_box_not_toggled_here_leaves_the_registrys_value_whatever_the_form_shows(bool stored, bool shown)
        {
            var cur = new HafModelSchema { disabled = shown };
            var form = new HafModelSchema { disabled = shown };
            var saved = SharedSwitchRules.RestoreThenApply(form, false, () => InPlace(cur, stored));
            Assert.Equal(stored, saved.disabled);

            var mine = new HafModelSchema { disabled = shown };
            var fresh = SharedSwitchRules.RestoreThenApply(mine, false, () => new HafModelSchema { disabled = stored });
            Assert.Equal(stored, fresh.disabled);
        }

        [Fact]
        public void The_forms_value_is_read_before_a_restore_that_overwrites_the_form_itself()
        {
            // one object for both: the restore writes the registry's "enabled" over the form the user just ticked
            var cur = new HafModelSchema { disabled = true };
            var saved = SharedSwitchRules.RestoreThenApply(cur, true, () => InPlace(cur, false));
            Assert.True(saved.disabled);
            var back = new HafModelSchema { disabled = false };
            Assert.False(SharedSwitchRules.RestoreThenApply(back, true, () => InPlace(back, true)).disabled);
        }

        [Fact]
        public void The_restore_runs_exactly_once_and_a_missing_entry_is_passed_on()
        {
            int runs = 0;
            SharedSwitchRules.RestoreThenApply(new HafModelSchema(), true, () => { runs++; return new HafModelSchema(); });
            SharedSwitchRules.RestoreThenApply(new HafModelSchema(), false, () => { runs++; return new HafModelSchema(); });
            Assert.Equal(2, runs);
            Assert.Null(SharedSwitchRules.RestoreThenApply<HafModelSchema>(new HafModelSchema { disabled = true }, true, () => null));
            Assert.Throws<ArgumentNullException>(() => SharedSwitchRules.RestoreThenApply<HafModelSchema>(null, true, () => new HafModelSchema()));
            Assert.Throws<ArgumentNullException>(() => SharedSwitchRules.RestoreThenApply(new HafModelSchema(), true, null));
        }
    }
}
