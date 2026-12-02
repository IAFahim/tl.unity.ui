using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace HudSample
{
    [AddComponentMenu("Tl UI Samples/Hud Items")]
    public sealed class HudItemsAuthoring : MonoBehaviour
    {
        [Serializable]
        public struct Item
        {
            [Tooltip("Starting health, in health points.")]
            [Min(0f)]
            public float Health;

            [Tooltip("Full health, in health points.")]
            [Min(1f)]
            public float MaxHealth;

            [Tooltip("Health lost every second while this item is in the hand.")]
            [Min(0f)]
            public float WearPerSecond;
        }

        [Tooltip("The item the player holds. Its values show in the hand section.")]
        public Item Hand = new Item { Health = 80f, MaxHealth = 100f, WearPerSecond = 4f };

        [Tooltip("The items in the backpack, in order. Each shows as one row.")]
        public List<Item> Backpack = new List<Item>
        {
            new Item { Health = 30f, MaxHealth = 50f, WearPerSecond = 2f },
            new Item { Health = 60f, MaxHealth = 60f, WearPerSecond = 1f },
        };

        [Tooltip("The Send To Game code the Swap button sends: the hand item goes into the backpack and the first backpack item into the hand.")]
        public int SwapCode = 2;

        sealed class Baker : Baker<HudItemsAuthoring>
        {
            public override void Bake(HudItemsAuthoring authoring)
            {
                var player = GetEntity(TransformUsageFlags.None);
                AddBuffer<BackpackRow>(player);
                var hand = ItemEntity(authoring.Hand, player, 0, "Hand");
                AddComponent(player, new HudPlayer { Hand = hand, SwapCode = authoring.SwapCode });
                for (var index = 0; index < authoring.Backpack.Count; index++)
                    ItemEntity(authoring.Backpack[index], player, index + 1, "Backpack " + (index + 1));
            }

            Entity ItemEntity(Item item, Entity owner, int slot, string name)
            {
                var entity = CreateAdditionalEntity(TransformUsageFlags.None, false, name);
                AddComponent(entity, new ItemHud { Health = item.Health, MaxHealth = item.MaxHealth, HealthFraction = item.MaxHealth > 0f ? item.Health / item.MaxHealth : 0f });
                AddComponent(entity, new HudItem { Owner = owner, Slot = slot, WearPerSecond = item.WearPerSecond });
                return entity;
            }
        }
    }
}
