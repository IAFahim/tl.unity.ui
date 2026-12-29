using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiHide : UiBinding<HideClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<HideClip> frame)
        {
            target.Add(HideTrack.HideTheTargetWhileOn(frame));
        }
    }
}
