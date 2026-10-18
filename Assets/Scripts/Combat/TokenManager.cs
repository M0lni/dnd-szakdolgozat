using UnityEngine;
using DnD.Multiplayer;
using UnityEngine.EventSystems;

public class TokenManager : MonoBehaviour
{
    [Header("Manager Referenciák")]
    public CombatManager combatManager;
    [Header("Prefab és Container")]
    public GameObject tokenPrefab;
    public RectTransform tokenContainer;
    [Header("Térkép")]
    public MapManager mapManager;

    // The sidebar suspends map clicks while browsing/using map tools.
    // Selection and portrait stay intact; this does not disable networking or the manager.
    [System.NonSerialized] public bool suspendMapInteractions;
    [System.NonSerialized] public bool suspendSelectionShortcuts;

    private CombatToken selectedToken;
    public CombatToken SelectedToken => selectedToken;
    public DnDFusionBattleTokens Network { get; private set; }
    private bool Online => DnDFusionSession.Current != null && DnDFusionSession.Current.Connected;
    public bool CanControl(string id) => !Online || (Network != null && Network.CanControl(id));
    private string pendingRosterCharacterId;
    private RosterManager rosterManager;
    private MapManager subscribedMap;
    private CharacterSelectionManager subscribedSelection;
    private bool mapPrepared;

    void Start()
    {
        ResolveReferences(); BindEvents();
        if (Online)
        {
            Network = GetComponent<DnDFusionBattleTokens>();
            if (Network == null) Network = gameObject.AddComponent<DnDFusionBattleTokens>();
        }
    }
    void OnEnable() { ResolveReferences(); BindEvents(); }
    void OnDisable() { UnbindEvents(); }
    void OnDestroy() { UnbindEvents(); }

    void ResolveReferences()
    {
        if (mapManager == null) mapManager = FindObjectOfType<MapManager>();
        if (combatManager == null) combatManager = FindObjectOfType<CombatManager>();
        if (rosterManager == null) rosterManager = FindObjectOfType<RosterManager>();
        if (tokenContainer == null)
        {
            var container = GameObject.Find("TokenContainer");
            if (container != null) tokenContainer = container.GetComponent<RectTransform>();
        }
    }

    void BindEvents()
    {
        if (subscribedMap != mapManager)
        {
            if (subscribedMap != null)
            {
                subscribedMap.SelectClicked -= OnMapClicked;
                subscribedMap.ZoomChanged -= OnZoomChanged;
            }
            subscribedMap = mapManager;
            if (subscribedMap != null)
            {
                subscribedMap.SelectClicked += OnMapClicked;
                subscribedMap.ZoomChanged += OnZoomChanged;
            }
            mapPrepared = false;
        }
        var selection = CharacterSelectionManager.Instance;
        if (subscribedSelection != selection)
        {
            if (subscribedSelection != null) subscribedSelection.OnSelectionChanged -= OnSelectionChanged;
            subscribedSelection = selection;
            if (subscribedSelection != null)
            {
                subscribedSelection.OnSelectionChanged += OnSelectionChanged;
                OnSelectionChanged(subscribedSelection.SelectedCharacterId);
            }
        }
    }

    void UnbindEvents()
    {
        if (subscribedMap != null)
        {
            subscribedMap.SelectClicked -= OnMapClicked;
            subscribedMap.ZoomChanged -= OnZoomChanged;
        }
        if (subscribedSelection != null) subscribedSelection.OnSelectionChanged -= OnSelectionChanged;
        subscribedMap = null;
        subscribedSelection = null;
        mapPrepared = false;
    }

    void LateUpdate()
    {
        // All Start methods have completed; the map's generated layers now exist.
        BindEvents();
        if (mapManager == null || !mapManager.IsReady || tokenContainer == null) return;
        if (!mapPrepared)
        {
            if (tokenContainer.parent != mapManager.contentRect)
                tokenContainer.SetParent(mapManager.contentRect, false);
            tokenContainer.anchorMin = Vector2.zero;
            tokenContainer.anchorMax = Vector2.one;
            tokenContainer.pivot = new Vector2(0, 1);
            tokenContainer.offsetMin = tokenContainer.offsetMax = Vector2.zero;
            tokenContainer.localScale = Vector3.one;
            tokenContainer.localRotation = Quaternion.identity;
            mapManager.EnterSelectMode();
            RefreshTokenPositions();
            mapPrepared = true;
        }
        if (tokenContainer.GetSiblingIndex() != tokenContainer.parent.childCount - 1)
            tokenContainer.SetAsLastSibling();
    }

    void Update()
    {
        if (!suspendSelectionShortcuts && BattleInput.RightMousePressed()) CancelSelection();
        // Keyboard shortcuts are ignored while a text field has focus.
        if ((DnD.Multiplayer.DnDFusionSession.Current == null || !DnD.Multiplayer.DnDFusionSession.Current.Connected) && !suspendMapInteractions && BattleInput.GetKeyDown(KeyCode.S) && mapManager != null && mapManager.IsReady &&
            mapManager.Mode == MapEditorMode.Select)
            SpawnTokenLocal("teszt-karakter", 5, 5, false, 0);
    }

    void CancelSelection()
    {
        pendingRosterCharacterId = null;
        DeselectTokenVisual();
        CharacterSelectionManager.Instance?.Deselect();
    }

    void OnSelectionChanged(string characterId)
    {
        // Pending placement must never survive selecting another character.
        pendingRosterCharacterId = null;
        if (!string.IsNullOrEmpty(characterId) && mapManager != null && mapManager.IsReady)
            mapManager.EnterSelectMode();
        CombatToken token = FindTokenByCharacterId(characterId);
        if (token != null) SelectTokenVisual(token);
        else DeselectTokenVisual();
    }

    public void SetPendingRosterPlacement(string characterId)
    {
        pendingRosterCharacterId = string.IsNullOrEmpty(characterId) || CanControl(characterId) ? characterId : null;
        if (!string.IsNullOrEmpty(characterId) && mapManager != null && mapManager.IsReady)
            mapManager.EnterSelectMode();
    }

    public CombatToken FindTokenByCharacterId(string characterId)
    {
        if (tokenContainer == null || string.IsNullOrEmpty(characterId)) return null;
        foreach (Transform child in tokenContainer)
        {
            CombatToken token = child.GetComponent<CombatToken>();
            if (token != null && child.gameObject.activeSelf && token.characterId == characterId) return token;
        }
        return null;
    }

    void OnMapClicked(Vector2 logicalPoint, PointerEventData pointer)
    {
        if (suspendMapInteractions || mapManager == null || !mapManager.IsReady || mapManager.Mode != MapEditorMode.Select ||
            tokenContainer == null || !MapCoordinates.TryCell(logicalPoint, mapManager.mapSize,
                mapManager.cellBaseSize, out var cell)) return;

        // Use only the top hit; never select through another UI panel.
        GameObject hit = pointer != null ? pointer.pointerCurrentRaycast.gameObject : null;
        CombatToken clickedToken = hit != null ? hit.GetComponentInParent<CombatToken>() : null;
        if (clickedToken != null && clickedToken.transform.IsChildOf(tokenContainer))
        {
            pendingRosterCharacterId = null;
            if (selectedToken == clickedToken) CancelSelection();
            else
            {
                SelectTokenVisual(clickedToken);
                CharacterSelectionManager.Instance?.Select(clickedToken.characterId);
            }
            return;
        }
        if (!string.IsNullOrEmpty(pendingRosterCharacterId))
        {
            string id = pendingRosterCharacterId;
            pendingRosterCharacterId = null;
            CombatToken existing = FindTokenByCharacterId(id);
            if (existing != null)
            {
                SelectTokenVisual(existing);
                CharacterSelectionManager.Instance?.Select(id);
                return;
            }
            if (rosterManager == null) return;
            var entry = rosterManager.GetRoster().Find(item => item.characterData.id == id);
            if (entry == null) return;
            if (Online)
            {
                if (Network != null) Network.Request("place", id, cell.x, cell.y);
                else mapManager.ImageFeedback("Waiting for shared token controls.");
                return;
            }
            CombatToken created = SpawnTokenLocal(id, cell.x, cell.y, entry.isPlayerCharacter, entry.ownerNetId);
            if (created != null) rosterManager.MarkAsOnMap(id);
            return;
        }
        if (selectedToken == null) return;
        if (Online)
        {
            if (Network != null && Network.Request("move", selectedToken.characterId, cell.x, cell.y)) CancelSelection();
            return;
        }
        if (combatManager != null && !combatManager.CanMoveToken(selectedToken, true)) return;
        selectedToken.gridX = cell.x;
        selectedToken.gridY = cell.y;
        selectedToken.UpdateVisualPosition();
        CancelSelection();
    }

    void OnZoomChanged(float zoom) { RefreshTokenPositions(); }
    void RefreshTokenPositions()
    {
        if (tokenContainer == null) return;
        foreach (Transform child in tokenContainer)
        {
            CombatToken token = child.GetComponent<CombatToken>();
            if (token == null) continue;
            token.SetMapManager(mapManager);
            token.UpdateVisualPosition();
        }
    }

    void SelectTokenVisual(CombatToken token)
    {
        if (token == null) return;
        if (selectedToken != null && selectedToken != token) selectedToken.SetSelected(false);
        selectedToken = token;
        selectedToken.SetSelected(true);
    }
    void DeselectTokenVisual()
    {
        if (selectedToken != null) selectedToken.SetSelected(false);
        selectedToken = null;
    }

    public void RemoveTokenFromMap(string characterId)
    {
        if (Online)
        {
            if (Network != null) Network.Request("remove", characterId);
            return;
        }
        ApplySharedRemoval(characterId);
    }

    // Only an accepted host state calls these methods during a Fusion session.
    public void ApplySharedRemoval(string characterId)
    {
        CombatToken token = FindTokenByCharacterId(characterId);
        if (pendingRosterCharacterId == characterId) pendingRosterCharacterId = null;
        if ((token != null && selectedToken == token) || CharacterSelectionManager.Instance?.SelectedCharacterId == characterId)
            CancelSelection();
        if (token != null)
        {
            // Same-frame lookups must not find an object waiting for Destroy.
            token.gameObject.SetActive(false);
            Destroy(token.gameObject);
        }
        rosterManager?.MarkAsOffMap(characterId);
    }

    CombatToken SpawnTokenLocal(string characterId, int gridX, int gridY, bool isPlayer, uint ownerId, bool select = true)
    {
        if (tokenPrefab == null || tokenContainer == null)
        { Debug.LogError("TokenManager: The token prefab or container reference is missing.", this); return null; }
        if (mapManager == null || !mapManager.IsReady || !mapManager.GetMapData().ContainsCell(gridX, gridY)) return null;
        CombatToken existing = FindTokenByCharacterId(characterId);
        if (existing != null) return existing;
        GameObject tokenObj = Instantiate(tokenPrefab, tokenContainer);
        CombatToken token = tokenObj.GetComponent<CombatToken>();
        if (token == null)
        { Debug.LogError("TokenManager: The token prefab root requires CombatToken.", this); Destroy(tokenObj); return null; }
        token.characterId = characterId;
        token.gridX = gridX;
        token.gridY = gridY;
        token.isPlayerCharacter = isPlayer;
        token.ownerNetId = ownerId;
        token.SetMapManager(mapManager);
        token.UpdateVisualPosition();
        token.RefreshIcon();
        if (select)
        {
            SelectTokenVisual(token);
            CharacterSelectionManager.Instance?.Select(characterId);
        }
        return token;
    }

    public bool ApplySharedToken(SharedTokenState state)
    {
        if (state == null || !state.onMap || mapManager == null || !mapManager.IsReady || tokenContainer == null ||
            !mapManager.GetMapData().ContainsCell(state.x, state.y)) return false;
        if (rosterManager == null) ResolveReferences();
        var entry = rosterManager?.GetRoster().Find(e => e?.characterData?.id == state.characterId);
        if (entry == null) return false;
        var token = FindTokenByCharacterId(state.characterId);
        if (token == null) token = SpawnTokenLocal(state.characterId, state.x, state.y, entry.isPlayerCharacter, entry.ownerNetId, false);
        if (token == null) return false;
        if (token.gridX != state.x || token.gridY != state.y)
        {
            token.gridX = state.x; token.gridY = state.y; token.UpdateVisualPosition();
        }
        rosterManager.MarkAsOnMap(state.characterId);
        // Incoming placement must not change another player's local selection.
        if (CharacterSelectionManager.Instance?.SelectedCharacterId == state.characterId && selectedToken != token)
            SelectTokenVisual(token);
        return true;
    }

    // Kept for existing UnityEvent callers; Fusion requests still pass through the host.
    public void SpawnToken(string characterId, int gridX, int gridY, bool isPlayer, uint ownerNetId)
    {
        if (Online)
        {
            if (Network != null) Network.Request("place", characterId, gridX, gridY);
            return;
        }
        if (SpawnTokenLocal(characterId, gridX, gridY, isPlayer, ownerNetId) != null)
            rosterManager?.MarkAsOnMap(characterId);
    }
}
