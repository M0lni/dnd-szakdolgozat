using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DnD.Multiplayer;

public class CombatManager : MonoBehaviour
{
    // Numeric 2 is retained for old serialized references; stopping now uses Inactive.
    public enum EncounterState { Inactive = 0, Active = 1, Ended = 2 }
    [Header("Encounter state")]
    public EncounterState currentState = EncounterState.Inactive;
    public event Action<EncounterState> OnStateChanged;
    [Header("UI controls")]
    public GameObject turnOrderBar;
    public GameObject endTurnButton;
    [Header("Managers")]
    public TokenManager tokenManager;
    public InitiativeManager initiativeManager;
    public DnDFusionBattleCombat Network { get; private set; }
    public bool HasSharedSession => Network != null || DnDFusionSession.Current != null && DnDFusionSession.Current.Connected;
    public int RoundNumber => initiativeManager == null ? 0 : initiativeManager.RoundNumber;
    private Button[] existingEndCombatButtons = Array.Empty<Button>();
    private bool IsLocalDM => HasSharedSession ? DnDFusionSession.Current?.Connected == true && DnDFusionSession.Current.IsHost :
        FindFirstObjectByType<RightPanelManager>()?.isDM != false;
    public Button[] FindExistingEndCombatButtons() => gameObject.scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<Button>(true))
        .Where(button => Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Any(i =>
            button.onClick.GetPersistentTarget(i) == this && button.onClick.GetPersistentMethodName(i) == nameof(EndEncounter))).ToArray();
    public void RefreshEndCombatControls()
    {
        foreach (var button in existingEndCombatButtons)
        {
            if (button == null) continue;
            button.gameObject.SetActive(IsLocalDM);
            button.interactable = IsLocalDM && currentState == EncounterState.Active && (!HasSharedSession || Network?.CanEnd == true);
        }
    }

    private void Start()
    {
        if (tokenManager == null) tokenManager = FindFirstObjectByType<TokenManager>();
        if (initiativeManager == null) initiativeManager = FindFirstObjectByType<InitiativeManager>();
        existingEndCombatButtons = FindExistingEndCombatButtons();
        currentState = EncounterState.Inactive; ApplyStateVisuals();
        if (DnDFusionSession.Current != null && DnDFusionSession.Current.Connected)
        {
            Network = GetComponent<DnDFusionBattleCombat>();
            if (Network == null) Network = gameObject.AddComponent<DnDFusionBattleCombat>();
        }
    }
    public void SetState(EncounterState state)
    {
        if (HasSharedSession)
        {
            if (state == EncounterState.Active) Network?.StartCombat();
            else Network?.EndCombat();
            return;
        }
        ApplySharedPhase(state);
    }
    // The network adapter applies only validated host snapshots through this path.
    public void ApplySharedPhase(EncounterState state)
    {
        bool changed = currentState != state; currentState = state;
        ApplyStateVisuals(); if (changed) OnStateChanged?.Invoke(state);
    }
    private void ApplyStateVisuals()
    {
        bool active = currentState == EncounterState.Active;
        if (turnOrderBar != null) turnOrderBar.SetActive(active);
        if (endTurnButton != null) endTurnButton.SetActive(active);
        RefreshEndCombatControls();
    }
    public void StartCombat()
    {
        if (HasSharedSession) { Network?.StartCombat(); return; }
        if (!IsLocalDM) return;
        if (initiativeManager == null || initiativeManager.entries.Count == 0)
        { Debug.LogWarning("Enter initiative for at least one character before starting combat."); return; }
        initiativeManager.SortAndStartCombat(); ApplySharedPhase(EncounterState.Active);
    }
    public void EndTurn()
    {
        if (HasSharedSession) { Network?.EndTurn(); return; }
        if (currentState == EncounterState.Active) initiativeManager?.NextTurn();
    }
    public void EndEncounter()
    {
        if (HasSharedSession) { Network?.EndCombat(); return; }
        if (!IsLocalDM) return;
        ClearTurnOrder(); ApplySharedPhase(EncounterState.Inactive);
    }
    public bool CanMoveToken(CombatToken token, bool isDM)
    {
        // Speed, initiative and current turn never restrict manual token placement.
        return token != null && (isDM || tokenManager != null && tokenManager.CanControl(token.characterId));
    }
    private void Update()
    {
        if (tokenManager != null && tokenManager.suspendSelectionShortcuts) return;
        if (BattleInput.GetKeyDown(KeyCode.Alpha3)) StartCombat();
        if (BattleInput.GetKeyDown(KeyCode.Alpha4)) EndEncounter();
        if (BattleInput.GetKeyDown(KeyCode.Alpha5)) EndTurn();
    }
    private void ClearTurnOrder() => initiativeManager?.ClearAll();
}
