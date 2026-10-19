using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Details
{
    // Shared uGUI construction for structured stat blocks and dialogs.
    public static class DetailUI
    {
        public static readonly Color Paper = new Color(.91f,.88f,.80f,1);
        public static readonly Color CardColor = new Color(.97f,.95f,.89f,1);
        public static readonly Color FieldColor = new Color(.99f,.98f,.95f,1);
        public static readonly Color Ink = new Color(.16f,.12f,.08f,1);
        public static readonly Color Gold = new Color(.79f,.56f,.29f,1);
        public static RectTransform Card(string name, Transform parent)
        { var rect = Rect(name, parent); Background(rect, CardColor); Border(rect); Vertical(rect, 6, 9); return rect; }
        public static RectTransform Rect(string name, Transform parent)
        { var go = new GameObject(name, typeof(RectTransform)); go.layer = 5; var rect = (RectTransform)go.transform; if (parent != null) rect.SetParent(parent, false); rect.localScale = Vector3.one; return rect; }
        public static void Stretch(RectTransform rect)
        { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
        public static Image Background(RectTransform rect, Color color)
        { var image = rect.gameObject.AddComponent<Image>(); image.color = color; DnD.UI.ParchmentSurfaces.ApplyToNewBackground(image); return image; }
        public static void Border(RectTransform rect)
        { var border = rect.gameObject.AddComponent<Outline>(); border.effectColor = new Color(0.48f, 0.37f, 0.24f, 0.40f); border.effectDistance = new Vector2(1, -1); border.useGraphicAlpha = false; }
        public static void Vertical(RectTransform rect, float spacing, int padding)
        {
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>(); layout.spacing = spacing; layout.padding = new RectOffset(padding, padding, padding, padding);
            layout.childAlignment = TextAnchor.UpperLeft; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        }
        public static void Horizontal(RectTransform rect, float spacing)
        {
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = spacing; layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        }
        public static LayoutElement Layout(RectTransform rect, float width = -1, float height = -1, float flexibleWidth = 0, float flexibleHeight = 0)
        {
            var size = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
            size.minWidth = width < 0 ? 0 : width; size.preferredWidth = width; size.flexibleWidth = flexibleWidth;
            size.minHeight = height < 0 ? 0 : height; size.preferredHeight = height; size.flexibleHeight = flexibleHeight; return size;
        }
        public static TextMeshProUGUI Label(string name, Transform parent, string value, int size)
        {
            var rect = Rect(name, parent); var label = rect.gameObject.AddComponent<TextMeshProUGUI>(); label.font = TMP_Settings.defaultFontAsset;
            Layout(rect); // Do not let long text impose a minimum width on the parent panel.
            label.text = value; label.fontSize = size; label.color = Ink; label.richText = false; label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.Normal; label.alignment = TextAlignmentOptions.TopLeft; return label;
        }
        public static void Muted(TextMeshProUGUI text) => text.color = new Color(Ink.r, Ink.g, Ink.b, 0.65f);
        public static TMP_InputField Input(string name, Transform parent, string placeholder, int size)
        {
            var rect = Rect(name, parent); var image = Background(rect, FieldColor); Border(rect);
            var input = rect.gameObject.AddComponent<TMP_InputField>(); input.targetGraphic = image;
            input.contentType = TMP_InputField.ContentType.IntegerNumber; input.lineType = TMP_InputField.LineType.SingleLine;
            input.customCaretColor = true; input.caretColor = Ink;
            var area = Rect("TextArea", rect); Stretch(area); area.offsetMin = new Vector2(8, 4); area.offsetMax = new Vector2(-8, -4); area.gameObject.AddComponent<RectMask2D>();
            var text = Label("Text", area, "", size); Stretch((RectTransform)text.transform); text.textWrappingMode = TextWrappingModes.NoWrap; text.alignment = TextAlignmentOptions.Center;
            var hint = Label("Placeholder", area, placeholder, 20); Stretch((RectTransform)hint.transform); hint.textWrappingMode = TextWrappingModes.NoWrap; hint.alignment = TextAlignmentOptions.Center; Muted(hint);
            input.textViewport = area; input.textComponent = text; input.placeholder = hint; return input;
        }
        public static Button Button(string name, Transform parent, string caption, float width, float height)
        {
            var rect = Rect(name, parent); var image = Background(rect, new Color(0.79f, 0.78f, 0.74f, 1)); Border(rect);
            Layout(rect, width: width, height: height, flexibleWidth: width < 0 ? 1 : 0);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var label = Label("Caption", rect, caption, 21); Stretch((RectTransform)label.transform);
            label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis; label.alignment = TextAlignmentOptions.Center; return button;
        }
        public static ScrollRect Scroll(Transform parent, out RectTransform content)
        {
            var rect = Rect("InfoScrollView", parent); Layout(rect, flexibleHeight: 1);
            var scroll = rect.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30;
            var viewport = Rect("Viewport", rect); Stretch(viewport); viewport.offsetMax = new Vector2(-16, 0); Background(viewport, Paper); viewport.gameObject.AddComponent<RectMask2D>();
            content = Rect("Content", viewport); content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(0.5f, 1); content.sizeDelta = Vector2.zero;
            Vertical(content, 10, 2); var fitter = content.gameObject.AddComponent<ContentSizeFitter>(); fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var track = Rect("Scrollbar", rect); track.anchorMin = new Vector2(1, 0); track.anchorMax = Vector2.one; track.pivot = new Vector2(1, 0.5f); track.sizeDelta = new Vector2(12, 0);
            Background(track, new Color(0.82f, 0.80f, 0.74f, 1)); var handle = Rect("Handle", track); Stretch(handle); var handleImage = Background(handle, Gold);
            var bar = track.gameObject.AddComponent<Scrollbar>(); bar.direction = Scrollbar.Direction.BottomToTop; bar.handleRect = handle; bar.targetGraphic = handleImage;
            scroll.viewport = viewport; scroll.content = content; scroll.verticalScrollbar = bar; scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            return scroll;
        }
    }
}
