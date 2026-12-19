using System.Collections;
using NUnit.Framework;
using Tl.Pack.Inventory;
using Tl.Pack.Stats;
using Tl.Ui;
using TlUi;
using TlUi.Packs;
using Unity.Entities;
using Unity.Properties;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace TlUiPackage.Tests.Packs
{
    public class TlUiPackViewsTests
    {
        World _world;
        GameObject _screen;
        TlUiPanel _panel;

        static PanelSettings PanelSettingsWithEmptyTheme()
        {
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            return panelSettings;
        }

        IEnumerator BuildScreen(System.Func<TlUiPanel, Object> addViewAsDataSource, System.Action<VisualElement> addElements)
        {
            _world = new World("Tl UI pack views test");
            _world.EntityManager.CreateEntity(typeof(UiSwitches), typeof(UiChannels));
            _screen = new GameObject("Pack views screen");
            _screen.SetActive(false);
            var panelRenderer = _screen.AddComponent<PanelRenderer>();
            panelRenderer.panelSettings = PanelSettingsWithEmptyTheme();
            _panel = _screen.AddComponent<TlUiPanel>();
            _panel.Panel = panelRenderer;
            _panel.DataSource = addViewAsDataSource(_panel);
            _panel.Bind(_world);
            _screen.SetActive(true);
            var rootDeadline = Time.realtimeSinceStartup + 10f;
            while (_panel.Root == null && Time.realtimeSinceStartup < rootDeadline)
                yield return null;
            Assert.IsNotNull(_panel.Root);
            addElements(_panel.Root);
            yield return null;
            yield return null;
        }

        static T Bound<T>(T element, string property, string path) where T : VisualElement
        {
            element.SetBinding(property, new DataBinding { dataSourcePath = new PropertyPath(path), bindingMode = BindingMode.ToTarget });
            return element;
        }

        [TearDown]
        public void DestroyScreenAndWorld()
        {
            if (_screen != null)
                Object.Destroy(_screen);
            if (_world != null && _world.IsCreated)
                _world.Dispose();
        }

        [UnityTest]
        public IEnumerator StatsViewShowsTheFirstEntityWithStatsAndFollowsTheGameWithNoCode()
        {
            var manager = default(EntityManager);
            var hero = Entity.Null;
            TlUiStatsView view = null;
            var health = Bound(new IntegerField { name = "health" }, "value", nameof(TlUiStats.Health));
            var maxHealth = Bound(new IntegerField { name = "maxHealth" }, "value", nameof(TlUiStats.MaxHealth));
            var bar = Bound(new ProgressBar { name = "bar", lowValue = 0f, highValue = 1f }, "value", nameof(TlUiStats.HealthFraction));
            var attack = Bound(new IntegerField { name = "attack" }, "value", nameof(TlUiStats.Attack));
            var bonus = Bound(new IntegerField { name = "bonus" }, "value", nameof(TlUiStats.AttackBonus));
            yield return BuildScreen(panel =>
            {
                manager = _world.EntityManager;
                hero = manager.CreateEntity(typeof(Health), typeof(Attack));
                manager.SetComponentData(hero, new Health { Value = 75, Max = 100 });
                manager.SetComponentData(hero, new Attack { Base = 10, Bonus = 5 });
                view = panel.gameObject.AddComponent<TlUiStatsView>();
                return view;
            }, root =>
            {
                root.Add(health);
                root.Add(maxHealth);
                root.Add(bar);
                root.Add(attack);
                root.Add(bonus);
            });
            Assert.AreSame(_world, view.BoundWorld);
            Assert.AreEqual(hero, view.Target, "with Show First Found on, the view picks the one entity that has Stats");
            Assert.AreEqual(75, health.value);
            Assert.AreEqual(100, maxHealth.value);
            Assert.AreEqual(0.75f, bar.value, 0.0001f, "Health Fraction is Health over Max Health, ready for a progress bar");
            Assert.AreEqual(15, attack.value, "Attack is base plus the Buff clips' bonus");
            Assert.AreEqual(5, bonus.value);

            manager.SetComponentData(hero, new Health { Value = 20, Max = 100 });
            manager.SetComponentData(hero, new Attack { Base = 10, Bonus = 0 });
            yield return null;
            yield return null;
            Assert.AreEqual(20, health.value, "a Hit clip's damage reaches the field");
            Assert.AreEqual(0.2f, bar.value, 0.0001f);
            Assert.AreEqual(10, attack.value, "a Buff ending reaches the field");

            manager.DestroyEntity(hero);
            var next = manager.CreateEntity(typeof(Health));
            manager.SetComponentData(next, new Health { Value = 40, Max = 50 });
            yield return null;
            yield return null;
            Assert.AreEqual(next, view.Target, "when the shown entity is gone, the view picks the next entity with Stats");
            Assert.AreEqual(40, health.value);
            Assert.AreEqual(0, attack.value, "an entity with Health and no Attack shows attack 0");

            view.ShowFirstFound = false;
            yield return null;
            yield return null;
            Assert.IsFalse(view.HasValue, "turning Show First Found off clears the automatically selected live entity");
            Assert.AreEqual(0, health.value);

            view.Target = next;
            yield return null;
            yield return null;
            Assert.AreEqual(40, health.value, "a Target from code still works with Show First Found off");
        }

        [UnityTest]
        public IEnumerator TheViewFollowsItsPanelWorldAndClearsWhenItsExplicitWorldCloses()
        {
            TlUiStatsView view = null;
            yield return BuildScreen(panel =>
            {
                var manager = _world.EntityManager;
                manager.SetComponentData(manager.CreateEntity(typeof(Health)), new Health { Value = 75, Max = 100 });
                return view = panel.gameObject.AddComponent<TlUiStatsView>();
            }, _ => { });
            Assert.AreEqual(75, view.Shown.Health);

            var second = new World("Tl UI pack views second world");
            try
            {
                var manager = second.EntityManager;
                var entity = manager.CreateEntity(typeof(Health));
                manager.SetComponentData(entity, new Health { Value = 30, Max = 50 });
                _panel.Bind(second);
                yield return null;
                yield return null;
                Assert.AreSame(second, view.BoundWorld);
                Assert.AreEqual(entity, view.Target);
                Assert.AreEqual(30, view.Shown.Health);

                var update = typeof(TlUiEntityReadout<TlUiStats>).GetMethod("Update",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .CreateDelegate<System.Action>(view);
                for (var i = 0; i < 32; i++)
                    update();
                long allocated = 0;
                for (var i = 0; i < 128; i++)
                {
                    manager.SetComponentData(entity, new Health { Value = i % 50, Max = 50 });
                    var before = System.GC.GetAllocatedBytesForCurrentThread();
                    update();
                    allocated += System.GC.GetAllocatedBytesForCurrentThread() - before;
                }
                Assert.AreEqual(0L, allocated, "steady Stats readout updates allocate no managed memory");
                Assert.AreEqual(27, view.Shown.Health);

                view.Bind(second);
                _panel.Bind(_world);
                yield return null;
                Assert.AreSame(second, view.BoundWorld, "an explicit view binding takes precedence over the panel");
                second.Dispose();
                yield return null;
                yield return null;
                Assert.AreSame(second, view.BoundWorld);
                Assert.IsFalse(view.HasValue);
                Assert.AreEqual(0, view.Shown.Health);
                Assert.AreEqual(Entity.Null, view.Target);
            }
            finally
            {
                if (second.IsCreated)
                    second.Dispose();
            }
        }

        [UnityTest]
        public IEnumerator BagViewShowsEveryItemCountOfTheFirstBagWithNoCode()
        {
            var manager = default(EntityManager);
            var bag = Entity.Null;
            TlUiConverters.Register();
            var coins = new Label { name = "coins" };
            var coinText = new DataBinding { dataSourcePath = new PropertyPath(nameof(TlUiBag.Coin)), bindingMode = BindingMode.ToTarget };
            Assert.IsTrue(ConverterGroups.TryGetConverterGroup(TlUiConverters.Integer, out var integerText));
            coinText.ApplyConverterGroupToUI(integerText);
            coins.SetBinding("text", coinText);
            var wood = Bound(new IntegerField { name = "wood" }, "value", nameof(TlUiBag.Wood));
            var gems = Bound(new IntegerField { name = "gems" }, "value", nameof(TlUiBag.Gem));
            yield return BuildScreen(panel =>
            {
                manager = _world.EntityManager;
                bag = manager.CreateEntity(typeof(Bag));
                manager.SetComponentData(bag, new Bag { Wood = 3, Coin = 12, Gem = 1 });
                return panel.gameObject.AddComponent<TlUiBagView>();
            }, root =>
            {
                root.Add(coins);
                root.Add(wood);
                root.Add(gems);
            });
            Assert.AreEqual("12", coins.text, "a Label shows an item count through tl-integer");
            Assert.AreEqual(3, wood.value);
            Assert.AreEqual(1, gems.value);

            var changed = manager.GetComponentData<Bag>(bag);
            changed.Add(Item.Coin, 10);
            changed.Add(Item.Wood, -3);
            manager.SetComponentData(bag, changed);
            yield return null;
            yield return null;
            Assert.AreEqual("22", coins.text, "a Give clip or Pickup marker reaches the screen");
            Assert.AreEqual(0, wood.value, "a Craft clip's cost reaches the screen");
        }
    }
}
