using Unity.Properties;

[assembly: GeneratePropertyBagsForAssembly]

namespace TlUi.Packs
{
    [GeneratePropertyBag]
    public struct TlUiStats
    {
        public int Health;
        public int MaxHealth;
        public float HealthFraction;
        public int Attack;
        public int AttackBase;
        public int AttackBonus;
    }
}
