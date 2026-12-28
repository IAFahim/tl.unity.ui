using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using TlUi.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace TlUi.Tests
{
    public sealed class TlUiScreenBindingTests
    {
        [UnityTest]
        public IEnumerator InspectorBindingsSurviveSceneReloadAndDriveTheSavedPanel()
        {
            var folder = "Assets/UI-" + Guid.NewGuid().ToString("N");
            var previous = SceneManager.GetActiveScene();
            var replaceEmpty = string.IsNullOrEmpty(previous.path) && previous.rootCount == 0;
            var mode = replaceEmpty ? NewSceneMode.Single : NewSceneMode.Additive;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, mode);
            SceneManager.SetActiveScene(scene);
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
                asset.Data = new Tl_Ui_TextClip_TlData { Target = new UiTargetRef { Id = 1 }, Text = new UiTextRef { Slot = 0 } };
                EditorUtility.SetDirty(asset);
                EditorUtility.SetDirty(track);
                EditorUtility.SetDirty(timeline);
                var source = new GameObject("Source").AddComponent<PlayableDirector>();
                source.playOnAwake = false;
                source.playableAsset = timeline;
                var actor = new GameObject("Screen");
                var panel = actor.AddComponent<PanelRenderer>();
                panel.panelSettings = settings;
                panel.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxml);
                var screen = actor.AddComponent<TlUiScreen>();
                screen.TargetNames.AddRange(new[] { "header", "status" });
                screen.TextSlots.Add("running");
                TlUiScreenEditor.Bind(source, track, screen);
                TlUiScreenEditor.Bind(source, track, screen);
                AssetDatabase.SaveAssets();
                var path = folder + "/Screen.unity";
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, path));
                if (!replaceEmpty)
                    EditorSceneManager.CloseScene(scene, true);
                scene = EditorSceneManager.OpenScene(path, replaceEmpty ? OpenSceneMode.Single : OpenSceneMode.Additive);
                var root = scene.GetRootGameObjects().Single(item => item.name == "Source");
                var reopened = root.GetComponent<PlayableDirector>();
                var saved = (TimelineAsset)reopened.playableAsset;
                var savedTrack = saved.GetOutputTracks().OfType<TlTrack>().Single();
                var destination = scene.GetRootGameObjects().Single(item => item.name == "Screen");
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
                var host = root.GetComponent<TlDirector>();
                host.Seek(0.25);
                Assert.That(host.BindingError, Is.Null.Or.Empty);
                Assert.AreEqual("running", restored.Root.Q<Label>("status").text);
                host.Stop();
                Assert.AreEqual("idle", restored.Root.Q<Label>("status").text);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (replaceEmpty)
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                else if (scene.IsValid() && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(folder);
            }
        }
    }
}
