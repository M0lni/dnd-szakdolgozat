using System;
using System.Collections.Generic;
using System.Linq;
using DnD.Spells;
using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DnD.CombatUI.Reference
{
    // A read-only battle reference. No character, roster, edit session or Add callback is used.
    public sealed class BattleSpellBrowser : MonoBehaviour
    {
        public SpellCatalog catalog;
        public GameObject panelRoot, detailsRoot;
        public BattleSpellList list;
        public StatBlockView details;
        public TMP_InputField searchInput;
        public TMP_Dropdown sourceDropdown, levelDropdown, schoolDropdown, classDropdown, ritualDropdown, concentrationDropdown, sortDropdown, groupDropdown;
        public TMP_Text statusText;
        public Button closeButton, detailsCloseButton, retryButton, resetButton, expandButton, collapseButton;
        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        private bool wired, choicesReady;
        private int requestVersion;
        private readonly List<string> sources = new List<string>{""}, schools = new List<string>{""}, classes = new List<string>{""};
        private readonly HashSet<string> collapsed = new HashSet<string>(StringComparer.Ordinal);
        private List<SpellIndexEntry> matches = new List<SpellIndexEntry>();
        private readonly SpellSortField[] sorts = { SpellSortField.Name, SpellSortField.Level, SpellSortField.School, SpellSortField.Source };
        private IEnumerable<TMP_Dropdown> Dropdowns() => new[]{sourceDropdown,levelDropdown,schoolDropdown,classDropdown,ritualDropdown,concentrationDropdown,sortDropdown,groupDropdown};
        private void Awake() { Initialize(); if (!IsOpen) HideDetails(); }
        private void OnEnable() => Initialize();
        private bool Initialize()
        {
            if (wired) return true;
            if (catalog == null || list == null || panelRoot == null || detailsRoot == null || details == null)
            { Debug.LogError("[BattleSpellBrowser] Required spell reference references are missing.", this); return false; }
            wired = true;
            catalog.Loaded += OnLoaded; catalog.LoadFailed += OnFailed; list.BindRow += BindRow;
            closeButton?.onClick.AddListener(Hide); detailsCloseButton?.onClick.AddListener(HideDetails);
            retryButton?.onClick.AddListener(Retry); resetButton?.onClick.AddListener(ResetFilters);
            expandButton?.onClick.AddListener(Expand); collapseButton?.onClick.AddListener(Collapse);
            searchInput?.onValueChanged.AddListener(OnSearch);
            foreach (var dropdown in Dropdowns()) dropdown?.onValueChanged.AddListener(OnFilter);
            Fill(levelDropdown, new[]{"All levels","Cantrips","Level 1","Level 2","Level 3","Level 4","Level 5","Level 6","Level 7","Level 8","Level 9"});
            Fill(ritualDropdown, new[]{"Any ritual status","Ritual only","Non-ritual only"});
            Fill(concentrationDropdown, new[]{"Any concentration","Concentration only","No concentration"});
            Fill(sortDropdown,new[]{"Name ↑","Name ↓","Level ↑","Level ↓","School ↑","School ↓","Source ↑","Source ↓"});
            Fill(groupDropdown,new[]{"No grouping","Group by level","Group by school","Group by source"});
            groupDropdown?.SetValueWithoutNotify(1); groupDropdown?.RefreshShownValue();
            return true;
        }
        public void Show()
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (!Initialize() || !isActiveAndEnabled) return;
            panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
            if (catalog.IsLoaded) OnLoaded(); else Retry();
        }
        public void Hide()
        {
            HideDetails(); list?.Clear();
            foreach (var dropdown in Dropdowns()) if (dropdown != null && dropdown.IsExpanded) dropdown.Hide();
            panelRoot?.SetActive(false);
        }
        public void HideDetails() { requestVersion++; details?.Clear(); detailsRoot?.SetActive(false); }
        private void Retry()
        {
            if (!IsOpen) return;
            if (catalog.IsLoaded) { OnLoaded(); return; }
            Status("Loading spells…"); retryButton?.gameObject.SetActive(false); catalog.LoadIndex();
        }
        private void OnFailed(string error)
        { if (IsOpen) { Status("Unable to load spells. " + error); retryButton?.gameObject.SetActive(true); } }
        private IEnumerable<SpellIndexEntry> Entries => catalog.Entries.Where(BattleSpellData.Supports);
        private void OnLoaded()
        {
            if (!choicesReady)
            {
                sources.AddRange(Entries.Select(e=>e.Source).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
                schools.AddRange(Entries.Select(e=>e.School).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
                classes.AddRange(Entries.SelectMany(e=>e.Classes).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
                Fill(sourceDropdown,sources.Select(x=>x==""?"All sources":x)); Fill(schoolDropdown,schools.Select(x=>x==""?"All schools":x)); Fill(classDropdown,classes.Select(x=>x==""?"All classes":x)); choicesReady=true;
            }
            Refresh();
        }
        private void OnSearch(string _) => Refresh();
        private void OnFilter(int _) => Refresh();
        private void Refresh()
        {
            if (!IsOpen || !catalog.IsLoaded) return;
            int sort=sortDropdown==null?0:Mathf.Clamp(sortDropdown.value,0,7);
            matches=SpellCatalogData.Query(Entries,searchInput?.text??"",Selected(sourceDropdown,sources),levelDropdown==null?-1:levelDropdown.value-1,
                Selected(schoolDropdown,schools),Selected(classDropdown,classes),Flag(ritualDropdown),Flag(concentrationDropdown),sorts[sort/2],sort%2==0);
            Rows(true);
            Status(matches.Count==0?"No spells found. Change the search or reset filters.":matches.Count+" / "+Entries.Count()+" spells  •  2014 rules reference");
            retryButton?.gameObject.SetActive(false);
        }
        private SpellReferenceGrouping Grouping => (SpellReferenceGrouping)(groupDropdown==null?0:Mathf.Clamp(groupDropdown.value,0,3));
        private void Rows(bool reset)
        {
            list.SetData(BattleSpellData.Rows(matches,Grouping,collapsed),reset);
            if (expandButton!=null) expandButton.interactable=Grouping!=SpellReferenceGrouping.None;
            if (collapseButton!=null) collapseButton.interactable=Grouping!=SpellReferenceGrouping.None;
        }
        private void Toggle(string key) { if (!collapsed.Add(key)) collapsed.Remove(key); Rows(false); }
        private void Expand() { collapsed.Clear(); if (catalog.IsLoaded) Rows(false); }
        private void Collapse()
        {
            foreach(var row in BattleSpellData.Rows(matches,Grouping,null)) if(row.IsHeader) collapsed.Add(row.GroupKey);
            if(catalog.IsLoaded) Rows(false);
        }
        public void ResetFilters()
        {
            searchInput?.SetTextWithoutNotify(""); collapsed.Clear();
            foreach(var dropdown in Dropdowns()) { dropdown?.SetValueWithoutNotify(dropdown==groupDropdown?1:0); dropdown?.RefreshShownValue(); }
            Refresh();
        }
        private void BindRow(BattleSpellRow row, SpellReferenceItem item) => row.Bind(item,OpenDetails,Toggle);
        public void OpenDetails(SpellIndexEntry entry)
        {
            if (!IsOpen || !BattleSpellData.Supports(entry)) return;
            int version=++requestVersion; detailsRoot.SetActive(true); detailsRoot.transform.SetAsLastSibling();
            var loading=new DetailDocument{Name=entry.Name,Subtitle="Loading spell details…"}; details.Render(loading);
            catalog.LoadSpell(entry,record=> { if (Accepts(version)) details.Render(BattleSpellData.Document(record)); },
                error=> { if (Accepts(version)) { var doc=new DetailDocument{Name=entry.Name,Subtitle="Unable to load spell details."}; doc.Section("Load error").Add("",error); details.Render(doc); } });
        }
        private bool Accepts(int version) => this!=null && isActiveAndEnabled && IsOpen && detailsRoot!=null && detailsRoot.activeSelf && version==requestVersion;
        private static void Fill(TMP_Dropdown field,IEnumerable<string> values)
        { if(field==null)return;field.ClearOptions();field.AddOptions(values.ToList());field.SetValueWithoutNotify(0);field.RefreshShownValue(); }
        private static string Selected(TMP_Dropdown field,List<string> values)=>field!=null&&field.value>=0&&field.value<values.Count?values[field.value]:"";
        private static SpellFlagFilter Flag(TMP_Dropdown field)=>(SpellFlagFilter)(field==null?0:Mathf.Clamp(field.value,0,2));
        private void Status(string value) { if(statusText!=null){statusText.richText=false;statusText.text=value;} }
        private void Update()
        {
            if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
            if (!IsOpen) return;
            bool escape=false;
#if ENABLE_INPUT_SYSTEM
            escape=Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            escape=Input.GetKeyDown(KeyCode.Escape);
#endif
            if(escape) { if(detailsRoot!=null&&detailsRoot.activeSelf)HideDetails();else Hide(); }
        }
        private void OnDisable() => Hide();
        private void OnDestroy()
        {
            if(!wired)return;
            if(catalog!=null){catalog.Loaded-=OnLoaded;catalog.LoadFailed-=OnFailed;} if(list!=null)list.BindRow-=BindRow;
            closeButton?.onClick.RemoveListener(Hide); detailsCloseButton?.onClick.RemoveListener(HideDetails);retryButton?.onClick.RemoveListener(Retry);resetButton?.onClick.RemoveListener(ResetFilters);
            expandButton?.onClick.RemoveListener(Expand);collapseButton?.onClick.RemoveListener(Collapse);searchInput?.onValueChanged.RemoveListener(OnSearch);
            foreach(var dropdown in Dropdowns())dropdown?.onValueChanged.RemoveListener(OnFilter);
        }
    }
}
