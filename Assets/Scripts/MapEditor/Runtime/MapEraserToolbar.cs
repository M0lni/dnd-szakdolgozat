using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MapEraserToolbar : MonoBehaviour
{
    public MapManager manager;
    // Order follows MapEraseTarget: Tiles, Objects, Drawings, All.
    public Button[] targetButtons = new Button[4];
    public TMP_Text statusText;
    private int lastState = -2;

    private void OnEnable() { lastState = -2; }
    private void Update()
    {
        if (manager == null) return;
        int active = manager.Mode == MapEditorMode.Erase ? (int)manager.selectedEraseTarget : -1;
        if (active == lastState) return;
        lastState = active;
        for (int i = 0; i < targetButtons.Length; i++)
        {
            var button = targetButtons[i]; if (button == null) continue;
            ColorBlock colors = button.colors;
            colors.normalColor = i == active ? new Color(0.65f, 0.82f, 1f) : Color.white;
            colors.highlightedColor = new Color(0.8f, 0.9f, 1f);
            colors.selectedColor = colors.normalColor;
            button.colors = colors;
        }
        if (statusText != null)
        {
            statusText.richText = false;
            statusText.text = active < 0 ? "Choose what to erase." : "Erase: " + manager.selectedEraseTarget + " • click or drag";
        }
    }
}
