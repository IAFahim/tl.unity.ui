using System;
using System.Collections.Generic;
using Tl.Ui;
using Tl.Unity;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Playables;
using UnityEngine.UIElements;

namespace TlUi
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(PanelRenderer))]
    [AddComponentMenu("Tl UI/Tl UI Screen")]
    public sealed class TlUiScreen : MonoBehaviour, ITlTickEnd
    {
        [Tooltip("Element names in UI Builder. Each list index is the Target Id stored in clips.")]
        public List<string> TargetNames = new List<string>();
        public List<string> ClassSlots = new List<string>();
        public List<VisualTreeAsset> TemplateSlots = new List<VisualTreeAsset>();
        public List<string> TextSlots = new List<string>();
        public UnityEvent<int> OnSignal = new UnityEvent<int>();

        readonly List<ScreenElement> elements = new List<ScreenElement>();
        readonly Dictionary<string, string[]> prefixes = new Dictionary<string, string[]>();
        readonly List<byte> signals = new List<byte>();
        readonly List<byte> focus = new List<byte>();
        PanelRenderer panel;
        TlDirector owner;
        PlayableDirector player;
        UiSwitches switches;
        UiChannelFeed feed;
        UiChannelFeed ends;
        UiChannels channels;
        int skipThrough = -1;
        int revision;
        bool resolved;
        uint tickRate;

        public VisualElement Root { get; private set; }

        UiView View => new UiView(ClassSlots, TextSlots, TemplateSlots, prefixes);

        PanelRenderer.VersionedUIReloadCallback reload;

        void OnEnable()
        {
            panel = GetComponent<PanelRenderer>();
            reload ??= Reload;
            panel.RegisterUIReloadCallback(reload);
        }

        void OnDisable()
        {
            if (panel != null)
                panel.UnregisterUIReloadCallback(reload);
            ClearScreen();
            Root = null;
            prefixes.Clear();
        }

        void Reload(PanelRenderer source, VisualElement root, int version)
        {
            Root = root;
            ResolveTargets();
        }

        public void ResolveTargets()
        {
            Restore();
            if (Root != null && !Root.resourcesReleased)
                Collect(Root);
            resolved = true;
        }

        void Collect(VisualElement parent)
        {
            for (var index = 0; index < parent.hierarchy.childCount; index++)
            {
                var child = parent.hierarchy[index];
                ulong ids = 0;
                for (var id = 0; id < TargetNames.Count && id <= UiIds.HighestId; id++)
                    if (!string.IsNullOrEmpty(TargetNames[id]) && TargetNames[id] == child.name)
                        ids |= UiIds.BitOf((byte)id);
                if (ids != 0)
                {
                    var state = new ScreenElement(child);
                    View.CaptureAuthoredState(state);
                    state.Ids = ids;
                    elements.Add(state);
                }
                Collect(child);
            }
        }

        void Restore()
        {
            foreach (var element in elements)
                if (!element.Element.resourcesReleased)
                    View.RestoreAuthoredState(element);
            elements.Clear();
            resolved = false;
        }

        public bool TryBeginTicks(TlDirector director, uint rate)
        {
            if (owner != null && owner != director)
                return false;
            tickRate = rate;
            owner = director;
            player = director.GetComponent<PlayableDirector>();
            ClearScreen();
            if (player.time > 0)
                skipThrough = (int)Math.Round(player.time * rate);
            return true;
        }

        public void ResetTicks(TlDirector director)
        {
            if (owner != director)
                return;
            ClearScreen();
            skipThrough = (int)Math.Round(player.time * tickRate);
        }

        public void ReleaseTicks(TlDirector director)
        {
            if (owner != director)
                return;
            owner = null;
            player = null;
            ClearScreen();
        }

        internal void ClearScreen(bool preserveHeldChannels = false)
        {
            revision++;
            switches = default;
            feed = default;
            ends = default;
            if (preserveHeldChannels)
                UiChannelKind.Idle(ref channels);
            else
                channels = default;
            skipThrough = -1;
            signals.Clear();
            focus.Clear();
            Restore();
            if (preserveHeldChannels && channels.Live != 0 && isActiveAndEnabled && Root != null && !Root.resourcesReleased)
            {
                Collect(Root);
                resolved = true;
                var view = View;
                foreach (var state in elements)
                    if (!state.Element.resourcesReleased)
                        ApplyChannels(state, view);
            }
        }

        void ApplyChannels(ScreenElement state, in UiView view)
        {
            var values = UiView.ChannelLookOf(state.Ids, channels);
            if (!values.Equals(state.ShownChannels))
            {
                view.ApplyChannelLook(state.Element, state.ShownChannels, values, state.AuthoredText, state.AuthoredValue, state.AuthoredWholeValue, state.Inline);
                state.ShownChannels = values;
            }
        }

        internal void Add(in UiSwitches value) => UiIds.Merge(ref switches, value);
        internal void Add(in UiChannelFeed value) => UiChannelKind.Combine(ref feed, value);
        internal void Hold(in UiChannelFeed value) => UiChannelKind.Combine(ref ends, value);
        internal void Signal(byte code) => signals.Add(code);
        internal void Focus(byte id) => focus.Add(id);

        public void EndTick(TlDirector director, int tick, uint rate)
        {
            if (owner != director || !isActiveAndEnabled)
                return;
            if (Root != null && !resolved)
                ResolveTargets();
            UiChannelKind.Combine(ref feed, ends);
            UiChannelKind.Apply(feed, ref channels);
            feed = default;
            ends = default;
            var view = View;
            foreach (var state in elements)
            {
                if (state.Element.resourcesReleased)
                    continue;
                var look = UiRules.LookOf(switches, state.Ids);
                if (!look.Equals(state.ShownLook))
                {
                    view.ApplyLook(state.Element, state.Attached, state.AuthoredEnabled, state.AuthoredClasses, look, state.Inline);
                    state.ShownLook = look;
                }
                ApplyChannels(state, view);
            }
            switches = default;
            if (tick > skipThrough && Application.isPlaying)
            {
                var token = revision;
                for (var index = 0; index < signals.Count; index++)
                {
                    OnSignal.Invoke(signals[index]);
                    if (token != revision)
                        return;
                }
                for (var index = 0; index < focus.Count; index++)
                {
                    foreach (var state in elements)
                        if (!state.Element.resourcesReleased && (state.Ids & UiIds.BitOf(focus[index])) != 0)
                        {
                            state.Element.Focus();
                            if (token != revision)
                                return;
                            break;
                        }
                }
            }
            signals.Clear();
            focus.Clear();
        }
    }
}
