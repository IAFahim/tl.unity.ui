using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiFocus : UiBinding<FocusClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<FocusClip> frame)
        {
            if (frame.WithinClip == 0 && frame.Direction > 0)
                target.Focus(frame.Clip.Target.Id);
        }
    }
}
