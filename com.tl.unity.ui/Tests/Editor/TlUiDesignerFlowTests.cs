using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using Tl.Unity.Editor;
using TlUi;
using TlUi.Editor;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEditor.Timeline.Actions;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace TlUiPackage.EditorTests
{
    public class TlUiDesignerFlowTests
    {
        const string FlowFolder = "Assets/Tl UI Designer Flow Test";
        const string FlowScene = FlowFolder + "/Flow.unity";

        static (string Menu, System.Type Data)[] Blocks => new[]
        {
            ("UI/Show", typeof(Tl_Ui_ShowClip_TlData)),
            ("UI/Hide", typeof(Tl_Ui_HideClip_TlData)),
            ("UI/Enable", typeof(Tl_Ui_EnableClip_TlData)),
            ("UI/Disable", typeof(Tl_Ui_DisableClip_TlData)),
            ("UI/Add Class", typeof(Tl_Ui_AddClassClip_TlData)),
            ("UI/Remove Class", typeof(Tl_Ui_RemoveClassClip_TlData)),
            ("UI/Attach", typeof(Tl_Ui_AttachClip_TlData)),
            ("UI/Animate", typeof(Tl_Ui_AnimateClip_TlData)),
            ("UI/Text", typeof(Tl_Ui_TextClip_TlData)),
            ("UI/Signal", typeof(Tl_Ui_SignalClip_TlData)),
            ("UI/Focus", typeof(Tl_Ui_FocusClip_TlData)),
        };

        static System.Type TimelineEditorInternal(string name) => typeof(TimelineEditor).Assembly.GetType("UnityEditor.Timeline." + name, true);

        static List<System.Type> TracksInThePlusMenu()
        {
            var typeUtility = TimelineEditorInternal("TypeUtility");
            var allTracks = (IEnumerable<System.Type>)typeUtility.GetMethod("AllTrackTypes", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            var isHidden = typeUtility.GetMethod("IsHiddenInMenu", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(System.Type) }, null);
            return allTracks.Where(track => !(bool)isHidden.Invoke(null, new object[] { track })).ToList();
        }

        static TlTrack AddFromThePlusMenu(TimelineAsset timeline, System.Type menuTrack)
        {
            var createTrack = TimelineEditorInternal("TimelineHelpers").GetMethod("CreateTrack", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(TimelineAsset), typeof(System.Type), typeof(TrackAsset), typeof(string) }, null);
            createTrack.Invoke(null, new object[] { timeline, menuTrack, null, null });
            return timeline.GetRootTracks().Last() as TlTrack;
        }

        static string MenuPathOf(System.Type track) => track.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName;

        static System.Type MenuTrack(string menuPath)
        {
            var menuTrack = TracksInThePlusMenu().FirstOrDefault(track => MenuPathOf(track) == menuPath);
            Assert.IsNotNull(menuTrack, menuPath + " is in the Timeline + menu");
            return menuTrack;
        }

        static TlUiScreenMenu.Created ScreenWithAHideClip(double start, double duration)
        {
            var flowScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(FlowFolder))
                AssetDatabase.CreateFolder("Assets", "Tl UI Designer Flow Test");
            Assert.IsTrue(EditorSceneManager.SaveScene(flowScene, FlowScene));
            var created = TlUiScreenMenu.Create(FlowFolder);
            Assert.IsNotNull(created.Screen, "GameObject > Tl UI > Screen makes the screen");
            var hideTrack = AddFromThePlusMenu(created.Timeline, MenuTrack("UI/Hide"));
            var hideClip = hideTrack.CreateClip<TlClip>();
            hideClip.start = start;
            hideClip.duration = duration;
            EditorUtility.SetDirty(hideClip.asset);
            EditorUtility.SetDirty(hideTrack);
            EditorUtility.SetDirty(created.Timeline);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(flowScene);
            return created;
        }

        static void ForgetTheFlow()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(FlowFolder);
        }

        [Test]
        public void InactiveScreenCanSendACommandBeforeActivation()
        {
            using var world = new World("Editor screen");
            var manager = world.EntityManager;
            var host = manager.CreateEntity();
            manager.AddBuffer<UiTimelineSlot>(host);
            manager.AddBuffer<UiCommandInbox>(host);
            var screen = new GameObject("Inactive screen");
            try
            {
                screen.SetActive(false);
                var panel = screen.AddComponent<TlUiPanel>();
                panel.Bind(world);
                panel.SendToGame(42, 0, 0);
                Assert.AreEqual(42, manager.GetBuffer<UiCommandInbox>(host)[0].Code);
                var queries = typeof(TlUiPanel).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Where(field => field.FieldType == typeof(EntityQuery))
                    .Select(field => (EntityQuery)field.GetValue(panel)).ToArray();
                CollectionAssert.AreEqual(new EntityQuery[5], queries);
            }
            finally
            {
                Object.DestroyImmediate(screen);
            }
        }

        [Test]
        public void EveryUiBlockIsInTheTimelinePlusMenuAndAddsATlTrackOfThatBlock()
        {
            var wanted = TlMenuStubFiles.Wanted();
            var plusMenu = TracksInThePlusMenu();
            foreach (var block in Blocks)
            {
                var stub = block.Data.Name.Replace("_TlData", "_TlMenu") + ".cs";
                Assert.IsTrue(wanted.ContainsKey(stub), "com.tl.ui opts in with [assembly: TlMenuEntries], so Tl writes " + stub);
                var menuTrack = plusMenu.FirstOrDefault(track => MenuPathOf(track) == block.Menu);
                Assert.IsNotNull(menuTrack, block.Menu + " is in the Timeline + menu");
                var menuTrackInstance = ScriptableObject.CreateInstance(menuTrack);
                Assert.AreEqual(menuTrack.Name, MonoScript.FromScriptableObject(menuTrackInstance)?.name, block.Menu + " lives in a file named after its class, so Timeline accepts it");
                Object.DestroyImmediate(menuTrackInstance);

                var timeline = TlTimelines.CreateAsset();
                var track = AddFromThePlusMenu(timeline, menuTrack);
                var shortName = block.Menu.Substring("UI/".Length);
                Assert.IsNotNull(track, block.Menu + " turns into a Tl track when picked");
                Assert.AreEqual(1, timeline.GetRootTracks().Count(), "the menu entry itself is not left in the timeline");
                Assert.AreEqual(shortName, track.name);
                Assert.AreEqual(block.Data, track.Template.GetType());
                var clip = track.CreateClip<TlClip>();
                Assert.AreEqual(block.Data, ((TlClip)clip.asset).Data.GetType(), "a clip added on the track is a " + shortName + " clip");
                Assert.AreEqual(shortName, clip.displayName);
                Object.DestroyImmediate(timeline);
            }
        }

        [Test]
        public void TheTargetActionNamesAClipsTargetAndAddsNewNamesToTheTimelinesObject()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var timelinesObject = new GameObject("Screen Timelines").AddComponent<TlUiTimelines>();
            timelinesObject.TargetNames.Add("hello");
            var timeline = TlTimelines.CreateAsset();
            var hide = AddFromThePlusMenu(timeline, MenuTrack("UI/Hide")).CreateClip<TlClip>();
            var animate = AddFromThePlusMenu(timeline, MenuTrack("UI/Animate")).CreateClip<TlClip>();
            var signal = AddFromThePlusMenu(timeline, MenuTrack("UI/Signal")).CreateClip<TlClip>();
            var action = new TlUiTargetAction();

            Assert.AreEqual(ActionValidity.Valid, action.Validate(new[] { hide }), "Tl UI Target is offered on a Hide clip");
            Assert.AreEqual(ActionValidity.Valid, action.Validate(new[] { animate }), "and on an Animate clip, which names its target too");
            Assert.AreEqual(ActionValidity.NotApplicable, action.Validate(new[] { signal }), "but not on a Signal clip, which has no target");
            CollectionAssert.Contains(TlUiTargets.NamesToOffer(timelinesObject), "hello");

            Assert.IsTrue(TlUiTargets.Assign(new[] { hide }, timelinesObject, "title"));
            CollectionAssert.AreEqual(new[] { "hello", "title" }, timelinesObject.TargetNames, "a new name is added to the timelines object");
            Assert.AreEqual(1, ((Tl_Ui_HideClip_TlData)((TlClip)hide.asset).Data).Target.Id, "the clip stores the name's position");
            Assert.AreEqual("Hide title", hide.displayName, "the clip shows its target on the timeline");
            Assert.AreEqual("title", TlUiTargets.TargetNameOf(hide, timelinesObject));

            Assert.IsTrue(TlUiTargets.Assign(new[] { hide }, timelinesObject, "hello"));
            Assert.AreEqual(0, ((Tl_Ui_HideClip_TlData)((TlClip)hide.asset).Data).Target.Id, "an existing name keeps its position");
            Assert.AreEqual("Hide hello", hide.displayName);
            Assert.AreEqual(2, timelinesObject.TargetNames.Count);

            var animateData = (Tl_Ui_AnimateClip_TlData)((TlClip)animate.asset).Data;
            animateData.Property = UiProperty.MoveY;
            Assert.IsTrue(TlUiTargets.Assign(new[] { animate }, timelinesObject, "title"));
            Assert.AreEqual(1, animateData.Target.Id);
            Assert.AreEqual("Move title Y", animate.displayName, "an Animate clip is named by what it moves and where");
            var nameBefore = animate.displayName;
            animateData.Property = UiProperty.Opacity;
            TlUiTargets.RenameIfNamedByTlUi(animate, nameBefore, timelinesObject);
            Assert.AreEqual("Fade title", animate.displayName, "changing the property renames a clip Tl UI named");
            animate.displayName = "Title arrives";
            animateData.Property = UiProperty.Scale;
            TlUiTargets.RenameIfNamedByTlUi(animate, "Fade title", timelinesObject);
            Assert.AreEqual("Title arrives", animate.displayName, "a name the designer typed stays");
            Object.DestroyImmediate(timeline);
        }

        [Test]
        public void ACommandOrListPicksItsElementByNameAndANewNameTakesAFreeId()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var timelinesObject = new GameObject("Screen Timelines").AddComponent<TlUiTimelines>();
            timelinesObject.TargetNames.Add("hello");
            Assert.AreEqual(0, TlUiTargets.IdForName(timelinesObject, "hello"), "a name already in Target Names keeps its Id");
            Assert.AreEqual(1, TlUiTargets.IdForName(timelinesObject, "play"), "an element name not used yet is added at the first free Id");
            CollectionAssert.AreEqual(new[] { "hello", "play" }, timelinesObject.TargetNames);
            Assert.AreEqual(timelinesObject, TlUiTargets.TimelinesObjectInOpenScenes(), "the picker finds the Tl UI Timelines object in the open scenes");
            Assert.AreEqual("play", TlUiTargets.LabelOfId(null, timelinesObject, 1), "and shows the name for an Id");
            Assert.IsNull(TlUiTargets.LabelOfId(null, timelinesObject, 7));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [Test]
        public void APickedSlotIsWrittenThroughAFreshSerializedObjectSoAMenuCallbackSticks()
        {
            var timeline = TlTimelines.CreateAsset();
            var clip = AddFromThePlusMenu(timeline, MenuTrack("UI/Add Class")).CreateClip<TlClip>();
            var clipAsset = (TlClip)clip.asset;
            var slotSeenByTheInspector = new SerializedObject(clipAsset).FindProperty("Data.Class.Slot");
            Assert.IsNotNull(slotSeenByTheInspector, "Tl's clip Inspector reaches the Class field's slot under Data");
            var writeSlot = TlUiPanelLists.SlotWriterFor(slotSeenByTheInspector);
            writeSlot(3);
            Assert.AreEqual(3, ((Tl_Ui_AddClassClip_TlData)clipAsset.Data).Class.Slot, "the picked class slot reaches the clip even though the menu answers after the Inspector drew");
            Object.DestroyImmediate(timeline);
        }

        [Test]
        public void ANewNameSkipsEveryIdTheWorldAlreadyUsesByNumber()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(FlowFolder))
                AssetDatabase.CreateFolder("Assets", "Tl UI Designer Flow Test");
            var screenPath = FlowFolder + "/Numbered.uxml";
            System.IO.File.WriteAllText(screenPath, "<ui:UXML xmlns:ui=\"UnityEngine.UIElements\" xmlns:tl=\"TlUi\"><ui:Label name=\"title\"><tl:TlTarget id=\"1\" /></ui:Label><ui:Label name=\"coins\" /><ui:Label name=\"lives\" /></ui:UXML>");
            AssetDatabase.ImportAsset(screenPath, ImportAssetOptions.ForceSynchronousImport);
            try
            {
                var screen = new GameObject("Screen");
                var panelRenderer = screen.AddComponent<PanelRenderer>();
                panelRenderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(screenPath);
                var panel = screen.AddComponent<TlUiPanel>();
                panel.Panel = panelRenderer;
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#title" });
                panel.Commands.Add(new UiCommand { TargetId = 2, On = UiCommandEvent.Click });
                panel.Lists.Add(new UiListBinding { TargetId = 5 });
                panel.Commands.Add(new UiCommand { TargetId = 6, On = UiCommandEvent.HotkeyOnly });

                var timeline = TlTimelines.CreateAsset();
                var numbered = AddFromThePlusMenu(timeline, MenuTrack("UI/Show")).CreateClip<TlClip>();
                ((Tl_Ui_ShowClip_TlData)((TlClip)numbered.asset).Data).Target = new UiTargetRef { Id = 3 };
                var hideCoins = AddFromThePlusMenu(timeline, MenuTrack("UI/Hide")).CreateClip<TlClip>();
                var hideLives = AddFromThePlusMenu(timeline, MenuTrack("UI/Hide")).CreateClip<TlClip>();
                var timelinesObject = new GameObject("Screen Timelines").AddComponent<TlUiTimelines>();
                timelinesObject.GetComponent<PlayableDirector>().playableAsset = timeline;

                Assert.AreEqual(0b101111UL, TlUiTargets.IdsUsedByNumber(timelinesObject, new[] { hideCoins }), "Ids 0 to 3 and 5 are used: a Targets row, a TlTarget in the UXML, a Commands row, a numbered clip and a Lists row; a hotkey-only command targets nothing");
                Assert.IsTrue(TlUiTargets.Assign(new[] { hideCoins }, timelinesObject, "coins"));
                Assert.AreEqual(4, ((Tl_Ui_HideClip_TlData)((TlClip)hideCoins.asset).Data).Target.Id, "the first new name takes the first Id nothing uses");
                CollectionAssert.AreEqual(new[] { "", "", "", "", "coins" }, timelinesObject.TargetNames, "the positions in use stay empty, so no name drives them");
                Assert.IsTrue(TlUiTargets.Assign(new[] { hideLives }, timelinesObject, "lives"));
                Assert.AreEqual(6, ((Tl_Ui_HideClip_TlData)((TlClip)hideLives.asset).Data).Target.Id, "the next new name skips the Lists row at 5 and takes 6");
                Assert.IsTrue(TlUiTargets.Assign(new[] { hideLives }, timelinesObject, "coins"));
                Assert.AreEqual(4, ((Tl_Ui_HideClip_TlData)((TlClip)hideLives.asset).Data).Target.Id, "an existing name keeps its Id");
                Assert.AreEqual(3, ((Tl_Ui_ShowClip_TlData)((TlClip)numbered.asset).Data).Target.Id, "naming other clips leaves a numbered clip alone");
                Object.DestroyImmediate(timeline);
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                AssetDatabase.DeleteAsset(FlowFolder);
            }
        }

        [UnityTest]
        public IEnumerator ScrubbingTheTimelineHidesTheLabelWhileThePlayheadIsOnTheClipAndRestoresItAfter()
        {
            var created = ScreenWithAHideClip(0.5, 1.0);
            var director = TlUiScreenMenu.OpenTimelinesObject(created.Timelines);
            Assert.IsNotNull(director, "the Screen Timelines SubScene opens for editing and holds the director");
            var panel = created.Screen.GetComponent<TlUiPanel>();
            AnimationMode.StartAnimationMode();
            try
            {
                director.time = 1.0;
                director.Evaluate();
                var previewDeadline = Time.realtimeSinceStartup + 20f;
                while ((panel.Root == null || panel.Root.Q<Label>("hello") == null || panel.Root.Q<Label>("hello").resolvedStyle.display != DisplayStyle.None) && Time.realtimeSinceStartup < previewDeadline)
                    yield return null;
                Assert.IsTrue(panel.IsPreviewing, "scrubbing a Tl UI timeline previews every Tl UI Panel in the open scenes");
                var hello = panel.Root.Q<Label>("hello");
                Assert.AreEqual(DisplayStyle.None, hello.resolvedStyle.display, "at 1.0 s the playhead is on the Hide clip, so Hello is hidden in Edit mode");

                director.time = 0.2;
                director.Evaluate();
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, hello.resolvedStyle.display, "at 0.2 s, before the clip, Hello shows");

                director.time = 1.4;
                director.Evaluate();
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.None, hello.resolvedStyle.display, "scrubbing back onto the clip hides it again");

                director.time = 1.8;
                director.Evaluate();
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, hello.resolvedStyle.display, "after the clip, Hello shows");

                director.time = created.Timeline.duration;
                director.Evaluate();
                yield return null;
                yield return null;
                Assert.AreEqual(DisplayStyle.Flex, hello.resolvedStyle.display, "with the playhead exactly at the end, where the Hide clip ends too, Hello shows: the state after the last tick");

                director.time = 0.3;
                director.Evaluate();
                yield return null;
                yield return null;
                Assert.That(hello.resolvedStyle.opacity, Is.InRange(0.05f, 0.95f), "the starter's Fade hello clip previews part way");
                Assert.That(hello.resolvedStyle.translate.y, Is.InRange(1f, 59f), "and so does Move hello Y");

                director.time = 1.0;
                director.Evaluate();
                yield return null;
                yield return null;
                AnimationMode.StopAnimationMode();
                var stopDeadline = Time.realtimeSinceStartup + 5f;
                while (panel.IsPreviewing && Time.realtimeSinceStartup < stopDeadline)
                    yield return null;
                yield return null;
                Assert.IsFalse(panel.IsPreviewing, "leaving Timeline preview stops the UI preview");
                Assert.AreEqual(0, TlUiScrubPreview.PreviewingPanels);
                Assert.AreEqual(DisplayStyle.Flex, hello.resolvedStyle.display, "and Hello is back to what the UXML says");
            }
            finally
            {
                if (AnimationMode.InAnimationMode())
                    AnimationMode.StopAnimationMode();
                TlUiScrubPreview.StopAll();
            }
            ForgetTheFlow();
        }

        [UnityTest]
        public IEnumerator ADesignerAddsAScreenAndAHideClipAndTheLabelNamedHelloHidesWhilePlaying()
        {
            var created = ScreenWithAHideClip(0.5, 1.0);
            StringAssert.DoesNotContain("TlTarget", System.IO.File.ReadAllText(FlowFolder + "/Screen.uxml"), "the starter screen marks nothing with an Id");
            Assert.IsNotNull(created.Timelines, "the Screen Timelines SubScene exists");
            var director = TlUiScreenMenu.OpenTimelinesObject(created.Timelines);
            director.playOnAwake = false;
            Assert.IsTrue(EditorSceneManager.SaveScene(created.Timelines.EditingScene));
            EditorSceneManager.CloseScene(created.Timelines.EditingScene, true);
            var other = TlUiScreenMenu.Create(FlowFolder);
            other.Screen.name = "Other Screen";
            var otherHost = TlUiScreenMenu.OpenTimelinesObject(other.Timelines).GetComponent<TlUiTimelines>();
            otherHost.TargetNames.Add("other-target");
            Assert.IsTrue(EditorSceneManager.SaveScene(other.Timelines.EditingScene));
            EditorSceneManager.CloseScene(other.Timelines.EditingScene, true);
            Assert.IsTrue(EditorSceneManager.SaveScene(created.Screen.scene));
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            yield return new EnterPlayMode();
            var loadDeadline = Time.realtimeSinceStartup + 60f;
            var load = EditorSceneManager.LoadSceneAsyncInPlayMode(FlowScene, new LoadSceneParameters(LoadSceneMode.Additive));
            while (!load.isDone && Time.realtimeSinceStartup < loadDeadline)
                yield return null;
            Assert.IsTrue(load.isDone, "the saved two-screen scene finished loading");

            var panels = Object.FindObjectsByType<TlUiPanel>(FindObjectsInactive.Exclude);
            var panel = panels.Single(candidate => candidate.gameObject.name == "Screen");
            var otherPanel = panels.Single(candidate => candidate.gameObject.name == "Other Screen");
            var entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using (var timelinesQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<UiTimelineSlot>()))
            {
                while ((panel.Root?.Q<Label>("hello") == null || otherPanel.Root?.Q<Label>("hello") == null
                    || timelinesQuery.CalculateEntityCount() < 2 || panel.TargetNames.Count == 0 || otherPanel.TargetNames.Count == 0)
                    && Time.realtimeSinceStartup < loadDeadline)
                    yield return null;
                Assert.AreEqual(2, timelinesQuery.CalculateEntityCount(), "both screens have a live ECS host");
                Assert.IsNotNull(otherPanel.Root?.Q<Label>("hello"), "the second screen has the Hello label");
            }
            var hello = panel.Root?.Q<Label>("hello");
            Assert.IsNotNull(hello, "the starter screen has the Hello label");
            CollectionAssert.AreEqual(new[] { "hello" }, panel.TargetNames, "the panel reads the target names Tl UI Timelines baked into ECS");
            CollectionAssert.AreEqual(new[] { "hello", "other-target" }, otherPanel.TargetNames);

            panel.RequestTimeline(UiTimelineVerb.Play, 0);
            var hiddenDeadline = Time.realtimeSinceStartup + 10f;
            while (hello.resolvedStyle.display != DisplayStyle.None && Time.realtimeSinceStartup < hiddenDeadline)
                yield return null;
            Assert.AreEqual(DisplayStyle.None, hello.resolvedStyle.display, "the Hide clip hides the element named hello, the name at Id 0, the clip's default");
            Assert.AreEqual(DisplayStyle.Flex, otherPanel.Root.Q<Label>("hello").resolvedStyle.display, "the other screen keeps its Hello label visible");
            var shownDeadline = Time.realtimeSinceStartup + 5f;
            while (hello.resolvedStyle.display == DisplayStyle.None && Time.realtimeSinceStartup < shownDeadline)
                yield return null;
            Assert.AreEqual(DisplayStyle.Flex, hello.resolvedStyle.display, "the label comes back when the clip ends");

            yield return new ExitPlayMode();
            ForgetTheFlow();
        }
    }
}
