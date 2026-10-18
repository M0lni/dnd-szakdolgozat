using System.IO;
using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CharacterSheetUI : MonoBehaviour
{
    [Header("Alap adatok")]
    [SerializeField] private TMP_InputField nameInput;
    [SerializeField] private TMP_InputField classInput;
    [SerializeField] private TMP_InputField levelInput;
    [SerializeField] private TMP_InputField raceInput;
    [SerializeField] private TMP_InputField alignmentInput;
    [SerializeField] private TMP_InputField backgroundInput;

    [Header("Harcértékek")]
    [SerializeField] private TMP_InputField hpInput;
    [SerializeField] private TMP_InputField acInput;
    [SerializeField] private TMP_InputField speedInput;
    [SerializeField] private TMP_InputField proficiencyInput;

    [Header("Ability Score-ok (sorban: STR, DEX, CON, INT, WIS, CHA)")]
    [SerializeField] private TMP_InputField[] abilityInputs = new TMP_InputField[6];
    [SerializeField] private TextMeshProUGUI[] modifierTexts = new TextMeshProUGUI[6];

    [Header("Saving Throws (sorban: STR, DEX, CON, INT, WIS, CHA)")]
    [SerializeField] private Toggle[] savingThrowToggles = new Toggle[6];
    [SerializeField] private TextMeshProUGUI[] savingThrowValueTexts = new TextMeshProUGUI[6];

    [Header("Saving Throw Színek")]
    [SerializeField] private Color savingThrowNormalColor = new Color(0.5f, 0.5f, 0.5f, 1f);
    [SerializeField] private Color savingThrowProficientColor = new Color(1f, 0.84f, 0f, 1f);

    [Header("Skills (sorban: Acrobatics, Animal Handling, Arcana, Athletics, Deception, History, Insight, Intimidation, Investigation, Medicine, Nature, Perception, Performance, Persuasion, Religion, Sleight of Hand, Stealth, Survival)")]
    [SerializeField] private Toggle[] skillToggles = new Toggle[18];
    [SerializeField] private TextMeshProUGUI[] skillValueTexts = new TextMeshProUGUI[18];

    [Header("Portré")]
    [SerializeField] private Image portraitImage;
    [SerializeField] private Button loadPortraitButton;

    [Header("Ikon (térképtoken)")]
    [SerializeField] private Image iconImage;
    [SerializeField] private Button loadIconButton;

    [Header("Művelet gombok")]
    [SerializeField] private Button saveButton;
    [SerializeField] private Button newButton;

    [Header("Battle editor integration")]
    public bool battleEditing;
    public System.Func<CharacterData, string, string, bool> BattleSaveRequested;
    public Button MainSaveButton => saveButton;
    public Button MainNewButton => newButton;
    public string PendingPortraitPath => pendingPortraitPath;
    public string PendingIconPath => pendingIconPath;
    private CharacterData currentCharacter;
    public CharacterData CurrentCharacter => currentCharacter;
    public event System.Action<CharacterData> CurrentCharacterChanged;
    public event System.Func<bool> CanSaveRequested;
    private string pendingPortraitPath = "";
    private string pendingIconPath = "";
    private Sprite loadedPortraitSprite;
    private Sprite loadedIconSprite;

    private readonly int[] skillToAbilityMapping = new int[]
    {
        1, 4, 3, 0, 5, 3, 4, 5, 3, 4, 3, 4, 5, 5, 3, 1, 1, 4
    };

    void Start()
    {
        // 1. ELOSZÖR: minden eseményt bekötünk
        saveButton.onClick.AddListener(OnSaveClicked);
        newButton.onClick.AddListener(OnNewClicked);
        loadPortraitButton.onClick.AddListener(OnLoadPortraitClicked);
        loadIconButton.onClick.AddListener(OnLoadIconClicked);

        for (int i = 0; i < abilityInputs.Length; i++)
        {
            int index = i;
            abilityInputs[i].onEndEdit.AddListener((value) => OnAbilityChanged(index));
        }

        proficiencyInput.onEndEdit.AddListener((value) => OnProficiencyChanged());

        for (int i = 0; i < savingThrowToggles.Length; i++)
        {
            int index = i;
            savingThrowToggles[i].onValueChanged.AddListener((isOn) => OnSavingThrowToggled(index, isOn));
        }

        for (int i = 0; i < skillToggles.Length; i++)
        {
            int index = i;
            skillToggles[i].onValueChanged.AddListener((isOn) => OnSkillToggled(index, isOn));
        }

        if (battleEditing) return; // The battle adapter supplies the selected roster character.

        // 2. UTÁNA: betöltjük a karaktert (vagy újat csinálunk)
        if (PlayerPrefs.HasKey("SelectedCharacterId"))
        {
            string id = PlayerPrefs.GetString("SelectedCharacterId");
            CharacterData loaded = CharacterManager.Instance.LoadCharacter(id);
            if (loaded != null)
            {
                LoadCharacterIntoSheet(loaded);
                PlayerPrefs.DeleteKey("SelectedCharacterId");
            }
            else
            {
                CreateNewCharacter();
            }
        }
        else
        {
            CreateNewCharacter();
        }
    }

    public void CreateNewCharacter()
    {
        currentCharacter = new CharacterData();
        pendingPortraitPath = "";
        pendingIconPath = "";
        RefreshUI();
        CurrentCharacterChanged?.Invoke(currentCharacter);
    }

    public void LoadCharacterIntoSheet(CharacterData data)
    {
        if (data == null) throw new System.ArgumentNullException(nameof(data));
        currentCharacter = data;
        pendingPortraitPath = "";
        pendingIconPath = "";
        RefreshUI();
        CurrentCharacterChanged?.Invoke(currentCharacter);
    }

    void RefreshUI()
    {
        nameInput.text = currentCharacter.characterName;
        classInput.text = currentCharacter.characterClass;
        levelInput.text = currentCharacter.level.ToString();
        raceInput.text = currentCharacter.race;
        alignmentInput.text = currentCharacter.alignment;
        backgroundInput.text = currentCharacter.background;

        hpInput.text = currentCharacter.hp.ToString();
        acInput.text = currentCharacter.ac.ToString();
        speedInput.text = currentCharacter.speed.ToString();
        proficiencyInput.text = currentCharacter.proficiencyBonus.ToString();

        for (int i = 0; i < 6; i++)
        {
            abilityInputs[i].text = currentCharacter.abilityScores[i].ToString();
            UpdateModifierText(i);
        }

        for (int i = 0; i < 6; i++)
        {
            if (savingThrowToggles[i] != null)
            {
                savingThrowToggles[i].isOn = currentCharacter.savingThrowProficiencies[i];
                UpdateSavingThrowVisual(i);
            }
        }

        for (int i = 0; i < 18; i++)
        {
            if (skillToggles[i] != null)
            {
                skillToggles[i].isOn = currentCharacter.skillProficiencies[i];
                UpdateSkillVisual(i);
            }
        }

        LoadPortraitFromCharacter();
        LoadIconFromCharacter();
        RefreshImagePermissions();
    }

    void SyncDataFromUI()
    {
        currentCharacter.characterName = nameInput.text;
        currentCharacter.characterClass = classInput.text;
        int.TryParse(levelInput.text, out currentCharacter.level);
        currentCharacter.race = raceInput.text;
        currentCharacter.alignment = alignmentInput.text;
        currentCharacter.background = backgroundInput.text;

        int.TryParse(hpInput.text, out currentCharacter.hp);
        int.TryParse(acInput.text, out currentCharacter.ac);
        int.TryParse(speedInput.text, out currentCharacter.speed);
        int.TryParse(proficiencyInput.text, out currentCharacter.proficiencyBonus);

        for (int i = 0; i < 6; i++)
        {
            int.TryParse(abilityInputs[i].text, out currentCharacter.abilityScores[i]);
        }

        for (int i = 0; i < 6; i++)
        {
            if (savingThrowToggles[i] != null)
                currentCharacter.savingThrowProficiencies[i] = savingThrowToggles[i].isOn;
        }

        for (int i = 0; i < 18; i++)
        {
            if (skillToggles[i] != null)
                currentCharacter.skillProficiencies[i] = skillToggles[i].isOn;
        }
    }

    void OnAbilityChanged(int index)
    {
        if (int.TryParse(abilityInputs[index].text, out int score))
        {
            currentCharacter.abilityScores[index] = score;
            UpdateModifierText(index);
            UpdateAllSavingThrows();
            UpdateAllSkills();
        }
    }

    void OnProficiencyChanged()
    {
        if (int.TryParse(proficiencyInput.text, out int bonus))
        {
            currentCharacter.proficiencyBonus = bonus;
            UpdateAllSavingThrows();
            UpdateAllSkills();
        }
    }

    void UpdateModifierText(int index)
    {
        int mod = currentCharacter.GetModifier(index);
        string text = (mod >= 0 ? "+" : "") + mod;
        if (modifierTexts[index] != null)
            modifierTexts[index].text = text;
    }

    void OnSavingThrowToggled(int index, bool isOn)
    {
        currentCharacter.savingThrowProficiencies[index] = isOn;
        UpdateSavingThrowVisual(index);
    }

    void UpdateSavingThrowVisual(int index)
    {
        bool isProficient = currentCharacter.savingThrowProficiencies[index];

        if (savingThrowToggles[index] != null)
            savingThrowToggles[index].image.color = isProficient ? savingThrowProficientColor : savingThrowNormalColor;

        int baseModifier = currentCharacter.GetModifier(index);
        int totalValue = baseModifier + (isProficient ? currentCharacter.proficiencyBonus : 0);
        string text = (totalValue >= 0 ? "+" : "") + totalValue;

        if (savingThrowValueTexts[index] != null)
            savingThrowValueTexts[index].text = text;
    }

    void UpdateAllSavingThrows()
    {
        for (int i = 0; i < 6; i++)
        {
            UpdateSavingThrowVisual(i);
        }
    }

    void OnSkillToggled(int index, bool isOn)
    {
        currentCharacter.skillProficiencies[index] = isOn;
        UpdateSkillVisual(index);
    }

    void UpdateSkillVisual(int index)
    {
        if (skillValueTexts[index] == null) return;

        int abilityIndex = skillToAbilityMapping[index];
        int modifier = currentCharacter.GetModifier(abilityIndex);
        bool proficient = currentCharacter.skillProficiencies[index];
        int total = modifier + (proficient ? currentCharacter.proficiencyBonus : 0);

        string text = (total >= 0 ? "+" : "") + total;
        skillValueTexts[index].text = text;
    }

    void UpdateAllSkills()
    {
        for (int i = 0; i < 18; i++)
        {
            UpdateSkillVisual(i);
        }
    }

    public void RequestBattleSave() => OnSaveClicked();
    public bool TryCollectBattleEdits(out CharacterData character, out string error)
    {
        character = currentCharacter; error = null;
        if (currentCharacter == null) { error = "No character is selected."; return false; }
        if (CanSaveRequested != null)
            foreach (System.Func<bool> guard in CanSaveRequested.GetInvocationList())
                if (!guard()) { error = "Apply or cancel the open inventory, spell or trait edit first."; return false; }
        if (string.IsNullOrWhiteSpace(nameInput.text)) { error = "Enter a character name."; return false; }
        foreach (var input in new[] { levelInput, hpInput, acInput, speedInput, proficiencyInput })
            if (!int.TryParse(input.text, out _)) { error = "Use whole numbers for level and combat values."; return false; }
        if (abilityInputs.Any(input => !int.TryParse(input.text, out _)))
        { error = "Use whole numbers for the six ability scores."; return false; }
        SyncDataFromUI(); return true;
    }
    void OnSaveClicked()
    {
        if (battleEditing)
        {
            if (!TryCollectBattleEdits(out var character, out string error))
            { if (BattleSaveRequested != null) BattleSaveRequested(null, error, null); return; }
            if (BattleSaveRequested != null && BattleSaveRequested(character, pendingPortraitPath, pendingIconPath))
            { pendingPortraitPath = pendingIconPath = ""; }
            return;
        }
        if (CanSaveRequested != null)
            foreach (System.Func<bool> guard in CanSaveRequested.GetInvocationList())
                if (!guard()) return;
        SyncDataFromUI();

        // A karakter azonosítója a képek mentése előtt létrejön,
        // így a képfájlok a karakter saját mappájába kerülnek.
        if (string.IsNullOrEmpty(currentCharacter.id))
        {
            currentCharacter.id = System.Guid.NewGuid().ToString();
        }

        // Portré mentése (most már van érvényes mappa)
        if (!string.IsNullOrEmpty(pendingPortraitPath) && File.Exists(pendingPortraitPath))
        {
            CharacterManager.Instance.SavePortrait(
                currentCharacter.id,
                pendingPortraitPath,
                out string fileName,
                out string hash
            );
            currentCharacter.portraitFileName = fileName;
            currentCharacter.portraitHash = hash;
            pendingPortraitPath = "";
        }

        // Ikon mentése (most már van érvényes mappa)
        if (!string.IsNullOrEmpty(pendingIconPath) && File.Exists(pendingIconPath))
        {
            CharacterManager.Instance.SaveIcon(
                currentCharacter.id,
                pendingIconPath,
                out string fileName,
                out string hash
            );
            currentCharacter.iconFileName = fileName;
            currentCharacter.iconHash = hash;
            pendingIconPath = "";
        }

        // JSON mentése (ugyanabba a mappába, ugyanazzal az ID-val)
        CharacterManager.Instance.SaveCharacter(currentCharacter);
        Debug.Log($"Karakter elmentve: {currentCharacter.characterName} (ID: {currentCharacter.id})");
    }

    void OnNewClicked()
    {
        if (battleEditing) return;
        CreateNewCharacter();
    }

    async void OnLoadPortraitClicked()
    {
        if (battleEditing)
        {
            try
            {
                var targetCharacter = currentCharacter;
                string chosen = await MapImageFilePicker.PickAsync("Choose character portrait");
                if (this == null || !battleEditing || !ReferenceEquals(currentCharacter, targetCharacter)) return;
                if (!string.IsNullOrEmpty(chosen)) { pendingPortraitPath = chosen; DisplayPortraitFromPath(chosen); }
            }
            catch (System.Exception error) { Debug.LogError(error.Message, this); }
            return;
        }
#if UNITY_EDITOR
        string path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(
            "Choose character portrait",
            "",
            new[] { "Images", "png,jpg,jpeg,bmp" }
        );

        if (!string.IsNullOrEmpty(path))
        {
            pendingPortraitPath = path;
            DisplayPortraitFromPath(path);
        }
#else
        Debug.Log("Buildben: másold a portré képet ide, majd add meg az elérési utat: " + Application.persistentDataPath);
#endif
    }

    async void OnLoadIconClicked()
    {
        if (battleEditing)
        {
            try
            {
                var targetCharacter = currentCharacter;
                string chosen = await MapImageFilePicker.PickAsync("Choose character icon");
                if (this == null || !battleEditing || !ReferenceEquals(currentCharacter, targetCharacter)) return;
                if (!string.IsNullOrEmpty(chosen)) { pendingIconPath = chosen; DisplayIconFromPath(chosen); }
            }
            catch (System.Exception error) { Debug.LogError(error.Message, this); }
            return;
        }
#if UNITY_EDITOR
        string path = UnityEditor.EditorUtility.OpenFilePanelWithFilters(
            "Choose character icon (token)",
            "",
            new[] { "Images", "png,jpg,jpeg,bmp" }
        );

        if (!string.IsNullOrEmpty(path))
        {
            pendingIconPath = path;
            DisplayIconFromPath(path);
        }
#else
        Debug.Log("Buildben: másold az ikon képet ide, majd add meg az elérési utat: " + Application.persistentDataPath);
#endif
    }

    private Sprite LoadSpriteFromPath(string path)
    {
        if (!File.Exists(path)) return null;

        byte[] bytes = File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);

        return Sprite.Create(
            tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f)
        );
    }

    void DisplayPortraitFromPath(string path)
    {
        if (battleEditing) { DisplayOwnedImage(path, portraitImage, ref loadedPortraitSprite); return; }
        if (!File.Exists(path)) return;

        // Töröljük a korábban futásidőben betöltött portrét (ha van)
        if (loadedPortraitSprite != null)
        {
            if (loadedPortraitSprite.texture != null)
                Destroy(loadedPortraitSprite.texture);
            Destroy(loadedPortraitSprite);
            loadedPortraitSprite = null;
        }

        byte[] bytes = File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);

        loadedPortraitSprite = Sprite.Create(
            tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f)
        );

        portraitImage.sprite = loadedPortraitSprite;
    }
    void DisplayIconFromPath(string path)
    {
        if (battleEditing) { DisplayOwnedImage(path, iconImage, ref loadedIconSprite); return; }
        if (!File.Exists(path)) return;

        // Töröljük a korábban futásidőben betöltött ikont (ha van)
        if (loadedIconSprite != null)
        {
            if (loadedIconSprite.texture != null)
                Destroy(loadedIconSprite.texture);
            Destroy(loadedIconSprite);
            loadedIconSprite = null;
        }

        byte[] bytes = File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);

        loadedIconSprite = Sprite.Create(
            tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f)
        );

        iconImage.sprite = loadedIconSprite;
    }

    void LoadPortraitFromCharacter()
    {
        if (battleEditing && DnD.Multiplayer.DnDFusionBattleImages.TryGetPath(currentCharacter.id, false, out string sharedPath))
        { DisplayPortraitFromPath(sharedPath); return; }
        if (string.IsNullOrEmpty(currentCharacter.portraitFileName))
        {
            // Nincs portré: töröljük a korábbit és nullázzuk az Image-et
            if (loadedPortraitSprite != null)
            {
                if (loadedPortraitSprite.texture != null)
                    Destroy(loadedPortraitSprite.texture);
                Destroy(loadedPortraitSprite);
                loadedPortraitSprite = null;
            }
            portraitImage.sprite = null;
            return;
        }

        string path = CharacterManager.Instance.GetPortraitPath(
            currentCharacter.id,
            currentCharacter.portraitFileName
        );

        if (File.Exists(path))
            DisplayPortraitFromPath(path);
        else
            portraitImage.sprite = null;
    }

    void LoadIconFromCharacter()
    {
        if (battleEditing && DnD.Multiplayer.DnDFusionBattleImages.TryGetPath(currentCharacter.id, true, out string sharedPath))
        { DisplayIconFromPath(sharedPath); return; }
        if (string.IsNullOrEmpty(currentCharacter.iconFileName))
        {
            // Nincs ikon: töröljük a korábbit és nullázzuk az Image-et
            if (loadedIconSprite != null)
            {
                if (loadedIconSprite.texture != null)
                    Destroy(loadedIconSprite.texture);
                Destroy(loadedIconSprite);
                loadedIconSprite = null;
            }
            iconImage.sprite = null;
            return;
        }

        string path = CharacterManager.Instance.GetIconPath(
            currentCharacter.id,
            currentCharacter.iconFileName
        );

        if (File.Exists(path))
            DisplayIconFromPath(path);
        else
            iconImage.sprite = null;
    }
    private static void ReleaseOwned(ref Sprite sprite)
    {
        if (sprite == null) return;
        if (sprite.texture != null) Destroy(sprite.texture);
        Destroy(sprite); sprite = null;
    }
    public void RefreshBattleImages()
    {
        if (!battleEditing || currentCharacter == null || !isActiveAndEnabled) return;
        RefreshImagePermissions();
        // Receiving a picture must never replace an unsaved image selection or draft fields.
        if (string.IsNullOrEmpty(pendingPortraitPath)) LoadPortraitFromCharacter();
        if (string.IsNullOrEmpty(pendingIconPath)) LoadIconFromCharacter();
    }
    private void RefreshImagePermissions()
    {
        bool allowed = true;
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (battleEditing && session != null && session.Connected)
            allowed = FindFirstObjectByType<BattlePlayerCharacters>()?.Network?.Owns(currentCharacter?.id) == true;
        if (loadPortraitButton != null) loadPortraitButton.interactable = allowed;
        if (loadIconButton != null) loadIconButton.interactable = allowed;
    }
    private void DisplayOwnedImage(string path, Image target, ref Sprite owned)
    {
        if (!File.Exists(path)) return;
        var texture = new Texture2D(2, 2);
        if (!texture.LoadImage(File.ReadAllBytes(path))) { Destroy(texture); return; }
        ReleaseOwned(ref owned);
        owned = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
        target.sprite = owned; target.preserveAspect = true;
    }
    private void OnDestroy()
    {
        if (battleEditing) { ReleaseOwned(ref loadedPortraitSprite); ReleaseOwned(ref loadedIconSprite); }
    }

}
