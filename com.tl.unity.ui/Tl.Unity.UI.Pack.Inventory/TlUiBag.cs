using Unity.Properties;

[assembly: GeneratePropertyBagsForAssembly]

namespace TlUi.Packs
{
    [GeneratePropertyBag]
    public struct TlUiBag
    {
        public int Wood;
        public int Stone;
        public int Plank;
        public int Potion;
        public int Sword;
        public int Coin;
        public int Key;
        public int Gem;
    }
}
