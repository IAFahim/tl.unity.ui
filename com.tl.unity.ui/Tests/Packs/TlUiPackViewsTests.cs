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
                view.Bind(_world);
                return view;
            }, root =>
            {
                root.Add(health);
                root.Add(maxHealth);
                root.Add(bar);
                root.Add(attack);
                root.Add(bonus);
            });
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
            manager.DestroyEntity(next);
            manager.SetComponentData(manager.CreateEntity(typeof(Health)), new Health { Value = 99, Max = 99 });
            yield return null;
            yield return null;
            Assert.IsFalse(view.HasValue, "with Show First Found off, only a Target from code is shown");
            Assert.AreEqual(0, health.value);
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
                var view = panel.gameObject.AddComponent<TlUiBagView>();
                view.Bind(_world);
                return view;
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
