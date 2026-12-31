#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using HudSample;
using NUnit.Framework;
using TlUi;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Unity.Properties;

namespace HudSample.Tests
{
    public class HudTests
    {
        static string ClockOf(float seconds)
        {
            var wholeSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (wholeSeconds / 60).ToString(CultureInfo.InvariantCulture) + ":" + (wholeSeconds % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
                yield return null;
        }

        sealed class HudWindow
        {
            public long UiCodeBytes;
            public int UiCodeFrames;
            public long UiToolkitBytes;
            public int UiToolkitTicks;
            public long UiToolkitLargest;
            public long WholeFrameBytes;
            public int FullCollections;
            public bool CastTableReplaced;
            public readonly StringBuilder Report = new StringBuilder();

            public override string ToString() => "UI code " + UiCodeBytes + " B over " + UiCodeFrames + " frames; UI Toolkit panel update " + UiToolkitBytes + " B over " + UiToolkitTicks
                + " ticks (largest " + UiToolkitLargest + " B); whole main-thread frames " + WholeFrameBytes + " B; full garbage collections " + FullCollections
                + ", .NET's cast table " + (CastTableReplaced ? "replaced (up to 98,352 B in one block)" : "kept");
        }

        static object CastTable() => typeof(object).Assembly.GetType("System.Runtime.CompilerServices.CastHelpers")
            ?.GetField("s_table", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null);

        static void LetOldScriptAssembliesUnload()
        {
            for (var round = 0; round < 4; round++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        static void AppendShownTexts(StringBuilder report, VisualElement root)
        {
            foreach (var name in new[] { "health", "coins", "clock", "handHealth" })
                report.Append(' ').Append(name).Append(" \"").Append(root.Q<Label>(name).text).Append('"');
            report.Append(", low-health banner ").Append(root.Q("lowHealthVisibility").resolvedStyle.display)
                .Append(root.Q("lowHealthVisibility").Q<Label>("lowHealth").ClassListContains("pulse") ? " pulsing" : "");
        }

        static IEnumerator Measure(int frames, VisualElement root, HudAllocationWindowEnd windowEnd, HudWindow window)
        {
            void RecordTick(int tick, long bytes)
            {
                if (bytes == 0)
                    return;
                window.Report.AppendLine().Append("Panel tick ").Append(tick).Append(" (frame ").Append(Time.frameCount).Append(") allocated ").Append(bytes).Append(" B, showing");
                AppendShownTexts(window.Report, root);
            }

            Assert.IsTrue(UiToolkitTickProbe.Install(), "the probe finds UI Toolkit's panel update in the player loop");
            UiToolkitTickProbe.TickMeasured += RecordTick;
            var castTable = CastTable();
            var fullCollections = GC.CollectionCount(GC.MaxGeneration);
            try
            {
                UiToolkitTickProbe.Reset();
                windowEnd.UiCodeAllocatedBytes = 0;
                windowEnd.MeasuredFrames = 0;
                UiToolkitTickProbe.Measuring = true;
                windowEnd.Measuring = true;
                for (var frame = 0; frame < frames; frame++)
                {
                    var frameStart = GC.GetAllocatedBytesForCurrentThread();
                    yield return null;
                    window.WholeFrameBytes += GC.GetAllocatedBytesForCurrentThread() - frameStart;
                    if (windowEnd.LastFrameBytes == 0)
                        continue;
                    window.Report.AppendLine().Append("UI code allocated ").Append(windowEnd.LastFrameBytes).Append(" B in frame ").Append(Time.frameCount).Append(", showing");
                    AppendShownTexts(window.Report, root);
                }
                windowEnd.Measuring = false;
                UiToolkitTickProbe.Measuring = false;
                window.UiCodeBytes = windowEnd.UiCodeAllocatedBytes;
                window.UiCodeFrames = windowEnd.MeasuredFrames;
                window.UiToolkitBytes = UiToolkitTickProbe.AllocatedBytes;
                window.UiToolkitTicks = UiToolkitTickProbe.Ticks;
                window.UiToolkitLargest = UiToolkitTickProbe.LargestTick;
                window.FullCollections = GC.CollectionCount(GC.MaxGeneration) - fullCollections;
                window.CastTableReplaced = !ReferenceEquals(castTable, CastTable());
            }
            finally
            {
                windowEnd.Measuring = false;
                UiToolkitTickProbe.TickMeasured -= RecordTick;
                UiToolkitTickProbe.Uninstall();
            }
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

        static HudData HudAfter(HudData start, HudRules rules, float seconds)
        {
            start.Seconds = seconds;
            start.Health = start.MaxHealth - rules.DrainPerSecond * seconds;
            start.Coins = (int)(seconds * rules.CoinsPerSecond);
            return start;
        }

        static void Click(VisualElement button)
        {
            using var click = ClickEvent.GetPooled();
            click.target = button;
            button.SendEvent(click);
        }

        [UnityTest]
        public IEnumerator TheHandAndEachBackpackRowShowTheirOwnEntityAndSwapMovesThem()
        {
            var scenePath = EditorBuildSettings.scenes.Select(scene => scene.path).FirstOrDefault(path => path.EndsWith("/Hud.unity") && System.IO.File.Exists(path));
            Assert.IsNotNull(scenePath, "Run Tl UI > Samples > Build Hud first.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));

            var uiPanel = UnityEngine.Object.FindAnyObjectByType<TlUiPanel>();
            var handView = UnityEngine.Object.FindAnyObjectByType<HandView>();
            var entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var players = entityManager.CreateEntityQuery(ComponentType.ReadOnly<HudPlayer>());
            using var rulesQuery = entityManager.CreateEntityQuery(ComponentType.ReadWrite<HudRules>());
            var loadDeadline = Time.realtimeSinceStartup + 120f;
            while ((players.IsEmpty || rulesQuery.IsEmpty || uiPanel.Root == null || !handView.HasValue || uiPanel.RowElementsOf(0) == null || uiPanel.RowElementsOf(0).Count < 2) && Time.realtimeSinceStartup < loadDeadline)
                yield return null;
            Assert.IsFalse(players.IsEmpty, "the Hud Items object bakes the player, its hand and its backpack");
            var rulesEntity = rulesQuery.GetSingletonEntity();
            var rules = entityManager.GetComponentData<HudRules>(rulesEntity);
            rules.Paused = true;
            entityManager.SetComponentData(rulesEntity, rules);
            yield return Frames(5);

            var player = players.GetSingletonEntity();
            var root = uiPanel.Root;
            string Shown(Entity item) => Mathf.RoundToInt(entityManager.GetComponentData<ItemHud>(item).Health).ToString(CultureInfo.InvariantCulture);
            var firstHand = entityManager.GetComponentData<HudPlayer>(player).Hand;
            Assert.AreEqual(Shown(firstHand), root.Q<Label>("handHealth").text, "the hand section shows the hand entity, through Hand View's Target");
            Assert.AreEqual(entityManager.GetComponentData<ItemHud>(firstHand).HealthFraction, root.Q<ProgressBar>("handBar").value, 0.0001f);
            Assert.AreEqual(typeof(ItemHud), root.Q("hand").dataSourceType, "the hand section names its type, so UI Builder lists Health");

            var backpack = entityManager.GetBuffer<BackpackRow>(player, true).AsNativeArray().ToArray();
            var rows = uiPanel.RowElementsOf(0);
            Assert.AreEqual(2, backpack.Length);
            Assert.AreEqual(backpack.Length, rows.Count, "one row element per backpack item");
            Assert.AreEqual(typeof(BackpackRow), rows[0].Q("item").dataSourceType, "the row template names its type too");
            for (var row = 0; row < backpack.Length; row++)
                Assert.AreEqual(Mathf.RoundToInt(backpack[row].Item.Health).ToString(CultureInfo.InvariantCulture), rows[row].Q<Label>("itemHealth").text, "row " + row + " binds Item.Health");
            var shownRow = backpack[0];
            Assert.AreEqual(backpack[0].Item.Health, PropertyContainer.GetValue<BackpackRow, float>(ref shownRow, new PropertyPath("Item.Health")));

            var firstInBackpack = backpack[0].Item.Health;
            var handBefore = entityManager.GetComponentData<ItemHud>(firstHand).Health;
            Click(root.Q<Button>("swap"));
            yield return Frames(5);
            var newHand = entityManager.GetComponentData<HudPlayer>(player).Hand;
            Assert.AreNotEqual(firstHand, newHand, "Swap sends code 2 and the Burst system moves the first backpack item into the hand");
            Assert.AreEqual(Mathf.RoundToInt(firstInBackpack).ToString(CultureInfo.InvariantCulture), root.Q<Label>("handHealth").text, "the hand section follows the new Target");
            var after = entityManager.GetBuffer<BackpackRow>(player, true).AsNativeArray().ToArray();
            Assert.AreEqual(2, after.Length);
            Assert.IsTrue(after.Any(row => row.Item.Health == handBefore), "the old hand item is now a backpack row");
            Assert.IsTrue(Enumerable.Range(0, after.Length).Any(row => uiPanel.RowElementsOf(0)[row].Q<Label>("itemHealth").text == Mathf.RoundToInt(handBefore).ToString(CultureInfo.InvariantCulture)), "its row shows its health");

            rules.Paused = false;
            entityManager.SetComponentData(rulesEntity, rules);
            var worn = entityManager.GetComponentData<ItemHud>(newHand).Health;
            yield return Frames(30);
            Assert.Less(entityManager.GetComponentData<ItemHud>(newHand).Health, worn, "the item in the hand wears while the game runs");
            var wearDeadline = Time.realtimeSinceStartup + 2f;
            while (root.Q<Label>("handHealth").text != Shown(newHand) && Time.realtimeSinceStartup < wearDeadline)
                yield return null;
            Assert.AreEqual(Shown(newHand), root.Q<Label>("handHealth").text);
        }

        [UnityTest]
        public IEnumerator BindingsShowTheBurstWrittenSingletonAndButtonsReachGameSystemsAndTimelines()
        {
            var scenePath = EditorBuildSettings.scenes.Select(scene => scene.path).FirstOrDefault(path => path.EndsWith("/Hud.unity") && System.IO.File.Exists(path));
            Assert.IsNotNull(scenePath, "Run Tl UI > Samples > Build Hud first.");
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(LoadSceneMode.Single));

            var uiPanel = UnityEngine.Object.FindAnyObjectByType<TlUiPanel>();
            var hudView = UnityEngine.Object.FindAnyObjectByType<HudView>();
            var entityManager = World.DefaultGameObjectInjectionWorld.EntityManager;
            using var hudQuery = entityManager.CreateEntityQuery(ComponentType.ReadWrite<HudData>(), ComponentType.ReadWrite<HudRules>());
            var loadDeadline = Time.realtimeSinceStartup + 120f;
            while ((hudQuery.IsEmpty || uiPanel.Root == null || hudView.Version == 0) && Time.realtimeSinceStartup < loadDeadline)
                yield return null;
            Assert.IsFalse(hudQuery.IsEmpty, "the Hud Demo object bakes the HudData singleton");
            var hud = hudQuery.GetSingletonEntity();
            var root = uiPanel.Root;
            var health = root.Q<Label>("health");
            var coins = root.Q<Label>("coins");
            var clock = root.Q<Label>("clock");
            var healthBar = root.Q<ProgressBar>("healthBar");
            var visibility = root.Q("lowHealthVisibility");
            var lowHealth = visibility.Q<Label>("lowHealth");
            Assert.IsFalse(visibility.HasComponent<TlTarget>());
            Assert.IsTrue(visibility.HasBinding("style.display"));
            Assert.IsFalse(lowHealth.HasBinding("style.display"));
            Assert.AreEqual(2, lowHealth.GetComponent<TlTarget>().Id);
            var flashBanner = root.Q("flashBanner");

            yield return Frames(30);
            var rules = entityManager.GetComponentData<HudRules>(hud);
            rules.Paused = true;
            entityManager.SetComponentData(hud, rules);
            yield return Frames(5);
            var shown = entityManager.GetComponentData<HudData>(hud);
            var settleDeadline = Time.realtimeSinceStartup + 3f;
            while ((coins.text != shown.Coins.ToString(CultureInfo.InvariantCulture) || Mathf.Abs(healthBar.value - shown.HealthFraction) > 0.0001f) && Time.realtimeSinceStartup < settleDeadline)
                yield return null;
            Debug.Log("Hud paused at health " + shown.Health + ", coins " + shown.Coins + ", seconds " + shown.Seconds + "; labels " + health.text + " " + coins.text + " " + clock.text + ", bar " + healthBar.value);
            Assert.AreEqual(Mathf.RoundToInt(shown.Health).ToString(CultureInfo.InvariantCulture), health.text, "the health label binds Health through tl-integer");
            Assert.AreEqual(shown.Coins.ToString(CultureInfo.InvariantCulture), coins.text, "the coins label rolls to Coins through Tl Smooth Binding");
            Assert.AreEqual(ClockOf(shown.Seconds), clock.text, "the clock binds Seconds through tl-clock");
            Assert.AreEqual(shown.HealthFraction, healthBar.value, 0.0001f, "the bar eases to HealthFraction through Tl Smooth Binding");
            Assert.AreEqual(shown.HealthFraction, root.Q<TlRadialFill>("healthRing").value, 0.0001f, "the Tl Radial Fill ring binds HealthFraction through its value property");
            Assert.AreEqual(DisplayStyle.None, visibility.resolvedStyle.display, "the low-health banner is hidden while health is high");

            shown.Health = 10f;
            entityManager.SetComponentData(hud, shown);
            yield return Frames(5);
            Assert.AreEqual("10", health.text);
            Assert.AreEqual(DisplayStyle.Flex, visibility.resolvedStyle.display, "the low-health banner binds LowHealth through tl-visible");
            var pulseSeen = false;
            var pulseDeadline = Time.realtimeSinceStartup + 3f;
            while (!pulseSeen && Time.realtimeSinceStartup < pulseDeadline)
            {
                yield return null;
                pulseSeen = lowHealth.ClassListContains("pulse");
            }
            Assert.IsTrue(pulseSeen, "Tl Trigger Binding on LowHealth plays the looping Low Health Pulse timeline, whose Add Class clip pulses the banner");

            Assert.IsTrue(root.Q<Button>("heal").HasComponent<TlSend>(), "Hud.uxml authors a Send component on the Heal button");
            Assert.AreEqual(1, root.Q<Button>("heal").GetComponent<TlSend>().Code, "the UXML attribute code=1 reaches the Send component");
            Assert.AreEqual(1, root.Q<Button>("flash").GetComponent<TlPlay>().Timeline, "Hud.uxml authors Play timeline 1 on the Flash button");
            Assert.AreEqual(0, uiPanel.Targets.Count + uiPanel.Commands.Count, "the Hud screen needs no selector or command table: Target, Send and Play are authored in UXML");
            Click(root.Q<Button>("heal"));
            yield return Frames(5);
            var healed = entityManager.GetComponentData<HudData>(hud);
            Assert.AreEqual(10f + rules.HealAmount, healed.Health, 0.001f, "the Heal button sends code 1 to the inbox and the Burst system heals");
            Assert.AreEqual(Mathf.RoundToInt(healed.Health).ToString(CultureInfo.InvariantCulture), health.text);
            var pulseStopDeadline = Time.realtimeSinceStartup + 2f;
            while (lowHealth.ClassListContains("pulse") && Time.realtimeSinceStartup < pulseStopDeadline)
                yield return null;
            yield return Frames(60);
            Assert.IsFalse(lowHealth.ClassListContains("pulse"), "healing out of low health stops the pulse timeline on the falling edge");

            Assert.AreEqual(DisplayStyle.None, flashBanner.resolvedStyle.display);
            Click(root.Q<Button>("flash"));
            var flashSeen = false;
            var flashDeadline = Time.realtimeSinceStartup + 5f;
            while (!flashSeen && Time.realtimeSinceStartup < flashDeadline)
            {
                yield return null;
                flashSeen = flashBanner.resolvedStyle.display != DisplayStyle.None;
            }
            Assert.IsTrue(flashSeen, "the Flash button plays the Hud Flash timeline from Also Plays, which shows the flash banner");
            var hideDeadline = Time.realtimeSinceStartup + 5f;
            while (flashBanner.resolvedStyle.display != DisplayStyle.None && Time.realtimeSinceStartup < hideDeadline)
                yield return null;
            Assert.AreEqual(DisplayStyle.None, flashBanner.resolvedStyle.display, "the banner hides when the Flash timeline ends");

            var probes = new GameObject("Allocation probes");
            var windowStart = probes.AddComponent<HudAllocationWindowStart>();
            var windowEnd = probes.AddComponent<HudAllocationWindowEnd>();
            windowEnd.WindowStart = windowStart;
            LetOldScriptAssembliesUnload();
            var fillingFrames = new List<string>();
            yield return FillTheEditorsChangeSets(root, fillingFrames);
            Debug.Log("Hud: filling the Editor's change sets allocated at frames [" + string.Join(" ", fillingFrames) + "]");
            var steady = entityManager.GetComponentData<HudData>(hud);
            steady.MaxHealth = 900f;
            const int textSteps = 60;
            const float textSeconds = 5f;
            for (var step = 0; step <= textSteps; step++)
            {
                entityManager.SetComponentData(hud, HudAfter(steady, rules, textSeconds * step / textSteps));
                yield return null;
            }
            entityManager.SetComponentData(hud, HudAfter(steady, rules, 0f));
            yield return Frames(5);

            rules.Paused = false;
            entityManager.SetComponentData(hud, rules);
            yield return Frames(60);
            var versionBefore = hudView.Version;
            var changing = new HudWindow();
            yield return Measure(240, root, windowEnd, changing);
            var changes = hudView.Version - versionBefore;
            var lowHealthAfter = entityManager.GetComponentData<HudData>(hud).LowHealth;
            rules.Paused = true;
            entityManager.SetComponentData(hud, rules);
            yield return Frames(10);
            var paused = new HudWindow();
            yield return Measure(240, root, windowEnd, paused);

            shown = entityManager.GetComponentData<HudData>(hud);
            shown.Health = 10f;
            entityManager.SetComponentData(hud, shown);
            var lowHealthEdge = new HudWindow();
            yield return Measure(60, root, windowEnd, lowHealthEdge);
            Debug.Log("Hud allocation while the data changes every frame, with " + changes + " data changes: " + changing);
            Debug.Log("Hud allocation while paused: " + paused);
            Debug.Log("Hud allocation when low health starts again: " + lowHealthEdge + lowHealthEdge.Report);
            Assert.Greater(changes, 200, "the singleton changes almost every frame while unpaused");
            Assert.IsFalse(lowHealthAfter, "health stays high for the whole window, so the banner and its pulse stay out of it");
            Assert.AreEqual(0L, changing.UiCodeBytes, "Tl UI Data and Tl UI Panel allocate nothing while the singleton changes every frame. " + changing + changing.Report);
            Assert.AreEqual(0L, changing.UiToolkitBytes, "UI Toolkit's panel update, with its bindings, Tl Smooth and Trigger Bindings and the radial fill, allocates nothing either. " + changing + changing.Report);
        }
    }
}
#endif
