using System;
using UnityEngine;

/// <summary>
/// Központi karakter kiválasztás kezelő.
/// Bárhol a projektben meghívható: CharacterSelectionManager.Instance.Select(characterId);
/// Az OnSelectionChanged event minden feliratkozott panelt értesít.
/// 
/// FONTOS: Csak string characterId-t tárol, nem CharacterData referenciát.
/// Az adatokat minden feliratkozó a RosterManager-ből kérdezi le.
/// </summary>
public class CharacterSelectionManager : MonoBehaviour
{
    public static CharacterSelectionManager Instance { get; private set; }

    public string SelectedCharacterId { get; private set; }
    public event Action<string> OnSelectionChanged;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Karakter kiválasztása ID alapján. Minden feliratkozott listener értesítést kap.
    /// Ha ugyanez az ID már ki van jelölve, nem történik semmi (nem duplikál eventet).
    /// </summary>
    public void Select(string characterId)
    {
        if (SelectedCharacterId == characterId) return;
        
        SelectedCharacterId = characterId;
        OnSelectionChanged?.Invoke(characterId);
        Debug.Log($"[CharacterSelectionManager] Kiválasztva: {characterId ?? "null"}");
    }

    /// <summary>
    /// Kiválasztás törlése. Minden panel deselectálódik.
    /// </summary>
    public void Deselect()
    {
        if (SelectedCharacterId == null) return;
        
        SelectedCharacterId = null;
        OnSelectionChanged?.Invoke(null);
        Debug.Log("[CharacterSelectionManager] Kiválasztás törölve.");
    }
}