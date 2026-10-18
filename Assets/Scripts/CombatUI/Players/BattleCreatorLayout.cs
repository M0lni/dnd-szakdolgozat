using UnityEngine;

// The character creator uses 1920x1080 design coordinates inside the battle modal.
// Uniform scaling preserves field and module-window layout.
public sealed class BattleCreatorLayout : MonoBehaviour
{
    public RectTransform viewport, design;
    public void Reflow()
    {
        if (viewport == null || design == null) return;
        float scale = Mathf.Min(viewport.rect.width / 1920f, viewport.rect.height / 1080f);
        if (!MapCoordinates.Finite(scale) || scale <= 0) return;
        design.anchorMin = design.anchorMax = design.pivot = new Vector2(.5f, .5f);
        design.sizeDelta = new Vector2(1920, 1080); design.anchoredPosition = Vector2.zero;
        design.localScale = new Vector3(scale, scale, 1);
    }
    private void OnEnable() => Reflow();
    private void LateUpdate() => Reflow();
}
