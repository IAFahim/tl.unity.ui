using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiDisable : UiBinding<DisableClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<DisableClip> frame)
        {
            target.Add(DisableTrack.DisableTheTargetWhileOn(frame));
        }
    }
}
