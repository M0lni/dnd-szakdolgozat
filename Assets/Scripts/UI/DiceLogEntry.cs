using System.Collections;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

[RequireComponent(typeof(RectTransform))]
[RequireComponent(typeof(LayoutElement))]
public class DiceLogEntry : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI textComponent;
    [SerializeField] private float verticalPadding = 4f;
    
    private RectTransform rectTransform;
    private LayoutElement layoutElement;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        layoutElement = GetComponent<LayoutElement>();
        
        if (textComponent == null)
            textComponent = GetComponentInChildren<TextMeshProUGUI>();
    }

    void OnEnable()
    {
        RefreshHeight();
    }

    public void SetText(string text)
    {
        // A roll may arrive before this hidden tab has ever been enabled/Awake.
        if (textComponent == null) textComponent = GetComponentInChildren<TextMeshProUGUI>(true);
        if (textComponent != null)
        {
            textComponent.text = text;
            textComponent.richText = true;
            RefreshHeight();
        }
    }

    private void RefreshHeight()
    {
        // OnEnable will recalculate after the log tab becomes visible.
        if (!isActiveAndEnabled) return;
        StopAllCoroutines();
        StartCoroutine(RefreshHeightCoroutine());
    }

    private IEnumerator RefreshHeightCoroutine()
    {
        // Várunk két frame-et:
        // 1. frame: a szülő Layout Group kiszámítja a szélességet
        // 2. frame: a TextMeshProUGUI ContentSizeFitter-e kiszámítja a magasságot
        yield return null;
        yield return null;
        
        if (textComponent == null || layoutElement == null) yield break;

        // A TextMeshProUGUI rectTransform mérete már tartalmazza a helyes magasságot
        float textHeight = textComponent.rectTransform.sizeDelta.y;
        
        // Ha még mindig 0, akkor a preferredHeight-ot próbáljuk
        if (textHeight <= 0)
            textHeight = textComponent.preferredHeight;
        
        float finalHeight = textHeight + verticalPadding;
        
        layoutElement.preferredHeight = finalHeight;
        
        // Force rebuild a szülő Layout Group-hoz
        LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
    }
}