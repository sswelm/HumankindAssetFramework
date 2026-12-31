using System.Collections.Generic;
using System.Linq;
using Xunit;

// THE RIG STAGE'S STAGES (2026-12-28). Stage 3 of the vehicle rig was one method, RunStage3, until that date; it is the
// class BlenderVehicleRig.Stage3Run now (editor/BlenderVehicleRig.Stage3.cs), and Run() starts its 19 stages. The rules, and
// what to change with the code, are in VehicleRigRunRules.cs.
public class VehicleRigStage3RunTests
{
    static readonly VehicleRigRunRules Rules = new VehicleRigRunRules
    {
        FileName = "BlenderVehicleRig.Stage3.cs", ClassName = "Stage3Run", EntryName = "RunStage3",
        Stages = new[]
        {
            "CheckScene", "ClusterWheels", "ClusterRotors", "StartArmature", "AddWheelBones", "AddTurretBone", "AddGunBones",
            "AddRollBackArm", "AddTrailBones", "AddTrackBones", "AddSailBones", "ReadNameSets", "AddFlagBones", "AddOarBones",
            "SkinTreads", "BuildRest", "SkinParts", "JoinPerBone", "PublishState"
        },
        Helpers = new[] { "Find", "FindOpt", "WorldBbox", "MaxOf", "AddBone", "CombinedBox", "Up", "Keel", "BoxOf", "NameSet", "Walk" },
        Exits = new Dictionary<string, int>
        {
            ["CheckScene"] = 5, ["ClusterWheels"] = 1, ["ClusterRotors"] = 3, ["AddTurretBone"] = 1, ["AddGunBones"] = 5, ["AddTrailBones"] = 1,
            ["AddTrackBones"] = 3, ["AddOarBones"] = 5, ["SkinTreads"] = 1, ["SkinParts"] = 1, ["JoinPerBone"] = 1
        },
        Reasons = 17,
        // an earlier stage said it, or Find, Points and CombinedBox did
        ExitsByAHelper = new[]
        {
            "CheckScene: s.Fallback != null || s.Exits || s.Dies != null", "ClusterWheels: o == null", "ClusterRotors: o == null",
            "AddTurretBone: !CombinedBox(turretNames, out var tc, out var ts)", "AddGunBones: !CombinedBox(gunNames, out var gc, out var gs)",
            "AddGunBones: gpts == null", "AddGunBones: mpts == null", "AddGunBones: asm == null",
            "AddGunBones: !CombinedBox(tubeNames, out var tc2, out var ts2)", "AddTrailBones: o == null", "AddTrackBones: o == null"
        },
        HelperAnswers = new[] { "Find: null", "CombinedBox: false, true" },   // a part that is not in the scene
        SharedFields = 63,
        // the roll-back's new body, and the flag's axis after the sail's
        SetAgain = new[] { "body: StartArmature,AddRollBackArm", "bodyBone: StartArmature,AddRollBackArm", "flagAxis: AddSailBones,AddFlagBones" }
    };

    [Fact]
    public void RunStage3_alone_makes_the_run_with_its_three_arguments_and_the_run_keeps_each() => Rules.TheEntryAloneMakesTheRunWithItsThreeArgumentsAndTheRunKeepsEach();

    [Fact]
    public void Run_starts_the_stages_in_rig_order_and_stops_at_the_first_that_ended_the_run() => Rules.RunStartsTheStagesInOrderAndStopsAtTheFirstThatEndedTheRun();

    [Fact]
    public void Every_stage_is_declared_once_takes_nothing_answers_go_on_or_stop_and_is_started_from_Run_alone() => Rules.EveryStageIsDeclaredOnceTakesNothingAnswersGoOnOrStopAndIsStartedFromRunAlone();

    [Fact]
    public void A_stage_returns_true_only_at_its_end_and_false_wherever_the_one_method_returned()
    {
        Assert.Equal(27, Rules.Exits.Values.Sum());   // the 26 of the one method, and AddTrackBones' refusal of a moving tread that runs along Y (PR 422, merged after the move)
        Rules.AStageReturnsTrueOnlyAtItsEndAndFalseWhereverTheOneMethodReturned();
    }

    [Fact]
    public void No_method_of_the_rig_run_shadows_a_field_or_a_method_of_the_run() => Rules.NoMethodOfTheRunShadowsAFieldOrAMethodOfTheRun();

    [Fact]
    public void Every_field_is_set_by_a_stage_before_any_stage_reads_it_and_is_listed_under_the_stage_that_first_sets_it() => Rules.EveryFieldIsSetByAStageBeforeAnyStageReadsItAndIsListedUnderTheStageThatFirstSetsIt();
}
