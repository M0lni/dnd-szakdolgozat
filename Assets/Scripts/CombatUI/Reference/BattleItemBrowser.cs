using System;
using System.Collections.Generic;
using System.Linq;
using DnD.Items;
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
    public sealed class BattleItemBrowser : MonoBehaviour
    {
        public ItemCatalog catalog;
        public GameObject panelRoot, detailsRoot;
        public BattleItemList list;
        public StatBlockView details;
        public BattleItemGallery gallery;
        public TMP_InputField searchInput;
        public TMP_Dropdown sourceDropdown, rarityDropdown, typeDropdown, sortDropdown, groupDropdown;
        public TMP_Text statusText;
        public Button closeButton, detailsCloseButton, retryButton, resetButton, expandButton, collapseButton;
        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        private bool wired, choicesReady;
        private int requestVersion;
        private readonly List<string> sources = new List<string>{""}, rarities = new List<string>{""}, types = new List<string>{""};
        private readonly HashSet<string> collapsed = new HashSet<string>(StringComparer.Ordinal);
        private List<ItemIndexEntry> matches = new List<ItemIndexEntry>();
        private readonly ItemSortField[] sorts = { ItemSortField.Name, ItemSortField.Source, ItemSortField.Rarity, ItemSortField.Type };
        private IEnumerable<TMP_Dropdown> Dropdowns() => new[]{sourceDropdown,rarityDropdown,typeDropdown,sortDropdown,groupDropdown};
        private void Awake() { Initialize(); if (!IsOpen) HideDetails(); }
        private void OnEnable() => Initialize();
        private bool Initialize()
        {
            if (wired) return true;
            if (catalog == null || list == null || panelRoot == null || detailsRoot == null || details == null)
            { Debug.LogError("[BattleItemBrowser] Required item reference references are missing.", this); return false; }
            wired = true;
            catalog.Loaded += OnLoaded; catalog.LoadFailed += OnFailed; list.BindRow += BindRow;
            closeButton?.onClick.AddListener(Hide); detailsCloseButton?.onClick.AddListener(HideDetails);
            retryButton?.onClick.AddListener(Retry); resetButton?.onClick.AddListener(ResetFilters);
            expandButton?.onClick.AddListener(Expand); collapseButton?.onClick.AddListener(Collapse);
            searchInput?.onValueChanged.AddListener(OnSearch);
            foreach (var dropdown in Dropdowns()) dropdown?.onValueChanged.AddListener(OnFilter);
            Fill(sortDropdown,new[]{"Name ↑","Name ↓","Source ↑","Source ↓","Rarity ↑","Rarity ↓","Type ↑","Type ↓"});
            Fill(groupDropdown,new[]{"No grouping","Group by type","Group by rarity","Group by source"});
            groupDropdown?.SetValueWithoutNotify(1); groupDropdown?.RefreshShownValue();
            return true;
        }
        public void Show()
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (!Initialize() || !isActiveAndEnabled) return;
            transform.SetAsLastSibling(); panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling();
            if (catalog.IsLoaded) OnLoaded(); else Retry();
        }
        public void Hide()
        {
            HideDetails(); list?.Clear();
            foreach (var dropdown in Dropdowns()) if (dropdown != null && dropdown.IsExpanded) dropdown.Hide();
            panelRoot?.SetActive(false);
        }
        public void HideDetails() { requestVersion++; gallery?.Hide(); details?.Clear(); detailsRoot?.SetActive(false); }
        private void Retry()
        {
            if (!IsOpen) return;
            if (catalog.IsLoaded) { OnLoaded(); return; }
            Status("Loading items…"); retryButton?.gameObject.SetActive(false); catalog.LoadIndex();
        }
        private void OnFailed(string error)
        { if (IsOpen) { Status("Unable to load items. " + error); retryButton?.gameObject.SetActive(true); } }
        private IEnumerable<ItemIndexEntry> Entries => catalog.Entries.Where(BattleItemData.Supports);
        private void OnLoaded()
        {
            if (!choicesReady)
            {
                sources.AddRange(Entries.Select(e=>e.Source).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
                rarities.AddRange(Entries.Select(e=>e.Rarity).Distinct().OrderBy(ItemCatalogData.RarityRank).ThenBy(x=>x,StringComparer.OrdinalIgnoreCase));
                types.AddRange(Entries.Select(e=>e.Type).Distinct().OrderBy(x=>x,StringComparer.OrdinalIgnoreCase));
                Fill(sourceDropdown,sources.Select(x=>x==""?"All sources":x)); Fill(rarityDropdown,rarities.Select(x=>x==""?"All rarities":ItemCatalogData.RarityLabel(x))); Fill(typeDropdown,types.Select(x=>x==""?"All types":x)); choicesReady=true;
            }
            Refresh();
        }
        private void OnSearch(string _) => Refresh();
        private void OnFilter(int _) => Refresh();
        private void Refresh()
        {
            if (!IsOpen || !catalog.IsLoaded) return;
            int sort=sortDropdown==null?0:Mathf.Clamp(sortDropdown.value,0,7);
            matches=ItemCatalogData.Query(Entries,searchInput?.text??"",Selected(sourceDropdown,sources),Selected(rarityDropdown,rarities),Selected(typeDropdown,types),sorts[sort/2],sort%2==0);
            Rows(true);
            Status(matches.Count==0?"No items found. Change the search or reset filters.":matches.Count+" / "+Entries.Count()+" items  •  2014 rules reference");
            retryButton?.gameObject.SetActive(false);
        }
        private ItemReferenceGrouping Grouping => (ItemReferenceGrouping)(groupDropdown==null?0:Mathf.Clamp(groupDropdown.value,0,3));
        private void Rows(bool reset)
        {
            list.SetData(BattleItemData.Rows(matches,Grouping,collapsed),reset);
            if (expandButton!=null) expandButton.interactable=Grouping!=ItemReferenceGrouping.None;
            if (collapseButton!=null) collapseButton.interactable=Grouping!=ItemReferenceGrouping.None;
        }
        private void Toggle(string key) { if (!collapsed.Add(key)) collapsed.Remove(key); Rows(false); }
        private void Expand() { collapsed.Clear(); if (catalog.IsLoaded) Rows(false); }
        private void Collapse()
        {
            foreach(var row in BattleItemData.Rows(matches,Grouping,null)) if(row.IsHeader) collapsed.Add(row.GroupKey);
            if(catalog.IsLoaded) Rows(false);
        }
        public void ResetFilters()
        {
            searchInput?.SetTextWithoutNotify(""); collapsed.Clear();
            foreach(var dropdown in Dropdowns()) { dropdown?.SetValueWithoutNotify(dropdown==groupDropdown?1:0); dropdown?.RefreshShownValue(); }
            Refresh();
        }
        private void BindRow(BattleItemRow row, ItemReferenceItem item) => row.Bind(item,OpenDetails,Toggle);
        public void OpenDetails(ItemIndexEntry entry)
        {
            if (!IsOpen || !BattleItemData.Supports(entry)) return;
            int version=++requestVersion; gallery?.Hide(); detailsRoot.SetActive(true); detailsRoot.transform.SetAsLastSibling();
            var loading=new DetailDocument{Name=entry.Name,Subtitle="Loading item details…"}; details.Render(loading);
            catalog.LoadItem(entry,record=> {
                if (!Accepts(version)) return;
                if (!BattleItemData.Matches(entry,record)) { ShowDetailError(entry.Name,"The item index and book metadata differ."); return; }
                details.Render(BattleItemData.Document(record,entry)); gallery?.Show(record.Images);
            },
                error=> { if (Accepts(version)) ShowDetailError(entry.Name,error); });
        }
        private void ShowDetailError(string name,string error)
        { gallery?.Hide(); var doc=new DetailDocument{Name=name,Subtitle="Unable to load item details."};doc.Section("Load error").Add("",error);details.Render(doc); }
        private bool Accepts(int version) => this!=null && isActiveAndEnabled && IsOpen && detailsRoot!=null && detailsRoot.activeSelf && version==requestVersion;
        private static void Fill(TMP_Dropdown field,IEnumerable<string> values)
        { if(field==null)return;field.ClearOptions();field.AddOptions(values.ToList());field.SetValueWithoutNotify(0);field.RefreshShownValue(); }
        private static string Selected(TMP_Dropdown field,List<string> values)=>field!=null&&field.value>=0&&field.value<values.Count?values[field.value]:"";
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
