using System.Runtime.InteropServices;
using Tl.Gen.Tlb;
using Tl.Ui;
using Xunit;

namespace Tl.Ui.Tests;

public sealed class UiTimelineTests
{
    const int TicksPerSecond = 60;
    const int TimelineTicks = 120;
    const ushort BasicsTimeline = 1;

    static byte[] BytesOf<T>(T clip) where T : unmanaged => MemoryMarshal.AsBytes(new Span<T>(ref clip)).ToArray();

    static TypedTrack TrackOf<T>(uint startTick, uint endTick, T clip) where T : unmanaged
    {
        var track = new TypedTrack { Type = typeof(TlNoSettings<T>) };
        track.Clips.Add(new TypedClip { Type = typeof(T), Start = startTick, End = endTick, Data = BytesOf(clip) });
        return track;
    }

    static TlCurve RampFromZeroToOne()
    {
        var curve = default(TlCurve);
        for (var sample = 0; sample < TlCurve.Samples; sample++)
            curve[sample] = sample / (float)(TlCurve.Samples - 1);
        return curve;
    }

    static UiTargetRef Target(byte id) => new() { Id = id };

    static readonly AnimateClip FadeInAndHold = new() { Target = Target(6), Property = UiProperty.Opacity, From = 0f, To = 1f, Ease = RampFromZeroToOne(), Hold = true };
    static readonly AnimateClip SlideInWhileOn = new() { Target = Target(7), Property = UiProperty.MoveX, From = -300f, To = 0f, Ease = RampFromZeroToOne(), Hold = false };
    static readonly TextClip CaptionWhileOn = new() { Target = Target(5), Text = new UiTextRef { Slot = 4 } };

    static byte[] BasicsLibrary()
    {
        var basics = new TypedTimeline
        {
            Name = "basics",
            Duration = TimelineTicks,
            Tracks =
            {
                TrackOf(0, 60, new ShowClip { Target = Target(0) }),
                TrackOf(40, 50, new HideClip { Target = Target(0) }),
                TrackOf(30, 90, new HideClip { Target = Target(1), KeepSpace = true }),
                TrackOf(10, 20, new AddClassClip { Target = Target(2), Class = new UiClassRef { Slot = 3 } }),
                TrackOf(15, 25, new RemoveClassClip { Target = Target(2), Class = new UiClassRef { Slot = 3 } }),
                TrackOf(20, 70, new DisableClip { Target = Target(4) }),
                TrackOf(10, 20, new EnableClip { Target = Target(8) }),
                TrackOf(50, 60, new EnableClip { Target = Target(4) }),
                TrackOf(70, 80, new AttachClip { Target = Target(5), Template = new UiTemplateRef { Slot = 1 } }),
                TrackOf(0, 60, FadeInAndHold),
                TrackOf(20, 40, SlideInWhileOn),
                TrackOf(60, 90, CaptionWhileOn),
                TrackOf(45, 46, new SignalClip { Code = 7 }),
                TrackOf(50, 51, new FocusClip { Target = Target(3) }),
            },
        };
        var manifest = LibraryBake.Manifest(new List<string> { basics.Name! }, [], TicksPerSecond);
        var kinds = LibraryBake.Kinds([typeof(UiSwitches).Assembly]);
        var tlb = LibraryBake.BakeTyped(basics, manifest);
        var part = new LibraryPart { Name = basics.Name!, Tlb = tlb, Kinds = LibraryBake.KindPayload(basics.Name!, tlb, kinds), Next = (ushort)LibraryAssembler.NextOf(tlb) };
        return LibraryAssembler.Assemble([part], TicksPerSecond, LibrarySettings.Default);
    }

    static bool On(ulong mask, int id) => (mask >> id & 1UL) != 0;

    static bool Within(int tick, int startTick, int endTick) => tick >= startTick && tick < endTick;

    readonly struct TickRecord
    {
        public TickRecord(int tick, UiSwitches switches, UiChannels channels, int[] signalCodes, int[] focusIds)
        {
            Tick = tick;
            Switches = switches;
            Channels = channels;
            SignalCodes = signalCodes;
            FocusIds = focusIds;
        }

        public readonly int Tick;
        public readonly UiSwitches Switches;
        public readonly UiChannels Channels;
        public readonly int[] SignalCodes;
        public readonly int[] FocusIds;
    }

    static List<TickRecord> PlayBasics(int steps, int replayAtStep, out long allocatedAfterReplay)
    {
        using var world = new TimelineWorld(BasicsLibrary());
        using var players = new PlaybackTable(1);
        using var kinds = new KindStore(world, players);
        using var signals = new Events<UiSignal>(16);
        using var focus = new Events<UiFocus>(16);
        var switchColumn = new UiSwitches[1];
        var channelColumn = new UiChannels[1];
        var records = new List<TickRecord>(steps);
        players.Start(0, BasicsTimeline);
        allocatedAfterReplay = 0;
        for (var step = 1; step <= steps; step++)
        {
            var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            world.Tick(players, true);
            new Tl.Generated.TlAuto_Tl_Ui { UiChannels = channelColumn, UiSwitches = switchColumn, UiSignal = signals.Writer, UiFocus = focus.Writer }.Run(world, players, true);
            var drainedSignals = signals.Drain();
            var drainedFocus = focus.Drain();
            var allocatedThisStep = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            if (replayAtStep > 0 && step > replayAtStep)
                allocatedAfterReplay += allocatedThisStep;
            if (step == replayAtStep)
                players.Start(0, BasicsTimeline);
            var signalCodes = new int[drainedSignals.Length];
            for (var i = 0; i < signalCodes.Length; i++)
                signalCodes[i] = drainedSignals[i].Value.Code;
            var focusIds = new int[drainedFocus.Length];
            for (var i = 0; i < focusIds.Length; i++)
                focusIds[i] = drainedFocus[i].Value.Id;
            records.Add(new TickRecord(step - 1, switchColumn[0], channelColumn[0], signalCodes, focusIds));
        }
        return records;
    }

    [Fact]
    public void PortableScreenVector()
    {
        var records = PlayBasics(TimelineTicks, 0, out _);
        var frames = records.Select(record =>
        {
            var panel = UiRules.LookOf(record.Switches, 1);
            var card = UiRules.LookOf(record.Switches, 4);
            var button = UiRules.LookOf(record.Switches, 16);
            var slot = UiRules.LookOf(record.Switches, 32);
            TryRead(record.Channels, UiChannelKey.Of(FadeInAndHold.Target, UiProperty.Opacity), out var alpha, out _);
            var caption = TryRead(record.Channels, UiChannelKey.OfText(Target(5)), out var text, out _);
            return new
            {
                tick = record.Tick,
                shown = panel.Display == UiDisplay.Shown,
                hidden = panel.Display == UiDisplay.Hidden,
                invisible = UiRules.LookOf(record.Switches, 2).Visibility == UiVisibility.Invisible,
                added = card.ClassIsOn(3, false),
                removed = !card.ClassIsOn(3, true),
                enabled = UiRules.LookOf(record.Switches, 256).IsUsable(false),
                disabled = !button.IsUsable(true),
                attached = slot.TemplateIsAttached(1),
                opacity = alpha,
                label = caption ? (int)text : -1,
                signal = record.SignalCodes.SingleOrDefault(),
                focus = record.FocusIds.SingleOrDefault()
            };
        }).ToArray();
        Assert.True(frames[17].enabled);
        Assert.True(frames[17].removed);
        Assert.True(frames[55].disabled);
        Assert.Equal(7, frames[45].signal);
        Assert.Equal(3, frames[50].focus);
        Assert.Equal(1f, frames[119].opacity);
        var path = Environment.GetEnvironmentVariable("TL_UI_VECTOR");
        if (!string.IsNullOrEmpty(path))
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(new { frames }));
    }

    [Fact]
    public void EverySwitchClipIsOnExactlyOnItsTicksAndTheColumnRestsAfterTheEnd()
    {
        foreach (var record in PlayBasics(TimelineTicks + 10, 0, out _))
        {
            var tick = record.Tick;
            var switches = record.Switches;
            var playing = tick < TimelineTicks;
            Assert.Equal(playing && Within(tick, 0, 60), On(switches.Show, 0));
            Assert.Equal(playing && Within(tick, 40, 50), On(switches.Hide, 0));
            Assert.Equal(playing && Within(tick, 30, 90), On(switches.Invisible, 1));
            Assert.Equal(playing && Within(tick, 10, 20), On(switches.Add3, 2));
            Assert.Equal(playing && Within(tick, 15, 25), On(switches.Remove3, 2));
            Assert.Equal(playing && Within(tick, 20, 70), On(switches.Disable, 4));
            Assert.Equal(playing && Within(tick, 50, 60), On(switches.Enable, 4));
            Assert.Equal(playing && Within(tick, 70, 80), On(switches.Attach1, 5));
            if (!playing)
                Assert.Equal(0UL, UiRules.TouchedIds(default, switches));
        }
    }

    [Fact]
    public void TheLookOfATargetFollowsHideBeatsShowDisableBeatsEnableAndRemoveBeatsAdd()
    {
        foreach (var record in PlayBasics(TimelineTicks, 0, out _))
        {
            var tick = record.Tick;
            var shownPanel = UiRules.LookOf(record.Switches, 1UL << 0);
            var expectedDisplay = Within(tick, 40, 50) ? UiDisplay.Hidden : Within(tick, 0, 60) ? UiDisplay.Shown : UiDisplay.Authored;
            Assert.Equal(expectedDisplay, shownPanel.Display);
            var styledCard = UiRules.LookOf(record.Switches, 1UL << 2);
            Assert.Equal(Within(tick, 10, 15), styledCard.ClassIsOn(3, authored: false));
            Assert.Equal(!Within(tick, 15, 25), styledCard.ClassIsOn(3, authored: true));
            var button = UiRules.LookOf(record.Switches, 1UL << 4);
            Assert.Equal(!Within(tick, 20, 70), button.IsUsable(authored: true));
            var hint = UiRules.LookOf(record.Switches, 1UL << 1);
            Assert.Equal(Within(tick, 30, 90) ? UiVisibility.Invisible : UiVisibility.Authored, hint.Visibility);
            var slot = UiRules.LookOf(record.Switches, 1UL << 5);
            Assert.Equal(Within(tick, 70, 80), slot.TemplateIsAttached(1));
        }
    }

    static bool TryRead(in UiChannels channels, ushort key, out float value, out bool held)
    {
        var slot = UiChannelSlots.Find(channels.Live, channels.Keys, key);
        value = slot >= 0 ? channels.Values.Get(slot) : 0f;
        held = slot >= 0 && (channels.Held & (1 << slot)) != 0;
        return slot >= 0;
    }

    [Fact]
    public void AnimateMovesItsTargetsPropertyFromFromToToAndHoldsWhileTextAndUnheldPropertiesRestWhenTheirClipEnds()
    {
        var records = PlayBasics(TimelineTicks + 10, 0, out _);
        var fade = UiChannelKey.Of(FadeInAndHold.Target, UiProperty.Opacity);
        var slide = UiChannelKey.Of(SlideInWhileOn.Target, UiProperty.MoveX);
        var caption = UiChannelKey.OfText(CaptionWhileOn.Target);
        foreach (var record in records)
        {
            var tick = record.Tick;
            var channels = record.Channels;
            var playing = tick < TimelineTicks;
            Assert.True(TryRead(channels, fade, out var opacity, out var fadeHeld));
            Assert.True(fadeHeld);
            var expectedOpacity = tick < 59 ? FadeInAndHold.Ease.Evaluate(tick / 60f) : FadeInAndHold.Ease.Evaluate(1f);
            Assert.Equal(BitConverter.SingleToInt32Bits(expectedOpacity), BitConverter.SingleToInt32Bits(opacity));
            Assert.Equal(playing && Within(tick, 20, 40), TryRead(channels, slide, out var moveX, out var slideHeld));
            if (playing && Within(tick, 20, 40))
            {
                Assert.False(slideHeld);
                Assert.Equal(-300f + 300f * SlideInWhileOn.Ease.Evaluate((tick - 20) / 20f), moveX, 3);
            }
            Assert.Equal(playing && Within(tick, 60, 90), TryRead(channels, caption, out var textSlot, out _));
            if (playing && Within(tick, 60, 90))
                Assert.Equal(4f, textSlot);
        }
    }

    [Theory]
    [InlineData(100000000f, 1f)]
    [InlineData(100000000f, -3f)]
    [InlineData(-100000000f, 1f)]
    [InlineData(-100000000f, -3f)]
    [InlineData(7f, 1f)]
    [InlineData(-7f, -1f)]
    public void AnimateValueRetainsTheExactEasedEndpoint(float from, float to)
    {
        var clip = new AnimateClip
        {
            Target = Target(9), Property = UiProperty.Value,
            From = from, To = to, Ease = RampFromZeroToOne(), Hold = true
        };
        var forward = new TlFrame<AnimateClip>(
            new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 60, 60, 60, 0, default));
        var reverse = new TlFrame<AnimateClip>(
            new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 0, 60, 0, 0, FrameFlags.Reverse));
        var held = AnimateTrack.HoldTheLastValueWhenTheClipEnds(forward);
        Assert.Equal((ushort)1, held.Fed);
        Assert.Equal((ushort)1, held.Holds);
        Assert.Equal(UiChannelKey.Of(clip.Target, clip.Property), held.Keys.Get(0));
        Assert.Equal(BitConverter.SingleToInt32Bits(to), BitConverter.SingleToInt32Bits(held.Values.Get(0)));
        Assert.Equal(BitConverter.SingleToInt32Bits(to), BitConverter.SingleToInt32Bits(AnimateTrack.MoveThePropertyFromFromToTo(forward).Values.Get(0)));
        Assert.Equal(BitConverter.SingleToInt32Bits(from), BitConverter.SingleToInt32Bits(AnimateTrack.HoldTheLastValueWhenTheClipEnds(reverse).Values.Get(0)));
        Assert.Equal(BitConverter.SingleToInt32Bits(from), BitConverter.SingleToInt32Bits(AnimateTrack.MoveThePropertyFromFromToTo(reverse).Values.Get(0)));
    }

    [Fact]
    public void AnimateEndpointStillUsesTheAuthoredNonNormalizedEase()
    {
        var clip = new AnimateClip
        {
            Target = Target(9), Property = UiProperty.Value,
            From = 7f, To = 1f, Ease = TlCurve.Constant(.25f), Hold = true
        };
        var forward = new TlFrame<AnimateClip>(
            new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 60, 60, 60, 0, default));
        Assert.Equal(5.5f, AnimateTrack.HoldTheLastValueWhenTheClipEnds(forward).Values.Get(0));
        Assert.Equal(5.5f, AnimateTrack.MoveThePropertyFromFromToTo(forward).Values.Get(0));
        clip.Hold = false;
        var unheld = new TlFrame<AnimateClip>(
            new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 60, 60, 60, 0, default));
        Assert.Equal((ushort)0, AnimateTrack.HoldTheLastValueWhenTheClipEnds(unheld).Fed);
    }

    [Fact]
    public void AnimateValueObeysEndpointsAndKeepsOtherEasingArithmeticAcrossFiniteValues()
    {
        var negativeZero = BitConverter.Int32BitsToSingle(int.MinValue);
        var values = new[]
        {
            0f, negativeZero, 1e-6f, -1e-6f, .125f, -.125f, .1f, -.1f,
            1f, -1f, 7f, -7f, 1000f, -1000f, 16777216f, -16777216f,
            33554432f, -33554432f, 100000000f, -100000000f
        };
        var samples = new[]
        {
            0f, negativeZero, 1e-7f, -1e-7f, .125f, .5f, MathF.BitDecrement(1f),
            1f, MathF.BitIncrement(1f), -.25f, 1.25f, 2f
        };
        var curves = new TlCurve[samples.Length + 2];
        for (var i = 0; i < samples.Length; i++)
            curves[i] = TlCurve.Constant(samples[i]);
        curves[samples.Length] = RampFromZeroToOne();
        var custom = default(TlCurve);
        var pattern = new[] { -.25f, 0f, .5f, 1f, 1.25f, .375f };
        for (var i = 0; i < TlCurve.Samples; i++)
            custom[i] = pattern[i % pattern.Length];
        custom[TlCurve.Samples - 1] = 1.25f;
        curves[samples.Length + 1] = custom;

        var ticks = new ushort[] { 0, 1, 17, 30, 59, 60 };
        var key = UiChannelKey.Of(Target(9), UiProperty.Value);
        var checkedFeeds = 0;
        foreach (var from in values)
        foreach (var to in values)
        foreach (var ease in curves)
        {
            var clip = new AnimateClip
            {
                Target = Target(9), Property = UiProperty.Value,
                From = from, To = to, Ease = ease, Hold = true
            };
            for (var i = 0; i < ticks.Length; i++)
            {
                var tick = ticks[i];
                var flags = i % 2 == 0 ? default : FrameFlags.Reverse;
                var frame = new TlFrame<AnimateClip>(
                    new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, tick, 60, tick, 0, flags));
                Check(AnimateTrack.MoveThePropertyFromFromToTo(frame), from, to, ease.Evaluate(tick / 60f), key);
                checkedFeeds++;
            }
            var forward = new TlFrame<AnimateClip>(
                new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 60, 60, 60, 0, default));
            var reverse = new TlFrame<AnimateClip>(
                new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 0, 60, 0, 0, FrameFlags.Reverse));
            Check(AnimateTrack.HoldTheLastValueWhenTheClipEnds(forward), from, to, ease.Evaluate(1f), key);
            Check(AnimateTrack.HoldTheLastValueWhenTheClipEnds(reverse), from, to, ease.Evaluate(0f), key);
            checkedFeeds += 2;
        }
        Assert.Equal(44800, checkedFeeds);

        static void Check(in UiChannelFeed feed, float from, float to, float eased, ushort key)
        {
            Assert.Equal((ushort)1, feed.Fed);
            Assert.Equal((ushort)1, feed.Holds);
            Assert.Equal(key, feed.Keys.Get(0));
            float expected;
            if (eased == 0f)
                expected = from;
            else if (eased == 1f)
                expected = to;
            else
            {
                var delta = (float)((double)to - from);
                var offset = (float)((double)delta * eased);
                expected = (float)((double)from + offset);
            }
            var actual = feed.Values.Get(0);
            var expectedBits = BitConverter.SingleToInt32Bits(expected);
            var actualBits = BitConverter.SingleToInt32Bits(actual);
            if (expectedBits != actualBits)
                Assert.Fail($"From {from:R}, To {to:R}, eased {eased:R}: expected {expectedBits:X8}, actual {actualBits:X8}");
        }
    }

    [Fact]
    public void AnimateFiniteOppositeEndpointsStayFiniteAtNormalizedInteriorWeights()
    {
        var largest = float.MaxValue;
        var pairs = new[]
        {
            (largest, -largest), (-largest, largest),
            (largest, -largest * .5f), (-largest, largest * .5f)
        };
        var weights = new[] { float.Epsilon, .25f, .5f, .75f, MathF.BitDecrement(1f) };
        var checkedFeeds = 0;
        foreach (var (from, to) in pairs)
        foreach (var weight in weights)
        {
            var clip = new AnimateClip
            {
                Target = Target(9), Property = UiProperty.Value,
                From = from, To = to, Ease = TlCurve.Constant(weight), Hold = true
            };
            var eased = clip.Ease.Evaluate(.5f);
            Assert.Equal(BitConverter.SingleToInt32Bits(weight), BitConverter.SingleToInt32Bits(eased));
            Assert.True(float.IsInfinity((float)((double)to - from)));
            var expected = (float)((1d - eased) * from + (double)eased * to);
            if (from == -to && (eased == .25f || eased == .5f || eased == .75f))
            {
                var simple = eased == .25f ? from * .5f : eased == .75f ? to * .5f : 0f;
                Assert.Equal(BitConverter.SingleToInt32Bits(simple), BitConverter.SingleToInt32Bits(expected));
            }
            Assert.True(float.IsFinite(expected));
            foreach (var flags in new[] { FrameFlags.None, FrameFlags.Reverse })
            {
                var frame = new TlFrame<AnimateClip>(
                    new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 30, 60, 30, 0, flags));
                var feed = AnimateTrack.MoveThePropertyFromFromToTo(frame);
                Assert.Equal((ushort)1, feed.Fed);
                Assert.Equal((ushort)1, feed.Holds);
                Assert.Equal(UiChannelKey.Of(clip.Target, clip.Property), feed.Keys.Get(0));
                var actual = feed.Values.Get(0);
                Assert.True(float.IsFinite(actual));
                Assert.InRange(actual, MathF.Min(from, to), MathF.Max(from, to));
                Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
                checkedFeeds++;
            }
        }
        Assert.Equal(40, checkedFeeds);
    }

    [Fact]
    public void ExtremeOvershootAndNonfiniteEndpointsKeepTheirExistingArithmetic()
    {
        var pairs = new[]
        {
            (float.MaxValue, -float.MaxValue), (-float.MaxValue, float.MaxValue),
            (float.PositiveInfinity, 1f), (1f, float.NegativeInfinity),
            (float.NaN, 1f), (1f, float.NaN)
        };
        foreach (var (from, to) in pairs)
        foreach (var weight in new[] { -.25f, 0f, .5f, 1f, 1.25f })
        {
            if (float.IsFinite(from) && float.IsFinite(to) && weight == .5f)
                continue;
            var clip = new AnimateClip
            {
                Target = Target(9), Property = UiProperty.Value,
                From = from, To = to, Ease = TlCurve.Constant(weight), Hold = true
            };
            var eased = clip.Ease.Evaluate(.5f);
            var frame = new TlFrame<AnimateClip>(
                new Frame<TlNoSettings<AnimateClip>, AnimateClip>(default, clip, 30, 60, 30, 0, default));
            var actual = AnimateTrack.MoveThePropertyFromFromToTo(frame).Values.Get(0);
            var delta = (float)((double)to - from);
            var offset = (float)((double)delta * eased);
            var expected = eased == 0f ? from : eased == 1f ? to : (float)((double)from + offset);
            if (float.IsNaN(expected))
                Assert.True(float.IsNaN(actual));
            else
                Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
        }
    }

    [Fact]
    public void ChannelKeysCarryTheTargetAndThePropertySoTwoClipsOnOneTargetDoNotCollide()
    {
        var opacity = UiChannelKey.Of(Target(9), UiProperty.Opacity);
        var scale = UiChannelKey.Of(Target(9), UiProperty.Scale);
        Assert.NotEqual(opacity, scale);
        Assert.Equal(9, UiChannelKey.TargetOf(scale));
        Assert.Equal((byte)UiProperty.Scale, UiChannelKey.PropertyOf(scale));
        Assert.Equal(UiChannelKey.TextProperty, UiChannelKey.PropertyOf(UiChannelKey.OfText(Target(63))));
        Assert.Equal(63, UiChannelKey.TargetOf(UiChannelKey.OfText(Target(63))));
    }

    [Fact]
    public void SignalAndFocusAreRaisedOnceOnTheTickTheirClipStarts()
    {
        var records = PlayBasics(TimelineTicks, 0, out _);
        Assert.Equal(new[] { 45 }, records.Where(r => r.SignalCodes.Length > 0).Select(r => r.Tick).ToArray());
        Assert.Equal(new[] { 7 }, records.SelectMany(r => r.SignalCodes).ToArray());
        Assert.Equal(new[] { 50 }, records.Where(r => r.FocusIds.Length > 0).Select(r => r.Tick).ToArray());
        Assert.Equal(new[] { 3 }, records.SelectMany(r => r.FocusIds).ToArray());
    }

    [Fact]
    public void ASecondPlayOfTheBasicsTimelineReplaysEveryClipAndAllocatesNothing()
    {
        const int replayAtStep = TimelineTicks + 5;
        var records = PlayBasics(replayAtStep + TimelineTicks, replayAtStep, out var allocatedDuringReplay);
        var replay = records.Where(r => r.Tick >= replayAtStep).ToList();
        Assert.Equal(60, replay.Count(r => On(r.Switches.Show, 0)));
        Assert.Equal(new[] { 7 }, replay.SelectMany(r => r.SignalCodes).ToArray());
        Assert.Equal(new[] { 3 }, replay.SelectMany(r => r.FocusIds).ToArray());
        Assert.Equal(0L, allocatedDuringReplay);
    }
}
