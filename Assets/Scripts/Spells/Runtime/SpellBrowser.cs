using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellBrowser : MonoBehaviour
    {
        public SpellCatalog catalog;
        public SpellVirtualScrollList virtualList;
        public SpellDetailsPanel detailsPanel;
        public GameObject panelRoot;
        public Button closeButton;
        public Button retryButton;
        public Button resetFiltersButton;
        public TMP_InputField searchInput;
        public TMP_Dropdown sourceDropdown;
        public TMP_Dropdown levelDropdown;
        public TMP_Dropdown schoolDropdown;
        public TMP_Dropdown classDropdown;
        public TMP_Dropdown ritualDropdown;
        public TMP_Dropdown concentrationDropdown;
        public TMP_Dropdown sortDropdown;
        public TMP_Text statusText;
        public event Action<SpellIndexEntry> AddRequested;

        private readonly List<string> sources = new List<string> { "" };
        private readonly List<string> schools = new List<string> { "" };
        private readonly List<string> classes = new List<string> { "" };
        private bool filtersReady;
        private Func<SpellIndexEntry, SpellAddState> availability;
        private static readonly SpellSortField[] Sorts = { SpellSortField.Name, SpellSortField.Level, SpellSortField.School, SpellSortField.Source };

        private void Awake()
        {
            if (catalog == null || virtualList == null || detailsPanel == null || panelRoot == null)
            { Debug.LogError("[SpellBrowser] Missing catalogue, details or list references.", this); enabled = false; return; }
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (retryButton != null) retryButton.onClick.AddListener(Retry);
            if (resetFiltersButton != null) resetFiltersButton.onClick.AddListener(ResetFilters);
            if (searchInput != null) searchInput.onValueChanged.AddListener(OnSearch);
            foreach (var dropdown in Dropdowns()) if (dropdown != null) dropdown.onValueChanged.AddListener(OnFilter);
            Fill(levelDropdown, new List<string> { "All levels", "Cantrips", "Level 1", "Level 2", "Level 3", "Level 4", "Level 5", "Level 6", "Level 7", "Level 8", "Level 9" });
            Fill(ritualDropdown, new List<string> { "Any ritual status", "Ritual only", "Non-ritual only" });
            Fill(concentrationDropdown, new List<string> { "Any concentration", "Concentration only", "No concentration" });
            Fill(sortDropdown, new List<string> { "Name ↑", "Name ↓", "Level ↑", "Level ↓", "School ↑", "School ↓", "Source ↑", "Source ↓" });
            Hide();
        }

        private IEnumerable<TMP_Dropdown> Dropdowns() => new[] { sourceDropdown, levelDropdown, schoolDropdown, classDropdown, ritualDropdown, concentrationDropdown, sortDropdown };
        private void OnEnable()
        {
            if (catalog == null || virtualList == null) return;
            catalog.Loaded += OnLoaded; catalog.LoadFailed += OnFailed;
            virtualList.SpellUpdated += BindRow;
        }
        private void OnDisable()
        {
            if (catalog != null) { catalog.Loaded -= OnLoaded; catalog.LoadFailed -= OnFailed; }
            if (virtualList != null) virtualList.SpellUpdated -= BindRow;
            Hide();
        }

        public void Show()
        {
            if (!enabled || panelRoot == null) return;
            panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
            if (catalog.IsLoaded) OnLoaded(); else Retry();
        }
        public void Hide()
        {
            if (detailsPanel != null) detailsPanel.Hide();
            if (virtualList != null) virtualList.Clear();
            if (panelRoot != null) panelRoot.SetActive(false);
        }
        public void SetAvailability(Func<SpellIndexEntry, SpellAddState> value)
        { availability = value; RefreshAddStates(); }
        public void RefreshAddStates() { if (virtualList != null) virtualList.RefreshBindings(); }
        public void ShowMessage(string value)
        { if (statusText != null) { statusText.richText = false; statusText.text = value; } }

        private void Retry()
        {
            if (catalog.IsLoaded) { OnLoaded(); return; }
            ShowMessage("Loading spells…");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
            catalog.LoadIndex();
        }
        private void OnFailed(string error)
        {
            if (panelRoot == null || !panelRoot.activeSelf) return;
            ShowMessage("Unable to load spells. Check Data/Spells/Jsons/index.json and try again.");
            if (retryButton != null) retryButton.gameObject.SetActive(true);
        }
        private void OnLoaded()
        {
            if (!filtersReady)
            {
                sources.AddRange(catalog.Entries.Select(x => x.Source).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                schools.AddRange(catalog.Entries.Select(x => x.School).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                classes.AddRange(catalog.Entries.SelectMany(x => x.Classes).Distinct().OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
                Fill(sourceDropdown, sources.Select(x => x == "" ? "All sources" : x).ToList());
                Fill(schoolDropdown, schools.Select(x => x == "" ? "All schools" : x).ToList());
                Fill(classDropdown, classes.Select(x => x == "" ? "All classes" : x).ToList());
                filtersReady = true;
            }
            RefreshList();
        }
        private static void Fill(TMP_Dropdown dropdown, List<string> values)
        {
            if (dropdown == null) return;
            dropdown.ClearOptions(); dropdown.AddOptions(values); dropdown.SetValueWithoutNotify(0); dropdown.RefreshShownValue();
        }
        private void OnSearch(string _) => RefreshList();
        private void OnFilter(int _) => RefreshList();
        public void ResetFilters()
        {
            if (searchInput != null) searchInput.SetTextWithoutNotify("");
            foreach (var dropdown in Dropdowns()) if (dropdown != null) { dropdown.SetValueWithoutNotify(0); dropdown.RefreshShownValue(); }
            RefreshList();
        }
        private void RefreshList()
        {
            if (!catalog.IsLoaded || panelRoot == null || !panelRoot.activeSelf) return;
            int sort = sortDropdown == null ? 0 : Mathf.Clamp(sortDropdown.value, 0, 7);
            var result = SpellCatalogData.Query(catalog.Entries, searchInput == null ? "" : searchInput.text,
                Selected(sourceDropdown, sources), levelDropdown == null ? -1 : levelDropdown.value - 1,
                Selected(schoolDropdown, schools), Selected(classDropdown, classes), Filter(ritualDropdown),
                Filter(concentrationDropdown), Sorts[sort / 2], sort % 2 == 0);
            virtualList.SetData(result);
            ShowMessage(result.Count == 0 ? "No spells found. Try another search or reset the filters." : result.Count + " / " + catalog.Entries.Count + " spells");
            if (retryButton != null) retryButton.gameObject.SetActive(false);
        }
        private static SpellFlagFilter Filter(TMP_Dropdown dropdown) => dropdown == null ? SpellFlagFilter.Any : (SpellFlagFilter)Mathf.Clamp(dropdown.value, 0, 2);
        private static string Selected(TMP_Dropdown dropdown, List<string> values) => dropdown != null && dropdown.value >= 0 && dropdown.value < values.Count ? values[dropdown.value] : "";
        private void BindRow(int _, SpellRowUI row, SpellIndexEntry entry) => row.Bind(entry, OpenDetails, RequestAdd,
            availability == null ? SpellAddState.Unavailable : availability(entry));
        private void RequestAdd(SpellIndexEntry entry)
        {
            if (availability != null && availability(entry) == SpellAddState.Available) AddRequested?.Invoke(entry);
        }
        private void OpenDetails(SpellIndexEntry entry)
        {
            int token = detailsPanel.ShowLoading(entry.Name);
            catalog.LoadSpell(entry, record => { if (this != null && isActiveAndEnabled) detailsPanel.Show(record, token); },
                error => { if (this != null && isActiveAndEnabled) detailsPanel.ShowError(error, token); });
        }
        private void OnDestroy()
        {
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (retryButton != null) retryButton.onClick.RemoveListener(Retry);
            if (resetFiltersButton != null) resetFiltersButton.onClick.RemoveListener(ResetFilters);
            if (searchInput != null) searchInput.onValueChanged.RemoveListener(OnSearch);
            foreach (var dropdown in Dropdowns()) if (dropdown != null) dropdown.onValueChanged.RemoveListener(OnFilter);
        }
    }
}
