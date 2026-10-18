using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Runs after the map/roster Start methods. The managers themselves remain active.
[DefaultExecutionOrder(250)]
public sealed class BattleSidebarTabs : MonoBehaviour
{
    public enum Tab { Roster, Portrait, DiceLog, Tiles, Objects, Images, Drawings }
    public RightPanelManager rightPanel;
    public TokenManager tokenManager;
    public MapManager mapManager;
    public GameObject rosterPage, portraitPage, diceLogPage, tilesPage, objectsPage, imagesPage;
    public Button rosterButton, portraitButton, diceLogButton, tilesButton, objectsButton, imagesButton;
    public GameObject mapToolsRow;
    public Button panButton;
    public MapEraserToolbar eraserToolbar;
    public TMP_Text toolStatus;
    public MapObjectBrowser tileBrowser, objectBrowser;
    public MapImagePanel imagePanel;
    public Tab initialTab = Tab.Roster;
    public Tab CurrentTab { get; private set; }
    public bool IsMapTab => CurrentTab == Tab.Tiles || CurrentTab == Tab.Objects || CurrentTab == Tab.Images;
    private Button drawingEraserButton;
    private bool wired, started;
    private bool wasDM;
    private readonly Color normal = new Color(.89f, .85f, .76f, 1);
    private readonly Color selected = new Color(.92f, .75f, .35f, 1);

    private void Start()
    {
        if (Online && rosterPage != null && rosterButton != null)
        {
            drawingEraserButton = DnD.Multiplayer.BattleDrawingTools.CreateEraser(this);
        }
        started = true; Wire(); Show(initialTab);
    }
    private void OnEnable() { if (started) { Wire(); Show(CurrentTab); } }
    private void Wire()
    {
        if (wired) return;
        wired = true;
        rosterButton?.onClick.AddListener(ShowRoster);
        portraitButton?.onClick.AddListener(ShowPortrait);
        diceLogButton?.onClick.AddListener(ShowDiceLog);
        tilesButton?.onClick.AddListener(ShowTiles);
        objectsButton?.onClick.AddListener(ShowObjects);
        imagesButton?.onClick.AddListener(ShowImages);
        panButton?.onClick.AddListener(Pan);
    }
    public void ShowRoster() => Show(Tab.Roster);
    public void ShowPortrait() => Show(Tab.Portrait);
    public void ShowDiceLog() => Show(Tab.DiceLog);
    public void ShowTiles() => Show(Tab.Tiles);
    public void ShowObjects() => Show(Tab.Objects);
    public void ShowImages() => Show(Tab.Images);
    // Kept for any existing callers. The drawing tools remain in the lower panel.
    public void ShowDrawings() { mapManager?.EnterDrawingMode(); }
    public void EraseDrawings()
    {
        if (mapManager == null || !mapManager.CanDrawMap) return;
        tokenManager?.SetPendingRosterPlacement(null);
        mapManager.EnterEraseDrawingsMode();
    }
    public void ShowLegacyView(RightPanelManager.PanelView view)
    { Show(view == RightPanelManager.PanelView.Setup ? Tab.Roster : Tab.Portrait); }
    private bool IsDM => rightPanel == null || rightPanel.isDM;
    private static bool Online => DnD.Multiplayer.DnDFusionSession.Current != null && DnD.Multiplayer.DnDFusionSession.Current.Connected;
    private static bool RequiresDM(Tab tab) => (tab == Tab.Roster && !Online) || tab >= Tab.Tiles && tab <= Tab.Images;

    public void Show(Tab tab)
    {
        if (!Enum.IsDefined(typeof(Tab), tab)) return;
        if (tab == Tab.Drawings) tab = Tab.Roster;
        Wire();
        if (!IsDM && RequiresDM(tab)) tab = Tab.Portrait;
        // Finish the previous gesture before hiding its controls. Browsing initially pans;
        // choosing a card (or Edit image) explicitly enables the relevant editor tool.
        if (mapManager != null && mapManager.IsReady) mapManager.EnterSelectMode();
        CloseDropdowns();
        CurrentTab = tab;
        if (tokenManager != null)
        {
            tokenManager.suspendMapInteractions = IsMapTab;
            if (IsMapTab) tokenManager.SetPendingRosterPlacement(null);
        }
        if (rightPanel != null)
            rightPanel.ApplySidebarView(tab == Tab.Roster ? RightPanelManager.PanelView.Setup :
                tab == Tab.Portrait ? RightPanelManager.PanelView.Portrait : RightPanelManager.PanelView.Other);
        var pages = new[] { rosterPage, portraitPage, diceLogPage, tilesPage, objectsPage, imagesPage };
        var buttons = new[] { rosterButton, portraitButton, diceLogButton, tilesButton, objectsButton, imagesButton };
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] != null) pages[i].SetActive(i == (int)tab);
            if (buttons[i] != null && buttons[i].targetGraphic != null)
                buttons[i].targetGraphic.color = i == (int)tab ? selected : normal;
        }
        UpdatePermissions();
        if (panButton != null) panButton.gameObject.SetActive(IsMapTab);
        if (toolStatus != null) toolStatus.gameObject.SetActive(IsMapTab);
        RefreshStatus();
        Canvas.ForceUpdateCanvases();
        if (tab == Tab.Tiles) tileBrowser?.RefreshCardLayout();
        if (tab == Tab.Objects) objectBrowser?.RefreshCardLayout();
    }
    private void UpdatePermissions()
    {
        wasDM = IsDM;
        if (rosterButton != null) rosterButton.gameObject.SetActive(wasDM || Online);
        if (mapToolsRow != null) mapToolsRow.SetActive(wasDM);
        if (eraserToolbar != null) eraserToolbar.gameObject.SetActive(wasDM && IsMapTab);
    }
    public void Pan()
    { if (mapManager != null && mapManager.IsReady) mapManager.EnterSelectMode(); RefreshStatus(); }
    private void Update()
    {
        if (drawingEraserButton != null) drawingEraserButton.interactable = mapManager != null && mapManager.CanDrawMap;
        if (wasDM != IsDM) { if (!IsDM && RequiresDM(CurrentTab)) ShowPortrait(); else UpdatePermissions(); }
        RefreshStatus();
    }
    private void RefreshStatus()
    {
        if (toolStatus == null || !IsMapTab) return;
        toolStatus.text = mapManager == null || !mapManager.IsReady ? "Waiting for map…" :
            mapManager.Mode == MapEditorMode.Select ? "Pan mode • choose a card or Edit image to insert/edit." :
            mapManager.Mode == MapEditorMode.Erase ? "Eraser: " + mapManager.selectedEraseTarget + " • click or drag. Select / pan stops erasing." :
            "Tool: " + (mapManager.Mode == MapEditorMode.Terrain ? "Tiles" : mapManager.Mode.ToString()) + " • Select / pan stops editing.";
    }
    private void CloseDropdowns()
    {
        foreach (var page in new[] { rosterPage, portraitPage, diceLogPage, tilesPage, objectsPage, imagesPage })
            if (page != null) foreach (var dropdown in page.GetComponentsInChildren<TMP_Dropdown>(true))
                if (dropdown.IsExpanded) dropdown.Hide();
    }
    private void OnDisable()
    {
        CloseDropdowns();
        if (tokenManager != null) tokenManager.suspendMapInteractions = false;
        if (mapManager != null && mapManager.IsReady) mapManager.EnterSelectMode();
    }
    private void OnDestroy()
    {
        if (tokenManager != null) tokenManager.suspendMapInteractions = false;
        rosterButton?.onClick.RemoveListener(ShowRoster);
        portraitButton?.onClick.RemoveListener(ShowPortrait);
        diceLogButton?.onClick.RemoveListener(ShowDiceLog);
        tilesButton?.onClick.RemoveListener(ShowTiles);
        objectsButton?.onClick.RemoveListener(ShowObjects);
        imagesButton?.onClick.RemoveListener(ShowImages);
        panButton?.onClick.RemoveListener(Pan);
        wired = false;
    }
}
