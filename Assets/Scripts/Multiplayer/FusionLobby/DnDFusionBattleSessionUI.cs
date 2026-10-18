using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DnD.Multiplayer
{
    // Scene-owned session dialog initialized by the Battle-page controller.
    [DisallowMultipleComponent]
    public sealed class DnDFusionBattleSessionUI : MonoBehaviour
    {
        private DnDFusionLobbyUI owner;
        private DnDFusionSession session;
        private readonly BattleParticipantTracker participants = new BattleParticipantTracker();
        private GameObject dialogRoot;
        private TMP_Text heading, body;
        private Button stayButton, leaveButton;
        private TokenManager tokens;
        private MapManager map;
        private bool inputLocked, previousMapSuspend, previousShortcutsSuspend, previousMapEnabled, confirming;

        public void Bind(DnDFusionLobbyUI view)
        {
            if (session != null) session.Changed -= SessionChanged;
            owner = view; session = DnDFusionSession.Current;
            participants.Reset();
            if (session != null && isActiveAndEnabled) { session.Changed += SessionChanged; SessionChanged(); }
        }
        private void OnEnable()
        {
            if (session == null) return;
            session.Changed -= SessionChanged; session.Changed += SessionChanged;
            participants.Reset(); SessionChanged();
        }
        private void OnDisable()
        {
            if (session != null) session.Changed -= SessionChanged;
            if (session == null || !session.ReturningToMenu)
            {
                confirming = false; RestoreInput();
                if (dialogRoot != null) dialogRoot.SetActive(false);
            }
        }
        public void RequestLeave()
        {
            if (session == null || owner == null || session.ReturningToMenu) return;
            if (!session.Connected) { owner.LeaveConfirmed(); return; }
            EnsureDialog(); LockInput(); confirming = true;
            heading.text = session.IsHost ? "End session?" : "Leave session?";
            body.text = session.IsHost ?
                "End this room for everyone and return to the lobby menu? Save character and map changes first. Leaving does not save automatically." :
                "Return to the lobby menu? Save character first to keep changes in your original file. Leaving does not save automatically. Your characters remain in the DM's session.";
            SetButton(leaveButton, session.IsHost ? "End session" : "Leave");
            stayButton.gameObject.SetActive(true); leaveButton.gameObject.SetActive(true);
            leaveButton.interactable = true; dialogRoot.SetActive(true);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(stayButton.gameObject);
        }
        private void SessionChanged()
        {
            if (session == null) return;
            if (session.ReturningToMenu || session.ExitRequested && !session.Connected)
            {
                EnsureDialog(); LockInput(); confirming = false;
                heading.text = session.ReturningToMenu ? "Leaving session…" : "Session ended";
                body.text = session.Status;
                stayButton.gameObject.SetActive(false);
                leaveButton.gameObject.SetActive(!session.ReturningToMenu);
                SetButton(leaveButton, "Return to lobby");
                leaveButton.interactable = !session.ReturningToMenu;
                dialogRoot.SetActive(true);
                return;
            }
            if (!session.Connected || !session.InBattle) return;
            var removed = participants.Observe(session.Players);
            if (removed.Length == 0) return;
            string message = string.Join(", ", removed) + " disconnected. Their characters remain under DM control.";
            FindFirstObjectByType<MapManager>()?.NetworkImageStatus(message);
            Debug.Log("[DnD Fusion] " + message, this);
        }
        private void ConfirmLeave()
        {
            if (owner == null || session == null || session.ReturningToMenu) return;
            confirming = false; leaveButton.interactable = false; owner.LeaveConfirmed();
        }
        private void Stay()
        {
            if (!confirming || session == null || session.ReturningToMenu || !session.Connected) return;
            confirming = false; dialogRoot.SetActive(false); RestoreInput();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
        }
        private void LockInput()
        {
            if (inputLocked) return;
            inputLocked = true;
            tokens = FindFirstObjectByType<TokenManager>(); map = FindFirstObjectByType<MapManager>();
            if (tokens != null)
            {
                previousMapSuspend = tokens.suspendMapInteractions;
                previousShortcutsSuspend = tokens.suspendSelectionShortcuts;
                tokens.suspendMapInteractions = tokens.suspendSelectionShortcuts = true;
            }
            if (map != null)
            {
                previousMapEnabled = map.enabled;
                // OnDisable cancels captured drawing/image gestures and local shortcuts.
                map.enabled = false;
            }
        }
        private void RestoreInput()
        {
            if (!inputLocked) return;
            inputLocked = false;
            if (tokens != null)
            {
                tokens.suspendMapInteractions = previousMapSuspend;
                tokens.suspendSelectionShortcuts = previousShortcutsSuspend;
            }
            if (map != null) map.enabled = previousMapEnabled;
        }
        private void EnsureDialog()
        {
            if (dialogRoot != null) return;
            dialogRoot = new GameObject("FusionSessionDialog", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (gameObject.scene.IsValid() && gameObject.scene.isLoaded)
                SceneManager.MoveGameObjectToScene(dialogRoot, gameObject.scene);
            var canvas = dialogRoot.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30000;
            var scaler = dialogRoot.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            var shade = DetailUI.Rect("Backdrop", dialogRoot.transform); DetailUI.Stretch(shade);
            DetailUI.Background(shade, new Color(0, 0, 0, .6f));
            var window = DetailUI.Rect("Window", shade); window.anchorMin = window.anchorMax = window.pivot = new Vector2(.5f, .5f);
            window.sizeDelta = new Vector2(660, 330); DetailUI.Background(window, DetailUI.Paper); DetailUI.Border(window);
            heading = DetailUI.Label("Heading", window, "", 28); heading.alignment = TextAlignmentOptions.Center; heading.fontStyle = FontStyles.Bold;
            var titleRect = (RectTransform)heading.transform; titleRect.anchorMin = new Vector2(0, 1); titleRect.anchorMax = Vector2.one;
            titleRect.pivot = new Vector2(.5f, 1); titleRect.anchoredPosition = new Vector2(0, -22); titleRect.sizeDelta = new Vector2(-48, 44);
            body = DetailUI.Label("Message", window, "", 21); body.alignment = TextAlignmentOptions.Center;
            var textRect = (RectTransform)body.transform; DetailUI.Stretch(textRect);
            textRect.offsetMin = new Vector2(28, 94); textRect.offsetMax = new Vector2(-28, -76);
            stayButton = DetailUI.Button("Stay", window, "Stay", 220, 48);
            leaveButton = DetailUI.Button("Leave", window, "Leave", 220, 48);
            PlaceButton(stayButton, -120); PlaceButton(leaveButton, 120);
            stayButton.onClick.AddListener(Stay); leaveButton.onClick.AddListener(ConfirmLeave);
            dialogRoot.SetActive(false);
        }
        private static void PlaceButton(Button button, float x)
        {
            var rect = (RectTransform)button.transform; rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
            rect.pivot = new Vector2(.5f, 0); rect.anchoredPosition = new Vector2(x, 24); rect.sizeDelta = new Vector2(220, 48);
        }
        private static void SetButton(Button button, string text)
        { var label = button.GetComponentInChildren<TMP_Text>(true); if (label != null) label.text = text; }
        private void OnDestroy()
        {
            if (session != null) session.Changed -= SessionChanged;
            if (session == null || !session.ReturningToMenu) RestoreInput();
            if (dialogRoot != null) Destroy(dialogRoot);
        }
    }
}
