using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Run in the temporary project made by workshop_ticks_unity_drill.sh: the real Fuser and Splitter windows on a GLB this
// harness writes. The critical review of 2026-12-07 found the per-group "Fix z-fighting" and unseen-faces ticks kept only
// in the window: reopen the file (or the editor) and a re-fuse of the same ship dropped them without a word. Since the fix
// they ride in <source>.fuse.txt as "#opt|A|zfight" / "#opt|B|unseen" lines, and pass on to the fused and split outputs.
// Members are reached by reflection by names master has too, so HAF_EDITOR_ROOT at a checkout without the fix is the
// counterfactual: the reopen checks fail there.
public static class UnityWorkshopTicksTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly Type Base = typeof(ModelWorkshopWindow);
    static readonly Type RowType = Base.GetNestedType("Row", BindingFlags.NonPublic);
    static object Get(ModelWorkshopWindow w, string name) => Base.GetField(name, Private).GetValue(w);
    static void Set(ModelWorkshopWindow w, string name, object v) => Base.GetField(name, Private).SetValue(w, v);
    static object Call(ModelWorkshopWindow w, string name, params object[] args)
    {
        var m = Base.GetMethods(Private).First(x => x.Name == name && x.GetParameters().Length == args.Length);
        return m.Invoke(w, args);
    }
    static string Arg(string name)
    {
        var a = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length ? a[i + 1] : "";
    }

    // three meshes as three nodes: Hull and Deck one quad each, Mast two quads apart (two islands, so a Split cuts it)
    static void WriteGlb(string path, string[] names)
    {
        var bin = new List<byte>(); var views = new List<string>(); var accessors = new List<string>(); var meshes = new List<string>(); var nodes = new List<string>();
        int View(byte[] data) { int off = bin.Count; bin.AddRange(data); while (bin.Count % 4 != 0) bin.Add(0); views.Add($"{{\"buffer\":0,\"byteOffset\":{off},\"byteLength\":{data.Length}}}"); return views.Count - 1; }
        for (int n = 0; n < names.Length; n++)
        {
            var quads = names[n] == "Mast" ? new[] { (3f, 0f), (3f, 3f) } : new[] { (n * 1.5f, 0f) };
            var pos = new List<float>(); var idx = new List<ushort>();
            foreach (var (x, y) in quads)
            {
                ushort b = (ushort)(pos.Count / 3);
                pos.AddRange(new[] { x, y, 0f, x + 1, y, 0f, x + 1, y + 1, 0f, x, y + 1, 0f });
                idx.AddRange(new ushort[] { b, (ushort)(b + 1), (ushort)(b + 2), b, (ushort)(b + 2), (ushort)(b + 3) });
            }
            var pb = new byte[pos.Count * 4]; Buffer.BlockCopy(pos.ToArray(), 0, pb, 0, pb.Length);
            var ib = new byte[idx.Count * 2]; Buffer.BlockCopy(idx.ToArray(), 0, ib, 0, ib.Length);
            float Min(int a) => Enumerable.Range(0, pos.Count / 3).Min(i => pos[i * 3 + a]); float Max(int a) => Enumerable.Range(0, pos.Count / 3).Max(i => pos[i * 3 + a]);
            string F(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            int pv = View(pb), iv = View(ib);
            accessors.Add($"{{\"bufferView\":{pv},\"componentType\":5126,\"count\":{pos.Count / 3},\"type\":\"VEC3\",\"min\":[{F(Min(0))},{F(Min(1))},{F(Min(2))}],\"max\":[{F(Max(0))},{F(Max(1))},{F(Max(2))}]}}");
            accessors.Add($"{{\"bufferView\":{iv},\"componentType\":5123,\"count\":{idx.Count},\"type\":\"SCALAR\"}}");
            meshes.Add($"{{\"name\":\"{names[n]}_mesh\",\"primitives\":[{{\"attributes\":{{\"POSITION\":{accessors.Count - 2}}},\"indices\":{accessors.Count - 1},\"mode\":4}}]}}");
            nodes.Add($"{{\"name\":\"{names[n]}\",\"mesh\":{n}}}");
        }
        string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[" + string.Join(",", Enumerable.Range(0, names.Length)) + "]}],"
                    + "\"nodes\":[" + string.Join(",", nodes) + "],\"meshes\":[" + string.Join(",", meshes) + "],\"accessors\":[" + string.Join(",", accessors) + "],"
                    + "\"bufferViews\":[" + string.Join(",", views) + "],\"buffers\":[{\"byteLength\":" + bin.Count + "}]}";
        var jb = new List<byte>(Encoding.UTF8.GetBytes(json)); while (jb.Count % 4 != 0) jb.Add(0x20);
        using (var s = new BinaryWriter(File.Create(path)))
        {
            s.Write(0x46546C67u); s.Write(2u); s.Write((uint)(12 + 8 + jb.Count + 8 + bin.Count));
            s.Write((uint)jb.Count); s.Write(0x4E4F534Au); s.Write(jb.ToArray());
            s.Write((uint)bin.Count); s.Write(0x004E4942u); s.Write(bin.ToArray());
        }
    }

    public static void Run()
    {
        var log = new StringBuilder(); int failed = 0;
        void Check(string what, bool ok, string detail = "") { if (!ok) failed++; log.AppendLine((ok ? "PASS " : "FAIL ") + what + (ok || detail == "" ? "" : " — " + detail)); }
        var open = new List<ModelWorkshopWindow>();
        try
        {
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "ticks");
            Directory.CreateDirectory(dir);
            string ship = Path.Combine(dir, "ship.glb").Replace('\\', '/'), fused = Path.Combine(dir, "ship_fused.glb").Replace('\\', '/');
            string split = Path.Combine(dir, "ship_split.glb").Replace('\\', '/'), other = Path.Combine(dir, "other.glb").Replace('\\', '/');
            WriteGlb(ship, new[] { "Hull", "Deck", "Mast" });
            WriteGlb(other, new[] { "Hull", "Deck", "Mast" });

            ModelWorkshopWindow Open<T>(string src, string output) where T : ModelWorkshopWindow
            {
                var w = ScriptableObject.CreateInstance<T>(); open.Add(w);
                Set(w, "srcFile", src); Set(w, "outGlb", output);
                bool ok = (bool)Call(w, "Analyze");
                if (!ok) throw new InvalidOperationException("Probe failed on " + src + ": " + Get(w, "status"));
                return w;
            }
            IList Rows(ModelWorkshopWindow w) => (IList)Get(w, "rows");
            string Field(object row, string f) => (string)RowType.GetField(f).GetValue(row);
            string Letter(ModelWorkshopWindow w, string node) { foreach (object r in Rows(w)) if (Field(r, "node") == node) return Field(r, "fuse"); return null; }
            void SetLetter(ModelWorkshopWindow w, string node, string l) { foreach (object r in Rows(w)) if (Field(r, "node") == node) RowType.GetField("fuse").SetValue(r, l); }
            List<string> Z(ModelWorkshopWindow w) => (List<string>)Get(w, "zfightGroups");
            List<string> U(ModelWorkshopWindow w) => (List<string>)Get(w, "unseenGroups");
            string Show(List<string> l) => "[" + string.Join(",", l.OrderBy(x => x)) + "]";
            string Sidecar(string glb) => File.Exists(glb + ".fuse.txt") ? File.ReadAllText(glb + ".fuse.txt") : "(none)";

            // 1. group and tick in the Fuser, Save groups
            var f1 = Open<ModelFuserWindow>(ship, fused);
            SetLetter(f1, "Hull", "A"); SetLetter(f1, "Deck", "A"); SetLetter(f1, "Mast", "B");
            Z(f1).Add("A"); U(f1).Add("B");
            Call(f1, "WriteFuseSidecar", ship);
            string side = Sidecar(ship);
            Check("1 Save groups writes the ticks beside the letters", side.Contains("#opt|A|zfight") && side.Contains("#opt|B|unseen") && side.Contains("A|0|Hull"), side.Replace("\n", " / "));

            // 2. a reopened window (an editor restart, the Fuser closed and opened) reads them back with the letters
            var f2 = Open<ModelFuserWindow>(ship, fused);
            Check("2 reopened: the letters come back", Letter(f2, "Hull") == "A" && Letter(f2, "Mast") == "B", $"Hull={Letter(f2, "Hull")} Mast={Letter(f2, "Mast")}");
            Check("2 reopened: the z-fighting tick comes back", Show(Z(f2)) == "[A]", Show(Z(f2)));
            Check("2 reopened: the unseen-faces tick comes back", Show(U(f2)) == "[B]", Show(U(f2)));

            // 3. Load groups after a clear in memory
            foreach (object r in Rows(f2)) RowType.GetField("fuse").SetValue(r, "");
            Z(f2).Clear(); U(f2).Clear();
            Call(f2, "LoadSavedGroups");
            Check("3 Load groups: the ticks come back", Show(Z(f2)) == "[A]" && Show(U(f2)) == "[B]", $"z={Show(Z(f2))} unseen={Show(U(f2))}");

            // 4. an untick that is saved stays off
            Z(f2).Remove("A"); Call(f2, "WriteFuseSidecar", ship);
            var f3 = Open<ModelFuserWindow>(ship, fused);
            Check("4 an untick saved stays off on reopen", Show(Z(f3)) == "[]" && Show(U(f3)) == "[B]", $"z={Show(Z(f3))} unseen={Show(U(f3))}");

            // 5. Fuse with A ticked again: the source's sidecar and the OUTPUT's carry the ticks
            Z(f3).Add("A");
            Call(f3, "FuseMarked");
            Check("5 the fuse wrote its output", File.Exists(fused), (string)Get(f3, "status"));
            Check("5 the source's sidecar after the fuse holds the ticks", Sidecar(ship).Contains("#opt|A|zfight") && Sidecar(ship).Contains("#opt|B|unseen"), Sidecar(ship).Replace("\n", " / "));
            string outSide = Sidecar(fused);
            Check("5 the fused output's sidecar holds the ticks", outSide.Contains("#opt|A|zfight") && outSide.Contains("#opt|B|unseen"), outSide.Replace("\n", " / "));
            var f4 = Open<ModelFuserWindow>(fused, Path.Combine(dir, "ship_fused2.glb").Replace('\\', '/'));
            Check("5 the fused output opened: its groups are ticked", Show(Z(f4)) == "[A]" && Show(U(f4)) == "[B]", $"z={Show(Z(f4))} unseen={Show(U(f4))}");

            // 6. Split the Mast in the Splitter: the split output's sidecar hands B's tick down with B's letter
            var s1 = Open<ModelSplitterWindow>(ship, split);
            foreach (object r in Rows(s1)) if (Field(r, "node") == "Mast") RowType.GetField("split").SetValue(r, true);
            Call(s1, "SplitChecked");
            string splitSide = Sidecar(split);
            Check("6 the split wrote its output", File.Exists(split), (string)Get(s1, "status"));
            Check("6 the split output's sidecar holds the ticks of the letters it carries", splitSide.Contains("#opt|B|unseen") && splitSide.Contains("#opt|A|zfight"), splitSide.Replace("\n", " / "));

            // Re-plan the same split after editing the output's groups. A survives on Hull and uses the output's
            // settings, including an explicit untick. B comes from the source because the output kept no B rows.
            string[] oldSplit = File.ReadAllLines(split + ".fuse.txt");
            string[] splitHeader = oldSplit.Where(line => line.StartsWith("#", StringComparison.Ordinal) &&
                !line.StartsWith("#opt|", StringComparison.Ordinal)).ToArray();
            string hullEntry = oldSplit.Single(line => line.StartsWith("A|", StringComparison.Ordinal) && line.EndsWith("|Hull", StringComparison.Ordinal));
            File.WriteAllLines(split + ".fuse.txt", splitHeader.Concat(new[] { hullEntry, "#opt|A|unseen", "#opt|B|zfight" }));
            var splitPlan = Call(s1, "PlanOutputSidecars", File.ReadAllBytes(split), split, "ticks-drill");
            string[] rerun = (string[])splitPlan?.GetType().GetField("Letters").GetValue(splitPlan) ?? Array.Empty<string>();
            string[] rerunTicks = rerun.Where(line => line.StartsWith("#opt|", StringComparison.Ordinal)).ToArray();
            Check("6 re-split keeps a surviving output group's tick and untick and inherits new groups from the source",
                rerunTicks.SequenceEqual(new[] { "#opt|A|unseen", "#opt|B|unseen" }), string.Join(", ", rerunTicks));

            // 7. another file opened in a window that held ticks: they do not follow it
            Set(f2, "srcFile", other);
            Call(f2, "Analyze");
            Check("7 another file: no ticks carried over", Show(Z(f2)) == "[]" && Show(U(f2)) == "[]", $"z={Show(Z(f2))} unseen={Show(U(f2))}");

            // 8-11 (review of PR #349): the sidecar REPLACES the window's ticks, it does not add to them. The Splitter
            // re-reads it on every re-Probe and has no checkboxes, so a tick it held from before reached the next cut.
            // 8. an untick saved in the Fuser reaches the Splitter's re-Probe
            Z(f3).Remove("A"); Call(f3, "WriteFuseSidecar", ship);
            Call(s1, "Analyze");
            Check("8 Splitter re-Probe: an untick saved in the Fuser meanwhile is off", Show(Z(s1)) == "[]" && Show(U(s1)) == "[B]", $"z={Show(Z(s1))} unseen={Show(U(s1))}");
            // 9. the Fuser re-letters the groups: Hull+Deck become C (ticked), the Mast takes A (unticked), B is gone
            SetLetter(f3, "Hull", "C"); SetLetter(f3, "Deck", "C"); SetLetter(f3, "Mast", "A");
            Z(f3).Clear(); U(f3).Clear(); Z(f3).Add("C");
            Call(f3, "WriteFuseSidecar", ship);
            Call(s1, "Analyze");
            Check("9 Splitter re-Probe after re-lettering: the ticks follow the file's letters", Show(Z(s1)) == "[C]" && Show(U(s1)) == "[]" && Letter(s1, "Mast") == "A",
                $"z={Show(Z(s1))} unseen={Show(U(s1))} Mast={Letter(s1, "Mast")}");
            // 10. Load groups goes back to what is saved: ticks tried in memory since are dropped
            Z(f3).Add("A"); U(f3).Add("A");
            Call(f3, "LoadSavedGroups");
            Check("10 Load groups: ticks set in memory since the save are dropped", Show(Z(f3)) == "[C]" && Show(U(f3)) == "[]", $"z={Show(Z(f3))} unseen={Show(U(f3))}");
            // 11. a letter that empties drops BOTH ticks (the unseen one is saved now, so it would reach the sidecar)
            Z(f3).Add("A"); U(f3).Add("A");
            object mast = null; foreach (object r in Rows(f3)) if (Field(r, "node") == "Mast") mast = r;
            Call(f3, "AssignFuseGroup", mast, "C");
            Check("11 a letter that empties drops both ticks", !Z(f3).Contains("A") && !U(f3).Contains("A"), $"z={Show(Z(f3))} unseen={Show(U(f3))}");

            // Save groups with no letters removes the sidecar. The existing Splitter should see the clear on Probe.
            foreach (object r in Rows(f3)) Call(f3, "AssignFuseGroup", r, "");
            Call(f3, "WriteFuseSidecar", ship);
            Call(s1, "Analyze");
            Check("12 Splitter re-Probe clears both ticks when the group file is removed",
                !File.Exists(ship + ".fuse.txt") && string.IsNullOrEmpty(Letter(s1, "Mast")) && Z(s1).Count == 0 && U(s1).Count == 0,
                $"Mast={Letter(s1, "Mast")} z={Show(Z(s1))} unseen={Show(U(s1))}");

            // A partial sidecar must not enable an option on an in-memory group with the same letter as a missing part.
            SetLetter(f3, "Mast", "A");
            File.WriteAllLines(ship + ".fuse.txt", new[] { WorkshopRules.SidecarHeader, "#opt|A|zfight", "#opt|A|unseen", "A|2|Missing", "C|0|Hull" });
            Call(f3, "LoadSavedGroups");
            Check("13 unmatched saved groups cannot enable options on an in-memory group with the same letter",
                Letter(f3, "Mast") == "A" && Letter(f3, "Hull") == "C" && Z(f3).Count == 0 && U(f3).Count == 0,
                $"Mast={Letter(f3, "Mast")} Hull={Letter(f3, "Hull")} z={Show(Z(f3))} unseen={Show(U(f3))}");

            // Marks and groups load together. A saved Delete wins and empties A; an unsaved Delete is replaced by
            // the restored letter when there is no corresponding saved mark.
            File.WriteAllLines(other + ".fuse.txt", new[] { WorkshopRules.SidecarHeader, "#opt|A|zfight", "#opt|A|unseen", "A|2|Mast" });
            File.WriteAllLines(other + ".marks.txt", new[] { WorkshopRules.SidecarHeader, "X|2|Mast" });
            var marked = Open<ModelFuserWindow>(other, "");
            object markedMast = Rows(marked).Cast<object>().Single(r => Field(r, "node") == "Mast");
            bool MastDeleted() => (bool)RowType.GetField("delete").GetValue(markedMast);
            Check("14 a saved Delete mark that empties a group clears both loaded ticks",
                MastDeleted() && string.IsNullOrEmpty(Letter(marked, "Mast")) && Z(marked).Count == 0 && U(marked).Count == 0,
                $"delete={MastDeleted()} Mast={Letter(marked, "Mast")} z={Show(Z(marked))} unseen={Show(U(marked))}");
            File.Delete(other + ".marks.txt");
            Call(marked, "LoadSavedGroups");
            Check("15 restoring a saved group replaces an unsaved Delete mark on its member",
                !MastDeleted() && Letter(marked, "Mast") == "A" && Show(Z(marked)) == "[A]" && Show(U(marked)) == "[A]",
                $"delete={MastDeleted()} Mast={Letter(marked, "Mast")} z={Show(Z(marked))} unseen={Show(U(marked))}");
        }
        catch (Exception e) { failed++; log.AppendLine("FAIL harness: " + (e is TargetInvocationException t && t.InnerException != null ? t.InnerException : e)); }
        finally { foreach (var w in open) if (w != null) UnityEngine.Object.DestroyImmediate(w); }
        log.AppendLine("TOTAL failed " + failed);
        File.WriteAllText(Arg("-hafTicksOutput"), log.ToString());
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
