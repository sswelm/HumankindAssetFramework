using System.Collections.Generic;
using System.Linq;
using Xunit;

// THE ACTION STAGE'S STAGES (2026-12-30). Stage 4 of the vehicle rig was one method, RunStage4, until that date; it is the
// class BlenderVehicleRig.Stage4Run now (editor/BlenderVehicleRig.Stage4.cs), and Run() starts its 19 stages. The rules, and
// what to change with the code, are in VehicleRigRunRules.cs.
public class VehicleRigStage4RunTests
{
    static readonly VehicleRigRunRules Rules = new VehicleRigRunRules
    {
        FileName = "BlenderVehicleRig.Stage4.cs", ClassName = "Stage4Run", EntryName = "RunStage4",
        Stages = new[]
        {
            "CheckScene", "FitSharedClip", "StartSpin", "KeyWaveRock", "KeyRowing", "KeyFurl", "HoldSailAndFlag", "MeasureWheelDrive",
            "FindWrapCarriers", "MeasureGroundBand", "DecideWheelTurns", "KeyWheels", "KeyTreads", "SettleSpin", "RemoveLeftovers",
            "KeyDeploy", "KeyRecoil", "FinishActions", "PurgeSourceActions"
        },
        Helpers = new[]
        {
            "Fitted", "Activate", "Insert", "FrameSet", "EvaluatePose", "SetPose", "SetLoc", "LocalAxis", "KeyQ", "IdentityQ",
            "WheelBeltAdvance", "Grounded", "RollTravel", "KeyRollBack"
        },
        Exits = new Dictionary<string, int>
        {
            ["CheckScene"] = 8, ["FitSharedClip"] = 1, ["KeyWaveRock"] = 2, ["KeyRowing"] = 2, ["KeyFurl"] = 3, ["HoldSailAndFlag"] = 1,
            ["KeyTreads"] = 3, ["SettleSpin"] = 1, ["KeyDeploy"] = 2, ["KeyRecoil"] = 3
        },
        Reasons = 14,
        // an earlier stage said it, or LocalAxis, KeyRollBack and EvaluateObjects did
        ExitsByAHelper = new[]
        {
            "CheckScene: s.Fallback != null || s.Exits || s.Dies != null", "KeyWaveRock: !EvaluateObjects(s, s.FrameCurrent)",
            "KeyRowing: lz == null || ld == null", "KeyFurl: flipAxis == null", "KeyFurl: axis == null", "KeyFurl: axis == null",
            "HoldSailAndFlag: axis == null", "SettleSpin: anyFrameSet && !EvaluateObjects(s, s.FrameCurrent)", "KeyDeploy: local == null",
            "KeyDeploy: local == null", "KeyRecoil: local == null", "KeyRecoil: !KeyRollBack(rec, lead)", "KeyRecoil: !KeyRollBack(rec, lead)"
        },
        HelperAnswers = new[] { "LocalAxis: null", "KeyRollBack: false, true" },   // no inverse to the bone: the stage ends by it
        SharedFields = 37,
        // the action the keys go to and "a frame was set", through Activate and FrameSet; the pose the rock leaves for the ground band
        SetAgain = new[]
        {
            "active: StartSpin,KeyFurl,KeyDeploy,KeyRecoil", "anyFrameSet: StartSpin,KeyWaveRock,KeyWheels,KeyTreads",
            "evaluatedGroundPose: StartSpin,KeyWaveRock"
        }
    };

    [Fact]
    public void RunStage4_alone_makes_the_run_with_its_three_arguments_and_the_run_keeps_each() => Rules.TheEntryAloneMakesTheRunWithItsThreeArgumentsAndTheRunKeepsEach();

    [Fact]
    public void Run_starts_the_stages_in_rig_order_and_stops_at_the_first_that_ended_the_run() => Rules.RunStartsTheStagesInOrderAndStopsAtTheFirstThatEndedTheRun();

    [Fact]
    public void Every_stage_is_declared_once_takes_nothing_answers_go_on_or_stop_and_is_started_from_Run_alone() => Rules.EveryStageIsDeclaredOnceTakesNothingAnswersGoOnOrStopAndIsStartedFromRunAlone();

    [Fact]
    public void A_stage_returns_true_only_at_its_end_and_false_wherever_the_one_method_returned()
    {
        Assert.Equal(26, Rules.Exits.Values.Sum());   // as often as the one method returned
        Rules.AStageReturnsTrueOnlyAtItsEndAndFalseWhereverTheOneMethodReturned();
    }

    [Fact]
    public void No_method_of_the_rig_run_shadows_a_field_or_a_method_of_the_run() => Rules.NoMethodOfTheRunShadowsAFieldOrAMethodOfTheRun();

    [Fact]
    public void Every_field_is_set_by_a_stage_before_any_stage_reads_it_and_is_listed_under_the_stage_that_first_sets_it() => Rules.EveryFieldIsSetByAStageBeforeAnyStageReadsItAndIsListedUnderTheStageThatFirstSetsIt();
}
