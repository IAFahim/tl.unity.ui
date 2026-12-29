using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace TlUi.Tests
{
    public sealed class TlUiDirectorTests
    {
        [Serializable]
        sealed class Frame
        {
            public int tick;
            public bool shown;
            public bool hidden;
            public bool invisible;
            public bool added;
            public bool removed;
            public bool enabled;
            public bool disabled;
            public bool attached;
            public float opacity;
            public int label;
            public int signal;
            public int focus;
        }

        [Serializable]
        sealed class Vector
        {
            public Frame[] frames = new Frame[120];
        }

        readonly List<Object> created = new List<Object>();
        readonly List<TlTrack> tracks = new List<TlTrack>();
        TimelineAsset timeline;
        TlDirector director;
        PlayableDirector player;

        T Keep<T>(T value) where T : Object
        {
            created.Add(value);
            return value;
        }

        [TearDown]
        public void TearDown()
        {
            if (director != null)
                director.Stop();
            for (var index = created.Count - 1; index >= 0; index--)
                if (created[index] != null)
                    Object.DestroyImmediate(created[index]);
            created.Clear();
            tracks.Clear();
        }

        TlUiScreen Screen(string name)
        {
            var actor = Keep(new GameObject(name));
            actor.SetActive(false);
            var renderer = actor.AddComponent<PanelRenderer>();
            var settings = Keep(ScriptableObject.CreateInstance<PanelSettings>());
            settings.themeStyleSheet = Keep(ScriptableObject.CreateInstance<ThemeStyleSheet>());
            renderer.panelSettings = settings;
            var screen = actor.AddComponent<TlUiScreen>();
            for (var index = 0; index < 9; index++)
                screen.TargetNames.Add("target" + index);
            screen.ClassSlots.AddRange(new[] { "", "", "", "accent" });
            screen.TextSlots.AddRange(new[] { "", "", "", "", "caption" });
            screen.TemplateSlots.Add(null);
            screen.TemplateSlots.Add(Keep(ScriptableObject.CreateInstance<VisualTreeAsset>()));
            actor.SetActive(true);
            return screen;
        }

        static Label[] Populate(TlUiScreen screen)
        {
            var nodes = new Label[9];
            for (var id = 0; id < nodes.Length; id++)
            {
                nodes[id] = new Label("original") { name = "target" + id, focusable = id == 3 };
                screen.Root.Add(nodes[id]);
            }
            var authored = new Label("authored") { name = "target2" };
            authored.AddToClassList("accent");
            screen.Root.Add(authored);
            nodes[8].SetEnabled(false);
            screen.ResolveTargets();
            return nodes;
        }

        void Track(TlClipData data, int start, int end)
        {
            var track = Keep(timeline.CreateTrack<TlTrack>(null, data.ClipType.Name));
            track.Template = data;
            var clip = track.CreateClip<TlClip>();
            clip.start = start / 60.0;
            clip.duration = (end - start) / 60.0;
            Keep((TlClip)clip.asset).Data = data;
            tracks.Add(track);
        }

        void Bind(TlUiScreen target)
        {
            foreach (var track in tracks)
                player.SetGenericBinding(track, target.gameObject);
        }

        void Build(TlUiScreen screen)
        {
            timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 2;
            Track(new Tl_Ui_ShowClip_TlData { Target = new UiTargetRef { Id = 0 } }, 0, 60);
            Track(new Tl_Ui_HideClip_TlData { Target = new UiTargetRef { Id = 0 } }, 40, 50);
            Track(new Tl_Ui_HideClip_TlData { Target = new UiTargetRef { Id = 1 }, KeepSpace = true }, 30, 90);
            Track(new Tl_Ui_AddClassClip_TlData { Target = new UiTargetRef { Id = 2 }, Class = new UiClassRef { Slot = 3 } }, 10, 20);
            Track(new Tl_Ui_RemoveClassClip_TlData { Target = new UiTargetRef { Id = 2 }, Class = new UiClassRef { Slot = 3 } }, 15, 25);
            Track(new Tl_Ui_DisableClip_TlData { Target = new UiTargetRef { Id = 4 } }, 20, 70);
            Track(new Tl_Ui_EnableClip_TlData { Target = new UiTargetRef { Id = 8 } }, 10, 20);
            Track(new Tl_Ui_EnableClip_TlData { Target = new UiTargetRef { Id = 4 } }, 50, 60);
            Track(new Tl_Ui_AttachClip_TlData { Target = new UiTargetRef { Id = 5 }, Template = new UiTemplateRef { Slot = 1 } }, 70, 80);
            Track(new Tl_Ui_SignalClip_TlData { Code = 7 }, 45, 46);
            Track(new Tl_Ui_FocusClip_TlData { Target = new UiTargetRef { Id = 3 } }, 50, 51);
            Track(new Tl_Ui_AnimateClip_TlData
            {
                Target = new UiTargetRef { Id = 6 },
                Property = UiProperty.Opacity,
                From = 0,
                To = 1,
                Ease = AnimationCurve.Linear(0, 0, 1, 1),
                Hold = true
            }, 0, 60);
            Track(new Tl_Ui_TextClip_TlData
            {
                Target = new UiTargetRef { Id = 5 },
                Text = new UiTextRef { Slot = 4 }
            }, 60, 90);
            var root = Keep(new GameObject("Source"));
            player = root.AddComponent<PlayableDirector>();
            player.playOnAwake = false;
            player.timeUpdateMode = DirectorUpdateMode.Manual;
            player.playableAsset = timeline;
            director = root.AddComponent<TlDirector>();
            Install(screen);
            Bind(screen);
        }

        static void Install(TlUiScreen screen)
        {
            screen.gameObject.AddComponent<TlUiAddClass>();
            screen.gameObject.AddComponent<TlUiAnimate>();
            screen.gameObject.AddComponent<TlUiAttach>();
            screen.gameObject.AddComponent<TlUiDisable>();
            screen.gameObject.AddComponent<TlUiEnable>();
            screen.gameObject.AddComponent<TlUiFocus>();
            screen.gameObject.AddComponent<TlUiHide>();
            screen.gameObject.AddComponent<TlUiRemoveClass>();
            screen.gameObject.AddComponent<TlUiShow>();
            screen.gameObject.AddComponent<TlUiSignal>();
            screen.gameObject.AddComponent<TlUiText>();
        }

        static IEnumerator Ready(TlUiScreen screen)
        {
            var deadline = Time.realtimeSinceStartup + 8f;
            while (screen.Root == null && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.IsNotNull(screen.Root);
        }

        [UnityTest]
        public IEnumerator RebindingClearsOneScreenAndSkipsHistoricalCommands()
        {
            var first = Screen("First");
            var second = Screen("Second");
            yield return Ready(first);
            yield return Ready(second);
            var old = Populate(first);
            var next = Populate(second);
            Build(first);
            Install(second);
            var calls = 0;
            second.OnSignal.AddListener(_ => calls++);
            director.Play();
            director.Seek(0.8);
            Assert.IsFalse(old[4].enabledSelf);
            Assert.IsTrue(next[4].enabledSelf);
            Bind(second);
            director.Bind();
            director.Seek(0.9);
            Assert.IsTrue(old[4].enabledSelf);
            Assert.IsFalse(next[4].enabledSelf);
            Assert.AreEqual(0, calls);
            second.enabled = false;
            Assert.IsTrue(next[4].enabledSelf);
            director.Seek(1.0);
            Assert.AreEqual("original", next[5].text);
            second.enabled = true;
            yield return Ready(second);
            director.Seek(1.1);
            Assert.AreEqual("caption", next[5].text);
            Object.DestroyImmediate(first.gameObject);
            director.Seek(1.2);
            Assert.AreEqual("caption", next[5].text);
            Object.DestroyImmediate(second.gameObject);
            director.Seek(1.3);
            director.Stop();
            Assert.AreEqual(0, calls);
        }

        [UnityTest]
        public IEnumerator TwoActorsOnOneDirectorStayIndependentAtTheEndOfEveryTick()
        {
            var first = Screen("First");
            var second = Screen("Second");
            yield return Ready(first);
            yield return Ready(second);
            var a = Populate(first);
            var b = Populate(second);
            Build(first);
            Install(second);
            foreach (var track in tracks)
                if (track.Template.ClipType == typeof(HideClip))
                    player.SetGenericBinding(track, second.gameObject);
            director.Play();
            director.Seek(0.75);
            Assert.AreEqual(DisplayStyle.Flex, a[0].style.display.value);
            Assert.AreEqual(DisplayStyle.None, b[0].style.display.value);
            second.enabled = false;
            Assert.AreEqual(StyleKeyword.Null, b[0].style.display.keyword);
            Assert.AreEqual(DisplayStyle.Flex, a[0].style.display.value);
            Object.DestroyImmediate(second.gameObject);
            director.Seek(0.95);
            Assert.IsFalse(a[4].enabledSelf);
            director.Stop();
            Assert.IsTrue(a[4].enabledSelf);
        }

        [UnityTest]
        public IEnumerator AnUnloadedScreenCanBeReplacedWithoutReplayingItsCommands()
        {
            var sceneName = "UiActor-" + Guid.NewGuid().ToString("N");
            var scene = SceneManager.CreateScene(sceneName);
            var actor = Screen("Actor");
            SceneManager.MoveGameObjectToScene(actor.gameObject, scene);
            yield return Ready(actor);
            var original = Populate(actor);
            Build(actor);
            var hide = actor.GetComponent<TlUiHide>();
            director.Play();
            director.Seek(0.7);
            Assert.AreEqual(DisplayStyle.None, original[0].style.display.value);
            hide.enabled = false;
            director.Seek(0.75);
            Assert.AreEqual(DisplayStyle.Flex, original[0].style.display.value);
            hide.enabled = true;
            director.Seek(0.8);
            Assert.AreEqual(DisplayStyle.None, original[0].style.display.value);
            yield return SceneManager.UnloadSceneAsync(scene);
            Assert.IsTrue(actor == null);

            var replacement = SceneManager.CreateScene(sceneName);
            var fresh = Screen("Actor");
            SceneManager.MoveGameObjectToScene(fresh.gameObject, replacement);
            yield return Ready(fresh);
            var title = new Label("authored title") { name = "target6" };
            title.style.opacity = 0.375f;
            fresh.Root.Add(title);
            var current = Populate(fresh);
            Install(fresh);
            var fired = 0;
            fresh.OnSignal.AddListener(_ =>
            {
                fired++;
                fresh.enabled = false;
            });
            Bind(fresh);
            director.Bind();
            director.Seek(0.85);
            Assert.AreEqual(0, fired);
            Assert.IsFalse(current[4].enabledSelf);
            Assert.AreEqual(0.85f, title.style.opacity.value, 0.001f);
            director.Seek(0.6);
            director.Seek(0.8);
            Assert.AreEqual(1, fired);
            Assert.IsFalse(fresh.enabled);
            Assert.AreEqual(0.375f, title.style.opacity.value);
            Assert.IsTrue(current[4].enabledSelf);
            director.Stop();
            yield return SceneManager.UnloadSceneAsync(replacement);
            Assert.IsTrue(fresh == null);
        }


        [UnityTest]
        public IEnumerator AuthoredAndSlotTextRevealWholeSurrogatePairsAndRestoreOnStop()
        {
            const string authoredText = "A\U0001F600B";
            const string slotText = "C\U0001F642D";
            const string originalSlot = "original slot";
            var screen = Screen("Unicode reveal");
            yield return Ready(screen);
            screen.TextSlots[4] = slotText;
            var authored = new Label(authoredText) { name = "target0" };
            var slot = new Label(originalSlot) { name = "target1" };
            screen.Root.Add(authored);
            screen.Root.Add(slot);
            screen.ResolveTargets();

            timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 2;
            Track(new Tl_Ui_TextClip_TlData { Target = new UiTargetRef { Id = 1 }, Text = new UiTextRef { Slot = 4 } }, 0, 60);
            for (byte target = 0; target < 2; target++)
                Track(new Tl_Ui_AnimateClip_TlData
                {
                    Target = new UiTargetRef { Id = target },
                    Property = UiProperty.Reveal,
                    From = 0,
                    To = 1,
                    Ease = AnimationCurve.Linear(0, 0, 1, 1),
                    Hold = false
                }, 0, 60);
            var root = Keep(new GameObject("Unicode source"));
            player = root.AddComponent<PlayableDirector>();
            player.playOnAwake = false;
            player.timeUpdateMode = DirectorUpdateMode.Manual;
            player.playableAsset = timeline;
            director = root.AddComponent<TlDirector>();
            Install(screen);
            Bind(screen);
            director.Play();
            var ticks = new[] { 15, 30, 45, 59, 30 };
            var authoredExpected = new[] { "A", "A", "A\U0001F600", authoredText, "A" };
            var slotExpected = new[] { "C", "C", "C\U0001F642", slotText, "C" };
            for (var i = 0; i < ticks.Length; i++)
            {
                director.Seek(ticks[i] / 60.0);
                Assert.That(director.BindingError, Is.Null.Or.Empty);
                Assert.AreEqual(authoredExpected[i], authored.text, "authored tick " + ticks[i]);
                Assert.AreEqual(slotExpected[i], slot.text, "slot tick " + ticks[i]);
            }
            director.Stop();
            Assert.AreEqual(authoredText, authored.text);
            Assert.AreEqual(originalSlot, slot.text);
        }

        [UnityTest]
        public IEnumerator RemovingAnUnrelatedReceiverDoesNotForgetCompletedHeldAnimation()
        {
            var first = Screen("First");
            var second = Screen("Second");
            yield return Ready(first);
            yield return Ready(second);
            var title = new Label("authored title") { name = "target6" };
            title.style.opacity = 0.375f;
            first.Root.Add(title);
            var a = Populate(first);
            var b = Populate(second);
            Build(first);
            Install(second);
            foreach (var track in tracks)
                if (track.Template.ClipType == typeof(TextClip))
                    player.SetGenericBinding(track, second.gameObject);

            director.Play();
            director.Seek(1.1);
            director.Pause();
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Assert.AreEqual(Visibility.Hidden, a[1].style.visibility.value);
            Assert.AreEqual("caption", b[5].text);

            var hide = first.GetComponent<TlUiHide>();
            hide.enabled = false;
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Assert.AreEqual(StyleKeyword.Null, a[1].style.visibility.keyword);
            Assert.AreEqual("caption", b[5].text);
            director.Seek(1.2);
            Assert.AreEqual(StyleKeyword.Null, a[1].style.visibility.keyword);
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Assert.AreEqual("caption", b[5].text);

            hide.enabled = true;
            director.Seek(1.3);
            Assert.AreEqual(Visibility.Hidden, a[1].style.visibility.value);
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Object.DestroyImmediate(hide);
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Assert.AreEqual(StyleKeyword.Null, a[1].style.visibility.keyword);
            Assert.AreEqual("caption", b[5].text);
            director.Seek(1.35);
            Assert.AreEqual(StyleKeyword.Null, a[1].style.visibility.keyword);
            Assert.AreEqual(1f, title.style.opacity.value, 0.001f);
            Assert.AreEqual("caption", b[5].text);

            first.GetComponent<TlUiAnimate>().enabled = false;
            Assert.AreEqual(0.375f, title.style.opacity.value, 0.001f);
            director.Seek(1.4);
            Assert.AreEqual(0.375f, title.style.opacity.value, 0.001f);
            Assert.AreEqual("caption", b[5].text);
            director.Stop();
            Assert.AreEqual(0.375f, title.style.opacity.value, 0.001f);
            Assert.AreEqual("original", b[5].text);
        }

        [UnityTest]
        public IEnumerator AnimateValueRestoresExactIntegerAfterClipAndStop()
        {
            var screen = Screen("Whole values");
            yield return Ready(screen);
            var authored = new[]
            {
                int.MinValue, int.MinValue + 1, -16777218, -16777217, -16777216, -16777215, -7, 0, 7,
                16777215, 16777216, 16777217, 16777218, int.MaxValue - 1, int.MaxValue
            };
            for (var id = screen.TargetNames.Count; id < authored.Length; id++)
                screen.TargetNames.Add("target" + id);
            var fields = new IntegerField[authored.Length];
            timeline = Keep(ScriptableObject.CreateInstance<TimelineAsset>());
            timeline.durationMode = TimelineAsset.DurationMode.FixedLength;
            timeline.fixedDuration = 2;
            for (var id = 0; id < fields.Length; id++)
            {
                fields[id] = new IntegerField { name = "target" + id, value = authored[id] };
                screen.Root.Add(fields[id]);
                Track(new Tl_Ui_AnimateClip_TlData
                {
                    Target = new UiTargetRef { Id = (byte)id },
                    Property = UiProperty.Value,
                    From = 41.4f,
                    To = 41.4f,
                    Ease = AnimationCurve.Linear(0, 0, 1, 1),
                    Hold = false
                }, 0, 60);
            }
            screen.ResolveTargets();
            var source = Keep(new GameObject("Whole value source"));
            player = source.AddComponent<PlayableDirector>();
            player.playOnAwake = false;
            player.timeUpdateMode = DirectorUpdateMode.Manual;
            player.playableAsset = timeline;
            director = source.AddComponent<TlDirector>();
            Install(screen);
            Bind(screen);
            director.Play();
            director.Seek(0.25);
            foreach (var field in fields)
                Assert.AreEqual(41, field.value);
            director.Seek(1.25);
            for (var id = 0; id < fields.Length; id++)
                Assert.AreEqual(authored[id], fields[id].value, "ended clip target " + id);
            director.Seek(0.25);
            foreach (var field in fields)
                Assert.AreEqual(41, field.value);
            director.Stop();
            for (var id = 0; id < fields.Length; id++)
                Assert.AreEqual(authored[id], fields[id].value, "stopped clip target " + id);
        }

        [UnityTest]
        public IEnumerator WarmTicksThroughTheDirectorAllocateNothing()
        {
            var screen = Screen("Measured");
            yield return Ready(screen);
            Populate(screen);
            Build(screen);
            director.Play();
            director.Seek(1.6);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var tick = 97; tick < 119; tick++)
                director.Seek(tick / 60.0);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, bytes);
        }

        [UnityTest]
        public IEnumerator DirectorMatchesThePortableScreenAndRestoresIt()
        {
            var screen = Screen("Main");
            yield return Ready(screen);
            var nodes = Populate(screen);
            var authored = screen.Root.Q<Label>("target2", "accent");
            var signal = 0;
            var focus = 0;
            screen.OnSignal.AddListener(code => signal += code);
            nodes[3].RegisterCallback<FocusInEvent>(_ => focus += 3);
            yield return null;
            Build(screen);
            director.Play();
            var vector = new Vector();
            for (var tick = 0; tick < vector.frames.Length; tick++)
            {
                director.Seek(tick / 60.0);
                Assert.That(director.BindingError, Is.Null.Or.Empty);
                var attached = nodes[5].Q<TemplateContainer>();
                var frame = vector.frames[tick] = new Frame
                {
                    tick = tick,
                    shown = nodes[0].style.display.keyword != StyleKeyword.Null && nodes[0].style.display.value == DisplayStyle.Flex,
                    hidden = nodes[0].style.display.keyword != StyleKeyword.Null && nodes[0].style.display.value == DisplayStyle.None,
                    invisible = nodes[1].style.visibility.value == Visibility.Hidden,
                    added = nodes[2].ClassListContains("accent"),
                    removed = !authored.ClassListContains("accent"),
                    enabled = nodes[8].enabledSelf,
                    disabled = !nodes[4].enabledSelf,
                    attached = attached != null && attached.style.display.value == DisplayStyle.Flex,
                    opacity = nodes[6].style.opacity.value,
                    label = nodes[5].text == "caption" ? 4 : -1,
                    signal = signal,
                    focus = focus
                };
                Assert.AreEqual(tick < 60 && !(tick >= 40 && tick < 50), frame.shown, "Show " + tick);
                Assert.AreEqual(tick >= 40 && tick < 50, frame.hidden, "Hide " + tick);
                Assert.AreEqual(tick >= 30 && tick < 90, frame.invisible, "Keep Space " + tick);
                Assert.AreEqual(tick >= 10 && tick < 15, frame.added, "Add and Remove Class " + tick);
                Assert.AreEqual(tick >= 15 && tick < 25, frame.removed, "Remove Class " + tick);
                Assert.AreEqual(tick >= 10 && tick < 20, frame.enabled, "Enable " + tick);
                Assert.AreEqual(tick >= 20 && tick < 70, frame.disabled, "Disable " + tick);
                Assert.AreEqual(tick >= 70 && tick < 80, frame.attached, "Attach " + tick);
                Assert.AreEqual(tick >= 59 ? 1f : tick / 60f, frame.opacity, 0.001f, "Animate " + tick);
                Assert.AreEqual(tick >= 60 && tick < 90 ? "caption" : "original", nodes[5].text, "Text " + tick);
                Assert.AreEqual(tick == 45 ? 7 : 0, signal, "Signal " + tick);
                Assert.AreEqual(tick == 50 ? 3 : 0, focus, "Focus " + tick);
                signal = focus = 0;
            }
            var path = Environment.GetEnvironmentVariable("TL_UI_DIRECTOR_VECTOR");
            if (!string.IsNullOrEmpty(path))
                File.WriteAllText(path, JsonUtility.ToJson(vector));
            director.Seek(0.95);
            Assert.AreEqual(0, signal);
            Assert.AreEqual(0, focus);
            Assert.IsFalse(nodes[4].enabledSelf);
            director.Seek(0.6);
            director.Seek(0.8);
            Assert.AreEqual(7, signal);
            director.Stop();
            Assert.AreEqual(StyleKeyword.Null, nodes[0].style.display.keyword);
            Assert.AreEqual(StyleKeyword.Null, nodes[6].style.opacity.keyword);
            Assert.IsTrue(nodes[4].enabledSelf);
            Assert.IsNull(nodes[5].Q<TemplateContainer>());
        }
    }
}
