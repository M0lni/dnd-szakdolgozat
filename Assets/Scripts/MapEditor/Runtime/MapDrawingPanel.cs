using System;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// One independent controller per scene, bound explicitly to that scene's MapManager.
public class MapDrawingPanel : MonoBehaviour
{
    public MapManager manager;
    public Button[] toolButtons = new Button[3];
    public Button[] colorButtons = new Button[14];
    public Color[] palette = DefaultPalette();
    public Button smallerButton, largerButton, selectButton, undoButton, redoButton;
    public Slider widthSlider;
    public TMP_Text widthText, colorText, helpText;
    public Image colorPreview;
    private UnityAction[] toolActions, colorActions;
    private bool bound;

    public static Color[] DefaultPalette() => new[] {
        Color.black, new Color(.40f,.40f,.40f), new Color(.98f,.97f,.93f),
        new Color(.85f,.08f,.07f), new Color(.98f,.42f,.04f), new Color(.98f,.83f,.05f), new Color(.42f,.24f,.10f),
        new Color(.07f,.48f,.18f), new Color(.34f,.84f,.20f), new Color(.05f,.76f,.81f),
        new Color(.08f,.28f,.87f), new Color(.44f,.13f,.80f), new Color(.85f,.08f,.58f), new Color(.93f,.54f,.69f) };

    private void OnEnable()
    {
        Bind(); Refresh();
    }
    private void Bind()
    {
        if (bound) return;
        bound = true;
        toolActions = new UnityAction[toolButtons.Length];
        for (int i = 0; i < toolButtons.Length; i++)
        {
            int tool = i;
            toolActions[i] = () => { if (Ready()) manager.SetDrawingTool(tool); Refresh(); };
            if (toolButtons[i] != null) toolButtons[i].onClick.AddListener(toolActions[i]);
        }
        colorActions = new UnityAction[colorButtons.Length];
        for (int i = 0; i < colorButtons.Length; i++)
        {
            int index = i;
            colorActions[i] = () => { if (Ready() && palette != null && index < palette.Length) manager.SetDrawColor(palette[index]); Refresh(); };
            if (colorButtons[i] != null) colorButtons[i].onClick.AddListener(colorActions[i]);
        }
        if (smallerButton != null) smallerButton.onClick.AddListener(Smaller);
        if (largerButton != null) largerButton.onClick.AddListener(Larger);
        if (selectButton != null) selectButton.onClick.AddListener(Select);
        if (undoButton != null) undoButton.onClick.AddListener(Undo);
        if (redoButton != null) redoButton.onClick.AddListener(Redo);
        if (widthSlider != null) widthSlider.onValueChanged.AddListener(Width);
    }
    private bool Ready() => manager != null && manager.isActiveAndEnabled && manager.IsReady && manager.CanDrawMap;
    private void Smaller() { if (Ready()) manager.ChangeDrawWidth(-1); Refresh(); }
    private void Larger() { if (Ready()) manager.ChangeDrawWidth(1); Refresh(); }
    private void Select() { if (Ready()) manager.EnterSelectMode(); Refresh(); }
    private void Undo() { if (Ready()) manager.Undo(); Refresh(); }
    private void Redo() { if (Ready()) manager.Redo(); Refresh(); }
    private void Width(float value) { if (Ready()) manager.SetDrawWidth(value); Refresh(); }
    private void Update() { Refresh(); }

    public void Refresh()
    {
        bool ready = Ready();
        for (int i = 0; i < toolButtons.Length; i++)
        {
            var button = toolButtons[i]; if (button == null) continue;
            button.interactable = ready;
            bool active = ready && manager.Mode == MapEditorMode.Drawing && (int)manager.selectedDrawingTool == i;
            Highlight(button, active);
        }
        for (int i = 0; i < colorButtons.Length; i++)
        {
            var button = colorButtons[i]; if (button == null) continue;
            bool exists = palette != null && i < palette.Length;
            button.interactable = ready && exists;
            var outline = button.GetComponent<Outline>();
            if (outline != null)
            {
                bool active = ready && exists && Same(manager.selectedDrawColor, palette[i]);
                outline.effectDistance = active ? new Vector2(2, -2) : new Vector2(1, -1);
                outline.effectColor = active ? new Color(.95f,.65f,.20f) : new Color(.20f,.15f,.10f,.5f);
            }
        }
        if (widthSlider != null) { widthSlider.interactable = ready; if (ready) widthSlider.SetValueWithoutNotify(manager.drawWidth); }
        if (smallerButton != null) smallerButton.interactable = ready && manager.drawWidth > 1;
        if (largerButton != null) largerButton.interactable = ready && manager.drawWidth < 20;
        if (selectButton != null) { selectButton.interactable = ready; Highlight(selectButton, ready && manager.Mode == MapEditorMode.Select); }
        if (undoButton != null) undoButton.interactable = ready && (manager.UndoCount > 0 || manager.IsEditingGesture);
        if (redoButton != null) redoButton.interactable = ready && manager.RedoCount > 0 && !manager.IsEditingGesture;
        if (widthText != null) widthText.text = ready ? manager.drawWidth.ToString("0.#") : "—";
        if (colorPreview != null) colorPreview.color = manager != null ? manager.selectedDrawColor : Color.black;
        if (colorText != null) colorText.text = manager != null ? "#" + Hex(manager.selectedDrawColor) : "Color";
        if (helpText != null)
        {
            string text = !ready ? "Waiting for map…" : manager.Mode != MapEditorMode.Drawing ? "Choose a drawing tool to start." :
                manager.selectedDrawingTool == MapDrawingTool.Freehand ? "Drag to draw • Esc / right-click cancels." :
                "Drag opposite corners • Esc / right-click cancels.";
            if (helpText.text != text) helpText.text = text;
        }
    }
    private static string Hex(Color color) =>
        Mathf.RoundToInt(color.r * 255).ToString("X2") + Mathf.RoundToInt(color.g * 255).ToString("X2") + Mathf.RoundToInt(color.b * 255).ToString("X2");
    private static bool Same(Color a, Color b) => Mathf.Abs(a.r-b.r) < .005f && Mathf.Abs(a.g-b.g) < .005f && Mathf.Abs(a.b-b.b) < .005f && Mathf.Abs(a.a-b.a) < .005f;
    private static void Highlight(Button button, bool active)
    {
        var colors = button.colors;
        colors.normalColor = active ? new Color(.91f,.71f,.39f) : Color.white;
        colors.highlightedColor = active ? new Color(.98f,.81f,.50f) : new Color(.97f,.91f,.79f);
        colors.selectedColor = colors.normalColor;
        button.colors = colors;
    }
    private void OnDisable()
    {
        // Hiding a tool panel finishes its gesture before switching back to map selection.
        if (Ready() && manager.Mode == MapEditorMode.Drawing) manager.EnterSelectMode();
        if (!bound) return;
        for (int i = 0; i < toolButtons.Length; i++) if (toolButtons[i] != null) toolButtons[i].onClick.RemoveListener(toolActions[i]);
        for (int i = 0; i < colorButtons.Length; i++) if (colorButtons[i] != null) colorButtons[i].onClick.RemoveListener(colorActions[i]);
        if (smallerButton != null) smallerButton.onClick.RemoveListener(Smaller);
        if (largerButton != null) largerButton.onClick.RemoveListener(Larger);
        if (selectButton != null) selectButton.onClick.RemoveListener(Select);
        if (undoButton != null) undoButton.onClick.RemoveListener(Undo);
        if (redoButton != null) redoButton.onClick.RemoveListener(Redo);
        if (widthSlider != null) widthSlider.onValueChanged.RemoveListener(Width);
        bound = false;
    }
}
