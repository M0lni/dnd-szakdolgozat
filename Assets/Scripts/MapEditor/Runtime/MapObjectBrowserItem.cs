using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MapObjectBrowserItem : MonoBehaviour
{
    public Button button;
    public Image icon;
    public TMP_Text nameText;
    public TMP_Text sourceText;
    private MapObjectDefinition item;
    private Action<MapObjectDefinition> choose;
    public void Bind(MapObjectDefinition definition, Action<MapObjectDefinition> selected)
    {
        item = definition; choose = selected;
        icon.sprite = item.sprite; icon.color = Color.white; icon.preserveAspect = true; icon.raycastTarget = false;
        nameText.text = item.displayName; nameText.richText = false;
        sourceText.text = item.category + " • " + item.cellsWide + "×" + item.cellsHigh + "\n" + item.sourceName;
        sourceText.richText = false;
        button.onClick.RemoveListener(Click); button.onClick.AddListener(Click);
    }
    private void Click() { if (item != null) choose?.Invoke(item); }
    public void ApplyLayout(float height, float requestedPreview, bool details)
    {
        if (icon == null || nameText == null || sourceText == null) return;
        float detailHeight = details ? 24 : 0;
        float size = Mathf.Clamp(requestedPreview, 24, Mathf.Max(24, height - 34 - detailHeight));
        var rect = icon.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1); rect.pivot = new Vector2(0.5f, 1);
        rect.sizeDelta = Vector2.one * size; rect.anchoredPosition = new Vector2(0, -5);
        BottomLabel(nameText.rectTransform, 3 + detailHeight, 24);
        nameText.enableAutoSizing = true; nameText.fontSizeMin = 9; nameText.fontSizeMax = 11;
        nameText.fontSize = 11; nameText.overflowMode = TextOverflowModes.Ellipsis;
        sourceText.gameObject.SetActive(details);
        if (details) BottomLabel(sourceText.rectTransform, 2, 24);
    }
    private static void BottomLabel(RectTransform rect, float bottom, float height)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = new Vector2(1, 0); rect.pivot = new Vector2(0.5f, 0);
        rect.sizeDelta = new Vector2(-6, height); rect.anchoredPosition = new Vector2(0, bottom);
    }
    public void Highlight(bool selected)
    {
        var image = button.targetGraphic as Image;
        if (image != null) image.color = selected ? new Color(0.92f, 0.75f, 0.35f) : new Color(0.95f, 0.93f, 0.86f);
    }
    private void OnDestroy() { if (button != null) button.onClick.RemoveListener(Click); }
}
