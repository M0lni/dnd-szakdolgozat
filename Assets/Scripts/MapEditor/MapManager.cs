using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public enum MapEditorMode { Select, Terrain, Object, Drawing, Erase, Images }

public class MapManager : MonoBehaviour
{
    [Header("Brush")]
    public float drawWidth = 3f;
    public MapDrawingTool selectedDrawingTool = MapDrawingTool.Freehand;
    public float drawMinDistance = 2f;
    public Color selectedDrawColor = Color.black;
    [Header("File UI")]
    public TMP_InputField mapNameInput;
    public TMP_Dropdown mapListDropdown;
    public string currentMapName = "New map";
    public string defaultFileName = "New map";
    [Header("Map")]
    public int mapSize = 100;
    public float cellBaseSize = 64f;
    [Header("Required UI references")]
    public ScrollRect scrollRect;
    public RectTransform contentRect;
    public RectTransform groundContainer;
    public RectTransform objectContainer;
    public RectTransform drawingContainer;
    [Header("Object icons: 0=None, 1=Tree, 2=Chair, 3=Table, 4=Wall")]
    public Sprite[] objectSprites = new Sprite[5];
    [Header("Searchable object library")]
    public MapObjectCatalog objectCatalog;
    [Header("Visual tile surfaces") ]
    public MapObjectCatalog textureCatalog;
    public int selectedTextureId;
    [Range(0.1f, 1f)] public float objectIconScale = 0.9f;
    [Header("Optional feedback")]
    public TMP_Text statusText;
    public TMP_Text selectedCellInfoText;
    [Header("Tool state")]
    public string selectedLayer = "Select";
    [HideInInspector] public int selectedGroundType; // Preserved legacy scene field; not used for texture painting.
    public int selectedObjectType = 1;
    public bool isDrawingMode;
    [Header("Eraser") ]
    public MapEraseTarget selectedEraseTarget = MapEraseTarget.Tiles;
    [Range(2, 64)] public float drawingEraserRadius = 12f;
    [Header("Texture visibility and grid")]
    public bool showTerrainOverlay = true;
    public bool showGridLines = true;
    public float gridLineWidth = 2f;
    public Color gridLineColor = new Color(0.2f, 0.2f, 0.2f, 0.65f);

    private const int MaximumUndo = 50;
    private const float MinimumZoom = 0.25f, MaximumZoom = 3f;
    private MapData mapData;
    private MapImageController imageController;
    public MapImageController Images => imageController;
    private float currentZoom = 1;
    private bool ready, refreshNeeded = true, drawingDirty = true, legacyLoaded;
    private Vector2 lastPosition, lastViewportSize;
    private float lastZoom = -1;
    private DrawingStroke currentStroke;
    private Vector2 drawingStart;
    private MapDrawingTool gestureDrawingTool;
    private CellPaintAction currentPaint;
    private MapEraseAction currentErase;
    private Vector2? lastErasePoint;
    private Vector2? lastPaintPoint;
    private int paintValue;
    private bool erasing;
    private readonly HashSet<int> missingSpriteWarnings = new HashSet<int>();
    private readonly HashSet<int> missingTextureWarnings = new HashSet<int>();
    private MapEditorInputSurface inputSurface;
    private bool ownsInputSurface;
    private MapGridGraphic grid;
    private Image selection;
    private Vector2Int? selectedCell;
    private MapEditorMode lastPaintMode = MapEditorMode.Terrain;
    private bool scrollPolicyCaptured, selectModeInertia;
    private readonly Dictionary<Scrollbar, bool> scrollbarPermissions = new Dictionary<Scrollbar, bool>();
    private readonly Vector3[] corners = new Vector3[4];
    private readonly List<MapAction> undoStack = new List<MapAction>(), redoStack = new List<MapAction>();
    private readonly Dictionary<Vector2Int, Image> groundCells = new Dictionary<Vector2Int, Image>();
    private readonly Dictionary<Vector2Int, Image> objectCells = new Dictionary<Vector2Int, Image>();
    private readonly List<Image> groundPool = new List<Image>(), objectPool = new List<Image>();
    private readonly Dictionary<DrawingStroke, List<MapStrokeGraphic>> strokeViews = new Dictionary<DrawingStroke, List<MapStrokeGraphic>>();
    private readonly List<MapStrokeGraphic> strokePool = new List<MapStrokeGraphic>();
    private readonly List<Vector2Int> cellRemoval = new List<Vector2Int>();
    private readonly List<DrawingStroke> strokeRemoval = new List<DrawingStroke>();
    private readonly HashSet<DrawingStroke> visibleStrokes = new HashSet<DrawingStroke>();
    public MapEditorMode Mode { get; private set; } = MapEditorMode.Select;
    public bool IsReady => ready;
    public long ModelVersion { get; private set; }
    // Creator scenes remain local. A connected BattleScene is edited by its DM.
    private bool sharedReadOnly, remoteDrawingReady;
    private List<DrawingStroke> remoteEraseBefore;
    public bool IsSharedMapViewer => sharedReadOnly;
    public int WorkspaceEpoch { get; private set; } = 1;
    public event Action<DrawingStroke> SharedDrawingRequested;
    public event Action<string[]> SharedEraseRequested;
    public bool CanDrawMap => CanEditMap || sharedReadOnly && remoteDrawingReady &&
        DnD.Multiplayer.DnDFusionSession.Current != null && DnD.Multiplayer.DnDFusionSession.Current.Connected;
    public void SetRemoteDrawingReady(bool value) { remoteDrawingReady = value; }
    public bool CanEditMap => !sharedReadOnly && (!battleCopyMode ||
        DnD.Multiplayer.DnDFusionSession.Current == null ||
        !DnD.Multiplayer.DnDFusionSession.Current.Connected || DnD.Multiplayer.DnDFusionSession.Current.IsHost);
    public void SetSharedMapRole(bool canEdit)
    { sharedReadOnly = !canEdit; if (ready && !canEdit) { CancelEditing(); EnterSelectMode(); } }
    private void TouchModel() { ModelVersion++; }
    public MapEditorMode PaintMode => lastPaintMode;
    public bool IsDrawing => currentStroke != null;
    public bool IsShapeGesture => currentStroke != null && gestureDrawingTool != MapDrawingTool.Freehand;
    public bool IsEditingGesture => currentStroke != null || currentPaint != null || currentErase != null || imageController != null && imageController.IsDragging;
    public bool IsErasing => erasing;
    public Vector2Int? SelectedCell => selectedCell;
    public int UndoCount => undoStack.Count;
    public int RedoCount => redoStack.Count;
    public event Action<float> ZoomChanged;
    public event Action<Vector2Int> CellSelected;
    // A completed Select click, after excluding pan gestures and outside releases.
    public event Action<Vector2, PointerEventData> SelectClicked;
    [Header("Battle copies (enabled only in BattleScene)")]
    public bool battleCopyMode;
    public event Action<string> BattleSaveRequested;
    public event Action<string> BattleLoadRequested;
    private string MapsFolder => Path.Combine(Application.persistentDataPath, "Maps");

    private void Awake()
    {
        if (!ValidateReferences(out string error) || mapSize < 1 || mapSize > MapPersistence.MaximumMapSize || !MapPersistence.ValidCellSize(cellBaseSize))
        { Report(error ?? "Invalid map size or cell size in the Inspector.", true); enabled = false; return; }
        if (selectedTextureId < 0) selectedTextureId = 0;
        if (!MapObjectRules.IsValid(selectedObjectType)) selectedObjectType = 0;
        SanitizePreferences();
        mapData = new MapData(mapSize);
        Mode = isDrawingMode ? MapEditorMode.Drawing : selectedLayer == "Ground" ? MapEditorMode.Terrain :
            selectedLayer == "Object" ? MapEditorMode.Object : selectedLayer == "Erase" ? MapEditorMode.Erase : selectedLayer == "Images" ? MapEditorMode.Images : MapEditorMode.Select;
        erasing = Mode == MapEditorMode.Erase;
        if (Mode == MapEditorMode.Object) lastPaintMode = MapEditorMode.Object;
        UpdateModeFields();
    }
    private void Start()
    {
        NormalizeContent();
        inputSurface = scrollRect.viewport.GetComponent<MapEditorInputSurface>();
        if (inputSurface != null && inputSurface.manager != null && inputSurface.manager != this)
        { Report("Another MapManager already owns this viewport.", true); enabled = false; return; }
        if (inputSurface == null) { inputSurface = scrollRect.viewport.gameObject.AddComponent<MapEditorInputSurface>(); ownsInputSurface = true; }
        inputSurface.manager = this;
        var hitArea = scrollRect.viewport.GetComponent<Graphic>();
        if (hitArea == null) { var image = scrollRect.viewport.gameObject.AddComponent<Image>(); image.color = Color.clear; hitArea = image; }
        hitArea.raycastTarget = true;
        var viewportMask = scrollRect.viewport.GetComponent<Mask>();
        if (viewportMask != null) viewportMask.enabled = false;
        if (scrollRect.viewport.GetComponent<RectMask2D>() == null) scrollRect.viewport.gameObject.AddComponent<RectMask2D>();
        grid = NewRect("MapGrid", contentRect).gameObject.AddComponent<MapGridGraphic>(); Stretch(grid.rectTransform);
        selection = NewRect("SelectedMapCell", contentRect).gameObject.AddComponent<Image>();
        selection.color = new Color(1, 0.78f, 0.12f, 0.28f); selection.raycastTarget = false; selection.gameObject.SetActive(false);
        var imageLayers = new[] { NewRect("MapImageBackground", contentRect), NewRect("MapImageSurface", contentRect), NewRect("MapImageForeground", contentRect) };
        foreach (var layer in imageLayers) Stretch(layer);
        imageLayers[0].SetAsFirstSibling(); groundContainer.SetSiblingIndex(1); imageLayers[1].SetSiblingIndex(2);
        grid.transform.SetSiblingIndex(3); objectContainer.SetSiblingIndex(4); drawingContainer.SetSiblingIndex(5);
        imageLayers[2].SetSiblingIndex(6); selection.transform.SetAsLastSibling();
        imageController = GetComponent<MapImageController>();
        if (imageController == null) imageController = gameObject.AddComponent<MapImageController>();
        imageController.Initialize(this, imageLayers);
        currentMapName = UniqueName(MapPersistence.TryName(defaultFileName, out var prefix, out _) ? prefix : "New map");
        if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(currentMapName);
        ready = true; Canvas.ForceUpdateCanvases(); RefreshMapList(); RefreshVisible();
        Report("Choose a tile texture to paint, Pencil to draw, or Select to inspect and pan.");
    }
    public bool ValidateReferences(out string error)
    {
        error = null;
        if (scrollRect == null || scrollRect.viewport == null || contentRect == null || groundContainer == null || objectContainer == null || drawingContainer == null)
        { error = "MapManager is missing its ScrollRect, viewport, content or layer-container references."; return false; }
        if (contentRect.parent != scrollRect.viewport)
        { error = "Content must be a direct child of the assigned Viewport."; return false; }
        if (groundContainer == objectContainer || groundContainer == drawingContainer || objectContainer == drawingContainer ||
            groundContainer.parent != contentRect || objectContainer.parent != contentRect || drawingContainer.parent != contentRect)
        { error = "The three layer containers must be distinct direct children of Content."; return false; }
        if (contentRect.GetComponent<LayoutGroup>() != null || contentRect.GetComponent<ContentSizeFitter>() != null ||
            new[] { groundContainer, objectContainer, drawingContainer }.Any(r => r.GetComponent<LayoutGroup>() != null || r.GetComponent<ContentSizeFitter>() != null))
        { error = "Remove LayoutGroup/ContentSizeFitter from Content and its layer containers; the map controls their coordinates."; return false; }
        return true;
    }
    private void NormalizeContent()
    {
        scrollRect.content = contentRect;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        contentRect.anchorMin = contentRect.anchorMax = new Vector2(0, 1); contentRect.pivot = new Vector2(0, 1);
        contentRect.localScale = Vector3.one; contentRect.localRotation = Quaternion.identity;
        contentRect.anchoredPosition = Vector2.zero; SetContentSize();
        foreach (var layer in new[] { groundContainer, objectContainer, drawingContainer })
        { Stretch(layer); layer.localScale = Vector3.one; layer.localRotation = Quaternion.identity; layer.gameObject.SetActive(true); }
        // Decorative layer/content backgrounds must not cover cells or intercept pointer dispatch.
        foreach (var rect in new[] { contentRect, groundContainer, objectContainer, drawingContainer })
        {
            var oldMask = rect.GetComponent<Mask>(); if (oldMask != null) oldMask.enabled = false;
            foreach (var graphic in rect.GetComponents<Graphic>()) { graphic.color = Color.clear; graphic.raycastTarget = false; }
        }
        if (contentRect.GetComponent<RectMask2D>() == null) contentRect.gameObject.AddComponent<RectMask2D>();
        ApplyScrollPolicy();
    }
    private void LateUpdate()
    {
        if (!ready) return;
        if (refreshNeeded || drawingDirty || contentRect.anchoredPosition != lastPosition ||
            scrollRect.viewport.rect.size != lastViewportSize || currentZoom != lastZoom) RefreshVisible();
    }
    private Rect ViewRect()
    {
        scrollRect.viewport.GetWorldCorners(corners);
        Vector2 low = contentRect.InverseTransformPoint(corners[0]) / currentZoom;
        Vector2 high = low;
        for (int i = 1; i < 4; i++)
        {
            Vector2 point = contentRect.InverseTransformPoint(corners[i]) / currentZoom;
            low = Vector2.Min(low, point); high = Vector2.Max(high, point);
        }
        return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
    }
    private void RefreshVisible()
    {
        if (!ready) return;
        Rect view = ViewRect();
        bool any = MapCoordinates.TryVisibleRange(view, mapData.mapSize, cellBaseSize, 2, out int minX, out int minY, out int maxX, out int maxY);
        RemoveCells(groundCells, groundPool, any, minX, minY, maxX, maxY);
        Vector2Int maximum = objectCatalog == null ? Vector2Int.one : objectCatalog.MaximumFootprint;
        int objectMinX = Mathf.Max(0, minX - maximum.x + 1), objectMinY = Mathf.Max(0, minY - maximum.y + 1);
        RemoveCells(objectCells, objectPool, any, objectMinX, objectMinY, maxX, maxY);
        float size = cellBaseSize * currentZoom;
        if (any)
            for (int x = minX; x <= maxX; x++)
                for (int y = minY; y <= maxY; y++)
                {
                    var pos = new Vector2Int(x, y);
                    if (!groundCells.TryGetValue(pos, out var ground))
                    { ground = TakeCell(groundPool, groundContainer, "TextureCell"); groundCells.Add(pos, ground); }
                    PositionCell(ground.rectTransform, pos, size);
                    int textureId = mapData.textureLayer[x, y]; Sprite texture = GetTileSprite(textureId);
                    ground.sprite = texture; ground.color = Color.white; ground.type = Image.Type.Simple; ground.preserveAspect = false;
                    ground.gameObject.SetActive(showTerrainOverlay && texture != null);
                    if (textureId != 0 && texture == null && missingTextureWarnings.Add(textureId))
                        Debug.LogWarning("Missing tile texture #" + textureId + ". Restore its catalog/source pack. Saved surface data is kept.", this);
                }
        if (any)
            for (int x = objectMinX; x <= maxX; x++)
                for (int y = objectMinY; y <= maxY; y++)
                {
                    var pos = new Vector2Int(x, y); int obj = mapData.objectLayer[x, y];
                    if (obj == 0 && objectCells.TryGetValue(pos, out var empty))
                    { ReturnCell(empty, objectPool); objectCells.Remove(pos); }
                    else if (obj != 0)
                    {
                        if (!objectCells.TryGetValue(pos, out var image))
                        { image = TakeCell(objectPool, objectContainer, "ObjectCell"); objectCells.Add(pos, image); }
                        Sprite icon = GetObjectSprite(obj);
                        image.gameObject.SetActive(icon != null);
                        if (icon != null)
                        {
                            image.sprite = icon; image.color = Color.white; image.type = Image.Type.Simple;
                            image.preserveAspect = true;
                            var rect = image.rectTransform;
                            rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0.5f, 0.5f);
                            Vector2Int footprint = GetObjectFootprint(obj);
                            rect.anchoredPosition = new Vector2((x + footprint.x * 0.5f) * size, -(y + footprint.y * 0.5f) * size);
                            rect.sizeDelta = new Vector2(footprint.x, footprint.y) * size * objectIconScale;
                        }
                        else if (missingSpriteWarnings.Add(obj))
                            Debug.LogWarning("Missing sprite for " + GetObjectName(obj) + ". Restore its catalog/source pack. Saved object data is kept.", this);
                    }
                }
        grid.gameObject.SetActive(showGridLines && any);
        grid.Bind(minX, minY, maxX, maxY, size, MapCoordinates.Finite(gridLineWidth) ? gridLineWidth : 2, gridLineColor);
        RefreshDrawings(view, drawingDirty || currentZoom != lastZoom);
        imageController?.RefreshViews();
        UpdateSelection(); lastPosition = contentRect.anchoredPosition; lastViewportSize = scrollRect.viewport.rect.size;
        lastZoom = currentZoom; refreshNeeded = drawingDirty = false;
    }
    private void RemoveCells(Dictionary<Vector2Int, Image> active, List<Image> pool, bool any, int left, int top, int right, int bottom)
    {
        cellRemoval.Clear();
        foreach (var pair in active)
            if (!any || pair.Key.x < left || pair.Key.x > right || pair.Key.y < top || pair.Key.y > bottom) cellRemoval.Add(pair.Key);
        foreach (var pos in cellRemoval) { ReturnCell(active[pos], pool); active.Remove(pos); }
    }
    private static Image TakeCell(List<Image> pool, RectTransform parent, string name)
    {
        Image image;
        if (pool.Count == 0) image = NewRect(name, parent).gameObject.AddComponent<Image>();
        else { int i = pool.Count - 1; image = pool[i]; pool.RemoveAt(i); }
        image.sprite = null; image.raycastTarget = false; image.gameObject.SetActive(true); return image;
    }
    private static void ReturnCell(Image image, List<Image> pool) { image.gameObject.SetActive(false); pool.Add(image); }
    private static void PositionCell(RectTransform rect, Vector2Int pos, float size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1); rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(pos.x * size, -pos.y * size); rect.sizeDelta = new Vector2(size, size);
    }
    private void RefreshDrawings(Rect view, bool rebuild)
    {
        visibleStrokes.Clear();
        foreach (var stroke in mapData.drawingLayer)
            if (view.Overlaps(MapCoordinates.StrokeBounds(stroke), true)) visibleStrokes.Add(stroke);
        if (currentStroke != null && view.Overlaps(MapCoordinates.StrokeBounds(currentStroke), true)) visibleStrokes.Add(currentStroke);
        strokeRemoval.Clear();
        foreach (var stroke in strokeViews.Keys) if (!visibleStrokes.Contains(stroke)) strokeRemoval.Add(stroke);
        foreach (var stroke in strokeRemoval) ReleaseStroke(stroke);
        // List order determines drawing order; HashSet iteration must never determine alpha compositing.
        foreach (var stroke in mapData.drawingLayer) if (visibleStrokes.Contains(stroke)) BindStroke(stroke, rebuild);
        if (currentStroke != null && visibleStrokes.Contains(currentStroke)) BindStroke(currentStroke, rebuild);
    }
    private void BindStroke(DrawingStroke stroke, bool rebuild)
    {
        bool created = !strokeViews.TryGetValue(stroke, out var chunks);
        if (created) { chunks = new List<MapStrokeGraphic>(); strokeViews.Add(stroke, chunks); }
        int stride = MapStrokeGraphic.PointsPerChunk - 1;
        int count = stroke.points.Count == 1 ? 1 : (stroke.points.Count - 2) / stride + 1;
        while (chunks.Count < count)
        {
            MapStrokeGraphic graphic;
            if (strokePool.Count == 0) graphic = NewRect("DrawingChunk", drawingContainer).gameObject.AddComponent<MapStrokeGraphic>();
            else { int index = strokePool.Count - 1; graphic = strokePool[index]; strokePool.RemoveAt(index); }
            graphic.gameObject.SetActive(true); chunks.Add(graphic); rebuild = true;
        }
        for (int i = 0; i < chunks.Count; i++)
        {
            chunks[i].gameObject.SetActive(i < count);
            if (i >= count) continue;
            if (created || rebuild) chunks[i].Bind(stroke, i * stride, Mathf.Min(i * stride + stride, stroke.points.Count - 1), currentZoom);
            chunks[i].transform.SetAsLastSibling();
        }
    }
    private void ReleaseStroke(DrawingStroke stroke)
    {
        if (!strokeViews.TryGetValue(stroke, out var chunks)) return;
        foreach (var chunk in chunks) { chunk.gameObject.SetActive(false); strokePool.Add(chunk); }
        strokeViews.Remove(stroke);
    }
    public bool TryPointer(PointerEventData data, out Vector2 logicalPoint)
    {
        logicalPoint = default;
        if (!ready || data == null) return false;
        Camera camera = data.pressEventCamera != null ? data.pressEventCamera : data.enterEventCamera;
        if (!RectTransformUtility.RectangleContainsScreenPoint(scrollRect.viewport, data.position, camera) ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(contentRect, data.position, camera, out var local)) return false;
        logicalPoint = local / currentZoom; float extent = mapData.mapSize * cellBaseSize;
        return logicalPoint.x >= 0 && logicalPoint.y <= 0 && logicalPoint.x <= extent && logicalPoint.y >= -extent;
    }
    // A captured shape drag can leave the viewport; its endpoint stays inside the map.
    public bool TryClampedDrawingPointer(PointerEventData data, out Vector2 point)
    {
        point = default;
        if (!ready || !IsShapeGesture || data == null) return false;
        Camera camera = data.pressEventCamera != null ? data.pressEventCamera : data.enterEventCamera;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(contentRect, data.position, camera, out var local)) return false;
        local /= currentZoom;
        if (!MapCoordinates.Finite(local.x) || !MapCoordinates.Finite(local.y)) return false;
        point = MapDrawingGeometry.Clamp(local, mapData.mapSize * cellBaseSize); return true;
    }
    public void PointerDown(Vector2 point)
    {
        if (!ready || !CanEditMap && Mode != MapEditorMode.Select && (!CanDrawMap || Mode != MapEditorMode.Drawing && Mode != MapEditorMode.Erase)) return;
        scrollRect.StopMovement();
        if (Mode == MapEditorMode.Images) { imageController?.BeginDrag(point); return; }
        if (Mode == MapEditorMode.Drawing) { BeginDrawing(point); return; }
        if (!MapCoordinates.TryCell(point, mapData.mapSize, cellBaseSize, out var cell)) return;
        selectedCell = cell; UpdateSelection(); CellSelected?.Invoke(cell);
        if (Mode == MapEditorMode.Select) return;
        if (Mode == MapEditorMode.Erase) { BeginErase(point); return; }
        if (Mode == MapEditorMode.Terrain)
        {
            int value = erasing ? 0 : selectedTextureId;
            if (value < 0 || value != 0 && GetTileSprite(value) == null)
            { Report("Select an available tile texture from the library.", true); return; }
            BeginPaint(MapPaintLayer.Texture, value, point);
        }
        else if (Mode == MapEditorMode.Object)
        {
            if (!MapObjectRules.IsValid(selectedObjectType)) { Report("Select an object from the library.", true); return; }
            int value = erasing ? 0 : selectedObjectType;
            if (value != 0 && GetObjectSprite(value) == null)
            { Report("Missing sprite for " + GetObjectName(value) + ". Select an available object from the library.", true); return; }
            Vector2Int footprint = GetObjectFootprint(value);
            if (value != 0 && (cell.x + footprint.x > mapData.mapSize || cell.y + footprint.y > mapData.mapSize))
            { Report("This object does not fit inside the map at that cell."); return; }
            BeginPaint(MapPaintLayer.Object, value, point);
        }
        UpdateSelection();
    }
    public void PointerClick(PointerEventData data)
    {
        if (!ready || !isActiveAndEnabled || Mode != MapEditorMode.Select || data == null ||
            data.button != PointerEventData.InputButton.Left || !TryPointer(data, out var point)) return;
        GameObject hit = data.pointerCurrentRaycast.gameObject;
        if (hit == null || hit.transform != scrollRect.viewport && !hit.transform.IsChildOf(scrollRect.viewport)) return;
        SelectClicked?.Invoke(point, data);
    }
    private void BeginPaint(MapPaintLayer layer, int value, Vector2 point)
    {
        CompletePaint(); currentPaint = new CellPaintAction(layer); paintValue = value; lastPaintPoint = null;
        PaintTo(point);
    }
    private void PaintTo(Vector2 point)
    {
        if (currentPaint == null || !MapCoordinates.TryCell(point, mapData.mapSize, cellBaseSize, out var cell))
        { lastPaintPoint = null; return; }
        if (lastPaintPoint.HasValue)
            MapCoordinates.VisitLineCells(lastPaintPoint.Value, point, mapData.mapSize, cellBaseSize, PaintCell);
        else PaintCell(cell);
        lastPaintPoint = point; selectedCell = cell; UpdateSelection();
    }
    private void PaintCell(Vector2Int cell)
    {
        if (currentPaint.Layer == MapPaintLayer.Object && paintValue != 0)
        {
            Vector2Int footprint = GetObjectFootprint(paintValue);
            if (cell.x + footprint.x > mapData.mapSize || cell.y + footprint.y > mapData.mapSize) return;
        }
        if (currentPaint.Paint(mapData, cell, paintValue)) refreshNeeded = true;
    }
    private void CompletePaint()
    {
        if (currentPaint == null) return;
        var completed = currentPaint; currentPaint = null; lastPaintPoint = null;
        if (completed.Count > 0) { AddAction(completed); Report("Updated " + completed.Count + " cells. One Undo restores this stroke."); }
    }
    public void PointerOutside() { lastPaintPoint = null; lastErasePoint = null; imageController?.Outside(); }
    public void CancelEditing()
    {
        if (currentPaint != null) { currentPaint.ExecuteUndo(mapData); currentPaint = null; lastPaintPoint = null; refreshNeeded = true; }
        if (currentErase != null)
        { currentErase.ExecuteUndo(mapData); currentErase = null; lastErasePoint = null; refreshNeeded = drawingDirty = true; }
        remoteEraseBefore = null;
        imageController?.CancelDrag(); CancelDrawing();
    }
    private void CompleteEditing() { CompletePaint(); CompleteDrawing(); CompleteErase(); imageController?.CompleteDrag(); }
    private void BeginDrawing(Vector2 point)
    {
        SanitizePreferences();
        CompleteDrawing();
        currentStroke = new DrawingStroke { color = selectedDrawColor, width = Mathf.Clamp(drawWidth, 1, 20) };
        drawingStart = point; gestureDrawingTool = selectedDrawingTool;
        currentStroke.points.Add(point); MapCoordinates.RecalculateBounds(currentStroke); drawingDirty = true;
    }
    public void PointerDrag(Vector2 point, bool forceLastPoint = false)
    {
        if (!CanDrawMap) return;
        if (imageController != null && imageController.IsDragging) { imageController.Drag(point); return; }
        if (currentErase != null) { EraseTo(point); return; }
        if (currentPaint != null) { PaintTo(point); return; }
        if (currentStroke == null) return;
        if (gestureDrawingTool != MapDrawingTool.Freehand)
        {
            MapDrawingGeometry.Build(currentStroke.points, gestureDrawingTool, drawingStart, point, mapData.mapSize * cellBaseSize);
            MapCoordinates.RecalculateBounds(currentStroke); drawingDirty = true; return;
        }
        if (currentStroke.points.Count >= MapPersistence.MaximumStrokePoints) { CompleteDrawing(); Report("Stroke point limit reached. Start another stroke."); return; }
        float distance = Vector2.Distance(currentStroke.points[currentStroke.points.Count - 1], point);
        if (distance > 0.001f && (forceLastPoint || distance >= drawMinDistance))
        { currentStroke.points.Add(point); MapCoordinates.IncludePoint(currentStroke, point); drawingDirty = true; }
    }
    public void PointerUp() { CompleteEditing(); }
    private void CompleteDrawing()
    {
        if (currentStroke == null) return;
        var completed = currentStroke; currentStroke = null;
        if (completed.points.Count > 0 && (gestureDrawingTool == MapDrawingTool.Freehand || completed.points.Count >= 4))
        {
            if (sharedReadOnly)
            {
                ReleaseStroke(completed);
                if (CanDrawMap) SharedDrawingRequested?.Invoke(completed);
            }
            else { mapData.drawingLayer.Add(completed); AddAction(new DrawingAction(completed, mapData.drawingLayer.Count - 1)); }
            drawingDirty = true;
        }
        else { ReleaseStroke(completed); drawingDirty = true; }
    }
    public void CancelDrawing()
    {
        if (currentStroke != null) ReleaseStroke(currentStroke);
        currentStroke = null; drawingDirty = true;
    }
    private void SetMode(MapEditorMode mode, bool erase = false)
    {
        if (!ready || mode != MapEditorMode.Select && !CanEditMap &&
            (!CanDrawMap || mode != MapEditorMode.Drawing && mode != MapEditorMode.Erase)) return;
        if (sharedReadOnly && mode == MapEditorMode.Erase) selectedEraseTarget = MapEraseTarget.Drawings;
        CompleteEditing(); inputSurface?.CancelCapture(); scrollRect.StopMovement();
        Mode = mode;
        erasing = mode == MapEditorMode.Erase || erase;
        if (mode == MapEditorMode.Terrain || mode == MapEditorMode.Object) lastPaintMode = mode;
        if (mode == MapEditorMode.Drawing || mode == MapEditorMode.Images) selectedCell = null;
        UpdateModeFields(); UpdateSelection(); imageController?.RefreshViews();
        Report(mode == MapEditorMode.Erase ? "Tool: Erase " + selectedEraseTarget + "." :
            "Tool: " + (mode == MapEditorMode.Terrain ? "Tiles" : mode.ToString()) + ".");
    }
    private void UpdateModeFields()
    {
        isDrawingMode = Mode == MapEditorMode.Drawing;
        selectedLayer = Mode == MapEditorMode.Terrain ? "Ground" : Mode.ToString();
        ApplyScrollPolicy();
    }
    private void ApplyScrollPolicy()
    {
        if (scrollRect == null) return;
        if (!scrollPolicyCaptured) { selectModeInertia = scrollRect.inertia; scrollPolicyCaptured = true; }
        bool allowPan = Mode == MapEditorMode.Select;
        // Also blocks native ScrollRect drag handlers when they share the input surface GameObject.
        scrollRect.StopMovement();
        scrollRect.horizontal = scrollRect.vertical = allowPan;
        scrollRect.inertia = allowPan && selectModeInertia;
        foreach (var bar in new[] { scrollRect.horizontalScrollbar, scrollRect.verticalScrollbar })
        {
            if (bar == null) continue;
            if (!scrollbarPermissions.ContainsKey(bar)) scrollbarPermissions.Add(bar, bar.interactable);
            bar.interactable = allowPan && scrollbarPermissions[bar];
        }
    }
    // Kept for old scene bindings. Old semantic IDs 0–3 cannot select a texture.
    public void SetGroundLayerType(int type) { SetTileTexture(type); }
    public void SetTileTexture(int id)
    {
        if (id < 0 || id != 0 && GetTileSprite(id) == null)
        { Report("Choose a tile from the texture library. Disable the old terrain buttons.", true); return; }
        selectedTextureId = id; showTerrainOverlay = true; refreshNeeded = true;
        SetMode(MapEditorMode.Terrain); Report("Tile: " + GetTileName(id) + ".");
    }
    public Sprite GetTileSprite(int id)
    { return textureCatalog != null && textureCatalog.TryGet(id, out var item) ? item.sprite : null; }
    public string GetTileName(int id)
    {
        if (id == 0) return "No texture";
        return textureCatalog != null && textureCatalog.TryGet(id, out var item) ? item.displayName : "Missing tile #" + id;
    }
    public void AssignTextureCatalog(MapObjectCatalog catalog)
    {
        if (ready) { CompleteEditing(); inputSurface?.CancelCapture(); }
        textureCatalog = catalog; if (catalog != null) catalog.RebuildIndex();
        missingTextureWarnings.Clear(); refreshNeeded = true;
    }
    public void SetObjectLayerType(int type)
    {
        if (!MapObjectRules.IsValid(type) || type > MapObjectRules.MaximumId && (objectCatalog == null || !objectCatalog.TryGet(type, out _)))
        { Report("This object is not in the assigned catalog.", true); return; }
        selectedObjectType = type; SetMode(MapEditorMode.Object);
        Report("Object: " + GetObjectName(type) + ".");
    }
    public Sprite GetObjectSprite(int id)
    {
        if (objectCatalog != null && objectCatalog.TryGet(id, out var item)) return item.sprite;
        return objectSprites != null && id > 0 && id < objectSprites.Length ? objectSprites[id] : null;
    }
    public string GetObjectName(int id)
    {
        if (objectCatalog != null && objectCatalog.TryGet(id, out var item)) return item.displayName;
        return id <= MapObjectRules.MaximumId ? MapObjectRules.Name(id) : "Missing object #" + id;
    }
    public Vector2Int GetObjectFootprint(int id)
    {
        if (objectCatalog != null && objectCatalog.TryGet(id, out var item))
            return new Vector2Int(Mathf.Clamp(item.cellsWide, 1, 16), Mathf.Clamp(item.cellsHigh, 1, 16));
        return Vector2Int.one;
    }
    public void AssignObjectCatalog(MapObjectCatalog catalog)
    {
        if (ready) { CompleteEditing(); inputSurface?.CancelCapture(); }
        objectCatalog = catalog; if (catalog != null) catalog.RebuildIndex();
        missingSpriteWarnings.Clear(); refreshNeeded = true;
    }
    public bool RegisterObjectSprite(int id, Sprite sprite)
    {
        if (id < 1 || id > MapObjectRules.MaximumId || sprite == null) return false;
        EnsureObjectSprites();
        if (objectSprites[id] != null && objectSprites[id] != sprite)
        { Debug.LogWarning("Conflicting " + MapObjectRules.Name(id) + " icon. Keeping the sprite already assigned on MapManager.", this); return false; }
        objectSprites[id] = sprite; missingSpriteWarnings.Remove(id); refreshNeeded = true; return true;
    }
    public void EnterDrawingMode() { SetMode(MapEditorMode.Drawing); }
    public void SetDrawingTool(int tool)
    {
        if (tool < 0 || tool > 2) return;
        if (ready) { CompleteEditing(); inputSurface?.CancelCapture(); }
        selectedDrawingTool = (MapDrawingTool)tool;
        SetMode(MapEditorMode.Drawing);
    }
    public void DrawFreehand() { SetDrawingTool((int)MapDrawingTool.Freehand); }
    public void DrawCircle() { SetDrawingTool((int)MapDrawingTool.Circle); }
    public void DrawSquare() { SetDrawingTool((int)MapDrawingTool.Square); }
    public void EnterSelectMode() { SetMode(MapEditorMode.Select); }
    public void EnterPaintMode() { SetMode(lastPaintMode); }
    // The existing Erase button activates its remembered explicit target, independent of the paint layer.
    public void EnterEraseMode() { SetMode(MapEditorMode.Erase); }
    public void SetEraseTarget(int target)
    {
        if (target < 0 || target > 3) { Report("Eraser targets: Tiles, Objects, Drawings, All.", true); return; }
        // Finish a running gesture using its original target before changing the target.
        if (!CanEditMap && (!CanDrawMap || target != (int)MapEraseTarget.Drawings)) return;
        CompleteEditing(); selectedEraseTarget = (MapEraseTarget)target; SetMode(MapEditorMode.Erase);
    }
    public void EnterEraseTilesMode() { SetEraseTarget((int)MapEraseTarget.Tiles); }
    public void EnterEraseObjectsMode() { SetEraseTarget((int)MapEraseTarget.Objects); }
    public void EnterEraseDrawingsMode() { SetEraseTarget((int)MapEraseTarget.Drawings); }
    public void EnterEraseAllMode() { SetEraseTarget((int)MapEraseTarget.All); }
    private void BeginErase(Vector2 point)
    {
        CompleteEditing(); SanitizePreferences();
        if (sharedReadOnly) selectedEraseTarget = MapEraseTarget.Drawings;
        remoteEraseBefore = sharedReadOnly ? new List<DrawingStroke>(mapData.drawingLayer) : null;
        currentErase = new MapEraseAction(mapData, selectedEraseTarget); lastErasePoint = null; EraseTo(point);
    }
    private void EraseTo(Vector2 point)
    {
        if (currentErase == null || !MapCoordinates.TryCell(point, mapData.mapSize, cellBaseSize, out var cell))
        { lastErasePoint = null; return; }
        Vector2 previous = lastErasePoint ?? point;
        Vector2Int maximum = objectCatalog == null ? Vector2Int.one : objectCatalog.MaximumFootprint;
        if (currentErase.Target != MapEraseTarget.Drawings)
        {
            if (lastErasePoint.HasValue)
                MapCoordinates.VisitLineCells(previous, point, mapData.mapSize, cellBaseSize,
                    visited => { if (currentErase.EraseCell(mapData, visited, maximum, GetObjectFootprint)) refreshNeeded = true; });
            else if (currentErase.EraseCell(mapData, cell, maximum, GetObjectFootprint)) refreshNeeded = true;
        }
        if (currentErase.EraseDrawings(mapData, previous, point, drawingEraserRadius / currentZoom)) drawingDirty = true;
        lastErasePoint = point; selectedCell = cell; UpdateSelection();
    }
    private void CompleteErase()
    {
        if (currentErase == null) return;
        var completed = currentErase; currentErase = null; lastErasePoint = null;
        if (sharedReadOnly)
        {
            var removed = remoteEraseBefore == null ? Array.Empty<string>() : remoteEraseBefore
                .Where(stroke => !mapData.drawingLayer.Contains(stroke)).Select(DnD.Multiplayer.BattleDrawingRules.Hash).Distinct().ToArray();
            completed.ExecuteUndo(mapData); remoteEraseBefore = null; drawingDirty = true;
            if (CanDrawMap && removed.Length > 0) SharedEraseRequested?.Invoke(removed);
            return;
        }
        if (completed.Count == 0) return;
        AddAction(completed);
        Report("Erased " + completed.CellCount + " tile/object entries and " + completed.StrokeCount + " drawing strokes. One Undo restores this gesture.");
    }
    public void EnterImageMode() { SetMode(MapEditorMode.Images); }
    public bool PrepareImageCommand()
    {
        if (!ready || !isActiveAndEnabled || !CanEditMap) return false;
        CompleteEditing(); inputSurface?.CancelCapture(); scrollRect.StopMovement(); return true;
    }
    public void FinishImageGesture() { CompleteEditing(); inputSurface?.CancelCapture(); }
    public void RecordImageAction(MapAction action)
    { AddAction(action); imageController?.ModelChanged(); refreshNeeded = true; }
    public void ImageFeedback(string text, bool error = false) { Report(text, error); }
    public void NetworkImageStatus(string text) { if (statusText != null) { statusText.richText = false; statusText.text = text; } }
    public Vector2 VisibleMapCenter()
    {
        Vector2 point = contentRect.InverseTransformPoint(scrollRect.viewport.TransformPoint(scrollRect.viewport.rect.center));
        return new Vector2(contentRect.rect.width <= scrollRect.viewport.rect.width ? mapSize * 0.5f : Mathf.Clamp(point.x / currentZoom / cellBaseSize, 0, mapSize),
            contentRect.rect.height <= scrollRect.viewport.rect.height ? mapSize * 0.5f : Mathf.Clamp(-point.y / currentZoom / cellBaseSize, 0, mapSize));
    }
    public void CenterMapView(Vector2 cells)
    {
        if (!ready || !MapCoordinates.Finite(cells.x) || !MapCoordinates.Finite(cells.y)) return;
        if (CanEditMap) { if (!PrepareImageCommand()) return; }
        else { EnterSelectMode(); inputSurface?.CancelCapture(); scrollRect.StopMovement(); }
        Vector2 center = scrollRect.viewport.rect.center;
        Vector2 pivot = new Vector2(scrollRect.viewport.rect.xMin, scrollRect.viewport.rect.yMax);
        contentRect.anchoredPosition = center - pivot - new Vector2(cells.x, -cells.y) * cellBaseSize * currentZoom;
        ClampContent(); refreshNeeded = true;
    }
    public void SetDrawColor(Color color)
    {
        if (!MapCoordinates.Finite(color.r) || !MapCoordinates.Finite(color.g) || !MapCoordinates.Finite(color.b) || !MapCoordinates.Finite(color.a)) return;
        selectedDrawColor = new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), Mathf.Clamp01(color.a));
    }
    public void ChangeDrawWidth(float delta)
    {
        if (!MapCoordinates.Finite(delta)) return;
        SetDrawWidth(drawWidth + delta);
    }
    public void SetDrawWidth(float value)
    {
        if (!MapCoordinates.Finite(value)) return;
        drawWidth = Mathf.Clamp(value, 1, 20); Report("Brush width: " + drawWidth.ToString("0.#") + ".");
    }
    private void OnValidate() { SanitizePreferences(); }
    private void SanitizePreferences()
    {
        EnsureObjectSprites();
        if ((int)selectedDrawingTool < 0 || (int)selectedDrawingTool > 2) selectedDrawingTool = MapDrawingTool.Freehand;
        if ((int)selectedEraseTarget < 0 || (int)selectedEraseTarget > 3) selectedEraseTarget = MapEraseTarget.Tiles;
        drawingEraserRadius = MapCoordinates.Finite(drawingEraserRadius) ? Mathf.Clamp(drawingEraserRadius, 2, 64) : 12;
        objectIconScale = MapCoordinates.Finite(objectIconScale) ? Mathf.Clamp(objectIconScale, 0.1f, 1f) : 0.9f;
        drawWidth = MapCoordinates.Finite(drawWidth) ? Mathf.Clamp(drawWidth, 1, 20) : 3;
        drawMinDistance = MapCoordinates.Finite(drawMinDistance) ? Mathf.Max(0.1f, drawMinDistance) : 2;
        gridLineWidth = MapCoordinates.Finite(gridLineWidth) ? Mathf.Clamp(gridLineWidth, 0.5f, 20) : 2;
        selectedDrawColor = SafeColor(selectedDrawColor); gridLineColor = SafeColor(gridLineColor);
    }
    private static Color SafeColor(Color c) => new Color(MapCoordinates.Finite(c.r) ? Mathf.Clamp01(c.r) : 0,
        MapCoordinates.Finite(c.g) ? Mathf.Clamp01(c.g) : 0, MapCoordinates.Finite(c.b) ? Mathf.Clamp01(c.b) : 0,
        MapCoordinates.Finite(c.a) ? Mathf.Clamp01(c.a) : 1);
    private void EnsureObjectSprites()
    {
        if (objectSprites != null && objectSprites.Length == MapObjectRules.MaximumId + 1) return;
        var updated = new Sprite[MapObjectRules.MaximumId + 1];
        if (objectSprites != null) Array.Copy(objectSprites, updated, Math.Min(objectSprites.Length, updated.Length));
        objectSprites = updated;
    }
    public void ToggleGridLines() { showGridLines = !showGridLines; refreshNeeded = true; }
    public void ToggleTerrainOverlay() { showTerrainOverlay = !showTerrainOverlay; refreshNeeded = true; }
    public MapData GetMapData() { return mapData; }
    public float GetCurrentZoom() { return currentZoom; }
    public void ZoomIn() { SetZoom(currentZoom + 0.1f); }
    public void ZoomOut() { SetZoom(currentZoom - 0.1f); }
    private void SetZoom(float value)
    {
        if (!ready) return;
        CompleteEditing(); inputSurface?.CancelCapture(); scrollRect.StopMovement();
        float next = Mathf.Clamp(value, MinimumZoom, MaximumZoom); if (Mathf.Approximately(next, currentZoom)) return;
        Vector3 centerWorld = scrollRect.viewport.TransformPoint(scrollRect.viewport.rect.center);
        Vector2 logicalCenter = contentRect.InverseTransformPoint(centerWorld) / currentZoom;
        Vector2 targetCenter = scrollRect.viewport.InverseTransformPoint(centerWorld);
        currentZoom = next; SetContentSize();
        Vector2 pivot = new Vector2(scrollRect.viewport.rect.xMin, scrollRect.viewport.rect.yMax);
        contentRect.anchoredPosition = targetCenter - pivot - logicalCenter * currentZoom; ClampContent();
        refreshNeeded = drawingDirty = true; ZoomChanged?.Invoke(currentZoom);
        Report("Zoom: " + Mathf.RoundToInt(currentZoom * 100) + "%.");
    }
    private void SetContentSize()
    { float extent = mapData.mapSize * cellBaseSize * currentZoom; contentRect.sizeDelta = new Vector2(extent, extent); }
    private void ClampContent()
    {
        Vector2 difference = contentRect.rect.size - scrollRect.viewport.rect.size;
        contentRect.anchoredPosition = new Vector2(Mathf.Clamp(contentRect.anchoredPosition.x, -Mathf.Max(0, difference.x), 0),
            Mathf.Clamp(contentRect.anchoredPosition.y, 0, Mathf.Max(0, difference.y)));
    }
    private void UpdateSelection()
    {
        if (selection == null) return;
        bool valid = selectedCell.HasValue && mapData.ContainsCell(selectedCell.Value.x, selectedCell.Value.y);
        selection.gameObject.SetActive(valid);
        if (selectedCellInfoText != null) { selectedCellInfoText.richText = false; selectedCellInfoText.text = "No cell selected."; }
        if (!valid) return;
        var pos = selectedCell.Value; PositionCell(selection.rectTransform, pos, cellBaseSize * currentZoom);
        if (selectedCellInfoText != null)
        {
            int textureId = mapData.textureLayer[pos.x, pos.y];
            selectedCellInfoText.text = "Position: " + pos.x + ", " + pos.y + "\nTile: " + GetTileName(textureId) +
                "\nObject: " + GetObjectName(mapData.objectLayer[pos.x, pos.y]);
        }
    }
    public void NewMap()
    {
        if (!ready || !CanEditMap) return;
        if (mapSize < 1 || mapSize > MapPersistence.MaximumMapSize || !MapPersistence.ValidCellSize(cellBaseSize))
        { Report("Invalid map size or cell size in the Inspector.", true); return; }
        ResetWorkspace(new MapData(mapSize), cellBaseSize);
        legacyLoaded = false; currentMapName = UniqueName(MapPersistence.TryName(defaultFileName, out var prefix, out _) ? prefix : "New map");
        if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(currentMapName);
        Report("New map: " + mapSize + " × " + mapSize + ".");
    }
    private void ResetWorkspace(MapData replacement, float cellSize)
    {
        inputSurface?.CancelCapture(); CancelEditing();
        foreach (var image in groundCells.Values) ReturnCell(image, groundPool); groundCells.Clear();
        foreach (var image in objectCells.Values) ReturnCell(image, objectPool); objectCells.Clear();
        strokeRemoval.Clear(); strokeRemoval.AddRange(strokeViews.Keys); foreach (var stroke in strokeRemoval) ReleaseStroke(stroke);
        WorkspaceEpoch = checked(WorkspaceEpoch + 1); TouchModel();
        undoStack.Clear(); redoStack.Clear(); mapData = replacement; mapSize = replacement.mapSize; cellBaseSize = cellSize;
        currentZoom = 1; selectedCell = null; Mode = MapEditorMode.Select; erasing = false; UpdateModeFields();
        imageController?.ResetSelection();
        scrollRect.StopMovement(); contentRect.anchoredPosition = Vector2.zero; SetContentSize();
        refreshNeeded = drawingDirty = true; ZoomChanged?.Invoke(currentZoom); Canvas.ForceUpdateCanvases(); RefreshVisible();
    }
    public void Undo()
    {
        if (!ready || !CanEditMap) return; CompleteEditing(); inputSurface?.CancelCapture();
        if (undoStack.Count == 0) { Report("Nothing to undo."); return; }
        var action = undoStack[undoStack.Count - 1]; undoStack.RemoveAt(undoStack.Count - 1);
        action.ExecuteUndo(mapData); TouchModel(); redoStack.Add(action); imageController?.ModelChanged(); refreshNeeded = drawingDirty = true; UpdateSelection(); Report("Undo.");
    }
    public void Redo()
    {
        if (!ready || !CanEditMap) return; CompleteEditing(); inputSurface?.CancelCapture();
        if (redoStack.Count == 0) { Report("Nothing to redo."); return; }
        var action = redoStack[redoStack.Count - 1]; redoStack.RemoveAt(redoStack.Count - 1);
        action.ExecuteRedo(mapData); TouchModel(); undoStack.Add(action); imageController?.ModelChanged(); refreshNeeded = drawingDirty = true; UpdateSelection(); Report("Redo.");
    }
    private void AddAction(MapAction action)
    { TouchModel(); undoStack.Add(action); if (undoStack.Count > MaximumUndo) undoStack.RemoveAt(0); redoStack.Clear(); }
    public void RecordSharedDrawingAction(MapAction action)
    {
        if (!CanEditMap || action == null) throw new InvalidOperationException("Only the DM commits shared drawing requests.");
        AddAction(action); drawingDirty = true;
    }
    public void SetSharedWorkspaceEpoch(int epoch) { if (sharedReadOnly && epoch > 0) WorkspaceEpoch = epoch; }
    public void RefreshSharedImages() { imageController?.ModelChanged(); refreshNeeded = true; }
    // Deep validated snapshots shared by battle persistence and the creator's renderer.
    public MapSaveData CaptureSnapshot()
    {
        if (!ready) throw new InvalidOperationException("The map is not ready yet.");
        CompleteEditing(); inputSurface?.CancelCapture();
        return MapPersistence.Encode(mapData, cellBaseSize);
    }
    public void ApplySnapshot(MapData replacement, float cellSize, string displayName)
    {
        if (!ready) throw new InvalidOperationException("The map is not ready yet.");
        if (!CanEditMap) throw new InvalidOperationException("Only the DM can replace the battle map.");
        if (!MapPersistence.TryName(displayName, out string name, out string error)) throw new ArgumentException(error);
        var copy = MapPersistence.Decode(MapPersistence.Encode(replacement, cellSize), cellSize, out float validatedSize, out _);
        // Decode and prepare every embedded image before changing the current workspace.
        imageController?.PrepareTextures(copy);
        ResetWorkspace(copy, validatedSize);
        legacyLoaded = false; currentMapName = name;
        if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(name);
        Report("Loaded battle map working copy: " + name + ".");
    }
    // Network updates replace model data without resetting this viewer's zoom/pan,
    // token selection, pending placement or creating/writing any map files.
    public void ApplySharedSnapshot(MapData replacement, float cellSize, string displayName)
    {
        if (!ready || !sharedReadOnly) throw new InvalidOperationException("A shared map requires a ready client viewer.");
        if (!MapPersistence.TryName(displayName, out string name, out string error)) throw new FormatException(error);
        if (replacement == null || !MapPersistence.ValidCellSize(cellSize)) throw new FormatException("Invalid shared map.");
        imageController?.PrepareTextures(replacement);
        inputSurface?.CancelCapture(); CancelEditing();
        mapData = replacement; mapSize = replacement.mapSize; cellBaseSize = cellSize;
        undoStack.Clear(); redoStack.Clear(); TouchModel();
        currentMapName = name;
        if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(name);
        if (selectedCell.HasValue && !mapData.ContainsCell(selectedCell.Value.x, selectedCell.Value.y)) selectedCell = null;
        imageController?.ResetSelection(); SetContentSize(); ClampContent();
        refreshNeeded = drawingDirty = true; RefreshVisible(); ZoomChanged?.Invoke(currentZoom);
    }
    public void SaveCurrentMap()
    {
        if (!ready) return;
        string requested = mapNameInput != null && !string.IsNullOrWhiteSpace(mapNameInput.text) ? mapNameInput.text : currentMapName;
        SaveMap(requested);
    }
    public void SaveMap(string filename)
    {
        if (!ready || !CanEditMap) return;
        if (battleCopyMode)
        {
            if (BattleSaveRequested != null) BattleSaveRequested(filename);
            else Report("Battle map saving is unavailable because BattleMapSession is inactive. The original map was not written.", true);
            return;
        }
        if (!MapPersistence.TryName(filename, out var name, out string error)) { Report(error, true); return; }
        CompleteEditing(); inputSurface?.CancelCapture();
        try
        {
            MapPersistence.WriteAtomic(Path.Combine(MapsFolder, name + ".json"), mapData, cellBaseSize,
                legacyLoaded && string.Equals(name, currentMapName, StringComparison.OrdinalIgnoreCase));
            currentMapName = name; legacyLoaded = false;
            if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(name);
            RefreshMapList(); Report("Saved: " + name + ".");
        }
        catch (Exception ex) { Report("Unable to save map: " + ex.Message, true); }
    }
    public void LoadSelectedMap()
    {
        if (!ready) return;
        if (mapListDropdown != null)
        {
            if (mapListDropdown.options.Count == 0) { Report("No saved maps are available."); return; }
            LoadMap(mapListDropdown.options[mapListDropdown.value].text);
        }
        else LoadMap(currentMapName);
    }
    public void LoadMap(string filename)
    {
        if (!ready || !CanEditMap) return;
        if (battleCopyMode)
        {
            if (BattleLoadRequested != null) BattleLoadRequested(filename);
            else Report("Battle map loading is unavailable because BattleMapSession is inactive.", true);
            return;
        }
        if (!MapPersistence.TryName(filename, out var name, out string error)) { Report(error, true); return; }
        MapData loaded; float cellSize; bool migrated;
        try
        {
            loaded = MapPersistence.Read(Path.Combine(MapsFolder, name + ".json"), cellBaseSize, out cellSize, out migrated);
            imageController?.PrepareTextures(loaded);
        }
        catch (Exception ex) { Report("Unable to load map. Your current map and undo history were kept. " + ex.Message, true); return; }
        ResetWorkspace(loaded, cellSize); legacyLoaded = migrated; currentMapName = name;
        if (mapNameInput != null) mapNameInput.SetTextWithoutNotify(name);
        RefreshMapList(); Report(migrated ? "Loaded legacy map: " + name + ". Objects and drawings restored; choose textures for the surface layer." : "Loaded: " + name + ".");
    }
    public List<string> GetSavedMapNames()
    {
        var names = new List<string>(); if (!Directory.Exists(MapsFolder)) return names;
        foreach (string path in Directory.GetFiles(MapsFolder, "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (MapPersistence.TryName(name, out _, out _)) names.Add(name);
        }
        names.Sort(StringComparer.OrdinalIgnoreCase); return names;
    }
    public void RefreshMapList()
    {
        if (mapListDropdown == null) return;
        try
        {
            var names = GetSavedMapNames(); mapListDropdown.ClearOptions(); mapListDropdown.AddOptions(names);
            mapListDropdown.interactable = names.Count > 0;
            if (names.Count > 0) mapListDropdown.SetValueWithoutNotify(Mathf.Max(0, names.IndexOf(currentMapName)));
            mapListDropdown.RefreshShownValue();
        }
        catch (Exception ex) { Report("Unable to list saved maps: " + ex.Message, true); }
    }
    private string UniqueName(string prefix)
    {
        string name = prefix; int index = 2;
        string shortPrefix = prefix.Substring(0, Math.Min(prefix.Length, 90));
        while (File.Exists(Path.Combine(MapsFolder, name + ".json"))) name = shortPrefix + " " + index++;
        return name;
    }
    private void Report(string text, bool error = false)
    {
        if (statusText != null) { statusText.richText = false; statusText.text = text; }
        if (error) Debug.LogError("[MapManager] " + text, this);
        else Debug.Log("[MapManager] " + text, this);
    }
    private static RectTransform NewRect(string name, Transform parent)
    {
        // Create the renderer before adding any Graphic: clipping can run immediately on enable.
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).transform;
        rect.SetParent(parent, false); return rect;
    }
    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(0, 1);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    private void OnDisable() { if (inputSurface != null) inputSurface.CancelCapture(); CancelEditing(); if (scrollRect != null) scrollRect.StopMovement(); }
    private void OnDestroy()
    {
        if (inputSurface != null && inputSurface.manager == this)
        { inputSurface.manager = null; if (ownsInputSurface) Destroy(inputSurface); }
        foreach (var image in groundCells.Values.Concat(groundPool).Concat(objectCells.Values).Concat(objectPool)) if (image != null) Destroy(image.gameObject);
        foreach (var graphic in strokeViews.Values.SelectMany(v => v).Concat(strokePool)) if (graphic != null) Destroy(graphic.gameObject);
        if (grid != null) Destroy(grid.gameObject); if (selection != null) Destroy(selection.gameObject);
    }
}
