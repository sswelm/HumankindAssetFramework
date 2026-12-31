using System;
using System.IO;
using System.Linq;
using HumankindAssetFramework;
using Xunit;

// FULL-SIZE PICTURES (2026-12-19): the rules the Model Factory's static bake and the plugin share
// (editor/TexturePageRules.cs, compiled into the plugin), the registry key that carries the textures, and the seams
// where both sides call them.
public class TexturePageRulesTests
{
    // ---------------------------------------------------------------- the plan

    [Fact]
    public void Every_large_picture_gets_a_slot_and_slot_0_is_the_first_picture_when_nothing_needs_an_atlas()
    {
        // the galleon: 13 materials over three 8192 px pictures, nothing else
        string[] keys = { "g2", "g3", "g2", "g2", "g1", "g1", "g2", "g3", "g3", "g3", "g2", "g1", "g1" };
        var plan = TexturePageRules.PlanPages(keys, keys.Select(_ => 8192).ToArray());
        Assert.False(plan.Atlas);
        Assert.Equal(3, plan.Slots);
        Assert.Equal(new[] { 0, 1, 0, 0, 2, 2, 0, 1, 1, 1, 0, 2, 2 }, plan.Slot);   // slots in the order the pictures first appear
        Assert.All(plan.WholeTexture, whole => Assert.True(whole));
        Assert.Equal(0, plan.Refused);
    }

    [Fact]
    public void A_material_that_must_keep_a_cell_makes_slot_0_the_atlas_and_the_pictures_start_at_slot_1()
    {
        // a flag cell (null), a small picture (under the least side) and two large pictures
        var plan = TexturePageRules.PlanPages(new[] { "hull", null, "small", "sails", "hull" }, new[] { 4096, 8, 512, 2048, 4096 });
        Assert.True(plan.Atlas);
        Assert.Equal(3, plan.Slots);
        Assert.Equal(new[] { 1, 0, 0, 2, 1 }, plan.Slot);
        Assert.Equal(new[] { true, false, false, true, true }, plan.WholeTexture);
    }

    [Fact]
    public void The_primary_atlas_keeps_a_body_picture_when_its_other_cells_will_be_cut_as_nation_flags()
    {
        var plan = TexturePageRules.PlanPages(
            new[] { "hull", null, "deck", "deck" }, new[] { 4096, 8, 2048, 2048 },
            nationCells: new[] { false, true, false, false });
        Assert.True(plan.Atlas);
        Assert.Equal(2, plan.Slots);
        Assert.Equal(new[] { 1, 0, 0, 0 }, plan.Slot);
        Assert.Equal(new[] { true, false, false, false }, plan.WholeTexture);
        Assert.Equal(0, plan.Refused);
    }

    [Fact]
    public void A_picture_of_exactly_the_least_side_gets_a_slot_and_one_pixel_less_does_not()
    {
        var plan = TexturePageRules.PlanPages(new[] { "a", "b", "c" }, new[] { TexturePageRules.MinPictureSide, TexturePageRules.MinPictureSide - 1, 4096 });
        Assert.Equal(new[] { true, false, true }, plan.WholeTexture);
        Assert.True(plan.Atlas);
        Assert.Equal(new[] { 1, 0, 2 }, plan.Slot);
    }

    [Fact]
    public void More_pictures_than_slots_keeps_the_largest_and_the_first_of_equals_and_says_how_many_went_to_the_atlas()
    {
        // room for two: the 8192 and the FIRST of the two 4096; the second 4096 and the 2048 go to the atlas
        var plan = TexturePageRules.PlanPages(new[] { "a2048", "b4096", "c8192", "d4096" }, new[] { 2048, 4096, 8192, 4096 }, TexturePageRules.MinPictureSide, 2);
        Assert.Equal(new[] { false, true, true, false }, plan.WholeTexture);
        Assert.True(plan.Atlas);
        Assert.Equal(3, plan.Slots);
        Assert.Equal(new[] { 0, 1, 2, 0 }, plan.Slot);   // numbered in material order, not by size
        Assert.Equal(2, plan.Refused);
    }

    [Fact]
    public void A_model_with_no_picture_for_a_slot_is_one_atlas_and_an_empty_model_has_no_slot()
    {
        var plan = TexturePageRules.PlanPages(new string[] { null, null }, new[] { 8192, 8192 });
        Assert.True(plan.Atlas);
        Assert.Equal(1, plan.Slots);
        Assert.Equal(new[] { 0, 0 }, plan.Slot);
        Assert.Equal(new[] { false, false }, plan.WholeTexture);
        Assert.Equal(0, TexturePageRules.PlanPages(new string[0], new int[0]).Slots);
        // every material on the one picture: one slot, no atlas - the bake treats that as "nothing to do"
        var one = TexturePageRules.PlanPages(new[] { "p", "p" }, new[] { 4096, 4096 });
        Assert.False(one.Atlas);
        Assert.Equal(1, one.Slots);
    }

    // ---------------------------------------------------------------- where a slot's faces sit, and the names

    [Fact]
    public void A_texture_coordinate_names_its_slot_and_a_hair_outside_the_square_still_does()
    {
        for (int slot = 0; slot <= TexturePageRules.MaxPages; slot++)
        {
            float left = TexturePageRules.SlotOffset(slot);
            Assert.Equal(slot, TexturePageRules.SlotOfU(left));
            Assert.Equal(slot, TexturePageRules.SlotOfU(left + 0.5f));
            Assert.Equal(slot, TexturePageRules.SlotOfU(left + 1f));
            Assert.Equal(slot, TexturePageRules.SlotOfU(left + 1.001f));
            Assert.Equal(slot, TexturePageRules.SlotOfU(left - 0.001f));
        }
        Assert.Equal(0, TexturePageRules.SlotOfU(-3f));   // never a slot that does not exist
    }

    [Theory]
    [InlineData("P1", 1)]
    [InlineData("P1_B", 1)]
    [InlineData("P8_H", 8)]
    [InlineData("P12", 12)]
    [InlineData("B", 0)]        // a quad-ceiling piece of the body
    [InlineData("H", 0)]
    [InlineData("Flag", 0)]     // the nation flag's piece
    [InlineData("P", 0)]
    [InlineData("P0", 0)]
    [InlineData("P1_", 0)]
    [InlineData("P1_BB", 0)]
    [InlineData("P1B", 0)]
    [InlineData("Prop", 0)]
    [InlineData("", 0)]
    [InlineData(null, 0)]
    public void A_chunk_name_tells_its_slot(string afterPrefix, int slot) => Assert.Equal(slot, TexturePageRules.SlotOfChunk(afterPrefix));

    [Fact]
    public void The_names_the_bake_writes_are_the_names_the_chunk_rule_reads_back()
    {
        Assert.Equal("", TexturePageRules.MeshTag(0));
        Assert.Equal("Ship_Atlas", TexturePageRules.TextureName("Ship", 0));
        Assert.Equal("Ship_Atlas_P3", TexturePageRules.TextureName("Ship", 3));
        Assert.Equal("Ship_Mat", TexturePageRules.MaterialName("Ship", 0));
        Assert.Equal("Ship_Mat_P3", TexturePageRules.MaterialName("Ship", 3));
        for (int slot = 1; slot <= TexturePageRules.MaxPages; slot++)
        {
            string tag = TexturePageRules.MeshTag(slot);                       // "_P3": what follows {name}_ModelMesh
            Assert.Equal(slot, TexturePageRules.SlotOfChunk(tag.Substring(1)));
            for (char c = 'B'; c <= 'H'; c++) Assert.Equal(slot, TexturePageRules.SlotOfChunk(tag.Substring(1) + "_" + c));
        }
    }

    [Fact]
    public void A_slots_guid_is_read_from_the_registrys_list_and_a_missing_or_zero_one_is_none()
    {
        int[] list = { 1, 2, 3, 4, 0, 0, 0, 0, 9, -8, 7, -6 };
        Assert.Equal(new[] { 1, 2, 3, 4 }, TexturePageRules.PageGuid(list, 1));
        Assert.Null(TexturePageRules.PageGuid(list, 2));          // all zero: no texture
        Assert.Equal(new[] { 9, -8, 7, -6 }, TexturePageRules.PageGuid(list, 3));
        Assert.Null(TexturePageRules.PageGuid(list, 4));          // past the list
        Assert.Null(TexturePageRules.PageGuid(list, 0));          // slot 0 is the atlas: the registry's `atlas`
        Assert.Null(TexturePageRules.PageGuid(new[] { 1, 2, 3 }, 1));   // a torn quad
        Assert.Null(TexturePageRules.PageGuid(null, 1));
    }

    // ---------------------------------------------------------------- the registry key, both parsers

    [Fact]
    public void The_plugin_reads_pageAtlas_on_the_object_path_and_a_model_without_it_has_none()
    {
        var models = UniversalInject.ParseModels(
            @"{ ""models"": [ { ""resourceName"": ""Paged"", ""atlas"": [5, 6, 7, 8], ""tintMask"": [0, 0, 0, 0], ""pageAtlas"": [1, -2, 3, -4, 11, 12, 13, 14], ""texturePages"": true },
                              { ""resourceName"": ""Plain"", ""atlas"": [5, 6, 7, 9], ""pageAtlas"": [] },
                              { ""resourceName"": ""Old"", ""atlas"": [5, 6, 7, 10] } ] }");
        Assert.Equal(3, models.Count);
        Assert.Equal(new[] { 1, -2, 3, -4, 11, 12, 13, 14 }, models[0].pageGuids);
        Assert.Equal(new[] { 5, 6, 7, 8 }, new[] { models[0].ta, models[0].tb, models[0].tc, models[0].td });   // the atlas is still the atlas
        Assert.Null(models[1].pageGuids);
        Assert.Null(models[2].pageGuids);
    }

    [Fact]
    public void The_fallback_parser_reads_pageAtlas_too_and_does_not_take_it_for_the_atlas()
    {
        // "scale": "big" makes the object path fail for the entry, so the regex fallback reads it
        var e = Assert.Single(UniversalInject.ParseModels(
            @"{ ""models"": [ { ""resourceName"": ""X"", ""pawnDescription"": ""Y"", ""scale"": ""big"",
                               ""skel"": [1,2,3,4], ""pageAtlas"": [21, -22, 23, -24, 31, 32, 33, 34], ""atlas"": [5,6,7,8], ""tintMask"": [0,0,0,0] } ] }"));
        Assert.Equal("X", e.resourceName);
        Assert.Equal(new[] { 21, -22, 23, -24, 31, 32, 33, 34 }, e.pageGuids);
        Assert.Equal(new[] { 5, 6, 7, 8 }, new[] { e.ta, e.tb, e.tc, e.td });
    }

    [Theory]
    [InlineData("1,2147483648,3,4")]
    [InlineData("1,null,3,4")]
    [InlineData("1,,3,4")]
    [InlineData("1,invalid,3,4")]
    [InlineData("1,\"bad,component\",3,4")]
    [InlineData("1,[2,3],3,4")]
    public void A_bad_picture_guid_preserves_the_model_and_the_next_slot_on_both_parse_paths(string firstSlot)
    {
        foreach (string scale in new[] { "1", "'invalid'" })
        {
            string model = "{'models':[{'resourceName':'Ship','scale':" + scale
                + ",'pageAtlas':[" + firstSlot + ",21,-22,23,-24]}]}";
            var e = Assert.Single(UniversalInject.ParseModels(model.Replace('\'', '"')));
            Assert.Equal("Ship", e.resourceName);
            Assert.Null(TexturePageRules.PageGuid(e.pageGuids, 1));
            Assert.Equal(new[] { 21, -22, 23, -24 }, TexturePageRules.PageGuid(e.pageGuids, 2));
        }
    }

    // ---------------------------------------------------------------- the seams, from the sources

    [Fact]
    public void The_static_bake_plans_packs_cuts_and_reports_by_the_shared_rules()
    {
        string baker = BakerSource.Main();
        int still = baker.IndexOf("static BakeResult BuildInner(BakeConfig cfg,", StringComparison.Ordinal);
        Assert.True(still > 0);
        string body = BakerSource.StaticBake();
        // only with the box, and only the static bake
        Assert.Contains("if (cfg.texturePages) pagePlan = PlanTexturePages(name, cfg, canShareCells, albs, albedoIds, ownCell, tileSpans, nationCells);", body);
        Assert.DoesNotContain("texturePages", BakerSource.AnimatedBake());
        Assert.DoesNotContain("texturePages", baker.Substring(0, still).Substring(baker.IndexOf("static BakeResult BuildAnimatedInner(BakeConfig cfg)", StringComparison.Ordinal)));
        // a picture leaves the atlas only when nothing reads it by its cell and it does not tile
        Assert.Contains("bool tiles = span.RU != 1 || span.RV != 1 || span.TiledU || span.TiledV;", baker);
        Assert.Contains("keys[i] = tiles ? null : AtlasCellRules.CellShareKey(ownCell[i], albedoIds[i], albs[i].width, albs[i].height, 1, 1);", baker);
        // its faces are placed in the slot's square, and cut by it after the last step that copies vertices (the flag cut)
        Assert.Contains("foreach (int i in users) rects[i] = new Rect(TexturePageRules.SlotOffset(slot), 0f, 1f, 1f);", baker);
        Assert.Contains("faces[Mathf.Min(slots - 1, TexturePageRules.SlotOfU(u[tris[f * 3]].x))].Add(f);", baker);
        Assert.Contains("cu.Add(new Vector2(u[oldIdx].x - back, u[oldIdx].y));", baker);
        int cut = body.IndexOf("flagPieces = NationFlagBake.Cut(mesh, name, atlasRects,", StringComparison.Ordinal);
        int split = body.IndexOf("            chunks = pagePlan != null ? SplitTexturePages(mesh, name, pagePlan.Slots, cfg.multiMesh, out chunkSlot, out pageRefusal)", StringComparison.Ordinal);
        Assert.True(cut > 0 && cut < split);
        // the steps that read the ATLAS by its cells are given the atlas's materials only
        Assert.Contains("StaticFlagMask(atlas, name, cfg, AtlasOnly(atlasRects, pagePlan), AtlasOnly(tintCells, pagePlan), AtlasOnly(bannerCells, pagePlan))", body);
        Assert.Contains("BuildSurfaceAtlases(name, cfg, AtlasOnly(matList.ToArray(), pagePlan), AtlasOnly(atlasRects, pagePlan),", body);
        Assert.Contains("AtlasOnly(tileSpans, pagePlan), atlas.width, atlas.height);", body);
        // every slot's outputs are on the list a re-bake sweeps and a failed bake restores
        Assert.Contains("internal static readonly string[] OutputSuffixes = FixedOutputSuffixes.Concat(TexturePageOutputs()).ToArray();", baker);
        Assert.Contains("foreach (string stale in TexturePageOutputs()) AssetDatabase.DeleteAsset(\"Assets/Resources/\" + name + stale);", body);
        // and the result carries the textures of slots 1.. to the registry
        Assert.Contains("string[] pageGuids = pagePlan != null ? slotTextures.Skip(1).Select(AmplitudeGuid).ToArray() : null;", body);
        string window = Source("editor", "ModelFactoryWindow.cs");
        Assert.Contains("d.pageAtlas = r.pageAtlasGuids == null ? new int[0] : r.pageAtlasGuids.SelectMany(guid => ModelRegistry.ParseGuid(guid)).ToArray();", window);
        Assert.Contains("texturePages = cur.texturePages,", window);
        Assert.Contains("cur.texturePages = form.texturePages;", window);
        Assert.Contains("clone.pageAtlas = new int[4];", window);   // a clone owns no assets until its own bake: a zero quad names no texture (tools/check_handlists.sh reads the reset by its `new int[4]`)
        Assert.Contains("using (new EditorGUI.DisabledScope(bakeAnimated))\n            cur.texturePages = EditorGUILayout.Toggle(", window.Replace("\r\n", "\n"));
        string registry = Source("editor", "ModelRegistry.cs");
        Assert.Contains("public bool texturePages = false;", registry);
        Assert.Contains("public int[] pageAtlas = new int[0];", registry);
    }

    [Fact]
    public void The_plugin_gives_a_slots_chunks_their_own_layer_paints_it_and_drops_it_with_the_session()
    {
        string inject = Source("Patches", "UniversalInject.Inject.cs");
        int extra = inject.IndexOf("static void InjectExtraMeshFragments(object addon, object animMgr, object skel, ModelEntry e)", StringComparison.Ordinal);
        Assert.True(extra > 0);
        string body = inject.Substring(extra);
        Assert.Contains("object chunkLayer = PageLayer(e, chunkName, fol, renderer);", body);
        Assert.Contains("var item = LoadChunk(chunkName, chunkLayer);", body);
        // The addon and GPU descriptor use the same layer, including the fallback when the picture layer fails.
        Assert.Contains("int registeredIndex = MemberInt(GetMember(item, \"FxOutputLayer\"), \"LayerIndex\", -1);", body);
        Assert.Contains("item = LoadChunk(chunkName, fol);", body);
        Assert.Contains("feType.GetField(\"FxOutputLayerIndex\").SetValue(ge, layerIndices[i]);", body);
        // painted after the loads, and on the body's recovery clock
        Assert.Contains("PaintPages(e);   // after the loads", body);
        int tick = inject.IndexOf("internal static void TickTexture()", StringComparison.Ordinal);
        Assert.Contains("PaintPages(e);   // full-size pictures", inject.Substring(tick, extra > tick ? extra - tick : inject.Length - tick));
        string patch = Source("Patches", "UniversalInjectPatch.cs");
        Assert.Contains("UniversalInject.DropPages(e);", patch);
        Assert.Contains("\"skel\", \"atlas\", \"tintMask\", \"pageAtlas\",", patch);
        string pages = Source("Patches", "UniversalInject.Pages.cs");
        Assert.Contains("int slot = TexturePageRules.SlotOfChunk(chunkName.Substring(prefix.Length));", pages);
        Assert.Contains("var guid = TexturePageRules.PageGuid(e.pageGuids, slot);", pages);
        Assert.Contains("if (layer is UnityEngine.Object clone && clone) UnityEngine.Object.Destroy(clone);", pages);
        // the rules are ONE file, compiled into the plugin
        Assert.Contains("<Compile Include=\"editor\\TexturePageRules.cs\" Link=\"Patches\\TexturePageRules.cs\" />", Source("HumankindAssetFramework.csproj"));
    }

    static string Source(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "TexturePageRules.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray()));
    }
}
