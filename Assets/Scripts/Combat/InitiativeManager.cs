using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using DnD.Multiplayer;

public class InitiativeManager : MonoBehaviour
{
    [Serializable]
    public class InitiativeEntry
    {
        public string characterId, displayName;
        public int initiativeValue;
        public bool isPlayerCharacter;
        public uint ownerNetId;
        public string tokenImagePath = "";
        public InitiativeEntry(string id, string name, bool isPlayer, uint ownerId)
        { characterId = id; displayName = name; isPlayerCharacter = isPlayer; ownerNetId = ownerId; }
    }
    public List<InitiativeEntry> entries = new List<InitiativeEntry>();
    public int currentTurnIndex;
    public CombatManager combatManager;
    public int RoundNumber { get; private set; }
    public event Action OnTurnOrderChanged;
    public event Action OnCurrentTurnChanged;
    private void Start() { if (combatManager == null) combatManager = FindFirstObjectByType<CombatManager>(); }
    private bool Shared => combatManager != null && combatManager.HasSharedSession ||
        DnDFusionSession.Current != null && DnDFusionSession.Current.Connected;
    private DnDFusionBattleCombat Network => combatManager != null ? combatManager.Network : FindFirstObjectByType<CombatManager>()?.Network;
    private void Changed() { OnTurnOrderChanged?.Invoke(); OnCurrentTurnChanged?.Invoke(); }
    public void AddPlayerCharacter(string characterId, string displayName, uint ownerNetId)
    { Add(characterId, displayName, true, ownerNetId); }
    public void AddMonster(string characterId, string displayName)
    { Add(characterId, displayName, false, 0); }
    private void Add(string id, string name, bool player, uint owner)
    {
        if (entries.Exists(e => e.characterId == id)) return;
        if (Shared) { Network?.SetInitiative(id, 0); return; }
        entries.Add(new InitiativeEntry(id, name, player, owner)); RefreshCharacterInfo(CharacterDataProvider.GetCharacterData(id)); Changed();
    }
    public void RefreshCharacterInfo(CharacterData character)
    {
        if (character == null) return;
        var entry = entries.Find(e => e.characterId == character.id); if (entry == null) return;
        entry.displayName = character.characterName; entry.tokenImagePath = character.tokenImagePath;
        OnTurnOrderChanged?.Invoke();
    }
    public void SetInitiativeValue(string characterId, int value)
    {
        if (Shared) { Network?.SetInitiative(characterId, value); return; }
        var entry = entries.Find(e => e.characterId == characterId); if (entry == null) return;
        string current = GetCurrentTurnEntry()?.characterId; entry.initiativeValue = value;
        entries = entries.OrderByDescending(e => e.initiativeValue).ToList();
        currentTurnIndex = Mathf.Max(0, entries.FindIndex(e => e.characterId == current)); Changed();
    }
    public void AddEntryDuringCombat(string characterId, string displayName, bool isPlayer, uint ownerNetId, int initiativeValue)
    {
        if (Shared) { Network?.SetInitiative(characterId, initiativeValue); return; }
        string current = GetCurrentTurnEntry()?.characterId;
        var data = CharacterDataProvider.GetCharacterData(characterId);
        entries.RemoveAll(e => e.characterId == characterId);
        entries.Add(new InitiativeEntry(characterId, displayName, isPlayer, ownerNetId)
        { initiativeValue = initiativeValue, tokenImagePath = data?.tokenImagePath ?? "" });
        entries = entries.OrderByDescending(e => e.initiativeValue).ToList();
        currentTurnIndex = Mathf.Max(0, entries.FindIndex(e => e.characterId == current)); Changed();
    }
    public void RemoveEntry(string characterId)
    {
        if (Shared)
        {
            // Shared NPC removal is also received by clients; only the host may
            // mutate order. The next combat snapshot supplies the exact successor.
            if (DnDFusionSession.Current?.IsHost == true) Network?.RemoveEntry(characterId);
            return;
        }
        int removed = entries.FindIndex(e => e.characterId == characterId); if (removed < 0) return;
        entries.RemoveAt(removed);
        if (removed < currentTurnIndex) currentTurnIndex--;
        if (currentTurnIndex >= entries.Count) currentTurnIndex = 0;
        if (entries.Count == 0) RoundNumber = 0;
        Changed();
    }
    public void SortAndStartCombat()
    {
        if (Shared) { Network?.StartCombat(); return; }
        entries = entries.OrderByDescending(e => e.initiativeValue).ToList();
        currentTurnIndex = 0; RoundNumber = entries.Count == 0 ? 0 : 1; Changed();
    }
    public void NextTurn()
    {
        if (Shared) { Network?.EndTurn(); return; }
        if (entries.Count == 0) return;
        currentTurnIndex++;
        if (currentTurnIndex >= entries.Count) { currentTurnIndex = 0; RoundNumber++; }
        OnCurrentTurnChanged?.Invoke();
    }
    public InitiativeEntry GetCurrentTurnEntry() => currentTurnIndex >= 0 && currentTurnIndex < entries.Count ? entries[currentTurnIndex] : null;
    public bool IsCurrentTurn(string characterId) => GetCurrentTurnEntry()?.characterId == characterId;
    public void ClearAll()
    {
        if (Shared) { if (DnDFusionSession.Current?.IsHost == true) Network?.ClearInitiatives(); return; }
        entries.Clear(); currentTurnIndex = 0; RoundNumber = 0; Changed();
    }
    public void ApplySharedCombat(SharedCombatState snapshot, RosterManager roster)
    {
        BattleCombatAuthority.Validate(snapshot);
        entries = snapshot.entries.Select(row =>
        {
            var record = roster.GetRoster().Find(e => e?.characterData?.id == row.id);
            var data = record?.characterData;
            return new InitiativeEntry(row.id, data?.characterName ?? "Waiting for character…", record?.isPlayerCharacter == true, record?.ownerNetId ?? 0)
            { initiativeValue = row.initiative, tokenImagePath = data?.tokenImagePath ?? "" };
        }).ToList();
        currentTurnIndex = snapshot.phase == BattleCombatAuthority.Active ? entries.FindIndex(e => e.characterId == snapshot.currentId) : -1;
        RoundNumber = snapshot.round; Changed();
    }
}
