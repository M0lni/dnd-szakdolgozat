using UnityEngine;
using UnityEngine.SceneManagement;

public class CreateNewCharacterButton : MonoBehaviour
{
    [SerializeField] private string characterSheetSceneName = "CreateCharacter";

    public void GoToNewCharacter()
    {
        PlayerPrefs.DeleteKey("SelectedCharacterId");
        SceneManager.LoadScene(characterSheetSceneName);
    }
}