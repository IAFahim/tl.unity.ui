using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Tl;
using Tl.Ui;
using Tl.Unity;
using TlUi;
using Unity.Entities;
using Unity.Properties;
using Unity.Scenes;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.Timeline;
using UnityEngine.UIElements;

namespace TlUiPackage.Tests
{
    public sealed class BindThenHide : MonoBehaviour
    {
        void Awake()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            GetComponent<TestEntityViews>().Bind(world);
            GetComponent<TestHudView>().Bind(world);
            gameObject.SetActive(false);
        }
    }

    public class TlUiPanelCoverageTests
    {
        World _world;
        Entity _host;
        GameObject _screen;
        TlUiPanel _panel;

        static PanelSettings PanelSettingsWithEmptyTheme()
        {
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            return panelSettings;
        }

        IEnumerator BuildScreen(System.Action<TlUiPanel> configure, System.Action<VisualElement> addElements)
        {
            _world = new World("Tl UI coverage test");
            var entityManager = _world.EntityManager;
            _host = entityManager.CreateEntity(typeof(UiSwitches), typeof(UiChannels));
            entityManager.AddBuffer<UiTimelineSlot>(_host).Add(new UiTimelineSlot { Timeline = new TlTimeline { Asset = new TlAssetId(1, 2, 3, 4) } });
            entityManager.AddBuffer<Tl.Unity.TimelineRequest>(_host);
            entityManager.AddBuffer<UiCommandInbox>(_host);
            _screen = new GameObject("Screen");
            _screen.SetActive(false);
            var panelRenderer = _screen.AddComponent<PanelRenderer>();
            panelRenderer.panelSettings = PanelSettingsWithEmptyTheme();
            _panel = _screen.AddComponent<TlUiPanel>();
            _panel.Panel = panelRenderer;
            configure(_panel);
            _panel.Bind(_world);
            _screen.SetActive(true);
            var rootDeadline = Time.realtimeSinceStartup + 10f;
            while (_panel.Root == null && Time.realtimeSinceStartup < rootDeadline)
                yield return null;
            Assert.IsNotNull(_panel.Root);
            addElements(_panel.Root);
            _panel.ResolveTargetsAgain();
            yield return null;
            yield return null;
        }

        IEnumerator Show(UiSwitches switches, UiChannels channels)
        {
            _world.EntityManager.SetComponentData(_host, switches);
            _world.EntityManager.SetComponentData(_host, channels);
            yield return null;
            yield return null;
        }

        List<(int Code, int Payload)> Inbox() => _world.EntityManager.GetBuffer<UiCommandInbox>(_host).AsNativeArray().ToArray().Select(command => (command.Code, command.Payload)).ToList();

        static void Send<TEvent>(VisualElement target) where TEvent : EventBase<TEvent>, new()
        {
            using var sent = EventBase<TEvent>.GetPooled();
            sent.target = target;
            target.SendEvent(sent);
        }

        static void Submit(VisualElement target)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = target;
            target.SendEvent(submit);
        }

        static void SendPointer<TEvent>(VisualElement target, EventType mouseEvent, Vector2 panelPosition) where TEvent : PointerEventBase<TEvent>, new()
        {
            using var pointer = PointerEventBase<TEvent>.GetPooled(new Event { type = mouseEvent, mousePosition = panelPosition, button = 0 });
            pointer.target = target;
            target.SendEvent(pointer);
        }

        List<(int Code, int Payload, int Target)> InboxWithTargets() => _world.EntityManager.GetBuffer<UiCommandInbox>(_host).AsNativeArray().ToArray().Select(command => (command.Code, command.Payload, command.Target)).ToList();

        [TearDown]
        public void DestroyScreenAndWorld()
        {
            if (_screen != null)
                Object.Destroy(_screen);
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        [UnityTest]
        public IEnumerator KeepSpaceEnableRemoveClassAndTransformChannelsReachTheElementsAndLetGo()
        {
            var locked = new Button { name = "locked", text = "locked" };
            var tagged = new Label("tagged") { name = "tagged" };
            var mover = new VisualElement { name = "mover" };
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 3, Selector = "#locked" });
                panel.Targets.Add(new UiTarget { Id = 4, Selector = "#tagged" });
                panel.Targets.Add(new UiTarget { Id = 5, Selector = "#mover" });
                panel.ClassSlots.Add("lit");
                panel.ClassSlots.Add("tag");
            }, root =>
            {
                locked.SetEnabled(false);
                tagged.AddToClassList("tag");
                root.Add(locked);
                root.Add(tagged);
                root.Add(mover);
            });
            var mover5 = new UiTargetRef { Id = 5 };
            var moved = default(UiChannels);
            UiChannelSlots.Write(ref moved, UiChannelKey.Of(mover5, UiProperty.MoveX), 10f, false);
            UiChannelSlots.Write(ref moved, UiChannelKey.Of(mover5, UiProperty.MoveY), 20f, false);
            UiChannelSlots.Write(ref moved, UiChannelKey.Of(mover5, UiProperty.Scale), 1.5f, false);
            UiChannelSlots.Write(ref moved, UiChannelKey.Of(mover5, UiProperty.Rotate), 45f, false);
            UiChannelSlots.Write(ref moved, UiChannelKey.Of(mover5, UiProperty.WidthPercent), 50f, false);
            yield return Show(new UiSwitches { Invisible = 1UL << 5, Enable = 1UL << 3, Remove1 = 1UL << 4 }, moved);
            Assert.AreEqual(Visibility.Hidden, mover.resolvedStyle.visibility, "Hide with Keep Space hides in place");
            Assert.AreEqual(DisplayStyle.Flex, mover.resolvedStyle.display);
            Assert.IsTrue(locked.enabledInHierarchy, "Enable makes an authored-disabled button usable");
            Assert.IsFalse(tagged.ClassListContains("tag"), "Remove Class removes an authored class");
            Assert.AreEqual(new Vector3(10f, 20f, 0f), mover.resolvedStyle.translate);
            Assert.AreEqual(1.5f, mover.resolvedStyle.scale.value.x, 0.0001f);
            Assert.AreEqual(45f, mover.resolvedStyle.rotate.angle.ToDegrees(), 0.01f);
            Assert.AreEqual(Length.Percent(50f), mover.style.width.value);

            yield return Show(default, default);
            Assert.AreEqual(Visibility.Visible, mover.resolvedStyle.visibility);
            Assert.IsFalse(locked.enabledInHierarchy, "with no clip on, the button is disabled again as authored");
            Assert.IsTrue(tagged.ClassListContains("tag"), "with no clip on, the authored class is back");
            Assert.AreEqual(Vector3.zero, mover.resolvedStyle.translate);
            Assert.AreEqual(1f, mover.resolvedStyle.scale.value.x, 0.0001f);
            Assert.AreEqual(StyleKeyword.Null, mover.style.width.keyword);
        }

        [UnityTest]
        public IEnumerator AuthoredInlineStylesSurviveResolveUnheldClipsAndPanelDisable()
        {
            var styled = new VisualElement { name = "styled" };
            var display = new StyleEnum<DisplayStyle>(DisplayStyle.None);
            var visibility = new StyleEnum<Visibility>(Visibility.Visible);
            var opacity = new StyleFloat(.375f);
            var translate = new StyleTranslate(new Translate(new Length(17f), new Length(23f)));
            var scale = new StyleScale(new Scale(new Vector2(1.25f, 1.5f)));
            var rotate = new StyleRotate(new Rotate(new Angle(17f, AngleUnit.Degree)));
            var width = new StyleLength(Length.Percent(33f));
            var height = new StyleLength(new Length(72f));
            styled.style.display = display;
            styled.style.visibility = visibility;
            styled.style.opacity = opacity;
            styled.style.translate = translate;
            styled.style.scale = scale;
            styled.style.rotate = rotate;
            styled.style.width = width;
            styled.style.height = height;

            void Authored()
            {
                Assert.AreEqual(display, styled.style.display);
                Assert.AreEqual(visibility, styled.style.visibility);
                Assert.AreEqual(opacity, styled.style.opacity);
                Assert.AreEqual(translate, styled.style.translate);
                Assert.AreEqual(scale, styled.style.scale);
                Assert.AreEqual(rotate, styled.style.rotate);
                Assert.AreEqual(width, styled.style.width);
                Assert.AreEqual(height, styled.style.height);
            }

            void Animated()
            {
                Assert.AreEqual(new StyleEnum<DisplayStyle>(DisplayStyle.Flex), styled.style.display);
                Assert.AreEqual(new StyleEnum<Visibility>(Visibility.Hidden), styled.style.visibility);
                Assert.AreEqual(new StyleFloat(.8f), styled.style.opacity);
                Assert.AreEqual(new StyleTranslate(new Translate(new Length(10f), new Length(20f))), styled.style.translate);
                Assert.AreEqual(new StyleScale(new Scale(new Vector2(2f, 2f))), styled.style.scale);
                Assert.AreEqual(new StyleRotate(new Rotate(new Angle(45f, AngleUnit.Degree))), styled.style.rotate);
                Assert.AreEqual(new StyleLength(Length.Percent(55f)), styled.style.width);
                Assert.AreEqual(new StyleLength(Length.Percent(66f)), styled.style.height);
            }

            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#styled" });
            }, root => root.Add(styled));
            Authored();

            var target = new UiTargetRef { Id = 0 };
            var switches = new UiSwitches { Show = target.Bit, Invisible = target.Bit };
            var channels = default(UiChannels);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.Opacity), .8f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.MoveX), 10f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.MoveY), 20f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.Scale), 2f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.Rotate), 45f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.WidthPercent), 55f, false);
            UiChannelSlots.Write(ref channels, UiChannelKey.Of(target, UiProperty.HeightPercent), 66f, false);
            yield return Show(switches, channels);
            Animated();

            _panel.ResolveTargetsAgain();
            yield return null;
            yield return null;
            Animated();
            yield return Show(default, default);
            Authored();

            yield return Show(switches, channels);
            Animated();
            _panel.enabled = false;
            Authored();
        }

        [UnityTest]
        public IEnumerator AnimateValueMovesWholeNumberControlsAndGivesBackTheirAuthoredValue()
        {
            var level = new SliderInt(0, 10) { name = "level", value = 3 };
            var count = new IntegerField { name = "count", value = 7 };
            var volume = new Slider(0f, 1f) { name = "volume", value = 0.25f };
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#level" });
                panel.Targets.Add(new UiTarget { Id = 1, Selector = "#count" });
                panel.Targets.Add(new UiTarget { Id = 2, Selector = "#volume" });
            }, root =>
            {
                root.Add(level);
                root.Add(count);
                root.Add(volume);
            });
            var valued = default(UiChannels);
            UiChannelSlots.Write(ref valued, UiChannelKey.Of(new UiTargetRef { Id = 0 }, UiProperty.Value), 6.6f, false);
            UiChannelSlots.Write(ref valued, UiChannelKey.Of(new UiTargetRef { Id = 1 }, UiProperty.Value), 41.4f, false);
            UiChannelSlots.Write(ref valued, UiChannelKey.Of(new UiTargetRef { Id = 2 }, UiProperty.Value), 0.75f, false);
            yield return Show(default, valued);
            Assert.AreEqual(7, level.value, "a Slider Int takes the clip's value, rounded");
            Assert.AreEqual(41, count.value, "an Integer Field takes the clip's value, rounded");
            Assert.AreEqual(0.75f, volume.value, 0.0001f, "a float Slider still takes the exact value");

            yield return Show(default, default);
            Assert.AreEqual(3, level.value, "with no clip on, the Slider Int is back at its authored value");
            Assert.AreEqual(7, count.value, "with no clip on, the Integer Field is back at its authored value");
            Assert.AreEqual(0.25f, volume.value, 0.0001f);
        }

        [UnityTest]
        public IEnumerator AnimateValueRestoresEveryBitOfTheAuthoredInteger()
        {
            var authored = new[]
            {
                int.MinValue, int.MinValue + 1, -16777218, -16777217, -16777216, -16777215, -7, 0, 7,
                16777215, 16777216, 16777217, 16777218, int.MaxValue - 1, int.MaxValue
            };
            var fields = authored.Select((value, id) => new IntegerField { name = "integer" + id, value = value }).ToArray();
            yield return BuildScreen(panel =>
            {
                for (var id = 0; id < fields.Length; id++)
                    panel.Targets.Add(new UiTarget { Id = (byte)id, Selector = "#" + fields[id].name });
            }, root =>
            {
                foreach (var field in fields)
                    root.Add(field);
            });
            var valued = default(UiChannels);
            for (var id = 0; id < fields.Length; id++)
                UiChannelSlots.Write(ref valued, UiChannelKey.Of(new UiTargetRef { Id = (byte)id }, UiProperty.Value), 41.4f, false);
            yield return Show(default, valued);
            foreach (var field in fields)
                Assert.AreEqual(41, field.value);
            yield return Show(default, default);
            for (var id = 0; id < fields.Length; id++)
                Assert.AreEqual(authored[id], fields[id].value, "authored integer target " + id);

            yield return Show(default, valued);
            foreach (var field in fields)
                Assert.AreEqual(41, field.value);
            _panel.enabled = false;
            for (var id = 0; id < fields.Length; id++)
                Assert.AreEqual(authored[id], fields[id].value, "disabled panel authored integer target " + id);
        }

        [UnityTest]
        public IEnumerator PointerAndValueEventsSendCodesAndClicksSendEveryTimelineVerb()
        {
            var zone = new VisualElement { name = "zone" };
            var volume = new Slider(0f, 100f) { name = "volume" };
            var buttons = new[] { "play", "stop", "pause", "resume" }.Select(name => new Button { name = name, text = name }).ToArray();
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#zone" });
                panel.Targets.Add(new UiTarget { Id = 1, Selector = "#volume" });
                panel.Targets.Add(new UiTarget { Id = 2, Selector = "#play" });
                panel.Targets.Add(new UiTarget { Id = 3, Selector = "#stop" });
                panel.Targets.Add(new UiTarget { Id = 4, Selector = "#pause" });
                panel.Targets.Add(new UiTarget { Id = 5, Selector = "#resume" });
                panel.Commands.Add(new UiCommand { TargetId = 0, On = UiCommandEvent.PointerEnter, Do = UiCommandAction.SendToGame, GameCode = 10, GamePayload = 1 });
                panel.Commands.Add(new UiCommand { TargetId = 0, On = UiCommandEvent.PointerLeave, Do = UiCommandAction.SendToGame, GameCode = 11, GamePayload = 2 });
                panel.Commands.Add(new UiCommand { TargetId = 1, On = UiCommandEvent.ValueChanged, Do = UiCommandAction.SendToGame, GameCode = 12 });
                panel.Commands.Add(new UiCommand { TargetId = 2, On = UiCommandEvent.Click, Do = UiCommandAction.PlayTimeline });
                panel.Commands.Add(new UiCommand { TargetId = 3, On = UiCommandEvent.Click, Do = UiCommandAction.StopTimeline });
                panel.Commands.Add(new UiCommand { TargetId = 4, On = UiCommandEvent.Click, Do = UiCommandAction.PauseTimeline });
                panel.Commands.Add(new UiCommand { TargetId = 5, On = UiCommandEvent.Click, Do = UiCommandAction.ResumeTimeline });
            }, root =>
            {
                root.Add(zone);
                root.Add(volume);
                foreach (var button in buttons)
                    root.Add(button);
            });
            Send<PointerEnterEvent>(zone);
            Send<PointerLeaveEvent>(zone);
            volume.value = 42f;
            foreach (var button in buttons)
                Send<ClickEvent>(button);
            Submit(buttons[0]);
            yield return null;
            CollectionAssert.AreEqual(new[] { (10, 1), (11, 2), (12, 42) }, Inbox(), "pointer enter, pointer leave and value changed send their codes; value changed sends the new value");
            var ops = _world.EntityManager.GetBuffer<Tl.Unity.TimelineRequest>(_host).AsNativeArray().ToArray().Select(request => request.Op).ToArray();
            CollectionAssert.AreEqual(new[] { RequestOp.Start, RequestOp.Stop, RequestOp.Pause, RequestOp.Resume, RequestOp.Start }, ops, "each button sends its verb for timeline slot 0; Submit (keyboard or gamepad) on the Play button plays again");
        }

        [UnityTest]
        public IEnumerator ATimelineAssetBindingSurvivesRemovingAnEarlierSlot()
        {
            var inventory = ScriptableObject.CreateInstance<TimelineAsset>();
            var quit = ScriptableObject.CreateInstance<TimelineAsset>();
            try
            {
                var button = new Button { name = "inventory" };
                yield return BuildScreen(panel =>
                {
                    panel.Targets.Add(new UiTarget { Id = 0, Selector = "#inventory" });
                    panel.Commands.Add(new UiCommand { TimelineSlot = 2, TimelineAsset = inventory, HasTimelineAsset = true });
                }, root => root.Add(button));

                var inventoryId = new TlAssetId(5, 6, 7, 8);
                var slots = _world.EntityManager.GetBuffer<UiTimelineSlot>(_host);
                slots.Add(default);
                slots.Add(new UiTimelineSlot { Timeline = new TlTimeline { Asset = inventoryId }, Asset = inventory });
                slots.Add(new UiTimelineSlot { Timeline = new TlTimeline { Asset = new TlAssetId(9, 10, 11, 12) }, Asset = quit });
                Send<ClickEvent>(button);
                var requests = _world.EntityManager.GetBuffer<TimelineRequest>(_host);
                Assert.AreEqual(inventoryId.ToHash128(), requests[0].Asset);

                slots.RemoveAt(1);
                Send<ClickEvent>(button);
                Assert.AreEqual(inventoryId.ToHash128(), requests[1].Asset);

                slots.RemoveAt(1);
                LogAssert.Expect(LogType.Warning, "Tl UI Panel: choose a timeline this screen plays.");
                Send<ClickEvent>(button);
                Assert.AreEqual(2, requests.Length);
            }
            finally
            {
                Object.Destroy(inventory);
                Object.Destroy(quit);
            }
        }

        [UnityTest]
        public IEnumerator UiToolkitComponentsTargetSendAndPlayWithNoTableRows()
        {
            var lamp = new VisualElement { name = "lamp" };
            lamp.AddComponent(new TlTarget { Id = 6 });
            var send = new Button { text = "send" };
            send.AddComponent(new TlSend { Code = 20, Payload = 7 });
            var volume = new Slider(0f, 1f);
            volume.AddComponent(new TlSendValue { Code = 21, Scale = 100f });
            var mute = new Toggle();
            var muteValue = TlSendValue.ScaledByOne();
            muteValue.Code = 22;
            mute.AddComponent(muteValue);
            var card = new VisualElement { name = "card" };
            card.AddComponent(new TlSend { Code = 24, Payload = 3 });
            var row = new VisualElement { name = "row" };
            row.AddComponent(new TlRow { List = 0, Index = 4 });
            var sell = new Button { text = "sell" };
            sell.AddComponent(new TlSend { Code = 23, RowAsPayload = true });
            row.Add(sell);
            var verbs = new[] { UiTimelineVerb.Play, UiTimelineVerb.Stop, UiTimelineVerb.Pause, UiTimelineVerb.Resume, UiTimelineVerb.Restart };
            var verbButtons = verbs.Select(verb =>
            {
                var button = new Button { text = verb.ToString() };
                button.AddComponent(new TlPlay { Timeline = 0, Verb = verb });
                return button;
            }).ToArray();
            yield return BuildScreen(panel => { }, root =>
            {
                root.Add(lamp);
                root.Add(send);
                root.Add(volume);
                root.Add(mute);
                root.Add(card);
                root.Add(row);
                foreach (var button in verbButtons)
                    root.Add(button);
            });
            var rowClicks = 0;
            row.RegisterCallback<ClickEvent>(_ => rowClicks++);
            var bubbledClicks = 0;
            _panel.Root.RegisterCallback<ClickEvent>(_ => bubbledClicks++);
            Assert.AreSame(lamp, _panel.FirstElementOf(6), "a Target component puts its element in that Id with no selector");
            Assert.AreSame(_panel, TlUiPanel.Owning(sell), "a component finds its Tl UI Panel by walking up to the panel root");
            yield return Show(new UiSwitches { Hide = UiIds.BitOf(6) }, default);
            Assert.AreEqual(DisplayStyle.None, lamp.resolvedStyle.display, "a Hide clip on Id 6 hides the element its Target component names");

            Send<ClickEvent>(send);
            volume.value = 0.25f;
            mute.value = true;
            Send<ClickEvent>(sell);
            foreach (var button in verbButtons)
                Send<ClickEvent>(button);
            Assert.IsTrue(card.focusable, "TlSend makes a plain element focusable, so navigation can reach it");
            Submit(card);
            Submit(send);
            Submit(verbButtons[0]);
            yield return null;
            CollectionAssert.AreEqual(new[] { (20, 7), (21, 25), (22, 1), (23, 4), (24, 3), (20, 7) }, Inbox(), "Send sends code and payload; Send Value sends the scaled new value; Row As Payload sends the row index; Submit sends like a click");
            Assert.AreEqual(0, rowClicks, "a TlSend button inside a row stops the click, so the row does not also get it");
            Assert.AreEqual(0, bubbledClicks, "TlSend and TlPlay stop every click they handle at the button");
            var ops = _world.EntityManager.GetBuffer<Tl.Unity.TimelineRequest>(_host).AsNativeArray().ToArray().Select(request => request.Op).ToArray();
            CollectionAssert.AreEqual(new[] { RequestOp.Start, RequestOp.Stop, RequestOp.Pause, RequestOp.Resume, RequestOp.Stop, RequestOp.Start, RequestOp.Start }, ops, "Play components send every verb; Restart is Stop then Start; Submit on Play plays again");
        }

        [UnityTest]
        public IEnumerator WithNoTimelineOnTheDirectorSendStillReachesTheGameAndPlayLogsWhy()
        {
            var heal = new Button { text = "heal" };
            heal.AddComponent(new TlSend { Code = 1 });
            var flash = new Button { text = "flash" };
            flash.AddComponent(new TlPlay { Timeline = 0, Verb = UiTimelineVerb.Play });
            yield return BuildScreen(panel => { }, root =>
            {
                root.Add(heal);
                root.Add(flash);
            });
            _world.EntityManager.RemoveComponent<Tl.Unity.TimelineRequest>(_host);
            Send<ClickEvent>(heal);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Playable Director next to Tl UI Timelines has no timeline"));
            Send<ClickEvent>(flash);
            yield return null;
            CollectionAssert.AreEqual(new[] { (1, 0) }, Inbox(), "Tl UI Timelines with an empty Playable still gets the inbox, so Send reaches the game");
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator EveryComponentAuthoredInUxmlAttachesWithItsAttributesAndActs()
        {
            var screen = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.tl.unity.ui/Tl.Unity.UI.Tests/AuthoredComponents.uxml");
            Assert.IsNotNull(screen, "the test UXML imports");
            yield return BuildScreen(panel =>
            {
                panel.Panel.visualTreeAsset = screen;
                panel.TemplateSlots.Add(screen);
            }, root => root.Q("row").AddComponent(new TlRow { List = 0, Index = 2 }));
            var root = _panel.Root;
            Assert.AreEqual(5, root.Q("title").GetComponent<TlTarget>().Id, "id=\"5\" parses");
            Assert.AreSame(root.Q("title"), _panel.FirstElementOf(5), "a Target authored in UXML puts its element in the Id");
            Assert.AreEqual(1, root.Q("heal").GetComponent<TlSend>().Code);
            Assert.AreEqual(9, root.Q("heal").GetComponent<TlSend>().Payload, "payload=\"9\" parses");
            Assert.AreEqual(3, root.Q("later").GetComponent<TlPlay>().Timeline, "timeline=\"3\" parses (UXML reserves slot, so the field is Timeline)");
            Assert.AreEqual(UiTimelineVerb.Restart, root.Q("flash").GetComponent<TlPlay>().Verb, "verb=\"Restart\" parses into the enum");
            Assert.AreEqual(100f, root.Q("volume").GetComponent<TlSendValue>().Scale, "scale=\"100\" parses");
            Assert.AreEqual(1f, root.Q("mute").GetComponent<TlSendValue>().Scale, "with no scale attribute Send Value starts at 1 through its create-instance method");
            Assert.IsTrue(root.Q("sell").GetComponent<TlSend>().RowAsPayload, "row-as-payload=\"true\" parses");

            yield return Show(new UiSwitches { Hide = UiIds.BitOf(5) }, default);
            Assert.AreEqual(DisplayStyle.None, root.Q("title").resolvedStyle.display);
            Send<ClickEvent>(root.Q("heal"));
            root.Q<Slider>("volume").value = 0.5f;
            root.Q<Toggle>("mute").value = true;
            Send<ClickEvent>(root.Q("sell"));
            Send<ClickEvent>(root.Q("flash"));
            yield return null;
            CollectionAssert.AreEqual(new[] { (1, 9), (4, 50), (5, 1), (6, 2) }, Inbox(), "authored Send, Send Value and Row As Payload reach the inbox");
            var ops = _world.EntityManager.GetBuffer<Tl.Unity.TimelineRequest>(_host).AsNativeArray().ToArray().Select(request => request.Op).ToArray();
            CollectionAssert.AreEqual(new[] { RequestOp.Stop, RequestOp.Start }, ops, "an authored Play with verb Restart stops then starts slot 0");

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("AuthoredComponents is used as an Attach template and has a TlTarget component inside"));
            yield return Show(new UiSwitches { Attach0 = UiIds.BitOf(5) }, default);
            Assert.AreEqual(2, root.Query<Label>("title").ToList().Count, "the template is attached inside the title");
            Assert.AreSame(root.Q("title"), _panel.FirstElementOf(5), "the attached copy's TlTarget adds no element to Id 5");
            LogAssert.NoUnexpectedReceived();
        }
#endif

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator AListViewUsesUiToolkitsOwnSelectionSubmitAndDragAndSendsRowsToTheGame()
        {
            var rowTemplate = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.tl.unity.ui/Tl.Unity.UI.Tests/TestRow.uxml");
            var rows = ScriptableObject.CreateInstance<TlUiAssetRows>();
            for (var row = 0; row < 4; row++)
                rows.Items.Add(ScriptableObject.CreateInstance<UiTestSettings>());
            var view = new ListView { name = "list", fixedItemHeight = 40 };
            view.style.width = 300;
            view.style.height = 240;
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#list" });
                panel.Lists.Add(new UiListBinding { TargetId = 0, Rows = rows, RowTemplate = rowTemplate, ClickCode = 30, SelectCode = 31, DragCode = 32 });
            }, root => root.Add(view));
            yield return null;
            var rowElements = view.Query<TemplateContainer>().ToList().Where(row => row.HasComponent<TlRow>()).OrderBy(row => row.GetComponent<TlRow>().Index).ToList();
            Assert.AreEqual(4, rowElements.Count, "the ListView binds a row per asset");
            Assert.IsTrue(view.reorderable, "a Drag Code turns on UI Toolkit's own reordering drag");

            Send<ClickEvent>(rowElements[1]);
            view.SetSelection(2);
            Submit(view);
            view.SetSelection(0);
            var from = rowElements[0].worldBound.center;
            var onto = rowElements[2].worldBound.center;
            SendPointer<PointerDownEvent>(rowElements[0], EventType.MouseDown, from);
            SendPointer<PointerMoveEvent>(rowElements[0], EventType.MouseDrag, onto);
            SendPointer<PointerUpEvent>(rowElements[0], EventType.MouseUp, onto);
            yield return null;
            var sent = InboxWithTargets();
            Debug.Log("ListView inbox: " + string.Join(", ", sent));
            CollectionAssert.AreEqual(new[] { (30, 1, -1), (31, 2, -1), (30, 2, -1), (31, 0, -1), (32, 0, 2) }, sent,
                "a click chooses a row; a selection change sends the selected row; Submit chooses the selected row; UI Toolkit's drag of row 0 onto row 2 sends the drag code and leaves the rows as they were");
            Assert.AreSame(rows.Items[0], rowElements[0].dataSource, "the ListView did not reorder the rows itself: the game decides");
        }

        [UnityTest]
        public IEnumerator ClosingAScreenReleasesTheComponentsOfItsRowsAtOnce()
        {
            var rowTemplate = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.tl.unity.ui/Tl.Unity.UI.Tests/TestRow.uxml");
            var rows = ScriptableObject.CreateInstance<TlUiAssetRows>();
            for (var row = 0; row < 3; row++)
                rows.Items.Add(ScriptableObject.CreateInstance<UiTestSettings>());
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 0, Selector = "#dragRows" });
                panel.Lists.Add(new UiListBinding { TargetId = 0, Rows = rows, RowTemplate = rowTemplate, ClickCode = 30, DragCode = 32 });
            }, root => root.Add(new VisualElement { name = "dragRows" }));
            yield return null;
            var shown = new List<VisualElement>(_panel.RowElementsOf(0));
            Assert.AreEqual(3, shown.Count, "one row per asset");
            Assert.IsTrue(shown.All(row => row.HasComponent<TlRow>() && row.HasComponent<TlRowDrag>()), "a list with a Drag Code makes rows that can be dragged");

            _panel.enabled = false;
            Assert.IsTrue(shown.All(row => row.hierarchy.parent == null), "closing the screen takes its rows out of the layout");
            Assert.IsFalse(shown.Any(row => row.HasComponent<TlRow>() || row.HasComponent<TlRowDrag>()), "and gives their components back then, not when the garbage collector finds the rows during a later screen");
            yield return null;

            _panel.enabled = true;
            var reopenDeadline = Time.realtimeSinceStartup + 10f;
            while ((_panel.RowElementsOf(0) == null || _panel.RowElementsOf(0).Count < 3) && Time.realtimeSinceStartup < reopenDeadline)
                yield return null;
            var reopened = new List<VisualElement>(_panel.RowElementsOf(0));
            Assert.AreEqual(3, reopened.Count, "opening the screen again makes its rows again");
            Assert.IsTrue(reopened.All(row => row.HasComponent<TlRow>() && row.HasComponent<TlRowDrag>()), "and they can be dragged");
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator AssetRowsTrackSameCountGameReorderAndReplacementInBothLists()
        {
            var rowTemplate = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Packages/com.tl.unity.ui/Tl.Unity.UI.Tests/TestRow.uxml");
            Assert.IsNotNull(rowTemplate);
            var rows = ScriptableObject.CreateInstance<TlUiAssetRows>();
            var assets = new ScriptableObject[4];
            for (var i = 0; i < assets.Length; i++)
                assets[i] = ScriptableObject.CreateInstance<UiTestSettings>();
            rows.Items.AddRange(new[] { assets[0], assets[1], assets[2] });
            var container = new VisualElement { name = "assetContainer" };
            var list = new ListView { name = "assetList", fixedItemHeight = 40 };
            list.style.width = 300;
            list.style.height = 240;

            try
            {
                yield return BuildScreen(panel =>
                {
                    panel.Targets.Add(new UiTarget { Id = 0, Selector = "#assetContainer" });
                    panel.Targets.Add(new UiTarget { Id = 1, Selector = "#assetList" });
                    panel.Lists.Add(new UiListBinding { TargetId = 0, Rows = rows, RowTemplate = rowTemplate, ClickCode = 30 });
                    panel.Lists.Add(new UiListBinding { TargetId = 1, Rows = rows, RowTemplate = rowTemplate, ClickCode = 31 });
                }, root =>
                {
                    root.Add(container);
                    root.Add(list);
                });
                yield return null;
                CheckBindings("initial");
                var version = rows.CountVersion;
                var originalContainerRows = VisibleRows(container);

                rows.Items[0] = assets[2];
                rows.Items[2] = assets[0];
                yield return null;
                yield return null;
                CheckBindings("same-count reorder");
                Assert.AreEqual(version, rows.CountVersion, "same count deliberately keeps CountVersion unchanged");
                CollectionAssert.AreEqual(originalContainerRows, VisibleRows(container), "regular rows are reused");
                Send<ClickEvent>(VisibleRows(container)[0]);
                Send<ClickEvent>(VirtualRow(0, "reordered click"));
                yield return null;
                CollectionAssert.AreEqual(new[] { (30, 0), (31, 0) }, Inbox(), "visible row at index zero sends index zero");
                version = rows.CountVersion;

                rows.Items[1] = assets[3];
                yield return null;
                yield return null;
                CheckBindings("same-count asset replacement");
                Assert.AreEqual(version, rows.CountVersion);
                version = rows.CountVersion;

                rows.Items = new List<ScriptableObject> { assets[0], assets[3], assets[2] };
                yield return null;
                yield return null;
                Assert.AreSame(rows.Items, list.itemsSource, "the ListView must use the current list instance");
                CheckBindings("same-count list replacement");
                Assert.AreEqual(version, rows.CountVersion);
                version = rows.CountVersion;
                yield return null;
                Assert.AreEqual(version, rows.CountVersion, "unchanged rows keep a stable version");

                var callbackRan = false;
                System.Action sourceChanged = () =>
                {
                    if (callbackRan || !ReferenceEquals(list.itemsSource, rows.Items))
                        return;
                    callbackRan = true;
                    rows.Items[0] = assets[1];
                };
                list.itemsSourceChanged += sourceChanged;
                try
                {
                    _panel.ResolveTargetsAgain();
                    yield return null;
                    yield return null;
                    yield return null;
                    Assert.IsTrue(callbackRan, "source reassignment actually invoked the callback");
                    CheckBindings("same-count mutation in source-change callback");
                }
                finally { list.itemsSourceChanged -= sourceChanged; }

                rows.Items.Add(assets[1]);
                yield return null;
                yield return null;
                CheckBindings("growth");
                rows.Items.RemoveAt(3);
                yield return null;
                yield return null;
                CheckBindings("shrink");
            }
            finally
            {
                if (_screen != null)
                    _screen.SetActive(false);
                foreach (var asset in assets)
                    Object.Destroy(asset);
                Object.Destroy(rows);
            }

            List<TemplateContainer> VisibleRows(VisualElement target) => target.Query<TemplateContainer>().ToList()
                .Where(row => row.HasComponent<TlRow>() && row.resolvedStyle.display != DisplayStyle.None)
                .OrderBy(row => row.GetComponent<TlRow>().Index).ToList();

            TemplateContainer VirtualRow(int index, string stage)
            {
                var root = list.GetRootElementForIndex(index);
                Assert.IsNotNull(root, stage + ": missing realized ListView index " + index);
                var row = root as TemplateContainer;
                if (row == null || !row.HasComponent<TlRow>())
                    row = root.Query<TemplateContainer>().ToList()
                        .SingleOrDefault(item => item.HasComponent<TlRow>() && item.GetComponent<TlRow>().Index == index);
                Assert.IsNotNull(row, stage + ": missing bound row at " + index);
                for (var element = (VisualElement)row; element != null && element != list; element = element.hierarchy.parent)
                    Assert.AreNotEqual(DisplayStyle.None, element.resolvedStyle.display, stage + ": recycled wrapper is hidden");
                Assert.AreEqual(index, row.GetComponent<TlRow>().Index, stage + ": virtual row index");
                return row;
            }

            void CheckBindings(string stage)
            {
                var visible = VisibleRows(container);
                Assert.AreEqual(rows.Items.Count, visible.Count, stage + ": regular row count");
                Assert.AreSame(rows.Items, list.itemsSource, stage + ": current ListView source");
                for (var index = 0; index < visible.Count; index++)
                {
                    Assert.AreEqual(index, visible[index].GetComponent<TlRow>().Index, stage + ": regular row index");
                    Assert.AreSame(rows.Items[index], visible[index].dataSource, stage + ": container source at " + index);
                    Assert.AreSame(rows.Items[index], VirtualRow(index, stage).dataSource, stage + ": virtual source at " + index);
                }
            }
        }
#endif

        [UnityTest]
        public IEnumerator AGameSystemRaisesASignalAndTheSignalsTablePlaysAUiTimelineAndSendsACode()
        {
            var invoked = 0;
            yield return BuildScreen(panel =>
            {
                var levelUp = new UiSignalReaction { Code = 7, Do = UiCommandAction.RestartTimeline, TimelineSlot = 0 };
                levelUp.OnSignal.AddListener(() => invoked++);
                panel.Signals.Add(levelUp);
                panel.Signals.Add(new UiSignalReaction { Code = 8, Do = UiCommandAction.SendToGame, GameCode = 40 });
            }, root => { });
            var gameplay = _world.EntityManager.CreateEntity();
            var signals = _world.EntityManager.AddBuffer<TimelineEvent<UiSignal>>(gameplay);
            signals.Raise(7);
            signals.Raise(8);
            yield return null;
            yield return null;
            var ops = _world.EntityManager.GetBuffer<Tl.Unity.TimelineRequest>(_host).AsNativeArray().ToArray().Select(request => request.Op).ToArray();
            CollectionAssert.AreEqual(new[] { RequestOp.Stop, RequestOp.Start }, ops, "signal 7 from a game system restarts UI timeline slot 0");
            CollectionAssert.AreEqual(new[] { (40, 8) }, Inbox(), "signal 8 sends code 40 with the signal code as payload");
            Assert.AreEqual(1, invoked, "On Signal runs too");
            Assert.AreEqual(0, _world.EntityManager.GetBuffer<TimelineEvent<UiSignal>>(gameplay).Length, "the panel drains the game's signal buffer");
        }

        [UnityTest]
        public IEnumerator SignalsAndFocusSurviveTwoFixedTicksBeforeThePanelUpdates()
        {
            var button = new Button { name = "focus", text = "Focus" };
            var codes = new List<int>();
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 1, Selector = "#focus" });
                foreach (var code in new[] { 9, 10 })
                {
                    var reaction = new UiSignalReaction { Code = code, Do = UiCommandAction.InvokeEvent };
                    reaction.OnSignal.AddListener(() => codes.Add(code));
                    panel.Signals.Add(reaction);
                }
            }, root => root.Add(button));

            var manager = _world.EntityManager;
            manager.AddBuffer<Tl.Unity.Playback>(_host);
            manager.AddBuffer<TimelineEvent<UiSignal>>(_host);
            manager.AddBuffer<TimelineEvent<UiFocus>>(_host);
            var fixedStepSystems = DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default)
                .Where(type => type.Assembly == typeof(TlUiPanel).Assembly &&
                    System.Attribute.GetCustomAttributes(type, typeof(UpdateInGroupAttribute))
                        .Cast<UpdateInGroupAttribute>().Any(group => group.GroupType == typeof(FixedStepSimulationSystemGroup)))
                .Select(type => _world.CreateSystem(type)).ToArray();

            foreach (var system in fixedStepSystems)
                system.Update(_world.Unmanaged);
            manager.GetBuffer<TimelineEvent<UiSignal>>(_host).Raise(9);
            manager.GetBuffer<TimelineEvent<UiFocus>>(_host).Add(new TimelineEvent<UiFocus>
            {
                Record = new EventRecord<UiFocus>(default, 0, 0, new UiFocus { Id = 1 })
            });
            foreach (var system in fixedStepSystems)
                system.Update(_world.Unmanaged);
            manager.GetBuffer<TimelineEvent<UiSignal>>(_host).Clear();
            manager.GetBuffer<TimelineEvent<UiFocus>>(_host).Clear();
            manager.GetBuffer<TimelineEvent<UiSignal>>(_host).Raise(10);

            yield return null;
            yield return null;
            CollectionAssert.AreEqual(new[] { 9, 10 }, codes);
            Assert.AreSame(button, button.focusController.focusedElement);
        }

        [UnityTest]
        public IEnumerator APanelWithoutAMatchingSignalDoesNotConsumeItFromAnotherPanel()
        {
            var firstInvoked = 0;
            yield return BuildScreen(panel =>
            {
                var shared = new UiSignalReaction { Code = 10 };
                shared.OnSignal.AddListener(() => firstInvoked++);
                panel.Signals.Add(shared);
            }, root => { });
            var second = new GameObject("Second screen");
            try
            {
                second.SetActive(false);
                var renderer = second.AddComponent<PanelRenderer>();
                renderer.panelSettings = PanelSettingsWithEmptyTheme();
                var panel = second.AddComponent<TlUiPanel>();
                panel.Panel = renderer;
                panel.Bind(_world);
                var invoked = 0;
                var reaction = new UiSignalReaction { Code = 9, Do = UiCommandAction.InvokeEvent };
                reaction.OnSignal.AddListener(() => invoked++);
                panel.Signals.Add(reaction);
                var shared = new UiSignalReaction { Code = 10 };
                shared.OnSignal.AddListener(() => invoked++);
                panel.Signals.Add(shared);
                second.SetActive(true);
                yield return null;
                yield return null;
                Assert.IsNotNull(panel.Root);

                var signals = _world.EntityManager.AddBuffer<TimelineEvent<UiSignal>>(_host);
                signals.Raise(9);
                signals.Raise(10);
                yield return null;
                yield return null;
                Assert.AreEqual(1, firstInvoked);
                Assert.AreEqual(2, invoked);
                Assert.AreEqual(0, _world.EntityManager.GetBuffer<TimelineEvent<UiSignal>>(_host).Length);
            }
            finally
            {
                Object.Destroy(second);
            }
        }

        static EntityQuery[] Queries(TlUiPanel panel, TestSettingsView view, TestBufferRows rows) => new[]
        {
            Query(panel, "_switchesQuery"), Query(panel, "_channelsQuery"), Query(panel, "_signalsQuery"),
            Query(panel, "_focusQuery"), Query(panel, "_hostsQuery"), Query(view, "_singletonQuery"), Query(rows, "_ownerQuery")
        };

        [UnityTest]
        public IEnumerator CancelledScreensCanSendCommandsWithoutOwningQueries()
        {
            _world = new World("Persistent UI");
            var manager = _world.EntityManager;
            _host = manager.CreateEntity();
            manager.AddBuffer<UiCommandInbox>(_host);
            manager.AddBuffer<UiTimelineSlot>(_host).Add(new UiTimelineSlot { Timeline = new TlTimeline { Asset = new TlAssetId(1, 2, 3, 4) } });
            manager.AddBuffer<TimelineRequest>(_host);
            for (var cycle = 0; cycle < 3; cycle++)
            {
                _screen = new GameObject("Cancelled screen");
                _screen.SetActive(false);
                var panel = _screen.AddComponent<TlUiPanel>();
                var view = _screen.AddComponent<TestSettingsView>();
                var rows = _screen.AddComponent<TestBufferRows>();
                panel.Bind(_world);
                view.Bind(_world);
                rows.Bind(_world);
                Assert.AreSame(_world, panel.BoundWorld);
                Assert.AreSame(_world, view.BoundWorld);
                Assert.AreSame(_world, rows.BoundWorld);
                CollectionAssert.AreEqual(new EntityQuery[7], Queries(panel, view, rows));
                panel.SendToGame(10 + cycle, 0, 0);
                panel.RequestTimeline(UiTimelineVerb.Play, 0);
                Assert.AreEqual(10 + cycle, manager.GetBuffer<UiCommandInbox>(_host)[cycle].Code);
                Assert.AreEqual(cycle + 1, manager.GetBuffer<TimelineRequest>(_host).Length);
                CollectionAssert.AreEqual(new EntityQuery[7], Queries(panel, view, rows));
                Object.Destroy(_screen);
                yield return null;
                Assert.IsTrue(_screen == null);
                Assert.IsTrue(manager.Exists(_host));
            }
        }

        [UnityTest]
        public IEnumerator ScreenQueriesSurviveReuseAndReleaseOnTeardown()
        {
            using var first = new World("Persistent UI");
            var second = new World("Replacement UI");
            try
            {
                for (var cycle = 0; cycle < 3; cycle++)
                {
                    _screen = new GameObject("Bound screen");
                    if (cycle != 0)
                        _screen.SetActive(false);
                    var panel = _screen.AddComponent<TlUiPanel>();
                    var view = _screen.AddComponent<TestSettingsView>();
                    var rows = _screen.AddComponent<TestBufferRows>();
                    void BindAll(World world)
                    {
                        panel.Bind(world);
                        view.Bind(world);
                        rows.Bind(world);
                    }

                    BindAll(first);
                    if (cycle != 0)
                    {
                        using (var expired = new World("Cancelled UI"))
                            BindAll(expired);
                        BindAll(second);
                        BindAll(first);
                        CollectionAssert.AreEqual(new EntityQuery[7], Queries(panel, view, rows));
                        _screen.SetActive(true);
                    }
                    var initial = Queries(panel, view, rows);
                    foreach (var query in initial)
                        Assert.IsTrue(first.EntityManager.IsQueryValid(query));
                    for (var index = 0; index < 10; index++)
                        BindAll(first);
                    _screen.SetActive(false);
                    _screen.SetActive(true);
                    CollectionAssert.AreEqual(initial, Queries(panel, view, rows));
                    BindAll(second);
                    foreach (var query in initial)
                        Assert.IsFalse(first.EntityManager.IsQueryValid(query));
                    var current = Queries(panel, view, rows);
                    foreach (var query in current)
                        Assert.IsTrue(second.EntityManager.IsQueryValid(query));
                    if (cycle == 2)
                        second.Dispose();
                    Object.Destroy(_screen);
                    yield return null;
                    if (second.IsCreated)
                        foreach (var query in current)
                            Assert.IsFalse(second.EntityManager.IsQueryValid(query));
                }
            }
            finally
            {
                if (second.IsCreated)
                    second.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator EntityViewsHiddenBeforeAwakeLeaveNoQuery() => HideBeforeAwake(true);

        [UnityTest]
        public IEnumerator EntityReadoutsHiddenBeforeAwakeLeaveNoQuery() => HideBeforeAwake(false);

        IEnumerator HideBeforeAwake(bool checkViews)
        {
            var world = World.DefaultGameObjectInjectionWorld;
            Assert.IsNotNull(world);
            var holder = new GameObject("Holder");
            holder.SetActive(false);
            var template = new GameObject("Template");
            template.transform.SetParent(holder.transform);
            template.AddComponent<BindThenHide>();
            template.AddComponent<TestEntityViews>();
            template.AddComponent<TestHudView>();
            _screen = Object.Instantiate(template);
            Object.Destroy(holder);
            var views = _screen.GetComponent<TestEntityViews>();
            var readout = _screen.GetComponent<TestHudView>();
            Assert.IsFalse(_screen.activeSelf);
            Assert.IsFalse(views.didAwake);
            Assert.IsFalse(readout.didAwake);
            Assert.AreSame(world, views.BoundWorld);
            Assert.AreSame(world, readout.BoundWorld);
            var query = checkViews ? Query(views, "_entityQuery") : Query(readout, "_query");
            Object.Destroy(_screen);
            yield return null;
            Assert.IsTrue(_screen == null);
            Assert.IsTrue(world.IsCreated);
            Assert.IsFalse(world.EntityManager.IsQueryValid(query));
        }

        [UnityTest]
        public IEnumerator CancelledEntityViewsAndReadoutsLeaveNoQueries()
        {
            _world = new World("Persistent UI");
            _screen = new GameObject("Cancelled views");
            _screen.SetActive(false);
            var views = _screen.AddComponent<TestEntityViews>();
            var readout = _screen.AddComponent<TestHudView>();
            using (var temporary = new World("Temporary UI"))
            {
                views.Bind(temporary);
                readout.Bind(temporary);
                Assert.AreEqual(default(EntityQuery), Query(views, "_entityQuery"));
                Assert.AreEqual(default(EntityQuery), Query(readout, "_query"));
            }
            views.Bind(_world);
            readout.Bind(_world);
            Assert.AreSame(_world, views.BoundWorld);
            Assert.AreSame(_world, readout.BoundWorld);
            Assert.AreEqual(default(EntityQuery), Query(views, "_entityQuery"));
            Assert.AreEqual(default(EntityQuery), Query(readout, "_query"));
            Object.Destroy(_screen);
            yield return null;
            Assert.IsTrue(_screen == null);
            Assert.IsTrue(_world.IsCreated);
        }

        [UnityTest]
        public IEnumerator EntityViewsAndReadoutsReleaseQueriesAcrossWorldsAndDestruction()
        {
            _world = new World("Persistent UI");
            for (var cycle = 0; cycle < 2; cycle++)
            {
                _screen = new GameObject("Entity views");
                _screen.SetActive(false);
                var views = _screen.AddComponent<TestEntityViews>();
                var readout = _screen.AddComponent<TestHudView>();
                var target = _world.EntityManager.CreateEntity(typeof(TestHudData));
                _world.EntityManager.SetComponentData(target, new TestHudData { Health = 23 });
                views.Bind(_world);
                readout.Target = target;
                readout.Bind(_world);
                _screen.SetActive(true);
                yield return null;
                yield return null;
                Assert.AreEqual(target, readout.Target);
                Assert.IsTrue(readout.HasValue);
                Assert.AreEqual(23, readout.Shown.Health);
                var viewQuery = Query(views, "_entityQuery");
                var readQuery = Query(readout, "_query");
                Assert.IsTrue(_world.EntityManager.IsQueryValid(viewQuery));
                Assert.IsTrue(_world.EntityManager.IsQueryValid(readQuery));
                views.Bind(_world);
                readout.Bind(_world);
                _screen.SetActive(false);
                _screen.SetActive(true);
                Assert.AreEqual(viewQuery, Query(views, "_entityQuery"));
                Assert.AreEqual(readQuery, Query(readout, "_query"));
                Assert.AreEqual(target, readout.Target);
                using (var other = new World("Replacement UI"))
                {
                    if (cycle == 1)
                        _screen.SetActive(false);
                    views.Bind(other);
                    readout.Bind(other);
                    Assert.IsFalse(_world.EntityManager.IsQueryValid(viewQuery));
                    Assert.IsFalse(_world.EntityManager.IsQueryValid(readQuery));
                    Assert.AreEqual(Entity.Null, readout.Target);
                    viewQuery = Query(views, "_entityQuery");
                    readQuery = Query(readout, "_query");
                    Assert.IsTrue(other.EntityManager.IsQueryValid(viewQuery));
                    Assert.IsTrue(other.EntityManager.IsQueryValid(readQuery));
                    if (cycle == 0)
                    {
                        views.Bind(_world);
                        readout.Bind(_world);
                        Assert.IsFalse(other.EntityManager.IsQueryValid(viewQuery));
                        Assert.IsFalse(other.EntityManager.IsQueryValid(readQuery));
                        viewQuery = Query(views, "_entityQuery");
                        readQuery = Query(readout, "_query");
                        Assert.IsTrue(_world.EntityManager.IsQueryValid(viewQuery));
                        Assert.IsTrue(_world.EntityManager.IsQueryValid(readQuery));
                    }
                }
                _screen.SetActive(false);
                Object.Destroy(_screen);
                yield return null;
                Assert.IsTrue(_screen == null);
                if (cycle == 0)
                {
                    Assert.IsFalse(_world.EntityManager.IsQueryValid(viewQuery));
                    Assert.IsFalse(_world.EntityManager.IsQueryValid(readQuery));
                }
            }
        }

        [UnityTest]
        public IEnumerator CustomAwakeStillShowsDataAndTheSelectedBuffer()
        {
            _world = new World("Custom initialization");
            var manager = _world.EntityManager;
            var settings = manager.CreateEntity(typeof(TestSettingsData));
            manager.SetComponentData(settings, new TestSettingsData { Coins = 5 });
            manager.AddBuffer<TestBufferRow>(manager.CreateEntity()).Add(new TestBufferRow { Count = 2 });
            var selected = manager.CreateEntity();
            manager.AddBuffer<TestBufferRow>(selected).Add(new TestBufferRow { Count = 7 });
            _screen = new GameObject("Custom views");
            _screen.SetActive(false);
            var view = _screen.AddComponent<CustomSettingsView>();
            var rows = _screen.AddComponent<CustomBufferRows>();
            view.Bind(_world);
            rows.Bind(_world);
            rows.Target = selected;
            var entities = _screen.AddComponent<CustomEntityViews>();
            var hud = _screen.AddComponent<CustomHudView>();
            var player = manager.CreateEntity(typeof(TestHudData));
            manager.SetComponentData(player, new TestHudData { Health = 13 });
            entities.Bind(_world);
            hud.Target = player;
            hud.Bind(_world);
            _screen.SetActive(true);
            yield return null;
            yield return null;
            Assert.AreEqual(13, hud.Shown.Health);
            var entityQuery = Query(entities, "_entityQuery");
            var hudQuery = Query(hud, "_query");
            Assert.IsTrue(manager.IsQueryValid(entityQuery));
            Assert.IsTrue(manager.IsQueryValid(hudQuery));
            Assert.AreEqual(5, view.Shown.Coins);
            Assert.AreEqual(selected, rows.Target);
            Assert.AreEqual(1, rows.Items.Count);
            Assert.AreEqual(7, ((TlUiValue<TestBufferRow>)rows.Items[0]).Value.Count);
            var dataQuery = Query(view, "_singletonQuery");
            var rowsQuery = Query(rows, "_ownerQuery");
            Assert.IsTrue(manager.IsQueryValid(dataQuery));
            Assert.IsTrue(manager.IsQueryValid(rowsQuery));
            Object.Destroy(_screen);
            yield return null;
            Assert.IsFalse(manager.IsQueryValid(entityQuery));
            Assert.IsFalse(manager.IsQueryValid(hudQuery));
            Assert.IsFalse(manager.IsQueryValid(dataQuery));
            Assert.IsFalse(manager.IsQueryValid(rowsQuery));
        }

        static EntityQuery Query(object owner, string name)
        {
            for (var type = owner.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (field != null)
                    return (EntityQuery)field.GetValue(owner);
            }
            throw new System.MissingFieldException(name);
        }

        [UnityTest]
        public IEnumerator RebindingInsideASignalEndsTheOldBatch()
        {
            using var destination = new World("Next screen");
            var manager = destination.EntityManager;
            var host = manager.CreateEntity(typeof(UiTimelineSlot), typeof(UiCommandInbox));
            manager.AddBuffer<TimelineEvent<UiSignal>>(host);
            yield return BuildScreen(panel =>
            {
                var change = new UiSignalReaction { Code = 9, Do = UiCommandAction.InvokeEvent };
                change.OnSignal.AddListener(() => panel.Bind(destination));
                panel.Signals.Add(change);
                panel.Signals.Add(new UiSignalReaction { Code = 10, Do = UiCommandAction.SendToGame, GameCode = 53 });
            }, root => { });
            var signals = _world.EntityManager.AddBuffer<TimelineEvent<UiSignal>>(_host);
            signals.Raise(9);
            signals.Raise(10);
            yield return null;
            yield return null;
            Assert.AreEqual(0, manager.GetBuffer<UiCommandInbox>(host).Length);
            manager.GetBuffer<TimelineEvent<UiSignal>>(host).Raise(10);
            yield return null;
            yield return null;
            var inbox = manager.GetBuffer<UiCommandInbox>(host);
            Assert.AreEqual(1, inbox.Length);
            Assert.AreEqual(53, inbox[0].Code);
        }

        [UnityTest]
        public IEnumerator DisablingDuringASignalEndsEvenAnImmediatelyRestartedBatch()
        {
            var calls = 0;
            yield return BuildScreen(panel =>
            {
                var disable = new UiSignalReaction { Code = 9, Do = UiCommandAction.InvokeEvent };
                disable.OnSignal.AddListener(() =>
                {
                    panel.enabled = false;
                    panel.enabled = true;
                });
                panel.Signals.Add(disable);
                var next = new UiSignalReaction { Code = 10, Do = UiCommandAction.InvokeEvent };
                next.OnSignal.AddListener(() => calls++);
                panel.Signals.Add(next);
            }, root => { });
            var signals = _world.EntityManager.AddBuffer<TimelineEvent<UiSignal>>(_host);
            signals.Raise(9);
            signals.Raise(10);
            yield return null;
            yield return null;
            Assert.AreEqual(0, calls);
            _world.EntityManager.GetBuffer<TimelineEvent<UiSignal>>(_host).Raise(10);
            yield return null;
            yield return null;
            Assert.AreEqual(1, calls);
        }

        [UnityTest]
        public IEnumerator CachedScreenCommandsRespectHostEligibility()
        {
            yield return BuildScreen(panel => { }, root => { });
            var manager = _world.EntityManager;
            var scene = manager.CreateEntity(typeof(SubSceneReference));
            var section = manager.CreateEntity(typeof(SceneEntityReference));
            manager.SetComponentData(section, new SceneEntityReference { SceneEntity = scene });
            manager.AddSharedComponent(_host, new SceneTag { SceneEntity = section });
            var screen = new GameObject("Screen timelines");
            screen.SetActive(false);
            try
            {
                _panel.ScreenTimelines = screen.AddComponent<SubScene>();
                manager.SetComponentData(scene, new SubSceneReference { SubScene = _panel.ScreenTimelines });
                _panel.SendToGame(1, 0, 0);
                Assert.AreEqual(1, Inbox().Count);
                void Reject()
                {
                    LogAssert.Expect(LogType.Warning, "Tl UI Panel: no single Tl UI Timelines object is available for this screen.");
                    _panel.SendToGame(2, 0, 0);
                }
                manager.SetEnabled(_host, false);
                Reject();
                Reject();
                Assert.AreEqual(1, Inbox().Count);
                manager.SetEnabled(_host, true);
                _panel.SendToGame(3, 0, 0);
                Assert.AreEqual(2, Inbox().Count);
                manager.RemoveComponent<UiCommandInbox>(_host);
                Reject();
                manager.AddBuffer<UiCommandInbox>(_host);
                _panel.SendToGame(4, 0, 0);
                manager.RemoveComponent<SceneTag>(_host);
                Reject();
                Assert.AreEqual(1, Inbox().Count);
            }
            finally
            {
                Object.Destroy(screen);
            }
        }

        [Test]
        public void BufferTargetsRequireReselectionEvenWhenEntityHandlesMatch()
        {
            var first = new World("A");
            World second = null;
            try
            {
                second = new World("B");
                var a = first.EntityManager.CreateEntity(typeof(TestBufferRow));
                var b = second.EntityManager.CreateEntity(typeof(TestBufferRow));
                first.EntityManager.GetBuffer<TestBufferRow>(a).Add(new TestBufferRow { Count = 4 });
                second.EntityManager.GetBuffer<TestBufferRow>(b).Add(new TestBufferRow { Count = 7 });
                _screen = new GameObject("Targeted rows");
                var rows = _screen.AddComponent<TestBufferRows>();
                rows.Bind(first);
                rows.Target = a;
                rows.RefreshRows();
                Assert.AreEqual(a, rows.Target);
                Assert.AreEqual(4, ((TlUiValue<TestBufferRow>)rows.Items[0]).Value.Count);
                rows.Bind(second);
                Assert.AreEqual(Entity.Null, rows.Target);
                Assert.AreEqual(0, rows.Items.Count);
                rows.RefreshRows();
                Assert.AreEqual(0, rows.Items.Count);

                rows.Bind(first);
                rows.Target = b;
                Assert.AreEqual(b, rows.Target);
                rows.Bind(second);
                Assert.AreEqual(Entity.Null, rows.Target);
                rows.RefreshRows();
                Assert.AreEqual(0, rows.Items.Count);
                rows.Target = b;
                rows.RefreshRows();
                Assert.AreEqual(7, ((TlUiValue<TestBufferRow>)rows.Items[0]).Value.Count);
                using var third = new World("Automatic");
                using (new World.ActiveWorldScope(first))
                {
                    second.Dispose();
                    rows.RefreshRows();
                    Assert.AreEqual(0, rows.Items.Count);
                    var cleared = rows.CountVersion;
                    rows.RefreshRows();
                    Assert.AreEqual(cleared, rows.CountVersion);
                    Assert.AreSame(first, rows.BoundWorld);
                    rows.RefreshRows();
                    Assert.AreEqual(0, rows.Items.Count);
                    rows.Target = Entity.Null;
                    rows.RefreshRows();
                    Assert.AreEqual(1, rows.Items.Count);
                    var owner = third.EntityManager.CreateEntity(typeof(TestBufferRow));
                    third.EntityManager.GetBuffer<TestBufferRow>(owner).Add(new TestBufferRow { Count = 8 });
                }
                using var recovery = new World.ActiveWorldScope(third);
                first.Dispose();
                rows.RefreshRows();
                Assert.AreEqual(8, ((TlUiValue<TestBufferRow>)rows.Items[0]).Value.Count);
            }
            finally
            {
                if (first.IsCreated)
                    first.Dispose();
                if (second != null && second.IsCreated)
                    second.Dispose();
            }
        }

        [Test]
        public void ABufferListClearsWhenItsOnlyDefaultSourceDisappears()
        {
            using var world = new World("Buffer rows test");
            var manager = world.EntityManager;
            var source = manager.CreateEntity();
            manager.AddBuffer<TestBufferRow>(source).Add(new TestBufferRow { Count = 4 });
            var screen = new GameObject("Buffer rows");
            try
            {
                var rows = screen.AddComponent<TestBufferRows>();
                rows.Bind(world);
                rows.RefreshRows();
                Assert.AreEqual(1, rows.Items.Count);
                var version = rows.CountVersion;
                manager.DestroyEntity(source);

                rows.RefreshRows();
                Assert.AreEqual(0, rows.Items.Count);
                Assert.AreEqual(version + 1, rows.CountVersion);
                rows.RefreshRows();
                Assert.AreEqual(version + 1, rows.CountVersion);
            }
            finally
            {
                Object.Destroy(screen);
            }
        }

        struct SettingsFields
        {
            public int Volume;
            public float Brightness;
        }

        struct NestedSettingsData
        {
            public SettingsFields Settings;
            public int Other;
        }

        [Test]
        public void TwoWayWriteBackKeepsTheGamesChangesToSiblingFields()
        {
            var prior = new NestedSettingsData { Settings = new SettingsFields { Volume = 10, Brightness = 50f }, Other = 1 };
            var ui = prior;
            ui.Settings.Volume = 20;
            var game = prior;
            game.Settings.Brightness = System.BitConverter.Int32BitsToSingle(unchecked((int)0x7FC01234));
            game.Other = 2;

            var merged = UiFields<NestedSettingsData>.TakeChangedFields(game, ui, prior);

            Assert.AreEqual(20, merged.Settings.Volume);
            Assert.AreEqual(0x7FC01234, System.BitConverter.SingleToInt32Bits(merged.Settings.Brightness));
            Assert.AreEqual(2, merged.Other);
            Assert.AreEqual(2, UiFields<NestedSettingsData>.Count);
        }

        [UnityTest]
        public IEnumerator ATwoWayBindingWritesAnEcsSingletonBackThroughTlUiData()
        {
            TestSettingsView view = null;
            Entity settings = Entity.Null;
            var volume = new Slider(0f, 1f) { name = "volume" };
            var mute = new Toggle { name = "mute" };
            yield return BuildScreen(panel =>
            {
                settings = _world.EntityManager.CreateEntity(typeof(TestSettingsData));
                _world.EntityManager.SetComponentData(settings, new TestSettingsData { Volume = 0.45f, Muted = true });
                view = panel.gameObject.AddComponent<TestSettingsView>();
                view.Bind(_world);
                panel.DataSource = view;
            }, root =>
            {
                volume.SetBinding("value", new DataBinding { dataSourcePath = new PropertyPath(nameof(TestSettingsData.Volume)), bindingMode = BindingMode.TwoWay });
                mute.SetBinding("value", new DataBinding { dataSourcePath = new PropertyPath(nameof(TestSettingsData.Muted)), bindingMode = BindingMode.TwoWay });
                root.Add(volume);
                root.Add(mute);
            });
            yield return null;
            yield return null;
            Assert.AreEqual(0.45f, volume.value, 0.0001f, "the slider shows the ECS singleton");
            StringAssert.Contains("== Screen", TlUiPanel.DumpEveryPanel(), "the monitor's text names every enabled panel");
            Assert.IsTrue(mute.value);

            volume.value = 0.8f;
            mute.value = false;
            yield return null;
            yield return null;
            yield return null;
            var written = _world.EntityManager.GetComponentData<TestSettingsData>(settings);
            Assert.AreEqual(0.8f, written.Volume, 0.0001f, "moving the slider writes the ECS singleton through Tl UI Data, with no pointer into ECS");
            Assert.IsFalse(written.Muted, "the toggle writes it too");

            _world.EntityManager.SetComponentData(settings, new TestSettingsData { Volume = 0.3f, Muted = true });
            yield return null;
            yield return null;
            Assert.AreEqual(0.3f, volume.value, 0.0001f, "a game write still reaches the slider afterwards");
            Assert.IsTrue(mute.value);
        }

        [UnityTest]
        public IEnumerator AScriptableObjectDataSourceBindsThroughThePercentAndHiddenConverters()
        {
            var settings = ScriptableObject.CreateInstance<UiTestSettings>();
            var volumeText = new Label { name = "volumeText" };
            var mutedBanner = new Label("muted") { name = "mutedBanner" };
            var volumeSlider = new Slider(0f, 1f) { name = "volumeSlider" };
            var muteToggle = new Toggle { name = "muteToggle" };
            yield return BuildScreen(panel => panel.DataSource = settings, root =>
            {
                volumeSlider.SetBinding("value", new DataBinding { dataSourcePath = new PropertyPath(nameof(UiTestSettings.Volume)), bindingMode = BindingMode.TwoWay });
                muteToggle.SetBinding("value", new DataBinding { dataSourcePath = new PropertyPath(nameof(UiTestSettings.Muted)), bindingMode = BindingMode.TwoWay });
                root.Add(volumeSlider);
                root.Add(muteToggle);
                TlUiConverters.Register();
                var percentText = new DataBinding { dataSourcePath = new PropertyPath(nameof(UiTestSettings.Volume)), bindingMode = BindingMode.ToTarget };
                Assert.IsTrue(ConverterGroups.TryGetConverterGroup(TlUiConverters.Percent, out var percent));
                percentText.ApplyConverterGroupToUI(percent);
                volumeText.SetBinding("text", percentText);
                var hiddenWhenMuted = new DataBinding { dataSourcePath = new PropertyPath(nameof(UiTestSettings.Muted)), bindingMode = BindingMode.ToTarget };
                Assert.IsTrue(ConverterGroups.TryGetConverterGroup(TlUiConverters.Hidden, out var hidden));
                hiddenWhenMuted.ApplyConverterGroupToUI(hidden);
                mutedBanner.SetBinding("style.display", hiddenWhenMuted);
                root.Add(volumeText);
                root.Add(mutedBanner);
            });
            yield return null;
            yield return null;
            Assert.AreEqual("45%", volumeText.text, "Volume 0.45 through tl-percent");
            Assert.AreEqual(DisplayStyle.None, mutedBanner.resolvedStyle.display, "Muted true through tl-hidden");
            Assert.AreEqual(0.45f, volumeSlider.value, 0.0001f, "a TwoWay binding shows the asset's value");
            volumeSlider.value = 0.8f;
            muteToggle.value = false;
            yield return null;
            yield return null;
            Assert.AreEqual(0.8f, settings.Volume, 0.0001f, "moving the slider writes the asset through UI Toolkit's TwoWay binding, with no Tl code");
            Assert.IsFalse(settings.Muted, "the toggle writes the asset back too");
            Assert.AreEqual("80%", volumeText.text, "and every other binding on that field follows");
            Assert.AreEqual(DisplayStyle.Flex, mutedBanner.resolvedStyle.display);
            Object.Destroy(settings);
        }

        TestHudView HudOn(TlUiPanel panel, Entity target, int containerId)
        {
            var view = panel.gameObject.AddComponent<TestHudView>();
            view.Panel = containerId < 0 ? null : panel;
            view.ContainerId = System.Math.Max(0, containerId);
            view.Bind(_world);
            view.Target = target;
            return view;
        }

        static IntegerField HealthField(string name, BindingMode mode)
        {
            var field = new IntegerField { name = name };
            field.SetBinding("value", new DataBinding { dataSourcePath = new PropertyPath(nameof(TestHudData.Health)), bindingMode = mode });
            return field;
        }

        [UnityTest]
        public IEnumerator EachEntityDataShowsItsOwnEntityInsideItsContainerOfOnePanel()
        {
            TestHudView self = null;
            TestHudView hand = null;
            var player = Entity.Null;
            var sword = Entity.Null;
            var selfBox = new VisualElement { name = "self" };
            var handBox = new VisualElement { name = "hand" };
            var selfHealth = HealthField("selfHealth", BindingMode.ToTarget);
            var handHealth = HealthField("handHealth", BindingMode.ToTarget);
            yield return BuildScreen(panel =>
            {
                panel.Targets.Add(new UiTarget { Id = 1, Selector = "#self" });
                panel.Targets.Add(new UiTarget { Id = 2, Selector = "#hand" });
                var manager = _world.EntityManager;
                player = manager.CreateEntity(typeof(TestHudData));
                manager.SetComponentData(player, new TestHudData { Health = 80, MaxHealth = 100, Health_Percent = 0.8f });
                sword = manager.CreateEntity(typeof(TestHudData));
                manager.SetComponentData(sword, new TestHudData { Health = 12, MaxHealth = 40, Health_Percent = 0.3f });
                self = HudOn(panel, player, 1);
                hand = HudOn(panel, sword, 2);
            }, root =>
            {
                selfBox.Add(selfHealth);
                handBox.Add(handHealth);
                root.Add(selfBox);
                root.Add(handBox);
            });
            yield return null;
            yield return null;
            Assert.AreSame(selfBox, self.Container, "the player's values go in the element with Id 1");
            Assert.AreSame(handBox, hand.Container, "the hand's values go in the element with Id 2");
            Assert.AreEqual(80, selfHealth.value, "one panel shows the player's health");
            Assert.AreEqual(12, handHealth.value, "and the hand's health beside it");

            _world.EntityManager.SetComponentData(sword, new TestHudData { Health = 5, MaxHealth = 40 });
            yield return null;
            yield return null;
            Assert.AreEqual(5, handHealth.value, "a game write reaches the hand's field");
            Assert.AreEqual(80, selfHealth.value);

            hand.Target = player;
            yield return null;
            yield return null;
            Assert.AreEqual(80, handHealth.value, "pointing the hand view at another entity shows that entity");

            _world.EntityManager.DestroyEntity(player);
            yield return null;
            yield return null;
            Assert.IsFalse(self.HasValue, "a destroyed target has no value");
            Assert.AreEqual(0, selfHealth.value, "and its fields show defaults");
        }

        [UnityTest]
        public IEnumerator ATwoWayBindingOnEntityDataWarnsAndNeverWritesTheGame()
        {
            var player = Entity.Null;
            var field = HealthField("health", BindingMode.TwoWay);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("Tl UI: health\\.value binds TwoWay or ToSource to TestHudView on Screen, which only shows game values"));
            yield return BuildScreen(panel =>
            {
                player = _world.EntityManager.CreateEntity(typeof(TestHudData));
                _world.EntityManager.SetComponentData(player, new TestHudData { Health = 80, MaxHealth = 100 });
                panel.DataSource = HudOn(panel, player, -1);
            }, root => root.Add(field));
            yield return null;
            yield return null;
            Assert.AreEqual(80, field.value);
            field.value = 3;
            yield return null;
            yield return null;
            yield return null;
            Assert.AreEqual(80, _world.EntityManager.GetComponentData<TestHudData>(player).Health, "the UI cannot write the game through entity data");
        }
    }
}
