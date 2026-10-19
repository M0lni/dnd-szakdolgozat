using System;
using System.Threading.Tasks;
using DnD.CombatUI.Details;
using DnD.Multiplayer;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DnD.UI
{
    // Input is claimed before scene controllers process keyboard shortcuts.
    [DefaultExecutionOrder(-10000)]
    public sealed class ApplicationMenu : MonoBehaviour
    {
        private static ApplicationMenu instance;
        private GameObject overlay, roomSection;
        private RectTransform window, canvasRect;
        private TMP_Text message, code, status;
        private Button continueButton, quitButton, copyButton;
        private GameObject previousSelection;
        private bool quitting, restoreSelection;
        private int blockedFrame = -1;
        private bool IsOpen => overlay != null && overlay.activeSelf;

        public static bool BlocksSceneInput => Application.isPlaying && instance != null &&
            (instance.IsOpen || instance.quitting || instance.blockedFrame == Time.frameCount);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { instance = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize() { EnsureInstance(); }

        private static ApplicationMenu EnsureInstance()
        {
            if (instance == null)
                instance = new GameObject("ApplicationMenu").AddComponent<ApplicationMenu>();
            return instance;
        }

        private void Awake()
        {
            if (instance != null && instance != this) { Destroy(gameObject); return; }
            instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            previousSelection = null;
            restoreSelection = false;
            blockedFrame = Time.frameCount;
            if (!quitting && overlay != null) overlay.SetActive(false);
        }

        private static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Escape);
#else
            return false;
#endif
        }

        private void Update()
        {
            if (restoreSelection && blockedFrame != Time.frameCount)
            {
                restoreSelection = false;
                if (EventSystem.current != null && previousSelection != null && previousSelection.activeInHierarchy)
                    EventSystem.current.SetSelectedGameObject(previousSelection);
                previousSelection = null;
            }
            if (quitting) return;
            if (EscapePressed())
            {
                blockedFrame = Time.frameCount;
                if (IsOpen) Continue(); else Open();
            }
            if (IsOpen) Refresh();
        }

        private void Open()
        {
            EnsureView();
            previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            restoreSelection = false;
            overlay.SetActive(true);
            blockedFrame = Time.frameCount;
            CancelMapGestures();
            status.text = "";
            Canvas.ForceUpdateCanvases();
            Refresh();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(continueButton.gameObject);
        }

        private static void CancelMapGestures()
        {
            foreach (var surface in FindObjectsByType<MapEditorInputSurface>(FindObjectsSortMode.None))
                surface.CancelCapture();
            foreach (var map in FindObjectsByType<MapManager>(FindObjectsSortMode.None))
            {
                map.CancelEditing();
                if (map.scrollRect != null) map.scrollRect.StopMovement();
            }
        }

        private void Continue()
        {
            if (quitting) return;
            blockedFrame = Time.frameCount;
            overlay.SetActive(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            // Restore focus on a later frame so the closing Escape is not
            // delivered to the underlying dropdown or text field.
            restoreSelection = true;
        }

        private void Refresh()
        {
            var session = DnDFusionSession.Current;
            bool connected = session != null && session.Connected;
            bool host = connected && session.IsHost;
            bool showCode = host && !string.IsNullOrEmpty(session.JoinCode);
            roomSection.SetActive(showCode);
            code.text = showCode ? session.JoinCode : "";
            copyButton.interactable = showCode && !quitting;
            continueButton.interactable = quitButton.interactable = !quitting;
            message.text = quitting ? "Closing the application…" : host ?
                "Quitting ends the room for everyone.\nUnsaved changes are not saved automatically." : connected ?
                "Quitting disconnects you from the room.\nUnsaved changes are not saved automatically." :
                "Return to the application or quit to desktop.";
            window.sizeDelta = new Vector2(640, showCode ? 480 : 380);
            float scale = Mathf.Min(1, Mathf.Min(
                Mathf.Max(1, canvasRect.rect.width - 40) / window.sizeDelta.x,
                Mathf.Max(1, canvasRect.rect.height - 40) / window.sizeDelta.y));
            window.localScale = new Vector3(scale, scale, 1);
        }

        private void CopyCode()
        {
            var session = DnDFusionSession.Current;
            if (quitting || session == null || !session.Connected || !session.IsHost || string.IsNullOrEmpty(session.JoinCode)) return;
            GUIUtility.systemCopyBuffer = session.JoinCode;
            status.text = "Join code copied.";
        }

        public static void QuitApplication()
        {
            if (Application.isPlaying) EnsureInstance().BeginQuit();
        }

        private void BeginQuit()
        {
            if (quitting) return;
            EnsureView();
            overlay.SetActive(true);
            blockedFrame = Time.frameCount;
            quitting = true;
            CancelMapGestures();
            Canvas.ForceUpdateCanvases();
            Refresh();
            status.text = "Quitting…";
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            _ = QuitAsync();
        }

        private async Task QuitAsync()
        {
            try
            {
                var session = DnDFusionSession.Current;
                if (session != null && (session.Connected || session.Busy || session.ExitRequested))
                {
                    var leave = session.LeaveAsync();
                    float deadline = Time.realtimeSinceStartup + 12;
                    // Canceling startup returns before its runner finishes.
                    // Keep the application alive while the session retires it.
                    while (this != null && Application.isPlaying && Time.realtimeSinceStartup < deadline &&
                        (!leave.IsCompleted || session != null && (session.ConnectionAttemptInProgress || session.ReturningToMenu)))
                        await Task.Yield();
                    if (leave.IsCompleted) await leave;
                    else _ = ObserveShutdown(leave);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning("Application shutdown: " + error.Message);
            }
            finally
            {
                if (this != null && Application.isPlaying)
                {
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.isPlaying = false;
#else
                    Application.Quit();
#endif
                }
            }
        }

        private static async Task ObserveShutdown(Task task)
        {
            try { await task; }
            catch (Exception error) { Debug.LogWarning("Session shutdown: " + error.Message); }
        }

        private void EnsureView()
        {
            if (overlay != null) return;
            var canvasRoot = DetailUI.Rect("MenuCanvas", transform);
            canvasRect = canvasRoot;
            var canvas = canvasRoot.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;
            var scaler = canvasRoot.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            canvasRoot.gameObject.AddComponent<GraphicRaycaster>();

            var shade = DetailUI.Rect("Overlay", canvasRoot);
            DetailUI.Stretch(shade);
            overlay = shade.gameObject;
            DetailUI.Background(shade, new Color(0, 0, 0, .65f));

            window = DetailUI.Rect("Window", shade);
            window.anchorMin = window.anchorMax = window.pivot = new Vector2(.5f, .5f);
            window.anchoredPosition = Vector2.zero;
            DetailUI.Background(window, DetailUI.Paper);
            DetailUI.Border(window);
            DetailUI.Vertical(window, 14, 28);

            var heading = DetailUI.Label("Heading", window, "MENU", 30);
            heading.fontStyle = FontStyles.Bold;
            heading.alignment = TextAlignmentOptions.Center;
            DetailUI.Layout((RectTransform)heading.transform, height: 44);

            message = DetailUI.Label("Message", window, "", 20);
            message.alignment = TextAlignmentOptions.Center;
            DetailUI.Layout((RectTransform)message.transform, height: 70);

            var room = DetailUI.Rect("Room", window);
            roomSection = room.gameObject;
            DetailUI.Vertical(room, 8, 0);
            DetailUI.Layout(room, height: 86);
            var roomLabel = DetailUI.Label("Label", room, "JOIN CODE", 15);
            roomLabel.fontStyle = FontStyles.Bold;
            DetailUI.Muted(roomLabel);
            DetailUI.Layout((RectTransform)roomLabel.transform, height: 22);
            var codeRow = DetailUI.Rect("CodeRow", room);
            DetailUI.Horizontal(codeRow, 16);
            DetailUI.Layout(codeRow, height: 50);
            code = DetailUI.Label("Value", codeRow, "", 28);
            code.fontStyle = FontStyles.Bold;
            code.alignment = TextAlignmentOptions.Left;
            code.textWrappingMode = TextWrappingModes.NoWrap;
            code.enableAutoSizing = true;
            code.fontSizeMin = 16;
            code.fontSizeMax = 28;
            DetailUI.Layout((RectTransform)code.transform, height: 50, flexibleWidth: 1);
            copyButton = DetailUI.Button("CopyCode", codeRow, "Copy code", 150, 50);
            copyButton.onClick.AddListener(CopyCode);

            var spacer = DetailUI.Rect("Spacer", window);
            DetailUI.Layout(spacer, flexibleHeight: 1);
            status = DetailUI.Label("Status", window, "", 18);
            status.alignment = TextAlignmentOptions.Center;
            DetailUI.Layout((RectTransform)status.transform, height: 26);
            var buttons = DetailUI.Rect("Buttons", window);
            DetailUI.Horizontal(buttons, 16);
            DetailUI.Layout(buttons, height: 54);
            continueButton = DetailUI.Button("Continue", buttons, "Continue", -1, 54);
            quitButton = DetailUI.Button("Quit", buttons, "Quit", -1, 54);
            quitButton.targetGraphic.color = new Color(.78f, .47f, .34f, 1);
            continueButton.onClick.AddListener(Continue);
            quitButton.onClick.AddListener(BeginQuit);
            overlay.SetActive(false);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (instance == this) instance = null;
        }
    }
}
