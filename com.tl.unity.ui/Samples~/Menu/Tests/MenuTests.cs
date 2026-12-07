#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Text;
using MenuSample;
using NUnit.Framework;
using Tl;
using Tl.Unity;
using TlUi;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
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

        static unsafe int ReadScreenTimelineTick(EntityManager entities, Entity screenHost)
        {
            var playback = default(global::Tl.Playback);
            return TimelineTicks.Read(entities, screenHost, &playback, 1) == 1 && playback.Timeline != 0 ? playback.Tick : -1;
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

        static IEnumerator AssertNoAllocationsAtRest(VisualElement root, EntityManager entities)
        {
            using var screens = entities.CreateEntityQuery(ComponentType.ReadOnly<UiTimelineSlot>(), ComponentType.ReadOnly<Tl.Unity.Playback>());
            var screenHost = screens.GetSingletonEntity();
            var ticksPerSecond = (double)TlBaking.TicksPerSecond;
            var report = new StringBuilder();
            var timelineTick = -1;
            var timelineLoop = 0;
            var lastFixedTime = double.NaN;

            void RecordTick(int panelTick, long bytes)
            {
                var fixedTime = Time.fixedTimeAsDouble;
                if (fixedTime != lastFixedTime)
                {
                    var currentTick = ReadScreenTimelineTick(entities, screenHost);
                    if (currentTick >= 0 && currentTick < timelineTick)
                        timelineLoop++;
                    timelineTick = currentTick;
                    lastFixedTime = fixedTime;
                }
                if (bytes == 0)
                    return;
                report.AppendLine().Append("Panel tick ").Append(panelTick).Append(" (frame ").Append(Time.frameCount)
                    .Append(") allocated ").Append(bytes).Append(" B. Main Screen timeline ");
                if (timelineTick >= 0)
                    report.Append("tick ").Append(timelineTick).Append(" (").Append(timelineTick / ticksPerSecond)
                        .Append(" s), loop ").Append(timelineLoop).Append(" since measurement began.");
                else
                    report.Append("has no active playback.");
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
                lastFixedTime = Time.fixedTimeAsDouble;
                timelineTick = ReadScreenTimelineTick(entities, screenHost);
                UiToolkitTickProbe.TickMeasured += RecordTick;
                var measuredUntil = Time.fixedTime + 2f * ScreenTimelineSeconds;
                var measureDeadline = Time.realtimeSinceStartupAsDouble + 30.0;
                while ((UiToolkitTickProbe.Ticks < MinimumMeasuredPanelTicks || Time.fixedTime < measuredUntil)
                    && Time.realtimeSinceStartupAsDouble < measureDeadline)
                    yield return null;
                UiToolkitTickProbe.Measuring = false;
                var uiToolkitBytes = UiToolkitTickProbe.AllocatedBytes;
                var largestTick = UiToolkitTickProbe.LargestTick;
                var ticks = UiToolkitTickProbe.Ticks;
                Debug.Log("Menu allocation: UI Toolkit panel update " + uiToolkitBytes + " B over " + ticks + " ticks (largest " + largestTick + " B), "
                    + "warm-up " + warmupBytes + " B over " + warmupTicks + " ticks (largest " + largestWarmupTick + " B)");
                Assert.GreaterOrEqual(ticks, MinimumMeasuredPanelTicks, "the probe measures enough UI Toolkit updates");
                Assert.GreaterOrEqual(Time.fixedTime, measuredUntil, "the window spans two loops of the screen timeline");
                Assert.AreEqual(0L, uiToolkitBytes, "the menu at rest allocates nothing in UI Toolkit's update" + report);
            }
            finally
            {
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

            yield return AssertNoAllocationsAtRest(root, entityManager);
        }
    }
}
#endif
