// YieldIconPluginAttributes.cs (HAF editor) — the plugin's two bookkeeping attributes, for the source the plugin and
// this package both compile (YieldIconRules.cs, YieldClusterRules.cs, YieldIconFile.cs).
//
// In the plugin [ProcessLived] and [MainThread] are read by its own audits (Patches/SessionState.cs,
// Patches/ThreadDiscipline.cs: every static field says how long it lives, every shared field which thread owns it).
// Nothing reads them in the editor; they exist here so the same lines compile. The plugin's project does NOT link this
// file: it has the real ones.

using System;

namespace HumankindAssetFramework
{
    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    internal sealed class ProcessLivedAttribute : Attribute
    {
        public string Reason { get; }
        public ProcessLivedAttribute(string reason) { Reason = reason; }
    }

    [AttributeUsage(AttributeTargets.Field, Inherited = false)]
    internal sealed class MainThreadAttribute : Attribute
    {
        public string Owner { get; }
        public MainThreadAttribute(string owner) { Owner = owner; }
    }
}
