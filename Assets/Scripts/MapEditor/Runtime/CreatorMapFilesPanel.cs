using System;
using System.Collections.Generic;
using System.Linq;
using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
public sealed class CreatorMapFilesPanel : MonoBehaviour
{
    public MapManager mapManager;
    public GameObject panelRoot;
    public Button[] openSaveButtons=new Button[0],openLoadButtons=new Button[0];
    public Button closeButton,refreshButton,loadButton,saveButton,saveAsButton,newButton;
    public TMP_Dropdown mapDropdown;
    public TMP_InputField nameInput;
    public TMP_Text statusText,currentText,folderText;
    public bool IsOpen=>panelRoot!=null&&panelRoot.activeSelf;
    public bool Ready=>mapManager!=null&&mapManager.IsReady&&mapManager.isActiveAndEnabled&&!mapManager.battleCopyMode;
    public CreatorMapStore Store=>store??(store=new CreatorMapStore(Application.persistentDataPath));
    private CreatorMapStore store;
    private readonly List<string> names=new List<string>();
    private bool wired;
    private Button deleteButton;
    private Button cancelDeleteButton;
    private GameObject deleteConfirmation;
    private RectTransform deleteWindow;
    private TMP_Text deleteMessage;
    private string pendingDeleteName;
    private bool DeletePending => !string.IsNullOrEmpty(pendingDeleteName);
    private IEnumerable<Button> SaveOpeners=>(openSaveButtons??new Button[0]).Where(b=>b!=null).Distinct();
    private IEnumerable<Button> LoadOpeners=>(openLoadButtons??new Button[0]).Where(b=>b!=null).Except(SaveOpeners).Distinct();
    private void Awake()=>Initialize();
    private void OnEnable()=>Initialize();
    private bool Initialize()
    {
        if(wired)return true;
        if(mapManager==null||panelRoot==null||mapDropdown==null||nameInput==null)return false;
        wired=true;
        foreach(var button in SaveOpeners)button.onClick.AddListener(ShowSave);
        foreach(var button in LoadOpeners)button.onClick.AddListener(ShowLoad);
        closeButton?.onClick.AddListener(Hide);refreshButton?.onClick.AddListener(Refresh);
        newButton?.onClick.AddListener(NewMap);loadButton?.onClick.AddListener(Load);saveButton?.onClick.AddListener(Save);saveAsButton?.onClick.AddListener(SaveAs);
        BuildDeleteControls();
        return true;
    }
    private void BuildDeleteControls()
    {
        if(loadButton==null||loadButton.transform.parent==null)return;
        var loadRow=loadButton.transform.parent;
        if(loadRow.parent==null)return;
        var actions=DetailUI.Rect("DeleteMapActions",loadRow.parent);
        actions.SetSiblingIndex(loadRow.GetSiblingIndex()+1);
        DetailUI.Horizontal(actions,10);DetailUI.Layout(actions,height:44);
        deleteButton=DetailUI.Button("DeleteMap",actions,"Delete selected map",230,44);
        deleteButton.onClick.AddListener(RequestDelete);

        var overlay=DetailUI.Rect("DeleteMapConfirmation",panelRoot.transform);
        deleteConfirmation=overlay.gameObject;DetailUI.Stretch(overlay);
        // The full-screen image catches pointer events outside the confirmation window.
        var dim=overlay.gameObject.AddComponent<Image>();dim.color=new Color(0,0,0,.65f);
        deleteWindow=DetailUI.Rect("Window",overlay);
        deleteWindow.anchorMin=deleteWindow.anchorMax=new Vector2(.5f,.5f);
        deleteWindow.pivot=new Vector2(.5f,.5f);deleteWindow.sizeDelta=new Vector2(640,350);
        DetailUI.Background(deleteWindow,DetailUI.Paper);DetailUI.Border(deleteWindow);DetailUI.Vertical(deleteWindow,14,22);
        var title=DetailUI.Label("Title",deleteWindow,"DELETE SAVED MAP?",26);
        title.fontStyle=FontStyles.Bold;DetailUI.Layout((RectTransform)title.transform,height:38);
        deleteMessage=DetailUI.Label("Message",deleteWindow,"",20);
        DetailUI.Layout((RectTransform)deleteMessage.transform,height:180);
        var buttons=DetailUI.Rect("Actions",deleteWindow);DetailUI.Horizontal(buttons,14);DetailUI.Layout(buttons,height:46);
        cancelDeleteButton=DetailUI.Button("Cancel",buttons,"Cancel",150,46);
        cancelDeleteButton.onClick.AddListener(CancelDelete);
        DetailUI.Button("ConfirmDelete",buttons,"Delete map",180,46).onClick.AddListener(ConfirmDelete);
        deleteConfirmation.SetActive(false);
    }
    public void RequestDelete()
    {
        if(DnD.UI.ApplicationMenu.BlocksSceneInput||!IsOpen||!Ready||DeletePending||mapDropdown.value<0||mapDropdown.value>=names.Count)return;
        pendingDeleteName=names[mapDropdown.value];
        if(mapDropdown.IsExpanded)mapDropdown.Hide();
        deleteMessage.text="Delete the saved map \""+pendingDeleteName+"\"?\nThis cannot be undone. The map currently open in the editor will be kept.";
        deleteConfirmation.SetActive(true);deleteConfirmation.transform.SetAsLastSibling();
        ResizeDeleteWindow();UpdateButtons();
        if(EventSystem.current!=null)EventSystem.current.SetSelectedGameObject(cancelDeleteButton.gameObject);
    }
    private void CancelDelete()
    {
        bool wasPending=DeletePending;
        pendingDeleteName=null;
        if(deleteConfirmation!=null)deleteConfirmation.SetActive(false);
        if(wired)UpdateButtons();
        if(wasPending&&IsOpen&&deleteButton!=null&&EventSystem.current!=null&&!DnD.UI.ApplicationMenu.BlocksSceneInput)
            EventSystem.current.SetSelectedGameObject(deleteButton.gameObject);
    }
    private void ResizeDeleteWindow()
    {
        if(deleteWindow==null||!(panelRoot.transform is RectTransform area))return;
        float scale=Mathf.Min(1,Mathf.Min(Mathf.Max(1,area.rect.width-32)/640,Mathf.Max(1,area.rect.height-32)/350));
        deleteWindow.localScale=new Vector3(scale,scale,1);
    }
    private void ConfirmDelete()
    {
        if(DnD.UI.ApplicationMenu.BlocksSceneInput||!IsOpen||!Ready||!DeletePending)return;
        string target=pendingDeleteName;
        try
        {
            Store.Delete(target);CancelDelete();mapManager.RefreshMapList();Refresh();
            Message("Deleted saved map: "+target+". The current workspace was kept.",false);
        }
        catch(Exception error){CancelDelete();Refresh();Message("Unable to delete map: "+error.Message,true);}
    }
    public void ShowSave()=>Show();
    public void ShowLoad()=>Show();
    public void Show()
    {
        if(!Initialize())return;
        if(mapManager.battleCopyMode){Message("Use the battle file panel in BattleScene.",true);return;}
        mapManager.EnterSelectMode();panelRoot.SetActive(true);panelRoot.transform.SetAsLastSibling();Refresh();
    }
    public void Hide(){CancelDelete();if(mapDropdown!=null&&mapDropdown.IsExpanded)mapDropdown.Hide();panelRoot?.SetActive(false);}
    private static void Fill(TMP_Dropdown field,IEnumerable<string> values)
    {field.ClearOptions();field.AddOptions(values.ToList());field.SetValueWithoutNotify(0);field.RefreshShownValue();}
    public void Refresh()
    {
        if(!wired)return;
        CancelDelete();
        try
        {
            string previous=mapDropdown.value>=0&&mapDropdown.value<names.Count?names[mapDropdown.value]:null;
            names.Clear();names.AddRange(Store.List());Fill(mapDropdown,names.Count==0?new[]{"(No saved maps)"}:names.ToArray());
            int index=names.FindIndex(n=>string.Equals(n,mapManager.currentMapName,StringComparison.OrdinalIgnoreCase));
            if(index<0)index=names.FindIndex(n=>n==previous);
            mapDropdown.SetValueWithoutNotify(Math.Max(0,index));mapDropdown.RefreshShownValue();
            nameInput.SetTextWithoutNotify(mapManager.currentMapName);
            if(currentText!=null)currentText.text="Current map: "+mapManager.currentMapName;
            if(folderText!=null)folderText.text="Saved maps: "+Store.Folder;UpdateButtons();
        }
        catch(Exception error){names.Clear();Fill(mapDropdown,new[]{"(Unable to list maps)"});Message(error.Message,true);UpdateButtons();}
    }
    public void NewMap()
    {
        if(DeletePending)return;
        if(!Ready){Message("The creator map is not ready.",true);return;}
        var previous=mapManager.GetMapData();mapManager.NewMap();
        if(ReferenceEquals(previous,mapManager.GetMapData())){Message("Unable to create a new map. Check map size and cell size.",true);return;}
        Refresh();Message("New unsaved map: "+mapManager.currentMapName+". Save when ready.",false);
    }
    public void Load()
    {
        if(DeletePending)return;
        if(!Ready||mapDropdown.value<0||mapDropdown.value>=names.Count)return;
        string name=names[mapDropdown.value];var before=mapManager.GetMapData();
        // Reuse the creator's transactional decode, texture preparation, migration and workspace reset.
        mapManager.LoadMap(name);
        if(ReferenceEquals(before,mapManager.GetMapData())){Message("Unable to load the selected map. The current workspace was kept. See Console for details.",true);return;}
        Refresh();Message("Loaded: "+mapManager.currentMapName+".",false);
    }
    public void Save()=>SaveInternal(false);
    public void SaveAs()=>SaveInternal(true);
    private void SaveInternal(bool forceNew)
    {
        if(DeletePending)return;
        if(!Ready){Message("The creator map is not ready.",true);return;}
        try
        {
            string requested=(nameInput.text??"").Trim();
            if(!MapPersistence.TryName(requested,out string valid,out string error))throw new ArgumentException(error);
            var snapshot=mapManager.CaptureSnapshot();
            bool update=!forceNew&&string.Equals(valid,mapManager.currentMapName,StringComparison.OrdinalIgnoreCase)&&Store.List().Any(n=>string.Equals(n,valid,StringComparison.OrdinalIgnoreCase));
            string saved;
            if(update){Store.SaveExisting(mapManager.currentMapName,snapshot);saved=mapManager.currentMapName;}
            else saved=Store.SaveNew(valid,snapshot);
            mapManager.currentMapName=saved;
            if(mapManager.mapNameInput!=null)mapManager.mapNameInput.SetTextWithoutNotify(saved);
            mapManager.RefreshMapList();Refresh();Message("Saved: "+saved+".json"+(update?" (updated current map).":" (new map)."),false);
        }
        catch(Exception error){Message("Unable to save map: "+error.Message,true);}
    }
    private void Message(string text,bool error)
    {if(statusText!=null){statusText.richText=false;statusText.text=text;}if(error)Debug.LogError("[CreatorMapFiles] "+text,this);else Debug.Log("[CreatorMapFiles] "+text,this);}
    private void UpdateButtons()
    {
        bool available=Ready&&!DeletePending;
        if(closeButton!=null)closeButton.interactable=!DeletePending;
        if(refreshButton!=null)refreshButton.interactable=!DeletePending;
        if(newButton!=null)newButton.interactable=available;
        if(loadButton!=null)loadButton.interactable=available&&names.Count>0;
        if(saveButton!=null)saveButton.interactable=available;
        if(saveAsButton!=null)saveAsButton.interactable=available;
        if(deleteButton!=null)deleteButton.interactable=available&&names.Count>0;
        if(mapDropdown!=null)mapDropdown.interactable=available&&names.Count>0;
        if(nameInput!=null)nameInput.interactable=available;
    }
    private void Update()
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
        if(!IsOpen)return;UpdateButtons();if(DeletePending)ResizeDeleteWindow();bool escape=false;
#if ENABLE_INPUT_SYSTEM
        escape=Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        escape=Input.GetKeyDown(KeyCode.Escape);
#endif
        if(escape){if(DeletePending)CancelDelete();else Hide();}
    }
    private void OnDisable()=>Hide();
    private void OnDestroy()
    {
        if(!wired)return;
        foreach(var button in SaveOpeners)button.onClick.RemoveListener(ShowSave);
        foreach(var button in LoadOpeners)button.onClick.RemoveListener(ShowLoad);
        closeButton?.onClick.RemoveListener(Hide);refreshButton?.onClick.RemoveListener(Refresh);
        newButton?.onClick.RemoveListener(NewMap);loadButton?.onClick.RemoveListener(Load);saveButton?.onClick.RemoveListener(Save);saveAsButton?.onClick.RemoveListener(SaveAs);
    }
}
