using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiAttach : UiBinding<AttachClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<AttachClip> frame)
        {
            target.Add(AttachTrack.AttachTheTemplateWhileOn(frame));
        }
    }
}
