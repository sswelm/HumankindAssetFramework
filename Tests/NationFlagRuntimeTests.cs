using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The run-time half of "a unit shows its owner's nation flag" (Patches/UniversalInject.NationFlags.cs), from the
    // pawn hook's call to the descriptor the pawn ends up with, on stand-ins that carry the member names the plugin
    // reflects on: a pawn manager with its two tables, a definition add-on with its fragment entries (FakeFragment.Load
    // is the game's FragmentEntry.Load as decompiled, less the layer registration), a pawn entry with its descriptor
    // id and the owner's three colours. What does NOT run here, behind two seams: the engine's clock, and the step
    // that clones a layer and reads a picture file (a live Unity). The game's read of the empires is replaced by
    // SetNationOwners, the function it hands its result to.
    public class NationFlagRuntimeTests : IDisposable
    {
        struct Desc { public float MinX, MinY, MinZ, MaxX, MaxY, MaxZ; public uint BonesCount; public uint StartFragment; public uint FragmentCount; }
        struct GFrag { public uint SkinnedMeshIndex; public uint EncodedMeshAndVisualParticleCountFxMeshIndex; public uint BoneIndex; public uint FxOutputLayerIndex; }
        struct Entry { public int PawnDescriptorId; public int SkeletonId; public uint PrimaryEmpireColor, SecondaryEmpireColor, ThirdEmpireColor; }
        struct Smi { public string MeshName; }

        sealed class FakeManager
        {
            Desc[] gpuPawnDescriptorEntries = new Desc[256];
            GFrag[] gpuPawnDescriptorFragmentEntries = new GFrag[256];
            int persistentFragmentEntryCount, persistentPawnDefinitionCount;
            int temporaryFragmentEntryCount, temporaryPawnDefinitionCount;
            bool descriptorBufferDirty;
            public Desc[] Descs => gpuPawnDescriptorEntries;
            public GFrag[] Frags => gpuPawnDescriptorFragmentEntries;
            public int Tail { get => persistentFragmentEntryCount; set => persistentFragmentEntryCount = value; }
            public int Registered { get => persistentPawnDefinitionCount; set => persistentPawnDefinitionCount = value; }
            public bool Dirty { get => descriptorBufferDirty; set => descriptorBufferDirty = value; }
            public int RegisterTemporary(FakeAddon addon)
            {
                int id = persistentPawnDefinitionCount + temporaryPawnDefinitionCount++;
                Register(this, addon, id, persistentFragmentEntryCount + temporaryFragmentEntryCount);
                temporaryFragmentEntryCount += addon.FragmentEntries.Length;
                return id;
            }
            public void Unload() { gpuPawnDescriptorEntries = null; gpuPawnDescriptorFragmentEntries = null; }   // PawnManager.UnloadDescriptor
            public void LoadAgain() { gpuPawnDescriptorEntries = new Desc[256]; gpuPawnDescriptorFragmentEntries = new GFrag[256]; persistentFragmentEntryCount = 0; persistentPawnDefinitionCount = 0; }   // PawnManager.LoadDescriptor
        }

        sealed class FakeLayer { public int LayerIndex; public string name; }

        sealed class FakeCollection
        {
            public string name;
            public Smi[] skinnedMeshInfos = new Smi[0];
            public Dictionary<string, uint> meshes = new Dictionary<string, uint>();
            public uint GetFxMeshIndex(string meshName) => meshes.TryGetValue(meshName, out uint i) ? i : 0u;
            public int GetBoneIndex(string boneName) => boneName == "Base" ? 1 : 0;
            public void Add(string mesh, uint index) { meshes[mesh] = index; skinnedMeshInfos = skinnedMeshInfos.Concat(new[] { new Smi { MeshName = mesh } }).ToArray(); }
        }

        struct FakeFragment
        {
            public uint EncodedMeshAndVisualParticleCount;
            public uint BoneIndex;
            public int SlotIndex;
            private FakeCollection meshCollection;
            private string meshName;
            private string boneName;
            private object fxOutputLayer;
            public object FxOutputLayer => fxOutputLayer;
            public FakeFragment(int slotIndex, FakeCollection meshCollection, string meshName, object fxOutputLayer, string boneName)
            {
                SlotIndex = slotIndex; EncodedMeshAndVisualParticleCount = 0u; BoneIndex = 0u;
                this.meshCollection = meshCollection; this.meshName = meshName; this.boneName = boneName; this.fxOutputLayer = fxOutputLayer;
            }
            public bool Load(FakeCollection skeleton, object renderer, object meshContentManager, int meshLayerIndex)
            {
                if (fxOutputLayer == null) return false;
                uint index = 0u;
                if (!string.IsNullOrEmpty(meshName)) index = meshCollection != null ? meshCollection.GetFxMeshIndex(meshName) : skeleton.GetFxMeshIndex(meshName);
                if (index != 0) { EncodedMeshAndVisualParticleCount = 0x1D000000u + index; BoneIndex = !string.IsNullOrEmpty(boneName) ? (uint)skeleton.GetBoneIndex(boneName) : 0u; }
                else { EncodedMeshAndVisualParticleCount = 0u; BoneIndex = 0u; }
                return true;
            }
        }

        sealed class FakeAddon { public FakeFragment[] FragmentEntries; public int PawnDefinitionId = -1; public FakeCollection Skeleton; }
        sealed class FakeRenderer
        {
            public const int GIRRenderMaxLayerCount = 8;
            public FakeLayer[] fxOutputLayers = new FakeLayer[0];
        }
        sealed class FakeAnimationManager { public FakeRenderer FxComponentRenderer = new FakeRenderer(); public object FxComponentMeshContentManager = new object(); public int FXMeshLayerIndex = 2; }

        const string Model = "SailFrigate", Dutch = "Civilization_Era4_Holland", Russians = "Civilization_Era5_RussianEmpire", English = "Civilization_Era3_English";
        const string Body = "Unit_Era4_Common_Privateers_01", Chunk = "SailFrigate_ModelMesh_Flag", Picture = "SailFrigate_NationFlagMesh";
        const int BaseDesc = 40;
        const int Zone = 60 + NationFlagDescriptors.ZoneGap;   // the first variant id: above the 60 definitions the scene's manager has registered
        const int FragmentZone = 120 + NationFlagDescriptors.ZoneGap;
        static readonly uint[] DutchColours = { 0xFF0000AAu, 0xFFFFFFFFu, 0xFF112233u }, RussianColours = { 0xFF00AA00u, 0xFF000000u, 0xFF445566u };

        float clock = 100f; int frame = 1000;
        readonly Dictionary<string, UniversalInject.NationLayer> layers = new Dictionary<string, UniversalInject.NationLayer>();
        readonly HashSet<string> pictures = new HashSet<string> { Dutch, Russians };
        int layerAsks;
        readonly FieldInfo animMgrField = typeof(UniversalInject).GetField("animMgrRef", BindingFlags.NonPublic | BindingFlags.Static);
        readonly object animMgrBefore;
        readonly Func<float> clockBefore = UniversalInject.NationClock;
        readonly Func<int> frameBefore = UniversalInject.NationFrame;
        readonly Func<ModelEntry, string, UniversalInject.NationLayer> layerBefore = UniversalInject.NationLayerSource;

        public NationFlagRuntimeTests()
        {
            if (Plugin.Log == null) Plugin.Log = new BepInEx.Logging.ManualLogSource("test");
            animMgrBefore = animMgrField.GetValue(null);
            animMgrField.SetValue(null, new FakeAnimationManager());
            UniversalInject.ResetNationFlags();
            UniversalInject.NationClock = () => clock;
            UniversalInject.NationFrame = () => frame;
            UniversalInject.NationLayerSource = (e, nation) =>
            {
                layerAsks++;
                if (!pictures.Contains(nation)) return null;                      // no picture in the pack's flags folder
                if (!layers.TryGetValue(nation, out var layer))
                    layers[nation] = layer = new UniversalInject.NationLayer { Layer = new FakeLayer { LayerIndex = 70 + layers.Count, name = nation }, Tag = "layer of " + nation, Nation = nation };
                return layer;
            };
        }

        public void Dispose()
        {
            UniversalInject.ResetNationFlags();
            UniversalInject.NationClock = clockBefore; UniversalInject.NationFrame = frameBefore; UniversalInject.NationLayerSource = layerBefore;
            animMgrField.SetValue(null, animMgrBefore);
        }

        // A repointed frigate: body, one overflow chunk and the flag piece on the model's own layer (index 9), registered
        // as descriptor 40 with its block at 100..102; the manager's tail at 120, 60 definitions registered.
        (FakeManager pm, FakeAddon addon, FakeCollection ours, ModelEntry e) Scene(string model = Model, int baseDesc = BaseDesc, FakeManager pm = null, int blockAt = 100)
        {
            string chunk = model + "_ModelMesh_Flag", picture = model + "_NationFlagMesh";
            var ours = new FakeCollection { name = model + "_Skeleton" };
            ours.Add(Body, 11); ours.Add(model + "_ModelMesh_B", 12); ours.Add(chunk, 13); ours.Add(picture, 14);
            var own = new FakeLayer { LayerIndex = 9, name = model + "_OutputLayer" };
            var addon = new FakeAddon { Skeleton = ours, PawnDefinitionId = baseDesc, FragmentEntries = new[]
            {
                new FakeFragment(0, ours, Body, own, ""), new FakeFragment(0, ours, model + "_ModelMesh_B", own, "Base"), new FakeFragment(0, ours, chunk, own, "Base"),
            } };
            for (int i = 0; i < addon.FragmentEntries.Length; i++) addon.FragmentEntries[i].Load(ours, null, null, 2);
            var e = new ModelEntry { resourceName = model, assetDir = "C:/packs/Test" };
            e.skeleton = ours;
            UniversalInject.NoteAppended(e, addon, 1, model + "_ModelMesh_B", handProp: false);
            UniversalInject.NoteAppended(e, addon, 2, chunk, handProp: false);
            pm = pm ?? new FakeManager { Tail = 120, Registered = 60 };
            Register(pm, addon, baseDesc, blockAt);
            UniversalInject.DiscoverNationFlag(addon, e);
            return (pm, addon, ours, e);
        }

        // what the game's registration does: the add-on's entries, in order, as the descriptor's block
        static void Register(FakeManager pm, FakeAddon addon, int desc, int at)
        {
            for (int i = 0; i < addon.FragmentEntries.Length; i++)
                pm.Frags[at + i] = new GFrag { EncodedMeshAndVisualParticleCountFxMeshIndex = addon.FragmentEntries[i].EncodedMeshAndVisualParticleCount, BoneIndex = addon.FragmentEntries[i].BoneIndex, FxOutputLayerIndex = 9 };
            pm.Descs[desc] = new Desc { MaxZ = 3f, BonesCount = 2, StartFragment = (uint)at, FragmentCount = (uint)addon.FragmentEntries.Length };
        }

        static void Owners(params (uint[] colours, string nation)[] empires) =>
            UniversalInject.SetNationOwners(empires.Select(x => new NationFlagDescriptors.Owner { Primary = x.colours[0], Secondary = x.colours[1], Third = x.colours[2], Nation = x.nation }).ToList());

        // one pawn through the hook's step: the descriptor the pawn is drawn with afterwards
        static int Pawn(FakeManager pm, ModelEntry e, uint[] colours, int desc = BaseDesc)
        {
            object entry = new Entry { PawnDescriptorId = desc, SkeletonId = 5, PrimaryEmpireColor = colours[0], SecondaryEmpireColor = colours[1], ThirdEmpireColor = colours[2] };
            UniversalInject.ApplyNationFlag(pm, entry, desc, e);
            return ((Entry)entry).PawnDescriptorId;
        }

        [Fact]
        public void The_bake_s_two_pieces_make_a_model_ready_and_one_alone_does_not()
        {
            var (_, _, _, e) = Scene();
            Assert.True(e.nationFlagReady);

            // a model baked with the box clear: neither piece
            var plain = new FakeCollection { name = "Galleon_Skeleton" }; plain.Add(Body, 11);
            var ePlain = new ModelEntry { resourceName = "Galleon" }; ePlain.skeleton = plain;
            UniversalInject.DiscoverNationFlag(new FakeAddon { Skeleton = plain, FragmentEntries = new FakeFragment[0] }, ePlain);
            Assert.False(ePlain.nationFlagReady);

            // the picture copy without the flag piece in the draw list (it was never appended): not ready
            var half = new FakeCollection { name = "Carrack_Skeleton" }; half.Add(Body, 11); half.Add("Carrack_ModelMesh_Flag", 13); half.Add("Carrack_NationFlagMesh", 14);
            var eHalf = new ModelEntry { resourceName = "Carrack" }; eHalf.skeleton = half;
            UniversalInject.DiscoverNationFlag(new FakeAddon { Skeleton = half, FragmentEntries = new FakeFragment[0] }, eHalf);
            Assert.False(eHalf.nationFlagReady);
        }

        [Fact]
        public void A_unit_of_a_nation_with_a_picture_is_drawn_with_a_variant_whose_flag_piece_is_the_picture_copy_on_the_nation_s_layer()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, Russians));
            int zone = Zone;

            int drawn = Pawn(pm, e, DutchColours);

            Assert.Equal(zone, drawn);                                   // not the base: the first variant, far above the game's own
            Assert.True(pm.Descs.Length > zone);
            var v = pm.Descs[zone]; var b = pm.Descs[BaseDesc];
            Assert.Equal((uint)FragmentZone, v.StartFragment); Assert.Equal(3u, v.FragmentCount);
            Assert.Equal(2u, v.BonesCount); Assert.Equal(3f, v.MaxZ);    // bones and box of the base
            Assert.Equal(100u, b.StartFragment);                         // the base stays where it was
            Assert.Equal(120, pm.Tail);
            Assert.True(pm.Dirty);                                       // the game uploads the tables again
            Assert.Equal(pm.Frags[100], pm.Frags[FragmentZone]);                  // body
            Assert.Equal(pm.Frags[101], pm.Frags[FragmentZone + 1]);                  // overflow chunk
            var flag = pm.Frags[FragmentZone + 2];
            Assert.Equal(0x1D000000u + 14, flag.EncodedMeshAndVisualParticleCountFxMeshIndex);   // the picture copy, not the baked flag piece (13)
            Assert.Equal(70u, flag.FxOutputLayerIndex);                  // on the layer that holds the Dutch picture
            Assert.Equal(1u, flag.BoneIndex);                            // on the bone the flag piece rides
            Assert.Equal(3u, flag.SkinnedMeshIndex);                     // its place in the collection
            Assert.Equal(0x1D000000u + 13, pm.Frags[102].EncodedMeshAndVisualParticleCountFxMeshIndex);   // the base still draws the baked flag
            Assert.Equal(BaseDesc, UniversalInject.NationBaseDescriptor(pm, zone));   // the rest of the plugin reads the variant as the model's own
            Assert.Equal(7, UniversalInject.NationBaseDescriptor(pm, 7));
        }

        [Fact]
        public void Every_pawn_of_that_nation_takes_the_same_variant_and_another_nation_its_own()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, Russians));
            int zone = Zone;
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            pm.Dirty = false; int tail = pm.Tail;

            Assert.Equal(zone, Pawn(pm, e, DutchColours));               // the second pawn: nothing is written again
            Assert.False(pm.Dirty); Assert.Equal(tail, pm.Tail);
            Assert.Equal(1, layerAsks);

            Assert.Equal(zone + 1, Pawn(pm, e, RussianColours));
            Assert.Equal(71u, pm.Frags[FragmentZone + 5].FxOutputLayerIndex);         // the Russians' layer, in a block of its own
            Assert.Equal(70u, pm.Frags[FragmentZone + 2].FxOutputLayerIndex);
            Assert.Equal(120, pm.Tail);
        }

        [Fact]
        public void Flag_variants_leave_temporary_pawn_descriptors_and_fragments_intact()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int first = pm.RegisterTemporary(addon);
            var firstFragment = pm.Frags[pm.Tail];

            int variant = Pawn(pm, e, DutchColours);
            Assert.Equal(Zone + 1, variant);
            Assert.Equal((uint)(FragmentZone + 3), pm.Descs[variant].StartFragment);
            Assert.Equal(firstFragment, pm.Frags[120]);
            Assert.Equal(120, pm.Tail);
            Assert.Equal(60, pm.Registered);
            int second = pm.RegisterTemporary(addon);
            Assert.Equal(first + 1, second);
            Assert.Equal(123u, pm.Descs[second].StartFragment);
            Assert.Equal(70u, pm.Frags[FragmentZone + 5].FxOutputLayerIndex);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void A_cached_variant_is_disabled_when_game_entries_reach_either_reserved_range(bool descriptors)
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int variant = Pawn(pm, e, DutchColours);
            Assert.Equal(Zone, variant);
            if (descriptors) pm.Registered = Zone;
            else pm.Tail = FragmentZone;
            frame++;

            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(variant, UniversalInject.NationBaseDescriptor(pm, variant));
        }

        [Fact]
        public void A_nation_without_a_picture_and_a_pawn_of_no_known_empire_keep_the_baked_flag()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, English), (new uint[] { 5, 5, 5 }, ""), (new uint[] { 6, 6, 6 }, "IndependentPeople_Era1_Olmecs"));
            Assert.Equal(BaseDesc, Pawn(pm, e, RussianColours));         // the English have no picture in the flags folder
            Assert.Equal(1, layerAsks);
            Assert.Equal(BaseDesc, Pawn(pm, e, RussianColours));         // and are not looked for again on every pawn
            Assert.Equal(1, layerAsks);
            Assert.Equal(BaseDesc, Pawn(pm, e, new uint[] { 1, 2, 3 })); // colours of no empire
            Assert.Equal(BaseDesc, Pawn(pm, e, new uint[] { 5, 5, 5 })); // an empire with no nation
            Assert.Equal(BaseDesc, Pawn(pm, e, new uint[] { 6, 6, 6 })); // a faction that is not one of the game's nations
            Assert.Equal(1, layerAsks);
            Assert.False(pm.Dirty); Assert.Equal(120, pm.Tail);          // nothing was written for any of them

            // the editor copies a picture in while the game runs: found at the next look, ten seconds on
            pictures.Add(English);
            Assert.Equal(BaseDesc, Pawn(pm, e, RussianColours));
            clock += 10.5f;
            Assert.Equal(Zone, Pawn(pm, e, RussianColours));
        }

        [Fact]
        public void Two_nations_on_the_same_colours_both_keep_the_baked_flag()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch), (DutchColours, Russians));
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(0, layerAsks);
        }

        [Fact]
        public void A_model_without_the_pieces_is_left_alone()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            e.nationFlagReady = false;
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(0, layerAsks);
        }

        [Fact]
        public void A_change_to_the_base_is_followed_at_the_next_frame_and_only_once()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            pm.Dirty = false;

            // the body is encoded again in place (a hide, a re-encode): the same frame is not checked twice ...
            pm.Frags[100].EncodedMeshAndVisualParticleCountFxMeshIndex = 0x1D000000u + 99; addon.FragmentEntries[0].EncodedMeshAndVisualParticleCount = 0x1D000000u + 99;
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            Assert.Equal(0x1D000000u + 11, pm.Frags[FragmentZone].EncodedMeshAndVisualParticleCountFxMeshIndex);

            frame++;                                                     // ... the next frame's first pawn sees it
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            Assert.Equal(0x1D000000u + 99, pm.Frags[FragmentZone].EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(0x1D000000u + 14, pm.Frags[FragmentZone + 2].EncodedMeshAndVisualParticleCountFxMeshIndex);   // the picture copy stays
            Assert.Equal(120, pm.Tail);                                  // over its own block
            Assert.True(pm.Dirty);

            pm.Dirty = false; frame++;                                   // nothing changed: nothing written
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            Assert.False(pm.Dirty);
        }

        // The review's repro (PR #381): the build ends by taking the base's snapshot. When the frame's FIRST pawn after a
        // change belonged to a nation with no variant yet, that snapshot hid the change from the older variants for good.
        [Fact]
        public void A_change_followed_by_a_new_nation_s_first_pawn_still_reaches_the_older_variants()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, Russians));
            int dutch = Pawn(pm, e, DutchColours);

            pm.Frags[100].EncodedMeshAndVisualParticleCountFxMeshIndex = 0x1D000000u + 99; addon.FragmentEntries[0].EncodedMeshAndVisualParticleCount = 0x1D000000u + 99;
            frame++;
            int russian = Pawn(pm, e, RussianColours);                   // the Russians come first, and their variant is built now
            Assert.Equal(0x1D000000u + 99, pm.Frags[(int)pm.Descs[russian].StartFragment].EncodedMeshAndVisualParticleCountFxMeshIndex);
            for (int i = 0; i < 3; i++) { frame++; Assert.Equal(dutch, Pawn(pm, e, DutchColours)); }
            Assert.Equal(0x1D000000u + 99, pm.Frags[(int)pm.Descs[dutch].StartFragment].EncodedMeshAndVisualParticleCountFxMeshIndex);   // the Dutch variant followed
        }

        [Fact]
        public void A_rewrite_encodes_the_picture_copy_again_on_the_layer_as_it_is_then()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            Assert.Equal(70u, pm.Frags[FragmentZone + 2].FxOutputLayerIndex);
            ((FakeLayer)layers[Dutch].Layer).LayerIndex = 88;            // the renderer gave the layer another place
            pm.Frags[100].EncodedMeshAndVisualParticleCountFxMeshIndex = 0x1D000000u + 99; addon.FragmentEntries[0].EncodedMeshAndVisualParticleCount = 0x1D000000u + 99;
            frame++;
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            Assert.Equal(88u, pm.Frags[FragmentZone + 2].FxOutputLayerIndex);         // not the index remembered from the first write
        }

        [Fact]
        public void A_full_renderer_keeps_the_baked_flag_without_writing_a_variant()
        {
            var renderer = ((FakeAnimationManager)animMgrField.GetValue(null)).FxComponentRenderer;
            renderer.fxOutputLayers = new FakeLayer[FakeRenderer.GIRRenderMaxLayerCount];
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));

            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.False(pm.Dirty);
        }

        [Fact]
        public void Pawns_keep_the_baked_flag_when_the_owner_snapshot_disappears()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            Assert.Equal(Zone, Pawn(pm, e, DutchColours));

            UniversalInject.SetNationOwners(null);
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));

            Owners((DutchColours, Dutch));
            Assert.Equal(Zone, Pawn(pm, e, DutchColours));
        }

        [Fact]
        public void A_build_that_throws_is_one_attempt_per_retry_time_not_one_per_pawn()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int asks = 0;
            UniversalInject.NationLayerSource = (model, nation) => { asks++; throw new MissingMemberException("FxOutputLayer.renderOutputs"); };
            for (int i = 0; i < 50; i++) Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(1, asks);                                       // a game update's renamed member must not cost an exception per pawn per frame
            clock += 10.5f;
            for (int i = 0; i < 50; i++) Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(2, asks);
            Assert.Equal(120, pm.Tail); Assert.False(pm.Dirty);
        }

        [Fact]
        public void The_independent_peoples_on_one_colour_set_are_no_collision_and_a_nation_on_their_colours_names_nobody()
        {
            var said = new ConcurrentQueue<string>();
            EventHandler<BepInEx.Logging.LogEventArgs> listen = (o, a) =>
            {
                if (a.Data is string message && message.StartsWith("[NationFlag]", StringComparison.Ordinal))
                    said.Enqueue(message);
            };
            Plugin.Log.LogEvent += listen;
            try
            {
                var (pm, _, _, e) = Scene();
                uint[] minor = { 9, 9, 9 };
                // the game gives every independent people the same colours (Firstpass: MinorFactionColor), and an empty slot too
                Owners((DutchColours, Dutch), (minor, "IndependentPeople_Era1_Olmecs"), (minor, "IndependentPeople_Era2_Nubians"), (minor, ""));
                Assert.NotEqual(BaseDesc, Pawn(pm, e, DutchColours));
                Assert.Equal(BaseDesc, Pawn(pm, e, minor));
                Assert.DoesNotContain(said, line => line.Contains("shares all three"));   // nothing to report: none of them can have a flag

                // (a nation no other test collides: the warning is said once per nation for the whole process)
                const string Romans = "Civilization_Era2_Romans";
                pictures.Add(Romans);
                Owners((DutchColours, Dutch), (minor, "IndependentPeople_Era1_Olmecs"), (minor, Romans));
                Assert.Equal(BaseDesc, Pawn(pm, e, minor));              // a nation ON their colours: its units cannot be told from theirs
                Assert.Contains(said, line => line.Contains(Romans) && line.Contains("shares all three"));
                Assert.DoesNotContain(said, line => line.Contains("IndependentPeople") && line.Contains("shares all three"));
            }
            finally { Plugin.Log.LogEvent -= listen; }
        }

        [Fact]
        public void A_nation_s_picture_is_its_file_in_the_pack_s_flags_folder_and_a_model_outside_a_pack_has_none()
        {
            var e = new ModelEntry { resourceName = Model, assetDir = "C:/packs/Test" };
            Assert.Equal(System.IO.Path.Combine("C:/packs/Test", "flags", Dutch + ".png"), UniversalInject.NationPicturePath(e, Dutch));
            Assert.Null(UniversalInject.NationPicturePath(e, "IndependentPeople_Era1_Olmecs"));
            Assert.Null(UniversalInject.NationPicturePath(e, ""));
            Assert.Null(UniversalInject.NationPicturePath(new ModelEntry { resourceName = Model, assetDir = "" }, Dutch));

            // and such a model is not made ready: nothing would ever be looked for
            var ours = new FakeCollection { name = "Base_Skeleton" };
            ours.Add(Body, 11); ours.Add("Base_ModelMesh_Flag", 13); ours.Add("Base_NationFlagMesh", 14);
            var own = new FakeLayer { LayerIndex = 9 };
            var addon = new FakeAddon { Skeleton = ours, PawnDefinitionId = 44, FragmentEntries = new[] { new FakeFragment(0, ours, Body, own, ""), new FakeFragment(0, ours, "Base_ModelMesh_Flag", own, "Base") } };
            var outside = new ModelEntry { resourceName = "Base", assetDir = "" }; outside.skeleton = ours;
            UniversalInject.NoteAppended(outside, addon, 1, "Base_ModelMesh_Flag", handProp: false);
            UniversalInject.DiscoverNationFlag(addon, outside);
            Assert.False(outside.nationFlagReady);
        }

        [Fact]
        public void The_owner_s_colours_are_packed_as_the_game_packs_them_into_a_pawn()
        {
            // PawnManager.PawnEntry.EncodeColorUint(Color32): r | g << 8 | b << 16 | a << 24, after Color -> Color32
            Assert.Equal(0xFF0000FFu, UniversalInject.PackOwnerColour(new UnityEngine.Color(1f, 0f, 0f, 1f)));
            Assert.Equal(0xFFFF0000u, UniversalInject.PackOwnerColour(new UnityEngine.Color(0f, 0f, 1f, 1f)));
            Assert.Equal(0x80408020u, UniversalInject.PackOwnerColour(new UnityEngine.Color(32f / 255f, 128f / 255f, 64f / 255f, 128f / 255f)));
            Assert.Equal(0xFFFFFFFFu, UniversalInject.PackOwnerColour(new UnityEngine.Color(2f, 1.5f, 1f, 9f)));   // clamped, as the conversion clamps
        }

        // The calls that connect all of the above to the game cannot run here; held as text, like the bake's wiring.
        [Fact]
        public void The_plugin_calls_it_from_the_repoint_the_pawn_hook_the_texture_tick_and_the_re_arm()
        {
            string dir = AppContext.BaseDirectory;
            for (int i = 0; i < 8 && !System.IO.File.Exists(System.IO.Path.Combine(dir, "Patches", "UniversalInject.Pose.cs")); i++) dir = System.IO.Path.GetDirectoryName(dir);
            string Source(string file) => System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "Patches", file));
            string pose = Source("UniversalInject.Pose.cs"), inject = Source("UniversalInject.Inject.cs"), patch = Source("UniversalInjectPatch.cs");
            int force = pose.IndexOf("ForceOurSkeleton(ctx, e);", StringComparison.Ordinal), flag = pose.IndexOf("ApplyNationFlag(pawnManager, ctx, e);", StringComparison.Ordinal);
            Assert.True(force > 0 && flag > force && flag - force < 200, "the pawn hook gives a pawn its nation's variant right after it forces our skeleton");
            Assert.Contains("descId = NationBaseDescriptor(pawnManager, ReadDescId(entry)),", pose);            // a model's descriptor is never learned from a variant's id
            int chunks = inject.IndexOf("InjectExtraMeshFragments(addon, animMgr, e.skeleton, e);", StringComparison.Ordinal), found = inject.IndexOf("DiscoverNationFlag(addon, e);", StringComparison.Ordinal);
            Assert.True(chunks > 0 && found > chunks, "the flag piece is looked for after the chunks are appended: it is one of them");
            Assert.Contains("TickNationFlags();", inject);                                     // the layers' paint is held and the owners are read
            int reset = patch.IndexOf("ResetNationFlags();", StringComparison.Ordinal), bulk = patch.IndexOf("SessionState.Reset(SessionScope.Model)", StringComparison.Ordinal);
            Assert.True(reset > 0 && reset < bulk, "the re-arm destroys the nation layers before the registry's bulk clear");
            Assert.Contains("NationBaseDescriptor(knownManagers[m], ReadDescId(slot))", Source("UniversalInject.SmokeTest.cs"));   // the smoke reads a variant as its model's pawn
        }

        [Fact]
        public void A_base_that_is_repointed_with_one_more_piece_takes_its_variants_along()
        {
            var (pm, addon, ours, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, Russians));
            int dutch = Pawn(pm, e, DutchColours), russian = Pawn(pm, e, RussianColours);

            // a hand prop is appended: the add-on's list grows and the descriptor moves to a new block of four at the tail
            ours.Add("M60_DistrictMesh", 15);
            var prop = new FakeFragment(0, ours, "M60_DistrictMesh", new FakeLayer { LayerIndex = 30 }, "Base"); prop.Load(ours, null, null, 2);
            addon.FragmentEntries = addon.FragmentEntries.Concat(new[] { prop }).ToArray();
            int at = pm.Tail; Register(pm, addon, BaseDesc, at); pm.Tail = at + 4;
            frame++;

            Assert.Equal(dutch, Pawn(pm, e, DutchColours));              // the same variant ids
            Assert.Equal(russian, Pawn(pm, e, RussianColours));
            foreach (int id in new[] { dutch, russian })
            {
                var v = pm.Descs[id];
                Assert.Equal(4u, v.FragmentCount);
                int s = (int)v.StartFragment;
                Assert.True(s >= at + 4);                                // a new block: the old one of three could not hold it
                Assert.Equal(0x1D000000u + 14, pm.Frags[s + 2].EncodedMeshAndVisualParticleCountFxMeshIndex);
                Assert.Equal(0x1D000000u + 15, pm.Frags[s + 3].EncodedMeshAndVisualParticleCountFxMeshIndex);   // the prop is drawn with the flag
            }
            Assert.NotEqual(pm.Descs[dutch].StartFragment, pm.Descs[russian].StartFragment);
        }

        [Fact]
        public void A_formation_scale_s_swap_of_the_collection_encodes_the_picture_copy_from_the_new_one()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);

            // FormationOverride.MaybeScaleFragments: every entry rebuilt against a scaled clone of the collection
            var scaled = new FakeCollection { name = "SailFrigate_Skeleton_HAFs" };
            scaled.Add(Body, 211); scaled.Add("SailFrigate_ModelMesh_B", 212); scaled.Add(Chunk, 213); scaled.Add(Picture, 214);
            var own = new FakeLayer { LayerIndex = 9 };
            addon.Skeleton = scaled;
            addon.FragmentEntries = new[] { new FakeFragment(0, scaled, Body, own, ""), new FakeFragment(0, scaled, "SailFrigate_ModelMesh_B", own, "Base"), new FakeFragment(0, scaled, Chunk, own, "Base") };
            for (int i = 0; i < 3; i++) addon.FragmentEntries[i].Load(scaled, null, null, 2);
            Register(pm, addon, BaseDesc, 100);
            frame++;

            Assert.Equal(zone, Pawn(pm, e, DutchColours));
            Assert.Equal(0x1D000000u + 211, pm.Frags[FragmentZone].EncodedMeshAndVisualParticleCountFxMeshIndex);
            Assert.Equal(0x1D000000u + 214, pm.Frags[FragmentZone + 2].EncodedMeshAndVisualParticleCountFxMeshIndex);   // the SCALED picture copy
        }

        [Fact]
        public void A_draw_list_rebuilt_without_the_flag_piece_sends_the_pawns_back_to_the_base()
        {
            var (pm, addon, ours, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            Assert.NotEqual(BaseDesc, zone);

            // the game rebuilt the list from the definition: two entries, the flag piece gone, the descriptor follows
            addon.FragmentEntries = addon.FragmentEntries.Take(2).ToArray();
            Register(pm, addon, BaseDesc, 100);
            frame++;
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));           // never a variant that draws a piece the base lost
            Assert.Equal(zone, UniversalInject.NationBaseDescriptor(pm, zone));   // the dropped variant is nobody's any more

            // the plugin appends the piece again at the add-on's next Load: the pawns get their flag back, under the same id
            var own = new FakeLayer { LayerIndex = 9 };
            var again = new FakeFragment(0, ours, Chunk, own, "Base"); again.Load(ours, null, null, 2);
            addon.FragmentEntries = addon.FragmentEntries.Concat(new[] { again }).ToArray();
            UniversalInject.NoteAppended(e, addon, 2, Chunk, handProp: false);
            Register(pm, addon, BaseDesc, 100);
            clock += 1.5f; frame++;
            Assert.Equal(zone, Pawn(pm, e, DutchColours));
        }

        [Fact]
        public void A_nation_that_changes_its_culture_changes_its_flag()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int dutch = Pawn(pm, e, DutchColours);
            Owners((DutchColours, Russians));                            // the same empire, the same colours, the next era's culture
            int russian = Pawn(pm, e, DutchColours);
            Assert.NotEqual(dutch, russian);
            Assert.Equal(71u, pm.Frags[(int)pm.Descs[russian].StartFragment + 2].FxOutputLayerIndex);
            Owners((DutchColours, Dutch));                               // and back: the first variant, not a third
            Assert.Equal(dutch, Pawn(pm, e, DutchColours));
        }

        [Fact]
        public void Two_models_share_a_nation_s_layer_and_each_has_its_own_variant()
        {
            var (pm, _, _, frigate) = Scene();
            var (_, _, _, galleon) = Scene("Galleon", baseDesc: 41, pm: pm, blockAt: 110);
            Owners((DutchColours, Dutch));
            int a = Pawn(pm, frigate, DutchColours, 40), b = Pawn(pm, galleon, DutchColours, 41);
            Assert.NotEqual(a, b);
            Assert.Equal(40, UniversalInject.NationBaseDescriptor(pm, a)); Assert.Equal(41, UniversalInject.NationBaseDescriptor(pm, b));
            Assert.Equal(70u, pm.Frags[(int)pm.Descs[a].StartFragment + 2].FxOutputLayerIndex);
            Assert.Equal(70u, pm.Frags[(int)pm.Descs[b].StartFragment + 2].FxOutputLayerIndex);   // one layer for the Dutch picture
            Assert.Single(layers);
        }

        [Fact]
        public void New_tables_without_a_re_arm_forget_every_variant_before_a_pawn_is_given_one()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            Assert.NotEqual(BaseDesc, zone);

            // a new session's manager: the old one unloaded, fresh tables of 256, the same definition registered again
            pm.Unload();
            var next = new FakeManager { Tail = 50, Registered = 20 };
            Register(next, addon, BaseDesc, 10);
            frame++;
            Assert.Equal(BaseDesc, Pawn(next, e, DutchColours));         // this pawn: the base. An id past the new table would draw nothing
            int rebuilt = Pawn(next, e, DutchColours);                   // the next: a variant in the new tables
            Assert.Equal(20 + NationFlagDescriptors.ZoneGap, rebuilt);
            Assert.Equal((uint)(50 + NationFlagDescriptors.ZoneGap), next.Descs[rebuilt].StartFragment);
            Assert.Equal(120, pm.Tail);                                  // the old manager is not written again
        }

        [Fact]
        public void The_same_manager_with_fresh_tables_forgets_its_variants_too()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            Assert.Equal(Zone, Pawn(pm, e, DutchColours));
            // the manager's own Unload and Load within one object (a reload): tables of 256 again, nothing registered yet
            pm.LoadAgain();
            Register(pm, addon, BaseDesc, 10); pm.Tail = 13; pm.Registered = 41;
            frame++;
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));           // an id past the new table would draw nothing
            Assert.Equal(41 + NationFlagDescriptors.ZoneGap, Pawn(pm, e, DutchColours));
            Assert.Equal((uint)(13 + NationFlagDescriptors.ZoneGap), pm.Descs[41 + NationFlagDescriptors.ZoneGap].StartFragment);
        }

        [Fact]
        public void A_second_manager_beside_a_live_first_does_not_make_the_variants_thrash()
        {
            var (pm, addon, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            pm.Dirty = false;

            // the game loads one pawn manager at a time; should a second ever add pawns while the first lives, the two
            // taking turns must not throw the variants away and build them again pawn by pawn
            var second = new FakeManager { Tail = 50, Registered = 20 };
            Register(second, addon, BaseDesc, 10);
            for (int i = 0; i < 3; i++)
            {
                frame++;
                Assert.Equal(BaseDesc, Pawn(second, e, DutchColours));   // its pawns: the baked flag
                Assert.Equal(zone, Pawn(pm, e, DutchColours));           // the first's: their variant, untouched
            }
            Assert.Equal(120, pm.Tail); Assert.False(pm.Dirty);
            Assert.Equal(50, second.Tail); Assert.False(second.Dirty);
            Assert.Equal(256, second.Descs.Length);
            Assert.Equal(zone, UniversalInject.NationBaseDescriptor(second, zone));
        }

        [Fact]
        public void A_descriptor_whose_block_lies_outside_the_table_gets_no_variant_and_no_pawn_an_unwritten_one()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            pm.Descs[BaseDesc].StartFragment = 5000;                     // a table the game has not caught up with: never read past it
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));
            Assert.Equal(120, pm.Tail); Assert.False(pm.Dirty);
            pm.Descs[BaseDesc].StartFragment = 100;
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));           // not tried again on every pawn
            clock += 10.5f;
            Assert.Equal(Zone, Pawn(pm, e, DutchColours));
        }

        [Fact]
        public void The_re_arm_clears_the_session_and_the_next_one_starts_from_nothing()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch));
            int zone = Pawn(pm, e, DutchColours);
            UniversalInject.ResetNationFlags();
            Assert.Equal(zone, UniversalInject.NationBaseDescriptor(pm, zone));
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));           // no owners, and the model must be found again

            var (pm2, _, _, e2) = Scene();
            Owners((DutchColours, Dutch));
            Assert.Equal(Zone, Pawn(pm2, e2, DutchColours));
        }

        [Fact]
        public void A_game_that_registers_into_the_variants_room_switches_the_feature_off_for_the_session()
        {
            var (pm, _, _, e) = Scene();
            Owners((DutchColours, Dutch), (RussianColours, Russians));
            int zone = Pawn(pm, e, DutchColours);
            pm.Registered = zone;                                        // cannot happen in a real game (thousands of definitions): the guard must still hold
            Assert.Equal(BaseDesc, Pawn(pm, e, RussianColours));
            Assert.Equal(BaseDesc, Pawn(pm, e, DutchColours));           // off: also for the variant already written
            UniversalInject.ResetNationFlags();                          // until the next session
            var (pm2, _, _, e2) = Scene();
            Owners((DutchColours, Dutch));
            Assert.NotEqual(BaseDesc, Pawn(pm2, e2, DutchColours));
        }

        class FakeEmpire { public UnityEngine.Color PrimaryColor, SecondaryColor, TertiaryColor; public string CurrentFactionDefinitionName; }
        class FakeGame { public FakeEmpire[] EmpireInfo; public int NumberOfMajorEmpires; }

        [Fact]
        public void An_independent_people_called_after_a_nation_does_not_claim_its_flag()
        {
            FakeEmpire Empire(float red, string nation) { var c = new UnityEngine.Color(red, 0, 0, 1); return new FakeEmpire { PrimaryColor = c, SecondaryColor = c, TertiaryColor = c, CurrentFactionDefinitionName = nation }; }
            // as in a game of turn 180: two of the independent peoples have a nation's name, and all of them the same colours
            var game = new FakeGame { NumberOfMajorEmpires = 2, EmpireInfo = new[] { Empire(0.1f, Dutch), Empire(0.2f, "Civilization_Era6_USSR"), Empire(0.9f, "IndependentPeople_Era1_Olmecs"), Empire(0.9f, Dutch), null, Empire(0.9f, "Civilization_Era5_Mexico") } };
            var owners = UniversalInject.OwnersOf(game);
            Assert.Equal(new[] { Dutch, "Civilization_Era6_USSR", "", "", "" }, owners.Select(o => o.Nation));
            Assert.Empty(NationFlagDescriptors.BuildOwners(owners).Shared);

            game.EmpireInfo[1] = Empire(0.9f, "Civilization_Era6_USSR");      // a player's empire in the independents' colours: still said
            Assert.Contains("Civilization_Era6_USSR", NationFlagDescriptors.BuildOwners(UniversalInject.OwnersOf(game)).Shared);
            Assert.Null(UniversalInject.OwnersOf(new object()));
        }
    }
}
