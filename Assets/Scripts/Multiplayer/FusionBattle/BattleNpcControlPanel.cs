using System;
using System.Linq;
using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DnD.Multiplayer
{
    public sealed class BattleNpcControlPanel : MonoBehaviour
    {
        private BattlePlayerCharacters players;
        private DnDFusionSession session;
        private RosterManager roster;
        private TokenManager manager;
        private GameObject ui;
        private RectTransform list;
        private ScrollRect scroll;
        private TMP_Text title, status;
        private Button revokeAll;
        private string npcId;
        private bool previousMapSuspend, previousShortcutsSuspend, dirty, listening;
        private bool IsOpen => ui != null && ui.activeSelf;
        private DnDFusionBattleTokens Network => manager != null ? manager.Network : null;

        public static GameObject WrapRosterRow(GameObject row, RosterManager.RosterEntry entry, RightPanelManager right)
        {
            var session = DnDFusionSession.Current;
            if (session == null || !session.Connected || entry.isPlayerCharacter) return row;
            var rowRect = row.transform as RectTransform;
            if (rowRect == null) return row;
            float preferred = LayoutUtility.GetPreferredHeight(rowRect);
            float height = Mathf.Clamp(preferred > 0 ? preferred : rowRect.rect.height, 44, 240);
            int index = row.transform.GetSiblingIndex();
            var wrapper = DetailUI.Rect("NpcRosterEntry", row.transform.parent);
            wrapper.SetSiblingIndex(index); DetailUI.Vertical(wrapper, 2, 0); DetailUI.Layout(wrapper, flexibleWidth: 1);
            row.transform.SetParent(wrapper, false); DetailUI.Layout(rowRect, height: height, flexibleWidth: 1);
            string summary = right.tokenManager?.Network?.ControlSummary(entry.characterData.id) ?? "DM only";
            if (session.IsHost)
            {
                var button = DetailUI.Button("NpcControl", wrapper, "Control: " + summary, -1, 30);
                var label = button.GetComponentInChildren<TMP_Text>(); label.fontSize = 17;
                button.interactable = right.tokenManager?.Network?.Ready == true;
                string id = entry.characterData.id;
                button.onClick.AddListener(() => OpenFor(id));
            }
            else
            {
                var label = DetailUI.Label("NpcControl", wrapper, "Control: " + summary, 16);
                label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
                DetailUI.Layout((RectTransform)label.transform, height: 26); DetailUI.Muted(label);
            }
            return wrapper.gameObject;
        }
        public static void OpenFor(string id)
        {
            var session = DnDFusionSession.Current;
            if (session == null || !session.Connected || !session.IsHost) return;
            var players = UnityEngine.Object.FindFirstObjectByType<BattlePlayerCharacters>();
            if (players == null) return;
            var panel = players.GetComponent<BattleNpcControlPanel>();
            if (panel == null) panel = players.gameObject.AddComponent<BattleNpcControlPanel>();
            panel.Show(id);
        }
        private void Show(string id)
        {
            if (IsOpen) Close();
            players = GetComponent<BattlePlayerCharacters>(); session = DnDFusionSession.Current;
            roster = players != null ? players.roster : null; manager = players != null ? players.tokenManager : null;
            if (session == null || !session.Connected || !session.IsHost || roster == null || Network == null || !Network.Ready) return;
            var entry = roster.GetRoster().Find(e => e?.characterData?.id == id);
            if (entry == null || entry.isPlayerCharacter) return;
            npcId = id;
            if (ui == null) Build();
            previousMapSuspend = manager.suspendMapInteractions; previousShortcutsSuspend = manager.suspendSelectionShortcuts;
            manager.suspendMapInteractions = manager.suspendSelectionShortcuts = true;
            manager.SetPendingRosterPlacement(null); manager.mapManager?.EnterSelectMode();
            if (!listening)
            {
                listening = true; roster.OnRosterChanged += Changed; session.Changed += Changed;
            }
            ui.SetActive(true);
            status.text = "Changes apply immediately. The DM always retains control.";
            Refresh();
        }
        private void Build()
        {
            var root = DetailUI.Rect("DnDNpcControlUI", null); ui = root.gameObject;
            SceneManager.MoveGameObjectToScene(ui, gameObject.scene);
            var canvas = ui.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1400;
            var scaler = ui.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            ui.AddComponent<GraphicRaycaster>();
            var overlay = DetailUI.Rect("Overlay", root); DetailUI.Stretch(overlay); DetailUI.Background(overlay, new Color(0, 0, 0, .6f));
            var window = DetailUI.Rect("Window", overlay); window.anchorMin = new Vector2(.24f, .16f); window.anchorMax = new Vector2(.76f, .84f);
            window.offsetMin = window.offsetMax = Vector2.zero; DetailUI.Background(window, DetailUI.Paper); DetailUI.Border(window); DetailUI.Vertical(window, 12, 18);
            var header = DetailUI.Rect("Header", window); DetailUI.Horizontal(header, 12); DetailUI.Layout(header, height: 46);
            title = DetailUI.Label("Title", header, "NPC CONTROL", 25); title.fontStyle = FontStyles.Bold;
            title.textWrappingMode = TextWrappingModes.NoWrap; title.overflowMode = TextOverflowModes.Ellipsis; DetailUI.Layout((RectTransform)title.transform, flexibleWidth: 1);
            DetailUI.Button("Close", header, "Close", 110, 44).onClick.AddListener(Close);
            var hint = DetailUI.Label("Hint", window, "Choose who can control this NPC and view its stats. Character editing stays with the DM.", 19);
            DetailUI.Layout((RectTransform)hint.transform, height: 60);
            scroll = DetailUI.Scroll(window, out list);
            var footer = DetailUI.Rect("Footer", window); DetailUI.Horizontal(footer, 12); DetailUI.Layout(footer, height: 48);
            revokeAll = DetailUI.Button("RevokeAll", footer, "Revoke all", 180, 44);
            revokeAll.onClick.AddListener(() =>
            {
                bool ok = Network != null && Network.TrySetNpcControllers(npcId, Array.Empty<int>(), out _);
                status.text = ok ? "Control returned to the DM only." : "Unable to change control permissions. Check the session.";
                dirty = true;
            });
            status = DetailUI.Label("Status", window, "", 18); DetailUI.Layout((RectTransform)status.transform, height: 52);
            ui.SetActive(false);
        }
        private void Changed() { dirty = true; }
        private void Update()
        {
            if (!IsOpen) return;
            if (session == null || !session.Connected || !session.IsHost || Network == null || !Network.Ready ||
                roster.GetRoster().Find(e => e?.characterData?.id == npcId && !e.isPlayerCharacter) == null)
            { Close(); return; }
            if (BattleInput.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (dirty) Refresh();
        }
        private void Refresh()
        {
            dirty = false;
            var entry = roster.GetRoster().Find(e => e?.characterData?.id == npcId && !e.isPlayerCharacter);
            if (entry == null) { Close(); return; }
            title.text = "NPC CONTROL • " + entry.characterData.characterName;
            float position = scroll.verticalNormalizedPosition;
            foreach (Transform child in list) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            var granted = Network.NpcControllers(npcId);
            var targets = session.Players.Where(p => !p.host).ToArray();
            foreach (var player in targets)
            {
                var card = DetailUI.Card("PlayerControl", list);
                var row = DetailUI.Rect("Player", card); DetailUI.Horizontal(row, 12); DetailUI.Layout(row, height: 46);
                var name = DetailUI.Label("Name", row, player.name, 21); name.textWrappingMode = TextWrappingModes.NoWrap; name.overflowMode = TextOverflowModes.Ellipsis;
                DetailUI.Layout((RectTransform)name.transform, flexibleWidth: 1); name.alignment = TextAlignmentOptions.Left;
                bool allowed = granted.Contains(player.id); int playerId = player.id;
                var button = DetailUI.Button("ToggleControl", row, allowed ? "Revoke control" : "Grant control", 210, 44);
                if (allowed) button.targetGraphic.color = new Color(.86f, .71f, .43f, 1);
                button.onClick.AddListener(() =>
                {
                    if (Network == null) return;
                    Network.TrySetNpcControl(npcId, playerId, !allowed, out string message);
                    status.text = message; dirty = true;
                });
            }
            if (targets.Length == 0)
            {
                var empty = DetailUI.Label("NoPlayers", list, "No connected players. The DM retains control.", 21);
                DetailUI.Layout((RectTransform)empty.transform, height: 70);
            }
            revokeAll.interactable = granted.Length > 0;
            Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = position;
        }
        public void Close()
        {
            bool wasOpen = IsOpen;
            if (ui != null) ui.SetActive(false);
            if (wasOpen && manager != null)
            {
                manager.suspendMapInteractions = previousMapSuspend;
                manager.suspendSelectionShortcuts = previousShortcutsSuspend;
            }
            if (listening)
            {
                if (roster != null) roster.OnRosterChanged -= Changed;
                if (session != null) session.Changed -= Changed;
                listening = false;
            }
        }
        private void OnDisable() { Close(); }
        private void OnDestroy() { Close(); if (ui != null) Destroy(ui); }
    }
}
