using System.IO;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Scenes;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace TlUi.Editor
{
    public static class TlUiScreenMenu
    {
        public const string DefaultFolder = "Assets/Tl UI";

        const string StarterScreen =
@"<ui:UXML xmlns:ui=""UnityEngine.UIElements"">
    <ui:VisualElement name=""screen"" picking-mode=""Ignore"" style=""flex-grow: 1; align-items: center; justify-content: center;"">
        <ui:Label name=""hello"" text=""Hello"" style=""font-size: 96px; color: rgb(255, 255, 255); background-color: rgb(40, 90, 200); padding: 24px 48px; border-radius: 16px;"" />
    </ui:VisualElement>
</ui:UXML>
";

        public struct Created
        {
            public GameObject Screen;
            public SubScene Timelines;
            public TimelineAsset Timeline;
        }

        [MenuItem("GameObject/Tl UI/Screen", false, 10)]
        static void CreateFromMenu()
        {
            if (!HasSavedScene())
                return;
            var selected = EditorUtility.SaveFolderPanel("Choose a folder for this Tl UI screen", "Assets", "Tl UI");
            if (string.IsNullOrEmpty(selected))
                return;
            var relative = Path.GetRelativePath(Application.dataPath, selected).Replace('\\', '/');
            if (relative == ".." || relative.StartsWith("../", System.StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                EditorUtility.DisplayDialog("Tl UI Screen", "Choose a folder inside this project’s Assets folder.", "OK");
                return;
            }
            var folder = relative == "." ? "Assets" : "Assets/" + relative;
            if (!EditorUtility.DisplayDialog("Create Tl UI Screen",
                "This creates a screen and five files in the selected folder. Undo removes the scene objects. The files stay in that folder.\n\n" + folder,
                "Create Screen", "Cancel"))
                return;
            var created = Create(folder);
            if (created.Screen == null)
                return;
            OpenTimelinesObject(created.Timelines);
            TlUiScreens.EditTheMainTimeline(TlUiScreens.OpenForEditing(created.Timelines));
            Selection.activeGameObject = created.Screen;
        }

        public static PlayableDirector OpenTimelinesObject(SubScene timelines)
        {
            var host = TlUiScreens.OpenForEditing(timelines);
            return host != null ? host.GetComponent<PlayableDirector>() : null;
        }

        public static Created Create(string folder)
        {
            if (!HasSavedScene())
                return default;
            var screenScene = EditorSceneManager.GetActiveScene();
            CreateFolder(folder);
            var panelSettings = CreatePanelSettings(folder);
            var screenFile = CreateText(folder + "/Screen.uxml", StarterScreen);
            var timeline = CreateTimeline(folder + "/Screen Timeline.playable");
            var timelinesScenePath = CreateTimelinesScene(folder + "/Screen Timelines.unity", timeline, screenScene);

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Tl UI Screen");
            var subSceneObject = new GameObject("Screen Timelines");
            var subScene = subSceneObject.AddComponent<SubScene>();
            subScene.SceneAsset = AssetDatabase.LoadAssetAtPath<SceneAsset>(timelinesScenePath);
            subScene.AutoLoadScene = true;
            Undo.RegisterCreatedObjectUndo(subSceneObject, "Create Tl UI Screen");

            var screen = new GameObject("Screen");
            var panelRenderer = screen.AddComponent<PanelRenderer>();
            panelRenderer.panelSettings = panelSettings;
            panelRenderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(screenFile);
            var panel = screen.AddComponent<TlUiPanel>();
            panel.Panel = panelRenderer;
            panel.ScreenTimelines = subScene;
            Undo.RegisterCreatedObjectUndo(screen, "Create Tl UI Screen");
            Undo.CollapseUndoOperations(undoGroup);
            EditorSceneManager.MarkSceneDirty(screenScene);
            return new Created { Screen = screen, Timelines = subScene, Timeline = timeline };
        }

        static bool HasSavedScene()
        {
            if (!string.IsNullOrEmpty(EditorSceneManager.GetActiveScene().path))
                return true;
            EditorUtility.DisplayDialog("Tl UI Screen", "Save this scene first, then add the screen again.", "OK");
            return false;
        }

        static void CreateFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            var parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            CreateFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        static string CreateText(string wantedPath, string text)
        {
            var path = AssetDatabase.GenerateUniqueAssetPath(wantedPath);
            File.WriteAllText(path, text);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            return path;
        }

        static PanelSettings CreatePanelSettings(string folder)
        {
            var themePath = CreateText(folder + "/Screen Theme.tss", "@import url(\"unity-theme://default\");\n");
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(themePath);
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            AssetDatabase.CreateAsset(panelSettings, AssetDatabase.GenerateUniqueAssetPath(folder + "/Screen Panel Settings.asset"));
            return panelSettings;
        }

        public const string StarterTarget = "hello";
        public const double StarterSeconds = 0.6;

        static void AddStarterAnimate(TimelineAsset timeline, UiProperty property, float from, float to)
        {
            var track = timeline.CreateTrack<TlTrack>(null, "Animate");
            track.Template = new Tl_Ui_AnimateClip_TlData();
            var clip = track.CreateClip<TlClip>();
            var data = (Tl_Ui_AnimateClip_TlData)((TlClip)clip.asset).Data;
            data.Target = new UiTargetRef { Id = 0 };
            data.Property = property;
            data.From = from;
            data.To = to;
            data.Ease = new AnimationCurve(new Keyframe(0f, 0f, 0f, 2f), new Keyframe(1f, 1f, 0f, 0f));
            data.Hold = true;
            clip.start = 0.0;
            clip.duration = StarterSeconds;
            clip.displayName = TlUiTargets.ClipNameFor(data, StarterTarget);
            EditorUtility.SetDirty(clip.asset);
            EditorUtility.SetDirty(track);
        }

        static TimelineAsset CreateTimeline(string wantedPath)
        {
            var timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, AssetDatabase.GenerateUniqueAssetPath(wantedPath));
            AddStarterAnimate(timeline, UiProperty.Opacity, 0f, 1f);
            AddStarterAnimate(timeline, UiProperty.MoveY, 60f, 0f);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssetIfDirty(timeline);
            return timeline;
        }

        static string CreateTimelinesScene(string wantedPath, TimelineAsset timeline, UnityEngine.SceneManagement.Scene screenScene)
        {
            var path = AssetDatabase.GenerateUniqueAssetPath(wantedPath);
            var timelinesScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var timelines = new GameObject("Screen Timelines");
            var director = timelines.AddComponent<PlayableDirector>();
            director.playableAsset = timeline;
            director.playOnAwake = true;
            timelines.AddComponent<TlUiTimelines>().TargetNames.Add(StarterTarget);
            EditorSceneManager.SaveScene(timelinesScene, path);
            EditorSceneManager.CloseScene(timelinesScene, true);
            EditorSceneManager.SetActiveScene(screenScene);
            return path;
        }
    }
}
