using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The Vehicle Lab's stdout contract with vehicle_rig.py (editor/EditorRules.cs: VehicleLabRules). Two silent
    // failures before 2026-09-14: a '|' in a part name shifted every field and the row vanished; the parser
    // hard-capped at 8 fields, so the NEXT field added to the script would have emptied the Lab with no log.
    public class VehicleLabRulesTests
    {
        [Fact]
        public void A_recipe_is_listed_under_the_first_folder_below_what_all_sources_share()
        {
            var got = VehicleLabRules.SourceFolders(new[] {
                "D:/3DModels/Bradley/FBX/Bredley_Low.fbx", "D:/3DModels/Rah66/rah66.glb", "d:\\3dmodels\\SS Romanic\\a.glb", "", null });
            Assert.Equal(new[] { "Bradley", "Rah66", "SS Romanic", "", "" }, got);
        }

        [Fact]
        public void A_lone_source_or_one_in_the_shared_folder_gets_its_own_folder_name()
        {
            Assert.Equal(new[] { "FBX" }, VehicleLabRules.SourceFolders(new[] { "D:/3DModels/Bradley/FBX/Bredley_Low.fbx" }));
            Assert.Equal(new[] { "3DModels", "Rah66" }, VehicleLabRules.SourceFolders(new[] { "D:/3DModels/loose.glb", "D:/3DModels/Rah66/rah66.glb" }));
            Assert.Equal(new[] { "" }, VehicleLabRules.SourceFolders(new[] { "bare.glb" }));
        }

        [Theory]
        [InlineData(false, false, false, true, false, true)]
        [InlineData(false, false, false, false, false, false)]
        [InlineData(false, true, false, false, false, true)]
        [InlineData(false, false, true, false, false, true)]
        [InlineData(false, false, false, false, true, true)]
        [InlineData(true, true, true, true, true, false)]
        public void Geometry_only_generation_includes_Two_sided_and_excludes_the_fast_path(
            bool fast, bool facing, bool flip, bool twoSided, bool reduce, bool expected)
            => Assert.Equal(expected, VehicleLabRules.HasGeometryWork(fast, facing, flip, twoSided, reduce));

        [Theory]
        [InlineData(false, false, false)][InlineData(false, true, false)]
        [InlineData(true, false, false)][InlineData(true, true, true)]
        public void A_Two_sided_fast_path_job_is_refused_instead_of_reporting_a_successful_no_op(bool fast, bool marked, bool refused)
            => Assert.Equal(refused, VehicleLabRules.TwoSidedFastPathRefusal(fast, marked) != null);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string link, string existing, System.IntPtr reserved);

        [Fact]
        public void Generate_refuses_filesystem_aliases_and_allows_distinct_files()
        {
            if (System.Environment.OSVersion.Platform != System.PlatformID.Win32NT) return;
            string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "haf-source-guard-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(dir);
            string source = System.IO.Path.Combine(dir, "source.glb"), alias = System.IO.Path.Combine(dir, "alias.glb"), other = System.IO.Path.Combine(dir, "other.glb");
            try
            {
                System.IO.File.WriteAllText(source, "SOURCE"); System.IO.File.WriteAllText(other, "OTHER");
                Assert.True(CreateHardLink(alias, source, System.IntPtr.Zero));
                Assert.Contains("raw model through a filesystem alias", VehicleLabSourceGuard.Refusal(source, "", alias));
                Assert.Contains("second model through a filesystem alias", VehicleLabSourceGuard.Refusal(other, source, alias));
                Assert.Null(VehicleLabSourceGuard.Refusal(source, "", other));
                var args = VehicleRigArgLine.RigArgv(new VehicleRigArgs { srcFile = source, outGlb = alias, frames = 24,
                    namesFiles = VehicleRigArgLine.NamesRoles.ToDictionary(role => role, role => "") }).Select(x => x.value).ToArray();
                var result = BlenderVehicleRigInProcess.Run(args);
                Assert.False(result.Written); Assert.Null(result.UseBlender);
                Assert.Contains("filesystem alias", result.Error);
                Assert.Equal("SOURCE", System.IO.File.ReadAllText(source));
            }
            finally
            {
                foreach (string file in new[] { alias, source, other }) if (System.IO.File.Exists(file)) System.IO.File.Delete(file);
                System.IO.Directory.Delete(dir);
            }
        }
        // ---- per-part placement lines (2026-09-20): name|ox,oy,oz|sx,sy,sz, split from the RIGHT on both sides ----
        [Fact]
    public void A_cut_part_finds_its_parents_nearest_first()
    {
        Assert.Equal(new[] { "Material2_3" }, VehicleLabRules.ParentNames("Material2_3_Part_001").ToArray());
        Assert.Equal(new[] { "Hull" }, VehicleLabRules.ParentNames("Hull_CutA").ToArray());
        Assert.Equal(new[] { "Hull_CutB", "Hull" }, VehicleLabRules.ParentNames("Hull_CutB_Part_002").ToArray());
        Assert.Empty(VehicleLabRules.ParentNames("Material2"));     // no tail to peel: "2" is part of the name
        Assert.Empty(VehicleLabRules.ParentNames("Hull_2"));      // a bare number is no ancestry: Hull and Hull_2 may be two parts (review of PR #85, third round)
        Assert.Empty(VehicleLabRules.ParentNames(""));
    }

    [Fact]
    public void A_split_child_past_999_still_finds_its_parent()
    {
        // the Split's D3 numbering grows a fourth digit past 999 (the Sirius bow: 4,471 islands at no merge)
        Assert.Equal(new[] { "Bow" }, VehicleLabRules.ParentNames("Bow_Part_1000").ToArray());
        Assert.Equal(new[] { "Bow" }, VehicleLabRules.ParentNames("Bow_Part_4471").ToArray());
        Assert.Equal(new[] { "Bow_CutA", "Bow" }, VehicleLabRules.ParentNames("Bow_CutA_Part_1234").ToArray());
        Assert.Empty(VehicleLabRules.ParentNames("Bow_Part_12"));   // fewer than three digits was never a Split name
    }

    [Fact]
        public void Placement_line_round_trips_and_keeps_a_pipe_in_the_name()
        {
            string line = VehicleLabRules.PartPlacementLine("Fused_F|boat", 0f, -1.25f, 0.5f, 1f, 1f, 0.75f);
            Assert.Equal("Fused_F|boat|0,-1.25,0.5|1,1,0.75", line);
            Assert.True(VehicleLabRules.TryParsePartPlacementLine(line, out string name, out float[] off, out float[] scl));
            Assert.Equal("Fused_F|boat", name);
            Assert.Equal(new[] { 0f, -1.25f, 0.5f }, off);
            Assert.Equal(new[] { 1f, 1f, 0.75f }, scl);
        }

        [Fact]
        public void Placement_line_is_invariant_culture_and_rejects_a_broken_triple()
        {
            var prev = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.Equal("W|0.5,0,0|1,1,1", VehicleLabRules.PartPlacementLine("W", 0.5f, 0f, 0f, 1f, 1f, 1f));   // never "0,5"
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = prev; }
            Assert.False(VehicleLabRules.TryParsePartPlacementLine("W|0.5,0|1,1,1", out _, out _, out _));    // a pair is not a triple
            Assert.False(VehicleLabRules.TryParsePartPlacementLine("no separators here", out _, out _, out _));
            Assert.False(VehicleLabRules.TryParsePartPlacementLine("|0,0,0|1,1,1", out _, out _, out _));      // empty name
        }

        static VehicleLabRules.PartRow Parse(string line)
        {
            Assert.True(VehicleLabRules.TryParsePartLine(line, out var row, out string why), why);
            return row;
        }

        [Fact]
        public void Five_field_RIGBONE_and_the_growing_PART_shapes_all_parse()
        {
            var rb = Parse("RIGBONE|Bone_L|40|1,2,3|4,5,6");
            Assert.Equal("RIGBONE", rb.Kind); Assert.Equal("Bone_L", rb.Name); Assert.Equal(40, rb.Verts);
            Assert.Equal(new[] { 1f, 2f, 3f }, rb.Center); Assert.Equal(new[] { 4f, 5f, 6f }, rb.Size);
            Assert.Equal(-1, rb.Vis); Assert.Equal("", rb.Bone); Assert.Equal(-1, rb.Flip);

            var p5 = Parse("PART|Deck|120|1,2,3|4,5,6");
            Assert.Equal(-1, p5.Vis);
            var p6 = Parse("PART|Deck|120|1,2,3|4,5,6|1");
            Assert.Equal(1, p6.Vis);
            var p7 = Parse("PART|Deck|120|1,2,3|4,5,6|0|Hull_bone ");
            Assert.Equal(0, p7.Vis); Assert.Equal("Hull_bone", p7.Bone);
            var p8 = Parse("PART|Deck|120|1,2,3|4,5,6|1|Hull_bone|1");
            Assert.Equal(1, p8.Flip);
        }

        [Fact]
        public void A_pipe_inside_the_part_name_folds_back_into_the_name()
        {
            var p = Parse("PART|Deck|Aft|120|1,2,3|4,5,6|1|Hull_bone|0");   // 9 tokens: the name is "Deck|Aft"
            Assert.Equal("Deck|Aft", p.Name);
            Assert.Equal(120, p.Verts); Assert.Equal(1, p.Vis); Assert.Equal("Hull_bone", p.Bone); Assert.Equal(0, p.Flip);

            var rb = Parse("RIGBONE|L|R|40|1,2,3|4,5,6");
            Assert.Equal("L|R", rb.Name); Assert.Equal(40, rb.Verts);
        }

        [Fact]
        public void A_ninth_genuine_field_is_rejected_loudly_not_swallowed()
        {
            // the script grows a column: the fold puts "Deck|120" in the name and "1,2,3" where verts should be
            Assert.False(VehicleLabRules.TryParsePartLine("PART|Deck|120|1,2,3|4,5,6|1|Hull_bone|0|7", out _, out string why));
            Assert.NotNull(why);
            Assert.Contains("verts", why);
            Assert.Contains("new column", why);
        }

        [Fact]
        public void Malformed_rows_are_rejected_with_a_reason_and_non_rows_are_skipped_silently()
        {
            Assert.False(VehicleLabRules.TryParsePartLine("PART|Deck|120|1,2,3", out _, out string tooShort));
            Assert.Contains("expected 5..8", tooShort);
            Assert.False(VehicleLabRules.TryParsePartLine("PART|Deck|120|1,2|4,5,6", out _, out string badCentre));
            Assert.Contains("centre", badCentre);
            Assert.False(VehicleLabRules.TryParsePartLine("PART|Deck|x|1,2,3|4,5,6", out _, out string badVerts));
            Assert.Contains("verts", badVerts);

            Assert.False(VehicleLabRules.TryParsePartLine("VEHICLE timing: reduce 3.1s", out _, out string notARow));
            Assert.Null(notARow);
            Assert.False(VehicleLabRules.TryParsePartLine("", out _, out string blank));
            Assert.Null(blank);
        }

        [Fact]
        public void Nan_in_a_coordinate_becomes_zero_instead_of_killing_the_row()
        {
            var p = Parse("PART|Shard|3|nan,1.5,2|nan,nan,nan");
            Assert.Equal(0f, p.Center[0]); Assert.Equal(1.5f, p.Center[1]);
            Assert.Equal(new[] { 0f, 0f, 0f }, p.Size);
        }

        // ---- FlatShare: exact name first, then digits-only ".NNN" aliases, else unmeasurable ----

        static readonly Dictionary<string, double> Area = new Dictionary<string, double>
        {
            ["Hull"] = 10, ["Hull.001"] = 10, ["Hull.002"] = 30, ["Hull.abc"] = 100, ["Hullx.001"] = 100, ["Deck.001"] = 4, ["Deck.002"] = 4,
        };
        static readonly Dictionary<string, double> Level = new Dictionary<string, double>
        {
            ["Hull"] = 5, ["Hull.001"] = 10, ["Hull.002"] = 0, ["Hull.abc"] = 100, ["Hullx.001"] = 100, ["Deck.001"] = 4, ["Deck.002"] = 2,
        };

        [Fact]
        public void Exact_name_wins_over_its_aliases()
            => Assert.Equal(0.5f, VehicleLabRules.FlatShare("Hull", Area, Level));   // 5/10, NOT (5+10+0)/(10+10+30)

        [Fact]
        public void Digits_only_aliases_merge_when_the_exact_name_is_absent()
            => Assert.Equal(0.75f, VehicleLabRules.FlatShare("Deck", Area, Level));   // (4+2)/(4+4)

        [Fact]
        public void Non_digit_suffixes_and_longer_stems_do_not_merge()
        {
            Assert.Equal(-1f, VehicleLabRules.FlatShare("Hul", Area, Level));        // "Hull" is not "Hul.<digits>": the '.' must follow the whole stem
            Assert.Equal(1f, VehicleLabRules.FlatShare("Hullx", Area, Level));       // "Hullx.001" belongs to "Hullx" (100/100) — and never leaked into "Hull" above
            var onlyAbc = new Dictionary<string, double> { ["Hull.abc"] = 100 };
            Assert.Equal(-1f, VehicleLabRules.FlatShare("Hull", onlyAbc, onlyAbc));   // ".abc" never merges (review P2: the old strip ate it)
        }

        [Fact]
        public void Unknown_or_unmeasured_parts_are_minus_one_so_the_filter_passes_them()
        {
            Assert.Equal(-1f, VehicleLabRules.FlatShare("Mast", Area, Level));
            Assert.Equal(-1f, VehicleLabRules.FlatShare("Hull", null, null));
            var zeroArea = new Dictionary<string, double> { ["Hull"] = 0 };
            Assert.Equal(-1f, VehicleLabRules.FlatShare("Hull", zeroArea, zeroArea));
        }
        // ---- second-model scale, per axis (2026-09-21; user: "what I meant by scale is Scale X, Scale Y, Scale Z") ----
        [Fact]
        public void Merge2_scale_field_carries_three_axes_invariantly()
        {
            Assert.Equal("0.5,2,1.25", VehicleLabRules.Merge2ScaleField(0.5f, 2f, 1.25f));
            // the unit-factor case "0.###" once rounded to a literal 0
            Assert.Equal("0.0004,0.0004,0.0004", VehicleLabRules.Merge2ScaleField(0.0004f, 0.0004f, 0.0004f));
            var prev = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("nl-NL");
                Assert.Equal("0.5,1.5,2.5", VehicleLabRules.Merge2ScaleField(0.5f, 1.5f, 2.5f));   // never "0,5" — the comma is the separator
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = prev; }
        }

        [Fact]
        public void Merge2_scale_field_refuses_collapse_and_mirror_per_component()
        {
            // zero flattens the model, a negative component mirrors it (reversed winding, baked inside out);
            // only the bad component falls back, the others keep what was typed
            Assert.Equal("1,1,3", VehicleLabRules.Merge2ScaleField(0f, -2f, 3f));
            Assert.Equal("1,1,1", VehicleLabRules.Merge2ScaleField(float.NaN, float.PositiveInfinity, float.NegativeInfinity));
        }

        [Fact]
        public void An_old_recipe_keeps_its_uniform_scale_on_all_three_axes()
        {
            // written before the change: legacy 0.01, no per-axis key -> the DTO initializer (1,1,1)
            Assert.Equal(new[] { 0.01f, 0.01f, 0.01f }, VehicleLabRules.Model2ScaleOnLoad(0.01f, 1f, 1f, 1f));
        }

        [Fact]
        public void A_new_recipe_is_simply_its_per_axis_value()
        {
            // written after the change: legacy is always saved as 1
            Assert.Equal(new[] { 0.5f, 2f, 1.25f }, VehicleLabRules.Model2ScaleOnLoad(1f, 0.5f, 2f, 1.25f));
        }

        [Fact]
        public void A_hand_edited_zero_in_a_recipe_never_collapses_the_model()
        {
            Assert.Equal(new[] { 1f, 1f, 3f }, VehicleLabRules.Model2ScaleOnLoad(0f, 0f, -4f, 3f));
            // Vector3 absent from a JsonUtility recipe can also arrive as (0,0,0) if the initializer is ever lost
            Assert.Equal(new[] { 0.01f, 0.01f, 0.01f }, VehicleLabRules.Model2ScaleOnLoad(0.01f, 0f, 0f, 0f));
        }

        // ---- the source guard (review 2026-09-27): Generate never writes over a source model ----
        [Fact]
        public void Generate_refuses_an_output_that_is_a_source_model()
        {
            string raw = "C:/Models/tank.glb", second = "C:/Models/turret.glb";
            Assert.Contains("raw model itself", VehicleLabRules.SourceGuardRefusal(raw, second, "C:/Models/tank.glb"));
            Assert.Contains("raw model itself", VehicleLabRules.SourceGuardRefusal(raw, "", @"c:\models\TANK.glb"));   // the same file, spelled differently
            Assert.Contains("second model itself", VehicleLabRules.SourceGuardRefusal(raw, second, "C:/Models/sub/../turret.glb"));
            Assert.Contains("preview FBX", VehicleLabRules.SourceGuardRefusal("C:/Models/Tank_preview.fbx", "", "C:/Models/Tank_preview.fbx", "preview FBX"));
        }

        [Fact]
        public void Generate_lets_a_new_output_through()
        {
            Assert.Null(VehicleLabRules.SourceGuardRefusal("C:/Models/tank.glb", "", "C:/Models/tank_rig.glb"));
            Assert.Null(VehicleLabRules.SourceGuardRefusal("C:/Models/tank.glb", null, ""));                  // no output yet: the run says so
            Assert.Null(VehicleLabRules.SourceGuardRefusal("C:/Models/tank.glb", "  ", "C:/Models/tank_rig.glb"));   // no second model
            Assert.Null(VehicleLabRules.SourceGuardRefusal("C:/Models/ta\0nk.glb", "", "C:/Models/tank_rig.glb"));  // malformed: not this guard's verdict
        }

        // THE RE-FUSED GALLEY (2026-11-25): the report's own lines, cut from khelandion_2_split_fused.glb.fuse-report.txt.
        const string GalleyReport =
            "Model Workshop fuse report\r\nsource: D:/3DModels/Khalandion/khelandion_2_split.glb\r\noutput: D:/3DModels/Khalandion/khelandion_2_split_fused.glb\r\ngroups: 15\r\n\r\n" +
            "== group O — 3 part(s)\r\nparts: Object_24, Object_25, Object_26\r\n" +
            "Fused 3 part(s) -> 'Fused_O_Object_24': 26130 -> 25644 verts (seams welded within 0 = 0‰ of 10); islands 192 -> 192\r\n" +
            "rewound by part: Object_24 0/8640; Object_25 0/11328; Object_26 0/7680\r\n  1144 faces (parts: Object_24 ×9)\r\n\r\n" +
            "== group B — 3 part(s)\r\nparts: Object_13, Object_21, Object_20_Part_003\r\n" +
            "Fused 3 part(s) -> 'Fused_B_Object_13': 295026 -> 138357 verts\r\n\r\n" +
            "== group Q — 2 part(s)\r\nparts: Object_90, Object_91\r\n" +
            "Fused 2 part(s) -> 'Fused_Q_Object_90': 10 -> 8 verts\r\n";

        [Fact]
        public void A_fuse_report_names_each_fused_part_with_its_members()
        {
            var g = VehicleLabRules.FuseReportGroups(GalleyReport);
            Assert.Equal(new[] { "Fused_B_Object_13", "Fused_O_Object_24", "Fused_Q_Object_90" }, g.Keys.OrderBy(k => k).ToArray());
            Assert.Equal(new[] { "Object_24", "Object_25", "Object_26" }, g["Fused_O_Object_24"]);
            Assert.Equal(new[] { "Object_13", "Object_21", "Object_20_Part_003" }, g["Fused_B_Object_13"]);
            Assert.Empty(VehicleLabRules.FuseReportGroups("parts: a, b\nFused 2 part(s) -> 'X'\n"));   // no group header: not a group
            Assert.Empty(VehicleLabRules.FuseReportGroups(null));
        }

        static VehicleLabRules.RoleList L(int role, int minute, params string[] names)
            => new VehicleLabRules.RoleList { Role = role, Written = new System.DateTime(2026, 11, 25, 20, minute, 0, System.DateTimeKind.Utc), Names = names };
        static readonly System.DateTime OutputWritten = new System.DateTime(2026, 11, 25, 20, 30, 15, System.DateTimeKind.Utc);

        [Fact]
        public void The_last_Generate_s_lists_name_the_roles_and_a_name_in_two_lists_decides_nothing()
        {
            var got = VehicleLabRules.LastGenerateRoles(new[] {
                L(13, 0, "Fused_O_Object_24", "", "  "),
                L(14, 0, "Fused_Z_Object_6 ", "Torn"),
                L(3, 0, "Torn", "Torn"),
                L(3, 0, "Torn"),   // a third list cannot bring a torn name back
                new VehicleLabRules.RoleList { Role = 4, Written = new System.DateTime(2026, 11, 25, 20, 0, 0, System.DateTimeKind.Utc), Names = null },
            }, 4, OutputWritten);
            Assert.Equal(2, got.Count);
            Assert.Equal(13, got["Fused_O_Object_24"]);
            Assert.Equal(14, got["Fused_Z_Object_6"]);
            Assert.False(got.ContainsKey("Torn"));
        }

        [Fact]
        public void A_Default_list_an_earlier_Generate_left_is_not_read()
        {
            // Generate writes the Default list only at a Default dial above 0: a bake at dial 0 leaves the older one in place
            var stale = VehicleLabRules.LastGenerateRoles(new[] { L(14, 30, "Fused_Z_Object_6"), L(4, 10, "Fused_Z_Object_6", "Fused_B_Object_13") }, 4, OutputWritten);
            Assert.Equal(14, stale["Fused_Z_Object_6"]);       // not torn by the old list
            Assert.False(stale.ContainsKey("Fused_B_Object_13"));
            var same = VehicleLabRules.LastGenerateRoles(new[] { L(14, 30, "Fused_Z_Object_6"), L(4, 30, "Fused_B_Object_13") }, 4, OutputWritten);
            Assert.Equal(4, same["Fused_B_Object_13"]);        // written by the same Generate: read
            var alone = VehicleLabRules.LastGenerateRoles(new[] { L(4, 10, "Fused_B_Object_13") }, 4, OutputWritten);
            Assert.Equal(4, alone["Fused_B_Object_13"]);       // nothing newer to be stale against
        }

        [Fact]
        public void A_Default_list_from_a_quick_previous_Generate_is_stale()
        {
            const string part = "Fused_A_Deck";
            var current = L(14, 30, part);
            var stale = L(4, 30, part, "Only in the old bake");
            stale.Written = current.Written.AddSeconds(-10);

            var roles = VehicleLabRules.LastGenerateRoles(new[] { current, stale }, 4, OutputWritten);

            Assert.Equal(14, roles[part]);
            Assert.False(roles.ContainsKey("Only in the old bake"));
        }

        [Fact]
        public void Lists_newer_than_the_output_cannot_supply_roles_from_the_last_successful_Generate()
        {
            const string part = "Fused_A_Deck";
            var stale = L(14, 30, part);
            var failed = L(3, 31, part);
            Assert.Empty(VehicleLabRules.LastGenerateRoles(new[] { stale, failed }, 4, OutputWritten));
            Assert.Equal(14, VehicleLabRules.LastGenerateRoles(new[] { stale }, 4, OutputWritten)[part]);
            Assert.Equal(3, VehicleLabRules.LastGenerateRoles(new[] { failed }, 4, failed.Written)[part]);
        }

        [Fact]
        public void An_explicit_Default_survives_Probe_even_if_the_parent_has_a_marked_role()
        {
            const int Default = 4, Oar = 13;
            var roles = new Dictionary<string, int> { { "Oar", Oar }, { "Oar_Part_001", Default }, { "Sail", Default } };
            Assert.Equal(Default, VehicleLabRules.ProbeSessionRole("Oar_Part_001", roles, Default));
            Assert.Equal(Oar, VehicleLabRules.ProbeSessionRole("Oar_Part_002", roles, Default));
            Assert.Equal(Default, VehicleLabRules.ProbeSessionRole("Sail", roles, Default));
            Assert.Null(VehicleLabRules.ProbeSessionRole("Sail_Part_001", roles, Default));
        }

        [Fact]
        public void A_member_name_with_a_comma_or_a_fused_name_with_a_quote_is_read_whole()
        {
            const string report = "== group A — 3 part(s)\nparts: Rope, long, Mast, Hull\nFused 3 part(s) -> 'Fused_A_Captain's oar': 10 -> 8 verts\n";
            var known = new[] { "Rope, long", "Rope", "Mast", "Hull" };
            var g = VehicleLabRules.FuseReportGroups(report, known);
            Assert.Equal(new[] { "Rope, long", "Mast", "Hull" }, g["Fused_A_Captain's oar"]);
            Assert.Empty(VehicleLabRules.FuseReportGroups(report));   // four tokens cannot stand for three members unaided
        }

        [Fact]
        public void The_report_count_keeps_two_members_separate_even_if_the_session_has_a_comma_name()
        {
            const string fused = "Fused_A_Captain': 10 years";
            string report = "== group A — 2 part(s)\nparts: Deck, Mast\nFused 2 part(s) -> '" + fused + "': 20 -> 16 verts\n";
            var session = new Dictionary<string, int> { { "Deck", 16 }, { "Mast", 16 }, { "Deck, Mast", 3 } };
            var groups = VehicleLabRules.FuseReportGroups(report, session.Keys);
            Assert.Equal(new[] { "Deck", "Mast" }, groups[fused]);
            Assert.Equal(16, Assert.Single(VehicleLabRules.RecoverFreshRoles(new[] { fused }, null, groups, session, 4, out _)).Role);
        }

        [Fact]
        public void A_member_the_session_never_listed_votes_with_the_part_it_was_cut_from()
        {
            const int Default = 4, Ignore = 3, Structure = 16;
            var groups = new Dictionary<string, string[]> { { "Fused_B_Object_12_Part_005", new[] { "Object_12_Part_005", "Object_12_Part_006", "Object_21" } } };
            var session = new Dictionary<string, int> { { "Object_12", Ignore }, { "Object_21", Structure } };
            var got = VehicleLabRules.RecoverFreshRoles(new[] { "Fused_B_Object_12_Part_005" }, null, groups, session, Default, out var undecided);
            Assert.Empty(got);   // the Ignored parent's children disagree with Structure: not decided for the user
            Assert.Equal(2, Assert.Single(undecided).MemberRoles[Ignore]);
        }

        [Fact]
        public void A_part_new_to_the_session_takes_the_last_Generate_s_role_else_its_members_one_role()
        {
            const int Default = 4, Ignore = 3, Oar = 13, Structure = 16, Rigging = 15;
            var groups = VehicleLabRules.FuseReportGroups(GalleyReport);
            var session = new Dictionary<string, int> {
                { "Object_24", Oar }, { "Object_25", Oar }, { "Object_26", Oar },
                { "Object_13", Ignore }, { "Object_21", Structure }, { "Object_20_Part_003", Structure },
                { "Object_90", Default }, { "Object_91", Default },
            };
            // no Generate yet: the oars come back from their members, the mixed hull group is named, the all-Default group decides nothing
            var got = VehicleLabRules.RecoverFreshRoles(new[] { "Fused_O_Object_24", "Fused_B_Object_13", "Fused_Q_Object_90", "Unrelated" },
                null, groups, session, Default, out var undecided);
            Assert.Single(got);
            Assert.Equal(("Fused_O_Object_24", Oar, "fuse group"), (got[0].Name, got[0].Role, got[0].From));
            Assert.Single(undecided);
            Assert.Equal("Fused_B_Object_13", undecided[0].Name);
            Assert.Equal(1, undecided[0].MemberRoles[Ignore]);
            Assert.Equal(2, undecided[0].MemberRoles[Structure]);

            // a member the session never listed does not vote: one listed Structure member decides the group
            var partial = new Dictionary<string, int> { { "Object_21", Structure } };
            var got2 = VehicleLabRules.RecoverFreshRoles(new[] { "Fused_B_Object_13" }, null, groups, partial, Default, out var und2);
            Assert.Equal(Structure, Assert.Single(got2).Role);
            Assert.Empty(und2);

            // the last Generate's record wins over the members (a made-up bake: the group baked as Rigging)
            var last = new Dictionary<string, int> { { "Fused_B_Object_13", Rigging }, { "Fused_Q_Object_90", Default } };
            var got3 = VehicleLabRules.RecoverFreshRoles(new[] { "Fused_O_Object_24", "Fused_B_Object_13", "Fused_Q_Object_90" },
                last, groups, session, Default, out var und3);
            Assert.Equal(new[] { ("Fused_O_Object_24", Oar, "fuse group"), ("Fused_B_Object_13", Rigging, "last Generate"), ("Fused_Q_Object_90", Default, "last Generate") },
                got3.Select(r => (r.Name, r.Role, r.From)).ToArray());
            Assert.Empty(und3);
        }

        static VehicleLabRules.SourceFileState Src(string label, string path, long ticks, long len, bool exists = true)
            => new VehicleLabRules.SourceFileState { Label = label, Path = path, Exists = exists, WriteTicksUtc = ticks, Length = len };

        [Fact]
        public void An_unprobed_session_or_an_unchanged_source_is_not_stale()
        {
            string stamp = VehicleLabRules.SourceStamp(new[] { Src("Raw model", "D:/3DModels/T/skarv_fused.glb", 638_999_000_000_000_000, 1876228) });
            Assert.Null(VehicleLabRules.ProbeStaleReason("", stamp));     // a loaded recipe / new model: nothing was probed
            Assert.Null(VehicleLabRules.ProbeStaleReason(null, stamp));
            Assert.Null(VehicleLabRules.ProbeStaleReason(stamp, stamp));
            // the same file spelled with the other slash and case is the same file
            string respelled = VehicleLabRules.SourceStamp(new[] { Src("Raw model", "d:\\3dmodels\\T\\SKARV_fused.glb ", 638_999_000_000_000_000, 1876228) });
            Assert.Null(VehicleLabRules.ProbeStaleReason(stamp, respelled));
        }

        [Fact]
        public void A_rewritten_renamed_added_or_removed_source_is_stale_and_says_which()
        {
            var raw = Src("Raw model", "D:/m/a.glb", 638_999_000_000_000_000, 100);
            string probed = VehicleLabRules.SourceStamp(new[] { raw });
            // the Skarv: the Fuser rewrote the Raw model (a new write time; the size may or may not move)
            string rewritten = VehicleLabRules.SourceStamp(new[] { Src("Raw model", "D:/m/a.glb", 639_000_000_000_000_000, 100) });
            Assert.Contains("the Raw model was rewritten at", VehicleLabRules.ProbeStaleReason(probed, rewritten));
            string resized = VehicleLabRules.SourceStamp(new[] { Src("Raw model", "D:/m/a.glb", 638_999_000_000_000_000, 101) });
            Assert.Contains("the Raw model was rewritten", VehicleLabRules.ProbeStaleReason(probed, resized));
            Assert.Contains("the Raw model now names another file",
                VehicleLabRules.ProbeStaleReason(probed, VehicleLabRules.SourceStamp(new[] { Src("Raw model", "D:/m/b.glb", 638_999_000_000_000_000, 100) })));
            Assert.Contains("the Raw model is no longer on disk",
                VehicleLabRules.ProbeStaleReason(probed, VehicleLabRules.SourceStamp(new[] { Src("Raw model", "D:/m/a.glb", 0, 0, exists: false) })));
            string withSecond = VehicleLabRules.SourceStamp(new[] { raw, Src("Second model", "D:/m/s.glb", 638_999_000_000_000_000, 5) });
            Assert.Equal("the source changed since Probe: a Second model was added", VehicleLabRules.ProbeStaleReason(probed, withSecond));
            Assert.Equal("the source changed since Probe: the Second model was removed", VehicleLabRules.ProbeStaleReason(withSecond, probed));
        }

        [Fact]
        public void A_marking_carries_by_name_by_split_child_or_by_renamed_group_and_the_rest_is_named()
        {
            var roles = new Dictionary<string, string>
            {
                ["Fused_P_Material2_11"] = "Wheel",      // the Skarv: re-fused as Fused_P_Material2_11_Part_001, a split child inherits it
                ["Fused_Y_Object_1722"] = "Turret",      // a renamed fused group: Probe migrated it
                ["Hull"] = "Body",                       // still a part
                ["Fused_Q_Gone"] = "Rotor",              // nothing on the new file
            };
            var placed = new[] { "Fused_P_Material2_11", "Fused_Y_Object_1722", "Mast" };
            var now = new[] { "Fused_P_Material2_11_Part_001", "Fused_Y_Object_1740", "Hull" };
            var sources = new[] { "Fused_P_Material2_11", "Fused_Y_Object_1722", "Hull" };
            var lost = VehicleLabRules.MarksNotCarried(roles, placed, sources, now, new[] { "Fused_Y_Object_1722" });
            // a placement is not inherited by a split child (Probe restores it by exact name only), so the Skarv's would be named
            Assert.Equal(new[] { "Fused_P_Material2_11 (placement)", "Fused_Q_Gone (Rotor)", "Mast (placement)" }, lost);
            // the Skarv as it was: a Wheel and no placement - everything lands
            Assert.Empty(VehicleLabRules.MarksNotCarried(new Dictionary<string, string> { ["Fused_P_Material2_11"] = "Wheel" }, null, sources, now, null));
            Assert.Equal(new[] { "X (Wheel + placement)" },
                VehicleLabRules.MarksNotCarried(new Dictionary<string, string> { ["X"] = "Wheel" }, new[] { "X" }, null, null, null));
        }

        [Fact]
        public void A_split_child_the_session_already_listed_keeps_its_own_role_so_the_parent_marking_is_not_carried()
        {
            // PR review 2026-11-27: {A=Wheel, A_Part_001=Default}, the file now only A_Part_001 - Probe keeps its Default
            var roles = new Dictionary<string, string> { ["A"] = "Wheel" };
            var now = new[] { "A_Part_001" };
            var session = new Dictionary<string, int> { ["A"] = 1, ["A_Part_001"] = 0 };
            Assert.Equal(0, VehicleLabRules.ProbeSessionRole(now[0], session, 0, out string exact));
            Assert.Equal("A_Part_001", exact);
            Assert.Equal(new[] { "A (Wheel)" }, VehicleLabRules.MarksNotCarried(roles, null, new[] { exact }, now, null));
            session.Remove("A_Part_001");
            Assert.Equal(1, VehicleLabRules.ProbeSessionRole(now[0], session, 0, out string inherited));
            Assert.Empty(VehicleLabRules.MarksNotCarried(roles, null, new[] { inherited }, now, null));
        }

        [Fact]
        public void A_nested_split_child_carries_only_its_nearest_marked_ancestors_role()
        {
            var session = new Dictionary<string, int> { ["Hull"] = 1, ["Hull_Part_001"] = 2 };
            const string child = "Hull_Part_001_Part_002";
            Assert.Equal(2, VehicleLabRules.ProbeSessionRole(child, session, 0, out string inherited));
            Assert.Equal("Hull_Part_001", inherited);
            var roles = new Dictionary<string, string> { ["Hull"] = "Wheel", ["Hull_Part_001"] = "Turret" };
            Assert.Equal(new[] { "Hull (Wheel)" }, VehicleLabRules.MarksNotCarried(roles, null, new[] { inherited }, new[] { child }, null));
        }

        // ---- VehicleLabRecipeRules: which recipe a Save writes (2026-12-02, the Centurion's recipe overwritten by the Barbaros)
        [Theory]
        [InlineData("D:/m/Barbaros/BARBAROS_fused.glb", "BARBAROS_fused")]
        [InlineData("D:\\m\\Barbaros\\BARBAROS_fused.GLB", "BARBAROS_fused")]
        [InlineData("ss._great_eastern_transport_fever_2_mod.glb", "ss._great_eastern_transport_fever_2_mod")]   // the last dot only
        [InlineData("", "vehicle")] [InlineData(null, "vehicle")] [InlineData("   ", "vehicle")]
        [InlineData("D:/3DModels/Barbaros/", "vehicle")]                       // a folder: no ".json" recipe without a name
        [InlineData("\"D:/m/ship one.glb\"", "ship one")]                      // pasted with Explorer's quotes: no exception out of Save
        [InlineData("D:/m/a<b>c|d?e*.glb", "abcde")]
        [InlineData("D:/m/.glb", ".glb")]                                      // a name that is all extension keeps it
        [InlineData("D:/m/trailing..glb", "trailing")]
        public void A_recipe_takes_its_models_file_name_and_never_an_empty_or_illegal_one(string src, string expected)
            => Assert.Equal(expected, VehicleLabRecipeRules.OwnName(src));

        [Theory]
        // no recipe loaded, or nothing to compare with: not "changed"
        [InlineData("", "D:/m/a.glb", "D:/m/b.glb", false)]
        [InlineData("gone", null, "D:/m/other.glb", false)]
        [InlineData("blank", "  ", "D:/m/other.glb", false)]
        // a window without a source is on another source than the recipe's: saved unasked, the recipe would state none
        // from then on
        [InlineData("loaded", "D:/m/a.glb", "", true)] [InlineData("loaded", "D:/m/a.glb", null, true)] [InlineData("loaded", "D:/m/a.glb", "  ", true)]
        // the same file, however it is spelled
        [InlineData("khelandion_2", "D:/m/khelandion.glb", "D:/m/khelandion.glb", false)]
        [InlineData("khelandion_2", "D:\\m\\Khelandion.glb", " \"d:/m/khelandion.glb\" ", false)]
        // another file: a revised export and another vehicle look alike from here - the user is asked
        [InlineData("rss_centurion_split_fused", "D:/3DModels/Pre Dreadnought/rss_centurion_split_fused.glb", "D:/3DModels/Barbaros/BARBAROS_FBX_fbx_split_fused.glb", true)]
        [InlineData("khelandion_2", "D:/m/khelandion_split.glb", "D:/m/khelandion_split_fused.glb", true)]
        [InlineData("scene", "D:/A/scene.gltf", "D:/B/scene.gltf", true)]      // the same file NAME in another folder is another file too
        public void A_save_asks_when_the_loaded_recipe_is_for_another_file(string loaded, string loadedSource, string src, bool expected)
            => Assert.Equal(expected, VehicleLabRecipeRules.SourceChanged(loaded, loadedSource, src));

        [Fact]
        public void A_same_name_model_gets_the_first_free_recipe_name()
        {
            Assert.Equal("Scene_3", VehicleLabRecipeRules.NewRecipeName("scene", "D:/B/Scene.gltf", f => f == "Scene_2.json"));
            Assert.Equal("Scene", VehicleLabRecipeRules.NewRecipeName("other", "D:/B/Scene.gltf", f => true));
            Assert.Equal(1, (int)VehicleLabRecipeRules.Choice.Cancel);   // DisplayDialogComplex's numbering: ok 0, cancel 1, alt 2
            Assert.Equal(0, (int)VehicleLabRecipeRules.Choice.NewRecipe); Assert.Equal(2, (int)VehicleLabRecipeRules.Choice.Repoint);
        }

        [Fact]
        public void The_dialog_takes_each_button_from_the_answer_it_gives()
        {
            // DisplayDialogComplex numbers its buttons ok 0, cancel 1, alt 2 - the Choice values; the window passes
            // Button(0), Button(1), Button(2), so a label cannot sit on another answer's button
            Assert.Equal("New recipe", VehicleLabRecipeRules.Button(VehicleLabRecipeRules.Choice.NewRecipe));
            Assert.Equal("Cancel", VehicleLabRecipeRules.Button(VehicleLabRecipeRules.Choice.Cancel));
            Assert.Equal("Re-point", VehicleLabRecipeRules.Button(VehicleLabRecipeRules.Choice.Repoint));
            Assert.Equal("Cancel", VehicleLabRecipeRules.Button((VehicleLabRecipeRules.Choice)7));
        }

        [Theory]
        // not probed this session (a loaded recipe's parts are its own), or probed from this very file: nothing to ask
        [InlineData("", "D:/m/centurion.glb", null)] [InlineData(null, "D:/m/centurion.glb", null)]
        [InlineData("Raw model\tD:/m/centurion.glb\t5\t7", "D:/m/centurion.glb", null)]
        [InlineData("Raw model\tD:\\m\\Centurion.glb\t5\t7", " \"d:/m/centurion.glb\" ", null)]
        [InlineData("Raw model\tD:/m/centurion.glb\tmissing", "D:/m/centurion.glb", null)]
        [InlineData("Second model\tD:/m/other.glb\t5\t7", "D:/m/centurion.glb", null)]            // no first model in the stamp
        // the parts were probed from another file than Raw model holds now: the file they came from
        [InlineData("Raw model\tD:/m/barbaros.glb\t5\t7", "D:/m/centurion.glb", "D:/m/barbaros.glb")]
        [InlineData("Raw model\tD:/m/barbaros.glb\t5\t7\nSecond model\tD:/m/centurion.glb\t1\t2", "D:/m/centurion.glb", "D:/m/barbaros.glb")]
        [InlineData("Raw model\tD:/m/barbaros.glb\t5\t7", "", "D:/m/barbaros.glb")]
        public void A_parts_list_probed_from_another_file_is_named(string stamp, string src, string expected)
            => Assert.Equal(expected, VehicleLabRecipeRules.ProbedFromAnother(stamp, src));

        [Fact]
        public void The_probe_rule_reads_the_stamp_the_window_writes()
        {
            // the two rules live in two files: the stamp's format is VehicleLabRules', its reader VehicleLabRecipeRules'
            string stamp = VehicleLabRules.SourceStamp(new[] { Src("Raw model", " D:/m/barbaros.glb ", 5, 7), Src("Second model", "D:/m/s.glb", 9, 9) });
            Assert.Equal("D:/m/barbaros.glb", VehicleLabRecipeRules.ProbedFromAnother(stamp, "D:/m/centurion.glb"));
            Assert.Null(VehicleLabRecipeRules.ProbedFromAnother(stamp, "D:/m/barbaros.glb"));
        }

        [Fact]
        public void Repointing_keeps_older_backups_even_when_source_names_collide()
        {
            Assert.Equal("scene.json.Scene.2.bak~",
                VehicleLabRecipeRules.RepointBackupName("scene", "D:/B/Scene.gltf", f => f == "scene.json.Scene.bak~"));
            Assert.Equal("scene.json.unknown-source.bak~", VehicleLabRecipeRules.RepointBackupName("scene", null, f => false));
        }

        [Theory]
        // above half a percent a tier reduces; below minus half it adds vertices, on a weld tier only (2026-12-02, the ADD pass)
        [InlineData(false, 0f, false)] [InlineData(false, 0.5f, false)] [InlineData(false, 0.6f, true)] [InlineData(false, 95f, true)]
        [InlineData(false, -0.5f, false)] [InlineData(false, -0.6f, true)] [InlineData(false, -100f, true)]
        [InlineData(true, 0.6f, true)] [InlineData(true, -0.6f, false)] [InlineData(true, -100f, false)]
        // judged as the argument line sends it, one decimal: 0.54 goes out as 0.5 and both backends skip it
        [InlineData(false, 0.54f, false)] [InlineData(false, -0.54f, false)] [InlineData(false, 0.56f, true)] [InlineData(false, -0.56f, true)]
        [InlineData(false, float.NaN, false)]
        public void A_reduce_dial_runs_its_tier_past_half_a_percent_and_adds_only_on_a_weld_tier(bool rope, float pct, bool expected)
            => Assert.Equal(expected, VehicleLabRules.ReduceDialActive(rope, pct));

        [Fact]
        public void Verify_projects_a_reduction_and_a_ceiling_for_an_addition()
        {
            Assert.Equal(250, VehicleLabRules.ProjectedVerts(1000, false, 75f));
            Assert.Equal(1250, VehicleLabRules.ProjectedVerts(1000, false, -25f));      // at most: the tier counts welded vertices and the dial is a ceiling
            Assert.Equal(1000, VehicleLabRules.ProjectedVerts(1000, true, -25f));       // a rope tier never adds
            Assert.Equal(2000, VehicleLabRules.ProjectedVerts(1000, false, -1000f));    // read as the backends clamp it: -100
            Assert.Equal(50, VehicleLabRules.ProjectedVerts(1000, false, 120f));        // ... and 95
            Assert.Equal(1000, VehicleLabRules.ProjectedVerts(1000, false, 0.3f));      // a tier both backends skip changes nothing
            Assert.Equal(1000, VehicleLabRules.ProjectedVerts(1000, false, -0.3f));
        }

        [Fact]
        public void Verify_reads_the_tread_step_from_the_last_Generate_rigid_links_by_their_instanced_band()
        {
            // the Mk I's two rigid-links treads (2026-12-07) and a conveyor tread beside them: rigid links count the instanced band,
            // the conveyor its subdivided one; other lines (and a stray instanced line of no subdivided tread) are not treads
            string log = string.Join("\n",
                "VEHICLE tread 'Fused_L' link pitch: 0.198, physical link 0.414 (from 56 bottom-run verts)",
                "VEHICLE tread 'Fused_L' subdivided: 270 -> 5348 verts (edge target 0.060)",
                "VEHICLE tread 'Fused_L' RIGID LINKS instanced: 42 link(s) x 1 cell(s), each a copy of link 22; the band as modelled 270 -> 3024 verts, 312 -> 2520 faces",
                "VEHICLE tread 'Fused_R' subdivided: 270 -> 5348 verts (edge target 0.060)\r",
                "VEHICLE tread 'Fused_R' RIGID LINKS instanced: 42 link(s) x 1 cell(s), each a copy of link 22; the band as modelled 270 -> 3024 verts, 312 -> 2520 faces\r",
                "VEHICLE tread 'Belt' subdivided: 100 -> 900 verts (edge target 0.060)",
                "VEHICLE tread 'Ghost' RIGID LINKS instanced: 4 link(s) x 1 cell(s), each a copy of link 0; the band as modelled 9 -> 99 verts, 9 -> 99 faces");
            var t = VehicleLabRules.TreadVertsOfLog(log);
            Assert.NotNull(t);
            Assert.Equal((640L, 6948L, 3, 2), t.Value);
            Assert.Null(VehicleLabRules.TreadVertsOfLog("VEHICLE RIG DONE: 2 wheel part(s)"));   // static tracks: no tread step
            Assert.Null(VehicleLabRules.TreadVertsOfLog(null));
            var older = VehicleLabRules.TreadVertsOfLog(log +
                "\nVEHICLE tread 'Belt' RIGID LINKS instanced: 8 link(s) x 1 cell(s), each a copy of link 0 (10 of the band's 120 faces); 900 -> 504 verts, 120 -> 90 faces");
            Assert.Equal((640L, 6552L, 3, 3), older.Value);
        }

        [Theory]
        [InlineData(-25.06f, 125099L)] // Generate truncates the double target 125099.99999999999.
        [InlineData(-25.04f, 125000L)]
        [InlineData(25.06f, 74900L)]
        [InlineData(25.04f, 75000L)]
        [InlineData(-25.25f, 125300L)]
        [InlineData(25.25f, 74700L)]
        public void Verify_uses_the_dial_sent_to_Generate_for_the_vertex_count(float pct, long expected)
            => Assert.Equal(expected, VehicleLabRules.ProjectedVerts(100000, false, pct));

        [Fact]
        public void An_old_blender_script_does_not_block_the_source_skeleton_path()
        {
            const string oldScript = "default_reduce = min(95.0, max(0.0, float(_dfpct)))\n";
            Assert.NotNull(VehicleLabRules.AddPassScriptRefusal("vehicle_rig.py", oldScript));
            Assert.Null(VehicleLabRules.AddPassScriptRefusal("vehicle_rig.py", oldScript, fastPath: true));
        }

        [Fact]
        public void A_blender_script_from_before_the_add_pass_is_refused_by_name()
        {
            Assert.Null(VehicleLabRules.AddPassScriptRefusal("C:/p/Tools/vehicle_rig.py", "x = 1\ndef _add_vertices(o, pct):\n    pass\n"));
            Assert.Null(VehicleLabRules.AddPassScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            string refusal = VehicleLabRules.AddPassScriptRefusal("C:/p/Tools/vehicle_rig.py", "default_reduce = min(95.0, max(0.0, float(_dfpct)))\n");
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("older", refusal); Assert.Contains("C# Generate backend", refusal);
            // the package's own script must pass its own check
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string script = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"));
            Assert.Null(VehicleLabRules.AddPassScriptRefusal("editor/Tools~/vehicle_rig.py", script));
        }

        [Fact]
        public void A_blender_script_from_before_the_roll_back_is_refused_by_name()
        {
            const string oldScript = "wheel_group_part = any(a.strip() == \"wheelgroup=part\" for a in argv)\n";
            string refusal = VehicleLabRules.RollBackScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Roll back (fraction of tube)", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.RollBackScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            Assert.Null(VehicleLabRules.RollBackScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript + "        if _t.startswith(\"rollback=\"):\n"));
            // the package's own script must pass its own check, and the window must ask on the mesh path whenever the dial sends a tag
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.RollBackScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
            string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
            Assert.Contains("bool rollBackOn = !FastPath && VehicleLabRules.RollBackPermille(rollBack) > 0;", window);
            Assert.Contains("&& !roleSingle && !rollBackOn && alongY == null) return null;", window);
            Assert.Contains("string oldForRollBack = rollBackOn ? VehicleLabRules.RollBackScriptRefusal(script, source) : null;", window);
            Assert.Contains("if (oldForRollBack != null) return oldForRollBack;", window);
        }

        [Fact]
        public void A_blender_script_from_before_the_Caterpillar_dial_is_refused_by_name()
        {
            const string oldScript = "    _scnames, secondaries_reduce = _tagged_names_pct(argv, \"secondariesreduce\")\n";
            string refusal = VehicleLabRules.CaterpillarScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Caterpillar reduce", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.CaterpillarScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript, fastPath: true));   // the fast path rebuilds no tread
            Assert.Null(VehicleLabRules.CaterpillarScriptRefusal("C:/p/Tools/vehicle_rig.py", null));                          // unreadable or missing: the run's own error
            Assert.Null(VehicleLabRules.CaterpillarScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript + "    caterpillar_reduce = max(0.0, _tagged_reduce_pct(argv, \"caterpillarreduce\"))\n"));
            // the package's own script must pass its own check
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.CaterpillarScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        [Fact]
        public void A_blender_script_from_before_the_Secondaries_group_is_refused_by_name()
        {
            const string oldScript = "    _dknames, deck_reduce = _tagged_names_pct(argv, \"deckreduce\")\n";
            string refusal = VehicleLabRules.SecondariesScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Secondaries", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.SecondariesScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript, fastPath: true));   // the fast path reduces nothing
            Assert.Null(VehicleLabRules.SecondariesScriptRefusal("C:/p/Tools/vehicle_rig.py", null));                          // unreadable or missing: the run's own error
            Assert.Null(VehicleLabRules.SecondariesScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript + "    _scnames, secondaries_reduce = _tagged_names_pct(argv, \"secondariesreduce\")\n"));
            // the package's own script must pass its own check
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.SecondariesScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        // 2026-12-08 (review of the wheels' pace): an older project script ignores treadpace=wheels - the dial's pace under a greyed-out dial
        [Fact]
        public void A_blender_script_from_before_the_wheels_pace_is_refused_by_name()
        {
            const string oldScript = "tread_links = (not tracks_static) and any(a.strip() == \"treadmode=links\" for a in argv)\n";
            string refusal = VehicleLabRules.TreadPaceScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Tracks keep pace with the wheels", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.TreadPaceScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.TreadPaceScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        // 2026-12-26: an older project script rigs a moving track that runs along Y, round its own cross-section, where the Lab says Generate stops
        [Fact]
        public void A_blender_script_from_before_the_tread_along_Y_check_is_refused_by_name()
        {
            const string oldScript = "    c, s = world_bbox(o)\n    side = \"L\" if c.y >= 0 else \"R\"\n";
            string refusal = VehicleLabRules.TreadAlongYScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript, "Object_3");
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Track 'Object_3' appears to run along Y", refusal);
            Assert.Contains("Adjust Orientation to align the hull with X", refusal); Assert.Contains("Static tracks", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.TreadAlongYScriptRefusal("C:/p/Tools/vehicle_rig.py", null, "Object_3"));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string package = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"));
            Assert.Null(VehicleLabRules.TreadAlongYScriptRefusal("editor/Tools~/vehicle_rig.py", package, "Object_3"));
            // the package's script refuses in the words the C# stage dies on, and the window offers the turn and asks the script's age
            Assert.Contains("(\"Track '%s' runs along Y. Moving treads need the hull along X. \"", package);
            Assert.Contains("\"Adjust Orientation to align the hull with X, or enable Static tracks.\") % tn", package);
            string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
            Assert.Contains("string trackAlongY = TrackAlongY(list);", window);
            Assert.Contains("+ (trackAlongY != null ? \" · A TRACK RUNS ALONG Y\" : \"\")))", window);   // the folded header says it too
            Assert.Contains("bool greyed = !GUI.enabled; GUI.enabled = true;", window);                     // the cure stays clickable with no wheel marked
            // the button only where the quarter turn cures (the review of PR #422), and it sets the yaw that was judged
            Assert.Contains("bool turnCures = QuarterYawCures(list, out float turnedYaw);", window);
            Assert.Contains("string advice = turnCures", window);
            var root = CSharpSyntaxTree.ParseText(window, new CSharpParseOptions(preprocessorSymbols: new[] { "UNITY_EDITOR" })).GetRoot();
            var button = Assert.Single(root.DescendantNodes().OfType<InvocationExpressionSyntax>(), call =>
                call.Expression.ToString() == "GUILayout.Button" &&
                call.ArgumentList.Arguments.Any(argument => argument.Expression is ObjectCreationExpressionSyntax label &&
                    label.ArgumentList?.Arguments.FirstOrDefault()?.Expression is LiteralExpressionSyntax text &&
                    text.Token.ValueText == "Turn the model 90° (Yaw Z)"));
            var click = Assert.IsType<IfStatementSyntax>(button.Parent);
            Assert.Same(button, click.Condition);
            var handler = click.Statement is BlockSyntax block ? Assert.Single(block.Statements) : click.Statement;
            Assert.Equal("modelRot.z = turnedYaw;", handler.NormalizeWhitespace().ToString());

            var turnBlock = Assert.IsType<BlockSyntax>(click.Parent);
            var turnGuard = Assert.IsType<IfStatementSyntax>(turnBlock.Parent);
            Assert.Same(turnBlock, turnGuard.Statement);
            Assert.Equal("turnCures", turnGuard.Condition.ToString());
            var warningBlock = Assert.IsType<BlockSyntax>(turnGuard.Parent);
            var warningGuard = Assert.IsType<IfStatementSyntax>(warningBlock.Parent);
            Assert.Same(warningBlock, warningGuard.Statement);
            Assert.Equal("trackAlongY != null && !TreadsStatic", warningGuard.Condition.NormalizeWhitespace().ToString());
            Assert.Equal("GUI.enabled = !greyed;", warningBlock.Statements.Last().NormalizeWhitespace().ToString());

            Assert.DoesNotContain("modelRot.z = Mathf.Repeat(modelRot.z + 90f", window);
            Assert.Contains("if (all.Any(p => p.role == Role.Caterpillar && IsPlaced(p))) return false;", window);
            Assert.Contains("bool useWheelCentres = wheelGroup == 1 && !all.Any(p =>", window);
            Assert.Contains("p.role == Role.Rotor || p.role == Role.TailRotor || (p.role == Role.Wheel && IsPlaced(p))", window);
            Assert.Contains("return BlenderVehicleRig.QuarterYawCuresInLab(LabTracks(all), LabWheels(all), modelRot.x, modelRot.y, modelRot.z, out yaw, useWheelCentres);", window);
            // the Lab's reading: the tracks by their boxes, the wheels the parts marked Wheel (not the Secondary wheels), the dial as x, y, z
            Assert.Contains("return BlenderVehicleRig.TrackAlongYInLab(LabTracks(all), LabWheels(all), modelRot.x, modelRot.y, modelRot.z);", window);
            Assert.Contains("all.Where(x => x.role == Role.Caterpillar).Select(x => (x.name, new[] { x.size.x, x.size.y, x.size.z })).ToList();", window);
            Assert.Contains("all.Where(x => x.role == Role.Wheel).Select(x => new[] { x.center.x, x.center.y, x.center.z }).ToList();", window);
            Assert.Contains("if (oldForAlongY != null) return oldForAlongY;", window);                               // the older script's refusal is returned, not only computed
            Assert.Contains("alongY != null ? VehicleLabRules.TreadAlongYScriptRefusal(script, source, alongY) : null", window);
            Assert.Contains("&& !banners && !roleSingle && !rollBackOn && alongY == null) return null;", window);
            Assert.Contains("if (tracksStatic || !spinEnabled || FastPath) return null;", window);
        }

        // 2026-12-25: an older project script ignores treadlinks= - the measured link, or the carriers, under a count that did nothing
        [Fact]
        public void A_blender_script_from_before_Links_per_track_is_refused_by_name()
        {
            const string oldScript = "tread_follow_wheels = tread_links and any(a.strip() == \"treadpace=wheels\" for a in argv)\n";
            string refusal = VehicleLabRules.TreadLinksScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Links per track", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.TreadLinksScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.TreadLinksScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(49, 49)]
        [InlineData(126, 126)]
        [InlineData(127, 126)]
        [InlineData(4, 4)]
        [InlineData(3, 4)]              // a loop needs four links: the script makes four of a smaller count, so the Lab shows four
        [InlineData(1, 4)]
        [InlineData(-1, 0)]
        [InlineData(int.MinValue, 0)]
        [InlineData(int.MaxValue, 126)]
        public void The_link_count_is_none_or_four_to_the_bone_wall(int asked, int held)
            => Assert.Equal(held, VehicleLabRules.TreadLinkCount(asked));

        // 2026-12-18: an older project script ignores saildouble=off / rudderdouble=off - the parts would be doubled again, DONE all the same
        [Fact]
        public void A_blender_script_from_before_the_Sail_and_Rudder_boxes_is_refused_by_name()
        {
            const string oldScript = "wheel_group_part = any(a.strip() == \"wheelgroup=part\" for a in argv)\n";
            string refusal = VehicleLabRules.RoleSingleSidedScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("2-sided box is unticked", refusal); Assert.Contains("C# Generate backend", refusal);
            // a script that knows one of the two tags only is refused as well: the window asks once for both roles
            Assert.NotNull(VehicleLabRules.RoleSingleSidedScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript + "sail_double = not any(a.strip() == \"saildouble=off\" for a in argv)\n"));
            Assert.Null(VehicleLabRules.RoleSingleSidedScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string current = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"));
            Assert.Null(VehicleLabRules.RoleSingleSidedScriptRefusal("editor/Tools~/vehicle_rig.py", current, weld: true));
            const string tagsOnly = "saildouble=off rudderdouble=off";
            Assert.Null(VehicleLabRules.RoleSingleSidedScriptRefusal("C:/p/Tools/vehicle_rig.py", tagsOnly));
            Assert.Contains("cannot warn", VehicleLabRules.RoleSingleSidedScriptRefusal("C:/p/Tools/vehicle_rig.py", tagsOnly, weld: true));
        }

        // 2026-12-14: an older project script ignores wheelgroup=part - the wheel parts would group by distance again, DONE all the same
        [Fact]
        public void A_blender_script_from_before_the_Wheel_parts_setting_is_refused_by_name()
        {
            const string oldScript = "wheel_centre_area = any(a.strip() == \"wheelcentre=area\" for a in argv)\n";
            string refusal = VehicleLabRules.WheelGroupScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript, false);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Every part its own wheel", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.WheelGroupScriptRefusal("C:/p/Tools/vehicle_rig.py", null, true));   // unreadable or missing: the run's own error
            // the first version of the setting: the tag, without the diameter across a forced axle - it would rig other speeds than the C# backend
            const string firstVersion = "wheel_group_part = any(a.strip() == \"wheelgroup=part\" for a in argv)\n    wheel_info.append((max(s), c, s, wn))\n";
            Assert.Null(VehicleLabRules.WheelGroupScriptRefusal("C:/p/Tools/vehicle_rig.py", firstVersion, false));
            string diameterRefusal = VehicleLabRules.WheelGroupScriptRefusal("C:/p/Tools/vehicle_rig.py", firstVersion, true);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", diameterRefusal);
            Assert.Contains("diameter", diameterRefusal);
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.WheelGroupScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py")), true));
        }

        // 2026-12-06: an older project script ignores secwheels= - the Secondary wheels would stand still and a tread could still wrap them
        [Fact]
        public void A_blender_script_from_before_the_Secondary_wheel_role_is_refused_by_name()
        {
            const string oldScript = "_tsarg = next((a for a in argv if a.startswith(\"twosided=\")), None)\n";
            string refusal = VehicleLabRules.SecWheelsScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Secondary wheel", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.SecWheelsScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.SecWheelsScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        // 2026-12-15: an older project script ignores banners= - the banners would be no flags at all, with no bone for the bake to find
        [Fact]
        public void A_blender_script_from_before_the_Banner_role_is_refused_by_name()
        {
            const string oldScript = "_swarg = next((a for a in argv if a.startswith(\"secwheels=\")), None)\n";
            string refusal = VehicleLabRules.BannersScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("Banner", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Contains("older than that role", refusal);
            // 2026-12-26: a script that has the role and not the Deploy section's box hangs the Banner bone under the Flag bone
            // ALWAYS - the banners struck while moving with the box unticked. Refused whatever the box says; the tag named in a
            // comment alone is no reader of it.
            const string roleOnly = oldScript + "_bnarg = next((a for a in argv if a.startswith(\"banners=\")), None)\n";
            string older = VehicleLabRules.BannersScriptRefusal("C:/p/Tools/vehicle_rig.py", roleOnly);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", older); Assert.Contains("Hide banners while moving", older); Assert.Contains("whether the box is ticked or not", older); Assert.Contains("C# Generate backend", older);
            Assert.NotNull(VehicleLabRules.BannersScriptRefusal("C:/p/Tools/vehicle_rig.py", roleOnly + "# bannerhide=on\n"));
            Assert.Null(VehicleLabRules.BannersScriptRefusal("C:/p/Tools/vehicle_rig.py", roleOnly + "banner_hide = any(a.strip() == \"bannerhide=on\" for a in argv)\n"));
            Assert.Null(VehicleLabRules.BannersScriptRefusal("C:/p/Tools/vehicle_rig.py", null));   // unreadable or missing: the run's own error
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.BannersScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
        }

        // review of the Gun box (2026-12-03): an older project script loses the breech clearance of a two-sided tube without a word
        [Fact]
        public void A_blender_script_from_before_the_Gun_box_is_refused_by_name()
        {
            const string oldScript = "        _barrel_mesh = \"Mesh_Barrel\"\n";
            string refusal = VehicleLabRules.GunBoxScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript);
            Assert.Contains("C:/p/Tools/vehicle_rig.py", refusal); Assert.Contains("breech clearance", refusal); Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.GunBoxScriptRefusal("C:/p/Tools/vehicle_rig.py", oldScript, fastPath: true));
            Assert.Null(VehicleLabRules.GunBoxScriptRefusal("C:/p/Tools/vehicle_rig.py", null));
            Assert.Null(VehicleLabRules.GunBoxScriptRefusal("C:/p/Tools/vehicle_rig.py", "_barrel_meshes = {\"Mesh_Barrel\"} | _two_on_barrel\n"));
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            Assert.Null(VehicleLabRules.GunBoxScriptRefusal("editor/Tools~/vehicle_rig.py", System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"))));
            // the window asks only for a checked Gun box under recoil with a Gun part, off the fast path
            string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
            Assert.Contains("bool gunBox = !FastPath && gunTwoSided && recoilDist > 0f && src.Any(p => p.role == Role.Gun);", window);
            Assert.Contains("string oldForGunBox = gunBox ? VehicleLabRules.GunBoxScriptRefusal(script, source) : null;", window);
        }

        [Fact]
        public void A_blender_script_from_before_the_Turret_floor_is_refused_by_name()
        {
            const string script = "C:/p/Tools/vehicle_rig.py";
            string refusal = VehicleLabRules.TurretFloorScriptRefusal(script, "_on_turret = set()\n");
            Assert.Contains(script, refusal);
            Assert.Contains("Turret floor", refusal);
            Assert.Contains("C# Generate backend", refusal);
            Assert.Null(VehicleLabRules.TurretFloorScriptRefusal(script, null));
            Assert.Null(VehicleLabRules.TurretFloorScriptRefusal(script, "def _turret_floor(o):\n"));
            // asked only when the floor will be made: the Turret group's 2-sided box, a Turret part, the mesh path
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string window = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
            Assert.Contains("bool turretFloor = !FastPath && turretTwoSided && src.Any(p => p.role == Role.Turret);", window);
            Assert.Contains("string oldForTurretFloor = turretFloor ? VehicleLabRules.TurretFloorScriptRefusal(script, source) : null;", window);
        }

        [Fact]
        public void The_stamp_is_one_tab_separated_line_per_file_and_a_missing_file_says_so()
        {
            Assert.Equal("Raw model\tD:/m/a.glb\t5\t7\nSecond model\tD:/m/s.glb\tmissing",
                VehicleLabRules.SourceStamp(new[] { Src("Raw model", " D:/m/a.glb ", 5, 7), Src("Second model", "D:/m/s.glb", 9, 9, exists: false) }));
            Assert.Equal("", VehicleLabRules.SourceStamp(null));
        }
    }
}
