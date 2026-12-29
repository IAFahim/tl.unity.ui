using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiEnable : UiBinding<EnableClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<EnableClip> frame)
        {
            target.Add(EnableTrack.EnableTheTargetWhileOn(frame));
        }
    }
}
