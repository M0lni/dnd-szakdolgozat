using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum MapPaletteKind { Objects, Tiles }

public sealed class MapObjectBrowser : MonoBehaviour
{
    public MapManager manager;
    public MapPaletteKind paletteKind;
    private bool Tiles => paletteKind == MapPaletteKind.Tiles;
    private int SelectedId => Tiles ? manager.selectedTextureId : manager.selectedObjectType;
    private string Noun => Tiles ? "tiles" : "objects";
    public MapObjectCatalog catalog;
    public TMP_InputField searchInput;
    public TMP_Dropdown categoryDropdown, sourceDropdown;
    public TMP_Text countText, selectedText, pageText;
    public ScrollRect scrollRect;
    public GridLayoutGroup grid;
    public MapObjectBrowserItem itemTemplate;
    public Button previousButton, nextButton, clearSearchButton;
    public Button closeButton;
    public GameObject closeTarget;
    public bool closeAfterChoose;
    [Range(8, 100)] public int pageSize = 64;
    [Header("Compact cards")]
    [Range(56, 180)] public float minimumCardWidth = 72;
    [Range(64, 180)] public float cardHeight = 84;
    [Range(24, 100)] public float previewSize = 48;
    public bool showCardDetails;
    private readonly List<MapObjectBrowserItem> views = new List<MapObjectBrowserItem>();
    private List<MapObjectDefinition> matches = new List<MapObjectDefinition>();
    private List<string> categories, sources;
    private int page;
    private bool initialized;
    private Vector2 lastSize;
    private bool layoutDirty = true;

    private void Start()
    {
        if (manager == null || catalog == null || searchInput == null || categoryDropdown == null || sourceDropdown == null ||
            scrollRect == null || scrollRect.content == null || scrollRect.viewport == null || grid == null || itemTemplate == null ||
            previousButton == null || nextButton == null || clearSearchButton == null)
        { Debug.LogError("Map palette references are incomplete.", this); enabled = false; return; }
        try { catalog.Validate(); }
        catch (Exception ex) { Debug.LogError("Invalid palette catalog: " + ex.Message, catalog); enabled = false; return; }
        if (Tiles) { if (manager.textureCatalog != catalog) manager.AssignTextureCatalog(catalog); }
        else if (manager.objectCatalog != catalog) manager.AssignObjectCatalog(catalog);
        categories = catalog.Categories(); sources = catalog.Sources();
        Populate(categoryDropdown, "All categories", categories); Populate(sourceDropdown, "All sources", sources);
        searchInput.onValueChanged.AddListener(SearchChanged);
        categoryDropdown.onValueChanged.AddListener(FilterChanged); sourceDropdown.onValueChanged.AddListener(FilterChanged);
        previousButton.onClick.AddListener(Previous); nextButton.onClick.AddListener(Next); clearSearchButton.onClick.AddListener(ClearSearch);
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        itemTemplate.gameObject.SetActive(false); initialized = true; ApplyFilters();
    }
    private static void Populate(TMP_Dropdown dropdown, string first, List<string> options)
    {
        dropdown.ClearOptions(); dropdown.AddOptions(new[] { first }.Concat(options).ToList()); dropdown.SetValueWithoutNotify(0);
    }
    private void SearchChanged(string value) { ApplyFilters(); }
    private void FilterChanged(int value) { ApplyFilters(); }
    private void ApplyFilters()
    {
        if (!initialized) return;
        matches = catalog.Search(searchInput.text, Selected(categoryDropdown, categories), Selected(sourceDropdown, sources));
        page = 0; ShowPage();
    }
    private static string Selected(TMP_Dropdown dropdown, List<string> options)
    { return dropdown.value > 0 && dropdown.value <= options.Count ? options[dropdown.value - 1] : null; }
    private void ClearSearch()
    {
        searchInput.SetTextWithoutNotify(""); categoryDropdown.SetValueWithoutNotify(0); sourceDropdown.SetValueWithoutNotify(0); ApplyFilters();
    }
    private void Previous() { if (page > 0) { page--; ShowPage(); } }
    private void Next() { if ((page + 1) * SafePageSize < matches.Count) { page++; ShowPage(); } }
    private int SafePageSize => Mathf.Clamp(pageSize, 8, 100);
    private void ShowPage()
    {
        int start = page * SafePageSize, count = Mathf.Min(SafePageSize, Mathf.Max(0, matches.Count - start));
        while (views.Count < count)
        {
            var view = Instantiate(itemTemplate, scrollRect.content); views.Add(view);
        }
        for (int i = 0; i < views.Count; i++)
        {
            views[i].gameObject.SetActive(i < count);
            if (i < count) { views[i].Bind(matches[start + i], Choose); views[i].Highlight(matches[start + i].id == SelectedId); }
        }
        if (countText != null) countText.text = matches.Count == 0 ? "No matching " + Noun : matches.Count + " " + Noun;
        if (pageText != null) pageText.text = (page + 1) + " / " + Mathf.Max(1, Mathf.CeilToInt((float)matches.Count / SafePageSize));
        previousButton.interactable = page > 0; nextButton.interactable = start + count < matches.Count;
        RefreshCardLayout(); Canvas.ForceUpdateCanvases(); scrollRect.verticalNormalizedPosition = 1;
        UpdateSelectedText();
    }
    private void Choose(MapObjectDefinition item)
    {
        if (Tiles) manager.SetTileTexture(item.id); else manager.SetObjectLayerType(item.id);
        UpdateSelectedText();
        for (int i = 0; i < views.Count; i++) if (views[i].gameObject.activeSelf)
        {
            int index = page * SafePageSize + i;
            views[i].Highlight(index < matches.Count && matches[index].id == SelectedId);
        }
        if (closeAfterChoose) Hide();
    }
    private void UpdateSelectedText()
    {
        if (selectedText == null) return;
        selectedText.richText = false;
        if (catalog.TryGet(SelectedId, out var selected))
            selectedText.text = selected.displayName + (Tiles ? " • 1 tile\n" : " • " + selected.cellsWide + "×" + selected.cellsHigh + " cells\n") + selected.sourceName + " • " + selected.license;
        else selectedText.text = Tiles ? "Choose a tile, then click or drag on the map." : "Choose an object, then click or drag on the map.";
    }
    private void ResizeGrid()
    {
        float width = scrollRect.viewport.rect.width - grid.padding.horizontal;
        float desired = Mathf.Clamp(minimumCardWidth, 56, 180);
        int columns = Mathf.Clamp(Mathf.FloorToInt((width + grid.spacing.x) / (desired + grid.spacing.x)), 1, 16);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = columns;
        grid.cellSize = new Vector2(Mathf.Max(40, (width - grid.spacing.x * (columns - 1)) / columns), Mathf.Clamp(cardHeight, 64, 180) + (showCardDetails ? 24 : 0));
        lastSize = scrollRect.viewport.rect.size;
    }
    public void RefreshCardLayout()
    {
        if (scrollRect == null || scrollRect.viewport == null || grid == null) return;
        ResizeGrid();
        if (itemTemplate != null) itemTemplate.ApplyLayout(grid.cellSize.y, previewSize, showCardDetails);
        foreach (var view in views) if (view != null) view.ApplyLayout(grid.cellSize.y, previewSize, showCardDetails);
        layoutDirty = false;
    }
    private void OnValidate() { layoutDirty = true; }
    private void Update()
    {
        if (!initialized) return;
        if (layoutDirty || lastSize != scrollRect.viewport.rect.size) RefreshCardLayout();
    }
    private void OnEnable() { if (initialized) { ShowPage(); UpdateSelectedText(); } }
    public void Show() { (closeTarget != null ? closeTarget : gameObject).SetActive(true); }
    public void Hide() { (closeTarget != null ? closeTarget : gameObject).SetActive(false); }
    private void OnDestroy()
    {
        if (!initialized) return;
        searchInput.onValueChanged.RemoveListener(SearchChanged);
        categoryDropdown.onValueChanged.RemoveListener(FilterChanged); sourceDropdown.onValueChanged.RemoveListener(FilterChanged);
        previousButton.onClick.RemoveListener(Previous); nextButton.onClick.RemoveListener(Next); clearSearchButton.onClick.RemoveListener(ClearSearch);
        if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
    }
}
