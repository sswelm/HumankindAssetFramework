using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>The Vehicle Lab's rig command line (VehicleRigArgLine): the token order is vehicle_rig.py's argv table, the quoting
/// and number formats are the window's, the tagged arguments come and go on their own terms, and a recipe's JSON is read
/// as the window loads it (absent keys keep the initializers; the load guards).</summary>
public class VehicleRigArgsTests
{
    static VehicleRigArgs Sample()
    {
        var a = new VehicleRigArgs { srcFile = "D:/m/ship.glb", outGlb = "D:/m/ship_Spin.glb", previewFbx = "C:/p/ship_preview.fbx", frames = 15, degrees = -360f };
        foreach (var role in VehicleRigArgLine.NamesRoles) a.namesFiles[role] = "C:/p/ship_" + role + ".txt";
        return a;
    }

    [Fact]
    public void The_positional_block_is_the_scripts_argv_table()
    {
        var t = VehicleRigArgLine.RigArgv(Sample()).Select(x => x.value).ToList();
        Assert.Equal("rig", t[0]); Assert.Equal("D:/m/ship.glb", t[1]); Assert.Equal("D:/m/ship_Spin.glb", t[2]); Assert.Equal("C:/p/ship_preview.fbx", t[3]);
        Assert.Equal("@C:/p/ship_wheels.txt", t[4]); Assert.Equal("@C:/p/ship_turrets.txt", t[5]); Assert.Equal("AUTO", t[6]); Assert.Equal("15", t[7]); Assert.Equal("-360", t[8]);
        Assert.Equal("@C:/p/ship_ignore.txt", t[9]); Assert.Equal("@C:/p/ship_tracks.txt", t[10]); Assert.Equal("@C:/p/ship_guns.txt", t[11]);
        Assert.Equal("3", t[12]); Assert.Equal("1", t[13]); Assert.Equal("1", t[14]); Assert.Equal("4", t[15]); Assert.Equal("0", t[16]);
        Assert.Equal("0", t[17]); Assert.Equal("120", t[18]); Assert.Equal("AUTO", t[19]); Assert.Equal("0", t[20]); Assert.Equal("0", t[21]); Assert.Equal("1", t[22]);
        Assert.Equal("0,0,0", t[23]); Assert.Equal("90", t[24]); Assert.Equal("1", t[25]);
        Assert.Equal("@C:/p/ship_rotors.txt", t[26]); Assert.Equal("@C:/p/ship_tailrotors.txt", t[27]); Assert.Equal("AUTO", t[28]); Assert.Equal("0", t[29]); Assert.Equal("0", t[30]);
        Assert.Equal("@C:/p/ship_trails.txt", t[31]); Assert.Equal("35", t[32]); Assert.Equal("12", t[33]); Assert.Equal("0.5", t[34]); Assert.Equal("0", t[35]);
        Assert.Equal("@C:/p/ship_muzzles.txt", t[36]); Assert.Equal("@C:/p/ship_cradles.txt", t[37]); Assert.Equal("0", t[38]); Assert.Equal("16", t[39]); Assert.Equal("0", t[40]); Assert.Equal("0", t[41]);
        Assert.Equal("@C:/p/ship_oars.txt", t[42]); Assert.Equal("24", t[43]); Assert.Equal("18", t[44]); Assert.Equal("24", t[45]); Assert.Equal("0", t[46]); Assert.Equal("0", t[47]);
        Assert.Equal("@C:/p/ship_sails.txt", t[48]); Assert.Equal("@C:/p/ship_rigging.txt", t[49]); Assert.Equal("75", t[50]); Assert.Equal("@C:/p/ship_structure.txt", t[51]); Assert.Equal("50", t[52]);
        Assert.Equal("@C:/p/ship_bodies.txt", t[53]); Assert.Equal("0", t[54]); Assert.Equal("@C:/p/ship_flags.txt", t[55]); Assert.Equal("0", t[56]); Assert.Equal("0", t[57]); Assert.Equal("30", t[58]); Assert.Equal("100", t[59]);
        Assert.Equal("@C:/p/ship_rudders.txt", t[60]); Assert.Equal("0", t[61]); Assert.Equal("0", t[62]); Assert.Equal("@C:/p/ship_preserve.txt", t[63]); Assert.Equal("0", t[64]); Assert.Equal("0", t[65]);
        Assert.Equal("@C:/p/ship_flip.txt", t[66]); Assert.Equal("0", t[67]); Assert.Equal("0", t[68]); Assert.Equal("@C:/p/ship_detail.txt", t[69]); Assert.Equal("0", t[70]);
        Assert.Equal("0", t[71]); Assert.Equal("12", t[72]); Assert.Equal("270", t[73]); Assert.Equal("0", t[74]); Assert.Equal("0", t[75]);
        // the tagged arguments an untouched recipe sends: shroudreduce, windowreduce and railingreduce only (sent at every dial setting)
        Assert.Equal(new[] { "shroudreduce=@C:/p/ship_shroud.txt|0", "windowreduce=@C:/p/ship_window.txt|0", "railingreduce=@C:/p/ship_railing.txt|0" }, t.Skip(76).ToArray());
    }

    [Fact]
    public void The_line_quotes_paths_names_files_the_rotation_and_tags_and_nothing_else()
    {
        string line = VehicleRigArgLine.RigArgLine(Sample());
        Assert.StartsWith("rig \"D:/m/ship.glb\" \"D:/m/ship_Spin.glb\" \"C:/p/ship_preview.fbx\" \"@C:/p/ship_wheels.txt\" \"@C:/p/ship_turrets.txt\" AUTO 15 -360 ", line);
        Assert.Contains(" 1 \"0,0,0\" 90 1 ", line);
        Assert.EndsWith(" 0 12 270 0 0 \"shroudreduce=@C:/p/ship_shroud.txt|0\" \"windowreduce=@C:/p/ship_window.txt|0\" \"railingreduce=@C:/p/ship_railing.txt|0\"", line);
    }

    [Fact]
    public void Switches_and_formats_follow_the_window()
    {
        var a = Sample();
        a.spinEnabled = false; a.degrees = -720f; a.tracksStatic = false; a.waveEnabled = true; a.rockDegrees = 3.456f; a.rockPitchDeg = 1.2345f; a.rockAxisChoice = 2;
        a.modelRotX = 90f; a.modelRotY = -12.345f; a.modelRotZ = 0.004f; a.axisChoice = 3; a.tailAxisChoice = 1; a.gunPivot = 0.3333f; a.recoilDist = 0.12345f;
        a.treadCellsPerLink = 0.333f; a.sailFoldFrames = 0; a.flagFoldOn = true; a.flagFoldDeg = 12.34f; a.flagFoldFrames = 0; a.gunReducePct = 42.26f; a.defaultReducePct = 75f;
        a.doubleSided = true; a.fixInsideOut = true; a.sailFoldIdle = true; a.sailFoldReverse = true; a.sailFoldSag = 0.456f;
        var t = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
        Assert.Equal("Z", t[6]); Assert.Equal("0", t[8]);                       // spin off: degrees 0
        Assert.Equal("0.33", t[15]); Assert.Equal("1", t[16]);                   // tracks static when spin is off
        Assert.Equal("3.46", t[17]); Assert.Equal("Y", t[19]); Assert.Equal("1.23", t[21]);
        Assert.Equal("90,-12.35,0", t[23]); Assert.Equal("X", t[28]); Assert.Equal("0.333", t[34]); Assert.Equal("0.123", t[38]);
        Assert.Equal("1", t[41]); Assert.Equal("1", t[46]); Assert.Equal("1", t[71]); Assert.Equal("1", t[72]); Assert.Equal("1", t[74]); Assert.Equal("0.46", t[75]);
        Assert.Equal("flagfold=12.3|1", t[76]); Assert.Equal("defaultreduce=@C:/p/ship_default.txt|75", t[77]);
        Assert.Equal("shroudreduce=@C:/p/ship_shroud.txt|0", t[78]); Assert.Equal("gunreduce=42.3", t[79]); Assert.Equal("windowreduce=@C:/p/ship_window.txt|0", t[80]);
        Assert.Equal("railingreduce=@C:/p/ship_railing.txt|0", t[81]);
        Assert.Equal(82, t.Count);
    }

    [Fact]
    public void The_turret_dial_is_a_percent_only_tag_after_the_gun_dial_and_absent_at_zero()
    {
        // 2026-10-16: the Turret tier, as gunreduce - the turret names already travel positionally at argv[5]
        var a = Sample();
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a).Select(x => x.value), v => v.StartsWith("turretreduce=", StringComparison.Ordinal));
        a.gunReducePct = 20f; a.turretReducePct = 33.333f;
        var t = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
        int gun = t.IndexOf("gunreduce=20"), tur = t.IndexOf("turretreduce=33.3");
        Assert.True(gun > 0 && tur == gun + 1, string.Join(" ", t.Skip(76)));
    }

    [Fact]
    public void A_negative_dial_sends_its_tag_as_a_positive_one_does()
    {
        // 2026-12-02: a weld tier's dial below zero ADDS vertices - the tags sent "only when the dial asks" must go out for it too
        var a = Sample();
        a.gunReducePct = -20f; a.turretReducePct = -100f; a.defaultReducePct = -60f; a.bodyReducePct = -50f;
        var t = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
        Assert.Contains("gunreduce=-20", t); Assert.Contains("turretreduce=-100", t);
        Assert.Contains(t, v => v.StartsWith("defaultreduce=", StringComparison.Ordinal) && v.EndsWith("|-60", StringComparison.Ordinal));
        Assert.Equal("-50", t[54]);   // the positional Body dial, as the script reads argv[54]
        // 0 sends none of them - and neither does a value that is not a number (a tag both backends would refuse)
        a.gunReducePct = 0f; a.turretReducePct = float.NaN; a.defaultReducePct = 0f;
        t = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
        Assert.DoesNotContain(t, v => v.StartsWith("gunreduce=", StringComparison.Ordinal) || v.StartsWith("turretreduce=", StringComparison.Ordinal) || v.StartsWith("defaultreduce=", StringComparison.Ordinal));
    }

    [Fact]
    public void The_second_model_brightness_and_placement_tags_appear_in_the_windows_order()
    {
        var a = Sample();
        a.srcFile2 = " D:\\m\\gun.glb "; a.model2OffX = 1.5f; a.model2RotZ = 30f; a.model2ScaleX = 2f; a.model2ScaleY = 0.5f; a.model2ScaleZ = 1f;
        a.model1Bright = 1.2f; a.model2Bright = 0.8f; a.partTxFile = "C:/p/ship_parttx.txt";
        var t = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
        Assert.Equal("merge2=D:/m/gun.glb|1.5,0,0|0,0,30|" + VehicleLabRules.Merge2ScaleField(2f, 0.5f, 1f), t[76]);
        Assert.Equal("bright=1.2|0.8", t[77]);
        Assert.Equal("shroudreduce=@C:/p/ship_shroud.txt|0", t[78]); Assert.Equal("windowreduce=@C:/p/ship_window.txt|0", t[79]); Assert.Equal("railingreduce=@C:/p/ship_railing.txt|0", t[80]); Assert.Equal("parttx=@C:/p/ship_parttx.txt", t[81]);
        // brightness within 0.005 of 1 is "untouched"; a second-model brightness without a second model is not sent
        var b = Sample(); b.model1Bright = 1.004f; b.model2Bright = 0.5f;
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(b), x => x.value.StartsWith("bright="));
        var c = Sample(); c.model1Bright = 1.2f; c.model2Bright = 0.5f;
        Assert.Equal("bright=1.2|1", VehicleRigArgLine.RigArgv(c).Select(x => x.value).First(v => v.StartsWith("bright=")));
    }

    /// <summary>The tread's kind travels as a tagged argument, and only when it changes anything: absent for the conveyor (every
    /// recipe before 2026-11-10 gives the argument line it always gave), absent when the tracks do not run at all.</summary>
    [Fact]
    public void The_rigid_links_tread_is_a_tag_only_when_the_tracks_run()
    {
        bool Tag(VehicleRigArgs x) => VehicleRigArgLine.RigArgv(x).Any(v => v.value == "treadmode=links");
        var a = Sample(); a.tracksStatic = false; a.spinEnabled = true;
        a.treadMode = 0; Assert.False(Tag(a));
        a.treadMode = 1; Assert.True(Tag(a));
        Assert.Equal(VehicleRigArgLine.RigArgv(a).Count(v => v.value.StartsWith("treadmode=", StringComparison.Ordinal)), 1);
        a.tracksStatic = true; Assert.False(Tag(a));
        a.tracksStatic = false; a.spinEnabled = false; Assert.False(Tag(a));
        // the positional block is the conveyor's own: the tag is the only difference between the two argument lines
        a.spinEnabled = true;
        var links = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        a.treadMode = 0;
        var conveyor = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Equal(conveyor, links.Where(v => v != "treadmode=links").ToList());
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(",\"treadMode\":0", 0)]
    [InlineData(",\"treadMode\":1", 1)]
    [InlineData(",\"treadMode\":7", 0)]      // an unknown kind is the conveyor, never a guess
    [InlineData(",\"treadMode\":null", 0)]
    public void A_recipe_names_the_tread_kind_or_means_the_conveyor(string field, int expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        Assert.Equal(expected, r.args.treadMode);
    }

    /// <summary>The rigid links' pace (2026-12-07, a T-28 whose track crawled with the speed dial at its top): a tagged argument
    /// beside treadmode=links and nowhere else - the conveyor has no such pace, and tracks that do not run have none at all.</summary>
    [Fact]
    public void The_wheels_pace_is_a_tag_only_beside_rigid_links_that_run()
    {
        bool Tag(VehicleRigArgs x) => VehicleRigArgLine.RigArgv(x).Any(v => v.value == "treadpace=wheels");
        var a = Sample(); a.tracksStatic = false; a.spinEnabled = true; a.treadMode = 1;
        Assert.False(a.treadFollowWheels); Assert.False(Tag(a));          // a recipe that does not name it keeps the dial's pace
        a.treadFollowWheels = true; Assert.True(Tag(a));
        Assert.Equal(1, VehicleRigArgLine.RigArgv(a).Count(v => v.value.StartsWith("treadpace=", StringComparison.Ordinal)));
        // the tag is the only difference, and it follows treadmode=links
        var follow = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Equal(follow.IndexOf("treadmode=links") + 1, follow.IndexOf("treadpace=wheels"));
        a.treadFollowWheels = false;
        Assert.Equal(VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList(), follow.Where(v => v != "treadpace=wheels").ToList());
        a.treadFollowWheels = true;
        a.treadMode = 0; Assert.False(Tag(a));                             // the conveyor
        a.treadMode = 1; a.tracksStatic = true; Assert.False(Tag(a));      // static tracks
        a.tracksStatic = false; a.spinEnabled = false; Assert.False(Tag(a));
    }

    /// <summary>Links per track (2026-12-25, a half-track whose tracks are smooth bands with painted links: nothing to measure, so
    /// Rigid links left the band on the carriers): a count beside treadmode=links and nowhere else - the conveyor's cells come
    /// from the measured pitch, and tracks that do not run have no links at all. 0 is the measured link: no argument, so every
    /// recipe from before the setting builds the line it built.</summary>
    [Fact]
    public void The_link_count_is_a_tag_only_beside_rigid_links_that_run()
    {
        string Tag(VehicleRigArgs x) => VehicleRigArgLine.RigArgv(x).Select(v => v.value).SingleOrDefault(v => v.StartsWith("treadlinks=", StringComparison.Ordinal));
        var a = Sample(); a.tracksStatic = false; a.spinEnabled = true; a.treadMode = 1; a.treadFollowWheels = true;
        Assert.Equal(0, a.treadLinkCount); Assert.Null(Tag(a));          // a recipe that does not name it keeps the measured link
        var without = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        a.treadLinkCount = 49; Assert.Equal("treadlinks=49", Tag(a));
        // the tag is the only difference; it follows treadmode=links, before the pace
        var with = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Equal(with.IndexOf("treadmode=links") + 1, with.IndexOf("treadlinks=49"));
        Assert.Equal(with.IndexOf("treadlinks=49") + 1, with.IndexOf("treadpace=wheels"));
        Assert.Equal(without, with.Where(v => v != "treadlinks=49").ToList());
        // 4 to 126, as the Lab holds it: a loop needs four links, and 126 bones are the whole rig's wall
        a.treadLinkCount = 5000; Assert.Equal("treadlinks=126", Tag(a));
        a.treadLinkCount = 2; Assert.Equal("treadlinks=4", Tag(a));
        a.treadLinkCount = -3; Assert.Null(Tag(a));
        a.treadLinkCount = 49;
        a.treadMode = 0; Assert.Null(Tag(a));                             // the conveyor
        a.treadMode = 1; a.tracksStatic = true; Assert.Null(Tag(a));      // static tracks
        a.tracksStatic = false; a.spinEnabled = false; Assert.Null(Tag(a));
        // and the C# backend reads back what the line says
        a.spinEnabled = true;
        Assert.Equal(49, BlenderVehicleRig.TreadLinkCountOf(VehicleRigArgLine.RigArgv(a).Select(v => v.value)));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(",\"treadLinkCount\":49", 49)]
    [InlineData(",\"treadLinkCount\":0", 0)]
    [InlineData(",\"treadLinkCount\":-5", 0)]
    [InlineData(",\"treadLinkCount\":4000", 126)]
    [InlineData(",\"treadLinkCount\":3", 4)]
    [InlineData(",\"treadLinkCount\":null", 0)]
    public void A_recipe_names_the_link_count_or_keeps_the_measured_link(string field, int expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0,\"treadMode\":1" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        Assert.Equal(expected, r.args.treadLinkCount);
    }

    /// <summary>The window holds the count in its fields, its recipe and the arguments of a Generate, and offers it only under
    /// Rigid links.</summary>
    [Fact]
    public void The_Lab_window_carries_the_link_count_through_its_recipe_and_its_arguments()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        Assert.Contains("[SerializeField] int treadLinkCount = 0;", window);
        Assert.Contains("public int treadLinkCount = 0;", window);                                             // the recipe's field
        Assert.Contains("treadFollowWheels = true; treadLinkCount = 0; wheelCentre = 0;", window);            // a new model starts measured
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(window, "treadLinkCount = VehicleLabRules\\.TreadLinkCount\\(treadLinkCount\\), wheelCentre = wheelCentre").Count);   // saved, and sent
        Assert.Contains("treadLinkCount = VehicleLabRules.TreadLinkCount(r.treadLinkCount);", window);         // loaded
        Assert.Contains("new GUIContent(\"Links per track (0 = measured)\"", window);
        Assert.Contains("treadLinks ? VehicleLabRules.TreadLinksScriptRefusal(script, source) : null", window);
        Assert.Contains("&& !treadPace && !treadLinks &&", window);
        // the two lines of a Generate that concern the count reach the status under the button, not only the Console
        Assert.Contains("l.Contains(\"RIGID LINKS count:\") || l.Contains(\"no measurable link pitch, so Rigid links did not rebuild it\")", window);
        Assert.Contains("VehicleLabRules.TreadLinkCount(EditorGUILayout.DelayedIntField(new GUIContent(\"Links per track (0 = measured)\"", window);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData(",\"treadFollowWheels\":false", false)]
    [InlineData(",\"treadFollowWheels\":true", true)]
    [InlineData(",\"treadFollowWheels\":1", false)]        // not a boolean: the dial, never a guess
    [InlineData(",\"treadFollowWheels\":null", false)]
    public void A_recipe_names_the_wheels_pace_or_keeps_the_dial(string field, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0,\"treadMode\":1" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        Assert.Equal(expected, r.args.treadFollowWheels);
    }

    /// <summary>The wheel centre travels as a tagged argument, and only when it is the surface centroid: every recipe before
    /// 2026-11-23 gives the argument line it always gave.</summary>
    [Fact]
    public void The_surface_centroid_wheel_centre_is_a_tag_of_its_own()
    {
        var a = Sample();
        var box = VehicleRigArgLine.RigArgv(a);
        Assert.DoesNotContain(box, v => v.value.StartsWith("wheelcentre=", StringComparison.Ordinal));
        a.wheelCentre = 1;
        var area = VehicleRigArgLine.RigArgv(a);
        Assert.Equal(("wheelcentre=area", true), Assert.Single(area.Where(v => v.value.StartsWith("wheelcentre=", StringComparison.Ordinal))));
        Assert.Equal(box.Select(v => v.value).ToList(), area.Select(v => v.value).Where(v => v != "wheelcentre=area").ToList());   // the tag is the only difference
        Assert.Contains("\"wheelcentre=area\"", VehicleRigArgLine.RigArgLine(a));                                                  // one quoted token, like every tagged argument
        a.spinEnabled = false; Assert.Contains(VehicleRigArgLine.RigArgv(a), v => v.value == "wheelcentre=area");                  // where the bone sits does not depend on the spin
        a.fast = true; Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("wheelcentre=", StringComparison.Ordinal));     // the fast path places no wheel bone
        a.fast = false; a.wheelCentre = 2; Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("wheelcentre=", StringComparison.Ordinal));   // an unknown kind sends nothing
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(",\"wheelCentre\":0", 0)]
    [InlineData(",\"wheelCentre\":1", 1)]
    [InlineData(",\"wheelCentre\":7", 0)]      // an unknown kind is the box centre, never a guess
    [InlineData(",\"wheelCentre\":null", 0)]
    public void A_recipe_names_the_wheel_centre_or_means_the_box(string field, int expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        Assert.Equal(expected, r.args.wheelCentre);
        Assert.Equal(expected == 1, VehicleRigArgLine.RigArgv(WithNames(r.args)).Any(v => v.value == "wheelcentre=area"));
    }

    /// <summary>The wheel grouping travels as a tagged argument, and only when every part is its own wheel: every recipe before
    /// 2026-12-14 gives the argument line it always gave.</summary>
    [Fact]
    public void Every_part_its_own_wheel_is_a_tag_of_its_own()
    {
        var a = Sample();
        var byDistance = VehicleRigArgLine.RigArgv(a);
        Assert.DoesNotContain(byDistance, v => v.value.StartsWith("wheelgroup=", StringComparison.Ordinal));
        a.wheelGroup = 1;
        var perPart = VehicleRigArgLine.RigArgv(a);
        Assert.Equal(("wheelgroup=part", true), Assert.Single(perPart.Where(v => v.value.StartsWith("wheelgroup=", StringComparison.Ordinal))));
        Assert.Equal(byDistance.Select(v => v.value).ToList(), perPart.Select(v => v.value).Where(v => v != "wheelgroup=part").ToList());   // the tag is the only difference
        Assert.Contains("\"wheelgroup=part\"", VehicleRigArgLine.RigArgLine(a));                                                           // one quoted token, like every tagged argument
        a.spinEnabled = false; Assert.Contains(VehicleRigArgLine.RigArgv(a), v => v.value == "wheelgroup=part");                           // which parts share a bone does not depend on the spin
        a.wheelCentre = 1; var both = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Contains("wheelcentre=area", both); Assert.Contains("wheelgroup=part", both);                                               // beside the wheel centre, neither replaces the other
        a.fast = true; Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("wheelgroup=", StringComparison.Ordinal));      // the fast path groups no wheel part
        a.fast = false; a.wheelGroup = 2; Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("wheelgroup=", StringComparison.Ordinal));   // an unknown kind sends nothing
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData(",\"wheelGroup\":0", 0)]
    [InlineData(",\"wheelGroup\":1", 1)]
    [InlineData(",\"wheelGroup\":7", 0)]      // an unknown kind is the grouping by distance, never a guess
    [InlineData(",\"wheelGroup\":null", 0)]
    public void A_recipe_names_the_wheel_grouping_or_means_by_distance(string field, int expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        Assert.Equal(expected, r.args.wheelGroup);
        Assert.Equal(expected == 1, VehicleRigArgLine.RigArgv(WithNames(r.args)).Any(v => v.value == "wheelgroup=part"));
    }

    /// <summary>The Sail and Rudder rows' 2-sided box (2026-12-18, "sometimes the sails are already double sided ... untick the
    /// double sided checkbox so it won't get an extra layer"): unticked travels as a tag of its own per role; ticked - every
    /// recipe before - gives the argument line it always gave.</summary>
    [Fact]
    public void An_unticked_Sail_or_Rudder_box_is_a_tag_of_its_own()
    {
        var a = Sample();
        var doubled = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.DoesNotContain(doubled, v => v.StartsWith("saildouble=", StringComparison.Ordinal) || v.StartsWith("rudderdouble=", StringComparison.Ordinal));
        a.sailSingleSided = true;
        var sail = VehicleRigArgLine.RigArgv(a);
        Assert.Equal(("saildouble=off", true), Assert.Single(sail.Where(v => v.value.StartsWith("saildouble=", StringComparison.Ordinal))));
        Assert.Equal(doubled, sail.Select(v => v.value).Where(v => v != "saildouble=off").ToList());   // the tag is the only difference
        Assert.DoesNotContain(sail, v => v.value.StartsWith("rudderdouble=", StringComparison.Ordinal));   // one role's box says nothing of the other's
        Assert.Contains("\"saildouble=off\"", VehicleRigArgLine.RigArgLine(a));                           // one quoted token, like every tagged argument
        a.sailSingleSided = false; a.rudderSingleSided = true;
        var rudder = VehicleRigArgLine.RigArgv(a);
        Assert.Equal(("rudderdouble=off", true), Assert.Single(rudder.Where(v => v.value.StartsWith("rudderdouble=", StringComparison.Ordinal))));
        Assert.Equal(doubled, rudder.Select(v => v.value).Where(v => v != "rudderdouble=off").ToList());
        Assert.DoesNotContain(rudder, v => v.value.StartsWith("saildouble=", StringComparison.Ordinal));
        a.sailSingleSided = true; a.doubleSided = true;                                                    // beside the Double-sided switch: both sent, the script leaves the role out of that pass too
        var both = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Contains("saildouble=off", both); Assert.Contains("rudderdouble=off", both); Assert.Equal("1", both[41]);
        a.fast = true;                                                                                     // the fast path doubles nothing
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("saildouble=", StringComparison.Ordinal) || v.value.StartsWith("rudderdouble=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", false, false)]                                            // every recipe before the boxes: both roles doubled
    [InlineData(",\"sailSingleSided\":true", true, false)]
    [InlineData(",\"rudderSingleSided\":true", false, true)]
    [InlineData(",\"sailSingleSided\":true,\"rudderSingleSided\":true", true, true)]
    [InlineData(",\"sailSingleSided\":false,\"rudderSingleSided\":null", false, false)]
    [InlineData(",\"sailSingleSided\":1,\"rudderSingleSided\":\"true\"", false, false)]   // not a JSON boolean: the doubling, never a guess
    public void A_recipe_names_an_unticked_Sail_or_Rudder_box_or_means_doubled(string field, bool sail, bool rudder)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + field + ",\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":14},{\"name\":\"R\",\"verts\":8,\"role\":18}]}");
        Assert.Equal(sail, r.args.sailSingleSided); Assert.Equal(rudder, r.args.rudderSingleSided);
        var argv = VehicleRigArgLine.RigArgv(WithNames(r.args));
        Assert.Equal(sail, argv.Any(v => v.value == "saildouble=off")); Assert.Equal(rudder, argv.Any(v => v.value == "rudderdouble=off"));
    }

    /// <summary>The window holds the two boxes in every place a recipe field lives: the field, the recipe, save, load, New model's
    /// reset and the argument filling - and draws them as live boxes on the Sail and Rudder rows.</summary>
    [Fact]
    public void The_window_carries_the_Sail_and_Rudder_boxes_through_save_load_reset_and_the_argument_line()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        Assert.Contains("[SerializeField] bool sailSingleSided, rudderSingleSided;", window);
        Assert.Contains("public bool sailSingleSided, rudderSingleSided;", window);                                                    // the recipe: absent key = false = doubled
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(window, "sailSingleSided = sailSingleSided, rudderSingleSided = rudderSingleSided,").Count);   // BuildRecipe and RigArgsFromFields
        Assert.Contains("sailSingleSided = r.sailSingleSided; rudderSingleSided = r.rudderSingleSided;", window);                     // load
        Assert.Contains("doubleSided = false; fixInsideOut = false; sailSingleSided = false; rudderSingleSided = false;", window);    // New model: no previous recipe's box leaks
        Assert.Contains("sailSingleSided = !RoleDoubledBox(!sailSingleSided, \"Sail\",", window);
        Assert.Contains("rudderSingleSided = !RoleDoubledBox(!rudderSingleSided, \"Rudder\",", window);
        Assert.DoesNotContain("NoTwoSidedBox(true,", window);                                                                         // no row shows a box that is on and cannot be unticked
        // Verify says what will ship. The Unity Generate drill checks its projected counts.
        Assert.Contains("sailSingleSided ? \"not doubled (the Sail row's 2-sided box is unticked: no back faces added)\" : \"every face two-sided\"", window);
        Assert.Contains("rudderSingleSided ? $\"• {nRudder} rudder part(s), not doubled (the Rudder row's 2-sided box is unticked: no back faces added).\"", window);
        // Batch Unity verifies when the warning capability is required.
        Assert.Contains("RoleSingleSidedScriptRefusal(script, source, roleWeld)", window);
    }

    [Fact]
    public void A_single_sided_Sail_or_Rudder_is_asked_with_a_part_of_that_role_and_never_on_the_fast_path()
    {
        int sail = VehicleRigArgLine.RoleOfNamesFile["sails"], rudder = VehicleRigArgLine.RoleOfNamesFile["rudders"], body = VehicleRigArgLine.RoleOfNamesFile["bodies"];
        bool weld;
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true }, new[] { body, sail }, out weld)); Assert.False(weld);
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { rudderSingleSided = true }, new[] { rudder }, out weld)); Assert.False(weld);
        Assert.False(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true }, new[] { body }, out weld));             // no Sail part: nothing to keep single
        Assert.False(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { rudderSingleSided = true }, new[] { sail }, out weld));           // the other row's box
        Assert.False(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true, fast = true }, new[] { sail }, out weld)); // the fast path doubles nothing
        Assert.False(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { rudderSingleSided = true, fast = true }, new[] { rudder }, out weld));
        Assert.False(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs(), new[] { sail, rudder }, out weld));                              // both boxes ticked: doubled, as ever
        // the weld: that role's dial as the line sends it (one decimal) - 0.54 goes out as 0.5 and welds nothing
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true, sailReducePct = 50f }, new[] { sail }, out weld)); Assert.True(weld);
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true, sailReducePct = 0.54f }, new[] { sail }, out weld)); Assert.False(weld);
        // below zero the Sail tier ADDS vertices and welds them (a weld tier, not a rope tier: VehicleLabRules.ReduceDialActive)
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { sailSingleSided = true, sailReducePct = -50f }, new[] { sail }, out weld)); Assert.True(weld);
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { rudderSingleSided = true, rudderReducePct = 30f }, new[] { rudder }, out weld)); Assert.True(weld);
        Assert.True(VehicleRigArgs.RoleSingleSidedAsked(new VehicleRigArgs { rudderSingleSided = true, sailReducePct = 50f }, new[] { rudder, sail }, out weld)); Assert.False(weld);   // the Sail dial welds doubled sails
    }

    static VehicleRigArgs WithNames(VehicleRigArgs a) { foreach (var role in VehicleRigArgLine.NamesRoles) a.namesFiles[role] = "C:/p/a_" + role + ".txt"; return a; }

    [Fact]
    public void A_bare_recipe_reads_as_the_windows_defaults()
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":-360.0,\"parts\":[{\"name\":\"P\",\"verts\":8,\"role\":1}]}");
        var a = r.args;
        Assert.False(a.fast); Assert.Equal(3, a.treadAdvCells); Assert.Equal(4f, a.treadCellsPerLink); Assert.True(a.spinEnabled); Assert.Equal(120, a.rockFrames);
        Assert.Equal(75f, a.riggingReducePct); Assert.Equal(50f, a.structureReducePct); Assert.Equal(30f, a.oarPivotPct); Assert.Equal(100f, a.oarLengthPct);
        Assert.Equal(12, a.sailFoldFrames); Assert.Equal(270f, a.sailFoldAngleDeg); Assert.Equal(0.5f, a.gunPivot); Assert.Equal(16, a.recoilFrames); Assert.Equal(90f, a.rockPitchPhase);
        Assert.Equal(1f, a.model2ScaleX); Assert.Equal(1f, a.model1Bright);
        Assert.Equal(new[] { "P" }, VehicleRigArgLine.NamesOf(r, "wheels")); Assert.Empty(VehicleRigArgLine.NamesOf(r, "bodies")); Assert.Empty(VehicleRigArgLine.PlacementLines(r));
    }

    [Fact]
    public void The_load_guards_and_the_fast_path_follow_the_window()
    {
        string json = "{\"srcFile\":\"a.glb\",\"outGlb\":\"a_Spin.glb\",\"frames\":10,\"degrees\":90.0,\"treadAdvCells\":0,\"treadCellsPerLink\":0,\"sailFoldFrames\":0,\"sailFoldAngleDeg\":0,\"sailFoldSag\":7,\"flagFoldDeg\":-500,\"flagFoldFrames\":-1," +
                      "\"model2Scale\":2.0,\"model1Bright\":0,\"rockFrames\":0,\"rockRollCycles\":0,\"rockPitchCycles\":0,\"useSourceRig\":true,\"boneParts\":[{\"name\":\"b1\",\"role\":1}]," +
                      "\"parts\":[{\"name\":\"P\",\"role\":0,\"offset\":{\"x\":0.5,\"y\":0,\"z\":0},\"scale\":{\"x\":1,\"y\":1,\"z\":1}},{\"name\":\"Q\",\"role\":0}],\"srcFile2\":\" D:\\\\x\\\\b.glb \"}";
        var r = VehicleRigArgLine.RigArgsFromRecipe(json); var a = r.args;
        Assert.Equal(3, a.treadAdvCells); Assert.Equal(4f, a.treadCellsPerLink); Assert.Equal(12, a.sailFoldFrames); Assert.Equal(270f, a.sailFoldAngleDeg); Assert.Equal(1f, a.sailFoldSag);
        Assert.Equal(-175f, a.flagFoldDeg); Assert.Equal(12, a.flagFoldFrames); Assert.Equal(2f, a.model2ScaleX); Assert.Equal(2f, a.model2ScaleZ); Assert.Equal(1f, a.model1Bright);
        Assert.Equal(120, a.rockFrames); Assert.Equal(1, a.rockRollCycles); Assert.Equal(1, a.rockPitchCycles); Assert.Equal("D:\\x\\b.glb", a.srcFile2);
        Assert.True(r.FastPath); Assert.True(a.fast); Assert.Equal("rigfast", VehicleRigArgLine.RigArgv(Fill(a)).First().value);
        Assert.Equal(new[] { "b1" }, VehicleRigArgLine.NamesOf(r, "wheels"));   // the fast path's active list is the bone parts
        Assert.Equal(new[] { VehicleLabRules.PartPlacementLine("P", 0.5f, 0, 0, 1, 1, 1) }, VehicleRigArgLine.PlacementLines(r));
    }

    static VehicleRigArgs Fill(VehicleRigArgs a)
    {
        foreach (var role in VehicleRigArgLine.NamesRoles) a.namesFiles[role] = "n_" + role;
        return a;
    }

    [Fact]
    public void A_missing_names_file_is_an_error_not_a_blank_argument()
    {
        var a = Sample(); a.namesFiles.Remove("cradles");
        Assert.Throws<ArgumentException>(() => VehicleRigArgLine.RigArgv(a));
    }
    [Theory]
    [InlineData("{}")][InlineData("{\"parts\":null}")][InlineData("{\"parts\":{}}")]
    [InlineData("{\"parts\":[null]}")][InlineData("{\"parts\":[42]}")]
    public void Invalid_part_lists_are_not_silently_changed_to_empty_recipes(string json)
        => Assert.Throws<System.IO.InvalidDataException>(() => VehicleRigArgLine.RigArgsFromRecipe(json));

    // 2026-11-14, the Two-sided role: the tag travels only when a part is two-sided, so every other recipe keeps its line.
    // 2026-12-03: it names its OWN file (every two-sided part, by role or by a group's box), never the role's names file -
    // that one is read back as "the role of this part" and must list the role alone.
    [Fact]
    public void The_twosided_tag_is_sent_only_when_a_part_is_two_sided_and_names_its_own_file()
    {
        var a = Sample();
        Assert.Null(a.twoSidedFile);
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("twosided="));
        a.twoSidedFile = "C:/p/ship_twosidedparts.txt"; a.partTxFile = "C:/p/ship_parttx.txt";
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal(("railingreduce=@C:/p/ship_railing.txt|0", true), t[78]);
        Assert.Equal(("twosided=@C:/p/ship_twosidedparts.txt", true), t[79]);
        Assert.Equal(("parttx=@C:/p/ship_parttx.txt", true), t[80]);
        Assert.DoesNotContain(t, x => x.value.Contains("ship_twosided.txt"));   // the role's list travels in no argument
    }

    // 2026-11-25, the Chain role: its reduce tag (names file and dial) travels only when a part is marked, before twosided=.
    [Fact]
    public void The_chainreduce_tag_is_sent_only_when_a_part_is_marked()
    {
        var a = Sample();
        a.chainReducePct = 40f;   // the dial alone sends nothing: without a marked part there is nothing to reduce
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("chainreduce="));
        a.chainMarked = true; a.twoSidedFile = "C:/p/ship_twosidedparts.txt";
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal(("railingreduce=@C:/p/ship_railing.txt|0", true), t[78]);
        Assert.Equal(("chainreduce=@C:/p/ship_chain.txt|40", true), t[79]);
        Assert.Equal(("twosided=@C:/p/ship_twosidedparts.txt", true), t[80]);
        Assert.Equal(81, t.Count);
    }

    [Theory]
    [InlineData(26, true)][InlineData(24, false)][InlineData(25, false)]
    public void A_recipe_with_a_Chain_part_asks_for_the_tag_and_reads_its_dial(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"chainReducePct\":65.5,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Anchor chain\",\"role\":" + role + "}]}");
        Assert.Equal(expected, r.args.chainMarked);
        Assert.Equal(65.5f, r.args.chainReducePct);
        Assert.Equal(expected ? new[] { "Anchor chain" } : new string[0], VehicleRigArgLine.NamesOf(r, "chain"));
        Assert.Equal(26, VehicleRigArgLine.RoleOfNamesFile["chain"]);
        // a recipe saved before the role existed has no key: the dial is 0
        Assert.Equal(0f, VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[]}").args.chainReducePct);
    }

    // 2026-11-27, the Deck role: its reduce tag (names file and dial) travels only when a part is marked, after chainreduce=.
    [Fact]
    public void The_deckreduce_tag_is_sent_only_when_a_part_is_marked()
    {
        var a = Sample();
        a.deckReducePct = 35f;   // the dial alone sends nothing: without a marked part there is nothing to reduce
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("deckreduce="));
        a.chainMarked = true; a.deckMarked = true; a.twoSidedFile = "C:/p/ship_twosidedparts.txt"; a.chainReducePct = 40f;
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal(("chainreduce=@C:/p/ship_chain.txt|40", true), t[79]);
        Assert.Equal(("deckreduce=@C:/p/ship_deck.txt|35", true), t[80]);
        Assert.Equal(("twosided=@C:/p/ship_twosidedparts.txt", true), t[81]);
        Assert.Equal(82, t.Count);
    }

    [Theory]
    [InlineData(27, true)][InlineData(0, false)][InlineData(26, false)]
    public void A_recipe_with_a_Deck_part_asks_for_the_tag_and_reads_its_dial(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"deckReducePct\":42.5,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Main deck\",\"role\":" + role + "}]}");
        Assert.Equal(expected, r.args.deckMarked);
        Assert.Equal(42.5f, r.args.deckReducePct);
        Assert.Equal(expected ? new[] { "Main deck" } : new string[0], VehicleRigArgLine.NamesOf(r, "deck"));
        Assert.Equal(27, VehicleRigArgLine.RoleOfNamesFile["deck"]);
        // a recipe saved before the role existed has no key: the dial is 0
        Assert.Equal(0f, VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[]}").args.deckReducePct);
    }

    // 2026-12-03, the Secondaries role (user: "create an extra reduce group called secondaries"): its reduce tag (names file and
    // dial) travels only when a part is marked, after deckreduce= and before twosided=.
    [Fact]
    public void The_secondariesreduce_tag_is_sent_only_when_a_part_is_marked()
    {
        var a = Sample();
        a.secondariesReducePct = 45f;   // the dial alone sends nothing: without a marked part there is nothing to reduce
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("secondariesreduce="));
        a.deckMarked = true; a.secondariesMarked = true; a.twoSidedFile = "C:/p/ship_twosidedparts.txt"; a.deckReducePct = 35f;
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal(("deckreduce=@C:/p/ship_deck.txt|35", true), t[79]);
        Assert.Equal(("secondariesreduce=@C:/p/ship_secondaries.txt|45", true), t[80]);
        Assert.Equal(("twosided=@C:/p/ship_twosidedparts.txt", true), t[81]);
        Assert.Equal(82, t.Count);
        a.secondariesReducePct = -30f;   // a weld tier: below zero the dial travels as it is (the ADD pass)
        Assert.Contains(VehicleRigArgLine.RigArgv(a), x => x.value == "secondariesreduce=@C:/p/ship_secondaries.txt|-30");
    }

    // 2026-12-24, the Caterpillar dial (user: "could you make the catapilar a reducable group"): its tag carries the percent alone -
    // the tread parts travel at argv[10] -, right after secondariesreduce=, and only above 0: every older recipe keeps its line.
    [Fact]
    public void The_caterpillarreduce_tag_is_sent_only_above_zero_and_never_on_the_fast_path()
    {
        var a = Sample();
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("caterpillarreduce="));
        int count = VehicleRigArgLine.RigArgv(a).Count;
        a.caterpillarReducePct = 45f; a.secondariesMarked = true; a.twoSidedFile = "C:/p/ship_twosidedparts.txt";
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal(("secondariesreduce=@C:/p/ship_secondaries.txt|0", true), t[79]);
        Assert.Equal(("caterpillarreduce=45", true), t[80]);
        Assert.Equal(("twosided=@C:/p/ship_twosidedparts.txt", true), t[81]);
        a.secondariesMarked = false; a.twoSidedFile = null;
        Assert.Equal(count + 1, VehicleRigArgLine.RigArgv(a).Count);   // the one token more
        a.caterpillarReducePct = 12.34f;
        Assert.Contains(VehicleRigArgLine.RigArgv(a), x => x.value == "caterpillarreduce=12.3");   // one decimal, as every dial
        a.caterpillarReducePct = 0.54f;   // sent it would read 0.5, which both backends skip: not sent (the review, 2026-12-24)
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("caterpillarreduce="));
        a.caterpillarReducePct = 0.56f;
        Assert.Contains(VehicleRigArgLine.RigArgv(a), x => x.value == "caterpillarreduce=0.6");
        a.caterpillarReducePct = -20f;   // reduce only: left of 0 nothing is asked
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("caterpillarreduce="));
        a.caterpillarReducePct = 120f;
        Assert.Contains(VehicleRigArgLine.RigArgv(a), x => x.value == "caterpillarreduce=95");
        a.caterpillarReducePct = float.PositiveInfinity;
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("caterpillarreduce="));
        a.caterpillarReducePct = 45f; a.fast = true;   // the source-skeleton fast path rebuilds no tread
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("caterpillarreduce="));
    }

    [Fact]
    public void A_recipe_reads_the_caterpillar_dial_and_one_without_the_key_reads_zero()
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"treadMode\":1,\"caterpillarReducePct\":35.5,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Belt\",\"role\":6}]}");
        Assert.Equal(35.5f, r.args.caterpillarReducePct);
        Assert.Equal(new[] { "Belt" }, VehicleRigArgLine.NamesOf(r, "tracks"));
        Assert.Equal(0f, VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[]}").args.caterpillarReducePct);
    }

    [Theory]
    [InlineData(28, true)][InlineData(7, false)][InlineData(27, false)]
    public void A_recipe_with_a_Secondaries_part_asks_for_the_tag_and_reads_its_dial(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"secondariesReducePct\":42.5,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Casemate gun\",\"role\":" + role + "}]}");
        Assert.Equal(expected, r.args.secondariesMarked);
        Assert.Equal(42.5f, r.args.secondariesReducePct);
        Assert.Equal(expected ? new[] { "Casemate gun" } : new string[0], VehicleRigArgLine.NamesOf(r, "secondaries"));
        Assert.Equal(28, VehicleRigArgLine.RoleOfNamesFile["secondaries"]);
        Assert.Equal("secondaries", VehicleRigArgLine.NamesRoles[VehicleRigArgLine.NamesRoles.Length - 3]);   // appended in turn: every older names file keeps its place
        // a recipe saved before the role existed has no key: the dial is 0
        Assert.Equal(0f, VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[]}").args.secondariesReducePct);
    }

    // 2026-12-06, the Secondary wheel role (user: "an extra group called secondary wheel, which rotate like a wheel but are ignored for
    // the track"): its names file travels as secwheels= only when a part is marked, after twosided= - every other recipe keeps its line.
    [Fact]
    public void The_secwheels_tag_is_sent_only_when_a_part_is_marked()
    {
        var a = Sample();
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("secwheels="));
        a.secWheelsMarked = true; a.twoSidedFile = "C:/p/ship_twosidedparts.txt"; a.treadMode = 1;
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        int two = t.FindIndex(x => x.value.StartsWith("twosided=")), sec = t.FindIndex(x => x.value.StartsWith("secwheels="));
        Assert.Equal(("secwheels=@C:/p/ship_secwheels.txt", true), t[sec]);
        Assert.Equal(two + 1, sec);
        Assert.Equal("treadmode=links", t[sec + 1].value);
    }

    [Theory]
    [InlineData(29, true)][InlineData(1, false)][InlineData(28, false)]
    public void A_recipe_with_a_Secondary_wheel_part_asks_for_the_tag_and_keeps_it_out_of_the_wheels_file(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[{\"name\":\"Road\",\"role\":1},{\"name\":\"Tail\",\"role\":" + role + "}]}");
        Assert.Equal(expected, r.args.secWheelsMarked);
        Assert.Equal(expected ? new[] { "Tail" } : new string[0], VehicleRigArgLine.NamesOf(r, "secwheels"));
        Assert.Equal(role == 1 ? new[] { "Road", "Tail" } : new[] { "Road" }, VehicleRigArgLine.NamesOf(r, "wheels"));   // one role per part: the script adds them to its wheels
        Assert.Equal(29, VehicleRigArgLine.RoleOfNamesFile["secwheels"]);
        Assert.Equal("secwheels", VehicleRigArgLine.NamesRoles[VehicleRigArgLine.NamesRoles.Length - 2]);   // appended in turn
    }

    // 2026-12-15, the Banner role (user: "split up the flag group into flag and vaandel", then "we should call it Banner and it
    // should always use the Team Primary Color"): its names file travels as banners= only when a part is marked, after
    // secwheels= - every other recipe keeps its line.
    [Fact]
    public void The_banners_tag_is_sent_only_when_a_part_is_marked()
    {
        var a = Sample();
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), x => x.value.StartsWith("banners="));
        a.bannersMarked = true; a.secWheelsMarked = true; a.treadMode = 1;
        var t = VehicleRigArgLine.RigArgv(a).ToList();
        int sec = t.FindIndex(x => x.value.StartsWith("secwheels=")), ban = t.FindIndex(x => x.value.StartsWith("banners="));
        Assert.Equal(("banners=@C:/p/ship_banners.txt", true), t[ban]);
        Assert.Equal(sec + 1, ban);
        Assert.Equal("treadmode=links", t[ban + 1].value);
        a.secWheelsMarked = false;   // on its own it stands where secwheels= would
        t = VehicleRigArgLine.RigArgv(a).ToList();
        Assert.Equal("treadmode=links", t[t.FindIndex(x => x.value.StartsWith("banners=")) + 1].value);
    }

    [Theory]
    [InlineData(30, true)][InlineData(17, false)][InlineData(29, false)]
    public void A_recipe_with_a_Banner_part_asks_for_the_tag_and_keeps_it_out_of_the_flags_file(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[{\"name\":\"Ensign\",\"role\":17},{\"name\":\"Streamer\",\"role\":" + role + "}]}");
        Assert.Equal(expected, r.args.bannersMarked);
        Assert.Equal(expected ? new[] { "Streamer" } : new string[0], VehicleRigArgLine.NamesOf(r, "banners"));
        Assert.Equal(role == 17 ? new[] { "Ensign", "Streamer" } : new[] { "Ensign" }, VehicleRigArgLine.NamesOf(r, "flags"));   // one role per part: the script adds them to its flags
        Assert.Equal(30, VehicleRigArgLine.RoleOfNamesFile["banners"]);
        Assert.Equal("banners", VehicleRigArgLine.NamesRoles[VehicleRigArgLine.NamesRoles.Length - 1]);   // appended last
    }

    [Theory]
    [InlineData(25, true)][InlineData(18, false)][InlineData(24, false)]
    public void A_recipe_with_a_Two_sided_part_asks_for_the_tag(int role, bool expected)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Tower\",\"role\":" + role + "}]}");
        Assert.Equal(expected ? new[] { "Tower" } : new string[0], VehicleRigArgLine.TwoSidedNames(r));   // the tag's file: its caller sends the tag when this is not empty
        Assert.Equal(expected ? new[] { "Tower" } : new string[0], VehicleRigArgLine.NamesOf(r, "twosided"));
        Assert.Equal(25, VehicleRigArgLine.RoleOfNamesFile["twosided"]);
        Assert.Empty(r.twoSidedGroups);   // a recipe saved before the groups' boxes has no key: none is checked
    }

    // 2026-12-03, Two-sided as a property of a group (user: "I would like it to become a property per group which can be enabled
    // with a checkbox after the reduce percentage"): a checked group's parts keep their role's names file - its bone, its dial -
    // and are named in the tag's file as well, in the recipe's order, beside the parts of the Two-sided role.
    const string GroupRecipe = "\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"parts\":[{\"name\":\"Hull\",\"role\":0},{\"name\":\"Bridge\",\"role\":16}," +
                               "{\"name\":\"Tower\",\"role\":25},{\"name\":\"Mast\",\"role\":16},{\"name\":\"Gun house\",\"role\":2},{\"name\":\"Barrel\",\"role\":7}]";

    [Fact]
    public void A_checked_group_names_its_parts_in_the_tags_file_and_they_keep_their_role()
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"structureTwoSided\":true," + GroupRecipe + "}");
        Assert.Equal(new[] { 16 }, r.twoSidedGroups);
        Assert.Equal(new[] { "Bridge", "Tower", "Mast" }, VehicleRigArgLine.TwoSidedNames(r));          // the recipe's order, the role's part among them
        Assert.Equal(new[] { "Bridge", "Mast" }, VehicleRigArgLine.NamesOf(r, "structure"));            // still Structure: the bone and the reduce dial
        Assert.Equal(new[] { "Tower" }, VehicleRigArgLine.NamesOf(r, "twosided"));                      // the role's list holds the role alone
        r = VehicleRigArgLine.RigArgsFromRecipe("{\"structureTwoSided\":false,\"turretTwoSided\":true,\"bodyTwoSided\":true," + GroupRecipe + "}");
        Assert.Equal(new[] { "Hull", "Tower", "Gun house" }, VehicleRigArgLine.TwoSidedNames(r));
        Assert.Equal(new[] { "Gun house" }, VehicleRigArgLine.NamesOf(r, "turrets"));
        r = VehicleRigArgLine.RigArgsFromRecipe("{" + GroupRecipe + "}");
        Assert.Equal(new[] { "Tower" }, VehicleRigArgLine.TwoSidedNames(r));
        // the Gun group's box (2026-12-03, user: "the gun should definitely be able to be 2 sided"): the tube stays in the Gun list
        r = VehicleRigArgLine.RigArgsFromRecipe("{\"gunTwoSided\":true," + GroupRecipe + "}");
        Assert.Equal(new[] { 7 }, r.twoSidedGroups);
        Assert.Equal(new[] { "Tower", "Barrel" }, VehicleRigArgLine.TwoSidedNames(r));
        Assert.Equal(new[] { "Barrel" }, VehicleRigArgLine.NamesOf(r, "guns"));
    }

    [Fact]
    public void Only_Default_artifact_candidates_need_the_unmarked_sidecar()
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe(
            "{\"defaultTwoSided\":true,\"structureTwoSided\":true,\"srcFile\":\"a.glb\",\"outGlb\":\"b.glb\",\"parts\":[" +
            "{\"name\":\"Icosphere.Helper\",\"role\":4},{\"name\":\"B_Icosphere.Sheet\",\"role\":4}," +
            "{\"name\":\"Hull\",\"role\":4},{\"name\":\"Icosphere.Explicit\",\"role\":25},{\"name\":\"Icosphere.Structure\",\"role\":16}]}");
        Assert.Equal(new[] { "Icosphere.Helper", "B_Icosphere.Sheet", "Hull", "Icosphere.Explicit", "Icosphere.Structure" },
            VehicleRigArgLine.TwoSidedNames(r));
        Assert.Equal(new[] { "Icosphere.Helper", "B_Icosphere.Sheet" }, VehicleRigArgLine.TwoSidedUnmarkedNames(r));
        var args = Sample();
        args.twoSidedUnmarkedFile = "unmarked.txt";
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(args), a => a.value.StartsWith("twosidedunmarked="));
        args.twoSidedFile = "all.txt";
        Assert.Contains(VehicleRigArgLine.RigArgv(args), a => a.value == "twosidedunmarked=@unmarked.txt");
    }

    [Fact]
    public void Every_group_with_a_box_has_its_own_recipe_key_and_the_others_have_none()
    {
        var groups = VehicleRigArgLine.TwoSidedGroups;
        Assert.Equal(new[] { "bodyTwoSided", "chainTwoSided", "deckTwoSided", "defaultTwoSided", "detailTwoSided", "gunTwoSided", "railingTwoSided", "secondariesTwoSided", "shroudTwoSided", "structureTwoSided", "turretTwoSided", "windowTwoSided" },
                     groups.Select(g => g.key).OrderBy(k => k, System.StringComparer.Ordinal));
        var roleOfKey = new System.Collections.Generic.Dictionary<string, string>
        {
            { "bodyTwoSided", "bodies" }, { "chainTwoSided", "chain" }, { "deckTwoSided", "deck" }, { "defaultTwoSided", "default" }, { "detailTwoSided", "detail" },
            { "railingTwoSided", "railing" }, { "shroudTwoSided", "shroud" }, { "structureTwoSided", "structure" }, { "turretTwoSided", "turrets" }, { "windowTwoSided", "window" },
            { "gunTwoSided", "guns" }, { "secondariesTwoSided", "secondaries" },
        };
        foreach (var (key, role) in groups)
        {
            Assert.Equal(VehicleRigArgLine.RoleOfNamesFile[roleOfKey[key]], role);   // the key's box is its own group's
            var r = VehicleRigArgLine.RigArgsFromRecipe("{\"" + key + "\":true,\"srcFile\":\"a.glb\",\"outGlb\":\"a_Spin.glb\",\"parts\":[{\"name\":\"P\",\"role\":" + role + "},{\"name\":\"Q\",\"role\":" + (role == 0 ? 16 : 0) + "}]}");
            Assert.Equal(new[] { "P" }, VehicleRigArgLine.TwoSidedNames(r));
        }
        // no box: the roles the rig could not carry through the pass unchanged in everything else (TwoSidedGroups' comment says why)
        foreach (string none in new[] { "wheels", "rigging", "oars", "sails", "rudders", "flags", "flip", "preserve", "tracks", "ignore" })
            Assert.DoesNotContain(groups, g => g.role == VehicleRigArgLine.RoleOfNamesFile[none]);
        // a key that is no group's is not read as one
        var odd = VehicleRigArgLine.RigArgsFromRecipe("{\"wheelTwoSided\":true,\"riggingTwoSided\":true,\"muzzleTwoSided\":true,\"srcFile\":\"a.glb\",\"outGlb\":\"a_Spin.glb\",\"parts\":[{\"name\":\"W\",\"role\":1},{\"name\":\"R\",\"role\":15},{\"name\":\"M\",\"role\":11}]}");
        Assert.Empty(odd.twoSidedGroups); Assert.Empty(VehicleRigArgLine.TwoSidedNames(odd));
    }

    // The source-skeleton fast path exports the source geometry as it is: a group's box is as inert there as its reduce dial,
    // while a bone part MARKED Two-sided is still named (the window refuses that Generate, VehicleLabRules.TwoSidedFastPathRefusal).
    [Fact]
    public void On_the_fast_path_a_groups_box_names_nothing()
    {
        string json = "{\"bodyTwoSided\":true,\"srcFile\":\"a.glb\",\"outGlb\":\"a_Spin.glb\",\"useSourceRig\":true,\"boneParts\":[{\"name\":\"b1\",\"role\":1},{\"name\":\"b2\",\"role\":0}],\"parts\":[{\"name\":\"P\",\"role\":0}]}";
        var r = VehicleRigArgLine.RigArgsFromRecipe(json);
        Assert.True(r.FastPath); Assert.Equal(new[] { 0 }, r.twoSidedGroups); Assert.Empty(VehicleRigArgLine.TwoSidedNames(r));
        r = VehicleRigArgLine.RigArgsFromRecipe(json.Replace("\"name\":\"b2\",\"role\":0", "\"name\":\"b2\",\"role\":25"));
        Assert.Equal(new[] { "b2" }, VehicleRigArgLine.TwoSidedNames(r));
        r = VehicleRigArgLine.RigArgsFromRecipe(json.Replace("\"useSourceRig\":true", "\"useSourceRig\":false"));
        Assert.False(r.FastPath); Assert.Equal(new[] { "P" }, VehicleRigArgLine.TwoSidedNames(r));
    }

    // The window's fields, its recipe and the reader go by the same twelve names: a box added to one and not the others would
    // save a setting the drill's jobs never see (the Lab's gate rows hold the two fillings together, but only on saved recipes).
    [Fact]
    public void The_window_saves_loads_and_draws_every_groups_box_under_the_readers_key()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        // the window's Role enum, whose ints the reader's table holds
        var roleNames = System.Text.RegularExpressions.Regex.Match(window, @"enum Role \{([^}]*)\}").Groups[1].Value.Split(',').Select(x => x.Trim()).ToArray();
        Assert.Equal("Deck", roleNames[27]); Assert.Equal("Secondaries", roleNames[28]); Assert.Equal("SecondaryWheel", roleNames[29]); Assert.Equal("Banner", roleNames[30]); Assert.Equal("Gun", roleNames[7]);
        foreach (var (key, role) in VehicleRigArgLine.TwoSidedGroups)
        {
            Assert.Contains(key + " = " + key + ",", window);                                        // BuildRecipe: the field into the recipe
            Assert.Contains(key + " = r." + key + ";", window);                                      // the load: the recipe into the field
            Assert.Contains(key + " = TwoSidedBox(" + key + ", \"" + roleNames[role] + "\");", window);   // its box after its own group's dial
            Assert.Matches(@"r == Role\." + roleNames[role] + @" \? " + key + @"\s*:", window);       // GroupTwoSided: the role to its field
        }
        Assert.Equal(VehicleRigArgLine.TwoSidedGroups.Length, System.Text.RegularExpressions.Regex.Matches(window, @"\w+TwoSided = TwoSidedBox\(").Count);   // and no box the reader does not know
        // each box sits in its own group's dial row (a row is one braced block: no '}' between the dial's label and its box)
        foreach (var (key, role) in VehicleRigArgLine.TwoSidedGroups)
            Assert.Matches("\"" + roleNames[role] + @" reduce \(%\)""[^}]*?" + key + @" = TwoSidedBox\(", window);
        // a new model starts with every box unchecked: one statement resets them all
        string reset = System.Text.RegularExpressions.Regex.Match(window, @"(\w+TwoSided = )+false;").Value;
        foreach (var (key, role) in VehicleRigArgLine.TwoSidedGroups) Assert.Contains(key + " = ", reset);
        // Generate hands the rig the file of EVERY two-sided part, not the role's own list (which compiles as well)
        Assert.Contains("PartTxFile(projRoot, prevDir, baseName), twoSidedPartsFile);", window);
        Assert.Contains("File.WriteAllLines(twoSidedPartsFile, twoSidedNames);", window);
        Assert.Contains("var twoSidedNames = TwoSidedParts(src).Select(p => p.name).ToArray();", window);
        Assert.Contains("twoSidedFile = twoSidedFile, chainMarked", window);
        // the Secondaries role: its dial saved and loaded under the reader's key, its names file written and handed over, its tag asked for
        Assert.Contains("secondariesReducePct = secondariesReducePct,", window); Assert.Contains("secondariesReducePct = r.secondariesReducePct;", window);
        Assert.Contains("File.WriteAllLines(secondariesFile, src.Where(p => p.role == Role.Secondaries).Select(p => p.name).ToArray());", window);
        Assert.Contains("{ \"secondaries\", secondariesFile },", window);
        Assert.Contains("secondariesMarked = ActiveParts.Any(p => p.role == Role.Secondaries),", window);
        Assert.Contains("r == Role.Secondaries ? secondariesReducePct : r == Role.Caterpillar ? CaterpillarTierPct : 0f;", window);   // ReduceDialOf: the part list's column and the ADD refusal read it
        // the Caterpillar dial (2026-12-24): saved and loaded under the reader's key, reset by a new model, handed to the rig, and a
        // tier (ReduceDialOf, the Generate gate) for static tracks alone - on rigid links the tread step's own count has it
        Assert.Contains("caterpillarReducePct = caterpillarReducePct, defaultTwoSided", window); Assert.Contains("caterpillarReducePct = r.caterpillarReducePct;", window);
        Assert.Contains("secondariesReducePct = 0f; caterpillarReducePct = 0f;", window);
        Assert.Contains("caterpillarReducePct = caterpillarReducePct, defaultReducePct = defaultReducePct,", window);
        // the two conditions themselves are rules with tests of their own (VehicleLabTreadRulesTests); here only that the window asks them
        Assert.Contains("float CaterpillarTierPct => VehicleLabRules.CaterpillarTierPercent(FastPath, tracksStatic, spinEnabled, caterpillarReducePct);", window);
        Assert.Contains("bool CaterpillarDialApplies => VehicleLabRules.CaterpillarDialApplies(FastPath, tracksStatic, spinEnabled, treadMode);", window);
        Assert.Contains("using (new EditorGUI.DisabledScope(nCat == 0 || !CaterpillarDialApplies))", window);
        Assert.Contains("|| TierActive(Role.Caterpillar, CaterpillarTierPct);", window);
        Assert.Contains("VehicleLabRules.CaterpillarScriptRefusal(script, source)", window);
        // the refusal and Verify's sentence judge the dial as it is SENT, like every tier (ReduceDialActive), not the raw field
        Assert.Contains("bool CaterpillarDialActive => VehicleLabRules.ReduceDialActive(true, CaterpillarPct);", window);
        Assert.Contains("bool caterpillar = CaterpillarDialApplies && CaterpillarDialActive && src.Any(p => p.role == Role.Caterpillar);", window);
        Assert.DoesNotContain("caterpillarReducePct > 0.5f", window);
        // the Secondary wheel role: its names file written and handed over, its tag asked for, a spinner the Lab counts as a wheel
        Assert.Contains("File.WriteAllLines(secWheelsFile, src.Where(p => p.role == Role.SecondaryWheel).Select(p => p.name).ToArray());", window);
        Assert.Contains("{ \"secwheels\", secWheelsFile },", window);
        Assert.Contains("secWheelsMarked = ActiveParts.Any(p => p.role == Role.SecondaryWheel),", window);
        Assert.Contains("static bool IsSpinner(Role r) => r == Role.Wheel || r == Role.SecondaryWheel ||", window);
        // the Banner role: its names file written and handed over, its tag asked for, a flag in every count the Lab makes of flags
        Assert.Contains("File.WriteAllLines(bannersFile, src.Where(p => p.role == Role.Banner).Select(p => p.name).ToArray());", window);
        Assert.Contains("{ \"banners\", bannersFile },", window);
        Assert.Contains("bannersMarked = ActiveParts.Any(p => p.role == Role.Banner),", window);
        Assert.Contains("static bool IsFlag(Role r) => r == Role.Flag || r == Role.Banner;", window);
        Assert.Contains("File.WriteAllLines(flagsFile, src.Where(p => p.role == Role.Flag).Select(p => p.name).ToArray());", window);   // the flags file stays the Flag role's alone
        Assert.Contains("bool wantFlagFold = flagFoldOn && list.Any(x => RidesFlagBone(x.role));", window);   // a banner that is always shown makes no Flag bone to fold (2026-12-26)
        Assert.Contains(": partFilter == 32 ? r == Role.Banner : true;", window);
    }

    /// <summary>The Deploy section's "Hide banners while moving" (2026-12-26, user: "a checkbox (in the Vehicle Lab Deploy
    /// section) that will explicitly hide the banner while moving, meaning by default it will always show at the same
    /// location"): ticked travels as bannerhide=on, and only beside a marked Banner part; unticked - the default - sends
    /// nothing, so the banners= line of every recipe is the one it was.</summary>
    [Fact]
    public void The_bannerhide_tag_is_sent_only_for_a_ticked_box_beside_a_marked_banner()
    {
        var a = Sample(); a.bannersMarked = true;
        var shown = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.DoesNotContain(shown, v => v.StartsWith("bannerhide=", StringComparison.Ordinal));           // the default: always shown
        a.bannerHide = true;
        var hidden = VehicleRigArgLine.RigArgv(a);
        Assert.Equal(("bannerhide=on", true), Assert.Single(hidden.Where(v => v.value.StartsWith("bannerhide=", StringComparison.Ordinal))));
        Assert.Equal(shown, hidden.Select(v => v.value).Where(v => v != "bannerhide=on").ToList());          // the tag is the only difference
        Assert.Contains("\"bannerhide=on\"", VehicleRigArgLine.RigArgLine(a));                               // one quoted token, like every tagged argument
        var values = hidden.Select(v => v.value).ToList();
        Assert.True(values.IndexOf("bannerhide=on") > values.FindIndex(v => v.StartsWith("banners=", StringComparison.Ordinal)));   // after the names it speaks of
        a.partTxFile = "C:/p/ship_parttx.txt";
        values = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        Assert.Equal(values.Count - 1, values.FindIndex(v => v.StartsWith("parttx=", StringComparison.Ordinal)));                     // parttx= stays last
        Assert.Equal(values.Count - 2, values.IndexOf("bannerhide=on"));
        a.bannersMarked = false;                                                                             // a ticked box with no banner marked says nothing
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("bannerhide=", StringComparison.Ordinal));
        a.bannersMarked = true; a.fast = true;                                                               // the fast path builds no Banner bone
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("bannerhide=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", 30, false)]                                   // every recipe before the box: the banners always shown
    [InlineData(",\"bannerHide\":true", 30, true)]
    [InlineData(",\"bannerHide\":false", 30, false)]
    [InlineData(",\"bannerHide\":null", 30, false)]
    [InlineData(",\"bannerHide\":1", 30, false)]                  // not a JSON boolean: shown, never a guess
    [InlineData(",\"bannerHide\":\"true\"", 30, false)]
    [InlineData(",\"bannerHide\":true", 17, false)]               // the box ticked and no part marked Banner: the field is read, no tag is sent
    public void A_recipe_names_the_hidden_banners_or_means_always_shown(string field, int role, bool tag)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + field + ",\"parts\":[{\"name\":\"Ensign\",\"verts\":8,\"role\":17},{\"name\":\"Streamer\",\"verts\":8,\"role\":" + role + "}]}");
        Assert.Equal(field == ",\"bannerHide\":true", r.args.bannerHide);
        Assert.Equal(tag, VehicleRigArgLine.RigArgv(WithNames(r.args)).Any(v => v.value == "bannerhide=on"));
    }

    /// <summary>The window holds the box in every place a recipe field lives - the field, the recipe, save, load, New model's
    /// reset and the argument filling -, draws it in the Deploy section, and asks the flag block and the fold gate of what
    /// rides the Flag bone, which a banner that is always shown does not.</summary>
    [Fact]
    public void The_window_carries_the_banner_box_through_save_load_reset_and_the_argument_line()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        Assert.Contains("[SerializeField] bool bannerHide = false;", window);
        Assert.Contains("public bool bannerHide = false;", window);                                                     // the recipe: absent key = false = always shown
        Assert.Contains("flagFoldFrames = flagFoldFrames, bannerHide = bannerHide, srcFile2 = srcFile2, model2Off = model2Off,", window);   // BuildRecipe
        Assert.Contains("bannersMarked = ActiveParts.Any(p => p.role == Role.Banner), bannerHide = bannerHide,", window);                   // RigArgsFromFields
        Assert.Contains("bannerHide = r.bannerHide;", window);                                                          // load
        Assert.Contains("sailSingleSided = false; rudderSingleSided = false; bannerHide = false;", window);             // New model: no previous recipe's box leaks
        Assert.Contains("bool RidesFlagBone(Role r) => r == Role.Flag || (bannerHide && r == Role.Banner);", window);
        // the Deploy section: the box, drawn for a marked banner and before the flag block it decides
        int section = window.IndexOf("if (Section(ref foldTrails, \"Deploy", StringComparison.Ordinal), gun = window.IndexOf("if (Section(ref foldGun,", StringComparison.Ordinal);
        int box = window.IndexOf("bannerHide = EditorGUILayout.ToggleLeft(new GUIContent(\"  Hide banners while moving\",", StringComparison.Ordinal);
        int flags = window.IndexOf("int deployFlags = ActiveParts.Count(p => RidesFlagBone(p.role));", StringComparison.Ordinal);
        Assert.True(section > 0 && section < box && box < flags && flags < gun);
        Assert.Contains("if (deployBanners > 0)", window.Substring(section, box - section));
        // Verify says which of the two it will be
        Assert.Contains("bannerHide ? $\"{nBanner} banner part(s) on the Banner bone under Flag\" : $\"{nBanner} banner part(s) on the Banner bone under the body\"", window);
        Assert.Contains("Always shown, in the same place on the model: no clip moves them on their own (Deploy: Hide banners while moving is off).", window);
    }

    /// <summary>The Gun section's "Roll back (fraction of tube)" and "Roll-back frames" (2026-12-28, user: "the unit need to move
    /// in game backwards and forward again like a real gun"): a fraction above 0 travels as rollback=&lt;permille&gt;|&lt;frames&gt;,
    /// whole numbers the script and its C# port read the same way; 0 - the default - sends nothing, so every recipe's line is
    /// the one it was.</summary>
    [Theory]
    [InlineData(0f, 96, null)]                    // the default: no tag
    [InlineData(-1f, 96, null)]
    [InlineData(float.NaN, 96, null)]
    [InlineData(0.0004f, 96, null)]               // rounds to no permille: no tag
    [InlineData(0.0006f, 96, "rollback=1|96")]
    [InlineData(1.47f, 130, "rollback=1470|130")]
    [InlineData(0.8f, 20, "rollback=800|20")]
    [InlineData(3f, 400, "rollback=3000|400")]
    [InlineData(9f, 4000, "rollback=3000|400")]   // the dial's ends: three tube lengths, 400 frames
    [InlineData(0.5f, 1, "rollback=500|8")]       // ... and eight frames
    public void The_rollback_tag_carries_whole_permille_and_frames_only_when_the_dial_is_up(float fraction, int frames, string tag)
    {
        var a = Sample(); a.partTxFile = "C:/p/gun_parttx.txt";
        var plain = VehicleRigArgLine.RigArgv(a).Select(v => v.value).ToList();
        a.rollBack = fraction; a.rollFrames = frames;
        var sent = VehicleRigArgLine.RigArgv(a);
        var tags = sent.Where(v => v.value.StartsWith("rollback=", StringComparison.Ordinal)).ToList();
        if (tag == null) { Assert.Empty(tags); Assert.Equal(plain, sent.Select(v => v.value).ToList()); return; }
        Assert.Equal((tag, true), Assert.Single(tags));                                                       // one quoted token
        Assert.Equal(plain, sent.Select(v => v.value).Where(v => v != tag).ToList());                         // the tag is the only difference
        var values = sent.Select(v => v.value).ToList();
        Assert.Equal(values.Count - 1, values.FindIndex(v => v.StartsWith("parttx=", StringComparison.Ordinal)));   // parttx= stays last
        Assert.Equal(values.Count - 2, values.IndexOf(tag));
        // the script's port reads back what was sent
        BlenderVehicleRig.RollBackOf(values, out int permille, out int f);
        Assert.Equal(tag, "rollback=" + permille + "|" + f);
        a.fast = true;                                                                                        // the fast path builds no bone
        Assert.DoesNotContain(VehicleRigArgLine.RigArgv(a), v => v.value.StartsWith("rollback=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", 0f, 96, null)]                                               // every recipe before the dial
    [InlineData(",\"rollBack\":1.47,\"rollFrames\":130", 1.47f, 130, "rollback=1470|130")]
    [InlineData(",\"rollBack\":0.8", 0.8f, 96, "rollback=800|96")]               // the frames' default
    [InlineData(",\"rollFrames\":50", 0f, 50, null)]                             // frames alone roll nothing
    [InlineData(",\"rollBack\":0.5,\"rollFrames\":2", 0.5f, 8, "rollback=500|8")]
    [InlineData(",\"rollBack\":null,\"rollFrames\":null", 0f, 96, null)]
    public void A_recipe_names_the_roll_back_or_means_none(string fields, float fraction, int frames, string tag)
    {
        var r = VehicleRigArgLine.RigArgsFromRecipe("{\"srcFile\":\"D:/m/a.glb\",\"outGlb\":\"D:/m/a_Spin.glb\",\"frames\":15,\"axisChoice\":0,\"minVerts\":1,\"degrees\":60.0" + fields + ",\"parts\":[{\"name\":\"Tube\",\"verts\":8,\"role\":7}]}");
        Assert.Equal(fraction, r.args.rollBack); Assert.Equal(frames, r.args.rollFrames);
        Assert.Equal(tag, VehicleRigArgLine.RigArgv(WithNames(r.args)).Select(v => v.value).SingleOrDefault(v => v.StartsWith("rollback=", StringComparison.Ordinal)));
    }

    /// <summary>The window holds the two dials in every place a recipe field lives - the fields, the recipe, save, load, New
    /// model's reset and the argument filling -, draws them in the Gun section after the barrel's recoil, and Verify says
    /// what Generate will do.</summary>
    [Fact]
    public void The_window_carries_the_roll_back_through_save_load_reset_and_the_argument_line()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        Assert.Contains("[SerializeField] float rollBack = 0f; [SerializeField] int rollFrames = VehicleLabRules.RollFramesDefault;", window);
        Assert.Contains("public float rollBack = 0f; public int rollFrames = VehicleLabRules.RollFramesDefault;", window);            // the recipe: absent keys = no roll-back
        Assert.Contains("recoilLead = recoilLead, rollBack = rollBack, rollFrames = VehicleLabRules.RollFrames(rollFrames),", window);  // BuildRecipe
        Assert.Contains("recoilLead = recoilLead, rollBack = rollBack, rollFrames = rollFrames, doubleSided = doubleSided,", window);   // RigArgsFromFields
        Assert.Contains("rollBack = Mathf.Clamp(r.rollBack, 0f, VehicleLabRules.RollBackMax); rollFrames = VehicleLabRules.RollFrames(r.rollFrames);", window);   // load
        Assert.Contains("recoilLead = 0; rollBack = 0f; rollFrames = VehicleLabRules.RollFramesDefault;", window);                     // New model: no previous recipe's roll leaks
        int gun = window.IndexOf("if (Section(ref foldGun,", StringComparison.Ordinal);
        int recoil = window.IndexOf("recoilDist = EditorGUILayout.Slider(new GUIContent(\"Recoil (fraction of tube)\",", StringComparison.Ordinal);
        int roll = window.IndexOf("rollBack = EditorGUILayout.Slider(new GUIContent(\"Roll back (fraction of tube)\",", StringComparison.Ordinal);
        int frames = window.IndexOf("rollFrames = EditorGUILayout.IntSlider(new GUIContent(\"Roll-back frames\",", StringComparison.Ordinal);
        Assert.True(gun > 0 && gun < recoil && recoil < roll && roll < frames);
        Assert.Contains("using (new EditorGUI.DisabledScope(recoilDist <= 0f && rollBack <= 0f))", window);     // the lead-in serves either
        Assert.Contains("rollBack > 0f ? $\"rolls back {rollBack:0.##} of tube\" : null", window);              // the section's header line
        Assert.Contains("if (rollBack > 0f && !FastPath) report.Add((nGun > 0", window);   // Verify: any gun part gives the span (a cradle alone too)
        Assert.Contains("else if (nGunParts == 0)", window.Substring(roll));
        Assert.Equal(96, VehicleLabRules.RollFramesDefault); Assert.Equal(3f, VehicleLabRules.RollBackMax);
    }

    // 2026-12-12: a ship with only its sails marked could not Generate - the gate asked for a spinner, an oar, wave rock,
    // geometry work or a sail WITH the fold box. Every role the mesh path builds a bone, a clip or a doubled mesh for opens
    // it now; every other role, and every role on the source-skeleton fast path, leaves it as it was.
    [Fact]
    public void A_role_the_rig_builds_something_for_opens_the_Generate_gate_on_the_mesh_path_only()
    {
        var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
        var roleNames = System.Text.RegularExpressions.Regex.Match(window, @"enum Role \{([^}]*)\}").Groups[1].Value.Split(',').Select(x => x.Trim()).ToArray();
        Assert.Equal(31, roleNames.Length);
        var opens = new[] { "Sail", "Flag", "Banner", "Rudder", "Trail", "Turret", "Gun", "Muzzle", "Cradle" };
        Assert.All(opens, name => Assert.Contains(name, roleNames));
        for (int role = 0; role < roleNames.Length; role++)
        {
            Assert.True(opens.Contains(roleNames[role]) == VehicleRigArgLine.IsRigWorkAlone(role, false), roleNames[role] + " on the mesh path");
            Assert.False(VehicleRigArgLine.IsRigWorkAlone(role, true), roleNames[role] + " on the fast path");
        }
        // the window's gate asks the rule, on the mesh path's side of the gate
        Assert.Contains("bool roleWork = list.Any(x => VehicleRigArgLine.IsRigWorkAlone((int)x.role, FastPath, !rudderSingleSided));", window);
        Assert.Matches(@": \(wheels > 0 \|\| [^;\n]*\|\| roleWork \|\|", window);
        // the user's rule (2026-12-12): "whenever something becomes double sided, the generate button should become available".
        // Every role whose dial row shows the role's own doubling box (ticked unless the user unticks it, 2026-12-18) opens the
        // gate while it doubles; a new such role must join the list
        var roleDoubled = System.Text.RegularExpressions.Regex.Matches(window, @"= !RoleDoubledBox\(!\w+, ""(\w+)"",")
            .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(new[] { "Sail", "Rudder" }, roleDoubled);
        Assert.All(roleDoubled, name => Assert.True(VehicleRigArgLine.IsRigWorkAlone(Array.IndexOf(roleNames, name), false), name));
        // unticked, nothing becomes double sided: a Rudder then builds nothing and no longer opens the gate on its own; a Sail
        // still does (its bone and the Furl stance), and no other role's answer depends on the Rudder's box
        for (int role = 0; role < roleNames.Length; role++)
            Assert.True((opens.Contains(roleNames[role]) && roleNames[role] != "Rudder") == VehicleRigArgLine.IsRigWorkAlone(role, false, false), roleNames[role] + " with the Rudder box unticked");
        Assert.False(VehicleRigArgLine.IsRigWorkAlone(Array.IndexOf(roleNames, "Rudder"), true, false));
        // the button and Verify ask ONE gate: Verify never calls a model idle that the button would generate
        Assert.Contains("var gate = Gate(list);", window); Assert.Contains("var gate = Gate(vlist);", window);
        Assert.Contains("if (gate.refusal != null) { report.Add((\"✗ Generate unavailable: \" + gate.refusal, null)); warn = true; }", window);
        Assert.Contains("gate.refusal ?? \"Generates the rig, actions, GLB and preview", window);
        // Verify's raw counts: the in-process probe hands each part's triangles and estimated quads over, -1 stays "not counted"
        Assert.Contains("probeCounts[part.Name] = (part.Mesh.Tris.Length / 3, QuadEstimate.EstimateQuads(part.Mesh.Tris));", window);
        Assert.Contains("int uncounted = raw.Count(p => !rawCounts.ContainsKey(p.name));", window);
        // the counts stay out of the Part, which the recipe saves: a mere Probe must not make an untouched recipe read as unsaved.
        // They are set at the probe's swap and emptied where the part list is replaced by a recipe or a new model
        string partClass = System.Text.RegularExpressions.Regex.Match(window, @"\[Serializable\] class Part \{.*?scale = Vector3\.one; \}", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        Assert.NotEqual("", partClass); Assert.DoesNotContain("tris", partClass); Assert.DoesNotContain("quads", partClass);
        Assert.Contains("SetRawCounts(probeCounts);", window);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(window, @"autoReprobeBlockers\.Clear\(\); SetRawCounts\(null\);").Count);
    }

}
