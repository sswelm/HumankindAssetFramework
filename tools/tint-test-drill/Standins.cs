// CPU stand-ins for the Unity storage APIs used by the linked production tint controller.
// This tests its lifecycle, not GPU sampling, Unity object lifetime, or the game's shader.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        static int next;
        readonly int id = ++next;
        public string name = "test";
        public int GetInstanceID() => id;
        public static implicit operator bool(Object o) => o != null;
    }
    public class Texture : Object { }
    public enum TextureFormat { RGBA32 }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public struct Vector2Int
    {
        public int x, y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
    }
    public class Texture2D : Texture
    {
        public int width, height;
        readonly Color32[] pixels;
        public Texture2D(int width, int height, TextureFormat format, bool mipmaps, bool linear)
        { this.width = width; this.height = height; pixels = new Color32[width * height]; }
        public void SetPixels32(Color32[] values) => Array.Copy(values, pixels, values.Length);
        public Color32 GetPixel(int x, int y) => pixels[y * width + x];
        public void SetPixel(int x, int y, Color32 c) => pixels[y * width + x] = c;
        public void Apply(bool mipmaps) { }
    }
    public class Material : Object
    {
        readonly Dictionary<string, Texture> textures = new();
        readonly Dictionary<string, float> floats = new();
        public bool HasProperty(string name) => name == "_UseColorMask" ? HasUse : name != "_PartId" || HasPartId;
        public bool HasUse = true;
        public bool HasPartId = true;
        public Texture GetTexture(string name) => textures.TryGetValue(name, out var t) ? t : null;
        public void SetTexture(string name, Texture t) => textures[name] = t;
        public float GetFloat(string name) => floats.TryGetValue(name, out var f) ? f : 0f;
        public void SetFloat(string name, float f) => floats[name] = f;
    }
}
namespace HarmonyLib
{
    static class AccessTools
    {
        public static FieldInfo Field(Type t, string name) => t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
    }
}
namespace HumankindAssetFramework
{
    [AttributeUsage(AttributeTargets.Field)] sealed class ProcessLivedAttribute : Attribute { public ProcessLivedAttribute(string why) { } }
    [AttributeUsage(AttributeTargets.Field)] sealed class SessionScopedAttribute : Attribute { }
    static class Plugin
    {
        public static readonly Logger Log = new();
        public static void Diag(string message) { }
        public static void LogOnceInfo(string key, string message) { }
        public static void LogOnceWarning(string key, string message) => throw new Exception(message);
        public class Logger { public void LogInfo(string message) { } public void LogWarning(string message) => throw new Exception(message); }
    }
    sealed class PaletteManager : UnityEngine.Object
    {
        public static PaletteManager instance = new();
        public UnityEngine.Texture2D PaletteTexture { get; set; }
    }
    static class GameBinding { public static Type CharacterPaletteManagerAsset => typeof(PaletteManager); }
    sealed class Palette
    {
        public bool Loaded = true;
        public UnityEngine.Vector2Int PixelIndex = new(0, 1);
    }
    sealed class Definition : UnityEngine.Object { public Palette characterPalette = new(); }
    internal static partial class UniversalInject
    {
        static UnityEngine.Texture2D _white = new(1, 1, UnityEngine.TextureFormat.RGBA32, false, true);
        static object GetMember(object o, string name) => o.GetType().GetField(name)?.GetValue(o) ?? o.GetType().GetProperty(name)?.GetValue(o);
        static bool MemberBool(object o, string name, bool fallback) => GetMember(o, name) is bool b ? b : fallback;
    }
}
