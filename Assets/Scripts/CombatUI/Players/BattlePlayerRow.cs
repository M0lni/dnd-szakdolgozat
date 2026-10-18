using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattlePlayerRow : MonoBehaviour
{
    public Button button;
    public TMP_Text nameText, metadataText;
    private string id;
    private Action<string> select;
    public void Bind(CharacterData character, bool inRoster, bool selected, Action<string> callback)
    {
        id = character.id; select = callback;
        nameText.richText = metadataText.richText = false;
        nameText.text = character.characterName + (inRoster ? "  •  In roster" : "");
        metadataText.text = character.race + " • " + character.characterClass + " • Level " + character.level;
        button.onClick.RemoveListener(Click); button.onClick.AddListener(Click);
        if (button.targetGraphic != null) button.targetGraphic.color = selected ? new Color(.92f, .75f, .35f, 1) : new Color(.97f, .95f, .89f, 1);
    }
    private void Click() => select?.Invoke(id);
    private void OnDestroy() { if (button != null) button.onClick.RemoveListener(Click); }
}
