using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using InvalidOperationException = System.InvalidOperationException;
using StringComparer = System.StringComparer;
using Tl.Unity;
using Tl.Unity.Editor;
using Unity.Scenes;
using Unity.Scenes.Editor;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tl.Unity.UI.Editor.Tests")]

namespace TlUi.Editor
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class TlUiScreens
    {
        internal const string AssignScreenTimelines = "Assign this screen’s Screen Timelines object.";

        public static List<TlUiTimelines> TimelinesObjectsInOpenScenes() => Object.FindObjectsByType<TlUiTimelines>(FindObjectsInactive.Include).ToList();

        public static List<TimelineAsset> Slots(TlUiTimelines timelinesObject)
        {
            var slots = new List<TimelineAsset>();
            var director = timelinesObject != null ? timelinesObject.GetComponent<PlayableDirector>() : null;
            if (director == null)
                return slots;
            slots.Add(director.playableAsset as TimelineAsset);
            var alsoPlays = director.GetComponent<TlAlsoPlays>();
            if (alsoPlays != null)
                slots.AddRange(alsoPlays.Timelines);
            return slots;
        }

        static bool HasTlContent(TimelineAsset timeline)
            => timeline != null && (TlInspectorModel.TlTracks(timeline) > 0 || TlDirectorTimelines.Markers(timeline).Any());

        static HashSet<TimelineAsset> ExportedTimelines(IReadOnlyList<GameObject> roots, IReadOnlyList<string> timelines)
        {
            var names = new HashSet<string>(timelines, StringComparer.Ordinal);
            var exported = new HashSet<TimelineAsset>();
            var byName = new Dictionary<string, TimelineAsset>(StringComparer.Ordinal);
            foreach (var director in roots.SelectMany(root => root.GetComponentsInChildren<PlayableDirector>(true)).Distinct())
                foreach (var timeline in TlInspectorModel.Plays(director, director.GetComponent<TlAlsoPlays>()))
                {
                    if (!HasTlContent(timeline) || !names.Contains(timeline.name))
                        continue;
                    if (byName.TryGetValue(timeline.name, out var existing) && existing != timeline)
                        throw new InvalidOperationException("Tl: two timelines are named " + timeline.name + "; rename one before exporting.");
                    byName[timeline.name] = timeline;
                    exported.Add(timeline);
                }
            return exported;
        }

        internal static string ScreenJson(IReadOnlyList<GameObject> roots, IReadOnlyList<string> timelines)
        {
            var hosts = roots.SelectMany(root => root.GetComponentsInChildren<TlUiTimelines>(true)).Distinct().ToArray();
            var panels = roots.SelectMany(root => root.GetComponentsInChildren<TlUiPanel>(true)).Distinct().ToArray();
            if (hosts.Length == 0 && panels.Length == 0)
                return null;
            var exported = ExportedTimelines(roots, timelines);
            var screens = new List<object>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var linked = new HashSet<TlUiPanel>();
            foreach (var host in hosts.OrderBy(h => h.name, StringComparer.Ordinal))
            {
                if (string.IsNullOrWhiteSpace(host.name) || !seen.Add(host.name))
                    throw new InvalidOperationException("Tl UI: give each screen director a unique name before exporting: " + host.name);
                var slots = Slots(host);
                foreach (var slot in slots)
                    if (slot != null && !exported.Contains(slot))
                        throw new InvalidOperationException("Tl UI: " + host.name + " uses " + slot.name + " outside the exported Tl project. Check its tracks.");
                if (host.TargetNames.Count > TlUiTimelines.MostTargetNames || host.TargetNames.Any(name => !TlUiTimelines.TargetNameFits(name)))
                    throw new InvalidOperationException("Tl UI: " + host.name + " needs at most " + TlUiTimelines.MostTargetNames + " targets. " + TlUiTimelines.TargetNameTooLong);
                var views = new List<object>();
                var panelNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var panel in panels.Where(p => PanelBelongsTo(p, host)).OrderBy(p => p.name, StringComparer.Ordinal))
                {
                    if (string.IsNullOrWhiteSpace(panel.name) || !panelNames.Add(panel.name))
                        throw new InvalidOperationException("Tl UI: give each panel of " + host.name + " a unique name.");
                    if (panel.Targets.Any(t => t.Id < 0 || t.Id > global::Tl.Ui.UiIds.HighestId || string.IsNullOrWhiteSpace(t.Selector)))
                        throw new InvalidOperationException("Tl UI: set a selector and a target Id from 0 to 63 on " + panel.name + ".");
                    if (!linked.Add(panel))
                        throw new InvalidOperationException("Tl UI: assign a single screen director to " + panel.name + ".");
                    views.Add(new
                    {
                        name = panel.name,
                        layout = panel.Panel == null || panel.Panel.visualTreeAsset == null ? null : panel.Panel.visualTreeAsset.name,
                        dataSource = panel.DataSource == null ? null : panel.DataSource.name,
                        targets = panel.Targets.Select(t => new { id = t.Id, selector = t.Selector }),
                        classes = panel.ClassSlots,
                        templates = panel.TemplateSlots.Select(template => template == null ? null : template.name),
                        texts = panel.TextSlots,
                        commands = panel.Commands.Select(c => new
                        {
                            target = c.TargetId, on = c.On.ToString(), action = c.Do.ToString(),
                            slot = Slot(c.Do, c.TimelineSlot, c.TimelineAsset, c.HasTimelineAsset),
                            code = c.GameCode, payload = c.GamePayload, callbacks = c.OnInvoke?.GetPersistentEventCount() ?? 0
                        }),
                        signals = panel.Signals.Select(s => new
                        {
                            code = s.Code, action = s.Do.ToString(),
                            slot = Slot(s.Do, s.TimelineSlot, s.TimelineAsset, s.HasTimelineAsset),
                            gameCode = s.GameCode, callbacks = s.OnSignal?.GetPersistentEventCount() ?? 0
                        }),
                        lists = panel.Lists.Select(l => new
                        {
                            target = l.TargetId, rows = l.Rows == null ? null : l.Rows.name,
                            template = l.RowTemplate == null ? null : l.RowTemplate.name,
                            click = l.ClickCode, select = l.SelectCode, drag = l.DragCode, drop = l.DropCode
                        })
                    });
                }
                screens.Add(new { name = host.name, slots = slots.Select(t => t == null ? null : t.name), targets = host.TargetNames, panels = views });

                int? Slot(UiCommandAction action, int index, TimelineAsset asset, bool byAsset)
                {
                    if (action == UiCommandAction.InvokeEvent || action == UiCommandAction.SendToGame)
                        return null;
                    if (byAsset)
                        index = slots.IndexOf(asset);
                    if (index < 0 || index >= slots.Count || slots[index] == null)
                        throw new InvalidOperationException("Tl UI: choose an assigned timeline slot for " + action + " on " + host.name + ".");
                    return index;
                }
            }
            foreach (var panel in panels)
                if (!linked.Contains(panel))
                    throw new InvalidOperationException("Tl UI: open the Screen Timelines SubScene for " + panel.name + " and include its director in the export.");
            return JsonSerializer.Serialize(new { schema = 1, screens }, TlTimelinePacker.JsonLayout);
        }

        public static bool Plays(TlUiTimelines timelinesObject, TimelineAsset timeline)
        {
            var director = timelinesObject != null ? timelinesObject.GetComponent<PlayableDirector>() : null;
            return director != null && timeline != null && TlInspectorModel.Plays(director, director.GetComponent<TlAlsoPlays>()).Contains(timeline);
        }

        public static TlUiTimelines TimelinesObjectFor(TimelineAsset timeline)
        {
            var shownWithItsDirector = TlUiTargets.TimelinesObjectOf(TimelineEditor.inspectedDirector);
            if (Plays(shownWithItsDirector, timeline))
                return shownWithItsDirector;
            if (TimelineEditor.inspectedAsset == timeline && s_shownTimeline == timeline && Plays(s_shownTimelines, timeline))
                return s_shownTimelines;
            return ClosedSubScenesThatPlay(timeline).Any() ? null : Only(TimelinesObjectsInOpenScenes().Where(timelinesObject => Plays(timelinesObject, timeline)));
        }

        static T Only<T>(IEnumerable<T> candidates) where T : class
        {
            using var list = candidates.GetEnumerator();
            if (!list.MoveNext())
                return null;
            var first = list.Current;
            return list.MoveNext() ? null : first;
        }

        internal static bool HasSeveralTimelinesObjects() => TimelinesObjectsInOpenScenes().Count + ClosedScreenTimelines().Count > 1;

        internal static SubScene SubSceneFor(TlUiPanel panel)
        {
            if (panel != null && panel.ScreenTimelines != null)
                return panel.ScreenTimelines;
            return TimelinesObjectsInOpenScenes().Count == 0 ? Only(ClosedScreenTimelines()) : null;
        }

        internal static TlUiTimelines ForPanel(TlUiPanel panel) => ForPanel(panel, false);

        internal static TlUiTimelines ForPanel(TlUiPanel panel, bool open)
        {
            var subScene = SubSceneFor(panel);
            if (subScene != null)
                return open ? OpenForEditing(subScene) : TimelinesInEditingScene(subScene);
            return ClosedScreenTimelines().Count == 0 ? Only(TimelinesObjectsInOpenScenes()) : null;
        }

        internal static bool PanelBelongsTo(TlUiPanel panel, TlUiTimelines timelinesObject)
        {
            if (timelinesObject == null)
                return false;
            if (panel.ScreenTimelines != null)
                return TimelinesInEditingScene(panel.ScreenTimelines) == timelinesObject;
            return ForPanel(panel) == timelinesObject;
        }

        static TlUiTimelines s_shownTimelines;
        static TimelineAsset s_shownTimeline;
        static string s_timelinesScriptPath;

        static string TimelinesScriptPath()
        {
            if (s_timelinesScriptPath != null)
                return s_timelinesScriptPath;
            var script = MonoImporter.GetAllRuntimeMonoScripts().FirstOrDefault(candidate => candidate != null && candidate.GetClass() == typeof(TlUiTimelines));
            s_timelinesScriptPath = script != null ? AssetDatabase.GetAssetPath(script) : "";
            return s_timelinesScriptPath;
        }

        static bool IsOpenForEditing(SubScene subScene) => subScene.EditingScene.IsValid() && subScene.EditingScene.isLoaded;

        static string[] FilesTheSubSceneUses(SubScene subScene) => string.IsNullOrEmpty(subScene.EditableScenePath) ? new string[0] : AssetDatabase.GetDependencies(subScene.EditableScenePath, true);

        const double SecondsAFoundListStaysTrue = 0.5;
        static double s_closedFoundAt = double.MinValue;
        static List<SubScene> s_closedFound = new List<SubScene>();

        public static List<SubScene> ClosedScreenTimelines()
        {
            var now = EditorApplication.timeSinceStartup;
            if (now - s_closedFoundAt < SecondsAFoundListStaysTrue && s_closedFound.All(subScene => subScene != null && !IsOpenForEditing(subScene)))
                return s_closedFound;
            var timelinesScript = TimelinesScriptPath();
            s_closedFound = Object.FindObjectsByType<SubScene>(FindObjectsInactive.Include)
                .Where(subScene => subScene.SceneAsset != null && !IsOpenForEditing(subScene) && FilesTheSubSceneUses(subScene).Contains(timelinesScript))
                .ToList();
            s_closedFoundAt = now;
            return s_closedFound;
        }

        public static void ForgetWhatWasFound() => s_closedFoundAt = double.MinValue;

        public static SubScene ClosedSubSceneThatPlays(TimelineAsset timeline)
            => Only(ClosedSubScenesThatPlay(timeline));

        static IEnumerable<SubScene> ClosedSubScenesThatPlay(TimelineAsset timeline)
        {
            var timelinePath = AssetDatabase.GetAssetPath(timeline);
            if (string.IsNullOrEmpty(timelinePath))
                return Enumerable.Empty<SubScene>();
            return ClosedScreenTimelines().Where(subScene => FilesTheSubSceneUses(subScene).Contains(timelinePath));
        }

        public static TlUiTimelines OpenForEditing(SubScene subScene)
        {
            if (subScene == null)
                return null;
            if (!IsOpenForEditing(subScene))
            {
                SubSceneUtility.EditScene(subScene);
                ForgetWhatWasFound();
            }
            return TimelinesInEditingScene(subScene);
        }

        static TlUiTimelines TimelinesInEditingScene(SubScene subScene) => IsOpenForEditing(subScene)
            ? Only(TimelinesObjectsInOpenScenes().Where(timelines => timelines.gameObject.scene == subScene.EditingScene))
            : null;

        public static TlUiTimelines OpenEveryClosedScreenTimelines()
        {
            TlUiTimelines first = null;
            foreach (var subScene in ClosedScreenTimelines())
            {
                var opened = OpenForEditing(subScene);
                if (first == null)
                    first = opened;
            }
            return first;
        }

        public static TlUiTimelines FindOrOpenTimelinesObject() => ForPanel(null, true);

        public static TlUiTimelines FindOrOpenTimelinesObjectFor(TimelineAsset timeline)
        {
            var open = TimelinesObjectsInOpenScenes().Where(timelinesObject => Plays(timelinesObject, timeline)).ToList();
            var closed = ClosedSubScenesThatPlay(timeline).ToList();
            if (open.Count == 0)
                return OpenForEditing(Only(closed));
            return open.Count == 1 && closed.Count == 0 ? open[0] : null;
        }

        public static PlayableDirector ShowInTheTimelineWindow(TimelineAsset timeline) => ShowInTheTimelineWindow(timeline, FindOrOpenTimelinesObjectFor(timeline));

        internal static PlayableDirector ShowInTheTimelineWindow(TimelineAsset timeline, TlUiTimelines timelinesObject)
        {
            var director = timelinesObject != null ? timelinesObject.GetComponent<PlayableDirector>() : null;
            if (director == null)
                return null;
            if (Application.isBatchMode)
                return director;
            s_shownTimelines = timelinesObject;
            s_shownTimeline = timeline;
            var window = TimelineEditor.GetOrCreateWindow();
            window.Show();
            window.locked = false;
            if (director.playableAsset == timeline)
                window.SetTimeline(director);
            else
                window.SetTimeline(timeline);
            window.locked = true;
            return director;
        }

        [OnOpenAsset(0)]
        static bool OpenATimelineWithItsScreen(EntityId entityId, int line)
        {
            var timeline = EditorUtility.EntityIdToObject(entityId) as TimelineAsset;
            return timeline != null && ShowInTheTimelineWindow(timeline) != null;
        }

        public static void EditTheMainTimeline(TlUiTimelines timelinesObject)
        {
            var main = Slots(timelinesObject).FirstOrDefault();
            if (main != null)
                ShowInTheTimelineWindow(main, timelinesObject);
        }

        public static void EditTheMainTimelineOfAnyScreen()
        {
            var timelinesObject = FindOrOpenTimelinesObject();
            if (timelinesObject != null)
                EditTheMainTimeline(timelinesObject);
            else if (!Application.isBatchMode)
                EditorUtility.DisplayDialog("Tl UI", "There is no Screen Timelines in the open scenes. Right-click the Hierarchy and pick Tl UI > Screen to make one.", "OK");
        }

        public static void EditTheLayout(TlUiPanel panel)
        {
            var layout = panel != null && panel.Panel != null ? panel.Panel.visualTreeAsset : null;
            if (layout != null)
                AssetDatabase.OpenAsset(layout);
        }

        static string FileNameFrom(string typedName)
        {
            var name = new string(typedName.Trim().Select(letter => Path.GetInvalidFileNameChars().Contains(letter) || letter == '/' || letter == '\\' ? ' ' : letter).ToArray()).Trim();
            return name.Length == 0 ? "New Timeline" : name;
        }

        public static int AddTimeline(TlUiTimelines timelinesObject, string typedName)
        {
            var director = timelinesObject != null ? timelinesObject.GetComponent<PlayableDirector>() : null;
            if (director == null)
                return -1;
            var mainPath = AssetDatabase.GetAssetPath(director.playableAsset);
            var destination = mainPath != null && mainPath.StartsWith("Assets/", System.StringComparison.Ordinal) ? mainPath : director.gameObject.scene.path;
            if (string.IsNullOrEmpty(destination))
            {
                EditorUtility.DisplayDialog("New Timeline", "Save Screen Timelines before adding a timeline.", "OK");
                return -1;
            }
            var folder = Path.GetDirectoryName(destination).Replace('\\', '/');
            var timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + FileNameFrom(typedName) + ".playable"));
            AssetDatabase.SaveAssetIfDirty(timeline);
            return AddExistingTimeline(timelinesObject, timeline);
        }

        public static int AddExistingTimeline(TlUiTimelines timelinesObject, TimelineAsset timeline)
        {
            var director = timelinesObject != null ? timelinesObject.GetComponent<PlayableDirector>() : null;
            if (director == null || timeline == null)
                return -1;
            var slots = Slots(timelinesObject);
            if (slots.Contains(timeline))
                return slots.IndexOf(timeline);
            var alsoPlays = TlInspectorModel.AlsoPlays(director, true);
            Undo.RecordObject(alsoPlays, "Add Tl UI Timeline");
            alsoPlays.Timelines.Add(timeline);
            PrefabUtility.RecordPrefabInstancePropertyModifications(alsoPlays);
            EditorUtility.SetDirty(alsoPlays);
            var scene = director.gameObject.scene;
            EditorSceneManager.MarkSceneDirty(scene);
            return alsoPlays.Timelines.Count;
        }

        static TlUiPanel PanelOnTheSelection() => Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TlUiPanel>() : null;

        static bool SelectionIsAScreenPart() =>
            Selection.activeGameObject != null
            && (Selection.activeGameObject.GetComponent<TlUiPanel>() != null
                || Selection.activeGameObject.GetComponent<TlUiTimelines>() != null
                || Selection.activeGameObject.GetComponent<SubScene>() != null);

        [MenuItem("GameObject/Tl UI/Edit Layout", false, 11)]
        static void EditTheLayoutFromTheMenu() => EditTheLayout(PanelOnTheSelection());

        [MenuItem("GameObject/Tl UI/Edit Layout", true)]
        static bool CanEditTheLayout() => PanelOnTheSelection() != null && PanelOnTheSelection().Panel != null && PanelOnTheSelection().Panel.visualTreeAsset != null;

        [MenuItem("GameObject/Tl UI/Edit Timeline", false, 12)]
        static void EditTheTimelineFromTheMenu()
        {
            var subScene = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<SubScene>() : null;
            var panel = PanelOnTheSelection();
            var timelinesObject = subScene != null ? OpenForEditing(subScene) : panel != null ? ForPanel(panel, true) : Selection.activeGameObject.GetComponent<TlUiTimelines>();
            if (timelinesObject == null && panel != null && HasSeveralTimelinesObjects())
                EditorUtility.DisplayDialog("Tl UI", AssignScreenTimelines, "OK");
            EditTheMainTimeline(timelinesObject);
        }

        [MenuItem("GameObject/Tl UI/Edit Timeline", true)]
        static bool CanEditTheTimeline() => SelectionIsAScreenPart();
    }
}
