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
//   • MAIN THREAD (Plugin.Update -> CameraIconTurn.Tick): which layers, command buffers and materials.
//   • SWITCH: [Factory] TurnYieldIconsWithMap (on by default), and only with FreeCameraRotation on.
//
// A MATERIAL ONCE WRITTEN KEEPS HAF'S VALUES for as long as it lives: Unity has no call that takes a value off a
// material. So nothing is written until the map is first turned; from then on HAF writes these materials every
// frame, the plain (unturned) frame when there is nothing to turn. A player who never turns the map is never touched.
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
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.RenderPipelineUtilities, "BindCameraMatrixUniforms", new[]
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
        static MethodBase TargetMethod() => AccessTools.Method(GameBinding.RenderPipelineUtilities, "BindCameraMatrixUniforms", new[]
        {
            typeof(Camera), typeof(CommandBuffer), typeof(bool), typeof(bool),
        });
        static void Postfix(Camera camera, bool useRenderTexture)
        {
            if (!CameraIconTurn.Listening || camera == null) return;
            try { CameraIconTurn.OnMatrixBound(camera, GL.GetGPUProjectionMatrix(camera.projectionMatrix, useRenderTexture) * camera.worldToCameraMatrix); }
            catch (Exception ex) { Plugin.LogOnceWarning("iconturn:bound", "[IconTurn] the camera matrix hook threw: " + ex); }
        }
    }

    // A pass's command buffers are fetched to be executed. The pass is known by its content: the icon layers' own
    // command buffers (no game struct has to be read, and nothing is allocated).
    [HarmonyPatch]
    internal static class Hk_IconPassFetched
    {
        static MethodBase TargetMethod()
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
            try { CameraIconTurn.OnPassFetched(commandBuffers); }
            catch (Exception ex) { Plugin.LogOnceWarning("iconturn:pass", "[IconTurn] the icon pass hook threw (the yield icons may be drawn out of place until the next load): " + ex); }
        }
    }

    /// <summary>The frame the icon shader is given for a heading: the encoding camera turned back, the matrix times
    /// the turn. Pure: floats, Unity's value types and nothing native.</summary>
    internal static class IconFrame
    {
        // The turn about the map's up axis by a heading: north (+z) goes to (sin, 0, cos), the direction a camera
        // with that heading looks along the map; +x goes to (cos, 0, -sin), that camera's right.
        internal static Vector3 Turn(Vector3 v, float sin, float cos) => new Vector3(v.x * cos + v.z * sin, v.y, -v.x * sin + v.z * cos);

        // The same turn undone.
        internal static Vector3 TurnBack(Vector3 v, float sin, float cos) => new Vector3(v.x * cos - v.z * sin, v.y, v.x * sin + v.z * cos);

        // An encoding camera value turned back; its fourth component is kept.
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
    }

    internal static class CameraIconTurn
    {
        const string GameShader = "Amplitude/ParticleRenderFeedback";   // the game's runtime materials carry its "... Implementation"
        const string OwnShader = "HAF/YieldIcons";
        const float Turned = 0.01f;        // degrees: a heading under this is north
        const float FindEverySeconds = 1f;

        // Main-thread state (Plugin.Update, and the render loop's hooks, which the game runs on the main thread).
        static UnityEngine.Object gameLayer;   // the game's yield icon layer
        static float nextFindAt;
        static bool engaged;                   // HAF has written this session's icon materials: it writes them every frame from now on
        static Camera boundCamera;             // the camera of the matrix below
        static Matrix4x4 boundMatrix;
        static int boundFrame = -1;
        static int frame;

        [SessionScoped(Manual = "CameraIconTurn.Refresh rebuilds it from the live layers; emptied when no layer is loaded")]
        static readonly List<CommandBuffer> buffers = new List<CommandBuffer>();
        [SessionScoped(Manual = "CameraIconTurn.Refresh rebuilds it from the live layers; emptied when no layer is loaded")]
        static readonly List<Material> materials = new List<Material>();
        [ProcessLived("literal field-name table: the material slots of one render pass")]
        static readonly string[] MatFields = { "currentRenderMaterial", "runTimeRenderMaterial", "highResRunTimeRenderMaterial" };
        [ProcessLived("shader property ids of five literal names: filled once")]
        static int[] ids;

        /// <summary>Whether the hooks have anything to do: read by each of them first, so a game without free
        /// rotation, or a map never turned, pays one bool test a call.</summary>
        internal static bool Listening => engaged || (materials.Count > 0 && Wanted);

        static bool Wanted => Plugin.FreeCameraRotation.Value && Plugin.TurnYieldIconsWithMap.Value;

        internal static void BindSettings(ConfigFile config)
        {
            Plugin.TurnYieldIconsWithMap = config.Bind("Factory", "TurnYieldIconsWithMap", true,
                "With FreeCameraRotation: turn the map's tile yield icons with the map, so they stay upright on the screen. " +
                "true = on (default); false = they keep facing north, as the game draws them.");
        }

        // ---------------- MAIN THREAD (Plugin.Update) ----------------
        internal static void Tick()
        {
            if (!engaged && !Wanted) return;
            // The layers' passes and materials: every frame once HAF writes them (the game makes the full-size
            // material when yields are first shown, and a frame of unturned icons would show), every 15th before.
            if (!engaged && ++frame % 15 != 0) return;
            Refresh();
        }

        static void Refresh()
        {
            buffers.Clear();
            materials.Clear();
            if (gameLayer == null)                       // UnityEngine.Object's own test: also true once the game destroyed it
            {
                gameLayer = null;
                engaged = false;                         // the materials HAF wrote went with their session
                float now = Time.realtimeSinceStartup;
                if (now < nextFindAt) return;
                nextFindAt = now + FindEverySeconds;
                gameLayer = FindGameLayer();
                if (gameLayer == null) return;
            }
            Collect(gameLayer);
            var own = YieldIconClusters.Layer;           // HAF's own layer for icon clusters: drawn in the same pass
            if (own != null) Collect(own);
        }

        static UnityEngine.Object FindGameLayer()
        {
            var managerType = GameBinding.AnimationManager;
            var manager = managerType == null ? null : UniversalInject.CachedField(managerType, "instance")?.GetValue(null);   // the field, not the lazy-loading getter
            var renderer = manager != null ? UniversalInject.GetMember(manager, "FxComponentRenderer") : null;
            if (!(UniversalInject.GetMember(renderer, "fxOutputLayers") is Array layers)) return null;
            foreach (var l in layers)
                if (l is UnityEngine.Object o && o != null && o.name == YieldIconRules.LayerName) return o;
            return null;
        }

        static void Collect(UnityEngine.Object layer)
        {
            if (!(UniversalInject.GetMember(layer, "RenderOutputs") is Array outputs)) return;
            foreach (var output in outputs)
            {
                if (output == null) continue;
                bool any = false;
                foreach (var field in MatFields)
                {
                    if (!(UniversalInject.GetMember(output, field) is Material m) || m == null || materials.Contains(m)) continue;
                    var shader = m.shader;
                    string name = shader != null ? shader.name : null;
                    if (name == null || (name != OwnShader && !name.StartsWith(GameShader, StringComparison.Ordinal))) continue;   // another shader reads these values its own way: left alone
                    materials.Add(m);
                    any = true;
                }
                if (any && UniversalInject.GetMember(output, "commandBuffer") is CommandBuffer cb && !buffers.Contains(cb)) buffers.Add(cb);
            }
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
            for (int i = 0; i < fetched.Count && !ours; i++) ours = buffers.Contains(fetched[i]);
            if (!ours) return;
            int now = Time.frameCount;
            if (boundFrame != now || boundCamera == null) return;      // no matrix bound this frame: nothing HAF can stand on
            float heading = Wanted ? CameraTurn.ToNorth(-boundCamera.transform.eulerAngles.y) : 0f;   // -180..180
            if (!engaged)
            {
                if (Math.Abs(heading) < Turned) return;                 // never turned: the game's own values, untouched
                engaged = true;
            }
            WriteFrame(materials, heading, boundMatrix);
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
            float sin = 0f, cos = 1f;
            if (Math.Abs(heading) >= Turned) IconFrame.SinCos(heading, out sin, out cos);
            // The game's own values of this frame: it sets them as globals before anything is drawn.
            Vector4 position = IconFrame.TurnBack(Shader.GetGlobalVector(ids[0]), sin, cos);
            Vector4 x = IconFrame.TurnBack(Shader.GetGlobalVector(ids[1]), sin, cos);
            Vector4 y = IconFrame.TurnBack(Shader.GetGlobalVector(ids[2]), sin, cos);
            Vector4 z = IconFrame.TurnBack(Shader.GetGlobalVector(ids[3]), sin, cos);
            Matrix4x4 clip = IconFrame.TimesTurn(worldToClip, sin, cos);
            for (int i = 0; i < materials.Count; i++)
            {
                var m = materials[i];
                if (m == null) continue;
                m.SetVector(ids[0], position);
                m.SetVector(ids[1], x);
                m.SetVector(ids[2], y);
                m.SetVector(ids[3], z);
                m.SetMatrix(ids[4], clip);
            }
        }
    }
}
