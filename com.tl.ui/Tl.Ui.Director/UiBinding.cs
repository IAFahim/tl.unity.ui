using Tl;
using Tl.Unity;
using UnityEngine;

namespace TlUi
{
    [ExecuteAlways, RequireComponent(typeof(TlUiScreen))]
    public abstract class UiBinding<T> : TlBinding<T> where T : unmanaged
    {
        TlUiScreen screen;

        public sealed override ITlTickEnd TickEnd => screen = GetComponent<TlUiScreen>();

        public sealed override void ResetState() { }

        protected sealed override void Apply(in T value, int tick, int within, int length)
        {
            if (screen == null || !screen.isActiveAndEnabled)
                return;
            var frame = new Frame<TlNoSettings<T>, T>(default, value, (ushort)tick, (ushort)length, (ushort)within, 0, default);
            Receive(screen, new TlFrame<T>(frame));
        }

        protected abstract void Receive(TlUiScreen target, in TlFrame<T> frame);

        void OnDisable()
        {
            if (screen != null)
                screen.ClearScreen(typeof(T) != typeof(Tl.Ui.AnimateClip));
        }
    }
}
