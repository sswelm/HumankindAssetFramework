using System;
using System.Collections.Generic;
using HumankindAssetFramework;
using Xunit;

// StrikeShellTests — a unit that bombards on the map without a second shell in its pawn definition (2027-01-01, ENC's mortar).
// The stand-ins carry the game's member names; that the game has those names is bindcheck's half.
public class StrikeShellTests
{
    class Shell { public float Speed = 5f; }
    class SubPawn
    {
        object projectile, secondProjectile;
        public object SimpleAttackMecanimEvent = new object();
        public object PresentationPawnDefinition = "Era4_Asian_Common_Mortars_01 (PresentationPawnDefinition)";
        public SubPawn(object normal, object second) { projectile = normal; secondProjectile = second; }
        public object Projectile => projectile;
        public object SecondProjectile => secondProjectile;
    }
    class Pawn { public SubPawn MainSubPawn; }
    class Unit { public string UnitDefinition = "LandUnit_Mortars"; public List<Pawn> Pawns = new List<Pawn>(); }
    class Army { public ulong SimulationEntityGuid; public Unit PresentationUnit; }
    struct LaunchData { public object Projectile; public float FlightDuration; }
    class Strike { LaunchData projectileData; public Strike(object shell) { projectileData.Projectile = shell; } }
    class StrikeWithoutThatField { }

    static Unit UnitWith(params SubPawn[] subs)
    {
        var u = new Unit();
        foreach (var s in subs) u.Pawns.Add(new Pawn { MainSubPawn = s });
        return u;
    }

    [Fact]
    public void NoSecondShell_IsLentTheNormalOne_AndItIsTakenBack()
    {
        var shell = new Shell(); var sub = new SubPawn(shell, null);
        var lent = StrikeShell.LendTo(UnitWith(sub));
        Assert.Same(sub, lent);
        Assert.Same(shell, sub.SecondProjectile);
        StrikeShell.TakeBack(lent);
        Assert.Null(sub.SecondProjectile);     // an aircraft would drop it as a bomb
        Assert.Same(shell, sub.Projectile);
    }

    [Fact]
    public void ASecondShellOfItsOwn_IsUsedAndStays()
    {
        var second = new Shell(); var sub = new SubPawn(new Shell(), second);
        var lent = StrikeShell.LendTo(UnitWith(sub));
        Assert.Null(lent);
        StrikeShell.TakeBack(lent);
        Assert.Same(second, sub.SecondProjectile);
    }

    [Fact]
    public void OnlyTheFirstPawnIsTouched_TheOneTheGameFiresFrom()
    {
        var first = new SubPawn(new Shell(), null); var next = new SubPawn(new Shell(), null);
        Assert.Same(first, StrikeShell.LendTo(UnitWith(first, next)));
        Assert.Null(next.SecondProjectile);
    }

    [Fact]
    public void WithoutAUsableNormalShell_NothingIsLent()
    {
        var none = new SubPawn(null, null);
        Assert.Null(StrikeShell.LendTo(UnitWith(none)));
        var still = new SubPawn(new Shell { Speed = 0f }, null);   // flight time = distance / speed: it would never land
        Assert.Null(StrikeShell.LendTo(UnitWith(still)));
        Assert.Null(still.SecondProjectile);
        var noAttack = new SubPawn(new Shell(), null) { SimpleAttackMecanimEvent = null };   // the game reads it next
        Assert.Null(StrikeShell.LendTo(UnitWith(noAttack)));
        Assert.Null(noAttack.SecondProjectile);
    }

    [Fact]
    public void NoUnitOrNoPawns_IsLeftToTheGame()
    {
        Assert.Null(StrikeShell.LendTo(null));
        Assert.Null(StrikeShell.LendTo(new Unit()));
        StrikeShell.TakeBack(null);
    }

    [Fact]
    public void TheStrikersArmyIsFoundByItsOwnId()
    {
        var a = new Unit(); var b = new Unit();
        var armies = new[] { null, new Army { SimulationEntityGuid = 7, PresentationUnit = a }, new Army { SimulationEntityGuid = ulong.MaxValue, PresentationUnit = b } };
        Assert.Same(a, StrikeShell.UnitOf(armies, 7));
        Assert.Same(b, StrikeShell.UnitOf(armies, -1));   // ids are kept as the long with the same bits
        Assert.Null(StrikeShell.UnitOf(armies, 8));
        Assert.Null(StrikeShell.UnitOf(armies, 0));
        Assert.Null(StrikeShell.UnitOf(null, 7));
    }

    [Fact]
    public void OnlyAStrikeReadToHoldNoShell_IsNotLaunched()
    {
        Assert.False(StrikeShell.HasShell(new Strike(null)));
        Assert.True(StrikeShell.HasShell(new Strike(new Shell())));
        Assert.True(StrikeShell.HasShell(new StrikeWithoutThatField()));   // a game update renamed it: launch as the game does
    }

    [Fact]
    public void TheLogNamesThePawnDefinition_TheOneOfTheCulture()
    {
        Assert.Equal("Era4_Asian_Common_Mortars_01", StrikeShell.NameOf(new SubPawn(null, null)));
        Assert.Equal("(unknown)", StrikeShell.NameOf(null));
    }

    // The hooks themselves, called as Harmony calls them (that they are applied to the game's methods is the drill's half).
    static object Call(Type hook, string method, params object[] args) =>
        hook.GetMethod(method, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).Invoke(null, args);

    [Fact]
    public void TheLaunchHook_SkipsTheGamesLaunchOnlyWithoutAShell()
    {
        Assert.Equal(false, Call(typeof(Hk_ArtilleryLaunchPose), "Prefix", new Strike(null)));
        Assert.Equal(true, Call(typeof(Hk_ArtilleryLaunchPose), "Prefix", new Strike(new Shell())));
    }

    [Fact]
    public void TheShellIsTakenBackInAFinalizer_WhichAlsoRunsWhenTheGameThrows()
    {
        var sub = new SubPawn(new Shell(), null);
        StrikeShell.LendTo(UnitWith(sub));
        Call(typeof(Hk_StrikeShellLend), "Finalizer", sub);
        Assert.Null(sub.SecondProjectile);
    }
}
