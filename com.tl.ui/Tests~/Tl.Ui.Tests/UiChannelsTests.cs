using Tl.Ui;
using Xunit;

namespace Tl.Ui.Tests;

public sealed class UiChannelsTests
{
    static ushort Key(byte id, UiProperty property) => UiChannelKey.Of(new UiTargetRef { Id = id }, property);

    [Fact]
    public void AChannelKeyGivesBackItsTargetAndPropertyAndTextHasItsOwnProperty()
    {
        var key = Key(63, UiProperty.Value);
        Assert.Equal(63, UiChannelKey.TargetOf(key));
        Assert.Equal((byte)UiProperty.Value, UiChannelKey.PropertyOf(key));
        var text = UiChannelKey.OfText(new UiTargetRef { Id = 63 });
        Assert.Equal(63, UiChannelKey.TargetOf(text));
        Assert.Equal(UiChannelKey.TextProperty, UiChannelKey.PropertyOf(text));
        Assert.NotEqual(key, text);
    }

    [Fact]
    public void WriteReusesAKeysSlotAndRefusesASeventeenthKey()
    {
        var channels = default(UiChannels);
        for (byte id = 0; id < UiChannelValues.Count; id++)
            Assert.True(UiChannelSlots.Write(ref channels, Key(id, UiProperty.Opacity), id, false));
        Assert.Equal(ushort.MaxValue, channels.Live);
        Assert.False(UiChannelSlots.Write(ref channels, Key(16, UiProperty.Opacity), 1f, false));
        Assert.True(UiChannelSlots.Write(ref channels, Key(5, UiProperty.Opacity), 50f, true));
        var slot = UiChannelSlots.Find(channels.Live, channels.Keys, Key(5, UiProperty.Opacity));
        Assert.Equal(5, slot);
        Assert.Equal(50f, channels.Values.Get(slot));
        Assert.Equal(1 << 5, channels.Held);
        Assert.True(UiChannelSlots.Write(ref channels, Key(5, UiProperty.Opacity), 51f, false));
        Assert.Equal(0, channels.Held);
        Assert.Equal(-1, UiChannelSlots.Find(channels.Live, channels.Keys, Key(16, UiProperty.Opacity)));
    }

    [Fact]
    public void CombineKeepsTheLastValuePerKeyAndItsHold()
    {
        var total = UiChannelFeed.One(Key(1, UiProperty.Scale), 2f, true);
        UiChannelKind.Combine(ref total, UiChannelFeed.One(Key(2, UiProperty.MoveX), 10f, false));
        UiChannelKind.Combine(ref total, UiChannelFeed.One(Key(1, UiProperty.Scale), 3f, false));
        Assert.Equal(0b11, total.Fed);
        Assert.Equal(0, total.Holds);
        Assert.Equal(3f, total.Values.Get(UiChannelSlots.Find(total.Fed, total.Keys, Key(1, UiProperty.Scale))));
        Assert.Equal(10f, total.Values.Get(UiChannelSlots.Find(total.Fed, total.Keys, Key(2, UiProperty.MoveX))));
    }

    [Fact]
    public void HeldKeysStayLiveAfterTheirClipAndUnheldKeysRest()
    {
        var channels = default(UiChannels);
        var held = Key(1, UiProperty.Opacity);
        var unheld = Key(2, UiProperty.MoveY);
        var total = UiChannelFeed.One(held, 1f, true);
        UiChannelKind.Combine(ref total, UiChannelFeed.One(unheld, 20f, false));
        UiChannelKind.Apply(total, ref channels);
        Assert.True(UiChannelSlots.Find(channels.Live, channels.Keys, held) >= 0);
        Assert.True(UiChannelSlots.Find(channels.Live, channels.Keys, unheld) >= 0);

        UiChannelKind.Idle(ref channels);
        var heldSlot = UiChannelSlots.Find(channels.Live, channels.Keys, held);
        Assert.True(heldSlot >= 0);
        Assert.Equal(1f, channels.Values.Get(heldSlot));
        Assert.Equal(-1, UiChannelSlots.Find(channels.Live, channels.Keys, unheld));

        var other = Key(3, UiProperty.Scale);
        UiChannelKind.Apply(UiChannelFeed.One(other, 4f, false), ref channels);
        Assert.Equal(heldSlot, UiChannelSlots.Find(channels.Live, channels.Keys, held));
        Assert.Equal(4f, channels.Values.Get(UiChannelSlots.Find(channels.Live, channels.Keys, other)));
        Assert.Equal(-1, UiChannelSlots.Find(channels.Live, channels.Keys, unheld));

        UiChannelKind.Apply(UiChannelFeed.One(held, 0.5f, false), ref channels);
        Assert.Equal(0, channels.Held);
        UiChannelKind.Idle(ref channels);
        Assert.Equal(0, channels.Live);
    }
}
