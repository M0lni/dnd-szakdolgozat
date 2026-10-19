using System.Collections.Generic;
using System.Linq;
using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
namespace DnD.CombatUI.Reference
{
    // All actions are descriptions. This component has no character/roster/turn mutation callbacks.
    public sealed class BattleActionBrowser : MonoBehaviour
    {
        public BattleActionCatalog catalog;
        public GameObject panelRoot,detailsRoot;
        public RectTransform content;
        public ScrollRect scrollRect;
        public BattleActionRow rowTemplate;
        public StatBlockView details;
        public TMP_InputField searchInput;
        public TMP_Dropdown timeDropdown,ruleDropdown,sortDropdown;
        public TMP_Text statusText;
        public Button closeButton,detailsCloseButton,resetButton,retryButton;
        public bool IsOpen=>panelRoot!=null&&panelRoot.activeSelf;
        private bool wired;
        private readonly List<BattleActionRow> rows=new List<BattleActionRow>();
        private static readonly string[] TimeKeys={"","action","bonus","reaction","free","varies","description"};
        private IEnumerable<TMP_Dropdown> Dropdowns()=>new[]{timeDropdown,ruleDropdown,sortDropdown};
        private void Awake(){Initialize();if(!IsOpen)HideDetails();}
        private void OnEnable()=>Initialize();
        private bool Initialize()
        {
            if(wired)return true;
            if(catalog==null||panelRoot==null||detailsRoot==null||details==null||content==null||rowTemplate==null)
            {Debug.LogError("[BattleActionBrowser] Required action reference references are missing.",this);return false;}
            wired=true;catalog.Loaded+=Refresh;catalog.LoadFailed+=Failed;
            closeButton?.onClick.AddListener(Hide);detailsCloseButton?.onClick.AddListener(HideDetails);
            resetButton?.onClick.AddListener(ResetFilters);retryButton?.onClick.AddListener(Retry);
            searchInput?.onValueChanged.AddListener(SearchChanged);
            foreach(var field in Dropdowns())field?.onValueChanged.AddListener(FilterChanged);
            Fill(timeDropdown,new[]{"All timings","Action / attack replacement","Bonus action","Reaction","Free","Varies","See description"});
            Fill(ruleDropdown,new[]{"All rules","Standard rules","Optional / variant rules"});
            Fill(sortDropdown,new[]{"Name ↑","Name ↓"});return true;
        }
        public void Show()
        {
            if(!gameObject.activeSelf)gameObject.SetActive(true);
            if(!Initialize()||!isActiveAndEnabled)return;
            transform.SetAsLastSibling();panelRoot.SetActive(true);panelRoot.transform.SetAsLastSibling();
            if(catalog.IsLoaded)Refresh();else Retry();
        }
        public void Hide()
        {
            HideDetails();ClearRows();
            foreach(var dropdown in Dropdowns())if(dropdown!=null&&dropdown.IsExpanded)dropdown.Hide();
            panelRoot?.SetActive(false);
        }
        public void HideDetails(){details?.Clear();detailsRoot?.SetActive(false);}
        private void Retry(){if(!IsOpen)return;Status("Loading actions…");retryButton?.gameObject.SetActive(false);catalog.Load();}
        private void Failed(string error){if(IsOpen){Status("Unable to load actions. "+error);retryButton?.gameObject.SetActive(true);}}
        private void SearchChanged(string value)=>Refresh();
        private void FilterChanged(int value)=>Refresh();
        private void Refresh()
        {
            if(!IsOpen||!catalog.IsLoaded)return;
            ClearRows();
            string time=TimeKeys[Mathf.Clamp(timeDropdown==null?0:timeDropdown.value,0,TimeKeys.Length-1)];
            var matches=BattleActionData.Query(catalog.Entries,searchInput?.text??"",time,Mathf.Clamp(ruleDropdown==null?0:ruleDropdown.value,0,2),sortDropdown!=null&&sortDropdown.value==1);
            foreach(var entry in matches)
            {
                var row=Instantiate(rowTemplate,content);row.gameObject.SetActive(true);row.Bind(entry,OpenDetails);rows.Add(row);
            }
            Status(matches.Count==0?"No actions found. Change the search or reset filters.":matches.Count+" / "+catalog.Entries.Count+" actions  •  2014 rules reference");
            retryButton?.gameObject.SetActive(false);
            if(scrollRect!=null){scrollRect.StopMovement();scrollRect.verticalNormalizedPosition=1;}
        }
        private void ClearRows(){foreach(var row in rows)if(row!=null){row.gameObject.SetActive(false);Destroy(row.gameObject);}rows.Clear();}
        public void OpenDetails(ActionReferenceEntry entry)
        {
            if(!IsOpen||entry==null||!catalog.Entries.Contains(entry))return;
            details.Render(BattleActionData.Document(entry));detailsRoot.SetActive(true);detailsRoot.transform.SetAsLastSibling();
        }
        public void ResetFilters()
        {
            searchInput?.SetTextWithoutNotify("");
            foreach(var field in Dropdowns()){field?.SetValueWithoutNotify(0);field?.RefreshShownValue();}Refresh();
        }
        private static void Fill(TMP_Dropdown field,IEnumerable<string> options)
        {if(field==null)return;field.ClearOptions();field.AddOptions(options.ToList());field.SetValueWithoutNotify(0);field.RefreshShownValue();}
        private void Status(string message){if(statusText!=null){statusText.richText=false;statusText.text=message;}}
        private void Update()
        {
            if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
            if(!IsOpen)return;bool escape=false;
#if ENABLE_INPUT_SYSTEM
            escape=Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            escape=Input.GetKeyDown(KeyCode.Escape);
#endif
            if(escape){if(detailsRoot!=null&&detailsRoot.activeSelf)HideDetails();else Hide();}
        }
        private void OnDisable()=>Hide();
        private void OnDestroy()
        {
            if(!wired)return;
            if(catalog!=null){catalog.Loaded-=Refresh;catalog.LoadFailed-=Failed;}
            closeButton?.onClick.RemoveListener(Hide);detailsCloseButton?.onClick.RemoveListener(HideDetails);
            resetButton?.onClick.RemoveListener(ResetFilters);retryButton?.onClick.RemoveListener(Retry);searchInput?.onValueChanged.RemoveListener(SearchChanged);
            foreach(var field in Dropdowns())field?.onValueChanged.RemoveListener(FilterChanged);
        }
    }
}
