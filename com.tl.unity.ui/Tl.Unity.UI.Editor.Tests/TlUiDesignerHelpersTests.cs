using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using Tl.Unity.Editor;
using TlUi;
using TlUi.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;

namespace TlUiPackage.EditorTests
{
    public class TlUiDesignerHelpersTests
    {
        const string HelpersFolder = "Assets/Tl UI Designer Helpers Test";

        static TlUiScreenMenu.Created ANewScreen()
        {
            var screenScene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (!AssetDatabase.IsValidFolder(HelpersFolder))
                AssetDatabase.CreateFolder("Assets", "Tl UI Designer Helpers Test");
            EditorSceneManager.SaveScene(screenScene, HelpersFolder + "/Helpers.unity");
            var created = TlUiScreenMenu.Create(HelpersFolder);
            EditorSceneManager.SaveScene(screenScene);
            TlUiScreens.ForgetWhatWasFound();
            return created;
        }

        static TimelineAsset CreateShowTimeline(string assetPath)
        {
            var timeline = TlTimelines.CreateAsset();
            AssetDatabase.CreateAsset(timeline, assetPath);
            var track = timeline.CreateTrack<TlTrack>(null, "Show");
            track.Template = new Tl_Ui_ShowClip_TlData();
            var clip = track.CreateClip<TlClip>();
            clip.start = 0.0;
            clip.duration = 0.5;
            EditorUtility.SetDirty(clip.asset);
            EditorUtility.SetDirty(track);
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssetIfDirty(timeline);
            return timeline;
        }

        static TimelineAsset CreateOrdinaryTimeline(string assetPath)
        {
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            AssetDatabase.CreateAsset(timeline, assetPath);
            timeline.CreateTrack<ActivationTrack>(null, "Activation");
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssetIfDirty(timeline);
            return timeline;
        }

        [TearDown]
        public void ForgetTheScreen()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(HelpersFolder);
            TlUiScreens.ForgetWhatWasFound();
        }

        [Test]
        public void TheTimelineButtonOpensTheClosedScreenTimelinesAndANewTimelineBecomesTheNextSlot()
        {
            var created = ANewScreen();
            Assert.IsFalse(created.Timelines.EditingScene.isLoaded, "a new screen's Screen Timelines starts closed");
            CollectionAssert.AreEqual(new[] { created.Timelines }, TlUiScreens.ClosedScreenTimelines(), "the closed SubScene is known to hold a Tl UI Timelines");
            Assert.AreEqual(created.Timelines, TlUiScreens.ClosedSubSceneThatPlays(created.Timeline), "and to play the screen's timeline");
            Assert.IsNull(TlUiTargets.TimelinesObjectInOpenScenes());

            var director = TlUiScreens.ShowInTheTimelineWindow(created.Timeline);
            Assert.IsNotNull(director, "the Timeline button finds the director");
            Assert.IsTrue(created.Timelines.EditingScene.isLoaded, "after opening Screen Timelines for editing by itself");
            var timelinesObject = director.GetComponent<TlUiTimelines>();
            Assert.AreEqual(timelinesObject, TlUiScreens.TimelinesObjectFor(created.Timeline), "element names are found for the screen's timeline with nothing selected");
            CollectionAssert.AreEqual(new[] { created.Timeline }, TlUiScreens.Slots(timelinesObject));

            var slot = TlUiScreens.AddTimeline(timelinesObject, "play clicked");
            Assert.AreEqual(1, slot, "New timeline… makes slot 1");
            var playClicked = TlUiScreens.Slots(timelinesObject)[1];
            Assert.AreEqual(HelpersFolder + "/play clicked.playable", AssetDatabase.GetAssetPath(playClicked), "next to the screen's timeline, named as typed");
            var alsoPlays = director.GetComponent<TlAlsoPlays>();
            CollectionAssert.AreEqual(new[] { playClicked }, alsoPlays.Timelines, "listed in Also Plays, which the baker numbers from slot 1");
            CollectionAssert.IsEmpty(alsoPlays.PlayOnAwake, "and not started by itself");
            Assert.IsTrue(created.Timelines.EditingScene.isDirty, "the new assignment waits for the designer to save Screen Timelines");
            Assert.AreEqual(timelinesObject, TlUiScreens.TimelinesObjectFor(playClicked), "a clip on the new timeline gets element names too");
            Assert.AreEqual(1, TlUiScreens.AddExistingTimeline(timelinesObject, playClicked), "adding it again keeps its slot");
            Assert.AreEqual("Screen Timeline (the main timeline)", TlUiTimelineSlotDrawer.LabelOfSlot(TlUiScreens.Slots(timelinesObject), 0));
            Assert.AreEqual("play clicked", TlUiTimelineSlotDrawer.LabelOfSlot(TlUiScreens.Slots(timelinesObject), 1));
            Assert.IsNull(TlUiTimelineSlotDrawer.LabelOfSlot(TlUiScreens.Slots(timelinesObject), 2));

            var mainTimeline = director.playableAsset;
            Assert.IsTrue(EditorSceneManager.SaveScene(created.Timelines.EditingScene));
            EditorSceneManager.CloseScene(created.Timelines.EditingScene, true);
            TlUiScreens.ForgetWhatWasFound();
            Assert.AreEqual(created.Timelines, TlUiScreens.ClosedSubSceneThatPlays(playClicked), "double-clicking the new timeline later finds its closed Screen Timelines");
            Assert.AreEqual(mainTimeline, TlUiScreens.ShowInTheTimelineWindow(playClicked).playableAsset, "and opens it again");
        }

        [Test]
        public void ScreenTimelineAssignmentsBelongToEachScreen()
        {
            var first = ANewScreen();
            var second = TlUiScreenMenu.Create(HelpersFolder);
            var firstPanel = first.Screen.GetComponent<TlUiPanel>();
            var secondPanel = second.Screen.GetComponent<TlUiPanel>();
            Assert.AreEqual(first.Timelines, firstPanel.ScreenTimelines);
            Assert.AreEqual(second.Timelines, secondPanel.ScreenTimelines);

            var firstHost = TlUiScreenMenu.OpenTimelinesObject(first.Timelines).GetComponent<TlUiTimelines>();
            var secondHost = TlUiScreenMenu.OpenTimelinesObject(second.Timelines).GetComponent<TlUiTimelines>();
            Assert.AreEqual(firstHost, TlUiScreens.TimelinesObjectFor(first.Timeline));
            Assert.AreEqual(secondHost, TlUiScreens.TimelinesObjectFor(second.Timeline));
            Assert.IsNull(TlUiScreens.FindOrOpenTimelinesObject(), "an unassigned screen has two possible hosts");
        }

        [Test]
        public void SceneJsonKeepsTheScreensNumberedNamesAndPanelBindings()
        {
            var screen = ANewScreen();
            var host = TlUiScreenMenu.OpenTimelinesObject(screen.Timelines).GetComponent<TlUiTimelines>();
            host.TargetNames.Add("play");
            var panel = screen.Screen.GetComponent<TlUiPanel>();
            panel.Commands.Add(new UiCommand { TargetId = 1, On = UiCommandEvent.Click, Do = UiCommandAction.RestartTimeline });
            panel.Targets.Add(new UiTarget { Id = 1, Selector = "#play" });
            panel.TextSlots.Add("Play now");
            panel.ClassSlots.Add("ready");
            var directory = Path.Combine(Path.GetTempPath(), "tl-ui-json-" + System.Guid.NewGuid().ToString("N"));
            var selection = Selection.objects;
            try
            {
                Selection.objects = new Object[] { host.gameObject, screen.Screen };
                Assert.IsTrue(Tl.Unity.Editor.TlExport.CanExport);
                Tl.Unity.Editor.TlExport.Write(directory);
                var sidecar = Path.Combine(directory, "export.ui.json");
                using var document = JsonDocument.Parse(File.ReadAllBytes(sidecar));
                var row = document.RootElement.GetProperty("screens")[0];
                Assert.AreEqual(screen.Timeline.name, row.GetProperty("slots")[0].GetString());
                Assert.AreEqual("play", row.GetProperty("targets")[1].GetString());
                var view = row.GetProperty("panels")[0];
                Assert.AreEqual("ready", view.GetProperty("classes")[0].GetString());
                Assert.AreEqual("Play now", view.GetProperty("texts")[0].GetString());
                Assert.AreEqual("#play", view.GetProperty("targets")[0].GetProperty("selector").GetString());
                Assert.AreEqual("RestartTimeline", view.GetProperty("commands")[0].GetProperty("action").GetString());
                Assert.AreEqual(0, view.GetProperty("commands")[0].GetProperty("slot").GetInt32());
                Assert.IsTrue(File.Exists(Path.Combine(directory, screen.Timeline.name + ".json")));
                var before = Directory.GetFileSystemEntries(directory)
                    .OrderBy(path => path, System.StringComparer.Ordinal)
                    .ToDictionary(path => path, File.ReadAllBytes, System.StringComparer.Ordinal);
                panel.Commands[0].TimelineSlot = 9;
                Assert.Throws<System.InvalidOperationException>(() => Tl.Unity.Editor.TlSceneExport.Export(new[] { host.gameObject, screen.Screen }, directory));
                Assert.AreEqual(document.RootElement.GetRawText(), File.ReadAllText(sidecar));

                var plain = new GameObject("Plain Director");
                var plainDirector = plain.AddComponent<PlayableDirector>();
                var plainTimeline = CreateShowTimeline(HelpersFolder + "/Plain.playable");
                plainDirector.playableAsset = plainTimeline;
                plainDirector.playOnAwake = true;
                var stale = Assert.Throws<System.InvalidOperationException>(() => Tl.Unity.Editor.TlSceneExport.Export(new[] { plain }, directory));
                StringAssert.Contains("export.ui.json", stale.Message);
                StringAssert.Contains("fresh folder", stale.Message);
                CollectionAssert.AreEqual(before.Keys, Directory.GetFileSystemEntries(directory).OrderBy(path => path, System.StringComparer.Ordinal));
                foreach (var entry in before)
                    CollectionAssert.AreEqual(entry.Value, File.ReadAllBytes(entry.Key));

                var fresh = Path.Combine(directory, "fresh");
                Assert.IsTrue(File.Exists(Tl.Unity.Editor.TlSceneExport.Export(new[] { plain }, fresh)));
                Assert.IsTrue(File.Exists(Path.Combine(fresh, plainTimeline.name + ".json")));
                Assert.IsFalse(File.Exists(Path.Combine(fresh, "export.ui.json")));
            }
            finally
            {
                Selection.objects = selection;
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void SceneJsonRejectsUnexportedSlotEvenWhenAnotherExportedTimelineSharesItsName()
        {
            var first = ANewScreen();
            var second = TlUiScreenMenu.Create(HelpersFolder);
            var firstHost = TlUiScreenMenu.OpenTimelinesObject(first.Timelines).GetComponent<TlUiTimelines>();
            var secondHost = TlUiScreenMenu.OpenTimelinesObject(second.Timelines).GetComponent<TlUiTimelines>();
            firstHost.gameObject.name = "First Screen";
            secondHost.gameObject.name = "Second Screen";
            first.Screen.name = "First Panel";
            second.Screen.name = "Second Panel";
            AssetDatabase.CreateFolder(HelpersFolder, "Ordinary");
            AssetDatabase.CreateFolder(HelpersFolder, "Exported");
            var ordinaryJump = CreateOrdinaryTimeline(HelpersFolder + "/Ordinary/Jump.playable");
            var exportedJump = CreateShowTimeline(HelpersFolder + "/Exported/Jump.playable");
            Assert.AreEqual("Jump", ordinaryJump.name);
            Assert.AreEqual("Jump", exportedJump.name);
            Assert.AreNotSame(ordinaryJump, exportedJump);
            Assert.AreEqual(1, TlUiScreens.AddExistingTimeline(firstHost, ordinaryJump));
            Assert.AreEqual(1, TlUiScreens.AddExistingTimeline(secondHost, exportedJump));
            first.Screen.GetComponent<TlUiPanel>().Commands.Add(new UiCommand
            {
                TargetId = 0,
                On = UiCommandEvent.Click,
                Do = UiCommandAction.RestartTimeline,
                TimelineSlot = 1
            });
            var roots = new[] { firstHost.gameObject, first.Screen, secondHost.gameObject, second.Screen };
            var names = new[] { first.Timeline.name, second.Timeline.name, exportedJump.name };
            var bindingError = Assert.Throws<System.InvalidOperationException>(() => TlUiScreens.ScreenJson(roots, names));
            StringAssert.Contains("First Screen", bindingError.Message);
            StringAssert.Contains("Jump", bindingError.Message);
            StringAssert.Contains("outside the exported Tl project", bindingError.Message);

            Assert.IsEmpty(AssetDatabase.RenameAsset(AssetDatabase.GetAssetPath(exportedJump), "Exported Jump"));
            Assert.AreEqual("Exported Jump", exportedJump.name);
            var directory = Path.Combine(Path.GetTempPath(), "tl-ui-same-name-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var error = Assert.Throws<System.InvalidOperationException>(() =>
                    TlSceneExport.Export(roots, directory));
                StringAssert.Contains("First Screen", error.Message);
                StringAssert.Contains("Jump", error.Message);
                StringAssert.Contains("outside the exported Tl project", error.Message);
                Assert.IsFalse(Directory.Exists(directory));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void SceneJsonAllowsTwoScreensToShareOneExportedTimelineAsset()
        {
            var first = ANewScreen();
            var second = TlUiScreenMenu.Create(HelpersFolder);
            var firstHost = TlUiScreenMenu.OpenTimelinesObject(first.Timelines).GetComponent<TlUiTimelines>();
            var secondHost = TlUiScreenMenu.OpenTimelinesObject(second.Timelines).GetComponent<TlUiTimelines>();
            firstHost.gameObject.name = "First Screen";
            secondHost.gameObject.name = "Second Screen";
            first.Screen.name = "First Panel";
            second.Screen.name = "Second Panel";
            var sharedJump = CreateShowTimeline(HelpersFolder + "/Jump.playable");
            Assert.AreEqual(1, TlUiScreens.AddExistingTimeline(firstHost, sharedJump));
            Assert.AreEqual(1, TlUiScreens.AddExistingTimeline(secondHost, sharedJump));
            first.Screen.GetComponent<TlUiPanel>().Commands.Add(new UiCommand
            {
                TargetId = 0,
                On = UiCommandEvent.Click,
                Do = UiCommandAction.RestartTimeline,
                TimelineSlot = 1
            });
            second.Screen.GetComponent<TlUiPanel>().Commands.Add(new UiCommand
            {
                TargetId = 0,
                On = UiCommandEvent.Click,
                Do = UiCommandAction.RestartTimeline,
                TimelineAsset = sharedJump,
                HasTimelineAsset = true
            });
            var directory = Path.Combine(Path.GetTempPath(), "tl-ui-shared-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                TlSceneExport.Export(new[] { firstHost.gameObject, first.Screen, secondHost.gameObject, second.Screen }, directory);
                var sidecar = Path.Combine(directory, "export.ui.json");
                Assert.IsTrue(File.Exists(Path.Combine(directory, "export.scene.json")));
                Assert.IsTrue(File.Exists(sidecar));
                Assert.IsTrue(File.Exists(Path.Combine(directory, "Jump.json")));
                Assert.IsTrue(File.Exists(Path.Combine(directory, first.Timeline.name + ".json")));
                Assert.IsTrue(File.Exists(Path.Combine(directory, second.Timeline.name + ".json")));
                using var document = JsonDocument.Parse(File.ReadAllBytes(sidecar));
                var screens = document.RootElement.GetProperty("screens").EnumerateArray().ToArray();
                Assert.AreEqual(2, screens.Length);
                Assert.AreEqual("First Screen", screens[0].GetProperty("name").GetString());
                Assert.AreEqual("Jump", screens[0].GetProperty("slots")[1].GetString());
                Assert.AreEqual(1, screens[0].GetProperty("panels")[0].GetProperty("commands")[0].GetProperty("slot").GetInt32());
                Assert.AreEqual("Second Screen", screens[1].GetProperty("name").GetString());
                Assert.AreEqual("Jump", screens[1].GetProperty("slots")[1].GetString());
                Assert.AreEqual(1, screens[1].GetProperty("panels")[0].GetProperty("commands")[0].GetProperty("slot").GetInt32());
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Test]
        public void SceneJsonPreservesNullSlotsAndRejectsCommandsTargetingThem()
        {
            var screen = ANewScreen();
            var host = TlUiScreenMenu.OpenTimelinesObject(screen.Timelines).GetComponent<TlUiTimelines>();
            var panel = screen.Screen.GetComponent<TlUiPanel>();
            var afterGap = CreateShowTimeline(HelpersFolder + "/AfterGap.playable");
            var alsoPlays = TlInspectorModel.AlsoPlays(host.GetComponent<PlayableDirector>(), true);
            alsoPlays.Timelines.Add(null);
            alsoPlays.Timelines.Add(afterGap);
            panel.Commands.Add(new UiCommand
            {
                TargetId = 0,
                On = UiCommandEvent.Click,
                Do = UiCommandAction.RestartTimeline,
                TimelineSlot = 2
            });
            var directory = Path.Combine(Path.GetTempPath(), "tl-ui-null-slot-" + System.Guid.NewGuid().ToString("N"));
            var rejectedDirectory = Path.Combine(Path.GetTempPath(), "tl-ui-null-slot-rejected-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                TlSceneExport.Export(new[] { host.gameObject, screen.Screen }, directory);
                var sidecar = Path.Combine(directory, "export.ui.json");
                Assert.IsTrue(File.Exists(Path.Combine(directory, afterGap.name + ".json")));
                using var document = JsonDocument.Parse(File.ReadAllBytes(sidecar));
                var row = document.RootElement.GetProperty("screens")[0];
                var slots = row.GetProperty("slots");
                Assert.AreEqual(3, slots.GetArrayLength());
                Assert.AreEqual(screen.Timeline.name, slots[0].GetString());
                Assert.AreEqual(JsonValueKind.Null, slots[1].ValueKind);
                Assert.AreEqual(afterGap.name, slots[2].GetString());
                Assert.AreEqual(2, row.GetProperty("panels")[0].GetProperty("commands")[0].GetProperty("slot").GetInt32());

                panel.Commands[0].TimelineSlot = 1;
                Assert.Throws<System.InvalidOperationException>(() =>
                    TlSceneExport.Export(new[] { host.gameObject, screen.Screen }, rejectedDirectory));
                Assert.IsFalse(Directory.Exists(rejectedDirectory));

                panel.Commands[0].TimelineAsset = null;
                panel.Commands[0].HasTimelineAsset = true;
                Assert.Throws<System.InvalidOperationException>(() =>
                    TlSceneExport.Export(new[] { host.gameObject, screen.Screen }, rejectedDirectory));
                Assert.IsFalse(Directory.Exists(rejectedDirectory));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
                if (Directory.Exists(rejectedDirectory))
                    Directory.Delete(rejectedDirectory, true);
            }
        }

        [Test]
        public void ATargetNameCanUseAtMostSixtyOneUtf8Bytes()
        {
            var created = ANewScreen();
            var host = TlUiScreenMenu.OpenTimelinesObject(created.Timelines).GetComponent<TlUiTimelines>();
            var sixtyOneBytes = new string('é', 30) + "a";
            Assert.AreEqual(1, TlUiTargets.IdForName(host, sixtyOneBytes));
            LogAssert.Expect(LogType.Warning, "This element name is too long for a Tl UI target. Shorten its Name in UI Builder to 61 UTF-8 bytes or fewer.");
            Assert.AreEqual(-1, TlUiTargets.IdForName(host, new string('é', 31)));
            CollectionAssert.AreEqual(new[] { "hello", sixtyOneBytes }, host.TargetNames);
        }

        [Test]
        public void ATimelineSlotForACommandSuggestsANameFromTheElementAndTheEvent()
        {
            var created = ANewScreen();
            var timelinesObject = TlUiScreens.FindOrOpenTimelinesObject();
            Assert.IsNotNull(timelinesObject, "the slot picker opens Screen Timelines when it is closed");
            var panel = created.Screen.GetComponent<TlUiPanel>();
            panel.Commands.Add(new UiCommand { TargetId = TlUiTargets.IdForName(timelinesObject, "play"), On = UiCommandEvent.Click, Do = UiCommandAction.RestartTimeline });
            panel.Signals.Add(new UiSignalReaction { Code = 3 });
            var serializedPanel = new SerializedObject(panel);
            Assert.AreEqual("play clicked", TlUiTimelineSlotDrawer.SuggestedNameFor(serializedPanel.FindProperty("Commands.Array.data[0].TimelineSlot"), timelinesObject));
            Assert.AreEqual("Signal 3", TlUiTimelineSlotDrawer.SuggestedNameFor(serializedPanel.FindProperty("Signals.Array.data[0].TimelineSlot"), timelinesObject));
            Assert.IsTrue(TlUiTimelineSlotDrawer.UsesATimeline(serializedPanel.FindProperty("Commands.Array.data[0].TimelineSlot")), "a Restart Timeline row picks a timeline");
            Assert.IsFalse(TlUiTimelineSlotDrawer.UsesATimeline(serializedPanel.FindProperty("Signals.Array.data[0].TimelineSlot")), "an Invoke Event row shows its Timeline field as not used");
            Assert.IsNotNull(typeof(UiCommand).GetField(nameof(UiCommand.TimelineSlot)).GetCustomAttributes(typeof(TlUiTimelineSlotAttribute), false).FirstOrDefault(), "Commands rows pick their timeline by name");
            Assert.IsNotNull(typeof(UiSignalReaction).GetField(nameof(UiSignalReaction.TimelineSlot)).GetCustomAttributes(typeof(TlUiTimelineSlotAttribute), false).FirstOrDefault(), "and so do Signals rows");
        }

        [Test]
        public void APresetSetsWhatAnAnimateClipMovesHowAndForHowLong()
        {
            var created = ANewScreen();
            var timelinesObject = TlUiScreens.ShowInTheTimelineWindow(created.Timeline).GetComponent<TlUiTimelines>();
            var track = created.Timeline.CreateTrack<TlTrack>(null, "Animate");
            track.Template = new Tl_Ui_AnimateClip_TlData();
            var clip = track.CreateClip<TlClip>();
            var clipAsset = (TlClip)clip.asset;
            var data = (Tl_Ui_AnimateClip_TlData)clipAsset.Data;
            Assert.IsTrue(TlUiAnimatePresets.IsUntouched(data.From, data.To, data.Ease), "a new Animate clip starts at From 0, To 0, with Tl's starting Ease");
            Assert.IsTrue(TlUiAnimatePresets.RunsBackwards(data.Ease), "whose curve goes downhill, so From 0 To 1 would play 1 → 0: the Inspector turns it uphill");
            Assert.IsFalse(TlUiAnimatePresets.RunsBackwards(TlUiAnimatePresets.FastThenSlow()));
            Assert.IsTrue(TlUiTargets.Assign(new[] { clip }, timelinesObject, "hello"));
            Assert.AreEqual("Fade hello", clip.displayName);

            TlUiAnimatePresets.Apply(clipAsset, "Data.", TlUiAnimatePresets.All.First(preset => preset.Menu == "Appear/Slide in from the left"), clip, timelinesObject);
            data = (Tl_Ui_AnimateClip_TlData)clipAsset.Data;
            Assert.AreEqual(UiProperty.MoveX, data.Property, "Slide in from the left moves X");
            Assert.AreEqual(-400f, data.From);
            Assert.AreEqual(0f, data.To, "and ends where the layout put it");
            Assert.IsTrue(data.Hold, "and stays there");
            Assert.AreEqual(0f, data.Ease.Evaluate(0f), 0.001f);
            Assert.AreEqual(1f, data.Ease.Evaluate(1f), 0.001f, "Ease goes uphill, From → To");
            Assert.AreEqual(0.5, clip.duration, 1e-6, "the preset sets the clip's length");
            Assert.AreEqual("Move hello X", clip.displayName, "and the clip renames itself");

            TlUiAnimatePresets.Apply(clipAsset, "Data.", TlUiAnimatePresets.All.First(preset => preset.Menu == "Attention/Pop (grow and back)"), clip, timelinesObject);
            data = (Tl_Ui_AnimateClip_TlData)clipAsset.Data;
            Assert.AreEqual(UiProperty.Scale, data.Property);
            Assert.IsFalse(data.Hold, "a pop goes back to the designed size");
            Assert.AreEqual(1f, data.Ease.Evaluate(0.5f), 0.05f, "it peaks at To halfway");
            Assert.AreEqual(0f, data.Ease.Evaluate(1f), 0.001f, "and ends back at From");
            Assert.AreEqual("Scale hello", clip.displayName);

            TlUiAnimatePresets.SwapFromAndTo(clipAsset, "Data.");
            data = (Tl_Ui_AnimateClip_TlData)clipAsset.Data;
            Assert.AreEqual(1.2f, data.From, 1e-5f, "Swap From and To swaps them");
            Assert.AreEqual(1f, data.To, 1e-5f);

            foreach (var preset in TlUiAnimatePresets.All)
            {
                Assert.AreNotEqual(preset.From, preset.To, preset.Menu + " moves something");
                Assert.Greater(preset.Seconds, 0.0, preset.Menu + " has a length");
            }
        }
    }
}
