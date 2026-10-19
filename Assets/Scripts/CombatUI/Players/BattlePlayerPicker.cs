using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public sealed class BattlePlayerPicker : MonoBehaviour
{
    public BattlePlayerCharacters players;
    public GameObject panelRoot;
    public Button openButton, closeButton, refreshButton, addButton, previousButton, nextButton;
    public TMP_InputField searchInput;
    public TMP_Dropdown classDropdown, raceDropdown;
    public TMP_Text statusText, selectedText, pageText;
    public RectTransform content;
    public ScrollRect scroll;
    public BattlePlayerRow rowTemplate;
    private readonly List<BattlePlayerRow> rows = new List<BattlePlayerRow>();
    private List<CharacterData> saved = new List<CharacterData>(), filtered = new List<CharacterData>();
    private List<string> classes = new List<string>(), races = new List<string>();
    private string selectedId;
    private int page, skipped;
    private bool wired, adding;
    private const int PageSize = 24;
    public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
    private void Awake() => Wire();
    private void Start() => Wire();
    private void Wire()
    {
        if (wired || players == null || searchInput == null || classDropdown == null || raceDropdown == null) return;
        wired = true;
        openButton?.onClick.AddListener(players.ShowPicker); closeButton?.onClick.AddListener(Hide);
        refreshButton?.onClick.AddListener(Refresh); addButton?.onClick.AddListener(Add);
        previousButton?.onClick.AddListener(Previous); nextButton?.onClick.AddListener(Next);
        searchInput.onValueChanged.AddListener(SearchChanged); classDropdown.onValueChanged.AddListener(FilterChanged); raceDropdown.onValueChanged.AddListener(FilterChanged);
        if (players.roster != null) players.roster.OnRosterChanged += RosterChanged;
    }
    public void Show()
    {
        Wire(); if (!wired || !players.CanChooseCharacter) return;
        players.tokenManager?.mapManager?.EnterSelectMode();
        panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling(); Refresh();
    }
    public void Hide()
    {
        if (classDropdown != null && classDropdown.IsExpanded) classDropdown.Hide();
        if (raceDropdown != null && raceDropdown.IsExpanded) raceDropdown.Hide();
        panelRoot?.SetActive(false);
    }
    private void Update()
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
#if ENABLE_INPUT_SYSTEM
        if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) Hide();
#endif
    }
    public void Refresh()
    {
        try
        {
            saved = players.Store.List(out skipped);
            classes = saved.Select(c => c.characterClass ?? "").Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
            races = saved.Select(c => c.race ?? "").Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s => s).ToList();
            Fill(classDropdown, "All classes", classes); Fill(raceDropdown, "All races", races); Filter();
        }
        catch (Exception error) { saved.Clear(); filtered.Clear(); Render(); Message("Unable to list characters: " + error.Message); }
    }
    private static void Fill(TMP_Dropdown dropdown, string all, List<string> values)
    { dropdown.ClearOptions(); dropdown.AddOptions(new[] { all }.Concat(values).ToList()); dropdown.SetValueWithoutNotify(0); }
    private static bool Matches(string value, string query) => (value ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    private void SearchChanged(string value) => Filter();
    private void FilterChanged(int value) => Filter();
    private void Filter()
    {
        string query = searchInput.text.Trim();
        filtered = saved.Where(c => (query.Length == 0 || Matches(c.characterName, query) || Matches(c.characterClass, query) || Matches(c.race, query)) &&
            (classDropdown.value == 0 || classDropdown.value <= classes.Count && string.Equals(c.characterClass, classes[classDropdown.value - 1], StringComparison.OrdinalIgnoreCase)) &&
            (raceDropdown.value == 0 || raceDropdown.value <= races.Count && string.Equals(c.race, races[raceDropdown.value - 1], StringComparison.OrdinalIgnoreCase))).ToList();
        page = 0; if (!filtered.Any(c => c.id == selectedId)) selectedId = null; Render();
    }
    private void Select(string id) { selectedId = id; Render(); }
    private void RosterChanged() { if (IsOpen) Render(); }
    private void Previous() { if (page > 0) { page--; Render(); } }
    private void Next() { if ((page + 1) * PageSize < filtered.Count) { page++; Render(); } }
    private void Render()
    {
        int start = page * PageSize, count = Math.Min(PageSize, Math.Max(0, filtered.Count - start));
        while (rows.Count < count) rows.Add(Instantiate(rowTemplate, content));
        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].gameObject.SetActive(i < count);
            if (i < count) { var c = filtered[start + i]; rows[i].Bind(c, players.roster.IsInRoster(c.id), c.id == selectedId, Select); }
        }
        var selected = saved.Find(c => c.id == selectedId);
        addButton.interactable = !adding && players.SharedCharactersReady && selected != null && !players.roster.IsInRoster(selected.id);
        selectedText.richText = false;
        selectedText.text = selected == null ? "Choose a saved character." : selected.characterName + " • HP " + selected.currentHP + "/" + selected.hp + " • AC " + selected.ac + " • Speed " + selected.speed + " ft.";
        pageText.text = (page + 1) + " / " + Math.Max(1, (filtered.Count + PageSize - 1) / PageSize);
        previousButton.interactable = page > 0; nextButton.interactable = start + count < filtered.Count;
        Message(!players.SharedCharactersReady ? "Waiting for the shared character list…" : saved.Count == 0 ? "No saved characters. Save one in Character Creator first." : filtered.Count + " matching character(s)." + (skipped > 0 ? " " + skipped + " invalid/unavailable save(s) skipped." : ""));
        if (scroll != null) scroll.verticalNormalizedPosition = 1;
    }
    private async void Add()
    {
        if (adding || selectedId == null) return;
        adding = true; addButton.interactable = false; Message("Sharing character…");
        try
        {
            string id = selectedId;
            string message = await players.AddAsync(id);
            if (this != null) { if (statusText != null) Message(message); Hide(); }
        }
        catch (Exception error) { if (this != null) Message(error.Message); }
        finally { adding = false; if (this != null && addButton != null) addButton.interactable = selectedId != null && players.SharedCharactersReady && !players.roster.IsInRoster(selectedId); }
    }
    private void Message(string text) { if (statusText != null) { statusText.richText = false; statusText.text = text; } }
    private void OnDestroy()
    {
        if (!wired) return;
        openButton?.onClick.RemoveListener(players.ShowPicker); closeButton?.onClick.RemoveListener(Hide);
        refreshButton?.onClick.RemoveListener(Refresh); addButton?.onClick.RemoveListener(Add);
        previousButton?.onClick.RemoveListener(Previous); nextButton?.onClick.RemoveListener(Next);
        searchInput.onValueChanged.RemoveListener(SearchChanged); classDropdown.onValueChanged.RemoveListener(FilterChanged); raceDropdown.onValueChanged.RemoveListener(FilterChanged);
        if (players.roster != null) players.roster.OnRosterChanged -= RosterChanged;
    }
}
