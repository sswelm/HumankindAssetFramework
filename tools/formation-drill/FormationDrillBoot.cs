using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// The only script in the drill's Unity project. The drill is compiled against the game's Assembly-CSharp, which Unity
// would refuse as an asset, so it is loaded from here once the game's folder can be searched for assemblies. The prefab
// file is made here as well: only the editor can write one, and only a real one is "persistent" as the game's is.
public static class FormationDrillBoot
{
    public static void Run()
    {
        string work = Environment.GetEnvironmentVariable("HAF_FD_WORK");
        string[] folders = { work + "/bin", Environment.GetEnvironmentVariable("HAF_FD_REFS"), Environment.GetEnvironmentVariable("HAF_FD_MANAGED") };
        AppDomain.CurrentDomain.AssemblyResolve += (s, a) =>
        {
            string file = new AssemblyName(a.Name).Name + ".dll";
            foreach (var folder in folders) if (File.Exists(Path.Combine(folder, file))) return Assembly.LoadFrom(Path.Combine(folder, file));
            return null;
        };
        int rc = 2;
        try
        {
            var root = new GameObject("Formation3D");
            for (int i = 0; i < 9; i++) new GameObject("Dummy " + i).transform.SetParent(root.transform, false);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Formation3D.prefab");
            UnityEngine.Object.DestroyImmediate(root);
            rc = (int)Assembly.LoadFrom(work + "/bin/HumankindAssetFramework.Tests.dll").GetType("FormationGameDrill").GetMethod("Run").Invoke(null, new object[] { work, prefab, EditorUtility.IsPersistent(prefab) });
        }
        catch (Exception ex) { File.WriteAllText(work + "/crash.txt", ex.ToString()); }
        // Unity saves what has changed when it closes, and crashes on a prefab file that holds components of the game
        if (!AssetDatabase.DeleteAsset("Assets/Formation3D.prefab")) rc = 3;
        EditorApplication.Exit(rc);
    }
}
