using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace TlUi.Editor
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TlUiEditBar
    {
        static readonly GUIContent LayoutButton = new GUIContent("Layout", "Opens this screen's UXML in UI Builder: add elements, name them, style them.");
        static readonly GUIContent TimelineButton = new GUIContent("Timeline", "Opens the main timeline in the Timeline window, ready to scrub with element names.");
        static readonly GUIContent OtherTimelinesButton = new GUIContent("Other timelines", "Opens another timeline of this screen, or makes a new one.");

        public static void Draw(TlUiPanel panel, TlUiTimelines timelinesObject)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var layout = panel != null && panel.Panel != null ? panel.Panel.visualTreeAsset : null;
                using (new EditorGUI.DisabledScope(layout == null))
                    if (GUILayout.Button(LayoutButton, EditorStyles.miniButtonLeft, GUILayout.MinWidth(50f), GUILayout.ExpandWidth(true)))
                        TlUiScreens.EditTheLayout(panel);
                if (GUILayout.Button(TimelineButton, EditorStyles.miniButtonMid, GUILayout.MinWidth(50f), GUILayout.ExpandWidth(true)))
                {
                    var resolved = timelinesObject != null ? timelinesObject : TlUiScreens.ForPanel(panel, true);
                    if (resolved != null)
                        TlUiScreens.EditTheMainTimeline(resolved);
                    else if (panel == null || panel.ScreenTimelines != null || !TlUiScreens.HasSeveralTimelinesObjects())
                        EditorUtility.DisplayDialog("Tl UI", "This screen needs a Screen Timelines SubScene with one Tl UI Timelines component.", "OK");
                }
                var otherTimelines = GUILayoutUtility.GetRect(OtherTimelinesButton, EditorStyles.miniButtonRight, GUILayout.MinWidth(50f), GUILayout.ExpandWidth(true));
                if (EditorGUI.DropdownButton(otherTimelines, OtherTimelinesButton, FocusType.Passive, EditorStyles.miniButtonRight))
                    ShowTheOtherTimelines(otherTimelines, panel, timelinesObject);
            }
            EditorGUILayout.Space(4f);
        }

        static void ShowTheOtherTimelines(Rect under, TlUiPanel panel, TlUiTimelines timelinesObject)
        {
            timelinesObject = timelinesObject != null ? timelinesObject : TlUiScreens.ForPanel(panel, true);
            var menu = new GenericMenu();
            if (timelinesObject == null)
            {
                menu.AddDisabledItem(new GUIContent(TlUiScreens.HasSeveralTimelinesObjects() ? TlUiScreens.AssignScreenTimelines : "No Screen Timelines: right-click the Hierarchy, Tl UI > Screen"));
                menu.DropDown(under);
                return;
            }
            var slots = TlUiScreens.Slots(timelinesObject);
            for (var slot = 1; slot < slots.Count; slot++)
            {
                var timeline = slots[slot];
                if (timeline != null)
                    menu.AddItem(new GUIContent(timeline.name.Replace('/', '∕')), false, () => TlUiScreens.ShowInTheTimelineWindow(timeline, timelinesObject));
            }
            if (slots.Skip(1).Any(timeline => timeline != null))
                menu.AddSeparator("");
            menu.AddItem(new GUIContent("New timeline…"), false, () => PopupWindow.Show(under, new TlUiTypeANamePopup("Name of the new timeline", typed =>
            {
                var added = TlUiScreens.AddTimeline(timelinesObject, typed);
                if (added >= 0)
                    TlUiScreens.ShowInTheTimelineWindow(TlUiScreens.Slots(timelinesObject)[added], timelinesObject);
            }, "New Timeline")));
            menu.DropDown(under);
        }
    }

    [CustomEditor(typeof(TlUiPanel))]
    public sealed class TlUiPanelEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var panel = (TlUiPanel)target;
            TlUiEditBar.Draw(panel, TlUiScreens.ForPanel(panel));
            if (panel.ScreenTimelines == null && TlUiScreens.HasSeveralTimelinesObjects())
                EditorGUILayout.HelpBox(TlUiScreens.AssignScreenTimelines, MessageType.Warning);
            if (panel.ScreenTimelines != null && !string.IsNullOrEmpty(panel.ScreenTimelines.EditableScenePath) && GUILayout.Button("Show generated folder"))
            {
                var folder = Path.GetDirectoryName(panel.ScreenTimelines.EditableScenePath).Replace('\\', '/');
                var folderAsset = AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder);
                if (folderAsset != null)
                {
                    EditorUtility.FocusProjectWindow();
                    EditorGUIUtility.PingObject(folderAsset);
                }
            }
            DrawDefaultInspector();
        }
    }

    [CustomEditor(typeof(TlUiTimelines))]
    public sealed class TlUiTimelinesEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            var timelines = (TlUiTimelines)target;
            var panel = TlUiPanelLists.PanelsInOpenScenes().FirstOrDefault(candidate => TlUiScreens.PanelBelongsTo(candidate, timelines));
            TlUiEditBar.Draw(panel, timelines);
            DrawDefaultInspector();
            if (timelines.TargetNames.Any(name => !TlUiTimelines.TargetNameFits(name)))
                EditorGUILayout.HelpBox(TlUiTimelines.TargetNameTooLong, MessageType.Error);
        }
    }
}
