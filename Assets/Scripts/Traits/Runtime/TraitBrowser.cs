using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Traits
{
    public sealed class TraitBrowser : MonoBehaviour
    {
        public TraitCatalog catalog;
        public TraitDetailsPanel detailsPanel;
        public TraitVirtualList list;
        public GameObject panelRoot;
        public Button closeButton, resetButton, retryButton, expandAllButton, collapseAllButton;
        public TMP_InputField searchInput;
        public TMP_Dropdown sourceDropdown, kindDropdown, classDropdown, optionDropdown, levelDropdown;
        public TMP_Text statusText;
        public event Action<TraitIndexEntry> AddRequested;
        public event Action<TraitParent, int?> BulkRequested;
        private Func<TraitIndexEntry, TraitAddState> availability;
        private Func<bool> isBusy;
        private readonly HashSet<string> expanded = new HashSet<string> { "classes", "races", "feats", "options" };
        private readonly Dictionary<string, string> levels = new Dictionary<string, string>();
        private readonly TraitFilter filter = new TraitFilter();
        private List<TraitTreeGroup> groups = new List<TraitTreeGroup>();
        private List<string> sources = new List<string>(), classes = new List<string>(), optionCodes = new List<string>();
        private static readonly string[] kinds = { "", "classFeature", "subclassFeature", "racialTrait", "feat", "optionalfeature" };
        private bool ready;
        private void Awake()
        {
            closeButton.onClick.AddListener(Hide); resetButton.onClick.AddListener(ResetFilters);
            retryButton.onClick.AddListener(Retry); expandAllButton.onClick.AddListener(ExpandAll);
            collapseAllButton.onClick.AddListener(CollapseAll);
            searchInput.onValueChanged.AddListener(SearchChanged);
            sourceDropdown.onValueChanged.AddListener(FiltersChanged); kindDropdown.onValueChanged.AddListener(FiltersChanged);
            classDropdown.onValueChanged.AddListener(FiltersChanged); optionDropdown.onValueChanged.AddListener(FiltersChanged);
            levelDropdown.onValueChanged.AddListener(FiltersChanged);
            panelRoot.SetActive(false);
        }
        private void OnEnable() { catalog.Loaded += Loaded; catalog.LoadFailed += Failed; }
        public void Configure(Func<TraitIndexEntry, TraitAddState> state, Func<bool> busy)
        { availability = state; isBusy = busy; RefreshStates(); }
        public void Show()
        {
            panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
            if (catalog.IsLoaded) { if (!ready) Loaded(); else Rebuild(false); }
            else Retry();
        }
        public void Hide() { if (panelRoot != null) panelRoot.SetActive(false); detailsPanel?.Hide(); }
        private void Retry() { retryButton.gameObject.SetActive(false); ShowMessage("Loading trait index and profiles…"); catalog.LoadIndex(); }
        private void Loaded()
        {
            groups = TraitTree.Build(catalog.Parents, catalog.ById);
            sources = catalog.Entries.Select(t => t.Source).Distinct().OrderBy(t => t).ToList();
            classes = catalog.Entries.SelectMany(t => t.ClassNames).Concat(catalog.Entries.Select(t => t.ClassName))
                .Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().OrderBy(t => t).ToList();
            var types = catalog.Entries.SelectMany(t => t.FeatureTypes).GroupBy(t => t.Code).Select(g => g.First()).OrderBy(t => t.Name).ToList();
            optionCodes = types.Select(t => t.Code).ToList();
            Options(sourceDropdown, new[] { "All sources" }.Concat(sources));
            Options(kindDropdown, new[] { "All kinds", "Class features", "Subclass features", "Racial traits", "Feats", "Optional features" });
            Options(classDropdown, new[] { "All classes" }.Concat(classes));
            Options(optionDropdown, new[] { "All option types" }.Concat(types.Select(t => t.Name)));
            Options(levelDropdown, new[] { "Any level" }.Concat(Enumerable.Range(1, 20).Select(n => "Up to level " + n)));
            ready = true; retryButton.gameObject.SetActive(false); Rebuild(true);
        }
        private static void Options(TMP_Dropdown dropdown, IEnumerable<string> options)
        { dropdown.ClearOptions(); dropdown.AddOptions(options.ToList()); dropdown.SetValueWithoutNotify(0); }
        private void Failed(string error) { ShowMessage(error); retryButton.gameObject.SetActive(true); }
        private void SearchChanged(string value) { if (ready) Rebuild(true); }
        private void FiltersChanged(int ignored) { if (ready) Rebuild(true); }
        private void Rebuild(bool resetScroll)
        {
            if (!ready) return;
            filter.Search = searchInput.text ?? "";
            filter.Source = sourceDropdown.value == 0 ? "" : sources[sourceDropdown.value - 1];
            filter.Kind = kinds[kindDropdown.value];
            filter.ClassName = classDropdown.value == 0 ? "" : classes[classDropdown.value - 1];
            filter.OptionCode = optionDropdown.value == 0 ? "" : optionCodes[optionDropdown.value - 1];
            filter.MaximumLevel = levelDropdown.value == 0 ? (int?)null : levelDropdown.value;
            var rows = TraitTree.Flatten(groups, expanded, filter);
            list.SetRows(rows, BindRow, resetScroll);
            int matches = catalog.Entries.Count(filter.Matches);
            ShowMessage(matches + " matching traits. Profile actions use the full profile and ignore catalogue filters.");
            expandAllButton.interactable = collapseAllButton.interactable = !filter.Active;
        }
        private void BindRow(TraitRowUI ui, TraitTreeRow row)
        {
            string level = row.Group?.Parent != null && levels.TryGetValue(row.Group.Parent.Id, out var saved) ? saved : "1";
            ui.Bind(row, availability, filter.Active ? (Action<TraitTreeGroup>)null : Toggle,
                entry => AddRequested?.Invoke(entry), Details, (parent, limit) => BulkRequested?.Invoke(parent, limit),
                null, null, ShowMessage, isBusy?.Invoke() ?? true, level, (parent, value) => levels[parent.Id] = value);
        }
        private void Toggle(TraitTreeGroup group)
        { if (!expanded.Add(group.Id)) expanded.Remove(group.Id); Rebuild(false); }
        private void ExpandAll() { foreach (var group in AllGroups(groups)) expanded.Add(group.Id); Rebuild(false); }
        private void CollapseAll() { expanded.Clear(); Rebuild(true); }
        private static IEnumerable<TraitTreeGroup> AllGroups(IEnumerable<TraitTreeGroup> roots)
        { foreach (var group in roots) { yield return group; foreach (var child in AllGroups(group.Children)) yield return child; } }
        private void ResetFilters()
        {
            searchInput.SetTextWithoutNotify("");
            foreach (var dropdown in new[] { sourceDropdown, kindDropdown, classDropdown, optionDropdown, levelDropdown }) dropdown.SetValueWithoutNotify(0);
            Rebuild(true);
        }
        private void Details(TraitIndexEntry entry)
        {
            int token = detailsPanel.ShowLoading(entry.Name);
            catalog.LoadTrait(entry, record => detailsPanel.Show(record, token), error => detailsPanel.ShowError(error, token));
        }
        public void RefreshStates() { if (panelRoot != null && panelRoot.activeSelf && ready) list.Refresh(); }
        public void ShowMessage(string message) { statusText.richText = false; statusText.text = message; }
        private void OnDisable()
        { if (catalog != null) { catalog.Loaded -= Loaded; catalog.LoadFailed -= Failed; } Hide(); }
        private void OnDestroy()
        {
            closeButton.onClick.RemoveListener(Hide); resetButton.onClick.RemoveListener(ResetFilters);
            retryButton.onClick.RemoveListener(Retry); expandAllButton.onClick.RemoveListener(ExpandAll);
            collapseAllButton.onClick.RemoveListener(CollapseAll); searchInput.onValueChanged.RemoveListener(SearchChanged);
            sourceDropdown.onValueChanged.RemoveListener(FiltersChanged); kindDropdown.onValueChanged.RemoveListener(FiltersChanged);
            classDropdown.onValueChanged.RemoveListener(FiltersChanged); optionDropdown.onValueChanged.RemoveListener(FiltersChanged);
            levelDropdown.onValueChanged.RemoveListener(FiltersChanged);
        }
    }
}
