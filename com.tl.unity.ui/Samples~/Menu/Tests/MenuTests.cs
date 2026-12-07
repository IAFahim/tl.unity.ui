#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MenuSample;
using NUnit.Framework;
using Tl;
using Tl.Unity;
using TlUi;
using Unity.Entities;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace MenuSample.Tests
{
    public class MenuTests
    {
        InputSettings _projectSettings;
        InputSettings _testSettings;
        Keyboard _keyboard;

        const float ScreenTimelineSeconds = 0.5f;
        const double PanelWarmupSeconds = 1.0;
        const int MinimumMeasuredPanelTicks = 120;

        sealed class PanelAllocationCapture
        {
            readonly System.Guid _captureId = System.Guid.NewGuid();
            readonly List<(int Tick, int Frame, long Bytes)> _pending = new List<(int, int, long)>();
            int _nextProfilerFrame;
            bool _restoreSettings;
            bool _wasEnabled;
            bool _hadCallstacks;
            string _unavailable;

            public bool HasPendingFrames => _unavailable == null && _pending.Count != 0;

            public void Start()
            {
                try
                {
                    _wasEnabled = ProfilerDriver.enabled;
                    _hadCallstacks = Profiler.enableAllocationCallstacks;
                    _restoreSettings = true;
                    Profiler.enableAllocationCallstacks = true;
                    if (!_wasEnabled)
                        ProfilerDriver.enabled = true;
                    if (!ProfilerDriver.enabled || !Profiler.enableAllocationCallstacks)
                        _unavailable = "Unity did not enable recording with allocation call stacks.";
                }
                catch (System.Exception error)
                {
                    _unavailable = error.Message;
                }
                if (_unavailable != null)
                    Stop();
            }

            public void Stop()
            {
                if (!_restoreSettings)
                    return;
                _restoreSettings = false;
                try
                {
                    try
                    {
                        if (!_wasEnabled)
                            ProfilerDriver.enabled = false;
                    }
                    finally
                    {
                        Profiler.enableAllocationCallstacks = _hadCallstacks;
                    }
                }
                catch (System.Exception error)
                {
                    _unavailable ??= error.Message;
                }
            }

            public void StampAllocatingTick(int tick, int frame, long bytes)
            {
                if (_unavailable != null)
                    return;
                try
                {
                    if (_pending.Count == 0)
                        _nextProfilerFrame = ProfilerDriver.lastFrameIndex;
                    _pending.Add((tick, frame, bytes));
                    Profiler.EmitFrameMetaData(_captureId, tick, new[] { frame });
                }
                catch (System.Exception error)
                {
                    _unavailable = error.Message;
                }
            }

            public void ReadAvailableFrames(StringBuilder report)
            {
                if (!HasPendingFrames)
                    return;
                try
                {
                    var last = ProfilerDriver.lastFrameIndex;
                    var first = System.Math.Max(_nextProfilerFrame, ProfilerDriver.firstFrameIndex);
                    for (var frame = first; frame >= 0 && frame <= last && _pending.Count != 0; frame++)
                    {
                        using var view = ProfilerDriver.GetRawFrameDataView(frame, 0);
                        if (!view.valid)
                            continue;
                        for (var index = _pending.Count - 1; index >= 0; index--)
                        {
                            var (tick, engineFrame, bytes) = _pending[index];
                            if (view.GetFrameMetaDataCount(_captureId, tick) == 0)
                                continue;
                            report.AppendLine().Append("Profiler frame ").Append(frame)
                                .Append(" for panel tick ").Append(tick).Append(" (frame ").Append(engineFrame).Append(").");
                            AppendAllocations(report, view, bytes);
                            _pending.RemoveAt(index);
                        }
                    }
                    _nextProfilerFrame = last;
                }
                catch (System.Exception error)
                {
                    _unavailable = error.Message;
                }
            }

            public void AppendUnavailableFrames(StringBuilder report)
            {
                if (_unavailable != null)
                    report.AppendLine().Append("Allocation profiling was unavailable or incomplete. ").Append(_unavailable);
                foreach (var (tick, frame, _) in _pending)
                    report.AppendLine().Append("Allocation profiling was unavailable for panel tick ").Append(tick)
                        .Append(" (frame ").Append(frame).Append("). Unity did not return its tagged profiler frame.");
            }

            static int FindPanelUpdate(RawFrameDataView view)
            {
                var panel = view.GetMarkerId("PreLateUpdate.UIElementsUpdatePanels");
                var panelPath = view.GetMarkerId("PreLateUpdate/UIElementsUpdatePanels");
                var update = view.GetMarkerId("UIElementsUpdatePanels");
                for (var sample = 0; sample < view.sampleCount; sample++)
                {
                    var marker = view.GetSampleMarkerId(sample);
                    if (marker != FrameDataView.invalidMarkerId && (marker == panel || marker == panelPath || marker == update))
                        return sample;
                }
                return -1;
            }

            static void AppendAllocations(StringBuilder report, RawFrameDataView view, long measuredBytes)
            {
                var panelStart = FindPanelUpdate(view);
                if (panelStart >= 0)
                {
                    var (count, bytes) = AppendSamples(report, view, panelStart);
                    if (count != 0)
                    {
                        if (bytes != measuredBytes)
                            report.AppendLine().Append("Panel GC.Alloc samples total ").Append(bytes)
                                .Append(" B. The panel counter measured ").Append(measuredBytes).Append(" B.");
                        return;
                    }
                }
                report.AppendLine().Append("No GC.Alloc samples attributed to the panel marker. Showing the entire main-thread frame.");
                if (AppendSamples(report, view, -1).Count == 0)
                    report.AppendLine().Append("Allocation profiling was unavailable for this tick. No GC.Alloc samples were recorded.");
            }

            static (int Count, long Bytes) AppendSamples(StringBuilder report, RawFrameDataView view, int panelStart)
            {
                var alloc = view.GetMarkerId("GC.Alloc");
                if (alloc == FrameDataView.invalidMarkerId)
                    return default;
                var lastSample = panelStart < 0 ? view.sampleCount - 1 : panelStart + view.GetSampleChildrenCountRecursive(panelStart);
                var parents = new List<(int Sample, int End)>();
                var callstack = new List<ulong>();
                var count = 0;
                var totalBytes = 0L;
                for (var sample = 0; sample <= lastSample; sample++)
                {
                    while (parents.Count != 0 && parents[parents.Count - 1].End < sample)
                        parents.RemoveAt(parents.Count - 1);
                    if (sample > panelStart && view.GetSampleMarkerId(sample) == alloc)
                    {
                        count++;
                        report.AppendLine().Append("  ");
                        foreach (var parent in parents)
                            report.Append(view.GetSampleName(parent.Sample)).Append(" > ");
                        report.Append(view.GetSampleName(sample));
                        if (view.GetSampleMetadataCount(sample) != 0)
                        {
                            var bytes = view.GetSampleMetadataAsLong(sample, 0);
                            totalBytes += bytes;
                            report.Append(" (").Append(bytes).Append(" B)");
                        }
                        callstack.Clear();
                        view.GetSampleCallstack(sample, callstack);
                        if (callstack.Count == 0)
                            report.AppendLine().Append("    Allocation call stack unavailable.");
                        foreach (var address in callstack)
                        {
                            var method = view.ResolveMethodInfo(address);
                            report.AppendLine().Append("    ").Append(method.methodName).Append(" [0x").Append(address.ToString("x")).Append(']');
                            if (!string.IsNullOrEmpty(method.sourceFileName))
                                report.Append(" at ").Append(method.sourceFileName).Append(':').Append(method.sourceFileLine);
                        }
                    }
                    var descendants = view.GetSampleChildrenCountRecursive(sample);
                    if (descendants != 0)
                        parents.Add((sample, sample + descendants));
                }
                return (count, totalBytes);
            }
        }

        static void Click(VisualElement button)
        {
            using var click = ClickEvent.GetPooled();
            click.target = button;
            button.SendEvent(click);
        }

        static IEnumerator Until(System.Func<bool> condition, float seconds = 3f)
        {
            var deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        static int FindActivePlayback(EntityManager entities, Entity screenHost, ushort timeline)
        {
            var playbacks = entities.GetBuffer<Tl.Unity.Playback>(screenHost, true);
            const PlaybackFlags inactive = PlaybackFlags.Stopping | PlaybackFlags.Paused | PlaybackFlags.Ended | PlaybackFlags.StartPending;
            for (var slot = 0; slot < playbacks.Length; slot++)
            {
                var playback = playbacks[slot];
                if (playback.Timeline == timeline && (playback.Flags & inactive) == 0)
                    return slot;
            }
            return -1;
        }

        static unsafe int ReadTimelineTick(EntityManager entities, Entity screenHost, int slot)
        {
            var playbacks = stackalloc global::Tl.Playback[KindSlots.MaxSlots];
            TimelineTicks.Read(entities, screenHost, playbacks, KindSlots.MaxSlots);
            return playbacks[slot].Tick;
        }

        static void AppendVisibleText(StringBuilder report, VisualElement element)
        {
            if (element.resolvedStyle.display == DisplayStyle.None)
                return;
            if (element is TextElement textElement && textElement.visible)
            {
                var text = textElement.text;
                if (!string.IsNullOrEmpty(text))
                    report.Append(" [").Append(textElement.name).Append("] \"").Append(text).Append('"');
            }
            for (var child = 0; child < element.hierarchy.childCount; child++)
                AppendVisibleText(report, element.hierarchy[child]);
        }

        static IEnumerator AssertNoAllocationsAtRest(VisualElement root, VisualElement mainScreen, EntityManager entities, MenuView menuView)
        {
            using var screens = entities.CreateEntityQuery(ComponentType.ReadOnly<UiTimelineSlot>(), ComponentType.ReadOnly<Tl.Unity.Playback>());
            var screenHost = screens.GetSingletonEntity();
            var mainTimeline = entities.GetBuffer<TlTimelineSet>(screenHost, true)[0].Id;
            Assert.AreNotEqual(0, mainTimeline, "the Main Screen timeline is registered");
            var ticksPerSecond = (double)TlBaking.TicksPerSecond;
            var report = new StringBuilder();
            var capture = new PanelAllocationCapture();
            var ticksWithoutPlayback = 0;
            var ticksWithMainScreenHidden = 0;
            var initialMenuVersion = 0L;

            void RecordTick(int panelTick, long bytes)
            {
                var playbackSlot = FindActivePlayback(entities, screenHost, mainTimeline);
                if (playbackSlot < 0 && ++ticksWithoutPlayback == 1)
                    report.AppendLine().Append("First panel tick without Main Screen playback: ").Append(panelTick)
                        .Append(" (frame ").Append(Time.frameCount).Append(").");
                if (mainScreen.resolvedStyle.display != DisplayStyle.Flex && ++ticksWithMainScreenHidden == 1)
                    report.AppendLine().Append("First panel tick with Main Screen hidden: ").Append(panelTick)
                        .Append(" (frame ").Append(Time.frameCount).Append(").");
                if (bytes == 0)
                    return;
                var frame = Time.frameCount;
                capture.StampAllocatingTick(panelTick, frame, bytes);
                report.AppendLine().Append("Panel tick ").Append(panelTick).Append(" (frame ").Append(frame)
                    .Append(", fixed time ").Append(Time.fixedTimeAsDouble).Append(") allocated ").Append(bytes).Append(" B. Main Screen timeline ");
                if (playbackSlot >= 0)
                {
                    var timelineTick = ReadTimelineTick(entities, screenHost, playbackSlot);
                    report.Append("slot ").Append(playbackSlot).Append(", tick ").Append(timelineTick).Append(" (").Append(timelineTick / ticksPerSecond)
                        .Append(" s).");
                }
                else
                    report.Append("has no active playback.");
                report.Append(" Menu View version ").Append(menuView.Version).Append(" (at start ").Append(initialMenuVersion).Append(").");
                report.Append(" Visible text:");
                AppendVisibleText(report, root);
            }

            Assert.IsTrue(UiToolkitTickProbe.Install(), "the probe finds UI Toolkit's panel update");
            try
            {
                UiToolkitTickProbe.Reset();
                UiToolkitTickProbe.Measuring = true;
                var warmupUntil = Time.realtimeSinceStartupAsDouble + PanelWarmupSeconds;
                while (Time.realtimeSinceStartupAsDouble < warmupUntil)
                    yield return null;
                var settledTick = UiToolkitTickProbe.Ticks + 2;
                yield return Until(() => UiToolkitTickProbe.Ticks >= settledTick);
                Assert.GreaterOrEqual(UiToolkitTickProbe.Ticks, settledTick, "the panel ticks after the UI Toolkit warm-up");
                var warmupBytes = UiToolkitTickProbe.AllocatedBytes;
                var warmupTicks = UiToolkitTickProbe.Ticks;
                var largestWarmupTick = UiToolkitTickProbe.LargestTick;

                UiToolkitTickProbe.Reset();
                var activeAtStart = FindActivePlayback(entities, screenHost, mainTimeline) >= 0;
                initialMenuVersion = menuView.Version;
                UiToolkitTickProbe.TickMeasured += RecordTick;
                var measuredUntil = Time.fixedTime + 2f * ScreenTimelineSeconds;
                var measureDeadline = Time.realtimeSinceStartupAsDouble + 30.0;
                capture.Start();
                while ((UiToolkitTickProbe.Ticks < MinimumMeasuredPanelTicks || Time.fixedTime < measuredUntil)
                    && Time.realtimeSinceStartupAsDouble < measureDeadline)
                {
                    yield return null;
                    capture.ReadAvailableFrames(report);
                }
                UiToolkitTickProbe.Measuring = false;
                capture.Stop();
                var uiToolkitBytes = UiToolkitTickProbe.AllocatedBytes;
                var largestTick = UiToolkitTickProbe.LargestTick;
                var ticks = UiToolkitTickProbe.Ticks;
                Debug.Log("Menu allocation: UI Toolkit panel update " + uiToolkitBytes + " B over " + ticks + " ticks (largest " + largestTick + " B), "
                    + "warm-up " + warmupBytes + " B over " + warmupTicks + " ticks (largest " + largestWarmupTick + " B)");
                Assert.GreaterOrEqual(ticks, MinimumMeasuredPanelTicks, "the probe measures enough UI Toolkit updates");
                Assert.GreaterOrEqual(Time.fixedTime, measuredUntil, "the window spans two loops of the screen timeline");
                if (uiToolkitBytes != 0)
                {
                    if (capture.HasPendingFrames)
                    {
                        yield return null;
                        capture.ReadAvailableFrames(report);
                    }
                    capture.AppendUnavailableFrames(report);
                }
                Assert.AreEqual(0L, uiToolkitBytes, "the menu at rest allocates nothing in UI Toolkit's update" + report);
                Assert.IsTrue(activeAtStart, "Main Screen playback is active when measurement starts");
                Assert.AreEqual(0, ticksWithoutPlayback, "Main Screen playback stays active throughout measurement" + report);
                Assert.AreEqual(0, ticksWithMainScreenHidden, "Main Screen remains visible throughout measurement" + report);
            }
            finally
            {
                capture.Stop();
                UiToolkitTickProbe.TickMeasured -= RecordTick;
                UiToolkitTickProbe.Uninstall();
            }
        }

        [SetUp]
        public void UseATestKeyboardThatWorksWithoutFocus()
        {
            _projectSettings = InputSystem.settings;
            _testSettings = ScriptableObject.CreateInstance<InputSettings>();
            _testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = _testSettings;
            _keyboard = InputSystem.AddDevice<Keyboard>("Menu Test Keyboard");
        }

        [TearDown]
        public void PutTheProjectInputBack()
        {
            if (_keyboard != null)
                InputSystem.RemoveDevice(_keyboard);
            if (_projectSettings != null)
            {
                InputSystem.settings = _projectSettings;
                Object.Destroy(_testSettings);
            }
            else
            {
                _testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.ResetAndDisableNonBackgroundDevices;
                _testSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.PointersAndKeyboardsRespectGameViewFocus;
            }
        }

        void Tap(Key key)
        {
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));
            InputSystem.Update();
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
            InputSystem.Update();
            Assert.IsFalse(_keyboard[key].isPressed, "the simulated key-up releases the hotkey");
        }

        [UnityTest]
        public IEnumerator ScreensSwapOnOneChannelSettingsWriteEcsCancelGoesBackAndTheHotkeyPauses()
        {
            var scenePath = EditorBuildSettings.scenes.Select(scene => scene.path).FirstOrDefault(path => path.EndsWith("/Menu.unity") && System.IO.File.Exists(path));
            Assert.IsNotNull(scenePath, "Run Tl UI > Samples > Build Menu first.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));

            var uiPanel = Object.FindAnyObjectByType<TlUiPanel>();
            var menuView = Object.FindAnyObjectByType<MenuView>();
            var tooltips = Object.FindAnyObjectByType<TlUiTooltips>();
            var entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var menuQuery = entityManager.CreateEntityQuery(ComponentType.ReadWrite<MenuSettings>());
            var loadDeadline = Time.realtimeSinceStartup + 120f;
            while ((menuQuery.IsEmpty || uiPanel.Root == null || menuView.Version == 0) && Time.realtimeSinceStartup < loadDeadline)
                yield return null;
            Assert.IsFalse(menuQuery.IsEmpty, "the Menu Settings object bakes the settings singleton");
            var menu = menuQuery.GetSingletonEntity();
            var root = uiPanel.Root;
            var mainScreen = root.Q("mainScreen");
            var settingsScreen = root.Q("settingsScreen");
            var volume = root.Q<Slider>("volume");
            var quality = root.Q<DropdownField>("quality");

            yield return Until(() => mainScreen.resolvedStyle.display == DisplayStyle.Flex);
            Assert.AreEqual(DisplayStyle.Flex, mainScreen.resolvedStyle.display, "the director plays the Main Screen timeline, which shows the main screen and loops");
            Assert.AreEqual(DisplayStyle.None, settingsScreen.resolvedStyle.display);
            var pastThreeLengths = Time.fixedTime + 3f * ScreenTimelineSeconds;
            var hiddenOnSomeFrame = false;
            var runDeadline = Time.realtimeSinceStartup + 30f;
            while (Time.fixedTime < pastThreeLengths && Time.realtimeSinceStartup < runDeadline)
            {
                hiddenOnSomeFrame |= mainScreen.resolvedStyle.display != DisplayStyle.Flex;
                yield return null;
            }
            Assert.GreaterOrEqual(Time.fixedTime, pastThreeLengths, "game time ran past three lengths of the Main Screen timeline");
            Assert.IsFalse(hiddenOnSomeFrame, "End Loop keeps the screen up past the timeline's last tick and across each wrap");

            root.Q<Button>("play").Focus();
            Assert.AreEqual("Start the game", tooltips.Label.text, "Tl UI Tooltips shows the button's tooltip on focus");

            Click(root.Q<Button>("settings"));
            yield return Until(() => settingsScreen.resolvedStyle.display == DisplayStyle.Flex && mainScreen.resolvedStyle.display == DisplayStyle.None);
            Assert.AreEqual(DisplayStyle.Flex, settingsScreen.resolvedStyle.display, "TlPlay starts the Settings Screen timeline");
            Assert.AreEqual(DisplayStyle.None, mainScreen.resolvedStyle.display, "which takes channel 1 from the Main Screen timeline, so the main screen hides");

            Assert.AreEqual(0.8f, volume.value, 0.0001f, "the volume slider shows the ECS setting");
            Assert.AreEqual(1, quality.index, "the quality dropdown's index is bound to the ECS Quality");
            volume.value = 0.25f;
            quality.index = 2;
            yield return Until(() => Mathf.Abs(entityManager.GetComponentData<MenuSettings>(menu).Volume - 0.25f) < 0.0001f && entityManager.GetComponentData<MenuSettings>(menu).Quality == 2);
            var written = entityManager.GetComponentData<MenuSettings>(menu);
            Assert.AreEqual(0.25f, written.Volume, 0.0001f, "TwoWay writes the slider into ECS through Menu View");
            Assert.AreEqual(2, written.Quality, "and the dropdown's index");

            volume.Focus();
            using (var cancel = NavigationCancelEvent.GetPooled())
            {
                cancel.target = volume;
                volume.SendEvent(cancel);
            }
            yield return Until(() => mainScreen.resolvedStyle.display == DisplayStyle.Flex && settingsScreen.resolvedStyle.display == DisplayStyle.None);
            Assert.AreEqual(DisplayStyle.Flex, mainScreen.resolvedStyle.display, "Cancel (Escape, gamepad East) inside the settings screen plays the main screen again");
            Assert.AreEqual(DisplayStyle.None, settingsScreen.resolvedStyle.display);

            volume.Blur();
            var paused = root.Q("paused");
            Assert.AreEqual(DisplayStyle.None, paused.resolvedStyle.display);
            Tap(Key.P);
            yield return Until(() => paused.resolvedStyle.display == DisplayStyle.Flex);
            Assert.IsTrue(entityManager.GetComponentData<MenuSettings>(menu).Paused, "the P hotkey sends the pause code and the Burst system pauses");
            Assert.AreEqual(DisplayStyle.Flex, paused.resolvedStyle.display, "the Paused banner binds Paused through tl-visible");

            var started = root.Q("started");
            Assert.AreEqual(DisplayStyle.None, started.resolvedStyle.display);
            var startedLaidOut = false;
            EventCallback<GeometryChangedEvent> onStartedLayout = layout => startedLaidOut = layout.newRect.height > 0f;
            started.RegisterCallback(onStartedLayout);
            try
            {
                Click(root.Q<Button>("play"));
                yield return Until(() => startedLaidOut);
            }
            finally
            {
                started.UnregisterCallback(onStartedLayout);
            }
            Assert.IsTrue(entityManager.GetComponentData<MenuSettings>(menu).Started, "Play sends the start code to the Burst system");
            Assert.AreEqual(DisplayStyle.Flex, started.resolvedStyle.display, "the Game started banner binds Started through tl-visible");
            Assert.IsTrue(startedLaidOut, "UI Toolkit lays out the Game started banner after Play");

            yield return AssertNoAllocationsAtRest(root, mainScreen, entityManager, menuView);
        }
    }
}
#endif
