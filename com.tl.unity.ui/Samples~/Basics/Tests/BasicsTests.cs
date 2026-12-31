#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Tl.Generated;
using Tl.Ui;
using Tl.Unity;
using TlUi;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace BasicsSample.Tests
{
    public class BasicsTests
    {
        sealed class TickWindow
        {
            public int FirstTick = -1;
            public int LastTick = -1;
            public int TickBeforeFirst = -1;
            public int TickAfterLast = -1;

            public void At(int tick, int previousTick, bool on)
            {
                if (on)
                {
                    if (FirstTick < 0)
                    {
                        FirstTick = tick;
                        TickBeforeFirst = previousTick;
                    }
                    LastTick = tick;
                    TickAfterLast = -1;
                }
                else if (LastTick >= 0 && TickAfterLast < 0)
                    TickAfterLast = tick;
            }
        }

        static (int StartTick, int EndTick) ClipTicks<TData>(TimelineAsset timeline, double ticksPerSecond, Func<TData, bool> isTheOne) where TData : TlClipData
        {
            foreach (var track in timeline.GetOutputTracks())
                foreach (var clip in track.GetClips())
                    if (clip.asset is TlClip { Data: TData data } && isTheOne(data))
                        return ((int)Math.Round(clip.start * ticksPerSecond), (int)Math.Round(clip.end * ticksPerSecond));
            throw new AssertionException("the Basics timeline has no " + typeof(TData).Name + " clip like that");
        }

        static void AssertStart(string what, TickWindow seen, int startTick)
        {
            Assert.That(seen.FirstTick, Is.GreaterThanOrEqualTo(startTick - 1), what + ": not before its clip");
            Assert.That(seen.TickBeforeFirst, Is.LessThanOrEqualTo(startTick), what + ": on the first frame that reached its clip");
        }

        static void AssertWindow(string what, TickWindow seen, (int StartTick, int EndTick) clip)
        {
            Debug.Log("Basics: " + what + " clip ticks " + clip.StartTick + " to " + clip.EndTick + ", seen " + seen.FirstTick + " to " + seen.LastTick + ", frames before and after at " + seen.TickBeforeFirst + " and " + seen.TickAfterLast);
            AssertStart(what + " starts with its clip", seen, clip.StartTick);
            Assert.That(seen.LastTick, Is.LessThanOrEqualTo(clip.EndTick), what + " ends with its clip: not after it");
            if (seen.TickAfterLast >= 0)
                Assert.That(seen.TickAfterLast, Is.GreaterThanOrEqualTo(clip.EndTick - 1), what + " ends with its clip: on the first frame past it");
            else
                Assert.That(seen.LastTick, Is.GreaterThanOrEqualTo(clip.EndTick - 2), what + " ends with its clip: seen until its end");
        }

        static bool ABadgeIsShowingIn(VisualElement holder) => holder.Children().OfType<TemplateContainer>().Any(template => template.resolvedStyle.display != DisplayStyle.None);

        static unsafe int PlayingTick(EntityManager entityManager, Entity host)
        {
            var playbacks = stackalloc global::Tl.Playback[KindSlots.MaxSlots];
            var count = TimelineTicks.Read(entityManager, host, playbacks, KindSlots.MaxSlots);
            for (var slot = 0; slot < count; slot++)
                if (playbacks[slot].Timeline != 0 && (playbacks[slot].Flags & Tl.PlaybackFlags.Ended) == 0)
                    return playbacks[slot].Tick;
            return -1;
        }

        sealed class PlayMeasurement
        {
            public bool Replayed;
            public long UiCodeBytes;
            public long LargestUiCodeFrame;
            public int Frames;
            public long WholeFrameBytes;
            public readonly List<string> AllocatingTicks = new List<string>();

            public override string ToString() => "UI code allocated " + UiCodeBytes + " B over " + Frames + " frames (largest frame " + LargestUiCodeFrame
                + " B) at ticks [" + string.Join(" ", AllocatingTicks) + "]; whole main-thread frames allocated " + WholeFrameBytes + " B";
        }

        static IEnumerator ReplayAndMeasure(EntityManager entityManager, Entity host, UiAllocationWindowEnd windowEnd, PlayMeasurement measurement)
        {
            var basics = entityManager.GetBuffer<UiTimelineSlot>(host, true)[0].Timeline;
            var requests = entityManager.GetBuffer<TimelineRequest>(host);
            Tl.TlRequests.Stop(requests, basics);
            Tl.TlRequests.Start(requests, basics);
            yield return null;
            windowEnd.UiCodeAllocatedBytes = 0;
            windowEnd.LargestUiCodeFrame = 0;
            windowEnd.MeasuredFrames = 0;
            windowEnd.Measuring = true;
            var replayDeadline = Time.realtimeSinceStartup + 30f;
            while (Time.realtimeSinceStartup < replayDeadline)
            {
                var frameStart = GC.GetAllocatedBytesForCurrentThread();
                yield return null;
                measurement.WholeFrameBytes += GC.GetAllocatedBytesForCurrentThread() - frameStart;
                var tick = PlayingTick(entityManager, host);
                if (windowEnd.LastFrameBytes != 0)
                    measurement.AllocatingTicks.Add(tick + ":" + windowEnd.LastFrameBytes);
                measurement.Replayed |= tick >= 0;
                if (measurement.Replayed && tick < 0)
                    break;
            }
            for (var idle = 0; idle < 30; idle++)
                yield return null;
            windowEnd.Measuring = false;
            measurement.UiCodeBytes = windowEnd.UiCodeAllocatedBytes;
            measurement.LargestUiCodeFrame = windowEnd.LargestUiCodeFrame;
            measurement.Frames = windowEnd.MeasuredFrames;
        }

        static IEnumerator FillTheEditorsChangeSets(VisualElement root, List<string> allocatingFrames)
        {
            var elements = root.Query<VisualElement>().ToList();
            for (var frame = 0; frame < 120; frame++)
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                foreach (var element in elements)
                    element.EnableInClassList("editor-change-sets", frame % 2 == 0);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                if (allocated != 0)
                    allocatingFrames.Add(frame + ":" + allocated);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator EveryBlockFollowsItsClipAndTheUiCodeAllocatesNothingOnASecondPlay()
        {
            var scenePath = EditorBuildSettings.scenes.Select(scene => scene.path).FirstOrDefault(path => path.EndsWith("/Basics.unity") && System.IO.File.Exists(path));
            Assert.IsNotNull(scenePath, "Run Tl UI > Samples > Build Basics first.");
            var timeline = AssetDatabase.LoadAssetAtPath<TimelineAsset>(scenePath.Replace("/Basics.unity", "/Basics.playable"));
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));

            var uiPanel = UnityEngine.Object.FindAnyObjectByType<TlUiPanel>();
            var signalLight = Resources.FindObjectsOfTypeAll<Light>().First(light => light.name == "Signal Light").gameObject;
            var world = World.DefaultGameObjectInjectionWorld;
            var entityManager = world.EntityManager;
            using var hostQuery = entityManager.CreateEntityQuery(ComponentType.ReadOnly<UiSwitches>(), ComponentType.ReadOnly<Playback>(), ComponentType.ReadOnly<UiTimelineSlot>());
            var loadDeadline = Time.realtimeSinceStartup + 120f;
            while ((hostQuery.IsEmpty || uiPanel.Elements.Count < 7) && Time.realtimeSinceStartup < loadDeadline)
                yield return null;
            Assert.IsFalse(hostQuery.IsEmpty, "the UI Sequence entity appears once the SubScene loads");
            Assert.AreEqual(7, uiPanel.Elements.Count, "the seven targets resolve to seven elements");
            var host = hostQuery.GetSingletonEntity();
            var ticksPerSecond = 1.0 / world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>().Timestep;

            var root = uiPanel.Root;
            var title = root.Q("title");
            var hint = root.Q("hint");
            var go = root.Q<Button>("go");
            var badgeHolder = root.Q("badgeHolder");
            var fader = root.Q("fader");
            var caption = root.Q<Label>("caption");
            var progress = root.Q<ProgressBar>("progress");
            var authoredCaption = caption.text;
            var slotCaption = uiPanel.TextSlots[0];

            var titleShown = new TickWindow();
            var hintHidden = new TickWindow();
            var goLocked = new TickWindow();
            var badgeGlowing = new TickWindow();
            var badgeAttached = new TickWindow();
            var captionSwapped = new TickWindow();
            var signalLit = new TickWindow();
            var goFocused = new TickWindow();
            var fadeErrors = 0;
            var progressErrors = 0;
            var revealErrors = 0;
            var playDeadline = Time.realtimeSinceStartup + 30f;
            var started = false;
            var previousTick = -1;
            while (Time.realtimeSinceStartup < playDeadline)
            {
                yield return null;
                var tick = PlayingTick(entityManager, host);
                started |= tick >= 0;
                if (started && tick < 0)
                    break;
                if (tick < 0)
                    continue;
                titleShown.At(tick, previousTick, title.resolvedStyle.display != DisplayStyle.None);
                hintHidden.At(tick, previousTick, hint.resolvedStyle.display == DisplayStyle.None);
                goLocked.At(tick, previousTick, !go.enabledInHierarchy);
                badgeGlowing.At(tick, previousTick, badgeHolder.ClassListContains("is-glowing"));
                badgeAttached.At(tick, previousTick, ABadgeIsShowingIn(badgeHolder));
                captionSwapped.At(tick, previousTick, caption.text != authoredCaption);
                signalLit.At(tick, previousTick, signalLight.activeSelf);
                goFocused.At(tick, previousTick, go.panel.focusController.focusedElement == go);
                if (tick < 60 && Mathf.Abs(fader.resolvedStyle.opacity - tick / 60f) > 0.05f || tick >= 60 && fader.resolvedStyle.opacity < 0.99f)
                    fadeErrors++;
                if (Mathf.Abs(progress.value - Mathf.Min(1f, tick / 180f)) > 0.02f)
                    progressErrors++;
                if (tick >= 120 && tick < 180)
                {
                    var expectedLength = tick < 150 ? UiRules.RevealedLength(slotCaption.Length, (tick - 120) / 30f) : slotCaption.Length;
                    if (!slotCaption.StartsWith(caption.text) || Mathf.Abs(caption.text.Length - expectedLength) > 2)
                        revealErrors++;
                }
                previousTick = tick;
            }
            for (var settle = 0; settle < 10; settle++)
                yield return null;
            Debug.Log("Basics: fade errors " + fadeErrors + ", progress errors " + progressErrors + ", reveal errors " + revealErrors + ", focus first tick " + goFocused.FirstTick + ", signal first tick " + signalLit.FirstTick);
            Debug.Log("Basics dump after the first play:\n" + uiPanel.Dump());

            Assert.IsTrue(started, "the Basics timeline plays");
            AssertWindow("title shown", titleShown, ClipTicks<Tl_Ui_ShowClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 0));
            AssertWindow("hint hidden", hintHidden, ClipTicks<Tl_Ui_HideClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 1));
            AssertWindow("go locked", goLocked, ClipTicks<Tl_Ui_DisableClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 2));
            AssertWindow("badge holder glowing", badgeGlowing, ClipTicks<Tl_Ui_AddClassClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 3));
            AssertWindow("badge attached", badgeAttached, ClipTicks<Tl_Ui_AttachClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 3));
            AssertWindow("caption swapped", captionSwapped, ClipTicks<Tl_Ui_TextClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 5));
            var pingStart = ClipTicks<Tl_Ui_SignalClip_TlData>(timeline, ticksPerSecond, data => data.Code == 1).StartTick;
            AssertStart("the Ping signal turns the light on when its clip starts", signalLit, pingStart);
            var focusStart = ClipTicks<Tl_Ui_FocusClip_TlData>(timeline, ticksPerSecond, data => data.Target.Id == 2).StartTick;
            AssertStart("the Focus clip focuses the Go button when it starts", goFocused, focusStart);
            Assert.AreEqual(0, fadeErrors, "the fader's opacity follows its curve, then holds 1");
            Assert.AreEqual(0, progressErrors, "the progress bar follows its curve, then holds 1");
            Assert.AreEqual(0, revealErrors, "the caption shows the text slot revealed by its curve");
            Assert.AreEqual(DisplayStyle.None, title.resolvedStyle.display, "after its clip the title is back to its authored USS: hidden");
            Assert.AreEqual(authoredCaption, caption.text, "after its clip the caption is back to its UXML text");
            Assert.IsFalse(ABadgeIsShowingIn(badgeHolder), "after its clip the badge is no longer shown");

            var probes = new GameObject("Allocation probes");
            var windowStart = probes.AddComponent<UiAllocationWindowStart>();
            var windowEnd = probes.AddComponent<UiAllocationWindowEnd>();
            windowEnd.WindowStart = windowStart;
            var fillingFrames = new List<string>();
            yield return FillTheEditorsChangeSets(root, fillingFrames);
            Debug.Log("Basics: filling the Editor's change sets allocated at frames [" + string.Join(" ", fillingFrames) + "]");
            var secondPlay = new PlayMeasurement();
            yield return ReplayAndMeasure(entityManager, host, windowEnd, secondPlay);
            var thirdPlay = new PlayMeasurement();
            yield return ReplayAndMeasure(entityManager, host, windowEnd, thirdPlay);
            Debug.Log("Basics second play: " + secondPlay);
            Debug.Log("Basics third play: " + thirdPlay);
            Assert.IsTrue(secondPlay.Replayed && thirdPlay.Replayed, "the restarted Basics timeline plays again, twice");
            Assert.AreEqual(0L, thirdPlay.UiCodeBytes, "once every path ran, Tl UI Panel and Tl UI Data allocate nothing per frame while playing and while idle");
        }
    }
}
#endif
