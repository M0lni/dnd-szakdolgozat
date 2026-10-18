using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class MapEditorButton : MonoBehaviour
{
    // Original numeric enum values are retained to preserve existing scene bindings.
    public enum ButtonType
    {
        None = 0, NewMap = 1, SaveMap = 2, LoadMap = 3, ZoomIn = 4, ZoomOut = 5,
        GroundType = 6, ObjectType = 7, EnterDrawing = 8, SelectMode = 9, ToggleGrid = 10,
        Undo = 11, Redo = 12, SetDrawColor = 13, ChangeDrawWidth = 14,
        PaintMode = 15, ToggleTerrainOverlay = 16, EraseMode = 17,
        EraseTiles = 18, EraseObjects = 19, EraseDrawings = 20, EraseAll = 21, ImageMode = 22,
        DrawFreehand = 23, DrawCircle = 24, DrawSquare = 25
    }
    public ButtonType buttonType;
    public int typeValue;
    public Color drawColor = Color.black;
    public float floatValue;
    public MapManager manager;
    [Tooltip("For ObjectType buttons: the icon sprite, also used on the map.")]
    public Sprite objectSprite;
    private Button button;
    private void Awake() { button = GetComponent<Button>(); }
    private void OnEnable() { button.onClick.AddListener(OnButtonClicked); }
    private void OnDisable() { if (button != null) button.onClick.RemoveListener(OnButtonClicked); }
    private void Start()
    {
        if (buttonType == ButtonType.ObjectType && objectSprite != null && ResolveManager())
            manager.RegisterObjectSprite(typeValue, objectSprite);
    }
    private bool ResolveManager()
    {
        if (manager != null) return manager.isActiveAndEnabled;
        foreach (var root in gameObject.scene.GetRootGameObjects())
            foreach (var candidate in root.GetComponentsInChildren<MapManager>(true))
                if (candidate.isActiveAndEnabled)
                {
                    if (manager != null && manager != candidate)
                    { manager = null; Debug.LogError("The button has no unambiguous MapManager reference in this scene.", this); return false; }
                    manager = candidate;
                }
        if (manager == null) { Debug.LogError("No active MapManager is assigned to " + gameObject.name + ".", this); return false; }
        return true;
    }
    private void OnButtonClicked()
    {
        if (!ResolveManager()) return;
        switch (buttonType)
        {
            case ButtonType.NewMap: manager.NewMap(); break;
            case ButtonType.SaveMap: manager.SaveCurrentMap(); break;
            case ButtonType.LoadMap: manager.LoadSelectedMap(); break;
            case ButtonType.ZoomIn: manager.ZoomIn(); break;
            case ButtonType.ZoomOut: manager.ZoomOut(); break;
            case ButtonType.GroundType: manager.SetGroundLayerType(typeValue); break;
            case ButtonType.ObjectType:
                if (objectSprite != null) manager.RegisterObjectSprite(typeValue, objectSprite);
                manager.SetObjectLayerType(typeValue); break;
            case ButtonType.EnterDrawing: manager.EnterDrawingMode(); break;
            case ButtonType.SelectMode: manager.EnterSelectMode(); break;
            case ButtonType.ToggleGrid: manager.ToggleGridLines(); break;
            case ButtonType.Undo: manager.Undo(); break;
            case ButtonType.Redo: manager.Redo(); break;
            case ButtonType.SetDrawColor: manager.SetDrawColor(drawColor); break;
            case ButtonType.ChangeDrawWidth: manager.ChangeDrawWidth(floatValue); break;
            case ButtonType.PaintMode: manager.EnterPaintMode(); break;
            case ButtonType.ToggleTerrainOverlay: manager.ToggleTerrainOverlay(); break;
            case ButtonType.EraseMode: manager.EnterEraseMode(); break;
            case ButtonType.EraseTiles: manager.EnterEraseTilesMode(); break;
            case ButtonType.EraseObjects: manager.EnterEraseObjectsMode(); break;
            case ButtonType.EraseDrawings: manager.EnterEraseDrawingsMode(); break;
            case ButtonType.EraseAll: manager.EnterEraseAllMode(); break;
            case ButtonType.DrawFreehand: manager.DrawFreehand(); break;
            case ButtonType.DrawCircle: manager.DrawCircle(); break;
            case ButtonType.DrawSquare: manager.DrawSquare(); break;
            case ButtonType.ImageMode: manager.EnterImageMode(); break;
        }
    }
}
