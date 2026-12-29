using System;
using System.Collections.Generic;
using Tl.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace TlUi
{
    internal readonly struct UiView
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

        public void CaptureAuthoredState(IUiSurface state)
        {
            var element = state.Element;
            state.AuthoredEnabled = element.enabledSelf;
            state.AuthoredText = element is TextElement text ? text.text : null;
            if (element is INotifyValueChanged<float> valued)
            {
                state.AuthoredValue = valued.value;
                state.AuthoredWholeValue = 0;
            }
            else
            {
                state.AuthoredWholeValue = element is INotifyValueChanged<int> whole ? whole.value : 0;
                state.AuthoredValue = state.AuthoredWholeValue;
            }
            for (var slot = 0; slot < ClassSlots.Count && slot < UiIds.SlotCount; slot++)
                if (!string.IsNullOrEmpty(ClassSlots[slot]) && element.ClassListContains(ClassSlots[slot]))
                    state.AuthoredClasses |= (byte)(1 << slot);
        }

        public void RestoreAuthoredState(IUiSurface state)
        {
            ApplyLook(state.Element, state.Attached, state.AuthoredEnabled, state.AuthoredClasses, default, state.Inline);
            state.ShownLook = default;
            ApplyChannelLook(state.Element, state.ShownChannels, default, state.AuthoredText, state.AuthoredValue, state.AuthoredWholeValue, state.Inline);
            state.ShownChannels = default;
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

        string ShownText(string authoredText, in UiChannelLook look)
        {
            var slot = look.TextSlot;
            var text = look.HasText && slot >= 0 && slot < TextSlots.Count ? TextSlots[slot] : authoredText;
            if (text == null || !look.Has(UiProperty.Reveal))
                return text;
            return PrefixOf(text, UiRules.RevealedLength(text.Length, look.Reveal));
        }

        void ShowOrHideAttachedTemplate(VisualElement element, TemplateContainer[] instances, int slot, bool attached)
        {
            var instance = instances[slot];
            if (attached && instance == null && TemplateSlots[slot] != null)
            {
                instance = instances[slot] = TemplateSlots[slot].Instantiate();
                warn?.Invoke(TemplateSlots[slot], instance, "an Attach template");
            }
            if (instance == null)
                return;
            if (attached && instance.hierarchy.parent != element)
                element.Add(instance);
            instance.style.display = attached ? new StyleEnum<DisplayStyle>(DisplayStyle.Flex) : new StyleEnum<DisplayStyle>(DisplayStyle.None);
        }

        public void ApplyLook(VisualElement element, TemplateContainer[] instances, bool authoredEnabled,
            byte authoredClasses, in UiLook look, InlineStyles inline = null)
        {
            element.style.display = look.Display == UiDisplay.Hidden ? new StyleEnum<DisplayStyle>(DisplayStyle.None)
                : look.Display == UiDisplay.Shown ? new StyleEnum<DisplayStyle>(DisplayStyle.Flex)
                : inline?.Display ?? new StyleEnum<DisplayStyle>(StyleKeyword.Null);
            element.style.visibility = look.Visibility == UiVisibility.Invisible ? new StyleEnum<Visibility>(Visibility.Hidden) : inline?.Visibility ?? new StyleEnum<Visibility>(StyleKeyword.Null);
            element.SetEnabled(look.IsUsable(authoredEnabled));
            for (var slot = 0; slot < ClassSlots.Count && slot < UiIds.SlotCount; slot++)
                if (!string.IsNullOrEmpty(ClassSlots[slot]))
                    element.EnableInClassList(ClassSlots[slot], look.ClassIsOn(slot, (authoredClasses & (1 << slot)) != 0));
            for (var slot = 0; slot < TemplateSlots.Count && slot < UiIds.SlotCount; slot++)
                ShowOrHideAttachedTemplate(element, instances, slot, look.TemplateIsAttached(slot));
        }

        public void ApplyChannelLook(VisualElement element, in UiChannelLook shown, in UiChannelLook look,
            string authoredText, float authoredValue, int authoredWholeValue, InlineStyles inline = null)
        {
            if (look.Has(UiProperty.Opacity) != shown.Has(UiProperty.Opacity) || look.Opacity != shown.Opacity)
                element.style.opacity = look.Has(UiProperty.Opacity) ? new StyleFloat(look.Opacity) : inline?.Opacity ?? new StyleFloat(StyleKeyword.Null);
            var translated = look.Has(UiProperty.MoveX) || look.Has(UiProperty.MoveY);
            var wasTranslated = shown.Has(UiProperty.MoveX) || shown.Has(UiProperty.MoveY);
            if (translated != wasTranslated || look.TranslateX != shown.TranslateX || look.TranslateY != shown.TranslateY)
                element.style.translate = translated ? new StyleTranslate(new Translate(new Length(look.TranslateX), new Length(look.TranslateY))) : inline?.Translate ?? new StyleTranslate(StyleKeyword.Null);
            if (look.Has(UiProperty.Scale) != shown.Has(UiProperty.Scale) || look.Scale != shown.Scale)
                element.style.scale = look.Has(UiProperty.Scale) ? new StyleScale(new Scale(new Vector2(look.Scale, look.Scale))) : inline?.Scale ?? new StyleScale(StyleKeyword.Null);
            if (look.Has(UiProperty.Rotate) != shown.Has(UiProperty.Rotate) || look.Rotate != shown.Rotate)
                element.style.rotate = look.Has(UiProperty.Rotate) ? new StyleRotate(new Rotate(new Angle(look.Rotate, AngleUnit.Degree))) : inline?.Rotate ?? new StyleRotate(StyleKeyword.Null);
            if (look.Has(UiProperty.WidthPercent) != shown.Has(UiProperty.WidthPercent) || look.Width != shown.Width)
                element.style.width = look.Has(UiProperty.WidthPercent) ? new StyleLength(Length.Percent(look.Width)) : inline?.Width ?? new StyleLength(StyleKeyword.Null);
            if (look.Has(UiProperty.HeightPercent) != shown.Has(UiProperty.HeightPercent) || look.Height != shown.Height)
                element.style.height = look.Has(UiProperty.HeightPercent) ? new StyleLength(Length.Percent(look.Height)) : inline?.Height ?? new StyleLength(StyleKeyword.Null);
            if (element is TextElement textElement && (look.HasText || look.Has(UiProperty.Reveal) || shown.HasText || shown.Has(UiProperty.Reveal)))
            {
                var text = ShownText(authoredText, look);
                if (!ReferenceEquals(textElement.text, text))
                    textElement.text = text;
            }
            var valueChanged = look.Has(UiProperty.Value) != shown.Has(UiProperty.Value) || look.Value != shown.Value;
            var shownValue = look.Has(UiProperty.Value) ? look.Value : authoredValue;
            if (valueChanged && element is INotifyValueChanged<float> valued)
                valued.SetValueWithoutNotify(shownValue);
            else if (valueChanged && element is INotifyValueChanged<int> wholeValued)
                wholeValued.SetValueWithoutNotify(look.Has(UiProperty.Value)
                    ? Mathf.RoundToInt(look.Value)
                    : authoredValue == (float)authoredWholeValue ? authoredWholeValue : Mathf.RoundToInt(authoredValue));
        }

        public static UiChannelLook ChannelLookOf(ulong ids, in UiChannels channels)
        {
            var look = default(UiChannelLook);
            for (var slot = 0; slot < UiChannelValues.Count; slot++)
            {
                if ((channels.Live & (1 << slot)) == 0)
                    continue;
                var key = channels.Keys.Get(slot);
                if ((ids & UiIds.BitOf(UiChannelKey.TargetOf(key))) != 0)
                    look.Set(UiChannelKey.PropertyOf(key), channels.Values.Get(slot));
            }
            return look;
        }
    }
}
