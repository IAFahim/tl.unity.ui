using System;
using System.IO;
using System.Linq;
using HudSample;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using Tl.Unity.Editor;
using TlUi;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

public static class HudBuilder
{
    const string IntroTimelineFile = "Hud Intro.playable";
    const string FlashTimelineFile = "Hud Flash.playable";
    const string PulseTimelineFile = "Hud Low Health Pulse.playable";
    const string ThemeFile = "Hud Theme.tss";
    const string PanelSettingsFile = "Hud Panel Settings.asset";
    const string ScreenFile = "Hud.uxml";
    const string BackpackRowFile = "BackpackRow.uxml";
    const string ObjectsSceneFile = "Hud Objects.unity";
    const string SceneFile = "Hud.unity";

    static string SampleFolder()
    {
        foreach (var guid in AssetDatabase.FindAssets("HudBuilder t:MonoScript"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == nameof(HudBuilder))
                return Path.GetDirectoryName(Path.GetDirectoryName(path)).Replace(Path.DirectorySeparatorChar, '/');
        }
        throw new InvalidOperationException("HudBuilder.cs was not found under Assets.");
    }

    static TimelineAsset LoadOrCreateShowTimeline(string path, double seconds, byte shownId)
    {
        var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
        if (existing != null)
            return existing;
        var timeline = TlTimelines.CreateAsset();
        AssetDatabase.CreateAsset(timeline, path);
        timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
        timeline.fixedDuration = seconds;
        var track = timeline.CreateTrack<TlTrack>(null, "Show");
        track.Template = new Tl_Ui_ShowClip_TlData();
        var clip = track.CreateClip<TlClip>();
        clip.displayName = "Show";
        clip.start = 0.0;
        clip.duration = seconds;
        ((Tl_Ui_ShowClip_TlData)((TlClip)clip.asset).Data).Target = new UiTargetRef { Id = shownId };
        EditorUtility.SetDirty(clip.asset);
        EditorUtility.SetDirty(track);
        EditorUtility.SetDirty(timeline);
        AssetDatabase.SaveAssets();
        return timeline;
    }

    static TimelineAsset LoadOrCreatePulseTimeline(string path, byte pulsingId)
    {
        var existing = AssetDatabase.LoadAssetAtPath<TimelineAsset>(path);
        if (existing != null)
            return existing;
        var timeline = TlTimelines.CreateAsset();
        AssetDatabase.CreateAsset(timeline, path);
        timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
        timeline.fixedDuration = 0.8;
        var track = timeline.CreateTrack<TlTrack>(null, "Pulse");
        track.Template = new Tl_Ui_AddClassClip_TlData();
        var clip = track.CreateClip<TlClip>();
        clip.displayName = "Pulse";
        clip.start = 0.0;
        clip.duration = 0.4;
        var data = (Tl_Ui_AddClassClip_TlData)((TlClip)clip.asset).Data;
        data.Target = new UiTargetRef { Id = pulsingId };
        data.Class = new UiClassRef { Slot = 0 };
        timeline.CreateMarkerTrack();
        timeline.markerTrack.CreateMarker<TlTimelineSettings>(0.0).End = TlEnd.Loop;
        EditorUtility.SetDirty(clip.asset);
        EditorUtility.SetDirty(track);
        EditorUtility.SetDirty(timeline);
        AssetDatabase.SaveAssets();
        return timeline;
    }

    static PanelSettings LoadOrCreatePanelSettings(string folder)
    {
        var path = folder + "/" + PanelSettingsFile;
        var existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(path);
        if (existing != null)
            return existing;
        var themePath = folder + "/" + ThemeFile;
        if (!File.Exists(themePath))
        {
            File.WriteAllText(themePath, "@import url(\"unity-theme://default\");\n");
            AssetDatabase.ImportAsset(themePath, ImportAssetOptions.ForceSynchronousImport);
        }
        var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
        panelSettings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
        panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        panelSettings.referenceResolution = new Vector2Int(1920, 1080);
        AssetDatabase.CreateAsset(panelSettings, path);
        AssetDatabase.SaveAssets();
        return panelSettings;
    }

    static void CreateObjectsScene(string folder)
    {
        var objects = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var sequence = new GameObject("UI Sequence");
        var director = sequence.AddComponent<PlayableDirector>();
        director.playableAsset = AssetDatabase.LoadAssetAtPath<TimelineAsset>(folder + "/" + IntroTimelineFile);
        director.playOnAwake = true;
        var alsoPlays = sequence.AddComponent<TlAlsoPlays>();
        alsoPlays.Timelines.Add(AssetDatabase.LoadAssetAtPath<TimelineAsset>(folder + "/" + FlashTimelineFile));
        alsoPlays.Timelines.Add(AssetDatabase.LoadAssetAtPath<TimelineAsset>(folder + "/" + PulseTimelineFile));
        sequence.AddComponent<TlUiTimelines>();
        sequence.AddComponent<HudDemoAuthoring>();
        new GameObject("Player").AddComponent<HudItemsAuthoring>();
        EditorSceneManager.SaveScene(objects, folder + "/" + ObjectsSceneFile);
    }

    static void ConfigurePanel(TlUiPanel uiPanel, HudView hudView, BackpackRows backpackRows, string folder)
    {
        uiPanel.Targets.Clear();
        uiPanel.Commands.Clear();
        uiPanel.ClassSlots.Clear();
        uiPanel.ClassSlots.Add("pulse");
        uiPanel.DataSource = hudView;
        uiPanel.Lists.Clear();
        uiPanel.Lists.Add(new UiListBinding { TargetId = 4, Rows = backpackRows, RowTemplate = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(folder + "/" + BackpackRowFile) });
    }

    static void CreateScene(string folder)
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var ui = new GameObject("UI");
        var panelRenderer = ui.AddComponent<PanelRenderer>();
        panelRenderer.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(folder + "/" + PanelSettingsFile);
        panelRenderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(folder + "/" + ScreenFile);
        var hudView = ui.AddComponent<HudView>();
        var backpackRows = ui.AddComponent<BackpackRows>();
        var uiPanel = ui.AddComponent<TlUiPanel>();
        uiPanel.Panel = panelRenderer;
        ConfigurePanel(uiPanel, hudView, backpackRows, folder);
        var handView = ui.AddComponent<HandView>();
        handView.Panel = uiPanel;
        handView.ContainerId = 3;
        var focus = ui.AddComponent<HudFocus>();
        focus.Hand = handView;
        focus.Backpack = backpackRows;
        var subScene = new GameObject("Hud Objects").AddComponent<SubScene>();
        subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(folder + "/" + ObjectsSceneFile);
        subScene.AutoLoadScene = true;
        EditorSceneManager.SaveScene(scene, folder + "/" + SceneFile);
    }

    static void AddToBuildList(string scenePath)
    {
        var scenes = EditorBuildSettings.scenes.Where(scene => scene.path != scenePath && !(Path.GetFileName(scene.path) == Path.GetFileName(scenePath) && !File.Exists(scene.path))).ToList();
        scenes.Add(new EditorBuildSettingsScene(scenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static bool KeepsTheType(string path, string element, Type type)
    {
        var asset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
        return asset != null && asset.Instantiate().Q(element)?.dataSourceType == type;
    }

    static bool UxmlKeepsItsTypes(string folder) =>
        KeepsTheType(folder + "/" + ScreenFile, "hand", typeof(ItemHud)) && KeepsTheType(folder + "/" + BackpackRowFile, "item", typeof(BackpackRow));

    static void ImportAgainIfItsTypesWereNotCompiledYet(string folder)
    {
        if (UxmlKeepsItsTypes(folder))
            return;
        AssetDatabase.ImportAsset(folder + "/" + ScreenFile, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        AssetDatabase.ImportAsset(folder + "/" + BackpackRowFile, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
    }

    static bool UxmlAuthorsTheButtons(VisualTreeAsset screen)
    {
        var clone = screen.Instantiate();
        var heal = clone.Q<Button>("heal");
        var flash = clone.Q<Button>("flash");
        return heal != null && heal.HasComponent<TlSend>() && flash != null && flash.HasComponent<TlPlay>();
    }

    static void CheckWhatWasSaved(string scenePath)
    {
        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
        var uiPanel = UnityEngine.Object.FindAnyObjectByType<TlUiPanel>();
        var subScene = UnityEngine.Object.FindAnyObjectByType<SubScene>();
        var problem = uiPanel == null ? "no Tl UI Panel"
            : uiPanel.Panel == null || uiPanel.Panel.panelSettings == null || uiPanel.Panel.visualTreeAsset == null ? "the Panel Renderer is not wired"
            : !(uiPanel.DataSource is HudView) ? "the Tl UI Panel's data source is not the Hud View"
            : !UxmlAuthorsTheButtons(uiPanel.Panel.visualTreeAsset) ? "Hud.uxml does not author Send on Heal and Play on Flash"
            : !UxmlKeepsItsTypes(Path.GetDirectoryName(scenePath).Replace(Path.DirectorySeparatorChar, '/')) ? "the hand or the backpack row lost the type UI Builder lists fields from"
            : uiPanel.Lists.Count != 1 || !(uiPanel.Lists[0].Rows is BackpackRows) || uiPanel.Lists[0].RowTemplate == null ? "the backpack list is not wired to Backpack Rows and its row template"
            : UnityEngine.Object.FindAnyObjectByType<HudFocus>() is not HudFocus focus || focus.Hand == null || focus.Backpack == null || focus.Hand.Panel != uiPanel ? "the Hud Focus does not reach the hand view and the backpack rows"
            : subScene == null || subScene.SceneAsset == null ? "the SubScene has no scene"
            : null;
        if (problem != null)
            throw new InvalidOperationException("Hud saved wrong: " + problem);
    }

    public static string Build()
    {
        var folder = SampleFolder();
        ImportAgainIfItsTypesWereNotCompiledYet(folder);
        LoadOrCreateShowTimeline(folder + "/" + IntroTimelineFile, 1.5, 0);
        LoadOrCreateShowTimeline(folder + "/" + FlashTimelineFile, 0.5, 1);
        LoadOrCreatePulseTimeline(folder + "/" + PulseTimelineFile, 2);
        LoadOrCreatePanelSettings(folder);
        CreateObjectsScene(folder);
        CreateScene(folder);
        var scenePath = folder + "/" + SceneFile;
        AddToBuildList(scenePath);
        AssetDatabase.SaveAssets();
        CheckWhatWasSaved(scenePath);
        return scenePath;
    }

    public static void BuildHeadless() => Debug.Log("HudBuilder: built " + Build());

    [MenuItem("Tl UI/Samples/Build Hud")]
    public static void BuildFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        Build();
    }
}
