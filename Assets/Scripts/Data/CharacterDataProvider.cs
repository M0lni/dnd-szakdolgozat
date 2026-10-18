using UnityEngine;

public static class CharacterDataProvider
{
    public static CharacterData GetCharacterData(string characterId)
    {
        if (string.IsNullOrEmpty(characterId)) return null;
        // Battle views share the roster's live instance, including unsaved combat edits.
        var roster = Object.FindFirstObjectByType<RosterManager>();
        var live = roster == null ? null : roster.GetCharacterData(characterId);
        if (live != null) return live;
        return CharacterManager.Instance == null ? null : CharacterManager.Instance.LoadCharacter(characterId);
    }
}
