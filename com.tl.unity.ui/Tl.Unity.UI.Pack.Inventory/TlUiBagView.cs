using Tl.Pack.Inventory;
using Unity.Entities;
using UnityEngine;

namespace TlUi.Packs
{
    [AddComponentMenu("Tl UI/Tl UI Bag View")]
    public sealed class TlUiBagView : TlUiEntityReadout<TlUiBag>
    {
        [Tooltip("On: when no script sets Target, show the first entity that has a Tl Bag, which is all a one-player screen needs. Off: show only the entity a script puts in Target.")]
        public bool ShowFirstFound = true;

        protected override ComponentType ShownFrom => ComponentType.ReadOnly<Bag>();

        protected override bool FindsItsOwnTarget => ShowFirstFound;

        protected override TlUiBag Read(EntityManager manager, Entity entity)
        {
            var bag = manager.GetComponentData<Bag>(entity);
            return new TlUiBag
            {
                Wood = bag.Wood,
                Stone = bag.Stone,
                Plank = bag.Plank,
                Potion = bag.Potion,
                Sword = bag.Sword,
                Coin = bag.Coin,
                Key = bag.Key,
                Gem = bag.Gem,
            };
        }
    }
}
