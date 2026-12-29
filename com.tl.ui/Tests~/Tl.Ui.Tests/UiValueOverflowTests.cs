using System.Runtime.InteropServices;
using Tl.Gen.Tlb;
using Tl.Ui;
using Xunit;

namespace Tl.Ui.Tests;

public sealed class UiValueOverflowTests
{
    static TlCurve ConstantCurve(float value) => TlCurve.Constant(value);

    static byte[] SingleAnimateLibrary(AnimateClip clip, uint duration = 10)
    {
        var track = new TypedTrack { Type = typeof(TlNoSettings<AnimateClip>) };
        track.Clips.Add(new TypedClip { Type = typeof(AnimateClip), Start = 0, End = duration, Data = MemoryMarshal.AsBytes(new Span<AnimateClip>(ref clip)).ToArray() });
        var timeline = new TypedTimeline { Name = "value_overflow", Duration = duration, Tracks = { track } };
        var manifest = LibraryBake.Manifest(new List<string> { timeline.Name }, [], 60);
        var kinds = LibraryBake.Kinds([typeof(UiSwitches).Assembly]);
        var tlb = LibraryBake.BakeTyped(timeline, manifest);
        var part = new LibraryPart { Name = timeline.Name, Tlb = tlb, Kinds = LibraryBake.KindPayload(timeline.Name, tlb, kinds), Next = (ushort)LibraryAssembler.NextOf(tlb) };
        return LibraryAssembler.Assemble([part], 60, LibrarySettings.Default);
    }

    static TlFrame<AnimateClip> MakeFrame(AnimateClip clip, ushort within = 5, ushort length = 10, FrameFlags flags = default)
        => new(new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, within, length, within, 0, flags));

    static float ExpectedWide(float from, float to, float eased)
        => (float)((double)from + ((double)to - from) * eased);

    [Theory]
    [InlineData(float.MaxValue, -float.MaxValue, 0.25f)]
    [InlineData(float.MaxValue, -float.MaxValue, 0.5f)]
    [InlineData(float.MaxValue, -float.MaxValue, 0.75f)]
    [InlineData(-float.MaxValue, float.MaxValue, 0.25f)]
    [InlineData(-float.MaxValue, float.MaxValue, 0.5f)]
    [InlineData(-float.MaxValue, float.MaxValue, 0.75f)]
    [InlineData(float.MaxValue * 0.75f, -float.MaxValue, 0.25f)]
    [InlineData(float.MaxValue * 0.75f, -float.MaxValue, 0.5f)]
    [InlineData(-float.MaxValue, float.MaxValue * 0.75f, 0.75f)]
    [InlineData(float.MaxValue * 0.6f, -float.MaxValue * 0.6f, 0.5f)]
    public void NormalizedExtremeOppositeSignValuesStayFinite(float from, float to, float eased)
    {
        var clip = new AnimateClip
        {
            Target = new UiTargetRef { Id = 1 },
            Property = UiProperty.Value,
            From = from,
            To = to,
            Ease = ConstantCurve(eased),
            Hold = false,
        };
        var actual = AnimateTrack.MoveThePropertyFromFromToTo(MakeFrame(clip)).Values.Get(0);
        Assert.True(float.IsFinite(actual), $"expected finite value, got {actual}");
        Assert.Equal(ExpectedWide(from, to, eased), actual);
    }

    [Theory]
    [InlineData(float.MaxValue, -float.MaxValue, 0.25f)]
    [InlineData(float.MaxValue, -float.MaxValue, 0.5f)]
    [InlineData(-float.MaxValue, float.MaxValue, 0.5f)]
    [InlineData(-float.MaxValue, float.MaxValue, 0.75f)]
    public void HoldPulseWithExtremeOppositeSignValuesStaysFinite(float from, float to, float eased)
    {
        var clip = new AnimateClip
        {
            Target = new UiTargetRef { Id = 1 },
            Property = UiProperty.Value,
            From = from,
            To = to,
            Ease = ConstantCurve(eased),
            Hold = true,
        };
        var actual = AnimateTrack.HoldTheLastValueWhenTheClipEnds(MakeFrame(clip, 10, 10)).Values.Get(0);
        Assert.True(float.IsFinite(actual), $"expected finite value, got {actual}");
        Assert.Equal(ExpectedWide(from, to, eased), actual);
    }

    [Fact]
    public void FullTimelinePlaybackReportsFiniteExtremeValue()
    {
        var target = new UiTargetRef { Id = 2 };
        var clip = new AnimateClip
        {
            Target = target,
            Property = UiProperty.Value,
            From = float.MaxValue,
            To = -float.MaxValue,
            Ease = ConstantCurve(0.5f),
            Hold = true,
        };
        using var world = new TimelineWorld(SingleAnimateLibrary(clip));
        using var players = new PlaybackTable(1);
        using var kinds = new KindStore(world, players);
        using var signals = new Events<UiSignal>(4);
        using var focus = new Events<UiFocus>(4);
        var switchColumn = new UiSwitches[1];
        var channelColumn = new UiChannels[1];
        players.Start(0, 1);
        world.Tick(players, true);
        new Tl.Generated.TlAuto_Tl_Ui { UiChannels = channelColumn, UiSwitches = switchColumn, UiSignal = signals.Writer, UiFocus = focus.Writer }.Run(world, players, true);
        var key = UiChannelKey.Of(target, UiProperty.Value);
        var slot = UiChannelSlots.Find(channelColumn[0].Live, channelColumn[0].Keys, key);
        Assert.True(slot >= 0);
        var value = channelColumn[0].Values.Get(slot);
        var held = (channelColumn[0].Held & (1 << slot)) != 0;
        Assert.True(float.IsFinite(value), $"timeline value was {value}");
        Assert.Equal(0f, value);
        Assert.True(held);
    }

    [Theory]
    [InlineData(float.MaxValue, -float.MaxValue, 0f, float.MaxValue)]
    [InlineData(float.MaxValue, -float.MaxValue, 1f, -float.MaxValue)]
    [InlineData(-float.MaxValue, float.MaxValue, 0f, -float.MaxValue)]
    [InlineData(-float.MaxValue, float.MaxValue, 1f, float.MaxValue)]
    public void EndpointsReturnExactValues(float from, float to, float eased, float expected)
    {
        var clip = new AnimateClip { Target = new UiTargetRef { Id = 1 }, Property = UiProperty.Value, From = from, To = to, Ease = ConstantCurve(eased) };
        var actual = AnimateTrack.MoveThePropertyFromFromToTo(MakeFrame(clip)).Values.Get(0);
        Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
    }

    [Fact]
    public void OrdinaryValuesMatchOriginalExpressionBitForBit()
    {
        var rng = new Random(45);
        for (var i = 0; i < 4096; i++)
        {
            var from = (float)((rng.NextDouble() - 0.5) * 2000.0);
            var to = (float)((rng.NextDouble() - 0.5) * 2000.0);
            var eased = (float)rng.NextDouble();
            var expected = eased == 0f ? from : eased == 1f ? to : from + (to - from) * eased;
            var clip = new AnimateClip { Target = new UiTargetRef { Id = 1 }, Property = UiProperty.Value, From = from, To = to, Ease = ConstantCurve(eased) };
            var actual = AnimateTrack.MoveThePropertyFromFromToTo(MakeFrame(clip)).Values.Get(0);
            Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
        }
    }

    [Theory]
    [InlineData(float.MaxValue, -float.MaxValue, -0.5f)]
    [InlineData(float.MaxValue, -float.MaxValue, 1.5f)]
    [InlineData(float.PositiveInfinity, 0f, 0.5f)]
    [InlineData(0f, float.NegativeInfinity, 0.5f)]
    [InlineData(float.NaN, 1f, 0.5f)]
    [InlineData(1f, float.NaN, 0.5f)]
    [InlineData(float.MaxValue, -float.MaxValue, float.NaN)]
    public void OvershootAndNonFiniteInputsKeepOriginalExpressionBits(float from, float to, float eased)
    {
        var expected = eased == 0f ? from : eased == 1f ? to : from + (to - from) * eased;
        var clip = new AnimateClip { Target = new UiTargetRef { Id = 1 }, Property = UiProperty.Value, From = from, To = to, Ease = ConstantCurve(eased) };
        var actual = AnimateTrack.MoveThePropertyFromFromToTo(MakeFrame(clip)).Values.Get(0);
        Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
    }
}
