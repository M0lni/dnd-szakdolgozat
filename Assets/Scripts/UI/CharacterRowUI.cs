using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CharacterRowUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI raceText;
    [SerializeField] private TextMeshProUGUI classText;
    [SerializeField] private TextMeshProUGUI levelText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Button editButton;
    [SerializeField] private Button deleteButton;

    private CharacterData characterData;
    private System.Action<CharacterData> onEditClicked;
    private System.Action<CharacterData> onDeleteClicked;

    public void Setup(CharacterData data, System.Action<CharacterData> editCallback, System.Action<CharacterData> deleteCallback)
    {
        characterData = data;
        onEditClicked = editCallback;
        onDeleteClicked = deleteCallback;

        nameText.text = data.characterName;
        raceText.text = data.race;
        classText.text = data.characterClass;
        levelText.text = "LVL " + data.level;

        // IKON KEZELÉSE
        // Először mindig töröljük az alapértelmezett sprite-ot
        iconImage.sprite = null;
        iconImage.color = new Color(1, 1, 1, 0); // átlátszó, amíg nem töltünk be semmit

        if (!string.IsNullOrEmpty(data.iconFileName))
        {
            string iconPath = CharacterManager.Instance.GetIconPath(data.id, data.iconFileName);
            if (System.IO.File.Exists(iconPath))
            {
                LoadIcon(iconPath);
            }
            else
            {
                Debug.LogWarning($"Ikon nem található: {iconPath}");
                // Opcionális: placeholder ikon itt
            }
        }
        else
        {
            Debug.Log($"Nincs ikon a karakterhez: {data.characterName}");
        }

        editButton.onClick.RemoveAllListeners();
        editButton.onClick.AddListener(() => onEditClicked?.Invoke(characterData));

        deleteButton.onClick.RemoveAllListeners();
        deleteButton.onClick.AddListener(() => onDeleteClicked?.Invoke(characterData));
    }

    void LoadIcon(string path)
    {
        byte[] bytes = System.IO.File.ReadAllBytes(path);
        Texture2D tex = new Texture2D(2, 2);
        tex.LoadImage(bytes);

        Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        iconImage.sprite = sprite;
        iconImage.color = Color.white; // visszaállítjuk láthatóra
    }
}