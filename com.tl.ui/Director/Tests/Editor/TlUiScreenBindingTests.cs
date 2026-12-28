using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.ComponentModel;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using TlUi.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Timeline;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace TlUi.Tests
{
    public sealed class TlUiScreenBindingTests
    {
        [Test]
        public void ElevenVisibleTimelineMenuEntriesCreateTheExpectedTrackAndClip()
        {
            var editor = typeof(TimelineEditor).Assembly;
            var types = editor.GetType("UnityEditor.Timeline.TypeUtility", true);
            var flags = BindingFlags.Public | BindingFlags.Static;
            var tracks = (System.Collections.Generic.IEnumerable<Type>)types.GetMethod("AllTrackTypes", flags).Invoke(null, null);
            var hidden = types.GetMethod("IsHiddenInMenu", flags, null, new[] { typeof(Type) }, null);
            var create = editor.GetType("UnityEditor.Timeline.TimelineHelpers", true).GetMethod("CreateTrack", flags, null,
                new[] { typeof(TimelineAsset), typeof(Type), typeof(TrackAsset), typeof(string) }, null);
            var visible = tracks.Where(type => !(bool)hidden.Invoke(null, new object[] { type })).ToArray();
            var expected = new (string Menu, Type Clip)[]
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
            Assert.AreEqual(11, expected.Length);
            foreach (var entry in expected)
            {
                var option = visible.SingleOrDefault(type => type.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName == entry.Menu);
                Assert.IsNotNull(option, entry.Menu + " missing from Timeline +. Let the generated menu scripts recompile before testing.");
                var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                try
                {
                    create.Invoke(null, new object[] { timeline, option, null, null });
                    var track = timeline.GetRootTracks().Single() as TlTrack;
                    Assert.IsNotNull(track, entry.Menu);
                    Assert.AreEqual(entry.Clip, track.Template.GetType());
                    var clip = track.CreateClip<TlClip>();
                    Assert.AreEqual(entry.Clip, ((TlClip)clip.asset).Data.GetType());
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(timeline);
                }
            }
        }

        [UnityTest]
        public IEnumerator InspectorBindingsSurvivePrefabReloadAndDriveTheSavedPanel()
        {
            var folder = "Assets/UI-" + Guid.NewGuid().ToString("N");
            var scene = EditorSceneManager.NewPreviewScene();
            GameObject reopenedRoot = null;
            try
            {
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
                var uxml = folder + "/Screen.uxml";
                File.WriteAllText(uxml, "<ui:UXML xmlns:ui='UnityEngine.UIElements'><ui:Label name='status' text='idle'/></ui:UXML>");
                AssetDatabase.ImportAsset(uxml, ImportAssetOptions.ForceSynchronousImport);
                var settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, folder + "/Panel.asset");
                settings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
                AssetDatabase.AddObjectToAsset(settings.themeStyleSheet, settings);
                EditorUtility.SetDirty(settings);
                var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
                AssetDatabase.CreateAsset(timeline, folder + "/Screen.playable");
                var track = timeline.CreateTrack<TlTrack>(null, "Status");
                track.Template = new Tl_Ui_TextClip_TlData();
                var clip = track.CreateClip<TlClip>();
                clip.start = 0;
                clip.duration = 1;
                var asset = (TlClip)clip.asset;
                asset.Data = new Tl_Ui_TextClip_TlData { Target = new UiTargetRef { Id = 0 }, Text = new UiTextRef { Slot = 0 } };
                EditorUtility.SetDirty(asset);
                EditorUtility.SetDirty(track);
                EditorUtility.SetDirty(timeline);
                var source = ObjectFactory.CreateGameObject(scene, HideFlags.None, "Source", typeof(PlayableDirector)).GetComponent<PlayableDirector>();
                source.playOnAwake = false;
                source.playableAsset = timeline;
                var actor = ObjectFactory.CreateGameObject(scene, HideFlags.None, "Screen");
                actor.transform.SetParent(source.transform, false);
                var panel = actor.AddComponent<PanelRenderer>();
                panel.panelSettings = settings;
                panel.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxml);
                var screen = actor.AddComponent<TlUiScreen>();
                screen.TargetNames.AddRange(new[] { "header", "status" });
                screen.TextSlots.Add("running");
                TlUiScreenEditor.Bind(source, track, screen);
                TlUiScreenEditor.Bind(source, track, screen);
                Assert.IsTrue(TlUiScreenTargetAction.Assign(source, new[] { clip }, 1));
                Assert.AreEqual(1, ((Tl_Ui_TextClip_TlData)asset.Data).Target.Id);
                AssetDatabase.SaveAssetIfDirty(settings);
                AssetDatabase.SaveAssetIfDirty(timeline);
                var path = folder + "/Screen.prefab";
                Assert.IsNotNull(PrefabUtility.SaveAsPrefabAsset(source.gameObject, path));
                EditorSceneManager.ClosePreviewScene(scene);
                reopenedRoot = PrefabUtility.LoadPrefabContents(path);
                var reopened = reopenedRoot.GetComponent<PlayableDirector>();
                var saved = (TimelineAsset)reopened.playableAsset;
                var savedTrack = saved.GetOutputTracks().OfType<TlTrack>().Single();
                var destination = reopenedRoot.transform.Find("Screen").gameObject;
                Assert.AreSame(destination, reopened.GetGenericBinding(savedTrack));
                Assert.AreEqual(1, destination.GetComponents<TlBinding>().Length);
                Assert.IsNotNull(destination.GetComponent<TlUiText>());
                var restored = destination.GetComponent<TlUiScreen>();
                Assert.AreEqual("status", restored.TargetNames[1]);
                Assert.AreEqual("running", restored.TextSlots[0]);
                var renderer = restored.GetComponent<PanelRenderer>();
                Assert.AreEqual(uxml, AssetDatabase.GetAssetPath(renderer.visualTreeAsset));
                var deadline = EditorApplication.timeSinceStartup + 5;
                while (restored.Root == null && EditorApplication.timeSinceStartup < deadline)
                    yield return null;
                Assert.IsNotNull(restored.Root);
                var host = reopenedRoot.GetComponent<TlDirector>();
                host.Seek(0.25);
                Assert.That(host.BindingError, Is.Null.Or.Empty);
                Assert.AreEqual("running", restored.Root.Q<Label>("status").text);
                host.Stop();
                Assert.AreEqual("idle", restored.Root.Q<Label>("status").text);
            }
            finally
            {
                if (reopenedRoot != null)
                    PrefabUtility.UnloadPrefabContents(reopenedRoot);
                if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.ClosePreviewScene(scene);
                AssetDatabase.DeleteAsset(folder);
            }
            yield return null;
            LogAssert.NoUnexpectedReceived();
        }
    }
}
