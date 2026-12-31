using Tl.Ui;
using Xunit;

namespace Tl.Ui.Tests;

public sealed class UiRulesTests
{
    sealed class ClassNames : IUiClassList
    {
        readonly HashSet<string> _names;

        public ClassNames(params string[] names) => _names = new HashSet<string>(names);

        public bool HasClass(string className) => _names.Contains(className);
    }

    [Fact]
    public void ATargetAddressedByTwoIdsTakesTheStrongerSwitchOfEach()
    {
        var switches = new UiSwitches { Show = 1UL << 3, Hide = 1UL << 9, Enable = 1UL << 3, Disable = 1UL << 9, Add2 = 1UL << 3, Remove2 = 1UL << 9 };
        var addressedByThreeAndNine = UiRules.LookOf(switches, 1UL << 3 | 1UL << 9);
        Assert.Equal(UiDisplay.Hidden, addressedByThreeAndNine.Display);
        Assert.Equal(UiUsable.Unusable, addressedByThreeAndNine.Usable);
        Assert.False(addressedByThreeAndNine.ClassIsOn(2, authored: true));
        var addressedByThreeOnly = UiRules.LookOf(switches, 1UL << 3);
        Assert.Equal(UiDisplay.Shown, addressedByThreeOnly.Display);
        Assert.True(addressedByThreeOnly.IsUsable(authored: false));
        Assert.True(addressedByThreeOnly.ClassIsOn(2, authored: false));
        var untouched = UiRules.LookOf(switches, 1UL << 20);
        Assert.Equal(default(UiLook), untouched);
        Assert.True(untouched.IsUsable(authored: true));
        Assert.False(untouched.IsUsable(authored: false));
    }

    [Fact]
    public void TouchedIdsNamesExactlyTheIdsWhoseSwitchesChanged()
    {
        var before = new UiSwitches { Show = 0b0011, Attach7 = 1UL << 40 };
        var after = new UiSwitches { Show = 0b0110, Attach7 = 1UL << 40, Remove5 = 1UL << 63 };
        Assert.Equal(0b0101UL | 1UL << 63, UiRules.TouchedIds(before, after));
        Assert.Equal(0UL, UiRules.TouchedIds(after, after));
    }

    [Fact]
    public void TouchedTargetsOfChannelsNamesTheTargetsWhosePropertiesStartStopOrChange()
    {
        var before = default(UiChannels);
        before.Live = 0b011;
        before.Keys.Set(0, UiChannelKey.Of(new UiTargetRef { Id = 1 }, UiProperty.Opacity));
        before.Values.Set(0, 1f);
        before.Keys.Set(1, UiChannelKey.Of(new UiTargetRef { Id = 2 }, UiProperty.Scale));
        before.Values.Set(1, 2f);
        var after = before;
        after.Live = 0b110;
        after.Values.Set(1, 3f);
        after.Keys.Set(2, UiChannelKey.Of(new UiTargetRef { Id = 5 }, UiProperty.MoveY));
        after.Values.Set(2, 9f);
        Assert.Equal(1UL << 1 | 1UL << 2 | 1UL << 5, UiRules.TouchedTargetsOfChannels(before, after));
        var quietChange = after;
        quietChange.Values.Set(0, 42f);
        Assert.Equal(0UL, UiRules.TouchedTargetsOfChannels(after, quietChange));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void HoldOnlyChangesDoNotMarkVisualTargetsTouched(bool beforeHeld, bool afterHeld)
    {
        var opacity = UiChannelKey.Of(new UiTargetRef { Id = 3 }, UiProperty.Opacity);
        var scale = UiChannelKey.Of(new UiTargetRef { Id = 4 }, UiProperty.Scale);
        var before = default(UiChannels);
        Assert.True(UiChannelSlots.Write(ref before, opacity, 0.5f, beforeHeld));
        Assert.True(UiChannelSlots.Write(ref before, scale, 2f, true));
        var after = before;
        Assert.True(UiChannelSlots.Write(ref after, opacity, 0.5f, afterHeld));

        Assert.Equal(before.Live, after.Live);
        Assert.NotEqual(before.Held, after.Held);
        var opacitySlot = UiChannelSlots.Find(after.Live, after.Keys, opacity);
        var scaleSlot = UiChannelSlots.Find(after.Live, after.Keys, scale);
        Assert.Equal(afterHeld, (after.Held & (1 << opacitySlot)) != 0);
        Assert.NotEqual(0, after.Held & (1 << scaleSlot));
        Assert.Equal(0UL, UiRules.TouchedTargetsOfChannels(before, after));

        var changed = after;
        Assert.True(UiChannelSlots.Write(ref changed, opacity, 0.75f, afterHeld));
        Assert.Equal(1UL << 3, UiRules.TouchedTargetsOfChannels(after, changed));
    }

    [Fact]
    public void MergingTwoHostsKeepsOnePropertyPerTargetAndBothHostsValues()
    {
        var first = default(UiChannels);
        first.Live = 1;
        first.Held = 1;
        first.Keys.Set(0, UiChannelKey.Of(new UiTargetRef { Id = 3 }, UiProperty.Opacity));
        first.Values.Set(0, 0.25f);
        var second = default(UiChannels);
        second.Live = 0b100;
        second.Keys.Set(2, UiChannelKey.Of(new UiTargetRef { Id = 4 }, UiProperty.Rotate));
        second.Values.Set(2, 90f);
        var total = default(UiChannels);
        UiRules.MergeChannels(ref total, first);
        UiRules.MergeChannels(ref total, second);
        Assert.Equal((ushort)0b11, total.Live);
        Assert.Equal((ushort)0b01, total.Held);
        Assert.Equal(0.25f, total.Values.Get(UiChannelSlots.Find(total.Live, total.Keys, UiChannelKey.Of(new UiTargetRef { Id = 3 }, UiProperty.Opacity))));
        Assert.Equal(90f, total.Values.Get(UiChannelSlots.Find(total.Live, total.Keys, UiChannelKey.Of(new UiTargetRef { Id = 4 }, UiProperty.Rotate))));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void MergingHostsKeepsValueAndHoldOfTheLastWriter(bool earlierHeld, bool laterHeld)
    {
        var opacity = UiChannelKey.Of(new UiTargetRef { Id = 3 }, UiProperty.Opacity);
        var rotation = UiChannelKey.Of(new UiTargetRef { Id = 4 }, UiProperty.Rotate);
        var scale = UiChannelKey.Of(new UiTargetRef { Id = 5 }, UiProperty.Scale);
        var earlier = default(UiChannels);
        Assert.True(UiChannelSlots.Write(ref earlier, opacity, 0.25f, earlierHeld));
        Assert.True(UiChannelSlots.Write(ref earlier, rotation, 90f, true));
        var later = default(UiChannels);
        Assert.True(UiChannelSlots.Write(ref later, scale, 2f, false));
        Assert.True(UiChannelSlots.Write(ref later, opacity, 0.75f, laterHeld));
        var total = default(UiChannels);
        UiRules.MergeChannels(ref total, earlier);
        UiRules.MergeChannels(ref total, later);

        var opacitySlot = UiChannelSlots.Find(total.Live, total.Keys, opacity);
        var rotationSlot = UiChannelSlots.Find(total.Live, total.Keys, rotation);
        var scaleSlot = UiChannelSlots.Find(total.Live, total.Keys, scale);
        Assert.Equal(0.75f, total.Values.Get(opacitySlot));
        Assert.Equal(90f, total.Values.Get(rotationSlot));
        Assert.Equal(2f, total.Values.Get(scaleSlot));
        Assert.Equal(laterHeld, (total.Held & (1 << opacitySlot)) != 0);
        Assert.NotEqual(0, total.Held & (1 << rotationSlot));
        Assert.Equal(0, total.Held & (1 << scaleSlot));

        UiChannelKind.Idle(ref total);
        Assert.Equal(laterHeld ? opacitySlot : -1, UiChannelSlots.Find(total.Live, total.Keys, opacity));
        Assert.Equal(rotationSlot, UiChannelSlots.Find(total.Live, total.Keys, rotation));
        Assert.Equal(-1, UiChannelSlots.Find(total.Live, total.Keys, scale));
    }

    [Fact]
    public void RevealedLengthRoundsAndClamps()
    {
        Assert.Equal(0, UiRules.RevealedLength(10, -1f));
        Assert.Equal(5, UiRules.RevealedLength(10, 0.5f));
        Assert.Equal(10, UiRules.RevealedLength(10, 2f));
        Assert.Equal(3, UiRules.RevealedLength(10, 0.26f));
    }

    [Fact]
    public void RevealedLengthOfANotANumberRevealIsNothingSoTheTextPrefixIndexStaysInRange()
    {
        Assert.Equal(0, UiRules.RevealedLength(10, float.NaN));
        Assert.Equal(0, UiRules.RevealedLength(0, float.NaN));
        Assert.Equal(10, UiRules.RevealedLength(10, float.PositiveInfinity));
        Assert.Equal(0, UiRules.RevealedLength(10, float.NegativeInfinity));
    }


    [Theory]
    [InlineData(0f, 0)]
    [InlineData(0.25f, 1)]
    [InlineData(0.5f, 1)]
    [InlineData(0.75f, 3)]
    [InlineData(59f / 60f, 4)]
    [InlineData(1f, 4)]
    public void RevealedTextNeverEndsBetweenAValidSurrogatePair(float reveal, int expected)
    {
        Assert.Equal(expected, UiRules.RevealedLength("A\U0001F600B", reveal));
    }

    [Fact]
    public void TextRevealMatchesNumericLengthsForAsciiAndUnpairedSurrogates()
    {
        var texts = new[] { "", "a", new string('x', 47), new string('x', 257),
            "\uD800X", "X\uDC00", "\uD800\uD800", "\uDC00\uDC00", "A\uD800B\uDC00C", "\uDC00\uD800" };
        foreach (var text in texts)
        {
            for (var step = -1; step <= 257; step++)
            {
                var reveal = step / 256f;
                Assert.Equal(UiRules.RevealedLength(text.Length, reveal), UiRules.RevealedLength(text, reveal));
            }
            foreach (var reveal in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
                Assert.Equal(UiRules.RevealedLength(text.Length, reveal), UiRules.RevealedLength(text, reveal));
        }

        const string mixed = "\uDC00A\U0001F600\uD800";
        Assert.Equal(1, UiRules.RevealedLength(mixed, 0.2f));
        Assert.Equal(2, UiRules.RevealedLength(mixed, 0.6f));
        Assert.Equal(4, UiRules.RevealedLength(mixed, 0.8f));
        Assert.Equal(5, UiRules.RevealedLength(mixed, 1f));
        Assert.Equal(0, UiRules.RevealedLength("\U00010000", 0.5f));
        Assert.Equal(0, UiRules.RevealedLength("\U0010FFFF", 0.5f));
    }

    [Fact]
    public void EveryRevealOfASeededValidUtf16StringKeepsItsPrefixWellFormed()
    {
        var random = new Random(930218);
        for (var example = 0; example < 128; example++)
        {
            var builder = new System.Text.StringBuilder();
            for (var i = 0; i < 11; i++)
            {
                if (random.Next(2) == 0)
                    builder.Append((char)('a' + random.Next(26)));
                else
                    builder.Append(char.ConvertFromUtf32(random.Next(0x10000, 0x110000)));
            }
            var text = builder.ToString();
            int previous = 0;
            for (int step = 0; step <= 128; step++)
            {
                var reveal = step / 128f;
                int length = UiRules.RevealedLength(text, reveal);
                int requested = UiRules.RevealedLength(text.Length, reveal);
                Assert.InRange(length, previous, text.Length);
                Assert.InRange(length, Math.Max(0, requested - 1), requested);
                int reference = 0;
                while (reference < requested)
                {
                    int width = char.IsHighSurrogate(text[reference]) ? 2 : 1;
                    if (reference + width > requested) break;
                    reference += width;
                }
                Assert.Equal(reference, length);
                for (int i = 0; i < length; i++)
                {
                    if (char.IsHighSurrogate(text[i]))
                    {
                        Assert.True(i + 1 < length && char.IsLowSurrogate(text[i + 1]));
                        i++;
                    }
                    else
                        Assert.False(char.IsLowSurrogate(text[i]));
                }
                previous = length;
            }
            Assert.Equal(text.Length, previous);
        }
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData("\n")]
    [InlineData("\r")]
    [InlineData("\r\n")]
    [InlineData("\f")]
    [InlineData(" \t\r\n\f ")]
    public void DescendantSelectorsTreatCssWhitespaceAsTheSameSeparator(string separator)
    {
        var steps = UiSelector.Parse(separator + ".shop-card" + separator + "VisualElement#actions" + separator + "Button#buy.primary" + separator);
        Assert.Equal(3, steps.Length);
        Assert.True(steps[0].Matches("VisualElement", "card7", new ClassNames("shop-card", "large")));
        Assert.False(steps[0].Matches("VisualElement", "card7", new ClassNames("large")));
        Assert.True(steps[1].Matches("VisualElement", "actions", new ClassNames()));
        Assert.False(steps[1].Matches("VisualElement", "other", new ClassNames()));
        Assert.True(steps[2].Matches("Button", "buy", new ClassNames("primary")));
        Assert.False(steps[2].Matches("Button", "buy", new ClassNames("secondary")));
        Assert.False(steps[2].Matches("Label", "buy", new ClassNames("primary")));
        Assert.False(steps[2].Matches("Button", "Buy", new ClassNames("primary")));
        Assert.Empty(UiSelector.Parse(separator));
    }

    [Fact]
    public void SelectorWordsKeepOtherCharactersLiteralAndCompoundSelectorsUnchanged()
    {
        foreach (var literal in new[] { "buy\u00a0now", "buy\vnow", "buy\u2003now" })
        {
            var step = Assert.Single(UiSelector.Parse("Button#" + literal + ".primary.large"));
            Assert.True(step.Matches("Button", literal, new ClassNames("primary", "large")));
            Assert.False(step.Matches("Button", "buy now", new ClassNames("primary", "large")));
            Assert.False(step.Matches("Button", literal, new ClassNames("primary")));
        }
        Assert.Empty(UiSelector.Parse(""));
        Assert.Empty(UiSelector.Parse(null!));
    }

    [Fact]
    public void SelectorsParseIntoStepsThatMatchTypeNameAndClasses()
    {
        var steps = UiSelector.Parse("  .shop-card   Button#buy.primary ");
        Assert.Equal(2, steps.Length);
        Assert.True(steps[0].Matches("VisualElement", "card7", new ClassNames("shop-card", "big")));
        Assert.False(steps[0].Matches("VisualElement", "card7", new ClassNames("big")));
        Assert.True(steps[1].Matches("Button", "buy", new ClassNames("primary")));
        Assert.False(steps[1].Matches("Label", "buy", new ClassNames("primary")));
        Assert.False(steps[1].Matches("Button", "sell", new ClassNames("primary")));
        Assert.Empty(UiSelector.Parse(""));
    }
}
