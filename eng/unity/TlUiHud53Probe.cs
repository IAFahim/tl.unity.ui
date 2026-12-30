using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using TlUi;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

public static class TlUiHud53Probe
{
    const string Package = "com.tl.unity.ui";
    const string Version = "0.3.0-preview.6";
    const string HandType = "HudSample.ItemHud, Tl.Unity.UI.Samples.Hud";
    const string RowType = "HudSample.BackpackRow, Tl.Unity.UI.Samples.Hud";

    static string Root => Directory.GetParent(Application.dataPath).FullName;
    static string Full(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    static void RequireUnaliased(string fullPath)
    {
        var path = Full(fullPath);
        for (var current = path; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Refusing a reparse-point path in the dedicated scratch project: " + current);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    static void RequireScratch()
    {
        var allowed = Environment.GetEnvironmentVariable("TL_UI53_PROBE");
        if (string.IsNullOrEmpty(allowed) || !string.Equals(Full(allowed), Full(Root), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("TL_UI53_PROBE must name this dedicated test project.");
        if (Application.platform != RuntimePlatform.WindowsEditor || Application.unityVersion != "7000.0.0b2")
            throw new InvalidOperationException("This receipt is only for Windows Unity 7000.0.0b2.");
        RequireUnaliased(Root);
        RequireUnaliased(Application.dataPath);
        if (EditorApplication.isPlaying)
            throw new InvalidOperationException("Run this diagnostic in a fresh EditMode Editor process.");
        Debug.Log("HUD53 editor=" + Application.unityVersion + " project=" + Root + " platform=" + Application.platform);
    }

    static string AssetPath(string fullPath)
    {
        var assets = Full(Application.dataPath);
        var path = Full(fullPath);
        var prefix = assets + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing anything outside imported scratch Assets: " + path);
        RequireUnaliased(path);
        return "Assets/" + path.Substring(prefix.Length).Replace('\\', '/');
    }

    static string Hash(string fullPath)
    {
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Expected sample asset or meta missing.", fullPath);
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(fullPath))).Replace("-", "").ToLowerInvariant();
    }

    static Sample Hud()
    {
        var sample = Sample.FindByPackage(Package, Version).Single(s => s.displayName == "Hud");
        if (!sample.isImported)
            throw new InvalidOperationException("Import the real Hud sample first.");
        return sample;
    }

    static string TypeName(Type type) => type?.AssemblyQualifiedName ?? "<null>";

    static (string Stage, string ElementName, string ExpectedName, Type Actual) Capture(
        Sample sample, string file, string elementName, string expectedName, string stage, VisualTreeAsset supplied = null)
    {
        var imported = Path.Combine(sample.importPath, file);
        var packageSource = Path.Combine(sample.resolvedPath, file);
        var path = AssetPath(imported);
        var asset = supplied ?? AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
        var importer = AssetImporter.GetAtPath(path);
        if (asset == null || importer == null || AssetDatabase.GetAssetPath(asset) != path)
            throw new InvalidOperationException("Missing or mismatched actual imported asset: " + path);
        var sourceHash = Hash(packageSource);
        var importedHash = Hash(imported);
        Debug.Log("HUD53 " + stage + " path=" + path +
            " guid=" + AssetDatabase.AssetPathToGUID(path) +
            " importer=" + TypeName(importer.GetType()) +
            " dependencyHash=" + AssetDatabase.GetAssetDependencyHash(path) +
            " packageSha256=" + sourceHash + " importedSha256=" + importedHash +
            " packageMetaSha256=" + Hash(packageSource + ".meta") +
            " importedMetaSha256=" + Hash(imported + ".meta"));
        if (sourceHash != importedHash)
            throw new InvalidOperationException("Imported source bytes differ from exact package sample: " + path);
        var element = asset.Instantiate().Q(elementName);
        if (element == null)
            throw new InvalidOperationException("Actual clone is missing element " + elementName + " from " + path);
        var actual = element.dataSourceType;
        Debug.Log("HUD53 " + stage + " element=" + elementName + " initialCloneType=" + TypeName(actual));
        return (stage, elementName, expectedName, actual);
    }

    static bool HudAssemblyLoaded() => AppDomain.CurrentDomain.GetAssemblies()
        .Any(assembly => assembly.GetName().Name == "Tl.Unity.UI.Samples.Hud");

    static bool Compare((string Stage, string ElementName, string ExpectedName, Type Actual) captured, Type expected)
    {
        Debug.Log("HUD53 " + captured.Stage + " element=" + captured.ElementName + " expected=" + captured.ExpectedName +
            " resolved=" + TypeName(expected) + " authoredCloneType=" + TypeName(captured.Actual) +
            " match=" + (expected != null && captured.Actual == expected));
        return expected != null && captured.Actual == null;
    }

    static (bool HandMissing, bool RowMissing, bool BothResolved) ObserveBoth(Sample sample, string handStage, string rowStage,
        VisualTreeAsset handAsset = null, VisualTreeAsset rowAsset = null)
    {
        var loadedBefore = HudAssemblyLoaded();
        var hand = Capture(sample, "Hud.uxml", "hand", HandType, handStage, handAsset);
        var loadedAfterHand = HudAssemblyLoaded();
        var row = Capture(sample, "BackpackRow.uxml", "item", RowType, rowStage, rowAsset);
        var loadedAfterRow = HudAssemblyLoaded();
        // Resolve expected names only after capturing BOTH actual clone types.
        var handExpected = Type.GetType(hand.ExpectedName, throwOnError: false);
        var rowExpected = Type.GetType(row.ExpectedName, throwOnError: false);
        Debug.Log("HUD53 " + handStage + "/" + rowStage + " sampleAssemblyLoaded before=" + loadedBefore +
            " afterHandClone=" + loadedAfterHand + " afterRowClone=" + loadedAfterRow + " afterExpectedResolution=" + HudAssemblyLoaded());
        return (Compare(hand, handExpected), Compare(row, rowExpected), handExpected != null && rowExpected != null);
    }

    public static void ImportFive()
    {
        RequireScratch();
        var samples = Sample.FindByPackage(Package, Version).ToArray();
        foreach (var name in new[] { "Basics", "Hud", "Inventory", "Cards", "Menu" })
        {
            var sample = samples.Single(s => s.displayName == name);
            AssetPath(sample.importPath);
            if (sample.isImported || Directory.Exists(sample.importPath))
                throw new InvalidOperationException("Require a fresh sample import: " + name);
            if (!sample.Import(Sample.ImportOptions.None))
                throw new InvalidOperationException("Real Sample.Import failed: " + name);
            Debug.Log("HUD53 IMPORTED " + name + " path=" + sample.importPath);
        }
    }

    public static void BeforeBuild()
    {
        RequireScratch();
        var sample = Hud();
        ObserveBoth(sample, "pre-build", "pre-build");
        Debug.Log("HUD53 PRE-BUILD OBSERVED");
    }

    public static void AfterBuild()
    {
        RequireScratch();
        var sample = Hud();
        var scenePath = AssetPath(Path.Combine(sample.importPath, "Hud.unity"));
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var panel = UnityEngine.Object.FindAnyObjectByType<TlUiPanel>();
        if (panel == null || panel.Panel == null || panel.Panel.visualTreeAsset == null ||
            panel.Lists.Count != 1 || panel.Lists[0].RowTemplate == null)
            throw new InvalidOperationException("Saved Hud scene is missing actual authored references.");
        ObserveBoth(sample, "saved-scene-panel", "saved-scene-row", panel.Panel.visualTreeAsset, panel.Lists[0].RowTemplate);
        Debug.Log("HUD53 POST-BUILD OBSERVED");
    }

    public static void ForceReimportOnlyAfterCapturedNull()
    {
        RequireScratch();
        if (Environment.GetEnvironmentVariable("TL_UI53_ALLOW_FORCE") != "1")
            throw new InvalidOperationException("Explicit scratch-only force-reimport authorization required.");
        var sample = Hud();
        var observed = ObserveBoth(sample, "pre-force", "pre-force");
        if (!observed.BothResolved || (!observed.HandMissing && !observed.RowMissing))
            throw new InvalidOperationException("Require both expected types to resolve and an actual missing clone type. Do not force import otherwise.");
        foreach (var file in new[] { "Hud.uxml", "BackpackRow.uxml" })
        {
            var imported = Path.Combine(sample.importPath, file);
            var oldHash = Hash(imported);
            AssetDatabase.ImportAsset(AssetPath(imported), ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            if (Hash(imported) != oldHash)
                throw new InvalidOperationException("Unity changed authored UXML bytes during the scratch diagnostic: " + file);
        }
        ObserveBoth(sample, "post-force", "post-force");
        Debug.Log("HUD53 FORCE OBSERVED");
    }
}
