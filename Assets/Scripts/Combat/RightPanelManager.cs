using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RightPanelManager : MonoBehaviour
{
    public enum PanelView
    {
        Portrait,
        Setup,
        Other
    }

    [Header("Aktuális nézet")]
    public PanelView currentView = PanelView.Portrait;

    [Header("Manager Referenciák")]
    public RosterManager rosterManager;
    public CombatManager combatManager;
    public InitiativeManager initiativeManager;
    public TokenManager tokenManager;
    public CharacterManager characterManager;

    [Header("Battle sidebar (optional)")]
    public BattleSidebarTabs sidebarTabs;

    [Header("Nézet konténerek")]
    public GameObject portraitViewContainer;
    public GameObject setupViewContainer;

    [Header("Portrait View elemek")]
    public Image portraitImage;

    [Header("Setup View elemek")]
    [Tooltip("Content transform of the roster ScrollRect.")]
    public Transform rosterListContainer;
    public GameObject rosterItemPrefab;
    public Button startCombatButton;

    [Header("Váltó gombok")]
    public Button portraitTabButton;
    public Button setupTabButton;

    [Header("DM Beállítás")]
    public bool isDM = true;

    [Header("Monster Browser")]
    public Button addMonsterButton;
    public MonsterBrowser monsterBrowser;

    private List<GameObject> activeRosterItems = new List<GameObject>();
    private Dictionary<string, int> pendingInitiative = new Dictionary<string, int>();
    private readonly Dictionary<string, int?> initiativeBaselines = new Dictionary<string, int?>();
    private Sprite currentPortraitSprite = null;
    private Texture2D currentPortraitTexture = null;
    private string selectedRosterCharacterId = null;
    private Sprite defaultPortraitSprite;
    private bool combatRefreshPending;
    private bool RosterInputFocused()
    {
        if (rosterListContainer != null)
            foreach (var input in rosterListContainer.GetComponentsInChildren<TMP_InputField>())
                if (input.isFocused) return true;
        return false;
    }

    public void ApplySharedInitiatives(DnD.Multiplayer.SharedCombatState state)
    {
        pendingInitiative.Clear();
        foreach (var entry in state.entries) pendingInitiative[entry.id] = entry.initiative;
        combatRefreshPending = true; UpdateStartCombatButton();
    }
    private void LateUpdate()
    {
        RefreshRosterPermissions();
        foreach (var row in activeRosterItems)
            if (row != null) ApplyInitiativePermission(row.GetComponentInChildren<RosterItemUI>(true));
        if (!combatRefreshPending || currentView != PanelView.Setup) return;
        // Remote turn/name updates must not destroy an initiative input the DM
        // is currently typing into. Rebuild after its edit has finished.
        if (RosterInputFocused()) return;
        RefreshSetupView();
    }

    void Awake()
    {
        if (portraitImage != null) defaultPortraitSprite = portraitImage.sprite;
    }

    void Start()
    {
        if (rosterManager == null) rosterManager = FindObjectOfType<RosterManager>();
        if (combatManager == null) combatManager = FindObjectOfType<CombatManager>();
        if (initiativeManager == null) initiativeManager = FindObjectOfType<InitiativeManager>();
        if (tokenManager == null) tokenManager = FindObjectOfType<TokenManager>();
        if (characterManager == null) characterManager = CharacterManager.Instance;
        if (monsterBrowser != null) monsterBrowser.OnMonsterSelected += OnMonsterSelected;

        if (rosterManager != null)
            rosterManager.OnRosterChanged += OnRosterChanged;

        if (combatManager != null)
            combatManager.OnStateChanged += OnCombatStateChanged;

        if (CharacterSelectionManager.Instance != null)
            CharacterSelectionManager.Instance.OnSelectionChanged += OnSelectionChanged;

        portraitTabButton?.onClick.AddListener(() => SwitchView(PanelView.Portrait));
        setupTabButton?.onClick.AddListener(() => SwitchView(PanelView.Setup));
        startCombatButton?.onClick.AddListener(OnStartCombatClicked);
        addMonsterButton?.onClick.AddListener(() => monsterBrowser?.Show());

        if (sidebarTabs == null) SwitchView(PanelView.Portrait);
        UpdateTabButtonsVisibility();
        RefreshSetupView();


        Debug.Log("[RightPanelManager] Elindult.");
    }


    void OnDestroy()
    {
        if (rosterManager != null)
            rosterManager.OnRosterChanged -= OnRosterChanged;
        if (combatManager != null)
            combatManager.OnStateChanged -= OnCombatStateChanged;
        if (CharacterSelectionManager.Instance != null)
            CharacterSelectionManager.Instance.OnSelectionChanged -= OnSelectionChanged;

        if (monsterBrowser != null) monsterBrowser.OnMonsterSelected -= OnMonsterSelected;
        CleanupPortrait();
    }

    // ============================================
    // KÖZPONTI KIJELÖLÉSRE REAGÁLÁS
    // ============================================

    public void RefreshCharacterViews()
    { OnSelectionChanged(CharacterSelectionManager.Instance?.SelectedCharacterId); }

    void OnSelectionChanged(string characterId)
{
    selectedRosterCharacterId = characterId;

    // Roster lista vizuális frissítése
    foreach (var itemObj in activeRosterItems)
    {
        if (itemObj == null) continue;
        RosterItemUI itemUI = itemObj.GetComponentInChildren<RosterItemUI>(true);
        if (itemUI != null)
        {
            itemUI.SetSelected(itemUI.characterId == characterId);
        }
    }

    // Portré frissítése — CharacterDataProvider-t használjuk
    if (!string.IsNullOrEmpty(characterId))
    {
        CharacterData data = CharacterDataProvider.GetCharacterData(characterId);
        if (data != null)
        {
            LoadPortrait(data);
        }
        else
        {
            ClearPortrait();
        }
    }
    else
    {
        ClearPortrait();
    }
}

    // ============================================
    // ROSTER ITEM KATTINTÁS (RosterItemUI hívja)
    // ============================================

    /// <summary>
    /// A roster kattintás mindig Select()-et hív a CharacterSelectionManager-en,
    /// függetlenül attól, hogy a karakter a térképen van-e. A kijelölés egyetlen
    /// igazságforrása a CharacterSelectionManager. A TokenManager OnSelectionChanged
    /// metódusa majd eldönti, hogy van-e token a térképen, és kezeli a vizuális
    /// kijelölést ennek megfelelően.
    /// </summary>
    void OnRosterItemSelected(string characterId)
    {
        // A roster kattintása a központi kijelölést frissíti.
        // A CharacterSelectionManager tárolja a kijelölt karakter ID-ját,
        // függetlenül attól, hogy a térképen van-e.
        CharacterSelectionManager.Instance?.Select(characterId);

        // Ha a karakter nincs a térképen, beállítjuk a pending placement-et,
        // hogy a következő térkép kattintáskor kihelyezze a tokent.
        CombatToken token = tokenManager?.FindTokenByCharacterId(characterId);
        if (token == null && tokenManager != null && tokenManager.CanControl(characterId))
        {
            tokenManager?.SetPendingRosterPlacement(characterId);
        }

        Debug.Log($"[RightPanelManager] Roster elem kattintva: {characterId}");
    }

    // ============================================
    // NÉZET VÁLTÁS
    // ============================================

    public void SwitchView(PanelView view)
    {
        if (sidebarTabs != null && sidebarTabs.isActiveAndEnabled)
        { sidebarTabs.ShowLegacyView(view); return; }
        ApplySidebarView(view);
    }

    // Called by the sidebar without recursively requesting another tab change.
    public void ApplySidebarView(PanelView view)
    {
        currentView = view;

        if (portraitViewContainer != null)
            portraitViewContainer.SetActive(view == PanelView.Portrait);

        if (setupViewContainer != null)
            setupViewContainer.SetActive(view == PanelView.Setup);

        if (view == PanelView.Setup)
            RefreshSetupView();

        Debug.Log($"[RightPanelManager] Nézet váltva: {view}");
    }

    public void ApplyNetworkRole(bool dm)
    {
        isDM = dm;
        UpdateTabButtonsVisibility();
        if (addMonsterButton != null) addMonsterButton.gameObject.SetActive(dm);
        if (startCombatButton != null) startCombatButton.gameObject.SetActive(dm);
        RefreshSetupView();
    }
    private bool SharedSession => DnD.Multiplayer.DnDFusionSession.Current != null && DnD.Multiplayer.DnDFusionSession.Current.Connected;

    void UpdateTabButtonsVisibility()
    {
        if (!isDM && !SharedSession)
        {
            setupTabButton?.gameObject.SetActive(false);
            if (currentView == PanelView.Setup)
                SwitchView(PanelView.Portrait);
        }
        else
        {
            setupTabButton?.gameObject.SetActive(true);
        }
    }

    // ============================================
    // PORTRAIT
    // ============================================

    void LoadPortrait(CharacterData data)
{
    if (data == null || portraitImage == null) return;

    CleanupPortrait();

    if (DnD.Multiplayer.DnDFusionBattleImages.TryGetPath(data.id, false, out string sharedPath))
    {
        LoadPlayerPortrait(sharedPath);
        return;
    }

    // Játékos karakter: portraitFileName alapján CharacterManager-ből
    if (!string.IsNullOrEmpty(data.portraitFileName) && characterManager != null)
    {
        string path = characterManager.GetPortraitPath(data.id, data.portraitFileName);
        if (File.Exists(path))
        {
            LoadPlayerPortrait(path);
            return;
        }
        else
        {
            Debug.LogWarning($"[RightPanelManager] Játékos portré nem található: {path}");
        }
    }

    // Bestiary szörny: portraitImagePath / tokenImagePath alapján
    if (!string.IsNullOrEmpty(data.portraitImagePath) || !string.IsNullOrEmpty(data.tokenImagePath))
    {
        LoadBestiaryPortrait(data);
        return;
    }

    // Nincs portré — placeholder marad (az Inspectorban beállított sprite)
    Debug.Log($"[RightPanelManager] Nincs portré a karakterhez: {data.characterName}");
}

void LoadBestiaryPortrait(CharacterData data)
{
    Texture2D texture = BestiaryImageLoader.LoadPortraitImage(data);
    if (texture == null)
    {
        Debug.LogWarning($"[RightPanelManager] Bestiary portré betöltése sikertelen: {data.characterName}");
        ClearPortrait();
        return;
    }

    currentPortraitSprite = Sprite.Create(
        texture,
        new Rect(0, 0, texture.width, texture.height),
        new Vector2(0.5f, 0.5f)
    );

    portraitImage.sprite = currentPortraitSprite;
    portraitImage.preserveAspect = true;

    // A textúra a BestiaryImageLoader cache-éből jön, nem töröljük
    currentPortraitTexture = null;


    Debug.Log($"[RightPanelManager] Bestiary portré betöltve: {data.characterName}");
}
void ClearPortrait()
{
    CleanupPortrait();
    // A placeholder sprite az Inspectorban beállított marad, nem nullázunk
}

void LoadPlayerPortrait(string filePath)
{
    try
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        currentPortraitTexture = new Texture2D(2, 2);
        if (!currentPortraitTexture.LoadImage(bytes))
            throw new FormatException("The portrait image could not be decoded.");

        currentPortraitSprite = Sprite.Create(
            currentPortraitTexture,
            new Rect(0, 0, currentPortraitTexture.width, currentPortraitTexture.height),
            new Vector2(0.5f, 0.5f)
        );

        portraitImage.sprite = currentPortraitSprite;
        portraitImage.preserveAspect = true;



        Debug.Log($"[RightPanelManager] Játékos portré betöltve: {filePath}");
    }
    catch (Exception ex)
    {
        Debug.LogError($"[RightPanelManager] Hiba a játékos portré betöltésekor: {ex.Message}");
        ClearPortrait();
    }
}

    void CleanupPortrait()
    {
        // Inspector placeholders must be restored explicitly before destroying runtime sprites.
        if (portraitImage != null) portraitImage.sprite = defaultPortraitSprite;
        if (currentPortraitSprite != null) Destroy(currentPortraitSprite);
        if (currentPortraitTexture != null) Destroy(currentPortraitTexture);
        currentPortraitSprite = null;
        currentPortraitTexture = null;
    }

    // ============================================
    // SETUP VIEW: Roster lista
    // ============================================

    void OnRosterChanged()
    {
        // Revoked NPC permissions hide rows immediately, even while another input is focused.
        RefreshRosterPermissions();
        if (SharedSession && RosterInputFocused()) { combatRefreshPending = true; return; }
        if (currentView == PanelView.Setup)
            RefreshSetupView();
    }

    void RefreshSetupView()
    {
        combatRefreshPending = false;
        initiativeBaselines.Clear();
        foreach (var item in activeRosterItems)
        {
            if (item != null) { item.SetActive(false); Destroy(item); }
        }
        activeRosterItems.Clear();

        if (rosterManager == null || rosterManager.GetRoster().Count == 0)
        { UpdateStartCombatButton(); return; }

        foreach (var entry in rosterManager.GetRoster())
        {
            if (rosterManager.CanShowInRoster(entry)) CreateRosterItem(entry);
        }

        UpdateStartCombatButton();
    }

    void CreateRosterItem(RosterManager.RosterEntry entry)
    {
        if (rosterItemPrefab == null || rosterListContainer == null) return;

        GameObject itemObj = Instantiate(rosterItemPrefab, rosterListContainer);

        RosterItemUI itemUI = itemObj.GetComponent<RosterItemUI>();
        if (itemUI == null)
        {
            Debug.LogError("[RightPanelManager] A rosterItemPrefab-on nincs RosterItemUI script!");
            Destroy(itemObj);
            return;
        }

        activeRosterItems.Add(DnD.Multiplayer.BattleNpcControlPanel.WrapRosterRow(itemObj, entry, this));

        itemUI.characterId = entry.characterData.id;
        var playerUI = FindFirstObjectByType<BattlePlayerCharacters>();
        string owner = playerUI != null && playerUI.IsNetworkSession && entry.isPlayerCharacter ? playerUI.OwnerName(entry.characterData) : "";
        itemUI.SetCharacterName(entry.characterData.characterName + (string.IsNullOrEmpty(owner) ? "" : " • " + owner));
        itemUI.SetOnMapIndicator(entry.isOnMap);
        itemUI.SetRemoveButtonVisible(rosterManager.CanRemoveEntry(entry.characterData.id));

        if (pendingInitiative.TryGetValue(entry.characterData.id, out int existingValue))
            itemUI.SetInitiativeValue(existingValue.ToString());
        else
            itemUI.SetInitiativeValue("");
        initiativeBaselines[entry.characterData.id] = pendingInitiative.ContainsKey(entry.characterData.id) ? (int?)existingValue : null;

        itemUI.OnInitiativeChanged += OnInitiativeInputChanged;
        itemUI.OnRemoveClicked += OnRosterItemRemoveClicked;
        itemUI.OnMapIndicatorClicked += OnMapIndicatorClicked;
        itemUI.OnSelected += OnRosterItemSelected;

        ApplyInitiativePermission(itemUI);

        if (entry.characterData.id == selectedRosterCharacterId)
        {
            itemUI.SetSelected(true);
        }
    }

    // ============================================
    // INITIATIVE ÉS TÖRLÉS
    // ============================================

    void OnInitiativeInputChanged(string characterId, string value)
    {
        if (SharedSession)
        {
            var network = combatManager?.Network;
            if (network == null || !network.CanSetInitiative(characterId)) { combatRefreshPending = true; return; }
            initiativeBaselines.TryGetValue(characterId, out int? baseline);
            if (int.TryParse(value, out int sharedValue)) network.RequestInitiative(characterId, sharedValue, baseline);
            else if (string.IsNullOrWhiteSpace(value)) network.RequestInitiative(characterId, null, baseline);
            else
            {
                tokenManager?.mapManager?.ImageFeedback("Enter a whole number for initiative, or clear it to remove the character from combat.");
                combatRefreshPending = true;
            }
            return;
        }
        if (int.TryParse(value, out int initiativeValue))
        {
            pendingInitiative[characterId] = initiativeValue;
            Debug.Log($"[RightPanelManager] Initiative beállítva: {characterId} = {initiativeValue}");

            if (combatManager != null && combatManager.currentState == CombatManager.EncounterState.Active)
            {
                if (initiativeManager != null && !initiativeManager.entries.Exists(e => e.characterId == characterId))
                {
                    var roster = rosterManager?.GetRoster();
                    var rosterEntry = roster?.Find(r => r.characterData.id == characterId);
                    if (rosterEntry != null)
                    {
                        initiativeManager.AddEntryDuringCombat(
                            rosterEntry.characterData.id,
                            rosterEntry.characterData.characterName,
                            rosterEntry.isPlayerCharacter,
                            rosterEntry.ownerNetId,
                            initiativeValue
                        );
                    }
                }
                else if (initiativeManager != null)
                {
                    initiativeManager.SetInitiativeValue(characterId, initiativeValue);
                }
            }
        }
        else
        {
            pendingInitiative.Remove(characterId);

            if (combatManager != null && combatManager.currentState == CombatManager.EncounterState.Active)
            {
                initiativeManager?.RemoveEntry(characterId);
                Debug.Log($"[RightPanelManager] Initiative törölve, karakter eltávolítva a combatból: {characterId}");
            }
        }
    }

    private void RefreshRosterPermissions()
    {
        var entries = new Dictionary<string, RosterManager.RosterEntry>();
        if (rosterManager != null)
            foreach (var entry in rosterManager.GetRoster())
                if (entry?.characterData?.id != null) entries[entry.characterData.id] = entry;
        foreach (var row in activeRosterItems)
        {
            if (row == null) continue;
            var item = row.GetComponentInChildren<RosterItemUI>(true);
            if (item == null) continue;
            entries.TryGetValue(item.characterId, out var entry);
            row.SetActive(rosterManager != null && rosterManager.CanShowInRoster(entry));
            item.SetRemoveButtonVisible(rosterManager?.CanRemoveEntry(item.characterId) == true);
        }
    }

    async void OnRosterItemRemoveClicked(string characterId)
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput || rosterManager == null || !rosterManager.CanRemoveEntry(characterId)) return;
        try
        {
            string message = await rosterManager.RemoveEntryAsync(characterId);
            if (this == null) return;
            pendingInitiative.Remove(characterId);
            tokenManager?.mapManager?.ImageFeedback(message, false);
        }
        catch (Exception error)
        {
            if (this != null) tokenManager?.mapManager?.ImageFeedback("Unable to remove character: " + error.Message, false);
        }
    }

    // ============================================
    // START COMBAT
    // ============================================

    void OnStartCombatClicked()
    {
        if (SharedSession && !isDM) return;
        if (SharedSession)
        {
            combatManager?.StartCombat();
            if (combatManager?.currentState == CombatManager.EncounterState.Active) SwitchView(PanelView.Portrait);
            return;
        }
        if (rosterManager == null || initiativeManager == null || combatManager == null)
        {
            Debug.LogError("[RightPanelManager] Hiányzó manager referencia!");
            return;
        }

        initiativeManager.ClearAll();

        foreach (var entry in rosterManager.GetRoster())
        {
            if (!pendingInitiative.TryGetValue(entry.characterData.id, out int initiativeValue))
                continue;

            if (entry.isPlayerCharacter)
                initiativeManager.AddPlayerCharacter(entry.characterData.id, entry.characterData.characterName, entry.ownerNetId);
            else
                initiativeManager.AddMonster(entry.characterData.id, entry.characterData.characterName);

            initiativeManager.SetInitiativeValue(entry.characterData.id, initiativeValue);
        }

        combatManager.StartCombat();
        SwitchView(PanelView.Portrait);

        Debug.Log("[RightPanelManager] Combat elindítva a roster alapján.");
    }

    void UpdateStartCombatButton()
    {
        if (startCombatButton == null) return;
        if (SharedSession) { startCombatButton.interactable = combatManager?.Network?.CanStart == true; return; }
        bool hasEntries = (rosterManager != null && rosterManager.GetRoster().Count > 0);
        startCombatButton.interactable = hasEntries && (!SharedSession || isDM);
    }

    // ============================================
    // COMBAT ÁLLAPOT
    // ============================================

    void OnCombatStateChanged(CombatManager.EncounterState newState)
    {
        foreach (var itemObj in activeRosterItems)
        {
            if (itemObj == null) continue;
            RosterItemUI itemUI = itemObj.GetComponentInChildren<RosterItemUI>(true);
            ApplyInitiativePermission(itemUI);
        }
    }
    private void ApplyInitiativePermission(RosterItemUI item)
    {
        if (item == null) return;
        bool canEdit = SharedSession ? combatManager?.Network?.CanSetInitiative(item.characterId) == true : isDM;
        item.SetInputInteractable(canEdit);
        if (item.initiativeInput != null)
            item.initiativeInput.gameObject.SetActive(BattlePlayerCharacters.CanViewCurrent(rosterManager?.GetCharacterData(item.characterId)));
    }

    void OnMonsterSelected(CharacterData monster)
    {
        if (SharedSession && !isDM) return;
        rosterManager?.AddMonster(monster);
        Debug.Log($"[RightPanelManager] Szörny hozzáadva a rosterhez: {monster.characterName}");
    }

    void OnMapIndicatorClicked(string characterId)
    {
        if (SharedSession && (tokenManager == null || !tokenManager.CanControl(characterId))) return;
        if (rosterManager?.GetRoster().Find(e => e?.characterData?.id == characterId)?.isOnMap != true) return;
        tokenManager?.RemoveTokenFromMap(characterId);
        Debug.Log($"[RightPanelManager] OnMapIndicator kattintás: {characterId} eltávolítva a térképről.");
    }
}
