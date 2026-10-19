using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DnD.Bestiary;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Bestiary browsing and roster selection are coordinated by RightPanelManager.
public class MonsterBrowser : MonoBehaviour
{
    [Header("Modal controls")]
    public GameObject panelRoot;
    public Image backgroundOverlay;
    public Button closeButton;
    public Button openButton;
    public TMP_InputField searchInput;
    public TMP_Dropdown sortDropdown;
    [HideInInspector] public VirtualScrollList virtualScroll;
    [HideInInspector] public GameObject monsterItemPrefab;
    public event Action<CharacterData> OnMonsterSelected;

    [Header("Bestiary catalogue")]
    public BestiaryIndex index;
    public BestiarySegmentLoader segmentLoader;
    public RosterManager rosterManager;
    public BestiaryVirtualList virtualList;
    public BestiaryDetailsPanel detailsPanel;
    public TMP_Dropdown sourceDropdown;
    public TMP_Dropdown typeDropdown;
    public TMP_Dropdown minCrDropdown;
    public TMP_Dropdown maxCrDropdown;
    public TMP_Dropdown statsDropdown;
    public TMP_Dropdown groupDropdown;
    public TMP_InputField quantityInput;
    public Button resetFiltersButton;
    public Button retryButton;
    public Button expandAllButton;
    public Button collapseAllButton;
    public TMP_Text statusText;
    [Range(1, 50)] public int maximumQuantity = 20;

    private readonly List<string> sources = new List<string> { "" };
    private readonly List<string> types = new List<string> { "" };
    private readonly List<float?> crValues = new List<float?> { null };
    private readonly HashSet<string> collapsed = new HashSet<string>(StringComparer.Ordinal);
    private List<BestiaryIndexEntry> filtered = new List<BestiaryIndexEntry>();
    private bool initialized;
    private bool filtersReady;
    private bool adding;
    private bool searchPending;
    private float searchDue;
    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

    private void Awake() { if (Initialize()) Hide(); }
    private bool Initialize()
    {
        if (initialized) return true;
        if (index == null) index = FindFirstObjectByType<BestiaryIndex>();
        if (segmentLoader == null) segmentLoader = FindFirstObjectByType<BestiarySegmentLoader>();
        if (rosterManager == null) rosterManager = FindFirstObjectByType<RosterManager>();
        if (index == null || segmentLoader == null || virtualList == null || panelRoot == null)
        { Debug.LogError("[MonsterBrowser] Required bestiary, list or modal references are missing.", this); return false; }
        if (panelRoot == gameObject || transform.IsChildOf(panelRoot.transform))
        { Debug.LogError("[MonsterBrowser] The controller cannot be a child of its own modal root.", this); return false; }
        initialized = true;
        index.OnLoaded += OnLoaded; index.OnError += OnFailed; virtualList.BindRow += BindRow;
        if (closeButton != null) closeButton.onClick.AddListener(Hide);
        if (openButton != null) openButton.onClick.AddListener(Show);
        if (retryButton != null) retryButton.onClick.AddListener(Retry);
        if (resetFiltersButton != null) resetFiltersButton.onClick.AddListener(ResetFilters);
        if (expandAllButton != null) expandAllButton.onClick.AddListener(ExpandAll);
        if (collapseAllButton != null) collapseAllButton.onClick.AddListener(CollapseAll);
        if (searchInput != null) searchInput.onValueChanged.AddListener(OnSearch);
        foreach (var dropdown in Dropdowns()) if (dropdown != null) dropdown.onValueChanged.AddListener(OnFilter);
        Fill(sortDropdown, new List<string> { "Name ↑", "Name ↓", "CR ↑", "CR ↓", "HP ↑", "HP ↓", "AC ↑", "AC ↓", "Source ↑", "Source ↓", "Type ↑", "Type ↓" });
        Fill(groupDropdown, new List<string> { "No grouping", "Group by type", "Group by CR", "Group by source" });
        if (groupDropdown != null) { groupDropdown.SetValueWithoutNotify(1); groupDropdown.RefreshShownValue(); }
        Fill(statsDropdown, new List<string> { "All stat blocks", "Stats supplied", "Stats not supplied" });
        var labels = new List<string> { "0", "1/8", "1/4", "1/2" };
        for (int i = 1; i <= 30; i++) labels.Add(i.ToString(CultureInfo.InvariantCulture));
        foreach (string label in labels) crValues.Add(BestiaryBrowserData.ParseCr(label));
        Fill(minCrDropdown, new[] { "Any minimum CR" }.Concat(labels).ToList());
        Fill(maxCrDropdown, new[] { "Any maximum CR" }.Concat(labels).ToList());
        if (quantityInput != null) quantityInput.SetTextWithoutNotify("1");
        return true;
    }

    public void Show()
    {
        if (!Initialize()) return;
        // Enable the controller before opening a previously hidden modal.
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
        if (detailsPanel != null && detailsPanel.IsOpen) detailsPanel.panelRoot.transform.SetAsLastSibling();
        if (index.IsLoaded) OnLoaded(); else Retry();
    }
    public void Hide()
    {
        searchPending = false;
        foreach (var dropdown in Dropdowns()) if (dropdown != null && dropdown.IsExpanded) dropdown.Hide();
        if (detailsPanel != null) detailsPanel.Hide();
        if (virtualList != null) virtualList.Clear();
        if (panelRoot != null && panelRoot != gameObject && !transform.IsChildOf(panelRoot.transform)) panelRoot.SetActive(false);
    }
    private void OnDisable() { if (initialized) Hide(); }
    private void Update()
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
        if (!IsOpen) return;
        if (searchPending && Time.unscaledTime >= searchDue) { searchPending = false; RefreshList(); }
        bool escape = false;
#if ENABLE_INPUT_SYSTEM
        escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        escape = Input.GetKeyDown(KeyCode.Escape);
#endif
        if (!escape) return;
        if (detailsPanel != null && detailsPanel.IsOpen) { detailsPanel.Hide(); return; }
        foreach (var dropdown in Dropdowns()) if (dropdown != null && dropdown.IsExpanded) { dropdown.Hide(); return; }
        Hide();
    }
    private IEnumerable<TMP_Dropdown> Dropdowns() => new[] { sourceDropdown, typeDropdown, minCrDropdown, maxCrDropdown, statsDropdown, sortDropdown, groupDropdown };
    private static void Fill(TMP_Dropdown dropdown, List<string> options)
    {
        if (dropdown == null) return;
        dropdown.ClearOptions(); dropdown.AddOptions(options); dropdown.SetValueWithoutNotify(0); dropdown.RefreshShownValue();
    }
    private void Retry()
    {
        if (index.IsLoaded) { OnLoaded(); return; }
        ShowMessage("Loading bestiary…");
        if (retryButton != null) retryButton.gameObject.SetActive(false);
        index.LoadIndex();
    }
    private void OnFailed(string error)
    {
        if (!IsOpen) return;
        ShowMessage("Unable to load the bestiary. " + error);
        if (retryButton != null) retryButton.gameObject.SetActive(true);
    }
    private void OnLoaded()
    {
        if (!filtersReady)
        {
            sources.AddRange(index.AllEntries.Select(BestiaryBrowserData.Source).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
            types.AddRange(index.AllEntries.Select(BestiaryBrowserData.Type).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
            Fill(sourceDropdown, sources.Select(s => s == "" ? "All sources" : s).ToList());
            Fill(typeDropdown, types.Select(s => s == "" ? "All creature types" : s).ToList());
            filtersReady = true;
        }
        RefreshList();
    }
    private void OnSearch(string _) { searchPending = true; searchDue = Time.unscaledTime + 0.12f; }
    private void OnFilter(int _) { searchPending = false; RefreshList(); }
    public void ResetFilters()
    {
        if (!Initialize()) return;
        if (searchInput != null) searchInput.SetTextWithoutNotify("");
        foreach (var dropdown in Dropdowns()) if (dropdown != null) { dropdown.SetValueWithoutNotify(0); dropdown.RefreshShownValue(); }
        if (groupDropdown != null) { groupDropdown.SetValueWithoutNotify(1); groupDropdown.RefreshShownValue(); }
        if (quantityInput != null) quantityInput.SetTextWithoutNotify("1");
        collapsed.Clear(); searchPending = false; RefreshList();
    }
    private string Selected(TMP_Dropdown dropdown, List<string> values) => dropdown != null && dropdown.value >= 0 && dropdown.value < values.Count ? values[dropdown.value] : "";
    private float? SelectedCr(TMP_Dropdown dropdown) => dropdown != null && dropdown.value >= 0 && dropdown.value < crValues.Count ? crValues[dropdown.value] : null;
    private BestiaryGrouping Grouping => (BestiaryGrouping)(groupDropdown == null ? 0 : Mathf.Clamp(groupDropdown.value, 0, 3));
    private void RefreshList()
    {
        if (!initialized || !index.IsLoaded || !IsOpen) return;
        var min = SelectedCr(minCrDropdown); var max = SelectedCr(maxCrDropdown);
        if (min.HasValue && max.HasValue && min > max)
        { virtualList.Clear(); filtered.Clear(); ShowMessage("Minimum CR must be less than or equal to maximum CR."); return; }
        int sort = sortDropdown == null ? 0 : Mathf.Clamp(sortDropdown.value, 0, 11);
        filtered = BestiaryBrowserData.Query(index.AllEntries, searchInput == null ? "" : searchInput.text,
            Selected(sourceDropdown, sources), Selected(typeDropdown, types), min, max,
            (BestiaryStatFilter)(statsDropdown == null ? 0 : Mathf.Clamp(statsDropdown.value, 0, 2)), (BestiaryIndex.SortField)(sort / 2), sort % 2 == 0);
        RefreshRows(true);
        ShowMessage(filtered.Count == 0 ? "No monsters found. Try another search or reset the filters." : filtered.Count + " / " + index.Count + " monsters");
        if (retryButton != null) retryButton.gameObject.SetActive(false);
    }
    private void RefreshRows(bool resetScroll)
    {
        virtualList.SetData(BestiaryBrowserData.BuildRows(filtered, Grouping, collapsed), resetScroll);
        bool grouped = Grouping != BestiaryGrouping.None && filtered.Count > 0;
        if (expandAllButton != null) expandAllButton.interactable = grouped;
        if (collapseAllButton != null) collapseAllButton.interactable = grouped;
    }
    private void ToggleGroup(string key) { if (!collapsed.Add(key)) collapsed.Remove(key); RefreshRows(false); }
    private void ExpandAll() { collapsed.Clear(); RefreshRows(true); }
    private void CollapseAll()
    {
        foreach (var entry in filtered) collapsed.Add(BestiaryBrowserData.GroupKey(entry, Grouping));
        RefreshRows(true);
    }
    private void BindRow(BestiaryRowUI row, BestiaryListItem item) => row.Bind(item,
        detailsPanel == null ? (Action<BestiaryIndexEntry>)null : OpenDetails, AddMonster, ToggleGroup, !adding && (OnMonsterSelected != null || rosterManager != null));
    private void OpenDetails(BestiaryIndexEntry entry)
    {
        var record = segmentLoader.LoadMonsterRecord(entry);
        detailsPanel.Show(entry, record, segmentLoader.LastError, OnMonsterSelected != null || rosterManager != null ? (Action<BestiaryIndexEntry>)AddMonster : null);
    }
    private void AddMonster(BestiaryIndexEntry entry)
    {
        if (adding || !IsOpen || entry == null) return;
        if (OnMonsterSelected == null && rosterManager == null) { ShowMessage("No roster is connected to this browser."); return; }
        int quantity = 1;
        if (quantityInput != null && (!int.TryParse(quantityInput.text, out quantity) || quantity < 1 || quantity > Mathf.Clamp(maximumQuantity, 1, 50)))
        { ShowMessage("Quantity must be between 1 and " + Mathf.Clamp(maximumQuantity, 1, 50) + "."); return; }
        adding = true; int added = 0;
        try
        {
            for (int i = 0; i < quantity; i++)
            {
                var character = segmentLoader.LoadMonsterAsCharacter(entry);
                if (character == null) { ShowMessage("Unable to add " + entry.Name + ". " + segmentLoader.LastError + " Added: " + added + "."); return; }
                character.id = entry.Id + "-" + Guid.NewGuid().ToString("N");
                // Add directly only when no roster-selection subscriber handles the event.
                if (OnMonsterSelected != null) OnMonsterSelected.Invoke(character); else rosterManager.AddMonster(character);
                added++;
            }
            string message = "Added " + added + " × " + entry.Name + " to the roster.";
            if (BestiaryBrowserData.HasMissingStats(entry)) message += " Source stats are incomplete; check HP and AC.";
            else if (!entry.Hp.HasValue) message += " Check this creature's special HP formula before combat.";
            ShowMessage(message);
            if (detailsPanel != null && detailsPanel.IsOpen) detailsPanel.ShowMessage(message);
        }
        catch (Exception error) { ShowMessage("Unable to complete the add operation. Added: " + added + ". " + error.Message); Debug.LogException(error, this); }
        finally { adding = false; if (virtualList != null) virtualList.RefreshBindings(); }
    }
    private void ShowMessage(string value)
    {
        if (statusText != null) { statusText.richText = false; statusText.text = value; }
        if (detailsPanel != null && detailsPanel.IsOpen) detailsPanel.ShowMessage(value);
    }
    private void OnDestroy()
    {
        if (!initialized) return;
        if (index != null) { index.OnLoaded -= OnLoaded; index.OnError -= OnFailed; }
        if (virtualList != null) virtualList.BindRow -= BindRow;
        if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
        if (openButton != null) openButton.onClick.RemoveListener(Show);
        if (retryButton != null) retryButton.onClick.RemoveListener(Retry);
        if (resetFiltersButton != null) resetFiltersButton.onClick.RemoveListener(ResetFilters);
        if (expandAllButton != null) expandAllButton.onClick.RemoveListener(ExpandAll);
        if (collapseAllButton != null) collapseAllButton.onClick.RemoveListener(CollapseAll);
        if (searchInput != null) searchInput.onValueChanged.RemoveListener(OnSearch);
        foreach (var dropdown in Dropdowns()) if (dropdown != null) dropdown.onValueChanged.RemoveListener(OnFilter);
    }
}
