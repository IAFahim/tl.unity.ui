using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiShow : UiBinding<ShowClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<ShowClip> frame)
        {
            target.Add(ShowTrack.ShowTheTargetWhileOn(frame));
        }
    }
}
