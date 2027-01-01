using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace HumankindAssetFramework
{
    // ---- THE SHELL OF A MAP BOMBARDMENT (2027-01-01). A unit has two shells in its pawn definition: Projectile, for a
    // battle, and SecondProjectile, for a bombardment on the map. A mod that gives a unit the Bombard ability must fill
    // in the second one on EVERY pawn definition the unit can appear with, and the game keeps one per culture: ENC's
    // mortar had it on the common one only. Without it the game still launches: a shell that is null, which its
    // projectile manager then fails on every frame for the rest of the session (AddTrailParticles), and the hit counts at once.
    //
    // Two halves. While PrepareArtilleryStrikeFX runs, a striker without a second shell is lent its normal one, so the
    // game computes launch point, flight and impact as for any other unit; it is taken back at once, because aircraft
    // drop a second shell as a BOMB (LaunchBomb) and nothing else may see a difference. And a strike that still has no
    // shell (a unit without either) is never launched: see Hk_ArtilleryLaunchPose. Presentation only, main thread. ----
    internal static class StrikeShell
    {
        [ProcessLived("log-once: the pawn definitions whose missing shell was reported")]
        static readonly HashSet<string> told = new HashSet<string>();

        // Lends the striker's first pawn its normal shell. Returns the sub-pawn it was lent to (for TakeBack), or null
        // when nothing was done: it has a second shell, has no usable normal one, or cannot be read.
        internal static object Lend(object strike) => LendTo(StrikingUnit(strike));

        internal static object LendTo(object unit)
        {
            var sub = FiringPawn(unit);
            if (Missing(sub)) return null;
            var second = UniversalInject.CachedField(sub.GetType(), "secondProjectile");
            var normal = UniversalInject.CachedField(sub.GetType(), "projectile");
            if (second == null || normal == null || !Missing(second.GetValue(sub))) return null;
            var shell = normal.GetValue(sub);
            // What the game does with a second shell needs more than the shell: it divides the distance by the speed (0 would
            // never land, and the strike never end) and reads the attack event. Without those its own way out, no shell, is the safe one.
            if (Missing(shell) || !(UniversalInject.MemberFloat(shell, "Speed", 0f) > 0f)) return null;
            if (UniversalInject.GetMember(sub, "SimpleAttackMecanimEvent") == null) return null;
            TellOnce(NameOf(sub), "has no second shell: this unit bombards with its normal one");
            second.SetValue(sub, shell);   // last: whatever fails before this leaves nothing to take back
            return sub;
        }

        internal static void TakeBack(object sub)
        {
            if (sub != null) UniversalInject.CachedField(sub.GetType(), "secondProjectile")?.SetValue(sub, null);
        }

        // False only when the strike's launch data was read and holds no shell.
        internal static bool HasShell(object strike)
        {
            var data = UniversalInject.GetMember(strike, "projectileData");
            var shell = data == null ? null : UniversalInject.CachedField(data.GetType(), "Projectile");
            if (shell == null || !Missing(shell.GetValue(data))) return true;
            TellOnce(NameOf(FiringPawn(StrikingUnit(strike))), "gives a bombardment no usable shell: nothing is launched (the hit still counts)");
            return false;
        }

        // the army as the game itself finds it (PresentationEntityFactoryController.GetArmy)
        static object StrikingUnit(object strike)
        {
            long striker = UniversalInject.GuidToLong(UniversalInject.GetMember(strike, "AttackerArmyGUID"));
            var root = GameBinding.Presentation;
            var factory = striker == 0 || root == null ? null : UniversalInject.CachedField(root, "PresentationEntityFactoryController")?.GetValue(null);
            return UnitOf(UniversalInject.GetMember(factory, "PresentationArmyEntities") as Array, striker);
        }

        internal static object UnitOf(Array armies, long guid)
        {
            if (armies == null || guid == 0) return null;
            foreach (var army in armies)
                if (!Missing(army) && UniversalInject.GuidToLong(UniversalInject.GetMember(army, "SimulationEntityGuid")) == guid)
                    return UniversalInject.GetMember(army, "PresentationUnit");
            return null;
        }

        // the game fires a bombardment from the first pawn only
        static object FiringPawn(object unit)
        {
            if (UniversalInject.GetMember(unit, "Pawns") is System.Collections.IEnumerable pawns)
                foreach (var pawn in pawns) return UniversalInject.GetMember(pawn, "MainSubPawn");
            return null;
        }

        // The PAWN definition, not the unit's: the gap is often in the one of a single culture. It prints as "Era4_Name (its type)".
        internal static string NameOf(object sub) => (UniversalInject.GetMember(sub, "PresentationPawnDefinition")?.ToString() ?? "(unknown)").Split(' ')[0];

        // an asset Unity has destroyed is not null to C#, and is to the game's own test
        static bool Missing(object o) => o == null || (o is UnityEngine.Object u && u == null);

        static void TellOnce(string who, string what)
        {
            if (told.Add(who)) Plugin.Log?.LogInfo($"[Strike] pawn definition {who} {what}");
        }
    }

    [HarmonyPatch] internal static class Hk_StrikeShellLend
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.PresentationArtilleryStrike;
            var m = t != null ? AccessTools.Method(t, "PrepareArtilleryStrikeFX") : null;
            if (m != null) Plugin.Log.LogInfo("[Strike] hooked PrepareArtilleryStrikeFX (a unit without a second shell bombards with its normal one)");
            else Plugin.Log.LogWarning("[Strike] NOT found: PrepareArtilleryStrikeFX — a unit without a second shell bombards without one");
            return m;
        }
        static void Prefix(object __instance, out object __state)
        {
            __state = null;
            try { __state = StrikeShell.Lend(__instance); } catch (Exception ex) { Plugin.Log.LogWarning("[Strike] lending the shell: " + ex.Message); }
        }
        // a finalizer, not a postfix: taken back also when the game's method throws (its exception goes on)
        static void Finalizer(object __state)
        {
            try { StrikeShell.TakeBack(__state); } catch (Exception ex) { Plugin.Log.LogWarning("[Strike] taking the shell back: " + ex.Message); }
        }
    }
}
