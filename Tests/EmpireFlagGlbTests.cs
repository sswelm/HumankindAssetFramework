using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using Xunit;
using G = EmpireFlagGlb;

namespace HumankindAssetFramework.Tests
{
    // The flag of a static bake, marked in the model file (editor/EmpireFlagGlb.cs). The fixtures are the Vehicle Lab's
    // shape in small: joints Root and Flag in one skin, a part per bone, every vertex wholly on its part's bone.
    public class EmpireFlagGlbTests
    {
        // ---- a small GLB: one skin (joint 0 = Root, joint 1 = the flag joint), parts added piece by piece ----
        sealed class Model
        {
            public readonly JObject Root = new JObject { ["asset"] = new JObject { ["version"] = "2.0" } };
            readonly MemoryStream bin = new MemoryStream();
            readonly JArray accessors = new JArray(), views = new JArray();
            public readonly JArray Materials = new JArray(), Meshes = new JArray(), Nodes = new JArray();
            // .NET Framework writes a negative zero as "0.0", so the fixture writes a stand-in number and swaps its text for "-0.0".
            const double MinusZero = 12345.5;

            public Model(string flagJoint = "Flag")
            {
                Nodes.Add(new JObject { ["name"] = "Root", ["children"] = new JArray { 1 }, ["translation"] = new JArray { 1e-7, MinusZero, 0.1 } });
                Nodes.Add(new JObject { ["name"] = flagJoint });
                Root["skins"] = new JArray { new JObject { ["joints"] = new JArray { 0, 1 } } };
            }

            int View(byte[] bytes)
            {
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                views.Add(new JObject { ["buffer"] = 0, ["byteOffset"] = (int)bin.Length, ["byteLength"] = bytes.Length });
                bin.Write(bytes, 0, bytes.Length);
                return views.Count - 1;
            }
            int Accessor(byte[] bytes, int componentType, string type, int count)
            {
                accessors.Add(new JObject { ["bufferView"] = View(bytes), ["componentType"] = componentType, ["type"] = type, ["count"] = count });
                return accessors.Count - 1;
            }
            static byte[] Bytes(float[] v) { var b = new byte[4 * v.Length]; Buffer.BlockCopy(v, 0, b, 0, b.Length); return b; }
            static byte[] Bytes(ushort[] v) { var b = new byte[2 * v.Length]; Buffer.BlockCopy(v, 0, b, 0, b.Length); return b; }

            /// <summary>The vertex accessors of a strip of faces: `joint[i]` is the joint vertex i rides, with weight 1.</summary>
            public JObject Vertices(int[] joint)
            {
                int n = joint.Length;
                var position = new float[3 * n]; var uv = new float[2 * n]; var joints = new ushort[4 * n]; var weights = new float[4 * n];
                for (int i = 0; i < n; i++)
                {
                    position[3 * i] = i; position[3 * i + 1] = i % 2; uv[2 * i] = i / (float)n; uv[2 * i + 1] = i % 2;
                    joints[4 * i] = (ushort)joint[i]; weights[4 * i] = 1f;
                }
                return new JObject
                {
                    ["POSITION"] = Accessor(Bytes(position), 5126, "VEC3", n), ["TEXCOORD_0"] = Accessor(Bytes(uv), 5126, "VEC2", n),
                    ["JOINTS_0"] = Accessor(Bytes(joints), 5123, "VEC4", n), ["WEIGHTS_0"] = Accessor(Bytes(weights), 5126, "VEC4", n),
                };
            }

            /// <summary>A piece over `attributes` drawing `indices`; material -1 = the file names none.</summary>
            public JObject Piece(JObject attributes, int[] indices, int material)
            {
                var piece = new JObject { ["attributes"] = attributes.DeepClone(), ["indices"] = Accessor(Bytes(indices.Select(i => (ushort)i).ToArray()), 5123, "SCALAR", indices.Length) };
                if (material >= 0) piece["material"] = material;
                return piece;
            }

            /// <summary>A skinned part: a node with a mesh of the given pieces. Returns the mesh's index.</summary>
            public int Part(string name, params JObject[] pieces)
            {
                Meshes.Add(new JObject { ["name"] = name, ["primitives"] = new JArray(pieces.Cast<object>().ToArray()) });
                Nodes.Add(new JObject { ["name"] = name, ["mesh"] = Meshes.Count - 1, ["skin"] = 0 });
                return Meshes.Count - 1;
            }

            public byte[] Glb()
            {
                Root["nodes"] = Nodes; Root["meshes"] = Meshes; Root["accessors"] = accessors; Root["bufferViews"] = views;
                if (Materials.Count > 0) Root["materials"] = Materials;
                Root["scenes"] = new JArray { new JObject { ["nodes"] = new JArray(Enumerable.Range(0, Nodes.Count).Where(i => i != 1).Cast<object>().ToArray()) } };
                Root["scene"] = 0;
                while (bin.Length % 4 != 0) bin.WriteByte(0);
                Root["buffers"] = new JArray { new JObject { ["byteLength"] = (int)bin.Length } };
                var json = Encoding.UTF8.GetBytes(Root.ToString(Newtonsoft.Json.Formatting.None).Replace("12345.5", "-0.0"));
                int pad = (4 - json.Length % 4) % 4;
                var data = bin.ToArray();
                using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
                {
                    w.Write(0x46546C67u); w.Write(2u); w.Write((uint)(12 + 8 + json.Length + pad + 8 + data.Length));
                    w.Write((uint)(json.Length + pad)); w.Write(0x4E4F534Au); w.Write(json); for (int i = 0; i < pad; i++) w.Write((byte)0x20);
                    w.Write((uint)data.Length); w.Write(0x004E4942u); w.Write(data);
                    return ms.ToArray();
                }
            }
        }

        static readonly int[] TwoFaces = { 0, 1, 2, 1, 3, 2 };

        static JObject Material(string name, double r) =>
            new JObject { ["name"] = name, ["pbrMetallicRoughness"] = new JObject { ["baseColorFactor"] = new JArray { r, 0.2, 0.30000000000000004, 1.0 } } };

        // The Lab's shape: a hull part on Root (two materials), a flag part on Flag that shares `Cloth` with the hull and
        // has one piece with no material at all.
        static Model Ship(string flagJoint = "Flag")
        {
            var m = new Model(flagJoint);
            m.Materials.Add(Material("Hull", 0.1)); m.Materials.Add(Material("Cloth", 0.7));
            m.Part("Mesh_Root", m.Piece(m.Vertices(new[] { 0, 0, 0, 0 }), TwoFaces, 0), m.Piece(m.Vertices(new[] { 0, 0, 0, 0 }), TwoFaces, 1));
            m.Part("Mesh_Flag", m.Piece(m.Vertices(new[] { 1, 1, 1, 1 }), TwoFaces, 1), m.Piece(m.Vertices(new[] { 1, 1, 1 }), new[] { 0, 1, 2 }, -1));
            return m;
        }

        static JObject Json(byte[] glb, out byte[] rest)
        {
            int length = (int)BitConverter.ToUInt32(glb, 12);
            rest = glb.Skip(20 + length).ToArray();
            Assert.Equal((uint)glb.Length, BitConverter.ToUInt32(glb, 8));
            Assert.Equal(0, length % 4);
            return GlbReader.ParseObject(Encoding.UTF8.GetString(glb, 20, length));
        }

        [Fact]
        public void TheFlagPartTakesMaterialsOfItsOwn_AndNothingElseChanges()
        {
            var source = Ship().Glb();
            var marked = G.Mark(source);

            Assert.NotNull(marked.Glb);
            Assert.True(marked.HasFlagBone);
            Assert.Equal(2, marked.Pieces);
            Assert.Equal(3, marked.Faces);                                        // two faces and one
            Assert.Equal(new[] { "HAFFlag_Cloth", "HAFFlag_default" }, marked.Materials);
            Assert.Equal(new[] { 2, 3 }, marked.MaterialIndices);
            Assert.Empty(marked.Notes);

            var before = Json(source, out var restBefore);
            var after = Json(marked.Glb, out var restAfter);
            Assert.Equal(restBefore, restAfter);                                  // the binary chunk, byte for byte

            // the flag's pieces point at the copies; the hull still shares the original Cloth
            Assert.Equal(new long[] { 0, 1 }, after["meshes"][0]["primitives"].Select(p => (long)p["material"]));
            Assert.Equal(new long[] { 2, 3 }, after["meshes"][1]["primitives"].Select(p => (long)p["material"]));
            var materials = (JArray)after["materials"];
            Assert.Equal(new[] { "Hull", "Cloth", "HAFFlag_Cloth", "HAFFlag_default" }, materials.Select(x => (string)x["name"]));
            Assert.True(JToken.DeepEquals(materials[1]["pbrMetallicRoughness"], materials[2]["pbrMetallicRoughness"]));   // the copy keeps the look
            Assert.Single(((JObject)materials[3]).Properties());                  // a piece with no material: a default one, named

            // undo the three edits and the file's JSON is the source's, every float to the bit
            ((JObject)after["meshes"][1]["primitives"][0])["material"] = 1;
            ((JObject)after["meshes"][1]["primitives"][1]).Remove("material");
            materials.RemoveAt(3); materials.RemoveAt(2);
            Assert.True(JToken.DeepEquals(before, after));
            Assert.Equal(Floats(before), Floats(after));
            Assert.Contains(BitConverter.DoubleToInt64Bits(-0.0), Floats(after));  // the sign of zero is not lost on the way
            Assert.Contains(BitConverter.DoubleToInt64Bits(1e-7), Floats(after));

            // and the reader reads the marked file as the same model, the flag on the new materials
            var model = GlbReader.Read(marked.Glb);
            var original = GlbReader.Read(source);
            Assert.Equal(4, model.Materials.Count);
            for (int mesh = 0; mesh < 2; mesh++)
                for (int piece = 0; piece < 2; piece++)
                {
                    Assert.Equal(original.Meshes[mesh].Primitives[piece].Positions, model.Meshes[mesh].Primitives[piece].Positions);
                    Assert.Equal(original.Meshes[mesh].Primitives[piece].Uv0, model.Meshes[mesh].Primitives[piece].Uv0);
                    Assert.Equal(original.Meshes[mesh].Primitives[piece].Indices, model.Meshes[mesh].Primitives[piece].Indices);
                }
        }

        static List<long> Floats(JToken token) =>
            token.SelectTokens("$..*").Where(t => t.Type == JTokenType.Float).Select(t => BitConverter.DoubleToInt64Bits((double)t)).ToList();

        [Theory]
        [InlineData("Flag", true)]
        [InlineData("b003_Flag", true)]       // the converted rig's name
        [InlineData("Flagpole", false)]
        [InlineData("Sail", false)]
        public void OnlyTheLabsFlagBoneMarksAPart(string joint, bool flag)
        {
            var marked = G.Mark(Ship(joint).Glb());
            Assert.Equal(flag, marked.HasFlagBone);
            Assert.Equal(flag, marked.Glb != null);
            Assert.Equal(flag ? 2 : 0, marked.Pieces);
            Assert.Empty(marked.Notes);
        }

        [Fact]
        public void APieceIsJudgedByTheFacesItDraws_NotByTheVerticesItShares()
        {
            // The Workshop's split: two pieces over ONE set of vertex accessors, each drawing its own faces.
            var m = new Model();
            m.Materials.Add(Material("Cloth", 0.7));
            var shared = m.Vertices(new[] { 1, 1, 1, 0, 0, 0 });
            m.Part("Mesh_Flag", m.Piece(shared, new[] { 0, 1, 2 }, 0), m.Piece(shared, new[] { 3, 4, 5 }, 0));
            var marked = G.Mark(m.Glb());

            Assert.Equal(1, marked.Pieces);
            Assert.Equal(1, marked.Faces);
            Assert.Empty(marked.Notes);                                            // the second piece has no flag face: not a mixed piece
            var after = Json(marked.Glb, out _);
            Assert.Equal(new long[] { 1, 0 }, after["meshes"][0]["primitives"].Select(p => (long)p["material"]));
        }

        [Fact]
        public void APieceWithOnlySomeFacesOnTheFlagIsLeftAndNamed()
        {
            var m = new Model();
            m.Materials.Add(Material("Cloth", 0.7));
            m.Part("Mesh_Flag", m.Piece(m.Vertices(new[] { 1, 1, 1, 0 }), TwoFaces, 0));   // the second face has a vertex on Root
            var marked = G.Mark(m.Glb());

            Assert.Null(marked.Glb);
            Assert.True(marked.HasFlagBone);
            Assert.Equal(0, marked.Pieces);
            var note = Assert.Single(marked.Notes);
            Assert.Contains("part 'Mesh_Flag' piece 0: 1 of 2 face(s) ride the Flag bone", note);
        }

        [Fact]
        public void AMeshTwoNodesUseIsLeftAndNamed()
        {
            var m = new Model();
            m.Materials.Add(Material("Cloth", 0.7));
            int mesh = m.Part("Mesh_Flag", m.Piece(m.Vertices(new[] { 1, 1, 1, 1 }), TwoFaces, 0));
            m.Nodes.Add(new JObject { ["name"] = "Second", ["mesh"] = mesh });
            var marked = G.Mark(m.Glb());

            Assert.Null(marked.Glb);
            Assert.Contains("its mesh is used by 2 nodes", Assert.Single(marked.Notes));
        }

        [Fact]
        public void HalfTheWeightIsNotTheFlag_MoreThanHalfIs()
        {
            foreach (var (weight, flag) in new[] { (0.5f, false), (0.51f, true) })
            {
                var m = new Model();
                m.Materials.Add(Material("Cloth", 0.7));
                var vertices = m.Vertices(new[] { 1, 1, 1 });
                m.Part("Mesh_Flag", m.Piece(vertices, new[] { 0, 1, 2 }, 0));
                var glb = m.Glb();
                // every vertex: `weight` on the Flag joint, the rest on Root (the second influence)
                var json = Json(glb, out _);
                int JointsAt(string attribute) =>
                    20 + (int)BitConverter.ToUInt32(glb, 12) + 8 + (int)json["bufferViews"][(int)json["accessors"][(int)vertices[attribute]]["bufferView"]]["byteOffset"];
                for (int v = 0; v < 3; v++)
                {
                    Buffer.BlockCopy(new[] { weight, 1f - weight }, 0, glb, JointsAt("WEIGHTS_0") + 16 * v, 8);
                    Buffer.BlockCopy(new ushort[] { 1, 0 }, 0, glb, JointsAt("JOINTS_0") + 8 * v, 4);
                }
                Assert.Equal(flag, G.Mark(glb).Glb != null);
            }
        }

        [Fact]
        public void AMaterialIndexWrittenAsAFloatIsThatMaterial()
        {
            var m = new Model();
            m.Materials.Add(Material("Hull", 0.1)); m.Materials.Add(Material("Cloth", 0.7));
            var piece = m.Piece(m.Vertices(new[] { 1, 1, 1 }), new[] { 0, 1, 2 }, -1);
            piece["material"] = 1.0;
            m.Part("Mesh_Flag", piece);
            Assert.Equal(new[] { "HAFFlag_Cloth" }, G.Mark(m.Glb()).Materials);
        }

        [Fact]
        public void AFileWithNoSkinMarksNothing_AndAFileThatIsNoGlbIsRefusedByName()
        {
            var m = new Model();
            m.Root.Remove("skins");
            m.Meshes.Add(new JObject { ["primitives"] = new JArray { m.Piece(m.Vertices(new[] { 0, 0, 0 }), new[] { 0, 1, 2 }, -1) } });
            m.Nodes.Add(new JObject { ["name"] = "Flag", ["mesh"] = 0 });          // a node NAMED Flag, with no bone: not the Lab's mark
            var marked = G.Mark(m.Glb());
            Assert.Null(marked.Glb);
            Assert.False(marked.HasFlagBone);

            Assert.Throws<InvalidDataException>(() => G.Mark(Encoding.ASCII.GetBytes("not a glb at all, just text")));
        }

        [Theory]
        [InlineData("mat61_HAFFlag_Material__1_015", true)]
        [InlineData("mat0_HAFFlag_", true)]
        [InlineData("mat12_HAFFlag_Cloth", false)]     // a source material can already have the prefix
        [InlineData("mat12_Material__1_015", false)]
        [InlineData("mat61_Cloth_HAFFlag_", false)]     // a marked index still needs the prefix
        [InlineData("mat_HAFFlag_Cloth", false)]        // no index: not the converter's name
        [InlineData("mat12HAFFlag_Cloth", false)]
        [InlineData("HAFFlag_Cloth", false)]
        [InlineData("mat12_haFFlag_Cloth", false)]
        [InlineData("mat12", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void AFlagMaterialIsTheConvertersNameOfAMarkedOne(string name, bool flag) =>
            Assert.Equal(flag, G.IsFlagMaterial(name, new HashSet<int> { 0, 61 }));

        [Fact]
        public void TheMarkerSurvivesTheConverter_AndTheStaticBakeIsWired()
        {
            // The converter names a material "mat<index>_<Sanitize(name)>" and Sanitize keeps letters, digits and '_':
            // the two facts IsFlagMaterial stands on.
            Assert.All(G.Marker, c => Assert.True(char.IsLetterOrDigit(c) || c == '_'));
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "HumankindAssetFramework.csproj"))) dir = dir.Parent;
            Assert.NotNull(dir);
            string converter = File.ReadAllText(Path.Combine(dir.FullName, "baker", "glbconv", "Program.cs"));
            Assert.Contains("? $\"mat{mi}_{Sanitize(model.LogicalMaterials[mi].Name ?? \"mat\")}\"", converter);
            Assert.Contains("sb.Append(char.IsLetterOrDigit(ch) || ch == '_' ? ch : '_')", converter);

            string baker = File.ReadAllText(Path.Combine(dir.FullName, "editor", "UniversalBaker.cs"));
            Assert.Contains("string flagDir = sourceDir + \"/static-flags\";", baker);
            Assert.Contains("string flagGlb = markFlags ? MarkFlagSource(srcFile, name, cfg.empireFlags, markedMaterials, markedBanners, out cacheExtraction) : null;", baker);
            Assert.Contains("ConvertGlb(flagGlb ?? srcFile, fsResDir, name, cfg.convertGrid)", baker);
            Assert.Contains("finally { DeleteTemporaryFbxGlb(flagGlb); }", baker);
            int resize = baker.LastIndexOf("atlas = ResizeAtlas(atlas, cfg.atlasMaxDim);", StringComparison.Ordinal);
            int mask = baker.IndexOf("StaticFlagMask(atlas, name, cfg, atlasRects, tintCells)", StringComparison.Ordinal);
            int finalize = baker.IndexOf("FinalizeAtlas(atlas, name);", mask < 0 ? 0 : mask, StringComparison.Ordinal);
            Assert.True(resize >= 0 && mask > resize && finalize > mask, "the static flag mask uses the final atlas before compression");
            Assert.Contains("tintMaskGuid = tintMaskGuid, bbox = dims };", baker);                       // the static result carries the mask
            Assert.DoesNotContain("a static bake has no Flag bone", baker);
            // the Banner role (2026-12-15): tinted with the box clear - the marked extraction is made for a banner alone, its mask too
            Assert.All(G.BannerMarker, c => Assert.True(char.IsLetterOrDigit(c) || c == '_'));
            Assert.False(G.BannerMarker.StartsWith(G.Marker) || G.Marker.StartsWith(G.BannerMarker));   // neither name reads as the other's
            Assert.Contains("bool markFlags = (cfg.empireFlags || bannerWanted) && cfg.convertGrid <= 0 && !cfg.heightUV &&", baker);
            // the choice is the rule's (BannerWanted, held above): asked of the file, else of the last extraction used
            Assert.Contains("bool? sourceBanner = noModelFile ? (bool?)null : EmpireFlagGlb.ProbeBannerJoint(cfg.modelFile);", baker);
            Assert.Contains("bool bannerWanted = EmpireFlagGlb.BannerWanted(!noModelFile, sourceBanner, flagExtractIsLatest, StampNamesBanner(flagStamp));", baker);
            Assert.Contains("(!File.Exists(sharedStamp) || File.GetLastWriteTimeUtc(flagStamp) >= File.GetLastWriteTimeUtc(sharedStamp));", baker);
            Assert.Contains("if (!extractedThisBake && File.Exists(extractArgsFull))", baker);                 // a reused extraction is marked as the one in use
            Assert.Contains("if (markFlags) EmpireFlagGlb.ReadStamp(extractStamp, markedMaterials, markedBanners);", baker);
            Assert.Contains("Texture2D tintMask = (cfg.empireFlags || markedBanners.Count > 0) && atlas != null", baker);
            Assert.Contains("else File.WriteAllLines(pendingStamp, EmpireFlagGlb.StampLines(extractArgsKey, markedMaterials, markedBanners));", baker);
            // the gates a banner passes with the box clear, each of them (the review planted all of them at once and no test failed)
            Assert.Contains("EmpireFlagGlb.IsBannerMaterial(m.name, markedBanners) ||", baker);
            Assert.Contains("(cfg.empireFlags && EmpireFlagGlb.IsFlagMaterial(m.name, markedMaterials))).ToArray();", baker);
            Assert.Contains("if (flags && flagPieces == 0 && marked.BannerPieces == 0 && marked.Notes.Count == 0)", baker);
            string window = File.ReadAllText(Path.Combine(dir.FullName, "editor", "VehicleLabWindow.cs"));
            Assert.Contains("bool banners = !FastPath && src.Any(p => p.role == Role.Banner);", window);
            Assert.Contains("&& !wheelGroupOn && !banners) return null;", window);
            Assert.Contains("string oldForBanners = banners ? VehicleLabRules.BannersScriptRefusal(script, source) : null;", window);
            Assert.Contains("static bool FixSkipsRole(Role r) => r == Role.Sail || r == Role.Oar || IsFlag(r) || r == Role.Rudder", window);
            Assert.Contains("int deployFlags = ActiveParts.Count(p => IsFlag(p.role));", window);
            // the script's two tests of a canvas mesh by its vertex groups: the inside-out exclusion and the doubling
            string script = File.ReadAllText(Path.Combine(dir.FullName, "editor", "Tools~", "vehicle_rig.py"));
            Assert.Contains("if any(g.name.startswith(\"Oar_\") or g.name in (\"Sail\", \"Flag\", \"Banner\") for g in _fo.vertex_groups)", script);
            Assert.Contains("if (any(g.name in (\"Sail\", \"Flag\", \"Banner\") for g in o.vertex_groups) or o.name.startswith(\"Mesh___rud__\"))", script);
            string animated = File.ReadAllText(Path.Combine(dir.FullName, "editor", "EmpireFlagBake.cs"));
            Assert.Contains("if (!flags && !HasBannerBone(root)) return null;", animated);
            Assert.Contains("EmpireFlagMask.IsTintBone(bones[i].name, flags)", animated);
            Assert.Contains("+ (markFlags ? (cfg.empireFlags ? \":flags4\" : \":banners4\") : \"\"));", baker);   // ticking the box later re-extracts: the flags were left unmarked
            Assert.Contains("var marked = EmpireFlagGlb.Mark(File.ReadAllBytes(glb), flags);", baker);
        }

        [Fact]
        public void TheShippedConverterCanKeepTheOnlyBannerMaterial()
        {
            var model = new Model("Banner");
            model.Materials.Add(Material("Cloth", 0.7));
            model.Part("Mesh_Banner", model.Piece(model.Vertices(new[] { 1, 1, 1, 1 }), TwoFaces, 0));
            var marked = G.Mark(model.Glb(), flags: false);
            int markedIndex = Assert.Single(marked.BannerMaterialIndices);

            var repo = new DirectoryInfo(AppContext.BaseDirectory);
            while (repo != null && !File.Exists(Path.Combine(repo.FullName, "HumankindAssetFramework.csproj"))) repo = repo.Parent;
            Assert.NotNull(repo);
            string dir = Path.Combine(Path.GetTempPath(), "haf-banner-converter-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "banner.glb");
                File.WriteAllBytes(path, marked.Glb);
                string exe = Path.Combine(repo.FullName, "editor", "Tools~", "glbconv", "glbconv.exe");
                void Convert(string extraArgs)
                {
                    using (var process = Process.Start(new ProcessStartInfo(exe, $"\"{path}\" \"{dir}\" banner 0{extraArgs}")
                    {
                        UseShellExecute = false, CreateNoWindow = true
                    }))
                    {
                        if (!process.WaitForExit(30000))
                        {
                            process.Kill();
                            process.WaitForExit();
                            throw new TimeoutException("glbconv did not finish within 30 seconds");
                        }
                        Assert.Equal(0, process.ExitCode);
                    }
                }

                Convert("");
                Assert.False(File.Exists(Path.Combine(dir, "banner.mtl")));
                Convert(" materials");
                string name = "mat" + markedIndex + "_HAFBanner_Cloth";
                Assert.Contains("usemtl " + name, File.ReadAllLines(Path.Combine(dir, "banner.obj")));
                Assert.Contains("newmtl " + name, File.ReadAllLines(Path.Combine(dir, "banner.mtl")));
                Assert.True(File.Exists(Path.Combine(dir, "banner_" + name + "_albedo.tga")));
            }
            finally { Directory.Delete(dir, true); }
        }

        // ---- the Banner role (2026-12-15): the parts on the Lab's Banner bone, marked as a kind of their own ----

        // The Lab's shape with a banner: joint 2 = Banner (the Flag bone's child), a part on it that shares `Cloth` with the flag and the hull.
        static Model ShipWithBanner(string bannerJoint = "Banner")
        {
            var m = Ship();
            m.Nodes.Add(new JObject { ["name"] = bannerJoint });
            ((JObject)m.Nodes[1])["children"] = new JArray { m.Nodes.Count - 1 };
            ((JArray)m.Root["skins"][0]["joints"]).Add(m.Nodes.Count - 1);
            m.Part("Mesh_Banner", m.Piece(m.Vertices(new[] { 2, 2, 2, 2 }), TwoFaces, 1));
            return m;
        }

        [Theory]
        [InlineData("Banner")]
        [InlineData("b013_Banner")]
        public void ABannerPartTakesMaterialsOfItsOwnKind(string joint)
        {
            var marked = G.Mark(ShipWithBanner(joint).Glb());
            Assert.True(marked.HasFlagBone); Assert.True(marked.HasBannerBone);
            Assert.Equal(3, marked.Pieces); Assert.Equal(5, marked.Faces);          // the flag's two pieces (2 + 1 faces) and the banner's (2)
            Assert.Equal(1, marked.BannerPieces); Assert.Equal(2, marked.BannerFaces);
            Assert.Equal(new[] { "HAFFlag_Cloth", "HAFFlag_default" }, marked.Materials);
            Assert.Equal(new[] { "HAFBanner_Cloth" }, marked.BannerMaterials);      // the same Cloth, a copy of its own: the two kinds never share one
            Assert.Equal(new[] { 2, 3 }, marked.MaterialIndices); Assert.Equal(new[] { 4 }, marked.BannerMaterialIndices);

            var json = Json(marked.Glb, out _);
            var materials = (JArray)json["materials"];
            Assert.Equal(new[] { "Hull", "Cloth", "HAFFlag_Cloth", "HAFFlag_default", "HAFBanner_Cloth" }, materials.Select(x => (string)x["name"]));
            var banner = ((JArray)json["meshes"]).Single(x => (string)x["name"] == "Mesh_Banner");
            Assert.Equal(4, (int)banner["primitives"][0]["material"]);
            Assert.True(JToken.DeepEquals(materials[1]["pbrMetallicRoughness"], materials[4]["pbrMetallicRoughness"]));   // a copy: Cloth's own colour

            // the converter's name for each kind answers to its own index set and to no other
            var flags = new HashSet<int>(marked.MaterialIndices); var banners = new HashSet<int>(marked.BannerMaterialIndices);
            Assert.True(G.IsBannerMaterial("mat4_HAFBanner_Cloth", banners)); Assert.False(G.IsFlagMaterial("mat4_HAFBanner_Cloth", banners));
            Assert.False(G.IsBannerMaterial("mat4_HAFBanner_Cloth", flags)); Assert.False(G.IsBannerMaterial("mat2_HAFFlag_Cloth", flags));
            Assert.True(G.IsFlagMaterial("mat2_HAFFlag_Cloth", flags)); Assert.False(G.IsBannerMaterial("mat5_HAFBanner_Cloth", banners));
        }

        // The box clear: the banner is marked, the flag's pieces stay on their own materials (no second atlas cell for nothing).
        [Fact]
        public void WithTheBoxClearOnlyTheBannerIsMarked()
        {
            var glb = ShipWithBanner().Glb();
            var marked = G.Mark(glb, flags: false);
            Assert.True(marked.HasFlagBone); Assert.True(marked.HasBannerBone);
            Assert.Equal(1, marked.Pieces); Assert.Equal(1, marked.BannerPieces); Assert.Equal(2, marked.Faces);
            Assert.Empty(marked.Materials); Assert.Empty(marked.MaterialIndices); Assert.Empty(marked.Notes);
            Assert.Equal(new[] { "HAFBanner_Cloth" }, marked.BannerMaterials); Assert.Equal(new[] { 2 }, marked.BannerMaterialIndices);
            var json = Json(marked.Glb, out _);
            var flag = ((JArray)json["meshes"]).Single(x => (string)x["name"] == "Mesh_Flag");
            Assert.Equal(1, (int)flag["primitives"][0]["material"]); Assert.Null(flag["primitives"][1]["material"]);   // as the file had them
            Assert.Null(G.Mark(Ship().Glb(), flags: false).Glb);   // a flag and no banner, the box clear: nothing to do
        }

        [Fact]
        public void ABannerAloneIsMarked_AndAFlaglessFileHasNoFlagBone()
        {
            // a rig whose only cloth is a banner: joints Root, Sail (nothing rides it), Banner
            var m = new Model("Sail");
            m.Materials.Add(Material("Hull", 0.1));
            m.Nodes.Add(new JObject { ["name"] = "Banner" });
            ((JArray)m.Root["skins"][0]["joints"]).Add(m.Nodes.Count - 1);
            m.Part("Mesh_Root", m.Piece(m.Vertices(new[] { 0, 0, 0, 0 }), TwoFaces, 0));
            m.Part("Mesh_Banner", m.Piece(m.Vertices(new[] { 2, 2, 2, 2 }), TwoFaces, 0));
            var marked = G.Mark(m.Glb());
            Assert.NotNull(marked.Glb); Assert.False(marked.HasFlagBone); Assert.True(marked.HasBannerBone);
            Assert.Equal(1, marked.Pieces); Assert.Equal(1, marked.BannerPieces); Assert.Empty(marked.Materials);
            Assert.Equal(new[] { "HAFBanner_Hull" }, marked.BannerMaterials);
        }

        [Fact]
        public void APieceAcrossTheFlagAndTheBannerBoneIsLeftAndNamed()
        {
            var m = ShipWithBanner();
            m.Part("Mesh_Both", m.Piece(m.Vertices(new[] { 1, 1, 1, 2, 2, 2 }), new[] { 0, 1, 2, 3, 4, 5 }, 1));
            var marked = G.Mark(m.Glb());
            Assert.Equal(3, marked.Pieces);   // the ship's own three; the mixed piece is not among them
            string note = Assert.Single(marked.Notes);
            Assert.Contains("part 'Mesh_Both' piece 0", note); Assert.Contains("1 face(s) ride the Flag bone and 1 the Banner bone, of 2", note);
            var both = ((JArray)Json(marked.Glb, out _)["meshes"]).Single(x => (string)x["name"] == "Mesh_Both");
            Assert.Equal(1, (int)both["primitives"][0]["material"]);
        }

        // The review of PR #378 (2026-12-16): with the Model file field empty the bake went by the marked folder's stamp
        // alone, so an old banner extraction came back after a later bake of another file had gone to the shared folder.
        [Theory]
        //          file given, the file's answer, marked folder latest, its stamp names a banner -> the marked extraction is taken
        [InlineData(true, true, false, false, true)]      // the file has a banner: whatever lies on disk
        [InlineData(true, false, true, true, false)]      // the file has none: an old banner extraction is not this bake's
        [InlineData(false, null, true, true, true)]       // empty field: the last extraction was the banner's
        [InlineData(false, null, false, true, false)]     // empty field: a later bake went to the shared folder - THAT is the model
        [InlineData(false, null, true, false, false)]     // empty field: the marked folder holds flags only (the box decides)
        [InlineData(true, null, true, true, true)]        // a file that cannot be opened: as the empty field
        [InlineData(true, null, false, true, false)]
        public void ABannerBakeIsChosenByTheFile_OrByTheLastExtraction(bool given, bool? fileAnswer, bool markedLatest, bool stampBanner, bool expected)
            => Assert.Equal(expected, G.BannerWanted(given, fileAnswer, markedLatest, stampBanner));

        // The review of PR #379: a model file that cannot be opened must end the bake before an extraction is cleared.
        [Fact]
        public void AModelFileThatCannotBeReadIsNamedBeforeAnythingIsCleared()
        {
            string dir = Path.Combine(Path.GetTempPath(), "model-file-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string file = Path.Combine(dir, "ship.glb");
                File.WriteAllBytes(file, new byte[] { 1, 2, 3 });
                Assert.Null(G.ModelFileProblem(file));
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) Assert.Null(G.ModelFileProblem(file));   // another program still writing it, sharing: it opens
                using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Assert.StartsWith("the Model file cannot be opened (", G.ModelFileProblem(file));
                Assert.Equal("the Model file does not exist: " + Path.Combine(dir, "shp.glb"), G.ModelFileProblem(Path.Combine(dir, "shp.glb")));
                Assert.Equal("the Model file is a folder: " + dir, G.ModelFileProblem(dir));
                Assert.Equal("no Model file is named", G.ModelFileProblem(null)); Assert.Equal("no Model file is named", G.ModelFileProblem("  "));
                Assert.NotNull(G.ModelFileProblem(dir + "\\bad<name>|?.glb"));                      // a name the file system refuses is a problem, not a throw
            }
            finally { Directory.Delete(dir, true); }

            // the bake asks before its first delete, and the marked folder's stamp is read from the marked folder
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "HumankindAssetFramework.csproj"))) root = root.Parent;
            Assert.NotNull(root);
            string baker = File.ReadAllText(Path.Combine(root.FullName, "editor", "UniversalBaker.cs"));
            int asks = baker.IndexOf("string unopenable = EmpireFlagGlb.ModelFileProblem(cfg.modelFile);", StringComparison.Ordinal);
            int fails = baker.IndexOf("if (unopenable != null) return Fail(unopenable + ", StringComparison.Ordinal);
            int clears = baker.IndexOf("DeleteExtractionFile(extractArgsFull);", StringComparison.Ordinal);
            int prep = baker.IndexOf("if (!preparedSource.Run(srcFile, cfg.stripParts,", StringComparison.Ordinal);
            Assert.True(asks > 0 && fails > asks && clears > fails && prep > fails, "the model file is asked for before the prep runs and before the stamp is cleared");
            Assert.Contains("string flagStamp = Path.Combine(projRoot, flagDir, name + \".extract.args.txt\"), sharedStamp = Path.Combine(projRoot, sourceDir, name + \".extract.args.txt\");", baker);
            Assert.Contains("bool flagExtractIsLatest = haveFlagObj && File.Exists(flagStamp) &&", baker);
            Assert.Contains("bool extractedThisBake = false;", baker);
            Assert.Contains("extractedThisBake = true;", baker);
            Assert.Contains("try { File.SetLastWriteTimeUtc(extractArgsFull, DateTime.UtcNow); }", baker);
            Assert.Contains("try { return File.Exists(path) && EmpireFlagGlb.StampNamesBanner(File.ReadAllLines(path)); }", baker);
            Assert.Contains("if (!noModelFile && !sourceBanner.HasValue && bannerWanted)", baker);
            // the animated hint: only with the box clear and a Flag bone on the rig, and shown only when texels are shared
            string animated = File.ReadAllText(Path.Combine(root.FullName, "editor", "EmpireFlagBake.cs"));
            Assert.Contains("string hint = !flags && HasBone(root, EmpireFlagMask.IsFlagBone)", animated);
            Assert.Contains("return Bake((width, height) => Coverage(meshes, width, height), Gutter, atlas, name, hint);", animated);
            Assert.Contains("\"Give the flag its own texture area or try a larger Atlas size.\" + (shared > 0 ? hint : null));", animated);
        }

        [Fact]
        public void TheExtractionStampCarriesBothKinds_AndReadsThemBack()
        {
            var lines = G.StampLines("key|v3:flags4", new[] { 62, 7 }, new[] { 63, 9 });
            Assert.Equal(new[] { "key|v3:flags4", "7", "62", "banner 9", "banner 63" }, lines);
            var flags = new HashSet<int>(); var banners = new HashSet<int>();
            G.ReadStamp(lines, flags, banners);
            Assert.Equal(new[] { 7, 62 }, flags.OrderBy(x => x)); Assert.Equal(new[] { 9, 63 }, banners.OrderBy(x => x));
            Assert.True(G.StampNamesBanner(lines));
            Assert.False(G.StampNamesBanner(G.StampLines("key", new[] { 7 }, new int[0])));     // a flag extraction names no banner
            Assert.False(G.StampNamesBanner(new[] { "banner 9" }));                             // the first line is the key, whatever it says
            Assert.False(G.StampNamesBanner(new[] { "key", "banner x", "banner -1", " banner 9", "banners 9" }));
            Assert.False(G.StampNamesBanner(null)); Assert.False(G.StampNamesBanner(new string[0]));
            // a stamp from before the banner lines (bare indices only) reads as flags
            flags.Clear(); banners.Clear(); G.ReadStamp(new[] { "key|v3:flags2", "61", "62" }, flags, banners);
            Assert.Equal(new[] { 61, 62 }, flags.OrderBy(x => x)); Assert.Empty(banners);
        }

        // A piece whose every face has corners on both bones is neither kind's: it must not drop out of the log.
        [Fact]
        public void APieceWhollyAcrossTheTwoBonesIsNamed()
        {
            var m = ShipWithBanner();
            m.Part("Mesh_Across", m.Piece(m.Vertices(new[] { 1, 1, 2, 2 }), TwoFaces, 1));   // both faces: two corners on one bone, one on the other
            foreach (bool flags in new[] { true, false })
            {
                var marked = G.Mark(m.Glb(), flags);
                string note = Assert.Single(marked.Notes);
                Assert.Contains("part 'Mesh_Across' piece 0", note); Assert.Contains("2 of 2 face(s) have corners on the Flag bone and on the Banner bone", note);
                Assert.Equal(flags ? 3 : 1, marked.Pieces);   // the ship's own pieces, never this one
            }
        }

        [Fact]
        public void TheBannerProbeReadsTheJsonChunkAlone_AndAnswersNoForWhatItCannotRead()
        {
            string dir = Path.Combine(Path.GetTempPath(), "banner-probe-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string With(string name, byte[] bytes) { string path = Path.Combine(dir, name); File.WriteAllBytes(path, bytes); return path; }
                var banner = ShipWithBanner().Glb();
                Assert.True(G.NamesBannerJoint(With("banner.glb", banner)));
                Assert.True(G.NamesBannerJoint(With("converted.GLB", ShipWithBanner("b013_Banner").Glb())));
                Assert.False(G.NamesBannerJoint(With("flag.glb", Ship().Glb())));                                   // a Flag joint is no banner
                // a node NAMED Banner that no skin lists is no joint
                var named = Ship(); named.Part("Banner", named.Piece(named.Vertices(new[] { 0, 0, 0, 0 }), TwoFaces, 0));
                Assert.False(G.NamesBannerJoint(With("named.glb", named.Glb())));
                // the JSON chunk alone: the rest of the file cut away still answers
                int jsonEnd = 20 + (int)BitConverter.ToUInt32(banner, 12);
                Assert.True(G.NamesBannerJoint(With("cut.glb", banner.Take(jsonEnd).ToArray())));
                Assert.False(G.NamesBannerJoint(With("short.glb", banner.Take(jsonEnd - 8).ToArray())));          // the chunk itself cut: no
                Assert.False(G.NamesBannerJoint(With("garbage.glb", Encoding.ASCII.GetBytes("not a glb at all, twenty bytes or more"))));
                Assert.False(G.NamesBannerJoint(With("other.fbx", banner)));                                      // only a .glb is asked
                var invalid = Ship();
                invalid.Root["skins"] = new JArray
                {
                    JValue.CreateNull(), new JObject { ["joints"] = new JArray { -1, 4294967296L, long.MaxValue, 0 } }
                };
                Assert.False(G.NamesBannerJoint(With("invalid-skin.glb", invalid.Glb())));
                var validAfterInvalid = ShipWithBanner();
                ((JArray)validAfterInvalid.Root["skins"]).Insert(0, JValue.CreateNull());
                Assert.True(G.NamesBannerJoint(With("valid-skin.glb", validAfterInvalid.Glb())));
                Assert.False(G.NamesBannerJoint(Path.Combine(dir, "missing.glb")));
                Assert.False(G.NamesBannerJoint(null)); Assert.False(G.NamesBannerJoint(""));
                // the probe's third answer: a file that is NAMED and cannot be opened is "not known", never "no banner"
                Assert.Null(G.ProbeBannerJoint(Path.Combine(dir, "missing.glb")));
                string locked = With("locked.glb", banner);
                using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Assert.Null(G.ProbeBannerJoint(locked));
                Assert.True(G.ProbeBannerJoint(locked));                                                          // released: it answers
                Assert.Equal(false, G.ProbeBannerJoint(With("flag2.glb", Ship().Glb())));
                Assert.Equal(false, G.ProbeBannerJoint(Path.Combine(dir, "missing.fbx")));                        // another format is not asked at all
                Assert.Equal(false, G.ProbeBannerJoint(null)); Assert.Equal(false, G.ProbeBannerJoint(With("garbage2.glb", new byte[64])));
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
