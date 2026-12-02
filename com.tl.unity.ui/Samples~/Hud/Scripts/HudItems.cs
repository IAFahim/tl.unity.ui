using TlUi;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Properties;

namespace HudSample
{
    [GeneratePropertyBag]
    public struct ItemHud : IComponentData
    {
        public float Health;
        public float MaxHealth;
        public float HealthFraction;
    }

    [GeneratePropertyBag]
    public struct BackpackRow : IBufferElementData
    {
        public ItemHud Item;
        public int Slot;
    }

    public struct HudPlayer : IComponentData
    {
        public Entity Hand;
        public int SwapCode;
    }

    public struct HudItem : IComponentData
    {
        public Entity Owner;
        public int Slot;
        public float WearPerSecond;
    }

    [BurstCompile]
    [UpdateBefore(typeof(HudDemoSystem))]
    public partial struct HudItemsSystem : ISystem
    {
        [BurstCompile]
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<HudPlayer>();
            state.RequireForUpdate<HudRules>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var playerEntity = SystemAPI.GetSingletonEntity<HudPlayer>();
            var player = SystemAPI.GetComponent<HudPlayer>(playerEntity);
            foreach (var inbox in SystemAPI.Query<DynamicBuffer<UiCommandInbox>>())
                for (var command = 0; command < inbox.Length; command++)
                    if (inbox[command].Code == player.SwapCode)
                        Swap(ref state, ref player, playerEntity);
            SystemAPI.SetComponent(playerEntity, player);

            var paused = SystemAPI.GetSingleton<HudRules>().Paused;
            var secondsThisFrame = SystemAPI.Time.DeltaTime;
            foreach (var (item, hud, entity) in SystemAPI.Query<RefRO<HudItem>, RefRW<ItemHud>>().WithEntityAccess())
            {
                if (!paused && entity == player.Hand)
                    hud.ValueRW.Health = math.max(0f, hud.ValueRO.Health - item.ValueRO.WearPerSecond * secondsThisFrame);
                hud.ValueRW.HealthFraction = hud.ValueRO.MaxHealth > 0f ? hud.ValueRO.Health / hud.ValueRO.MaxHealth : 0f;
            }

            var rows = SystemAPI.GetBuffer<BackpackRow>(playerEntity);
            rows.Clear();
            foreach (var (item, hud, entity) in SystemAPI.Query<RefRO<HudItem>, RefRO<ItemHud>>().WithEntityAccess())
            {
                if (item.ValueRO.Owner != playerEntity || entity == player.Hand)
                    continue;
                var at = rows.Length;
                rows.Add(default);
                while (at > 0 && rows[at - 1].Slot > item.ValueRO.Slot)
                {
                    rows[at] = rows[at - 1];
                    at--;
                }
                rows[at] = new BackpackRow { Item = hud.ValueRO, Slot = item.ValueRO.Slot };
            }
        }

        static void Swap(ref SystemState state, ref HudPlayer player, Entity playerEntity)
        {
            var next = Entity.Null;
            var nextSlot = int.MaxValue;
            foreach (var (item, entity) in SystemAPI.Query<RefRO<HudItem>>().WithEntityAccess())
                if (item.ValueRO.Owner == playerEntity && entity != player.Hand && item.ValueRO.Slot < nextSlot)
                {
                    next = entity;
                    nextSlot = item.ValueRO.Slot;
                }
            if (next == Entity.Null)
                return;
            if (player.Hand != Entity.Null)
                SystemAPI.GetComponentRW<HudItem>(player.Hand).ValueRW.Slot = nextSlot;
            SystemAPI.GetComponentRW<HudItem>(next).ValueRW.Slot = 0;
            player.Hand = next;
        }
    }
}
