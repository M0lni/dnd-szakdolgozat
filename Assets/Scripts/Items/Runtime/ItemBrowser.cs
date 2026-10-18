using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class ItemBrowser : MonoBehaviour
    {
        public ItemCatalog catalog;
        public ItemVirtualScrollList virtualList;
        public ItemDetailsPanel detailsPanel;
        public GameObject panelRoot;
        public Button openButton;
        public Button closeButton;
        public Button retryButton;
        public Button resetFiltersButton;
        public TMP_InputField searchInput;
        public TMP_Dropdown sourceDropdown;
        public TMP_Dropdown rarityDropdown;
        public TMP_Dropdown typeDropdown;
        public TMP_Dropdown sortDropdown;
        public TMP_Text statusText;

        private readonly List<string> sources = new List<string> { "" };
        private readonly List<string> rarities = new List<string> { "" };
        private readonly List<string> types = new List<string> { "" };
        private bool filtersReady;
        private int detailVersion;
        private bool addEnabled;
        public event Action<ItemIndexEntry> AddRequested;

        private static readonly ItemSortField[] SortFields =
            { ItemSortField.Name, ItemSortField.Source, ItemSortField.Rarity, ItemSortField.Type };

        private void Awake()
        {
            if (catalog == null || virtualList == null || detailsPanel == null || panelRoot == null)
            {
                Debug.LogError("[ItemBrowser] Missing catalog, virtualList, detailsPanel or panelRoot.", this);
                enabled = false;
                return;
            }
            if (openButton != null) openButton.onClick.AddListener(Show);
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (retryButton != null) retryButton.onClick.AddListener(Retry);
            if (resetFiltersButton != null) resetFiltersButton.onClick.AddListener(ResetFilters);
            if (searchInput != null) searchInput.onValueChanged.AddListener(OnSearch);
            if (sourceDropdown != null) sourceDropdown.onValueChanged.AddListener(OnFilter);
            if (rarityDropdown != null) rarityDropdown.onValueChanged.AddListener(OnFilter);
            if (typeDropdown != null) typeDropdown.onValueChanged.AddListener(OnFilter);
            if (sortDropdown != null)
            {
                sortDropdown.ClearOptions();
                sortDropdown.AddOptions(new List<string>
                    { "Name ↑", "Name ↓", "Source ↑", "Source ↓", "Rarity ↑", "Rarity ↓", "Type ↑", "Type ↓" });
                sortDropdown.SetValueWithoutNotify(0);
                sortDropdown.onValueChanged.AddListener(OnFilter);
            }
            Hide();
        }

        private void OnEnable()
        {
            if (catalog == null || virtualList == null) return;
            catalog.Loaded += OnLoaded;
            catalog.LoadFailed += OnLoadFailed;
            virtualList.ItemUpdated += BindRow;
        }

        private void OnDisable()
        {
            detailVersion++;
            if (catalog != null) { catalog.Loaded -= OnLoaded; catalog.LoadFailed -= OnLoadFailed; }
            if (virtualList != null) virtualList.ItemUpdated -= BindRow;
            if (detailsPanel != null) detailsPanel.Hide();
        }

        public void Show()
        {
            if (!enabled || panelRoot == null) return;
            panelRoot.SetActive(true);
            panelRoot.transform.SetAsLastSibling();
            if (catalog.IsLoaded) { PrepareFilters(); RefreshList(); }
            else Retry();
        }

        public void Hide()
        {
            detailVersion++;
            if (detailsPanel != null) detailsPanel.Hide();
            if (virtualList != null) virtualList.Clear();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void Retry()
        {
            if (catalog.IsLoaded) { PrepareFilters(); RefreshList(); return; }
            SetStatus("Loading items…");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            catalog.LoadIndex();
        }

        private void OnLoaded()
        {
            PrepareFilters();
            RefreshList();
        }

        private void OnLoadFailed(string error)
        {
            if (panelRoot == null || !panelRoot.activeSelf) return;
            SetStatus("Unable to load items. Check the data files and try again.");
            if (retryButton != null) retryButton.gameObject.SetActive(true);
        }

        private void PrepareFilters()
        {
            if (filtersReady) return;
            sources.AddRange(catalog.Entries.Select(e => e.Source).Distinct().OrderBy(v => v, StringComparer.OrdinalIgnoreCase));
            rarities.AddRange(catalog.Entries.Select(e => e.Rarity).Distinct().OrderBy(ItemCatalogData.RarityRank).ThenBy(v => v, StringComparer.OrdinalIgnoreCase));
            types.AddRange(catalog.Entries.Select(e => e.Type).Distinct().OrderBy(v => v, StringComparer.OrdinalIgnoreCase));
            FillDropdown(sourceDropdown, sources, "All sources", value => value);
            FillDropdown(rarityDropdown, rarities, "All rarities", ItemCatalogData.RarityLabel);
            FillDropdown(typeDropdown, types, "All types", value => value);
            filtersReady = true;
        }

        private static void FillDropdown(TMP_Dropdown dropdown, List<string> values, string all, Func<string, string> label)
        {
            if (dropdown == null) return;
            dropdown.ClearOptions();
            dropdown.AddOptions(values.Select(value => value.Length == 0 ? all : label(value)).ToList());
            dropdown.SetValueWithoutNotify(0);
            dropdown.RefreshShownValue();
        }

        private void OnSearch(string _) => RefreshList();
        private void OnFilter(int _) => RefreshList();

        public void ResetFilters()
        {
            if (searchInput != null) searchInput.SetTextWithoutNotify("");
            if (sourceDropdown != null) sourceDropdown.SetValueWithoutNotify(0);
            if (rarityDropdown != null) rarityDropdown.SetValueWithoutNotify(0);
            if (typeDropdown != null) typeDropdown.SetValueWithoutNotify(0);
            if (sortDropdown != null) sortDropdown.SetValueWithoutNotify(0);
            RefreshList();
        }

        private void RefreshList()
        {
            if (catalog == null || !catalog.IsLoaded || panelRoot == null || !panelRoot.activeSelf) return;
            int sort = sortDropdown == null ? 0 : Mathf.Clamp(sortDropdown.value, 0, 7);
            var result = ItemCatalogData.Query(catalog.Entries, searchInput == null ? "" : searchInput.text,
                Selected(sourceDropdown, sources), Selected(rarityDropdown, rarities), Selected(typeDropdown, types),
                SortFields[sort / 2], sort % 2 == 0);
            virtualList.SetData(result);
            SetStatus(result.Count == 0 ? "No items found. Try a different search or reset the filters." :
                result.Count + " / " + catalog.Entries.Count + " items");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
        }

        private static string Selected(TMP_Dropdown dropdown, List<string> values)
        {
            return dropdown != null && dropdown.value >= 0 && dropdown.value < values.Count ? values[dropdown.value] : "";
        }

        private void SetStatus(string status) { if (statusText != null) { statusText.richText = false; statusText.text = status; } }

        private void BindRow(int _, ItemRowUI row, ItemIndexEntry entry)
        {
            row.Bind(entry, OpenDetails, RequestAdd, addEnabled && AddRequested != null);
        }

        private void OpenDetails(ItemIndexEntry entry)
        {
            int version = ++detailVersion;
            detailsPanel.ShowLoading(entry);
            catalog.LoadItem(entry,
                record => { if (CanShowDetails(version)) detailsPanel.Show(entry, record); },
                error => { if (CanShowDetails(version)) detailsPanel.ShowError(error); });
        }

        private bool CanShowDetails(int version) => this != null && isActiveAndEnabled && version == detailVersion &&
            panelRoot != null && panelRoot.activeSelf && detailsPanel != null && detailsPanel.IsOpen;

        // A future scene adapter subscribes first, then explicitly enables the button.
        // No inventory data is changed by this browser.
        public void SetAddEnabled(bool value)
        {
            addEnabled = value;
            if (virtualList != null) virtualList.RefreshBindings();
        }

        // Feedback for the scene's inventory adapter; the next search restores the result count.
        public void ShowMessage(string message) => SetStatus(message);

        private void RequestAdd(ItemIndexEntry entry) { if (addEnabled) AddRequested?.Invoke(entry); }

        private void OnDestroy()
        {
            if (openButton != null) openButton.onClick.RemoveListener(Show);
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (retryButton != null) retryButton.onClick.RemoveListener(Retry);
            if (resetFiltersButton != null) resetFiltersButton.onClick.RemoveListener(ResetFilters);
            if (searchInput != null) searchInput.onValueChanged.RemoveListener(OnSearch);
            if (sourceDropdown != null) sourceDropdown.onValueChanged.RemoveListener(OnFilter);
            if (rarityDropdown != null) rarityDropdown.onValueChanged.RemoveListener(OnFilter);
            if (typeDropdown != null) typeDropdown.onValueChanged.RemoveListener(OnFilter);
            if (sortDropdown != null) sortDropdown.onValueChanged.RemoveListener(OnFilter);
        }
    }
}
