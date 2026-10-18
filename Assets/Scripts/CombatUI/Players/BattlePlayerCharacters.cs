using System;
using System.Threading.Tasks;
using DnD.Multiplayer;
using UnityEngine;

public sealed class BattlePlayerCharacters : MonoBehaviour
{
    public RosterManager roster;
    public RightPanelManager rightPanel;
    public TokenManager tokenManager;
    public BattlePlayerPicker picker;
    public BattlePlayerEditor editor;
    private BattlePlayerStore store;
    private DnDFusionBattleCharacters network;
    public BattlePlayerStore Store => store ?? (store = new BattlePlayerStore(Application.persistentDataPath));
    public bool IsNetworkSession => network != null || (DnDFusionSession.Current != null && DnDFusionSession.Current.Connected);
    public bool SharedCharactersReady => !IsNetworkSession || (network != null && network.Ready);
    public bool CanChooseCharacter => IsNetworkSession || rightPanel == null || rightPanel.isDM;
    public DnDFusionBattleCharacters Network => network;

    private void Start()
    {
        if (DnDFusionSession.Current != null && DnDFusionSession.Current.Connected)
        {
            rightPanel?.ApplyNetworkRole(DnDFusionSession.Current.IsHost);
            network = GetComponent<DnDFusionBattleCharacters>();
            if (network == null) network = gameObject.AddComponent<DnDFusionBattleCharacters>();
        }
    }
    public RosterManager.RosterEntry Entry(CharacterData character)
    {
        if (character == null || roster == null) return null;
        return roster.GetRoster().Find(e => e != null && ReferenceEquals(e.characterData, character));
    }
    public bool IsPlayer(CharacterData character) => Entry(character)?.isPlayerCharacter == true;
    public bool CanViewStats(CharacterData character)
    {
        if (character == null) return false;
        if (!IsNetworkSession) return true;
        var session = DnDFusionSession.Current;
        if (session == null || !session.Connected) return false;
        // The host-supplied roster ownership/controller list is also the read rule.
        // NPC control grants allow reading, without granting character editing.
        return BattleTokenAuthority.CanControl(Entry(character), session.LocalPlayerId, session.IsHost);
    }
    public static bool CanViewCurrent(CharacterData character)
    {
        if (character == null) return false;
        var players = FindFirstObjectByType<BattlePlayerCharacters>();
        if (players != null) return players.CanViewStats(character);
        var session = DnDFusionSession.Current;
        // During online scene initialization, clients must not briefly expose stats.
        return session == null || !session.Connected || session.IsHost;
    }
    public bool CanEdit(CharacterData character)
    {
        if (character == null) return false;
        if (!IsNetworkSession) return true;
        if (IsPlayer(character)) return network != null && network.CanEdit(character.id);
        return DnDFusionSession.Current != null && DnDFusionSession.Current.Connected && DnDFusionSession.Current.IsHost;
    }
    public static bool CanEditCurrent(CharacterData character)
    {
        var players = FindFirstObjectByType<BattlePlayerCharacters>();
        if (players != null) return players.CanEdit(character);
        var session = DnDFusionSession.Current;
        return character != null && (session == null || !session.Connected || session.IsHost);
    }
    public int Revision(CharacterData character) => network == null || character == null ? 0 : network.Revision(character.id);
    public string OwnerName(CharacterData character) => network == null || character == null ? "" : network.OwnerName(character.id);
    public void ShowPicker() { if (CanChooseCharacter) picker?.Show(); }
    public async Task<string> AddAsync(string id)
    {
        if (IsNetworkSession)
        {
            if (network == null) throw new InvalidOperationException("Waiting for shared character controls. Please try again shortly.");
            var message = await network.ImportAsync(id);
            rightPanel?.SwitchView(RightPanelManager.PanelView.Setup);
            return message;
        }
        if (!Add(id, out string result)) throw new InvalidOperationException(result);
        return result;
    }
    public bool Add(string id, out string message)
    {
        try
        {
            if (IsNetworkSession) throw new InvalidOperationException("Use the shared character picker to import this character.");
            if (roster == null || (rightPanel != null && !rightPanel.isDM)) throw new InvalidOperationException("Player characters can currently be added by the local DM.");
            if (roster.IsInRoster(id)) throw new InvalidOperationException("This character is already in the roster.");
            var character = Store.Load(id);
            roster.AddPlayerCharacter(character, 0);
            rightPanel?.SwitchView(RightPanelManager.PanelView.Setup);
            CharacterSelectionManager.Instance?.Select(character.id);
            tokenManager?.SetPendingRosterPlacement(character.id);
            message = "Added " + character.characterName + ". Click the map to place the token."; return true;
        }
        catch (Exception error) { message = error.Message; return false; }
    }
    public bool Save(CharacterData character, out string message)
    {
        try
        {
            if (IsNetworkSession) throw new InvalidOperationException("Use the shared Save character action.");
            if (!IsPlayer(character)) throw new InvalidOperationException("Save character is available for player roster entries only.");
            Store.SaveCombatChanges(character);
            RefreshViews(character);
            message = "Saved to the original character: " + character.characterName + "."; return true;
        }
        catch (Exception error) { message = "Unable to save character: " + error.Message; return false; }
    }
    public async Task<string> SaveAsync(CharacterData character)
    {
        await FlushCombatEditsAsync(character);
        return await SaveDraftAsync(character, character, null, null, Revision(character));
    }
    public Task FlushCombatEditsAsync(CharacterData character) => network == null || character == null ?
        Task.CompletedTask : network.WaitForCombatEditsAsync(character.id);
    public bool CombatEditBusy(CharacterData character) => character != null && network != null && network.IsBusy(character.id);
    public async Task<string> ChangeCombatValueAsync(CharacterData character, string field, int value, int expected, bool damage = false)
    {
        if (!CanViewStats(character) || !CanEdit(character) || Entry(character) == null)
            throw new InvalidOperationException("You do not have permission to edit this character.");
        if (IsNetworkSession && IsPlayer(character))
        {
            if (network == null) throw new InvalidOperationException("Waiting for shared character controls.");
            return await network.CombatValueAsync(character.id, field, value, expected, damage);
        }
        // NPC editing stays DM-only. Existing NPC snapshots carry the changed values.
        if (damage) BattleCombatValues.Damage(character, value);
        else BattleCombatValues.Set(character, field, value, expected);
        RefreshViews(character);
        foreach (var panel in FindObjectsByType<DetailsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            panel.RefreshSharedCharacter(character);
        return IsPlayer(character) ? "Combat value updated. Use Save character to update the original file." : "NPC combat value updated.";
    }
    public async Task<string> SaveDraftAsync(CharacterData live, CharacterData edited, string portrait, string icon, int expectedRevision)
    {
        if (!IsPlayer(live) || !CanEdit(live)) throw new InvalidOperationException("You do not have permission to save this character.");
        if (edited == null || edited.id != live.id) throw new InvalidOperationException("The character ID cannot be changed.");
        if (IsNetworkSession)
        {
            if (network == null) throw new InvalidOperationException("Shared character controls are unavailable.");
            await FlushCombatEditsAsync(live);
            return await network.SaveAsync(edited, expectedRevision, portrait, icon);
        }
        Store.SaveCharacter(edited, portrait, icon);
        if (!ReferenceEquals(edited, live)) JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(edited), live);
        RefreshViews(live);
        return "Saved to the original character: " + live.characterName + ".";
    }
    public void RefreshViews(CharacterData character)
    {
        roster?.NotifyCharacterChanged(character.id);
        rightPanel?.RefreshCharacterViews();
        tokenManager?.FindTokenByCharacterId(character.id)?.RefreshIcon();
        rightPanel?.initiativeManager?.RefreshCharacterInfo(character);
        FindFirstObjectByType<QuickInfoPanel>()?.ForceRefresh();
    }
}
