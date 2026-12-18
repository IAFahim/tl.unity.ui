using Tl.Pack.Stats;
using Unity.Entities;
using UnityEngine;

namespace TlUi.Packs
{
    [AddComponentMenu("Tl UI/Tl UI Stats View")]
    public sealed class TlUiStatsView : TlUiEntityReadout<TlUiStats>
    {
        [Tooltip("On: when no script sets Target, show the first entity that has Tl Stats, which is all a one-player screen needs. Off: show only the entity a script puts in Target.")]
        public bool ShowFirstFound = true;

        protected override ComponentType ShownFrom => ComponentType.ReadOnly<Health>();

        protected override bool FindsItsOwnTarget => ShowFirstFound;

        protected override TlUiStats Read(EntityManager manager, Entity entity)
        {
            var health = manager.GetComponentData<Health>(entity);
            var attack = manager.HasComponent<Attack>(entity) ? manager.GetComponentData<Attack>(entity) : default;
            return new TlUiStats
            {
                Health = health.Value,
                MaxHealth = health.Max,
                HealthFraction = health.Max > 0 ? Mathf.Clamp01((float)health.Value / health.Max) : 0f,
                Attack = attack.Value,
                AttackBase = attack.Base,
                AttackBonus = attack.Bonus,
            };
        }
    }
}
