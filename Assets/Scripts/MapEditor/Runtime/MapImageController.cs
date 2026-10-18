using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed class MapImageController : MonoBehaviour
{
    private MapManager manager;
    private RectTransform[] layers;
    private readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    private readonly Dictionary<string, RawImage> views = new Dictionary<string, RawImage>();
    private string selectedId, dragId;
    private bool importing;
    public string LastImportStatus { get; private set; }
    public int LoadedImageCount => textures.Count;
    public int VisibleImageCount => views.Values.Count(view => view != null && view.gameObject.activeInHierarchy && view.texture != null);
    private MapData dragBefore;
    private Vector2? dragStart;
    private Vector2 dragCenter;
    public event Action Changed;
    public event Action<string> Feedback;
    private void Tell(string text, bool error = false)
    {
        LastImportStatus = text;
        if (error) { manager.NetworkImageStatus(text); Debug.LogWarning("[Map images] " + text, this); }
        else manager.ImageFeedback(text);
        Feedback?.Invoke(text);
    }
    public void NetworkFeedback(string text) { manager.NetworkImageStatus(text); Feedback?.Invoke(text); }
    public MapImagePlacement Selected => manager == null ? null : manager.GetMapData().images.Find(item => item.id == selectedId);
    public bool IsDragging => dragBefore != null;
    public IReadOnlyList<MapImagePlacement> Items => manager.GetMapData().images;
    public Texture2D SelectedTexture => Selected != null && textures.TryGetValue(Selected.assetId, out var texture) ? texture : null;

    public void Initialize(MapManager owner, RectTransform[] containers)
    { manager = owner; layers = containers; ModelChanged(); }
    public void PrepareTextures(MapData data)
    {
        var added = new List<string>();
        try
        {
            foreach (var asset in data.imageAssets)
            {
                if (textures.ContainsKey(asset.id) || manager != null && manager.IsSharedMapViewer && string.IsNullOrEmpty(asset.encodedData)) continue;
                byte[] bytes = Convert.FromBase64String(asset.encodedData);
                MapImageRules.ReadDimensions(bytes, out int width, out int height);
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                try
                {
                    if (!ImageConversion.LoadImage(texture, bytes, true) || texture.width != width || texture.height != height)
                        throw new FormatException("Image could not be decoded: " + (data.images.Find(item => item.assetId == asset.id)?.name ?? "imported image"));
                    texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
                    textures.Add(asset.id, texture); added.Add(asset.id);
                }
                catch { Destroy(texture); throw; }
            }
        }
        catch
        { foreach (string id in added) { Destroy(textures[id]); textures.Remove(id); } throw; }
    }
    public void ModelChanged()
    {
        if (manager == null || layers == null) return;
        PrepareTextures(manager.GetMapData()); RefreshViews();
        var keep = new HashSet<string>(manager.GetMapData().imageAssets.Select(asset => asset.id));
        foreach (string key in textures.Keys.Where(key => !keep.Contains(key)).ToArray()) { Destroy(textures[key]); textures.Remove(key); }
        if (Selected == null) selectedId = null;
        Changed?.Invoke();
    }
    public void RefreshViews()
    {
        if (manager == null || layers == null) return;
        var model = manager.GetMapData(); var keep = new HashSet<string>(model.images.Select(item => item.id));
        foreach (string id in views.Keys.Where(id => !keep.Contains(id)).ToArray()) { Destroy(views[id].gameObject); views.Remove(id); }
        float size = manager.cellBaseSize * manager.GetCurrentZoom();
        foreach (var item in model.images)
        {
            if (!views.TryGetValue(item.id, out var view))
            {
                var rect = NewRect("MapImage_" + item.id, layers[(int)item.layer]); view = rect.gameObject.AddComponent<RawImage>();
                view.raycastTarget = false; views.Add(item.id, view);
                var frame = NewRect("SelectionFrame", rect); Stretch(frame); frame.gameObject.AddComponent<MapImageFrame>();
            }
            var transform = view.rectTransform; transform.SetParent(layers[(int)item.layer], false);
            transform.anchorMin = transform.anchorMax = new Vector2(0, 1); transform.pivot = new Vector2(0.5f, 0.5f);
            transform.anchoredPosition = new Vector2(item.x * size, -item.y * size);
            transform.sizeDelta = new Vector2(item.width * size, item.height * size);
            transform.localScale = Vector3.one; transform.localRotation = Quaternion.Euler(0, 0, -item.angle);
            bool loaded = textures.TryGetValue(item.assetId, out var texture);
            view.texture = texture; view.color = new Color(1, 1, 1, item.opacity);
            view.gameObject.SetActive(item.visible && loaded); transform.SetAsLastSibling();
            transform.GetChild(0).gameObject.SetActive(item.id == selectedId && manager.Mode == MapEditorMode.Images);
        }
    }
    private MapData Snapshot()
    {
        var data = manager.GetMapData(); var snapshot = new MapData(data.mapSize);
        MapImageRules.CloneLayer(data.imageAssets, data.images, data.mapSize, false, out snapshot.imageAssets, out snapshot.images); return snapshot;
    }
    private bool Change(Action<MapData> mutate)
    {
        if (manager == null || !manager.PrepareImageCommand()) return false;
        try
        {
            var before = Snapshot(); var after = Snapshot(); mutate(after);
            MapImageRules.CloneLayer(after.imageAssets, after.images, after.mapSize, false, out var checkedAssets, out var checkedImages);
            after.imageAssets = checkedAssets; after.images = checkedImages;
            var action = new MapImageStateAction(before, after); PrepareTextures(after); action.ExecuteRedo(manager.GetMapData()); manager.RecordImageAction(action);
            return true;
        }
        catch (Exception ex) { Tell(ex.Message, true); return false; }
    }
    public async void BrowseImport()
    {
        if (!manager.PrepareImageCommand()) return;
        try
        {
            var originalMap = manager.GetMapData();
            string path = await MapImageFilePicker.PickAsync();
            if (this == null || manager == null || !manager.CanEditMap) return;
            if (!ReferenceEquals(originalMap, manager.GetMapData())) { Tell("The map changed while the file picker was open. Please import again."); return; }
            if (!string.IsNullOrWhiteSpace(path)) ImportPath(path);
        }
        catch (Exception ex) { if (this != null && manager != null) Tell(ex.Message, true); }
    }
    public async void ImportPath(string path)
    {
        if (importing) { Tell("An image is already being prepared. Please wait."); return; }
        if (!manager.PrepareImageCommand()) return;
        importing = true;
        try
        {
            path = (path ?? "").Trim().Trim('"');
            var originalMap = manager.GetMapData();
            Tell("Preparing image • large files are resized automatically. You can keep playing.");
            var converted = await MapImageImporter.ImportAsync(path);
            if (this == null || manager == null || !manager.CanEditMap) return;
            if (!ReferenceEquals(originalMap, manager.GetMapData())) { Tell("The map changed during conversion. Please import again."); return; }
            string name = Path.GetFileNameWithoutExtension(path);
            if (ImportPreparedImage(converted, name)) Tell("Image imported: " + converted.originalWidth + "×" + converted.originalHeight + " → " + converted.width + "×" + converted.height +
                " (" + (converted.bytes.Length / 1024) + " KiB). Sharing with players…");
        }
        catch (Exception ex) { if (this != null && manager != null) Tell("Unable to import image: " + ex.Message, true); }
        finally { importing = false; }
    }
    public bool ImportPreparedImage(MapImageImporter.Result converted, string name)
    {
        if (manager == null || !manager.PrepareImageCommand()) return false;
        if (converted == null || converted.bytes == null || converted.bytes.Length > MapImageImporter.MaximumOutputBytes)
            throw new FormatException("The converted image exceeds 1 MiB.");
        MapImageRules.ReadDimensions(converted.bytes, out int width, out int height);
        if (width != converted.width || height != converted.height || width > MapImageImporter.MaximumSide || height > MapImageImporter.MaximumSide)
            throw new FormatException("Invalid converted image dimensions.");
        var asset = new MapImageAsset { id = MapImageRules.Hash(converted.bytes), encodedData = Convert.ToBase64String(converted.bytes), pixelWidth = width, pixelHeight = height };
        string id = Guid.NewGuid().ToString("N");
        name = string.IsNullOrWhiteSpace(name) ? "Image" : name.Trim(); if (name.Length > 120) name = name.Substring(0, 120);
        Vector2 center = manager.VisibleMapCenter(); float span = Mathf.Min(10, manager.mapSize);
        if (!Change(data =>
        {
            if (data.imageAssets.All(existing => existing.id != asset.id)) data.imageAssets.Add(asset);
            data.images.Add(new MapImagePlacement { id = id, assetId = asset.id, name = UniqueName(data, name), x = center.x, y = center.y,
                width = span, height = Mathf.Clamp(span * height / width, .01f, 2048), layer = MapImageLayer.Surface });
        })) return false;
        Select(id); return true;
    }
    private static string UniqueName(MapData data, string prefix)
    {
        if (prefix.Length > 120) prefix = prefix.Substring(0, 120);
        string value = prefix; int count = 2;
        while (data.images.Any(item => string.Equals(item.name, value, StringComparison.OrdinalIgnoreCase))) value = prefix + " (" + count++ + ")";
        return value;
    }
    public void Select(string id)
    {
        manager.FinishImageGesture(); selectedId = manager.GetMapData().images.Any(item => item.id == id) ? id : null;
        manager.EnterImageMode(); RefreshViews(); Changed?.Invoke();
    }
    public void Apply(MapImagePlacement value)
    {
        var selected = Selected;
        if (selected == null || selected.locked) { Tell("Unlock the selected image to change its transform."); return; }
        value = value.Copy(); value.id = selected.id; value.assetId = selected.assetId; value.angle = MapImageRules.NormalizeAngle(value.angle);
        if (SamePlacement(selected, value)) return;
        Change(data => { int index = data.images.FindIndex(item => item.id == value.id); data.images[index] = value; });
    }
    private static bool SamePlacement(MapImagePlacement a, MapImagePlacement b)
    {
        return a.name == b.name && a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height &&
            a.angle == b.angle && a.opacity == b.opacity && a.visible == b.visible && a.locked == b.locked && a.layer == b.layer;
    }
    public void ToggleVisibility(bool value) { var item = Selected; if (item != null && item.visible != value) Change(data => data.images.Find(image => image.id == item.id).visible = value); }
    public void ToggleLock(bool value) { var item = Selected; if (item != null && item.locked != value) Change(data => data.images.Find(image => image.id == item.id).locked = value); }
    public void RemoveSelected()
    {
        var item = Selected; if (item == null) return;
        if (item.locked) { Tell("Unlock the image before removing it."); return; }
        if (Change(data => { data.images.RemoveAll(image => image.id == item.id); var used = new HashSet<string>(data.images.Select(image => image.assetId)); data.imageAssets.RemoveAll(asset => !used.Contains(asset.id)); }))
        { selectedId = null; Changed?.Invoke(); }
    }
    public void DuplicateSelected()
    {
        var item = Selected; if (item == null) return;
        var copy = item.Copy(); copy.id = Guid.NewGuid().ToString("N"); copy.locked = false;
        copy.x = Mathf.Clamp(copy.x + 1, 0, manager.mapSize); copy.y = Mathf.Clamp(copy.y + 1, 0, manager.mapSize);
        if (Change(data => { copy.name = UniqueName(data, item.name); data.images.Add(copy); })) Select(copy.id);
    }
    public void ReorderSelected(int direction)
    {
        var item = Selected; if (item == null || item.locked) return;
        int index = manager.GetMapData().images.FindIndex(image => image.id == item.id);
        int step = Math.Sign(direction); if (step == 0) return;
        int next = index + step;
        while (next >= 0 && next < manager.GetMapData().images.Count && manager.GetMapData().images[next].layer != item.layer) next += step;
        if (next < 0 || next >= manager.GetMapData().images.Count) return;
        Change(data => { var current = data.images[index]; data.images.RemoveAt(index); data.images.Insert(next, current); });
    }
    public void ScaleSelected(float factor)
    { var item = Selected; if (item == null) return; var next = item.Copy(); next.width *= factor; next.height *= factor; Apply(next); }
    public void RotateSelected(float degrees)
    { var item = Selected; if (item == null) return; var next = item.Copy(); next.angle += degrees; Apply(next); }
    public void CenterView() { var item = Selected; if (item != null) manager.CenterMapView(new Vector2(item.x, item.y)); }
    public void BeginDrag(Vector2 logicalPoint)
    {
        Vector2 point = new Vector2(logicalPoint.x, -logicalPoint.y) / manager.cellBaseSize;
        MapImagePlacement hit = Selected != null && Selected.visible && Selected.opacity > 0 && MapImageRules.Contains(Selected, point) ? Selected : null;
        for (int layer = 2; layer >= 0 && hit == null; layer--)
            for (int i = manager.GetMapData().images.Count - 1; i >= 0; i--)
            {
                var item = manager.GetMapData().images[i];
                if ((int)item.layer == layer && item.visible && item.opacity > 0 && MapImageRules.Contains(item, point)) { hit = item; break; }
            }
        if (hit == null) return;
        selectedId = hit.id; RefreshViews(); Changed?.Invoke();
        if (hit.locked) { Tell("Image is locked. Select it in Images to unlock it."); return; }
        dragId = hit.id; dragBefore = Snapshot(); dragStart = point; dragCenter = new Vector2(hit.x, hit.y);
    }
    public void Drag(Vector2 logicalPoint)
    {
        if (dragBefore == null) return;
        var item = manager.GetMapData().images.Find(image => image.id == dragId); if (item == null) return;
        Vector2 point = new Vector2(logicalPoint.x, -logicalPoint.y) / manager.cellBaseSize;
        if (!dragStart.HasValue) { dragStart = point; dragCenter = new Vector2(item.x, item.y); return; }
        Vector2 next = dragCenter + point - dragStart.Value;
        item.x = Mathf.Clamp(next.x, 0, manager.mapSize); item.y = Mathf.Clamp(next.y, 0, manager.mapSize); RefreshViews();
    }
    public void Outside() { dragStart = null; }
    public void CompleteDrag()
    {
        if (dragBefore == null) return;
        var before = dragBefore; string id = dragId; dragBefore = null; dragId = null; dragStart = null;
        var original = before.images.Find(item => item.id == id); var current = manager.GetMapData().images.Find(item => item.id == id);
        if (original != null && current != null && (original.x != current.x || original.y != current.y)) manager.RecordImageAction(new MapImageStateAction(before, Snapshot()));
        else Changed?.Invoke();
    }
    public void CancelDrag()
    {
        if (dragBefore == null) return;
        var before = dragBefore; dragBefore = null; dragId = null; dragStart = null;
        MapImageRules.CloneLayer(before.imageAssets, before.images, before.mapSize, false, out manager.GetMapData().imageAssets, out manager.GetMapData().images);
        RefreshViews(); Changed?.Invoke();
    }
    public void ResetSelection() { selectedId = null; ModelChanged(); }
    private static RectTransform NewRect(string name, Transform parent)
    { var rect = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer)).transform; rect.SetParent(parent, false); return rect; }
    private static void Stretch(RectTransform rect)
    { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    private void OnDestroy()
    {
        foreach (var view in views.Values) if (view != null) Destroy(view.gameObject);
        foreach (var texture in textures.Values) if (texture != null) Destroy(texture);
        views.Clear(); textures.Clear();
        if (layers != null) foreach (var layer in layers) if (layer != null) Destroy(layer.gameObject);
    }
}
