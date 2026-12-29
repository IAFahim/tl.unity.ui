using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiSignal : UiBinding<SignalClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<SignalClip> frame)
        {
            if (frame.WithinClip == 0 && frame.Direction > 0)
                target.Signal(frame.Clip.Code);
        }
    }
}
