using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CharacterListUI : MonoBehaviour
{
    [Header("Lista elemek")]
    [SerializeField] private Transform contentParent;
    [SerializeField] private GameObject characterRowPrefab;

    [Header("Keresés és szűrés")]
    [SerializeField] private TMP_InputField searchInput;
    [SerializeField] private TMP_Dropdown classDropdown;
    [SerializeField] private TMP_Dropdown raceDropdown;
    [SerializeField] private TMP_InputField levelInput;
    [SerializeField] private Button searchButton;

    [Header("Scene nevek (Edit-hez)")]
    [SerializeField] private string characterSheetSceneName = "CharacterSheet";

    private List<CharacterData> allCharacters = new List<CharacterData>();
    private List<GameObject> spawnedRows = new List<GameObject>();

    void Start()
    {
        searchButton.onClick.AddListener(OnSearchClicked);
        SetupDropdowns();
        RefreshList();
    }

    void SetupDropdowns()
    {
        classDropdown.ClearOptions();
        classDropdown.AddOptions(new List<string> { "All", "Fighter", "Wizard", "Rogue", "Cleric", "Barbarian", "Paladin", "Ranger", "Sorcerer", "Warlock", "Bard", "Druid", "Monk" });

        raceDropdown.ClearOptions();
        raceDropdown.AddOptions(new List<string> { "All", "Human", "Elf", "Dwarf", "Halfling", "Half-Elf", "Half-Orc", "Tiefling", "Dragonborn", "Gnome", "Goliath" });
    }

    public void RefreshList()
    {
        foreach (var row in spawnedRows)
            Destroy(row);
        spawnedRows.Clear();

        allCharacters = CharacterManager.Instance.GetAllCharacters();
        DisplayCharacters(allCharacters);
    }

    void DisplayCharacters(List<CharacterData> characters)
    {
        foreach (var character in characters)
        {
            GameObject rowObj = Instantiate(characterRowPrefab, contentParent);
            spawnedRows.Add(rowObj);

            CharacterRowUI rowUI = rowObj.GetComponent<CharacterRowUI>();
            if (rowUI != null)
            {
                rowUI.Setup(character, OnEditCharacter, OnDeleteCharacter);
            }
        }
    }

    void OnSearchClicked()
    {
        string searchText = searchInput.text.ToLower();
        string selectedClass = classDropdown.options[classDropdown.value].text;
        string selectedRace = raceDropdown.options[raceDropdown.value].text;
        string levelText = levelInput.text;

        var filtered = allCharacters.Where(c =>
        {
            bool nameMatch = string.IsNullOrEmpty(searchText) || 
                            c.characterName.ToLower().Contains(searchText);
            bool classMatch = selectedClass == "All" || c.characterClass == selectedClass;
            bool raceMatch = selectedRace == "All" || c.race == selectedRace;
            
            bool levelMatch = true;
            if (!string.IsNullOrEmpty(levelText) && int.TryParse(levelText, out int targetLevel))
                levelMatch = c.level == targetLevel;

            return nameMatch && classMatch && raceMatch && levelMatch;
        }).ToList();

        foreach (var row in spawnedRows)
            Destroy(row);
        spawnedRows.Clear();

        DisplayCharacters(filtered);
    }

    void OnEditCharacter(CharacterData character)
    {
        PlayerPrefs.SetString("SelectedCharacterId", character.id);
        UnityEngine.SceneManagement.SceneManager.LoadScene(characterSheetSceneName);
    }

    void OnDeleteCharacter(CharacterData character)
    {
        CharacterManager.Instance.DeleteCharacter(character.id);
        RefreshList();
    }
}