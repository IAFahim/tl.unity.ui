using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEngine;

public static class TlUiNativeSampleImport
{
    static string Full(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    static void RequireUnaliased(string path)
    {
        for (var current = Full(path); !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Refusing a reparse-point path: " + current);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    public static void ImportFive()
    {
        var project = Directory.GetParent(Application.dataPath).FullName;
        var allowed = Environment.GetEnvironmentVariable("TL_UI_NATIVE_PROBE");
        if (string.IsNullOrEmpty(allowed) || !string.Equals(Full(allowed), Full(project), StringComparison.OrdinalIgnoreCase) ||
            Application.platform != RuntimePlatform.WindowsEditor || !Application.unityVersion.StartsWith("7000.", StringComparison.Ordinal) ||
            EditorApplication.isPlaying)
            throw new InvalidOperationException("Require the dedicated Windows Unity 7 scratch project.");
        RequireUnaliased(project);
        RequireUnaliased(Application.dataPath);
        var assets = Full(Application.dataPath) + Path.DirectorySeparatorChar;
        var samples = Sample.FindByPackage("com.tl.unity.ui", "0.3.0-preview.6").ToArray();
        foreach (var name in new[] { "Basics", "Hud", "Inventory", "Cards", "Menu" })
        {
            var sample = samples.Single(s => s.displayName == name);
            if (!Full(sample.importPath).StartsWith(assets, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Refusing an import outside scratch Assets: " + sample.importPath);
            RequireUnaliased(sample.importPath);
            if (sample.isImported || Directory.Exists(sample.importPath))
                throw new InvalidOperationException("Require a fresh sample import: " + name);
            if (!sample.Import(Sample.ImportOptions.None))
                throw new InvalidOperationException("Real Sample.Import failed: " + name);
            Debug.Log("UI NATIVE IMPORTED " + name);
        }
        Debug.Log("UI NATIVE FIVE SAMPLES IMPORTED");
    }
}
