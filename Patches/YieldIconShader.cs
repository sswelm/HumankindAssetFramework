// YieldIconShader.cs — HAF's own shader for the tile yield icons, as the running game gets it (2026-12-10,
// docs/Yield-Icons.md, "HAF's own shader").
//
// The shader's source is shaders/HafYieldIcons.shader and .hlsl. A game cannot compile a shader, so the source is
// built by the Unity editor into an asset bundle (tools/yield_shader_build.sh), and that bundle is part of this
// DLL as a resource. It holds the Direct3D 11 programs only, which is what the game runs on under Windows.
//
// YieldIconClusters puts the shader on the materials of HAF's own icon layer and takes it off again; the game's
// own layer and its materials are never given it.
//
// Main thread only (Unity objects).

using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace HumankindAssetFramework
{
    internal static class YieldIconShader
    {
        internal const string ResourceName = "haf_yield_icons.bundle";
        internal const string ShaderName = "HAF/YieldIcons";
        const string IconPassKeyword = "ICON";

        static bool tried;
        static Shader shader;
        static string why = "";
        static Shader gameShader;          // what the game's copy of the material drew with before ours went on
        static int markId, standId;

        /// <summary>HAF's shader, or null before <see cref="Ready"/> said yes.</summary>
        internal static Shader Shader => shader;

        /// <summary>True when the shader is loaded and this graphics card can run it. Tried once a game run.</summary>
        internal static bool Ready(out string reason)
        {
            if (!tried) { tried = true; Load(); }
            reason = why;
            return shader != null;
        }

        static void Load()
        {
            try
            {
                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11) { why = $"it is built for Direct3D 11 and the game runs on {SystemInfo.graphicsDeviceType}"; return; }
                var bytes = Read();
                if (bytes == null) { why = "it is not in this build of the plugin"; return; }
                var bundle = AssetBundle.LoadFromMemory(bytes);
                if (bundle == null) { why = "the game could not read its bundle"; return; }
                Shader found = null;
                foreach (var s in bundle.LoadAllAssets<Shader>()) if (s != null && s.name == ShaderName) found = s;
                bundle.Unload(false);      // the shader stays; the bundle's own memory goes
                if (found == null) { why = "its bundle does not hold it"; return; }
                if (!found.isSupported) { why = "this graphics card does not support it"; return; }
                found.hideFlags = HideFlags.DontUnloadUnusedAsset;   // the game unloads what no scene uses when it loads a map
                markId = UnityEngine.Shader.PropertyToID("_HafMark");
                standId = UnityEngine.Shader.PropertyToID("_HafStand");
                shader = found;
                Plugin.Log?.LogInfo($"[YieldIcons] HAF's yield icon shader loaded ({bytes.Length} bytes, {found.passCount} pass)");
            }
            catch (Exception ex)
            {
                why = "it could not be loaded: " + ex.Message;
                Plugin.Log?.LogWarning("[YieldIcons] HAF's yield icon shader could not be loaded: " + ex);
            }
            finally
            {
                if (shader == null) Plugin.LogOnceWarning("yieldshader:load", "[YieldIcons] HAF's yield icon shader is not in use: " + why);
            }
        }

        /// <summary>The bundle as this DLL carries it, or null when the build left it out.</summary>
        internal static byte[] Read()
        {
            using (var stream = typeof(YieldIconShader).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null) return null;
                var bytes = new byte[stream.Length];
                int got = 0;
                while (got < bytes.Length)
                {
                    int n = stream.Read(bytes, got, bytes.Length - got);
                    if (n <= 0) break;
                    got += n;
                }
                return got == bytes.Length ? bytes : null;
            }
        }

        /// <summary>
        /// Puts <paramref name="own"/> on the material, or with null takes HAF's shader off it again: the shader
        /// the game's copy came with goes back, with the icon pass's keyword (a keyword a shader does not know
        /// may not survive on a material that held it). True when the material now draws with <paramref name="own"/>.
        /// </summary>
        internal static bool Swap(Material m, Shader own)
        {
            if (m == null) return false;
            var now = m.shader;
            if (own != null)
            {
                if (now == own) return true;
                if (now != null) gameShader = now;
                m.shader = own;
                return m.shader == own;
            }
            if (shader == null || now != shader) return false;
            if (gameShader == null)
            {
                // nothing to go back to: HAF's shader stays, told to draw as the game's does: no amount written, flat
                m.SetFloat(markId, 0f);
                m.SetFloat(standId, 0f);
                return false;
            }
            m.shader = gameShader;
            m.EnableKeyword(IconPassKeyword);
            return false;
        }
    }
}
