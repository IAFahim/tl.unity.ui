using System.Runtime.CompilerServices;
using Tl.Ui;
using UnityEngine.UIElements;

[assembly: InternalsVisibleTo("Tl.Unity.UI")]

namespace TlUi
{
    internal sealed class InlineStyles
    {
        public StyleEnum<DisplayStyle> Display;
        public StyleEnum<Visibility> Visibility;
        public StyleFloat Opacity;
        public StyleTranslate Translate;
        public StyleScale Scale;
        public StyleRotate Rotate;
        public StyleLength Width;
        public StyleLength Height;

        public InlineStyles(VisualElement element)
        {
            var style = element.style;
            Display = style.display;
            Visibility = style.visibility;
            Opacity = style.opacity;
            Translate = style.translate;
            Scale = style.scale;
            Rotate = style.rotate;
            Width = style.width;
            Height = style.height;
        }
    }

    internal interface IUiSurface
    {
        VisualElement Element { get; }
        TemplateContainer[] Attached { get; }
        bool AuthoredEnabled { get; set; }
        string AuthoredText { get; set; }
        float AuthoredValue { get; set; }
        int AuthoredWholeValue { get; set; }
        byte AuthoredClasses { get; set; }
        UiLook ShownLook { get; set; }
        UiChannelLook ShownChannels { get; set; }
        InlineStyles Inline { get; }
    }

    internal sealed class ScreenElement : IUiSurface
    {
        public VisualElement Element { get; }
        public TemplateContainer[] Attached { get; } = new TemplateContainer[UiIds.SlotCount];
        public ulong Ids;
        public bool AuthoredEnabled { get; set; }
        public string AuthoredText { get; set; }
        public float AuthoredValue { get; set; }
        public int AuthoredWholeValue { get; set; }
        public byte AuthoredClasses { get; set; }
        public UiLook ShownLook { get; set; }
        public UiChannelLook ShownChannels { get; set; }
        public InlineStyles Inline { get; }

        public ScreenElement(VisualElement element)
        {
            Element = element;
            Inline = new InlineStyles(element);
        }
    }
}
