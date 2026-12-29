// CameraIconTurn.cs — the map's tile yield icons turn with a turned map (2026-12-29).
//
// WHY: with free map rotation (CameraFreeRotate.cs) the yield icons still lie on the map facing north: from behind
// they are upside down (user's screenshot, 2026-12-28: "we also need to rotate the surface icons").
//
// WHAT CANNOT BE CHANGED: the game's kernel CSAddFIMSParticle writes every icon's two directions as constants (+z up,
// +x right), every frame, and its render shader ("Amplitude/ParticleRenderFeedback Implementation") is compiled code.
//
// HOW: that shader works in whatever frame its camera values describe. Per corner it does
//     world  = the particle's place, decoded with _EncodingCamera0Position / XAxis / YAxis / ZAxis
//     corner = world + right * .. + up * ..          (the two constant directions; _IconAltitude along z)
//     clip   = _CameraWorldToClipMatrix * corner
// Give it the encoding camera turned BACK by the heading (R^-1) and the matrix times the turn (M * R):
//     clip = M * R * (R^-1 * world + offset) = M * (world + R * offset)
// so every icon turns about its own centre by the heading, and nothing else moves. The five values are written on the
// icon layers' MATERIALS, where they shadow the game's globals for those materials alone. The pixel programs read none
// of the five (tools/yield_shader_build.sh draws the turned frame with the game's own shader).
//   • Hk_CameraMatrixBound / Hk_CameraMatrixBoundPlain (postfixes on RenderPipelineUtilities.BindCameraMatrixUniforms):
//     the matrix the game bound last. It binds several a frame (with and without the anti-aliasing jitter).
//   • Hk_IconPassFetched (postfix on CameraGraphicService.GetCommandBuffers): the pass that holds the icon layers'
//     command buffers is about to be executed, so the matrix bound last is the one its draws will see.
//   • MAIN THREAD (Plugin.Update -> CameraIconTurn.Tick): the first turn of a session, then which layers, render
//     outputs and command buffers. The MATERIALS are read in the pass hook: the game makes a layer's full-size
//     material in the camera's pre-cull, after Plugin.Update (FxOutputLayer.NeedCommandOrAllocationUpdate ->
//     RenderOutput.UseHighResMaterial), and a list taken earlier would miss it for the frame it is first drawn in.
//   • SWITCH: [Factory] TurnYieldIconsWithMap (on by default; a box in the F8 window), and it starts only with
//     FreeCameraRotation on.
//
// A MATERIAL ONCE WRITTEN KEEPS HAF'S VALUES for as long as it lives: this code knows no call that takes a value off
// a material (not probed). So nothing is written until the map is first turned; from then on HAF writes these
// materials every frame, the plain (unturned) frame when there is nothing to turn. A player who never turns the map
// is never touched, and until that first turn the three hooks return on one bool test.
//
// IconFrame below is the pure half (Tests/CameraIconTurnTests.cs).
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace HumankindAssetFramework
{
    // The matrix the game binds for a camera's draws (the overload with the jitter: it hands the matrix out).
    [HarmonyPatch]
    internal static class Hk_CameraMatrixBound
    {
        internal static MethodBase TargetMethod() => AccessTools.Method(GameBinding.RenderPipelineUtilities, "BindCameraMatrixUniforms", new[]
        {
            typeof(Camera), typeof(Vector2), typeof(Vector2), typeof(Rect), typeof(CommandBuffer), typeof(bool), typeof(bool),
            typeof(Matrix4x4).MakeByRefType(), typeof(Matrix4x4).MakeByRefType(),
        });
        static void Postfix(Camera camera, ref Matrix4x4 worldToClip)
        {
            if (CameraIconTurn.Listening) CameraIconTurn.OnMatrixBound(camera, worldToClip);
        }
    }

    // The same, bound from the camera as it is (no jitter): the game works the matrix out and hands nothing back, so it
    // is worked out again here from the same two inputs.
    [HarmonyPatch]
    internal static class Hk_CameraMatrixBoundPlain
    {
        internal static MethodBase TargetMethod() => AccessTools.Method(GameBinding.RenderPipelineUtilities, "BindCameraMatrixUniforms", new[]
        {
            typeof(Camera), typeof(CommandBuffer), typeof(bool), typeof(bool),
        });
        static void Postfix(Camera camera, bool useRenderTexture)
        {
            if (!CameraIconTurn.Listening || camera == null) return;
            long t = FrameCost.Begin();
            try { CameraIconTurn.OnMatrixBound(camera, GL.GetGPUProjectionMatrix(camera.projectionMatrix, useRenderTexture) * camera.worldToCameraMatrix); }
            catch (Exception ex) { Plugin.LogOnceWarning("iconturn:bound", "[IconTurn] the camera matrix hook threw: " + ex); }
            FrameCost.End(FrameCost.CameraIconPass, t);
        }
    }

    // A pass's command buffers are fetched to be executed. The pass is known by its content: the icon layers' own
    // command buffers (no game struct has to be read, and nothing is allocated).
    [HarmonyPatch]
    internal static class Hk_IconPassFetched
    {
        internal static MethodBase TargetMethod()
        {
            var service = GameBinding.CameraGraphicService;
            if (service == null) return null;
            foreach (var m in service.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (m.Name != "GetCommandBuffers") continue;
                var p = m.GetParameters();
                if (p.Length == 2 && p[1].ParameterType == typeof(List<CommandBuffer>) && p[0].ParameterType.Name == "RenderPass") return m;
            }
            return null;
        }
        static void Postfix(List<CommandBuffer> commandBuffers)
        {
            if (!CameraIconTurn.Listening) return;
            long t = FrameCost.Begin();
            try { CameraIconTurn.OnPassFetched(commandBuffers); }
            catch (Exception ex) { Plugin.LogOnceWarning("iconturn:pass", "[IconTurn] the icon pass hook threw (the yield icons may be drawn out of place until the next load): " + ex); }
            FrameCost.End(FrameCost.CameraIconPass, t);
        }
    }

    /// <summary>The five values the icon shader is given for a heading.</summary>
    internal struct IconFrameValues
    {
        internal Vector4 Position, X, Y, Z;
        internal Matrix4x4 Clip;
    }

    /// <summary>The frame the icon shader is given for a heading: the encoding camera turned back, the matrix times
    /// the turn. Pure: floats, Unity's value types and nothing native.</summary>
    internal static class IconFrame
    {
        internal const float Turned = 0.01f;   // degrees: a heading under this is north

        // The turn about the map's up axis by a heading: north (+z) goes to (sin, 0, cos), the direction a camera
        // with that heading looks along the map; +x goes to (cos, 0, -sin), that camera's right.
        internal static Vector3 Turn(Vector3 v, float sin, float cos) => new Vector3(v.x * cos + v.z * sin, v.y, -v.x * sin + v.z * cos);

        // An encoding camera value with that turn undone; its fourth component is kept.
        internal static Vector4 TurnBack(Vector4 v, float sin, float cos) => new Vector4(v.x * cos - v.z * sin, v.y, v.x * sin + v.z * cos, v.w);

        // M * R: the columns of M mixed as the turn mixes x and z.
        internal static Matrix4x4 TimesTurn(Matrix4x4 m, float sin, float cos)
        {
            var c0 = m.GetColumn(0);
            var c2 = m.GetColumn(2);
            var r = m;
            r.SetColumn(0, c0 * cos - c2 * sin);
            r.SetColumn(2, c0 * sin + c2 * cos);
            return r;
        }

        internal static void SinCos(float headingDegrees, out float sin, out float cos)
        {
            double a = headingDegrees * Math.PI / 180.0;
            sin = (float)Math.Sin(a);
            cos = (float)Math.Cos(a);
        }

        /// <summary>A camera's yaw as Unity reports it (0..360, turning right counts up) as the map's heading, in
        /// (-180, 180]: the turn the icons are given, with its sign.</summary>
        internal static float Heading(float cameraYaw)
        {
            float h = cameraYaw % 360f;
            if (h > 180f) h -= 360f;
            else if (h <= -180f) h += 360f;
            return h;
        }

        /// <summary>The whole frame for a heading from the game's own values of this frame: its encoding camera (place
        /// and three axes) turned back, its camera matrix times the turn. Under <see cref="Turned"/> the game's own
        /// values, to the bit.</summary>
        internal static IconFrameValues For(Vector4 position, Vector4 x, Vector4 y, Vector4 z, Matrix4x4 worldToClip, float heading)
        {
            float sin = 0f, cos = 1f;
            if (Math.Abs(heading) >= Turned) SinCos(heading, out sin, out cos);
            return new IconFrameValues
            {
                Position = TurnBack(position, sin, cos), X = TurnBack(x, sin, cos), Y = TurnBack(y, sin, cos), Z = TurnBack(z, sin, cos),
                Clip = TimesTurn(worldToClip, sin, cos),
            };
        }
    }

    internal static class CameraIconTurn
    {
        const string GameShader = "Amplitude/ParticleRenderFeedback";   // the game's runtime materials carry its "... Implementation"
        const string OwnShader = "HAF/YieldIcons";
        const float FindEverySeconds = 1f;
        const int FindsBeforeWarning = 10;

        // Main-thread state (Plugin.Update, and the render loop's hooks, which the game runs on the main thread).
        static UnityEngine.Object gameLayer;   // the game's yield icon layer
        static UnityEngine.Object engagedLayer;   // the layer whose materials HAF has written
        static float nextFindAt, nextListedAt;
        static int findsFailed;
        static Camera mapCamera;               // the camera of the mover free rotation holds: read for a session's first turn
        static bool armed;                     // that camera was turned: the layers are read and the hooks listen
        static bool engaged;                   // HAF has written this session's icon materials: it writes them every frame from now on
        static bool hooksChecked, hooksWhole;
        static Camera boundCamera;             // the camera of the matrix below
        static Matrix4x4 boundMatrix;
        static int boundFrame = -1;
        static int frame;

        [SessionScoped(Manual = "CameraIconTurn.Refresh rebuilds it from the live layers every frame it runs; emptied when no layer is loaded")]
        static readonly List<CommandBuffer> buffers = new List<CommandBuffer>();
        [SessionScoped(Manual = "CameraIconTurn.Refresh rebuilds it from the live layers every frame it runs; emptied when no layer is loaded")]
        static readonly List<object> outputs = new List<object>();
        [SessionScoped(Manual = "CameraIconTurn.OnPassFetched rebuilds it from the outputs each time the icon pass is fetched")]
        static readonly List<Material> materials = new List<Material>();
        // A shader's name is a new string each time it is read: each shader is judged once.
        [SessionScoped(Manual = "CameraIconTurn.Refresh empties both when the game's layer is found anew; a handful of shaders at most")]
        static readonly List<Shader> iconShaders = new List<Shader>(), otherShaders = new List<Shader>();
        [ProcessLived("literal field-name table: the material slots of one render pass")]
        static readonly string[] MatFields = { "currentRenderMaterial", "runTimeRenderMaterial", "highResRunTimeRenderMaterial" };
        [ProcessLived("shader property ids of five literal names: filled once")]
        static int[] ids;

        /// <summary>Whether the hooks have anything to do: read by each of them first. False until the map is first
        /// turned in a session, so a game without free rotation, or a map never turned, pays one bool test a call.</summary>
        internal static bool Listening => armed || engaged;

        static bool Wanted => Plugin.FreeCameraRotation.Value && Plugin.TurnYieldIconsWithMap.Value;

        internal static void BindSettings(ConfigFile config)
        {
            Plugin.TurnYieldIconsWithMap = config.Bind("Factory", "TurnYieldIconsWithMap", true,
                "With FreeCameraRotation: turn the map's tile yield icons with the map, so they stay upright on the screen. " +
                "true = on (default); false = they keep facing north, as the game draws them. Also a box in the F8 window.");
        }

        // The F8 window's box (main thread). Returns whether the config write succeeded.
        internal static bool SetEnabled(bool on)
        {
            if (Plugin.TurnYieldIconsWithMap.Value == on) return true;
            bool saved = true;
            try { Plugin.TurnYieldIconsWithMap.Value = on; }
            catch (Exception ex)
            {
                saved = false;
                Plugin.Log.LogWarning("[IconTurn] could not save the icon turn setting to the config file: " + ex.Message);
            }
            Plugin.Log.LogInfo(on ? "[IconTurn] the yield icons turn with the map: switched on" : "[IconTurn] the yield icons turn with the map: switched off (they face north)");
            return saved;
        }

        // ---------------- MAIN THREAD (Plugin.Update) ----------------
        internal static void Tick()
        {
            // The map camera, every 15th frame: the one free rotation holds, none with a switch off. Another camera
            // is another session (or the switch went off and on): its first turn is waited for again.
            if (++frame % 15 == 0)
            {
                var camera = Wanted ? CameraFreeRotate.MapCamera() : null;
                if (!ReferenceEquals(camera, mapCamera)) { mapCamera = camera; armed = false; }
            }
            // Not turned yet: one read of that camera's heading a frame, and nothing in the render loop.
            if (!armed && mapCamera != null && Math.Abs(IconFrame.Heading(mapCamera.transform.eulerAngles.y)) >= IconFrame.Turned && HooksWhole())
                armed = true;
            if (armed || engaged) Refresh();
        }

        // All three hooks or none: with the matrix hook of the game's main bind missing, the matrix HAF kept would
        // be another bind's (no jitter, another viewport), and the icons would be drawn out of place.
        static bool HooksWhole()
        {
            if (hooksChecked) return hooksWhole;
            hooksChecked = true;
            hooksWhole = Patched(Hk_CameraMatrixBound.TargetMethod()) && Patched(Hk_CameraMatrixBoundPlain.TargetMethod()) && Patched(Hk_IconPassFetched.TargetMethod());
            if (!hooksWhole)
                Plugin.Log.LogWarning("[IconTurn] one of the three render-loop hooks did not apply (the startup lines name it; a game update?): the yield icons are left as the game draws them, facing north");
            return hooksWhole;
        }

        static bool Patched(MethodBase method)
        {
            var info = method == null ? null : Harmony.GetPatchInfo(method);
            if (info == null) return false;
            foreach (var patch in info.Postfixes)
                if (patch.owner == Plugin.GUID) return true;
            return false;
        }

        // The layers' render outputs and command buffers, every frame once the map was turned (no allocation: member
        // reads and reference tests).
        static void Refresh()
        {
            buffers.Clear();
            outputs.Clear();
            float now = Time.realtimeSinceStartup;
            if (gameLayer != null && now >= nextListedAt)
            {
                // A second load in one process can leave the last session's layer object alive beside the new one
                // (Patches/YieldIconStyle.cs meets the same): the layer that is drawn is the one the renderer lists.
                nextListedAt = now + FindEverySeconds;
                if (!Listed(gameLayer)) gameLayer = null;
            }
            if (gameLayer == null)                       // UnityEngine.Object's own test: also true once the game destroyed it
            {
                gameLayer = null;
                if (engagedLayer == null) { engagedLayer = null; engaged = false; }   // destroyed: the materials HAF wrote went with their layer
                if (now < nextFindAt) return;
                nextFindAt = now + FindEverySeconds;
                nextListedAt = now + FindEverySeconds;
                var layers = RendererLayers();
                if (layers == null) { engagedLayer = null; engaged = false; return; }   // no session: nothing is drawn, and nothing of the last one is held
                gameLayer = FindGameLayer(layers);
                if (gameLayer == null)
                {
                    if (++findsFailed == FindsBeforeWarning)
                        Plugin.LogOnceWarning("iconturn:layer", "[IconTurn] the game's yield icon layer '" + YieldIconRules.LayerName + "' is not among the renderer's layers: the yield icons stay as the game draws them, facing north");
                    return;
                }
                findsFailed = 0;
                iconShaders.Clear();
                otherShaders.Clear();
                // The layer HAF wrote, listed again: its materials still carry HAF's values and have to be kept
                // written. Any other layer's materials have never been touched.
                engaged = ReferenceEquals(gameLayer, engagedLayer);
                if (!engaged) engagedLayer = null;
            }
            Collect(gameLayer);
            var own = YieldIconClusters.Layer;           // HAF's own layer for icon clusters: drawn in the same pass
            if (own != null) Collect(own);
        }

        static object[] RendererLayers()
        {
            var managerType = GameBinding.AnimationManager;
            var manager = managerType == null ? null : UniversalInject.CachedField(managerType, "instance")?.GetValue(null);   // the field, not the lazy-loading getter
            var renderer = manager != null ? UniversalInject.GetMember(manager, "FxComponentRenderer") : null;
            return UniversalInject.GetMember(renderer, "fxOutputLayers") as object[];
        }

        static bool Listed(UnityEngine.Object layer)
        {
            var layers = RendererLayers();
            if (layers == null) return false;
            for (int i = 0; i < layers.Length; i++)
                if (ReferenceEquals(layers[i], layer)) return true;
            return false;
        }

        static UnityEngine.Object FindGameLayer(object[] layers)
        {
            foreach (var l in layers)
                if (l is UnityEngine.Object o && o != null && o.name == YieldIconRules.LayerName) return o;
            return null;
        }

        static void Collect(UnityEngine.Object layer)
        {
            if (!(UniversalInject.GetMember(layer, "RenderOutputs") is object[] layerOutputs)) return;
            for (int i = 0; i < layerOutputs.Length; i++)
            {
                var output = layerOutputs[i];
                if (output == null || !(UniversalInject.GetMember(output, "commandBuffer") is CommandBuffer cb)) continue;
                outputs.Add(output);
                if (!Has(buffers, cb)) buffers.Add(cb);
            }
        }

        static bool Has(List<CommandBuffer> list, CommandBuffer one)
        {
            for (int i = 0; i < list.Count; i++)
                if (ReferenceEquals(list[i], one)) return true;
            return false;
        }

        // ---------------- THE RENDER LOOP (main thread) ----------------
        internal static void OnMatrixBound(Camera camera, Matrix4x4 worldToClip)
        {
            boundCamera = camera;
            boundMatrix = worldToClip;
            boundFrame = Time.frameCount;
        }

        internal static void OnPassFetched(List<CommandBuffer> fetched)
        {
            if (buffers.Count == 0 || fetched == null) return;
            bool ours = false;
            for (int i = 0; i < fetched.Count && !ours; i++) ours = Has(buffers, fetched[i]);
            if (!ours) return;
            if (boundFrame != Time.frameCount || boundCamera == null) return;      // no matrix bound this frame: nothing HAF can stand on
            // The heading of the camera the icons are drawn for. It is followed for as long as that camera is turned,
            // also while free rotation, switched off, turns the map back; only the icons' own switch makes it north.
            float heading = Plugin.TurnYieldIconsWithMap.Value ? IconFrame.Heading(boundCamera.transform.eulerAngles.y) : 0f;
            if (!engaged && Math.Abs(heading) < IconFrame.Turned) return;           // never turned: the game's own values, untouched
            CollectMaterials();
            if (materials.Count == 0) return;
            if (!engaged)
            {
                engaged = true;
                engagedLayer = gameLayer;
                Plugin.Log.LogInfo("[IconTurn] the map was turned: HAF supplies the yield icons' camera values from now on in this session (" + materials.Count + " materials on " + outputs.Count + " render outputs)");
            }
            WriteFrame(materials, heading, boundMatrix);
        }

        // The materials of the outputs as they are NOW, in the render loop: the game makes a layer's full-size
        // material in the camera's pre-cull, which runs after Plugin.Update.
        static void CollectMaterials()
        {
            materials.Clear();
            for (int i = 0; i < outputs.Count; i++)
                for (int f = 0; f < MatFields.Length; f++)
                {
                    if (!(UniversalInject.GetMember(outputs[i], MatFields[f]) is Material m) || m == null) continue;
                    bool held = false;
                    for (int k = 0; k < materials.Count && !held; k++) held = ReferenceEquals(materials[k], m);
                    if (!held && IconShader(m.shader)) materials.Add(m);   // another shader reads these values its own way: left alone
                }
        }

        static bool IconShader(Shader shader)
        {
            if (shader == null) return false;
            for (int i = 0; i < iconShaders.Count; i++) if (ReferenceEquals(iconShaders[i], shader)) return true;
            for (int i = 0; i < otherShaders.Count; i++) if (ReferenceEquals(otherShaders[i], shader)) return false;
            string name = shader.name;
            bool icon = name == OwnShader || name.StartsWith(GameShader, StringComparison.Ordinal);
            (icon ? iconShaders : otherShaders).Add(shader);
            return icon;
        }

        /// <summary>The turned frame for a heading, on these materials: the game's own globals of this frame turned back,
        /// and its bound matrix times the turn. Heading 0 writes the game's own values to the bit.</summary>
        internal static void WriteFrame(IList<Material> materials, float heading, Matrix4x4 worldToClip)
        {
            if (ids == null)
                ids = new[]
                {
                    Shader.PropertyToID("_EncodingCamera0Position"), Shader.PropertyToID("_EncodingCamera0XAxis"),
                    Shader.PropertyToID("_EncodingCamera0YAxis"), Shader.PropertyToID("_EncodingCamera0ZAxis"),
                    Shader.PropertyToID("_CameraWorldToClipMatrix"),
                };
            // The game's own values of this frame: it sets them as globals before anything is drawn.
            var values = IconFrame.For(Shader.GetGlobalVector(ids[0]), Shader.GetGlobalVector(ids[1]), Shader.GetGlobalVector(ids[2]),
                                      Shader.GetGlobalVector(ids[3]), worldToClip, heading);
            for (int i = 0; i < materials.Count; i++)
            {
                var m = materials[i];
                if (m == null) continue;
                m.SetVector(ids[0], values.Position);
                m.SetVector(ids[1], values.X);
                m.SetVector(ids[2], values.Y);
                m.SetVector(ids[3], values.Z);
                m.SetMatrix(ids[4], values.Clip);
            }
        }
    }
}
