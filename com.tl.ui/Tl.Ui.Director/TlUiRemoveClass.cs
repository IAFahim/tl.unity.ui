using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiRemoveClass : UiBinding<RemoveClassClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<RemoveClassClip> frame)
        {
            target.Add(RemoveClassTrack.RemoveTheClassWhileOn(frame));
        }
    }
}
