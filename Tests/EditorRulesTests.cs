using System;
using System.Linq;
using Xunit;

// The pure editor decision kernels (editor/EditorRules.cs). These lock the semantics that review finding 2
// (2026-09-07) proved can rot invisibly: the extraction predicate was wrong for a month — it demanded a file
// only multi-material sources have — and nothing crashed or logged; the keepTexture checkbox just silently
// failed to protect single-material hand-edits.
public class BakerRulesTests
{
    // The Factory's "Solid atlas (ignore texture alpha)" (2026-12-06, the Mk I heavy tank's track: glTF MASK alpha the game drew
    // 45% see-through): the atlas keeps alpha only when the box is off AND more than 1% of the sampled texels are under 250.
    [Fact]
    public void A_solid_atlas_ignores_the_sources_alpha_and_otherwise_more_than_one_percent_keeps_it()
    {
        Assert.True(BakerRules.KeepsAlpha(false, 2, 100));     // 2 % transparent: real transparency, kept
        Assert.False(BakerRules.KeepsAlpha(false, 1, 100));    // 1 %: noise, the atlas is opaque
        Assert.False(BakerRules.KeepsAlpha(false, 0, 0));
        Assert.False(BakerRules.KeepsAlpha(true, 100, 100));   // every texel transparent, the box ticked: opaque
        Assert.False(BakerRules.KeepsAlpha(true, 2, 100));
    }

    // "Bake ambient occlusion" (2026-12-07, the Mk I heavy tank): glbconv names an extracted albedo by its glTF material index, and
    // the occlusion multiplies each channel by (1 - s + s x ao/255).
    [Fact]
    public void An_extracted_albedos_key_names_its_material_and_the_occlusion_darkens_by_the_strength()
    {
        Assert.Equal(0, BakerRules.MaterialIndexOfKey("mat0_GB_Mark_I_track_mtr"));
        Assert.Equal(12, BakerRules.MaterialIndexOfKey("mat12_hull"));
        Assert.Equal(-1, BakerRules.MaterialIndexOfKey("matnone_x"));      // glbconv's "matnone" for a part without material
        Assert.Equal(-1, BakerRules.MaterialIndexOfKey("GB_Mark_I_mtr"));  // the single-albedo naming carries no index
        Assert.Equal(-1, BakerRules.MaterialIndexOfKey(null));
        Assert.Equal(200, BakerRules.Occlude(200, 255, 1f));                // open: untouched
        Assert.Equal(100, BakerRules.Occlude(200, 128, 1f));                // half-occluded at full strength: 200 x 128/255 = 100.4
        Assert.Equal(150, BakerRules.Occlude(200, 128, 0.5f));              // half strength: 200 x (0.5 + 0.5 x 0.502) = 150.2
        Assert.Equal(0, BakerRules.Occlude(200, 0, 1f));
        Assert.Equal(200, BakerRules.Occlude(200, 0, 0f));                  // strength 0: off
        Assert.Equal(0, BakerRules.Occlude(200, 0, 7f));                    // the strength is clamped to 1
    }

    // The relief (the normal map lit from the upper front) leaves a flat normal alone, brightens a texel leaning toward the light and
    // darkens one leaning away; the sheen pulls shiny metal toward a silver grey (217) and leaves rough or non-metal texels alone.
    [Fact]
    public void The_relief_leaves_flat_normals_alone_and_the_sheen_only_touches_shiny_metal()
    {
        Assert.Equal(1.0, BakerRules.ReliefFactor(128, 128, 255, 1f, 1f), 2);            // (0, 0, 1) as stored: flat (128 is 0.004 off zero)
        double toward = BakerRules.ReliefFactor(200, 210, 200, 1f, 1f), away = BakerRules.ReliefFactor(60, 50, 200, 1f, 1f);
        Assert.True(toward > 1.02 && toward <= 1.11, "toward the light: " + toward);     // at most 1 + 0.6 x (1 - flat.L)
        Assert.True(away < 0.85 && away >= 0.5, "away from the light: " + away);         // at least 1 - 0.6 x flat.L
        Assert.Equal(1.0, BakerRules.ReliefFactor(60, 50, 200, 1f, 0f));                 // strength 0: off
        Assert.True(BakerRules.ReliefFactor(60, 50, 200, 0.5f, 1f) > away);              // the map's own scale halves the lean
        Assert.Equal(1.0, BakerRules.ReliefFactor(128, 128, 128, 0f, 1f), 2);            // a zero-length normal counts as flat
        Assert.Equal(100, BakerRules.Scale(100, 1.0)); Assert.Equal(255, BakerRules.Scale(200, 2.0)); Assert.Equal(51, BakerRules.Scale(100, 0.507));

        Assert.Equal(100, BakerRules.Sheen(100, 0, 0, 1f));        // no metal: untouched
        Assert.Equal(100, BakerRules.Sheen(100, 255, 255, 1f));    // rough metal: untouched
        Assert.Equal(141, BakerRules.Sheen(100, 255, 0, 1f));      // shiny metal: 100 x 0.65 + 0.35 x 217 = 140.95
        Assert.Equal(120, BakerRules.Sheen(100, 255, 0, 0.5f));    // half strength: 100 x 0.825 + 0.175 x 217 = 120.475
        Assert.Equal(100, BakerRules.Sheen(100, 255, 0, 0f));
    }

    [Fact]
    public void Every_atlas_path_runs_the_surface_detail_pass_and_the_Factory_keeps_the_box_and_its_dials()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string Read(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", f));
        string baker = BakerSource.ReadBoth(), window = Read("ModelFactoryWindow.cs"), registry = Read("ModelRegistry.cs");
        Assert.Contains("ApplySurfaceDetailAll(orderedAlb, cfg, animatedDetail, name);", baker);                   // the animated atlas
        Assert.Contains("ApplySurfaceDetail(albs[i], DetailMaterialIndex(staticDetail", baker);                             // the static atlas
        Assert.Contains("ApplySurfaceDetail(atlas, mi, detail, cfg, name, key);", baker);                           // the single texture
        Assert.Contains("cur.bakeSurfaceDetail = EditorGUILayout.Toggle(", window);
        foreach (string f in new[] { "occlusionStrength", "reliefStrength", "sheenStrength" })
        {
            Assert.Contains("cur." + f + " = EditorGUILayout.Slider(", window);                                // its slider
            Assert.Contains(f + " = cur." + f + ",", window);                                                  // ConfigFor: the entry into the bake
            Assert.Contains("cur." + f + " = form." + f + ";", window);                                        // the Lab's save keeps it
            Assert.Contains("public float " + f + " = 1f;", registry);
            Assert.Contains("cfg." + f + " > 0f", baker);                                                      // 0 switches that part off
        }
        Assert.Contains("bakeSurfaceDetail = cur.bakeSurfaceDetail,", window);
        Assert.Contains("cur.bakeSurfaceDetail = form.bakeSurfaceDetail;", window);
        Assert.Contains("public bool bakeSurfaceDetail = false;", registry);   // an entry saved before the box reads off
    }

    // Every alpha decision of the bake goes through the rule with the entry's box - the static and animated multi-material atlases
    // and the single-texture one - and the Factory draws the box, hands it to the bake and keeps it when the Lab saves.
    [Fact]
    public void Every_atlas_path_reads_the_solid_atlas_box()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        string Read(string f) => System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "editor", f));
        string baker = BakerSource.ReadBoth(), window = Read("ModelFactoryWindow.cs");
        foreach (string path in new[] { BakerSource.StaticBake(), BakerSource.Main() })
        {
            int scan = path.IndexOf("bool srcHasAlpha = SourceHasAlpha(albs, cfg.opaqueAlbedo);", StringComparison.Ordinal);
            int tile = path.IndexOf("in PreTileAlbedos(", StringComparison.Ordinal);
            Assert.True(scan >= 0 && scan < tile);
        }
        Assert.Contains("if (BakerRules.KeepsAlpha(opaqueAlbedo, transparent, sampled)) return true;", baker);
        Assert.Contains("bool srcHasAlpha = BakerRules.KeepsAlpha(cfg.opaqueAlbedo, tr, seen);", baker);
        Assert.DoesNotContain("tr > seen / 100", baker);   // no alpha decision left outside the rule
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(baker, @"BuildAtlas\(resDir, name, cfg, (?:animatedDetail, preferCanonical: true|staticDetail)\)").Count);
        Assert.Contains("cur.opaqueAlbedo = EditorGUILayout.Toggle(", window);
        Assert.Contains("opaqueAlbedo = cur.opaqueAlbedo,", window);              // ConfigFor: the entry into the bake
        Assert.Contains("cur.opaqueAlbedo = form.opaqueAlbedo;", window);        // RebaseLabOwnedOnRegistry: the Factory owns it
        Assert.Contains("public bool opaqueAlbedo = false;", Read("ModelRegistry.cs"));   // an entry saved before the box reads off
    }

    // The gaps of a packed atlas are made opaque (2026-11-28, the SchnellBoat drawn see-through in game): InsideCells marks
    // the texels a packed cell covers - by texel centre, rows bottom-up like PackTextures' rects - and nothing else.
    [Fact]
    public void Inside_cells_covers_each_cell_and_leaves_the_padding_between_them()
    {
        // an 8 x 4 atlas: cell A at texels x 0..2, cell B at x 5..7 (2 texels of padding between, x 3..4), both full height
        var rects = new[] { new[] { 0.0, 0.0, 3 / 8.0, 1.0 }, new[] { 5 / 8.0, 0.0, 3 / 8.0, 1.0 } };
        var inside = BakerRules.InsideCells(8, 4, rects);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 8; x++)
                Assert.Equal(x <= 2 || x >= 5, inside[y * 8 + x]);
        // a cell in the top half only (rows bottom-up: y 2..3); nothing outside it
        var top = BakerRules.InsideCells(4, 4, new[] { new[] { 0.25, 0.5, 0.5, 0.5 } });
        Assert.Equal(4, top.Count(b => b));
        Assert.True(top[2 * 4 + 1] && top[2 * 4 + 2] && top[3 * 4 + 1] && top[3 * 4 + 2]);
        // no rects, or a malformed one: nothing is inside (every texel is a gap)
        Assert.All(BakerRules.InsideCells(2, 2, null), b => Assert.False(b));
        Assert.All(BakerRules.InsideCells(2, 2, new[] { new double[] { 0.5 } }), b => Assert.False(b));
        // a rect reaching past the atlas is clipped, never out of range
        Assert.Equal(16, BakerRules.InsideCells(4, 4, new[] { new[] { -0.5, -0.5, 2.0, 2.0 } }).Count(b => b));
    }

    // A role dropped from a recipe leaves no FBX behind (2026-09-30): the sweep names exactly the unwanted roles' FBX -
    // and NOTHING under Resources (third review: the registry entry on disk references the collection until the save lands).
    [Fact]
    public void A_dropped_role_names_its_fbx_only_and_a_kept_one_nothing()
    {
        var stale = BakerRules.StaleRoleFbx("Assets/FactorySource/Tank", "Tank", new[] { "move", "Attack" }).ToList();   // case does not matter
        Assert.Equal(6, stale.Count);
        Assert.DoesNotContain(stale, p => p.Contains("anim_move/") || p.Contains("anim_attack/"));
        Assert.DoesNotContain(stale, p => p.StartsWith("Assets/Resources/"));
        Assert.Contains("Assets/FactorySource/Tank/anim_after/Tank_anim.fbx", stale);
        Assert.Contains("Assets/FactorySource/Tank/anim_idlealt2/Tank_anim.fbx", stale);
        Assert.Equal(8, BakerRules.StaleRoleFbx("Assets/FactorySource/Tank", "Tank", null).Count());   // not state-driven: every role is stale
        Assert.Empty(BakerRules.StaleRoleFbx("Assets/FactorySource/Tank", "Tank", BakerRules.Roles.Select(r => r[0])));
    }

    // The head of every headless Blender run (2026-09-30): the flag that makes a crashed script fail the process, in
    // the one position Blender honours it (measured on 5.1: before --python exits 1, after it exits 0, without it 0).
    [Fact]
    public void A_blender_run_fails_the_process_when_its_script_throws()
    {
        string head = BakerRules.BlenderScript(@"C:\Tools\rig_anim.py");
        Assert.Equal("--background --python-exit-code 1 --python \"C:\\Tools\\rig_anim.py\"", head);
        Assert.True(head.IndexOf("--python-exit-code") < head.IndexOf("--python \""), "the exit-code flag must come BEFORE --python: Blender applies its arguments in order");
        Assert.StartsWith("--background", head);
        Assert.Throws<ArgumentException>(() => BakerRules.BlenderScript(""));
        Assert.Throws<ArgumentException>(() => BakerRules.BlenderScript("C:\\a\"b.py"));   // a quote would end the argument early
    }

    [Fact]
    public void Fresh_extraction_is_used_regardless_of_the_checkbox()
    {
        Assert.Equal(BakerRules.ExtractionAction.UseExisting, BakerRules.DecideExtraction(true, true, false));
        Assert.Equal(BakerRules.ExtractionAction.UseExisting, BakerRules.DecideExtraction(true, true, true));
    }

    [Fact]
    public void Single_material_shape_counts_as_existing()
    {
        // THE finding-2 regression: `extractedExists` is either shape — the single _albedo.png alone
        // (no MTL) must read as an existing extraction. With a matching stamp it is fresh: no re-extract,
        // no hygiene deletion of a hand-edited albedo on every bake.
        Assert.Equal(BakerRules.ExtractionAction.UseExisting, BakerRules.DecideExtraction(
            extractedExists: true /* albedo only, no MTL */, stampMatches: true, keepTexture: false));
    }

    [Fact]
    public void Stale_extraction_reextracts_unless_protected()
    {
        Assert.Equal(BakerRules.ExtractionAction.ReExtract, BakerRules.DecideExtraction(true, false, false));
        Assert.Equal(BakerRules.ExtractionAction.KeepProtected, BakerRules.DecideExtraction(true, false, true));
    }

    [Fact]
    public void KeepTexture_cannot_protect_files_that_do_not_exist()
    {
        Assert.Equal(BakerRules.ExtractionAction.ReExtract, BakerRules.DecideExtraction(false, false, true));
        // A stray stamp with no artifacts is not an extraction either.
        Assert.Equal(BakerRules.ExtractionAction.ReExtract, BakerRules.DecideExtraction(false, true, true));
        Assert.Equal(BakerRules.ExtractionAction.ReExtract, BakerRules.DecideExtraction(false, true, false));
    }

    // ---- placement: the static and animated bakes must land the same model in the same spot ----
    // (2026-09-20. Facing was unified on 2026-09-12; placement was not, and nothing noticed for eight days
    // because each path looks right on its own — the jump only shows when you bake the same model both ways.)

    [Fact]
    public void Placement_centres_the_footprint_and_grounds_the_lowest_point()
    {
        // The steam frigate's own file, measured from its bytes: box x -8.11..53.70, y 3.87..20.18, z -5.24..37.99.
        BakerRules.Placement(-8.11, 53.70, 3.87, 20.18, -5.237, out double sway, out double fore, out double raise);
        Assert.Equal(-22.795, sway, 3);   // the model hangs 22.8 rig units off its own origin...
        Assert.Equal(-12.025, fore, 3);   // ...and 12.0 across; ~1.4 game units at size 5, the offset the user saw
        // (the file's own centre is 22.794 x 12.024 — these are the same numbers through the box as written above,
        //  rounded to a hundredth of a rig unit, which is a ten-thousandth of a game unit at this model's scale)
        Assert.Equal(5.237, raise, 3);    // keel to the ground
    }

    [Fact]
    public void Placement_is_self_correcting_so_a_re_bake_can_never_double_apply_it()
    {
        // Place a box, then place the RESULT: an already-placed model must not move a second time. The
        // pre-2026-08 grounding measure ("wheels-on minus wheels-off" protrusion) failed exactly here — a
        // fixed lift that floated a file which was already on the ground.
        double x0 = -8.11, x1 = 53.70, y0 = 3.87, y1 = 20.18, z0 = -5.237;
        BakerRules.Placement(x0, x1, y0, y1, z0, out double sway, out double fore, out double raise);
        BakerRules.Placement(x0 + sway, x1 + sway, y0 + fore, y1 + fore, z0 + raise,
                             out double sway2, out double fore2, out double raise2);
        Assert.Equal(0.0, sway2, 9);
        Assert.Equal(0.0, fore2, 9);
        Assert.Equal(0.0, raise2, 9);
    }

    [Fact]
    public void Placement_grounds_a_flyer_too_because_the_static_path_always_has()
    {
        // The retired Auto-ground toggle was OFF for flyers, on the theory that grounding would pin them down.
        // The static path never had that escape hatch: it grounds everything, and the flying height is the
        // Position offset Z dial. One convention — so a helicopter whose file sits 40 units up comes down.
        BakerRules.Placement(-2, 2, -3, 3, 40.0, out double sway, out double fore, out double raise);
        Assert.Equal(0.0, sway, 9);
        Assert.Equal(0.0, fore, 9);
        Assert.Equal(-40.0, raise, 9);   // it descends to the ground; its altitude is the dial's job
    }

    [Fact]
    public void Placement_of_a_model_already_on_the_origin_is_a_no_op()
    {
        // Why no existing static bake moves: step 2 centres the box before rotating, so at every axis-aligned
        // rotation (0, +-90, 180) the rotated box is still centred and this adds nothing. Drilled on the frigate's
        // real cloud: 0.00000 at 0/90/-90/180, and 0.026 at 45 degrees — where the two paths genuinely disagreed.
        BakerRules.Placement(-30.9, 30.9, -8.2, 8.2, 0.0, out double sway, out double fore, out double raise);
        Assert.Equal(0.0, sway, 9);
        Assert.Equal(0.0, fore, 9);
        Assert.Equal(0.0, raise, 9);
    }

    // ---- district bake outputs (2026-09-21 review) -------------------------------------------------------------
    // These basenames drive a DELETE loop (the rollback wipes partial new outputs before copying the old ones back),
    // so both their exact spelling and the empty-name case are load-bearing.
    [Fact]
    public void District_outputs_name_all_four_assets_including_the_prefix_one()
    {
        var n = BakerRules.DistrictOutputBasenames("BreederReactor");
        Assert.Equal(4, n.Count);
        Assert.Contains("BreederReactor_DistrictMesh.asset", n);
        Assert.Contains("BreederReactor_FxMesh.asset", n);
        Assert.Contains("BreederReactor_Element.asset", n);
        // the one that is a PREFIX, not a suffix — the reason this is a basename list, and the reason these names
        // could not live in UniversalBaker.OutputSuffixes even if sharing that array were otherwise safe.
        Assert.Contains("CityMapSelector_BreederReactor.asset", n);
    }

    [Fact]
    public void A_blank_district_name_names_nothing()
    {
        // "" would otherwise yield "_FxMesh.asset" and "CityMapSelector_.asset" — real files, handed to a delete loop.
        Assert.Empty(BakerRules.DistrictOutputBasenames(""));
        Assert.Empty(BakerRules.DistrictOutputBasenames("   "));
        Assert.Empty(BakerRules.DistrictOutputBasenames(null));
    }

    [Fact]
    public void District_output_names_are_trimmed_like_the_window_trims_the_field()
    {
        // DoBake trims cur.resourceName on the entry itself before baking, so the rollback resolves the same names
        // the bake writes — a stray space would back up nothing and then restore nothing.
        Assert.Contains("Quarry_FxMesh.asset", BakerRules.DistrictOutputBasenames("  Quarry  "));
    }

    // THE PR #77 REVIEW FINDING. A district bake's rollback set is NOT just its own four assets: step 1 runs the
    // unit baker, which re-mints the shared atlases for the same resourceName, and the district ENTRY references
    // those by guid. Backing up only the district's own outputs restored the previous building UNTEXTURED — the
    // registry's atlas guids pointed at assets the base bake had already replaced. This is the assertion that
    // distinguishes the two scopes, and it fails against the first cut of the fix.
    [Fact]
    public void The_district_rollback_set_covers_the_atlases_its_entry_references()
    {
        var unit = UnitSuffixesFromSource();
        var set = BakerRules.DistrictBakeBasenames("Quarry", unit);
        // the three the entry names by guid (atlasGuid / normalAtlasGuid / roughAtlasGuid)
        Assert.Contains("Quarry_Atlas.asset", set);
        Assert.Contains("Quarry_NormalAtlas.asset", set);
        Assert.Contains("Quarry_RoughAtlas.asset", set);
        // and still its own four
        Assert.Contains("Quarry_FxMesh.asset", set);
        Assert.Contains("CityMapSelector_Quarry.asset", set);
        // the union is every unit output plus the four district ones, with nothing counted twice
        Assert.Equal(unit.Length + 4, set.Count);
        Assert.Equal(set.Count, set.Distinct(System.StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void A_blank_name_still_names_nothing_for_the_whole_bake()
    {
        Assert.Empty(BakerRules.DistrictBakeBasenames("", UnitSuffixesFromSource()));
        Assert.Empty(BakerRules.DistrictBakeBasenames(null, UnitSuffixesFromSource()));
    }

    [Fact]
    public void An_overlapping_suffix_is_not_backed_up_twice()
    {
        // Defensive: the two lists are disjoint today (the test below enforces it), but a union that double-counted
        // would delete-then-copy the same file twice during a restore.
        var set = BakerRules.DistrictBakeBasenames("Q", new[] { "_FxMesh.asset", "_Atlas.asset" });
        Assert.Equal(5, set.Count);   // 4 district + _Atlas; _FxMesh already present
        Assert.Equal(set.Count, set.Distinct(System.StringComparer.OrdinalIgnoreCase).Count());
    }

    // The two lists must stay DISJOINT. The moment a district suffix appears in OutputSuffixes, the unit paths'
    // SweepAllOutputs — and the Factory's Remove — start deleting a same-named district's assets.
    [Fact]
    public void District_suffixes_are_not_in_the_unit_sweep_list()
    {
        var unit = UnitSuffixesFromSource();
        Assert.Contains("_ModelMesh.asset", unit);   // the read worked at all
        foreach (var s in BakerRules.DistrictOutputSuffixes) Assert.DoesNotContain(s, unit);
    }

    // UniversalBaker is Unity-bound and not compiled into this suite, so the guard above reads the array out of the
    // source. A literal copy here would keep passing while the real array drifted — exactly the failure this file
    // exists to catch.
    static string[] UnitSuffixesFromSource()
    {
        var d = new System.IO.DirectoryInfo(System.IO.Path.GetDirectoryName(
            new System.Uri(typeof(BakerRulesTests).Assembly.CodeBase).LocalPath));
        while (d != null && !System.IO.File.Exists(System.IO.Path.Combine(d.FullName, "editor", "UniversalBaker.cs")))
            d = d.Parent;
        Assert.True(d != null, "could not find editor/UniversalBaker.cs above the test assembly");
        string src = System.IO.File.ReadAllText(System.IO.Path.Combine(d.FullName, "editor", "UniversalBaker.cs"));
        int i = src.IndexOf("OutputSuffixes = {");
        Assert.True(i > 0, "OutputSuffixes array not found in UniversalBaker.cs");
        int end = src.IndexOf("};", i);
        return System.Text.RegularExpressions.Regex.Matches(src.Substring(i, end - i), "\"([^\"]+)\"")
                   .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value).ToArray();
    }

}

public class NaturalOrderTests
{
    static string[] Sorted(params string[] names) => names
        .OrderBy(NaturalOrder.Prefix, System.StringComparer.OrdinalIgnoreCase)
        .ThenBy(NaturalOrder.Number)
        .ThenBy(n => n, System.StringComparer.OrdinalIgnoreCase)
        .ToArray();   // the exact ordering chain the Model Workshop part list uses

    [Fact]
    public void Object_2_sorts_before_Object_10()
    {
        Assert.Equal(new[] { "Object_1", "Object_2", "Object_9", "Object_10", "Object_20" },
                     Sorted("Object_10", "Object_2", "Object_20", "Object_1", "Object_9"));
    }

    [Fact]
    public void Unnumbered_name_sorts_before_its_numbered_siblings()
    {
        Assert.Equal(new[] { "Hull", "Hull1", "Hull2" }, Sorted("Hull2", "Hull", "Hull1"));
    }

    [Fact]
    public void Different_prefixes_sort_by_prefix_case_insensitively()
    {
        Assert.Equal(new[] { "mast_1", "Object_1", "object_2", "Sail_1" },
                     Sorted("Sail_1", "object_2", "Object_1", "mast_1"));
    }

    [Fact]
    public void Oversized_digit_runs_fall_back_without_throwing()
    {
        // >19 trailing digits exceed long.TryParse — documented fallback is -1 (sorts with the unnumbered).
        string big = "Part_12345678901234567890";
        Assert.Equal(-1, NaturalOrder.Number(big));
        Assert.Equal("Part_", NaturalOrder.Prefix(big));   // the digit run still strips; only the NUMBER falls back
    }

    [Fact]
    public void Tiled_materials_repeat_as_authored_capped_by_the_texture_s_pixels()
    {
        Assert.Equal(1, BakerRules.TileRepeats(0.8, 769, 48));      // one tile: not tiled, the fold stays
        Assert.Equal(1, BakerRules.TileRepeats(1.5, 769, 48));      // the threshold is exclusive
        Assert.Equal(2, BakerRules.TileRepeats(1.6, 769, 48));
        Assert.Equal(13, BakerRules.TileRepeats(13.2, 769, 48));    // the Teutonic's hull skin: 13 repeats fit (769/48 = 16)
        Assert.Equal(16, BakerRules.TileRepeats(104.7, 769, 48));   // 105 authored, capped at 16 (48 px each)
        Assert.Equal(5, BakerRules.TileRepeats(29.0, 256, 48));     // a short axis caps sooner
        Assert.Equal(1, BakerRules.TileRepeats(1036.0, 8, 48));     // a swatch never repeats
        Assert.Equal(1, BakerRules.TileRepeats(double.NaN, 769, 48));
    }

    // stretch per triangle; area 100 each except the LAST, which is small (1)
    static bool[] Spans(params double[] stretch) =>
        BakerRules.SpanCounts(stretch, stretch.Select((_, i) => i == stretch.Length - 1 ? 1.0 : 100.0).ToArray());

    [Fact]
    public void A_broken_edge_strip_is_left_out_of_the_tiled_span()
    {
        // the F100's wing (Ellipse07): 240 triangles at ~0.07 U per metre inside 0..1, 36 edge strips at >= 124x that,
        // together 3.35% of the wing's area
        var stretch = Enumerable.Repeat(0.07, 240).Concat(Enumerable.Repeat(0.07 * 124, 36)).ToArray();
        var area = Enumerable.Repeat(31.0 / 240, 240).Concat(Enumerable.Repeat(1.07 / 36, 36)).ToArray();
        var c = BakerRules.SpanCounts(stretch, area);
        Assert.Equal(240, c.Count(x => x));
        Assert.All(c.Skip(240), x => Assert.False(x));
        // a tiled deck: the worst triangle 30x the median, still within the 50x limit — every triangle counts
        Assert.All(Spans(2.0, 2.0, 0.5, 15.0, 60.0), x => Assert.True(x));
        // the broken-strip shape itself: a zero-length edge carrying UV motion (infinite stretch) beside a sane median
        Assert.Equal(new[] { true, true, false }, Spans(1.0, 1.0, double.PositiveInfinity));
        Assert.Equal(new[] { true, true, true, false }, Spans(1.0, 1.0, 50.0, 50.0001));   // the limit is inclusive
        // the lower median: an even split keeps the sane half
        Assert.Equal(new[] { true, false }, Spans(1.0, 1000.0));
        // no texture motion on the axis (median 0) or a broken median: every triangle counts, as before the rule
        Assert.All(Spans(0.0, 0.0, 0.0, 9.0), x => Assert.True(x));
        Assert.All(Spans(double.PositiveInfinity, double.NaN, 1.0), x => Assert.True(x));
        // a NaN stretch is an outlier when the median is sane
        Assert.Equal(new[] { true, true, false }, Spans(1.0, 1.0, double.NaN));
        Assert.Empty(BakerRules.SpanCounts(new double[0], new double[0]));
        Assert.Empty(BakerRules.SpanCounts(null, null));
        Assert.All(BakerRules.SpanCounts(new[] { 1.0, 1000.0 }, null), x => Assert.True(x));   // no areas: as before
    }

    [Fact]
    public void Outliers_holding_a_large_share_of_the_part_are_a_real_part_of_it()
    {
        // review A: 300 small rivets at 0.005 tiles/m outvote 20 plating faces at 1 tile/m by count, but the plating
        // is most of the part's area — every triangle counts, the plating stays tiled
        var stretch = Enumerable.Repeat(0.005, 300).Concat(Enumerable.Repeat(1.0, 20)).ToArray();
        var area = Enumerable.Repeat(0.0004, 300).Concat(Enumerable.Repeat(10.0, 20)).ToArray();
        Assert.All(BakerRules.SpanCounts(stretch, area), x => Assert.True(x));
        // review B: a median at float noise (60% of the triangles carry no texture motion on the axis, 40% do)
        stretch = Enumerable.Repeat(1e-8, 60).Concat(Enumerable.Repeat(0.05, 40)).ToArray();
        Assert.All(BakerRules.SpanCounts(stretch, Enumerable.Repeat(1.0, 100).ToArray()), x => Assert.True(x));
        // the area limit: 15% of the part is still left out, a hair more is not
        Assert.Equal(new[] { true, false }, BakerRules.SpanCounts(new[] { 1.0, 1000.0 }, new[] { 85.0, 15.0 }));
        Assert.All(BakerRules.SpanCounts(new[] { 1.0, 1000.0 }, new[] { 84.9, 15.1 }), x => Assert.True(x));
        // a part with no area to judge by: every triangle counts
        Assert.All(BakerRules.SpanCounts(new[] { 1.0, 1.0, 1000.0 }, new[] { 0.0, 0.0, 0.0 }), x => Assert.True(x));
    }

    [Fact]
    public void Edge_stretch_is_uv_per_model_unit_and_a_zero_length_edge_with_motion_is_infinite()
    {
        Assert.Equal(0.5, BakerRules.EdgeStretch(-1.0, 2.0));
        Assert.Equal(0.0, BakerRules.EdgeStretch(0.0, 0.0));     // a degenerate edge with no UV motion stretches nothing
        Assert.Equal(double.PositiveInfinity, BakerRules.EdgeStretch(0.3, 0.0));
        Assert.Equal(double.PositiveInfinity, BakerRules.EdgeStretch(double.NaN, 1.0));
    }

    [Fact]
    public void Point_uv_material_is_the_one_texel_its_whole_span_fits_in()
    {
        Assert.True(BakerRules.PointUv(0.0, 0.0, 512, 1024));            // the Romanic's deck: every face at (0, 1)
        Assert.True(BakerRules.PointUv(1.0 / 512, 1.0 / 1024, 512, 1024)); // exactly one texel still counts
        Assert.False(BakerRules.PointUv(2.0 / 512, 0.0, 512, 1024));      // two texels across: a texture, keep the fold
        Assert.False(BakerRules.PointUv(0.0, 0.5, 512, 1024));            // a line of texels on one axis
        Assert.False(BakerRules.PointUv(53.4, 108.7, 256, 256));          // the hull plating: tiled, never a point
        Assert.False(BakerRules.PointUv(double.NaN, 0.0, 512, 1024));
        Assert.False(BakerRules.PointUv(double.PositiveInfinity, 0.0, 512, 1024));   // an unmeasured span (no UVs)
        Assert.False(BakerRules.PointUv(0.0, 0.0, 0, 1024));              // a texture with no pixels is not sampled
    }

}
