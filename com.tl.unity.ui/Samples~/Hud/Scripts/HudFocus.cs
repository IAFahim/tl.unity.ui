using TlUi;
using Unity.Entities;
using UnityEngine;

namespace HudSample
{
    [AddComponentMenu("Tl UI Samples/Hud Focus")]
    [DefaultExecutionOrder(TlUiOrder.Data - 1)]
    public sealed class HudFocus : MonoBehaviour
    {
        [Tooltip("Shows the item in the player's hand.")]
        public HandView Hand;

        [Tooltip("Shows the player's backpack.")]
        public BackpackRows Backpack;

        World _world;
        EntityQuery _players;

        void Update()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
                return;
            if (_world != world)
            {
                _world = world;
                _players = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<HudPlayer>());
            }
            if (_players.IsEmptyIgnoreFilter)
                return;
            _players.CompleteDependency();
            var player = _players.GetSingletonEntity();
            if (Hand != null)
                Hand.Target = world.EntityManager.GetComponentData<HudPlayer>(player).Hand;
            if (Backpack != null)
                Backpack.Target = player;
        }
    }
}
