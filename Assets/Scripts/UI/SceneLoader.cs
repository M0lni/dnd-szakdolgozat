using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneLoader : MonoBehaviour
{
    // A jelenetváltás kezeli az aktív munkamenet elhagyását és a kapcsolódás megszakítását.
    public void QuitApplication() => DnD.UI.ApplicationMenu.QuitApplication();

    public void LoadScene(string sceneName)
    {
        // An already loaded online Battle keeps its Stay / Leave confirmation.
        if (DnD.Multiplayer.DnDFusionLobbyUI.TryRequestBattleLeave(SceneManager.GetActiveScene())) return;
        var session = DnD.Multiplayer.DnDFusionSession.Current;
        if (session != null && session.ConnectionAttemptInProgress)
        {
            _ = session.LeaveAsync();
            return;
        }
        SceneManager.LoadScene(sceneName);
    }
}
