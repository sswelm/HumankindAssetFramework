// FakeExercise.cs - stands in for editor/WorkshopGateTest.cs in tools/workshop_golden_drill.sh --self-test (2027-01-01):
// a source file holds orders instead of a model, so the self-test can have a source fail, crash or vanish at will.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

public static class WorkshopGateTest
{
    public static void Exercise(byte[] bytes, string name, List<string> snap, List<string> problems)
    {
        string text = Encoding.UTF8.GetString(bytes), said = "SNAP"; var words = new Queue<string>(text.Split(' '));
        while (words.Count > 0)
            switch (words.Dequeue())
            {
                case "say": said += " " + words.Dequeue(); break;
                case "sleep": Thread.Sleep(int.Parse(words.Dequeue())); break;
                case "fail": problems.Add("refused, with letters outside ASCII: \u00e9 \u2192"); break;
                case "exit": Environment.Exit(int.Parse(words.Dequeue())); break;
                case "kill": Process.GetCurrentProcess().Kill(); Thread.Sleep(5000); break;
                case "crash": new Thread(() => { throw new InvalidOperationException("crashed on order"); }).Start(); Thread.Sleep(20000); break;
                case "remove": File.Delete(PathIn(words, ".glb")); break;
                case "write": File.WriteAllText(PathIn(words, ".txt"), "still at work"); break;
                case "killparent": var args = Environment.GetCommandLineArgs(); Process.GetProcessById(int.Parse(args[Array.IndexOf(args, "--parent") + 1])).Kill(); break;
                default: throw new ArgumentException("no such order in " + name);
            }
        snap.Add(said);
    }

    // the path may hold spaces
    static string PathIn(Queue<string> words, string ending)
    {
        string path = words.Dequeue();
        while (!path.EndsWith(ending, StringComparison.Ordinal)) path += " " + words.Dequeue();
        return path;
    }
}
