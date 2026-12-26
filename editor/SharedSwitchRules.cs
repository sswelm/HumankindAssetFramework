// SharedSwitchRules.cs — "Disable in game" through a save: the one registry switch two windows edit (2026-12-26).
// Model Factory and the Animation Lab both show the entry's `disabled` box, and each save REBASES its form on the
// registry first (the registry's entry comes back, then the fields the window owns are written over it from the
// form), so a stale form of one window cannot flip the other's change back: a window writes the switch only when ITS
// box was toggled since the form was loaded or saved.
//
// THE ORDER IS THE RULE. "The form's value, when edited" must be written AFTER the registry's entry is restored; the
// same line one step earlier is overwritten by the restore, the box is never saved, and a model the user switched
// off keeps loading in the game. The ninth review moved the Factory's line above its restore and every gate stayed
// green (the only test matched the line's text). So the restore and the write are ONE function here, in that order,
// and Tests/SharedSwitchRulesTests.cs runs it in both directions.
//
// No Unity API: the restore is the caller's (a JsonUtility overwrite in place, or a fresh copy of the entry).
using System;

public static class SharedSwitchRules
{
    /// <summary>The form rebased on the registry, as far as the shared switch goes. `form` holds what the window
    /// shows; `restore` brings the registry's entry back and returns it - the SAME object as `form`, overwritten in
    /// place, or another one. The entry returned is disabled as the form was when `edited`, else as the registry
    /// says. The form's value is read before the restore, so an in-place restore cannot lose it.</summary>
    public static T RestoreThenApply<T>(T form, bool edited, Func<T> restore) where T : Haf.Schema.HafModelSchema
    {
        if (form == null) throw new ArgumentNullException(nameof(form));
        if (restore == null) throw new ArgumentNullException(nameof(restore));
        bool shown = form.disabled;
        T restored = restore();
        if (restored != null && edited) restored.disabled = shown;
        return restored;
    }
}
