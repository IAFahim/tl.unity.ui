using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiAnimate : UiBinding<AnimateClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<AnimateClip> frame)
        {
            target.Add(AnimateTrack.MoveThePropertyFromFromToTo(frame));
            if (frame.WithinClip + 1 == frame.ClipLength && frame.Clip.Hold)
                target.Hold(AnimateTrack.HoldTheLastValueWhenTheClipEnds(frame));
        }
    }
}
