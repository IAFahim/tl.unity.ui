using System.Runtime.CompilerServices;
using Tl;

namespace Tl.Ui
{
    [TlClip("UI/Animate")]
    public struct AnimateClip
    {
        public UiTargetRef Target;
        public UiProperty Property;
        public float From;
        public float To;
        public TlCurve Ease;
        public bool Hold;
    }

    public struct AnimateTrack : ITlTrack<AnimateClip>
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float PropertyValueAt(in AnimateClip clip, float progress)
        {
            var eased = clip.Ease.Evaluate(progress);
            if (eased == 0f) return clip.From;
            if (eased == 1f) return clip.To;
            var span = clip.To - clip.From;
            return float.IsInfinity(span) ? LerpOverflow(clip.From, clip.To, eased, span) : clip.From + span * eased;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static float LerpOverflow(float from, float to, float eased, float span)
            => !float.IsNaN(from) && !float.IsInfinity(from) && !float.IsNaN(to) && !float.IsInfinity(to) && eased > 0f && eased < 1f
                ? (float)((double)from + ((double)to - from) * eased)
                : from + span * eased;

        [Feeds(typeof(UiChannelKind))]
        public static UiChannelFeed MoveThePropertyFromFromToTo(in TlFrame<AnimateClip> frame)
            => UiChannelFeed.One(UiChannelKey.Of(frame.Clip.Target, frame.Clip.Property), PropertyValueAt(frame.Clip, frame.Progress), frame.Clip.Hold);

        [Pulse(typeof(UiChannelKind), On = ClipEvent.End)]
        public static UiChannelFeed HoldTheLastValueWhenTheClipEnds(in TlFrame<AnimateClip> frame)
            => frame.Clip.Hold
                ? UiChannelFeed.One(UiChannelKey.Of(frame.Clip.Target, frame.Clip.Property), PropertyValueAt(frame.Clip, frame.Direction > 0 ? 1f : 0f), true)
                : default;
    }

    [TlClip("UI/Text")]
    public struct TextClip
    {
        public UiTargetRef Target;
        public UiTextRef Text;
    }

    public struct TextTrack : ITlTrack<TextClip>
    {
        [Feeds(typeof(UiChannelKind))]
        public static UiChannelFeed ShowTheTextWhileOn(in TlFrame<TextClip> frame)
            => UiChannelFeed.One(UiChannelKey.OfText(frame.Clip.Target), frame.Clip.Text.Slot, false);
    }
}
