using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public sealed class MapImagePanel : MonoBehaviour
{
    public MapManager manager;
    public TMP_InputField pathInput, nameInput, xInput, yInput, widthInput, heightInput, angleInput, opacityInput;
    public TMP_Dropdown imageDropdown, layerDropdown;
    public Toggle visibleToggle, lockedToggle, keepAspectToggle;
    public RawImage preview;
    public TMP_Text statusText;
    public Button browseButton, importPathButton, editButton, applyButton, deleteButton, duplicateButton, centerButton;
    public Button forwardButton, backButton, rotateLeftButton, rotateRightButton, smallerButton, largerButton;
    private MapImageController bound;
    private readonly List<string> ids = new List<string>();
    private readonly List<Action> cleanup = new List<Action>();
    private bool refreshing;
    private void Start()
    {
        if (manager == null || imageDropdown == null || layerDropdown == null || pathInput == null || nameInput == null ||
            xInput == null || yInput == null || widthInput == null || heightInput == null || angleInput == null || opacityInput == null ||
            visibleToggle == null || lockedToggle == null || keepAspectToggle == null)
        { Debug.LogError("Image panel references are incomplete.", this); enabled = false; return; }
        imageDropdown.onValueChanged.AddListener(SelectChanged); layerDropdown.ClearOptions();
        layerDropdown.AddOptions(new List<string> { "Under tiles", "Above tiles", "Above drawings" });
        visibleToggle.onValueChanged.AddListener(VisibleChanged); lockedToggle.onValueChanged.AddListener(LockChanged);
        Bind(browseButton, () => bound?.BrowseImport()); Bind(importPathButton, () => bound?.ImportPath(pathInput.text));
        Bind(editButton, () => manager.EnterImageMode()); Bind(applyButton, Apply);
        Bind(deleteButton, () => bound?.RemoveSelected()); Bind(duplicateButton, () => bound?.DuplicateSelected());
        Bind(centerButton, () => bound?.CenterView()); Bind(forwardButton, () => bound?.ReorderSelected(1)); Bind(backButton, () => bound?.ReorderSelected(-1));
        Bind(rotateLeftButton, () => bound?.RotateSelected(-15)); Bind(rotateRightButton, () => bound?.RotateSelected(15));
        Bind(smallerButton, () => bound?.ScaleSelected(0.9f)); Bind(largerButton, () => bound?.ScaleSelected(1.1f));
        Refresh();
    }
    private void Bind(Button button, UnityAction action)
    {
        if (button == null) return;
        button.onClick.AddListener(action); cleanup.Add(() => { if (button != null) button.onClick.RemoveListener(action); });
    }
    private void Update()
    {
        if (bound != null || manager == null || manager.Images == null) return;
        bound = manager.Images; bound.Changed += Refresh; bound.Feedback += Feedback; Refresh();
    }
    private void SelectChanged(int value) { if (!refreshing && bound != null) bound.Select(value > 0 && value <= ids.Count ? ids[value - 1] : null); }
    private void VisibleChanged(bool value) { if (!refreshing) bound?.ToggleVisibility(value); }
    private void LockChanged(bool value) { if (!refreshing) bound?.ToggleLock(value); }
    private void Feedback(string message) { if (statusText != null) statusText.text = message; }
    private void Refresh()
    {
        if (imageDropdown == null) return;
        refreshing = true;
        try
        {
            ids.Clear(); var options = new List<string> { "Choose image…" };
            if (bound != null) foreach (var item in bound.Items)
            { ids.Add(item.id); options.Add(item.name + (item.locked ? " [locked]" : "") + (!item.visible ? " [hidden]" : "")); }
            imageDropdown.ClearOptions(); imageDropdown.AddOptions(options);
            var selected = bound == null ? null : bound.Selected; bool exists = selected != null, editable = exists && !selected.locked;
            imageDropdown.SetValueWithoutNotify(exists ? ids.IndexOf(selected.id) + 1 : 0);
            foreach (var input in new[] { nameInput, xInput, yInput, widthInput, heightInput, angleInput, opacityInput }) input.interactable = editable;
            foreach (var button in new[] { applyButton, deleteButton, forwardButton, backButton, rotateLeftButton, rotateRightButton, smallerButton, largerButton })
                if (button != null) button.interactable = editable;
            if (duplicateButton != null) duplicateButton.interactable = exists;
            if (centerButton != null) centerButton.interactable = exists;
            visibleToggle.interactable = lockedToggle.interactable = exists; layerDropdown.interactable = editable;
            if (preview != null) { preview.texture = bound == null ? null : bound.SelectedTexture; preview.gameObject.SetActive(exists);
                var fitter = preview.GetComponent<AspectRatioFitter>();
                if (fitter != null && preview.texture != null) fitter.aspectRatio = (float)preview.texture.width / preview.texture.height; }
            nameInput.SetTextWithoutNotify(exists ? selected.name : "");
            Set(xInput, exists ? selected.x : 0); Set(yInput, exists ? selected.y : 0); Set(widthInput, exists ? selected.width : 0);
            Set(heightInput, exists ? selected.height : 0); Set(angleInput, exists ? selected.angle : 0); Set(opacityInput, exists ? selected.opacity * 100 : 100);
            visibleToggle.SetIsOnWithoutNotify(exists && selected.visible); lockedToggle.SetIsOnWithoutNotify(exists && selected.locked);
            layerDropdown.SetValueWithoutNotify(exists ? (int)selected.layer : 0);
            Feedback(exists ? selected.name + " • " + (selected.locked ? "Unlock to transform" : "Drag in Edit image mode, or Apply values") :
                "Import a PNG/JPG. Every placed image remains selectable here.");
        }
        finally { refreshing = false; }
    }
    private static void Set(TMP_InputField input, float value) => input.SetTextWithoutNotify(value.ToString("0.###", CultureInfo.InvariantCulture));
    public static bool TryNumber(string value, out float number)
    { return float.TryParse((value ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && MapCoordinates.Finite(number); }
    private static bool TryField(TMP_InputField input, float original, out float value)
    {
        if (input.text.Trim() == original.ToString("0.###", CultureInfo.InvariantCulture)) { value = original; return true; }
        return TryNumber(input.text, out value);
    }
    private void Apply()
    {
        var selected = bound == null ? null : bound.Selected; if (selected == null) return;
        if (!TryField(xInput, selected.x, out float x) || !TryField(yInput, selected.y, out float y) || !TryField(widthInput, selected.width, out float width) ||
            !TryField(heightInput, selected.height, out float height) || !TryField(angleInput, selected.angle, out float angle) || !TryField(opacityInput, selected.opacity * 100, out float opacity))
        { Feedback("Enter valid numeric position, size, angle and opacity values."); return; }
        if (keepAspectToggle.isOn)
        {
            if (width != selected.width) height = width * selected.height / selected.width;
            else if (height != selected.height) width = height * selected.width / selected.height;
        }
        var next = selected.Copy(); next.name = nameInput.text.Trim(); next.x = x; next.y = y; next.width = width; next.height = height;
        next.angle = angle; next.opacity = opacityInput.text.Trim() == (selected.opacity * 100).ToString("0.###", CultureInfo.InvariantCulture) ? selected.opacity : opacity / 100; next.layer = (MapImageLayer)layerDropdown.value;
        if (!MapImageRules.ValidPlacement(next, manager.mapSize))
        { Feedback("Use a name, center within the map, size 0.01–2048 cells and opacity 0–100%."); return; }
        bound.Apply(next);
    }
    private void OnEnable() { if (bound != null) Refresh(); }
    private void OnDestroy()
    {
        if (bound != null) { bound.Changed -= Refresh; bound.Feedback -= Feedback; }
        if (imageDropdown != null) imageDropdown.onValueChanged.RemoveListener(SelectChanged);
        if (visibleToggle != null) visibleToggle.onValueChanged.RemoveListener(VisibleChanged);
        if (lockedToggle != null) lockedToggle.onValueChanged.RemoveListener(LockChanged);
        foreach (var action in cleanup) action();
    }
}
