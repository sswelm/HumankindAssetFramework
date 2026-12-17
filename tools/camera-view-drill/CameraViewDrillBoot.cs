using System;
using System.IO;
using System.Reflection;
using UnityEditor;

// The only script in the drill's Unity project. The drill is compiled against the game's Assembly-CSharp, which Unity
// would refuse as an asset, so it is loaded from here once the game's folder can be searched for assemblies.
public static class CameraViewDrillBoot
{
    public static void Run()
    {
        string work = Environment.GetEnvironmentVariable("HAF_CV_WORK");
        string[] folders = { work + "/bin", Environment.GetEnvironmentVariable("HAF_CV_REFS"), Environment.GetEnvironmentVariable("HAF_CV_MANAGED") };
        AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
        {
            string file = new AssemblyName(a.Name).Name + ".dll";
            foreach (var folder in folders) if (File.Exists(Path.Combine(folder, file))) return Assembly.LoadFrom(Path.Combine(folder, file));
            return null;
        };
        int rc = 2;
        try { rc = (int)Assembly.LoadFrom(work + "/bin/HumankindAssetFramework.Tests.dll").GetType("CameraViewGameDrill").GetMethod("Run").Invoke(null, new object[] { work }); }
        catch (Exception ex) { File.WriteAllText(work + "/crash.txt", ex.ToString()); }
        EditorApplication.Exit(rc);
    }
}
