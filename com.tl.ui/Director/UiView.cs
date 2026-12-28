using System;
using System.Collections.Generic;
using Tl.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    public readonly struct UiView
    {
        readonly List<string> ClassSlots;
        readonly List<string> TextSlots;
        readonly List<VisualTreeAsset> TemplateSlots;
        readonly Dictionary<string, string[]> _revealPrefixes;
        readonly Action<VisualTreeAsset, VisualElement, string> warn;

        public UiView(List<string> classes, List<string> texts, List<VisualTreeAsset> templates,
            Dictionary<string, string[]> prefixes, Action<VisualTreeAsset, VisualElement, string> warning = null)
        {
            ClassSlots = classes;
            TextSlots = texts;
            TemplateSlots = templates;
            _revealPrefixes = prefixes;
            warn = warning;
        }

        public UiElementState CaptureAuthoredState(VisualElement element)
        {
            var state = new UiElementState(element)
            {
                AuthoredEnabled = element.enabledSelf,
                AuthoredText = element is TextElement text ? text.text : null,
                AuthoredValue = element is INotifyValueChanged<float> valued ? valued.value : element is INotifyValueChanged<int> whole ? whole.value : 0f,
            };
            for (var slot = 0; slot < ClassSlots.Count && slot < UiIds.SlotCount; slot++)
                if (!string.IsNullOrEmpty(ClassSlots[slot]) && element.ClassListContains(ClassSlots[slot]))
                    state.AuthoredClasses |= (byte)(1 << slot);
            return state;
        }

        public UiElementState CaptureInlineState(VisualElement element)
        {
            var state = CaptureAuthoredState(element);
            var style = element.style;
            state.Inline = new UiElementState.InlineStyles
            {
                Display = style.display,
                Visibility = style.visibility,
                Opacity = style.opacity,
                Translate = style.translate,
                Scale = style.scale,
                Rotate = style.rotate,
                Width = style.width,
                Height = style.height
            };
            return state;
        }

        public void RestoreAuthoredState(UiElementState state)
        {
            ApplyLook(state, default);
            ApplyChannelLook(state, default);
            foreach (var attached in state.Attached)
                attached?.RemoveFromHierarchy();
        }

        string PrefixOf(string text, int length)
        {
            if (length >= text.Length)
                return text;
            if (!_revealPrefixes.TryGetValue(text, out var prefixes))
                _revealPrefixes[text] = prefixes = new string[text.Length];
            return prefixes[length] ??= text.Substring(0, length);
        }

        string ShownText(UiElementState state, in UiChannelLook look)
        {
            var slot = look.TextSlot;
            var text = look.HasText && slot >= 0 && slot < TextSlots.Count ? TextSlots[slot] : state.AuthoredText;
            if (text == null || !look.Has(UiProperty.Reveal))
                return text;
            return PrefixOf(text, UiRules.RevealedLength(text.Length, look.Reveal));
        }

        void ShowOrHideAttachedTemplate(UiElementState state, int slot, bool attached)
        {
            var instance = state.Attached[slot];
            if (attached && instance == null && TemplateSlots[slot] != null)
            {
                instance = state.Attached[slot] = TemplateSlots[slot].Instantiate();
                warn?.Invoke(TemplateSlots[slot], instance, "an Attach template");
            }
            if (instance == null)
                return;
            if (attached && instance.hierarchy.parent != state.Element)
                state.Element.Add(instance);
            instance.style.display = attached ? new StyleEnum<DisplayStyle>(DisplayStyle.Flex) : new StyleEnum<DisplayStyle>(DisplayStyle.None);
        }

        public void ApplyLook(UiElementState state, in UiLook look)
        {
            var element = state.Element;
            element.style.display = look.Display == UiDisplay.Hidden ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : look.Display == UiDisplay.Shown ? new StyleEnum<DisplayStyle>(DisplayStyle.Flex)
                : state.Inline?.Display ?? new StyleEnum<DisplayStyle>(StyleKeyword.Null);
            element.style.visibility = look.Visibility == UiVisibility.Invisible ? new StyleEnum<Visibility>(Visibility.Hidden) : state.Inline?.Visibility ?? new StyleEnum<Visibility>(StyleKeyword.Null);
            element.SetEnabled(look.IsUsable(state.AuthoredEnabled));
            for (var slot = 0; slot < ClassSlots.Count && slot < UiIds.SlotCount; slot++)
                if (!string.IsNullOrEmpty(ClassSlots[slot]))
                    element.EnableInClassList(ClassSlots[slot], look.ClassIsOn(slot, (state.AuthoredClasses & (1 << slot)) != 0));
            for (var slot = 0; slot < TemplateSlots.Count && slot < UiIds.SlotCount; slot++)
                ShowOrHideAttachedTemplate(state, slot, look.TemplateIsAttached(slot));
            state.ShownLook = look;
        }

        public void ApplyChannelLook(UiElementState state, in UiChannelLook look)
        {
            var element = state.Element;
            var shown = state.ShownChannels;
            if (look.Has(UiProperty.Opacity) != shown.Has(UiProperty.Opacity) || look.Opacity != shown.Opacity)
                element.style.opacity = look.Has(UiProperty.Opacity) ? new StyleFloat(look.Opacity) : state.Inline?.Opacity ?? new StyleFloat(StyleKeyword.Null);
            var translated = look.Has(UiProperty.MoveX) || look.Has(UiProperty.MoveY);
            var wasTranslated = shown.Has(UiProperty.MoveX) || shown.Has(UiProperty.MoveY);
            if (translated != wasTranslated || look.TranslateX != shown.TranslateX || look.TranslateY != shown.TranslateY)
                element.style.translate = translated ? new StyleTranslate(new Translate(new Length(look.TranslateX), new Length(look.TranslateY))) : state.Inline?.Translate ?? new StyleTranslate(StyleKeyword.Null);
            if (look.Has(UiProperty.Scale) != shown.Has(UiProperty.Scale) || look.Scale != shown.Scale)
                element.style.scale = look.Has(UiProperty.Scale) ? new StyleScale(new Scale(new Vector2(look.Scale, look.Scale))) : state.Inline?.Scale ?? new StyleScale(StyleKeyword.Null);
            if (look.Has(UiProperty.Rotate) != shown.Has(UiProperty.Rotate) || look.Rotate != shown.Rotate)
                element.style.rotate = look.Has(UiProperty.Rotate) ? new StyleRotate(new Rotate(new Angle(look.Rotate, AngleUnit.Degree))) : state.Inline?.Rotate ?? new StyleRotate(StyleKeyword.Null);
            if (look.Has(UiProperty.WidthPercent) != shown.Has(UiProperty.WidthPercent) || look.Width != shown.Width)
                element.style.width = look.Has(UiProperty.WidthPercent) ? new StyleLength(Length.Percent(look.Width)) : state.Inline?.Width ?? new StyleLength(StyleKeyword.Null);
            if (look.Has(UiProperty.HeightPercent) != shown.Has(UiProperty.HeightPercent) || look.Height != shown.Height)
                element.style.height = look.Has(UiProperty.HeightPercent) ? new StyleLength(Length.Percent(look.Height)) : state.Inline?.Height ?? new StyleLength(StyleKeyword.Null);
            if (element is TextElement textElement && (look.HasText || look.Has(UiProperty.Reveal) || shown.HasText || shown.Has(UiProperty.Reveal)))
            {
                var text = ShownText(state, look);
                if (!ReferenceEquals(textElement.text, text))
                    textElement.text = text;
            }
            var valueChanged = look.Has(UiProperty.Value) != shown.Has(UiProperty.Value) || look.Value != shown.Value;
            var shownValue = look.Has(UiProperty.Value) ? look.Value : state.AuthoredValue;
            if (valueChanged && element is INotifyValueChanged<float> valued)
                valued.SetValueWithoutNotify(shownValue);
            else if (valueChanged && element is INotifyValueChanged<int> wholeValued)
                wholeValued.SetValueWithoutNotify(Mathf.RoundToInt(shownValue));
            state.ShownChannels = look;
        }

        public static UiChannelLook ChannelLookOf(UiElementState state, in UiChannels channels)
        {
            var look = default(UiChannelLook);
            for (var slot = 0; slot < UiChannelValues.Count; slot++)
            {
                if ((channels.Live & (1 << slot)) == 0)
                    continue;
                var key = channels.Keys.Get(slot);
                if ((state.Ids & UiIds.BitOf(UiChannelKey.TargetOf(key))) != 0)
                    look.Set(UiChannelKey.PropertyOf(key), channels.Values.Get(slot));
            }
            return look;
        }
    }
}
