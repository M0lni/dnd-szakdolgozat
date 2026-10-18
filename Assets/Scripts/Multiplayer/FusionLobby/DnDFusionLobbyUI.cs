using System;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DnD.Multiplayer
{
    public sealed class DnDFusionLobbyUI : MonoBehaviour
    {
        public enum Page { Lobby, Join, Room, Battle }
        public Page page;
        public TMP_InputField playerNameInput;
        public TMP_InputField passwordInput;
        public TMP_InputField codeInput;
        public TMP_Text statusText;
        public TMP_Text codeText;
        public TMP_Text passwordText;
        public TMP_Text titleText;
        public Button primaryButton;
        public Button navigationBackButton;
        public Button navigationJoinButton;
        public Button readyButton;
        public Button copyCodeButton;
        public Transform rowsRoot;
        public GameObject rowTemplate;
        private DnDFusionSession session;
        private string renderedRows;
        private string renderedStatus;
        private DnDFusionBattleSessionUI battleSessionUI;
        private TMP_Text backCaption;
        private string originalBackCaption;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            EnsureSession();
            if (page == Page.Battle) EnsureBattleSessionUI();
            Debug.Log("[DnD Fusion] UI ready: " + gameObject.scene.name, this);
            if (playerNameInput != null)
            {
                playerNameInput.characterLimit = 32;
                playerNameInput.text = PlayerPrefs.GetString("DnD.Fusion.PlayerName", page == Page.Lobby ? "DM" : "");
            }
            if (passwordInput != null) passwordInput.characterLimit = 64;
            if (codeInput != null) codeInput.characterLimit = 20;
            if (rowTemplate != null) rowTemplate.SetActive(false);
            Refresh();
        }
        private void OnDisable()
        { if (session != null) session.Changed -= Refresh; }

        public void Host() => Run("Host", () => session.HostAsync(playerNameInput != null ? playerNameInput.text : "DM",
            passwordInput != null ? passwordInput.text : ""));
        public void Join() => Run("Join", () => session.JoinAsync(playerNameInput != null ? playerNameInput.text : "",
            codeInput != null ? codeInput.text : "", passwordInput != null ? passwordInput.text : ""));
        private void EnsureBattleSessionUI()
        {
            if (battleSessionUI != null) return;
            battleSessionUI = GetComponent<DnDFusionBattleSessionUI>();
            if (battleSessionUI == null) battleSessionUI = gameObject.AddComponent<DnDFusionBattleSessionUI>();
            battleSessionUI.Bind(this);
        }
        public static bool TryRequestBattleLeave(Scene scene)
        {
            var current = DnDFusionSession.Current;
            if (!Application.isPlaying || current == null || !scene.IsValid() ||
                current.Settings == null || scene.path != current.Settings.battleScenePath) return false;
            if (current.ReturningToMenu) return true;
            if (!current.Connected) return false;
            var view = FindObjectsByType<DnDFusionLobbyUI>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault(candidate => candidate.gameObject.scene == scene &&
                    candidate.page == Page.Battle && candidate.isActiveAndEnabled);
            if (view == null)
            {
                // A scene-owned fallback controller handles leave confirmation
                // when the loaded scene has no active Battle-page binding.
                var root = new GameObject("DnDFusionBattleExit");
                root.SetActive(false); SceneManager.MoveGameObjectToScene(root, scene);
                view = root.AddComponent<DnDFusionLobbyUI>(); view.page = Page.Battle;
                root.SetActive(true);
            }
            view.Leave();
            return true;
        }
        public void Leave()
        {
            if (page == Page.Battle && Application.isPlaying)
            {
                EnsureSession();
                if (session.ReturningToMenu) return;
                if (session.Connected)
                { EnsureBattleSessionUI(); battleSessionUI.RequestLeave(); return; }
            }
            LeaveConfirmed();
        }
        public void LeaveConfirmed() => Run("Leave", () => session.LeaveAsync());
        public void ToggleReady() => session.ToggleReady();
        public void StartBattle() => session.StartBattle();
        public void OpenJoin()
        {
            if (session.Busy || session.Connected) return;
            string path = session.Settings != null ? session.Settings.joinScenePath : "";
            if (SceneUtility.GetBuildIndexByScenePath(path) < 0)
            { session.SetStatus("The JoinLobby scene is missing from the build scene list."); return; }
            session.SetStatus("");
            SceneManager.LoadScene(path);
        }
        public void CopyCode()
        {
            if (!session.Connected) return;
            GUIUtility.systemCopyBuffer = session.JoinCode;
            session.SetStatus("Join code copied to clipboard.");
        }
        // UnityEvents may call a component whose OnEnable has not initialized its session.
        // Resolve it at the action boundary as well, and never swallow an exception silently.
        private void EnsureSession()
        {
            if (!Application.isPlaying)
                throw new InvalidOperationException("The lobby can only be used in Play Mode.");
            var current = DnDFusionSession.Instance;
            if (session != null) session.Changed -= Refresh;
            session = current;
            if (isActiveAndEnabled) session.Changed += Refresh;
        }

        private async void Run(string actionName, Func<Task> action)
        {
            Debug.Log("[DnD Fusion] UI action: " + actionName + "; scene=" + gameObject.scene.name +
                "; UI active=" + isActiveAndEnabled, this);
            try
            {
                EnsureSession();
                var operation = action();
                if (this != null) Refresh();
                await operation;
                if (this != null) Refresh();
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                string message = "Lobby error: " + ex.Message;
                if (session != null) session.SetStatus(message);
                if (this != null && statusText != null) statusText.text = message;
            }
        }

        private void Refresh()
        {
            if (session == null) return;
            if (statusText != null) { statusText.richText = false; statusText.text = session.Status; }
            if (page == Page.Battle && renderedStatus != session.Status)
            {
                renderedStatus = session.Status;
                if (!string.IsNullOrEmpty(renderedStatus)) FindFirstObjectByType<MapManager>()?.NetworkImageStatus(renderedStatus);
            }
            if (codeText != null) codeText.text = "Join Code: " + session.JoinCode;
            if (passwordText != null)
                passwordText.text = session.IsHost ? (session.PasswordProtected ? "Password: enabled" : "Password: none") : "";
            if (titleText != null && page == Page.Room)
                titleText.text = session.IsHost ? "Lobby — DM" : "Lobby";
            if (playerNameInput != null) playerNameInput.interactable = !session.Busy;
            if (passwordInput != null) passwordInput.interactable = !session.Busy;
            if (codeInput != null) codeInput.interactable = !session.Busy;
            if (primaryButton != null)
            {
                if (page == Page.Room)
                {
                    primaryButton.gameObject.SetActive(session.IsHost);
                    primaryButton.interactable = session.CanStartBattle;
                }
                else primaryButton.interactable = !session.Busy && !session.Connected;
            }
            if (readyButton != null)
            {
                readyButton.gameObject.SetActive(session.Connected && !session.IsHost && !session.InBattle);
                readyButton.interactable = !session.Busy && session.Players.Any(p => p.id == session.LocalPlayerId);
                var label = readyButton.GetComponentInChildren<TMP_Text>();
                var local = session.Players.FirstOrDefault(p => p.id == session.LocalPlayerId);
                if (label != null) label.text = local != null && local.ready ? "Not ready" : "Ready";
            }
            if (copyCodeButton != null) copyCodeButton.interactable = session.Connected;
            RefreshBackNavigation();
            if (navigationJoinButton != null) navigationJoinButton.interactable = !session.Busy;
            string signature = string.Join("|", session.Players.Select(p => p.id + ":" + p.name + ":" + p.ready + ":" + p.host)) +
                ":" + session.IsHost;
            if (signature != renderedRows)
            { renderedRows = signature; RenderRows(); }
        }

        private void RefreshBackNavigation()
        {
            if (navigationBackButton == null) return;
            navigationBackButton.interactable = !session.Busy || session.CanCancelConnection;
            if (page != Page.Lobby && page != Page.Join) return;
            if (backCaption == null)
            {
                backCaption = navigationBackButton.GetComponentInChildren<TMP_Text>(true);
                originalBackCaption = backCaption != null ? backCaption.text : "Back";
            }
            if (backCaption != null)
                backCaption.text = session.CanCancelConnection ? "Cancel" : originalBackCaption;
        }

        private void RenderRows()
        {
            if (rowsRoot == null || rowTemplate == null) return;
            foreach (Transform child in rowsRoot)
                if (child.gameObject != rowTemplate)
                { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            foreach (var player in session.Players)
            {
                var row = Instantiate(rowTemplate, rowsRoot);
                row.name = "FusionPlayer_" + player.id;
                row.SetActive(true);
                var labels = row.GetComponentsInChildren<TMP_Text>(true);
                FindLabel(labels, "Name").richText = false;
                FindLabel(labels, "Name").text = player.name + (player.id == session.LocalPlayerId ? " (you)" : "");
                FindLabel(labels, "Role").text = player.host ? "DM" : "Player";
                FindLabel(labels, "State").text = player.ready ? "Ready" : "Waiting";
                var kick = row.GetComponentInChildren<Button>(true);
                if (kick != null)
                {
                    int id = player.id;
                    kick.onClick.RemoveAllListeners();
                    kick.onClick.AddListener(() => session.Kick(id));
                    kick.gameObject.SetActive(session.IsHost && !player.host);
                }
            }
        }
        private static TMP_Text FindLabel(TMP_Text[] labels, string objectName) => labels.First(t => t.name == objectName);
    }
}
