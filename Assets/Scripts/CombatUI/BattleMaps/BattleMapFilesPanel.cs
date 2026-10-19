using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
public sealed class BattleMapFilesPanel : MonoBehaviour
{
    public BattleMapSession session;
    public GameObject panelRoot;
    public Button openButton,closeButton,refreshButton,loadButton,saveButton,saveAsButton,newButton;
    public TMP_Dropdown locationDropdown,mapDropdown;
    public TMP_InputField nameInput;
    public TMP_Text statusText,currentText,folderText;
    public bool IsOpen=>panelRoot!=null&&panelRoot.activeSelf;
    private readonly List<string> names=new List<string>();
    private bool wired;
    private void Awake()=>Initialize();
    private void OnEnable()=>Initialize();
    private bool Initialize()
    {
        if(wired)return true;
        if(session==null||panelRoot==null||locationDropdown==null||mapDropdown==null||nameInput==null)return false;
        wired=true;Fill(locationDropdown,new[]{"Original maps","Battle copies"});
        openButton?.onClick.AddListener(Show);closeButton?.onClick.AddListener(Hide);refreshButton?.onClick.AddListener(Refresh);
        newButton?.onClick.AddListener(NewMap);loadButton?.onClick.AddListener(Load);saveButton?.onClick.AddListener(Save);saveAsButton?.onClick.AddListener(SaveAs);
        locationDropdown.onValueChanged.AddListener(LocationChanged);session.Changed+=Refresh;session.Message+=Message;
        return true;
    }
    public void Show()
    {
        if(!Initialize() || session.mapManager == null || !session.mapManager.CanEditMap)return;
        session.mapManager?.EnterSelectMode();
        panelRoot.SetActive(true);panelRoot.transform.SetAsLastSibling();Refresh();
    }
    public void Hide()
    {
        if(locationDropdown!=null&&locationDropdown.IsExpanded)locationDropdown.Hide();
        if(mapDropdown!=null&&mapDropdown.IsExpanded)mapDropdown.Hide();panelRoot?.SetActive(false);
    }
    private void LocationChanged(int value)=>Refresh();
    public void Refresh()
    {
        if(!wired)return;
        try
        {
            string previous=mapDropdown.value>=0&&mapDropdown.value<names.Count?names[mapDropdown.value]:null;
            bool copies=locationDropdown.value==1;
            names.Clear();names.AddRange(session.Store.List(copies));
            Fill(mapDropdown,names.Count==0?new[]{"(No saved maps)"}:names.ToArray());
            string preferred=copies?session.CopyName:session.OriginName;
            int index=names.FindIndex(n=>string.Equals(n,preferred??previous,StringComparison.OrdinalIgnoreCase));
            mapDropdown.SetValueWithoutNotify(Math.Max(0,index));mapDropdown.RefreshShownValue();
            nameInput.SetTextWithoutNotify(session.SuggestedCopyName);
            if(currentText!=null)currentText.text=session.CopyName==null?"Current: unsaved battle working copy"+(session.OriginName==null?"":" of "+session.OriginName):"Current battle copy: "+session.CopyName;
            if(folderText!=null)folderText.text="Saved battle copies: "+session.Store.CopiesFolder;
            UpdateButtons();
        }
        catch(Exception error){names.Clear();Fill(mapDropdown,new[]{"(Unable to list maps)"});Message(error.Message,true);UpdateButtons();}
    }
    public void NewMap(){if(session!=null)session.NewMap();}
    private void Load(){if(names.Count>0&&mapDropdown.value>=0&&mapDropdown.value<names.Count)session.Load(names[mapDropdown.value],locationDropdown.value==1);}
    private void Save()=>session.Save(nameInput.text,false);
    private void SaveAs()=>session.Save(nameInput.text,true);
    private static void Fill(TMP_Dropdown field,IEnumerable<string> options)
    {field.ClearOptions();field.AddOptions(options.ToList());field.SetValueWithoutNotify(0);field.RefreshShownValue();}
    private void Message(string value,bool error){if(statusText!=null){statusText.richText=false;statusText.text=value;}}
    private void UpdateButtons()
    {
        bool ready=session!=null&&session.Ready;
        if(newButton!=null)newButton.interactable=ready;
        if(loadButton!=null)loadButton.interactable=ready&&names.Count>0;
        if(saveButton!=null)saveButton.interactable=ready;
        if(saveAsButton!=null)saveAsButton.interactable=ready;
    }
    private void Update()
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
        bool allowed = session != null && session.mapManager != null && session.mapManager.CanEditMap;
        if(openButton!=null)openButton.interactable=allowed;
        if(!IsOpen)return;
        if(!allowed){Hide();return;}
        UpdateButtons();bool escape=false;
#if ENABLE_INPUT_SYSTEM
        escape=Keyboard.current!=null&&Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        escape=Input.GetKeyDown(KeyCode.Escape);
#endif
        if(escape)Hide();
    }
    private void OnDisable()=>Hide();
    private void OnDestroy()
    {
        if(!wired)return;
        openButton?.onClick.RemoveListener(Show);closeButton?.onClick.RemoveListener(Hide);refreshButton?.onClick.RemoveListener(Refresh);
        newButton?.onClick.RemoveListener(NewMap);loadButton?.onClick.RemoveListener(Load);saveButton?.onClick.RemoveListener(Save);saveAsButton?.onClick.RemoveListener(SaveAs);
        locationDropdown?.onValueChanged.RemoveListener(LocationChanged);
        if(session!=null){session.Changed-=Refresh;session.Message-=Message;}
    }
}
