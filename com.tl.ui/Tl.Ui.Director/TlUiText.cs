using Tl;
using Tl.Ui;
using UnityEngine;

namespace TlUi
{
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class TlUiText : UiBinding<TextClip>
    {
        protected override void Receive(TlUiScreen target, in TlFrame<TextClip> frame)
        {
            target.Add(TextTrack.ShowTheTextWhileOn(frame));
        }
    }
}
