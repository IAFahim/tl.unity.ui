using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiAddClass : UiBinding<AddClassClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<AddClassClip> frame)
        {
            target.Add(AddClassTrack.AddTheClassWhileOn(frame));
        }
    }
}
