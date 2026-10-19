using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// A RosterManager tárolja a jobb oldali panel karakterlistáját.
/// Ez a "backstage" area: itt vannak a játékosok karakterei és a DM által hozzáadott szörnyek.
/// Innen lehet kihelyezni őket a térképre (TokenManager), és innen tölti az InitiativeManager az adatokat.
/// </summary>
public class RosterManager : MonoBehaviour
{
    // ============================================================
    // ADAT STRUKTÚRA: Egy elem a jobb oldali panel listájában
    // ============================================================

    [Serializable]
    public class RosterEntry
    {
        // A karakter teljes adatlapja (név, HP, AC, portré, ikon, stb.)
        public CharacterData characterData;

        // true = játékos által hozott karakter, false = DM által hozzáadott szörny/NPC
        public bool isPlayerCharacter;

        // true = már ki lett helyezve a térképre legalább egyszer
        // (A UI ezt használhatja pl. színezésre: "már a térképen van")
        public bool isOnMap;

        // Játékos karaktereknél: a tulajdonos netId. Szörnyeknél és NPC-knél: 0
        public uint ownerNetId;
        public string baseName;
        [NonSerialized] public int fusionOwnerPlayerId = -1;
        [NonSerialized] public int fusionRevision;
        [NonSerialized] public int[] fusionControllerPlayerIds = Array.Empty<int>();
    }

    // ============================================================
    // LISTA ÉS ESEMÉNYEK
    // ============================================================

    [Header("Panelen lévő karakterek listája")]
    public List<RosterEntry> roster = new List<RosterEntry>();

    // Esemény: amikor a lista változik (hozzáadás, törlés, isOnMap változás),
    // a jobb oldali panel UI scriptje feliratkozhat erre és frissíti a megjelenítést.
    public event Action OnRosterChanged;
    private bool wasSharedSession, sharedHost;

    private DnD.Multiplayer.DnDFusionSession SharedSessionState()
    {
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (session != null && session.Connected)
        {
            wasSharedSession = true;
            sharedHost = session.IsHost;
        }
        return session;
    }

    // ============================================================
    // UNITY ÉLETCIKLUS
    // ============================================================

    void Start()
    {
        // Sample entries are initialized only for an offline scene.
        // Online roster state is supplied by the host.
        if (SharedSessionState()?.Connected == true) return;
        CharacterData goblin = new CharacterData();
        goblin.id = "goblin-test-1";
        goblin.characterName = "Test Goblin";
        goblin.hp = 7;
        goblin.ac = 15;
        AddMonster(goblin);
        Debug.Log("[RosterManager] Offline sample roster initialized.");
    }

    // ============================================================
    // JÁTÉKOS KARAKTER HOZZÁADÁSA (automatikus)
    // ============================================================

    /// <summary>
    /// Egy játékos karakterének hozzáadása a rosterhez.
    /// Ezt általában a networking réteg hívja, amikor egy játékos csatlakozik a játékhoz.
    /// </summary>
    /// <param name="data">A karakter CharacterData-ja</param>
    /// <param name="ownerNetId">Kompatibilitási hálózati azonosító; az aktív tulajdonost a Fusion-azonosító jelöli.</param>
    public void AddPlayerCharacter(CharacterData data, uint ownerNetId)
    {
        // Ellenőrzés: ne legyen már ugyanezzel az ID-val a listában
        if (EntryExists(data.id))
        {
            Debug.LogWarning($"[RosterManager] A karakter már szerepel a rosterben: {data.characterName} (ID: {data.id})");
            return;
        }

        RosterEntry entry = new RosterEntry
        {
            characterData = data,
            isPlayerCharacter = true,
            isOnMap = false,
            ownerNetId = ownerNetId
        };

        roster.Add(entry);
        NotifyChange();

        Debug.Log($"[RosterManager] Játékos karakter hozzáadva: {data.characterName} (ID: {data.id})");
    }

    // ============================================================
    // SZÖRNY / NPC HOZZÁADÁSA (DM hívja meg)
    // ============================================================

    /// <summary>
    /// Egy szörny vagy NPC hozzáadása a rosterhez.
    /// Ezt a DM hívja meg, amikor a bestiary keresőből kiválaszt egy lényt,
    /// vagy amikor manuálisan létrehoz egy NPC-t.
    /// 
    /// Az egyes példányokat egyedi CharacterData.id különbözteti meg,
    /// azonos nevű lények esetén is.
    /// </summary>
    public void AddMonster(CharacterData data, string baseName = null)
    {
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (session != null && session.Connected)
        {
            if (!session.IsHost) return;
            var tokens = FindFirstObjectByType<DnD.Multiplayer.DnDFusionBattleTokens>();
            try
            {
                DnD.Multiplayer.DnDFusionBattleTokens.CopyNpc(data);
                if (tokens == null || !tokens.Ready || !tokens.CanAddNpc(data.id))
                    throw new InvalidOperationException("Shared NPC controls are not ready or the battle's NPC limit has been reached.");
            }
            catch (Exception error) { Debug.LogWarning("[DnD Fusion] " + error.Message, this); return; }
        }
        if (EntryExists(data.id)) return;

        RosterEntry entry = new RosterEntry
        {
            characterData = data,
            isPlayerCharacter = false,
            isOnMap = false,
            ownerNetId = 0,
            baseName = baseName ?? data.characterName  // Ha nincs megadva, a jelenlegi név lesz az alap
        };

        roster.Add(entry);

        // A lista változása után frissül a példányok számozása.
        RenumberMonsters();

        NotifyChange();

        Debug.Log($"[RosterManager] Szörny hozzáadva: {data.characterName} (ID: {data.id})");
    }
    // ============================================================
    // ROSTER VISIBILITY AND REMOVAL
    // ============================================================

    /// <summary>
    /// Players see all player characters and only NPCs assigned to them.
    /// The full shared model remains available to map tokens and combat synchronization.
    /// </summary>
    public bool CanShowInRoster(RosterEntry entry)
    {
        if (entry?.characterData == null) return false;
        var session = SharedSessionState();
        // A disconnected client must not expose the DM's hidden roster while returning to the menu.
        if (session == null || !session.Connected) return !wasSharedSession || sharedHost || entry.isPlayerCharacter;
        return session.IsHost || entry.isPlayerCharacter ||
            DnD.Multiplayer.BattleTokenAuthority.CanControl(entry, session.LocalPlayerId, false);
    }

    public bool CanRemoveEntry(string characterId)
    {
        var entry = FindEntry(characterId);
        if (entry?.characterData == null) return false;
        var session = SharedSessionState();
        if (session == null || !session.Connected) return !wasSharedSession;
        if (session.IsHost) return true;
        return entry.isPlayerCharacter && session.LocalPlayerId >= 0 &&
            DnD.Multiplayer.BattleTokenAuthority.CanControl(entry, session.LocalPlayerId, false);
    }

    public async Task<string> RemoveEntryAsync(string characterId)
    {
        if (!CanRemoveEntry(characterId))
            throw new InvalidOperationException("You do not have permission to remove this roster entry.");
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (session != null && session.Connected && FindEntry(characterId)?.isPlayerCharacter == true)
        {
            var network = FindFirstObjectByType<DnD.Multiplayer.DnDFusionBattleCharacters>();
            if (network == null) throw new InvalidOperationException("Waiting for shared character controls.");
            return await network.RemoveAsync(characterId);
        }
        if (!RemoveEntry(characterId)) throw new InvalidOperationException("The roster entry could not be removed.");
        return "Character removed from the roster. Saved character files were kept.";
    }

    /// <summary>Removes offline entries or host-owned NPCs. Online player removal uses the character authority.</summary>
    public bool RemoveEntry(string characterId)
    {
        if (!CanRemoveEntry(characterId)) return false;
        var entry = FindEntry(characterId);
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (session != null && session.Connected)
        {
            if (!session.IsHost || entry.isPlayerCharacter) return false;
            FindFirstObjectByType<DnD.Multiplayer.DnDFusionBattleTokens>()?.RemoveRosterToken(characterId);
        }
        RemoveLocalEntry(entry);
        return true;
    }

    // Called only after the shared character adapter accepts a revisioned removal.
    public void ApplySharedPlayerRemoval(string characterId)
    {
        var entry = FindEntry(characterId);
        if (entry == null || !entry.isPlayerCharacter) return;
        RemoveLocalEntry(entry);
        FindFirstObjectByType<RightPanelManager>()?.RefreshCharacterViews();
        FindFirstObjectByType<QuickInfoPanel>()?.ForceRefresh();
    }

    private void RemoveLocalEntry(RosterEntry entry)
    {
        string characterId = entry.characterData.id;
        FindFirstObjectByType<TokenManager>()?.ApplySharedRemoval(characterId);
        FindFirstObjectByType<InitiativeManager>()?.RemoveEntry(characterId);
        if (CharacterSelectionManager.Instance?.SelectedCharacterId == characterId)
            CharacterSelectionManager.Instance.Deselect();
        roster.Remove(entry);
        if (!entry.isPlayerCharacter) RenumberMonsters();
        NotifyChange();
        Debug.Log($"[RosterManager] Removed from the roster: {entry.characterData.characterName}");
    }

    // ============================================================
    // TÉRKÉP ÁLLAPOT JELZÉS
    // ============================================================

    /// <summary>
    /// Jelzi, hogy ez a karakter ki lett helyezve a térképre (TokenManager hívja).
    /// A UI ezt felhasználhatja pl. egy kis ikon megjelenítésére: "már a térképen van".
    /// </summary>
    public void MarkAsOnMap(string characterId)
    {
        RosterEntry entry = FindEntry(characterId);
        if (entry != null && !entry.isOnMap)
        {
            entry.isOnMap = true;
            NotifyChange();
        }
    }

    /// <summary>
    /// Jelzi, hogy ez a karakter tokenje eltávolításra került a térképről.
    /// </summary>
    public void MarkAsOffMap(string characterId)
    {
        RosterEntry entry = FindEntry(characterId);
        if (entry != null && entry.isOnMap)
        {
            entry.isOnMap = false;
            NotifyChange();
        }
    }

    // ============================================================
    // LEKÉRDEZŐ METÓDUSOK (más scriptek használják)
    // ============================================================

    /// <summary>
    /// Visszaadja egy adott ID-jú karakter CharacterData-ját.
    /// </summary>
    public CharacterData GetCharacterData(string characterId)
    {
        RosterEntry entry = FindEntry(characterId);
        return entry?.characterData;
    }

    /// <summary>
    /// Megnézi, hogy egy karakter szerepel-e a rosterben.
    /// </summary>
    public bool IsInRoster(string characterId)
    {
        return EntryExists(characterId);
    }

    /// <summary>
    /// Visszaadja az összes játékos karaktert a rosterből.
    /// </summary>
    public List<RosterEntry> GetAllPlayerCharacters()
    {
        return roster.FindAll(r => r.isPlayerCharacter);
    }

    /// <summary>
    /// Visszaadja az összes szörnyet/NPC-t a rosterből.
    /// </summary>
    public List<RosterEntry> GetAllMonsters()
    {
        return roster.FindAll(r => !r.isPlayerCharacter);
    }

    /// <summary>
    /// Visszaadja az aktuális roster listát (másolat, így nem tudod véletlenül módosítani kívülről).
    /// </summary>
    public List<RosterEntry> GetRoster()
    {
        return new List<RosterEntry>(roster);
    }

    // ============================================================
    // BELSŐ SEGÉDFÜGGVÉNYEK
    // ============================================================

    bool EntryExists(string characterId)
    {
        return roster.Exists(r => r.characterData.id == characterId);
    }

    RosterEntry FindEntry(string characterId)
    {
        return roster.Find(r => r.characterData.id == characterId);
    }

    public void NotifyCharacterChanged(string characterId)
    { if (IsInRoster(characterId)) NotifyChange(); }

    // Client projection of host-owned NPC data. Never writes a local character save.
    public void ApplySharedNpc(DnD.Multiplayer.DnDFusionBattleTokens.NpcRecord record)
    {
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (record == null || session == null || !session.Connected || session.IsHost) return;
        var entry = FindEntry(record.id);
        if (entry != null && entry.isPlayerCharacter)
            throw new InvalidOperationException("An NPC record conflicts with a shared player character.");
        if (record.removed)
        {
            if (entry == null) return;
            FindFirstObjectByType<TokenManager>()?.ApplySharedRemoval(record.id);
            FindFirstObjectByType<InitiativeManager>()?.RemoveEntry(record.id);
            if (CharacterSelectionManager.Instance?.SelectedCharacterId == record.id) CharacterSelectionManager.Instance.Deselect();
            roster.Remove(entry);
        }
        else
        {
            if (entry == null)
            {
                entry = new RosterEntry { characterData = record.character, isPlayerCharacter = false };
                roster.Add(entry);
            }
            else JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(record.character), entry.characterData);
            entry.baseName = record.baseName;
            entry.fusionControllerPlayerIds = DnD.Multiplayer.BattleNpcControlRules.CopyReceived(record.controllerPlayerIds);
            var tokenManager = FindFirstObjectByType<TokenManager>();
            if (CharacterSelectionManager.Instance?.SelectedCharacterId == record.id && tokenManager != null && !tokenManager.CanControl(record.id))
                tokenManager.SetPendingRosterPlacement(null);
            FindFirstObjectByType<TokenManager>()?.FindTokenByCharacterId(record.id)?.RefreshIcon();
            foreach (var panel in FindObjectsByType<DetailsPanel>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                panel.RefreshSharedCharacter(entry.characterData);
        }
        NotifyChange();
        FindFirstObjectByType<RightPanelManager>()?.RefreshCharacterViews();
        FindFirstObjectByType<QuickInfoPanel>()?.ForceRefresh();
    }

    void NotifyChange()
    {
        OnRosterChanged?.Invoke();
    }
    void RenumberMonsters()
    {
        // 1. pass: megszámoljuk, hány van minden baseName-ből (csak szörnyek!)
        var counts = new Dictionary<string, int>();

        foreach (var entry in roster)
        {
            if (entry.isPlayerCharacter) continue;
            if (string.IsNullOrEmpty(entry.baseName)) continue;

            if (!counts.ContainsKey(entry.baseName))
                counts[entry.baseName] = 0;
            counts[entry.baseName]++;
        }

        // 2. pass: számozás kiosztása roster sorrendben
        var currentNumbers = new Dictionary<string, int>();

        foreach (var entry in roster)
        {
            if (entry.isPlayerCharacter) continue;
            if (string.IsNullOrEmpty(entry.baseName)) continue;

            string baseName = entry.baseName;
            int totalCount = counts[baseName];

            if (totalCount == 1)
            {
                // Egyedül van: nincs szám → "Goblin"
                entry.characterData.characterName = baseName;
            }
            else
            {
                // Több is van: számozás 1-től → "Goblin 1", "Goblin 2"
                if (!currentNumbers.ContainsKey(baseName))
                    currentNumbers[baseName] = 0;
                currentNumbers[baseName]++;

                entry.characterData.characterName = baseName + " " + currentNumbers[baseName];
            }
        }
    }
}
