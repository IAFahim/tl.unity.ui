using System.Runtime.CompilerServices;
using Tl.Ui;
using TlUi;
using UnityEngine.UIElements;

[assembly: TypeForwardedTo(typeof(UiChannelLook))]

namespace TlUi
{
    public sealed class UiElementState : IUiSurface
    {
        public UiElementState(VisualElement element)
        {
            Element = element;
            Inline = element == null ? null : new InlineStyles(element);
        }

        public readonly VisualElement Element;
        public readonly TemplateContainer[] Attached = new TemplateContainer[UiIds.SlotCount];
        public ulong Ids;
        public bool AuthoredEnabled;
        public string AuthoredText;
        public float AuthoredValue;
        internal int AuthoredWholeValue;
        public byte AuthoredClasses;
        public UiLook ShownLook;
        public UiChannelLook ShownChannels;
        internal InlineStyles Inline { get; }

        VisualElement IUiSurface.Element => Element;
        TemplateContainer[] IUiSurface.Attached => Attached;
        bool IUiSurface.AuthoredEnabled { get => AuthoredEnabled; set => AuthoredEnabled = value; }
        string IUiSurface.AuthoredText { get => AuthoredText; set => AuthoredText = value; }
        float IUiSurface.AuthoredValue { get => AuthoredValue; set => AuthoredValue = value; }
        int IUiSurface.AuthoredWholeValue { get => AuthoredWholeValue; set => AuthoredWholeValue = value; }
        byte IUiSurface.AuthoredClasses { get => AuthoredClasses; set => AuthoredClasses = value; }
        UiLook IUiSurface.ShownLook { get => ShownLook; set => ShownLook = value; }
        UiChannelLook IUiSurface.ShownChannels { get => ShownChannels; set => ShownChannels = value; }
        InlineStyles IUiSurface.Inline => Inline;
    }
}
