using TlUi;
using Unity.Entities;
using Unity.Properties;

namespace TlUiPackage.Tests
{
    [GeneratePropertyBag]
    public struct TestSettingsData : IComponentData
    {
        public float Volume;
        public bool Muted;
        public int Coins;
    }

    public sealed class TestSettingsView : TlUiData<TestSettingsData>
    {
    }

    [GeneratePropertyBag]
    public struct TestHudData : IComponentData
    {
        public int Health;
        public int MaxHealth;
        public float Health_Percent;
        public bool LowHealth;
    }

    public sealed class TestHudView : TlUiEntityData<TestHudData>
    {
    }

    public struct TestBufferRow : IBufferElementData
    {
        public int Count;
    }

    public sealed class TestBufferRows : TlUiBufferRows<TestBufferRow>
    {
        public void RefreshRows() => Update();
    }
}
