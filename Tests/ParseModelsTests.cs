using System.Linq;
using BepInEx.Logging;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // Robustness of the registry model parse — the case the testing-strategy note called out for third-party
    // haf_models.json: malformed/partial input must NOT throw, and must yield sane defaults. Also proves the
    // Newtonsoft per-object parse keeps each field with ITS model (the reason it's preferred over the index-aligned
    // regex fallback), and that the regex fallback still recovers when JObject.Parse rejects the document.
    public class ParseModelsTests
    {
        public ParseModelsTests()
        {
            if (Plugin.Log == null) Plugin.Log = new ManualLogSource("test");
        }

        [Fact]
        public void ParseModels_GarbageInput_ReturnsEmptyWithoutThrowing()
        {
            var e = UniversalInject.ParseModels("this is not json {[ ,,");
            Assert.Empty(e);   // Newtonsoft throws -> caught -> regex finds nothing -> empty, no exception
        }

        [Fact]
        public void ParseModels_EmptyString_ReturnsEmptyWithoutThrowing()
        {
            Assert.Empty(UniversalInject.ParseModels(""));
        }

        [Fact]
        public void ParseModels_MissingSkel_DefaultsGuidToZero()
        {
            var e = Assert.Single(UniversalInject.ParseModels(@"{ ""models"": [ { ""resourceName"": ""NoSkel"" } ] }"));
            Assert.Equal(0, e.sa); Assert.Equal(0, e.sb); Assert.Equal(0, e.sc); Assert.Equal(0, e.sd);
        }

        [Fact]
        public void ParseModels_PreservesSignedGuidComponents()
        {
            var e = Assert.Single(UniversalInject.ParseModels(@"{ ""models"": [ { ""resourceName"": ""Signed"", ""skel"": [-1, 2, -3, 4] } ] }"));
            Assert.Equal(-1, e.sa); Assert.Equal(2, e.sb); Assert.Equal(-3, e.sc); Assert.Equal(4, e.sd);
        }

        // The headline property of the per-OBJECT parse: a field omitted on one model does not shift onto another —
        // each model keeps its own values / defaults. (The index-aligned regex fallback is what this avoids.)
        [Fact]
        public void ParseModels_PerModelFieldIsolation()
        {
            var json = @"{ ""models"": [
                { ""resourceName"": ""A"", ""pawnDescription"": ""pa"" },
                { ""resourceName"": ""B"", ""pawnDescription"": ""pb"", ""scale"": 3.0 }
            ] }";
            var e = UniversalInject.ParseModels(json);
            Assert.Equal(2, e.Count);
            Assert.Equal("A", e[0].resourceName);
            Assert.Equal("B", e[1].resourceName);
            Assert.Equal(1f, e[0].scale);   // A omitted scale -> default, NOT borrowed from B
            Assert.Equal(3f, e[1].scale);
        }

        // The object parser reads the position vector directly from its x, y and z fields.
        [Fact]
        public void ParseModels_ParsesPositionVector()
        {
            var e = Assert.Single(UniversalInject.ParseModels(
                @"{ ""models"": [ { ""resourceName"": ""P"", ""position"": { ""x"": 1.5, ""y"": -2.0, ""z"": 0.25 } } ] }"));
            Assert.Equal(1.5f, e.position.x);
            Assert.Equal(-2f, e.position.y);
            Assert.Equal(0.25f, e.position.z);
        }

        // The Factory writes tintMask on every entry, including zero GUIDs for models without a mask.
        [Theory]
        [InlineData("[11, -22, 33, -44]", 11, -22, 33, -44)]
        [InlineData("[0, 0, 0, 0]", 0, 0, 0, 0)]   // what every model without a flag mask carries
        public void ParseModels_ReadsTheFlagMaskGuid_OnTheNewtonsoftPath(string guid, int a, int b, int c, int d)
        {
            var e = Assert.Single(UniversalInject.ParseModels(
                @"{ ""models"": [ { ""resourceName"": ""Flagged"", ""bakedUtc"": ""2026-12-13T10:00:00Z"", ""tintMask"": " + guid +
                @", ""atlas"": [5, 6, 7, 8], ""position"": { ""z"": -0.28, ""y"": -0.5, ""x"": 0.0 } } ] }"));
            Assert.Equal(new[] { a, b, c, d }, new[] { e.ma, e.mb, e.mc, e.md });
            Assert.Equal(new[] { 5, 6, 7, 8 }, new[] { e.ta, e.tb, e.tc, e.td });
            Assert.Equal(-0.5f, e.position.y);   // The object parser accepts any order for the position components.
            Assert.Equal(-0.28f, e.position.z);
            Assert.False(string.IsNullOrEmpty(e.bakedUtc));
        }

        [Fact]
        public void ParserKeepsManuallyReadKeysOutOfGenericDeserialization()
        {
            var dir = new System.IO.DirectoryInfo(System.AppContext.BaseDirectory);
            while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "Patches", "UniversalInjectPatch.cs"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string src = System.IO.File.ReadAllText(System.IO.Path.Combine(dir.FullName, "Patches", "UniversalInjectPatch.cs"));
            var keys = System.Text.RegularExpressions.Regex.Matches(src, "\\bm\\[\"(\\w+)\"\\]")
                .Cast<System.Text.RegularExpressions.Match>().Select(x => x.Groups[1].Value).Distinct().ToList();
            Assert.Contains("position", keys);
            Assert.Contains("tintMask", keys);
            const System.Reflection.BindingFlags Static = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var handReadKeys = (System.Collections.Generic.HashSet<string>)typeof(UniversalInject).GetField("registryHandReadKeys", Static).GetValue(null);
            var configKeys = (System.Collections.Generic.HashSet<string>)typeof(UniversalInject).GetField("registryConfigKeys", Static).GetValue(null);
            Assert.Equal(handReadKeys.OrderBy(k => k), keys.OrderBy(k => k));
            Assert.Empty(handReadKeys.Intersect(configKeys));
        }

        [Fact]
        public void ParseModels_APackWithoutTheFlagMaskKey_ReadsNoMask()
        {
            var e = Assert.Single(UniversalInject.ParseModels(@"{ ""models"": [ { ""resourceName"": ""Old"", ""atlas"": [5, 6, 7, 8] } ] }"));
            Assert.Equal(0, e.ma | e.mb | e.mc | e.md);
        }

        // A field omitted from the JSON falls to the SHARED HafModelSchema initializer (not a hand-listed parse default):
        // idleAltInterval -> 25f (the editor default), turretAxis -> -1. A present value still wins. Locks the generic
        // deserialize's default behavior to the one authoritative declaration.
        [Fact]
        public void ParseModels_OmittedFields_UseSharedSchemaDefaults()
        {
            var def = Assert.Single(UniversalInject.ParseModels(@"{ ""models"": [ { ""resourceName"": ""D"" } ] }"));
            Assert.Equal(25f, def.idleAltInterval);
            Assert.Equal(-1, def.turretAxis);

            var set = Assert.Single(UniversalInject.ParseModels(
                @"{ ""models"": [ { ""resourceName"": ""S"", ""idleAltInterval"": 4.0, ""turretAxis"": 2 } ] }"));
            Assert.Equal(4f, set.idleAltInterval);
            Assert.Equal(2, set.turretAxis);
        }

        // VERIFIED-REVIEW GUARD (2026-08-17): runtime-STATE fields are public on ModelEntry, and the generic
        // ToObject would bind ANY name-matching key — a third-party pack carrying "repointed": true (or a typo'd
        // key landing on state) would poison the session before the re-arm ever runs. The parse now strips every
        // non-whitelisted key first; this pins that hostile state keys land on DEFAULTS, not the JSON values.
        [Fact]
        public void ParseModels_RuntimeStateKeys_AreStripped_NotBound()
        {
            var e = Assert.Single(UniversalInject.ParseModels(@"{ ""models"": [ { ""resourceName"": ""H"",
                ""repointed"": true, ""descId"": 999, ""animId"": 7, ""skeletonId"": 5, ""assetDir"": ""evil"" } ] }"));
            Assert.False(e.repointed);
            Assert.Equal(-1, e.descId);
            Assert.Equal(-1, e.animId);
            Assert.Equal(-1, e.skeletonId);
            Assert.Equal("", e.assetDir);
        }

        // The nastier corner of the same finding: a key colliding with a READONLY collection (phaseTracks) made
        // ToObject THROW, silently demoting the whole pack to the index-aligned regex fallback. With the strip the
        // object parse survives — proven by the per-model isolation ONLY the object parse provides (the fallback
        // would zip the single `scale` onto model A, and would not even yield two entries for this document).
        [Fact]
        public void ParseModels_ReadonlyCollectionCollision_StaysOnObjectParse()
        {
            var json = @"{ ""models"": [
                { ""resourceName"": ""A"", ""phaseTracks"": [ { ""phase"": 1.0 } ], ""stateSamples"": [ 1, 2 ] },
                { ""resourceName"": ""B"", ""scale"": 3.0 }
            ] }";
            var e = UniversalInject.ParseModels(json);
            Assert.Equal(2, e.Count);
            Assert.Empty(e[0].phaseTracks);   // the colliding key was stripped, never bound
            Assert.Equal(1f, e[0].scale);     // A omitted scale -> shared default, NOT B's value
            Assert.Equal(3f, e[1].scale);
        }

        // PER-ENTRY ISOLATION (2026-09-21 review). The document parses, but ONE entry carries a value the generic
        // deserialize can't take (a hand-edited `"scale": "big"`). That threw out of the per-model loop, ran
        // entries.Clear() and demoted the WHOLE pack to the index-aligned regex fallback — so one typo in one entry
        // silently changed how every OTHER entry was read. The district twin has isolated per entry since
        // 2026-08-23 (DistrictInject.ParseDistrictsRaw); this is the same fix in the sibling that was overlooked.
        [Fact]
        public void ParseModels_OneBadEntry_IsSkipped_NeighboursStillParse()
        {
            var json = @"{ ""models"": [
                { ""resourceName"": ""Good1"", ""pawnDescription"": ""p1"" },
                { ""resourceName"": ""Bad"",   ""pawnDescription"": ""pb"", ""scale"": ""big"" },
                { ""resourceName"": ""Good2"", ""pawnDescription"": ""p2"", ""scale"": 3.0 }
            ] }";
            var e = UniversalInject.ParseModels(json);
            Assert.Equal(2, e.Count);
            Assert.Equal("Good1", e[0].resourceName);
            Assert.Equal("Good2", e[1].resourceName);
            // and the survivors are still on the OBJECT parse, not the index-aligned fallback: Good1 omitted
            // `scale`, so it must hold the shared default rather than borrow Good2's.
            Assert.Equal(1f, e[0].scale);
            Assert.Equal(3f, e[1].scale);
        }

        // The same isolation one layer down: the GUID quads are extracted by hand AFTER ToObject, so a non-numeric
        // component throws from a different line inside the same loop. It must be the same per-entry outcome.
        [Fact]
        public void ParseModels_BadGuidComponent_SkipsOnlyThatEntry()
        {
            var json = @"{ ""models"": [
                { ""resourceName"": ""BadGuid"", ""skel"": [ ""nope"", 2, 3, 4 ] },
                { ""resourceName"": ""Fine"",    ""skel"": [ 9, 8, 7, 6 ] }
            ] }";
            var e = Assert.Single(UniversalInject.ParseModels(json));
            Assert.Equal("Fine", e.resourceName);
            Assert.Equal(9, e.sa); Assert.Equal(6, e.sd);
        }

        // Isolation must not SWALLOW the case the fallback exists for: when every entry is bad, the object parse has
        // recovered nothing and the regex still gets its turn.
        [Fact]
        public void ParseModels_EveryEntryBad_StillFallsBackToRegex()
        {
            var json = @"{ ""models"": [ { ""metadata"": { ""resourceName"": ""Wrong"", ""position"": { ""x"": 99, ""y"": 99, ""z"": 99 } },
                                          ""resourceName"": ""X"", ""pawnDescription"": ""Y"", ""scale"": ""big"",
                                          ""skel"": [1,2,3,4], ""atlas"": [5,6,7,8], ""tintMask"": [11,-22,33,-44],
                                          ""position"": { ""x"": 0.25, ""y"": -0.5, ""z"": -0.28 }, ""bakedUtc"": ""2026-12-13T10:00:00Z"" } ] }";
            var e = Assert.Single(UniversalInject.ParseModels(json));
            Assert.Equal("X", e.resourceName);
            Assert.Equal(1, e.sa); Assert.Equal(8, e.td);
            Assert.Equal(new[] { 11, -22, 33, -44 }, new[] { e.ma, e.mb, e.mc, e.md });
            Assert.Equal(0.25f, e.position.x);
            Assert.Equal(-0.5f, e.position.y);
            Assert.Equal(-0.28f, e.position.z);
            Assert.Equal("2026-12-13T10:00:00Z", e.bakedUtc);
        }

        // THE BAKE'S REVISION IS THE EDITOR'S ALONE (2026-12-26, ninth review). The Factory writes `bakedRev` (the commit of
        // the editor code that made the bake) beside `bakedUtc`. The plugin has no use for it and must not see it: the
        // key is not on its list, so it is stripped before the entry is parsed - exactly what happens to `packMesh` -
        // and an entry reads the same with it as without it, on the object parse and on the regex fallback.
        const string Rev = "1b5f9c5e0d4c3b2a1908f7e6d5c4b3a291807f6e";

        [Fact]
        public void ParseModels_AnEntryWithTheBakeRevision_ReadsAsTheSameEntryWithoutIt()
        {
            string Pack(string extra) => @"{ ""models"": [
                { ""resourceName"": ""Frigate"", ""pawnDescription"": ""Pawn_Frigate""" + extra + @", ""bakedUtc"": ""2026-12-26T10:00:00Z"",
                  ""skel"": [1, -2, 3, -4], ""atlas"": [5, 6, 7, 8], ""tintMask"": [11, -22, 33, -44], ""pageAtlas"": [21, 22, 23, 24],
                  ""position"": { ""x"": 0.25, ""y"": -0.5, ""z"": -0.28 }, ""disabled"": true, ""turretAxis"": 2, ""packMesh"": true },
                { ""resourceName"": ""Tank"", ""pawnDescription"": ""Pawn_Tank"", ""scale"": 3.0" + extra + @" }
            ] }";
            var with = UniversalInject.ParseModels(Pack(@", ""bakedRev"": """ + Rev + @""""));
            var without = UniversalInject.ParseModels(Pack(""));
            Assert.Equal(2, with.Count);
            Assert.Equal(2, without.Count);
            for (int i = 0; i < 2; i++) AssertSameEntry(without[i], with[i]);
            // and it is the OBJECT parse that read them (the fallback pairs nothing by index any more, but a key that sent
            // the pack there would be a regression all the same): each entry keeps its own scale, and the values are the pack's
            Assert.Equal(1f, with[0].scale);
            Assert.Equal(3f, with[1].scale);
            Assert.Equal(new[] { 1, -2, 3, -4 }, new[] { with[0].sa, with[0].sb, with[0].sc, with[0].sd });
            Assert.Equal(new[] { 21, 22, 23, 24 }, with[0].pageGuids);
            Assert.Equal(-0.28f, with[0].position.z);
            Assert.True(with[0].disabled);
            Assert.Equal(2, with[0].turretAxis);
            Assert.False(string.IsNullOrEmpty(with[0].bakedUtc));
        }

        [Fact]
        public void ParseModels_TheBakeRevisionOnTheRegexFallback_ChangesNothingEither()
        {
            // truncated: JObject.Parse rejects the document and every field is read from the entry's text
            string Doc(string extra) => @"{ ""models"": [ { ""resourceName"": ""X"", ""pawnDescription"": ""Y""" + extra
                + @", ""bakedUtc"": ""2026-12-26T10:00:00Z"", ""skel"": [1,2,3,4], ""atlas"": [5,6,7,8], ""position"": { ""x"": 0.25, ""y"": -0.5, ""z"": -0.28 } }";
            var with = Assert.Single(UniversalInject.ParseModels(Doc(@", ""bakedRev"": """ + Rev + @"""")));
            var without = Assert.Single(UniversalInject.ParseModels(Doc("")));
            AssertSameEntry(without, with);
            Assert.Equal("2026-12-26T10:00:00Z", with.bakedUtc);
            Assert.Equal(8, with.td);
            Assert.Equal(-0.5f, with.position.y);
        }

        [Fact]
        public void TheBakeRevision_IsNoKeyAndNoFieldOfThePlugin()
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.FlattenHierarchy;
            const System.Reflection.BindingFlags Static = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var configKeys = (System.Collections.Generic.HashSet<string>)typeof(UniversalInject).GetField("registryConfigKeys", Static).GetValue(null);
            var handReadKeys = (System.Collections.Generic.HashSet<string>)typeof(UniversalInject).GetField("registryHandReadKeys", Static).GetValue(null);
            // not on the list: the strip takes it out before ToObject (a listed key binds to a public field of its name,
            // and a wrong type there throws - the pack then falls to the regex fallback)
            Assert.DoesNotContain("bakedRev", configKeys);
            Assert.DoesNotContain("bakedRev", handReadKeys);
            Assert.Contains("bakedUtc", configKeys);         // its neighbour IS the plugin's: the F8 unit table shows the date
            Assert.DoesNotContain("packMesh", configKeys);   // the key whose handling this one mirrors
            // and neither the entry nor the shared schema has a member of that name, in any case
            foreach (var type in new[] { typeof(ModelEntry), typeof(Haf.Schema.HafModelSchema) })
                Assert.DoesNotContain(type.GetMembers(Any), m => string.Equals(m.Name, "bakedRev", System.StringComparison.OrdinalIgnoreCase));
        }

        // every public field of the two entries holds the same value (arrays and lists by their elements)
        static void AssertSameEntry(ModelEntry expected, ModelEntry actual)
        {
            int compared = 0;
            foreach (var f in typeof(ModelEntry).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                object a = f.GetValue(expected), b = f.GetValue(actual);
                if (a is System.Collections.IEnumerable ea && !(a is string))
                {
                    Assert.True(b is System.Collections.IEnumerable, f.Name + ": one entry has a list here and the other has none");
                    Assert.True(ea.Cast<object>().Select(x => x?.ToString()).SequenceEqual(((System.Collections.IEnumerable)b).Cast<object>().Select(x => x?.ToString())), f.Name + ": the lists differ");
                }
                else if (!Equals(a, b))
                {
                    // said only on a failure, and a Unity vector by its numbers: its own ToString asks for an assembly of Unity's that the tests do not carry
                    string Say(object o) => o is UnityEngine.Vector3 v ? $"({v.x}, {v.y}, {v.z})" : System.Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture);
                    Assert.True(false, $"{f.Name}: '{Say(a)}' without the key, '{Say(b)}' with it");
                }
                compared++;
            }
            Assert.True(compared > 60, $"only {compared} public fields were compared (the shared schema alone has more)");
        }

        // When JObject.Parse rejects the document (here: truncated), the regex fallback still recovers the fields.
        // NOTE: the fallback keys the entry count on Min(pawnDescription, skel, atlas) — a recoverable model needs all
        // three (line ~729). That's the fallback's documented shape, so the test carries an atlas too.
        [Fact]
        public void ParseModels_MalformedButRecoverable_UsesRegexFallback()
        {
            var truncated = @"{ ""models"": [ { ""resourceName"": ""X"", ""pawnDescription"": ""Y"", ""skel"": [1,2,3,4], ""atlas"": [5,6,7,8] }";  // missing ]}
            var e = Assert.Single(UniversalInject.ParseModels(truncated));
            Assert.Equal("X", e.resourceName);
            Assert.Equal("Y", e.pawnDescription);
            Assert.Equal(1, e.sa); Assert.Equal(4, e.sd);
            Assert.Equal(5, e.ta); Assert.Equal(8, e.td);
        }
    }
}
