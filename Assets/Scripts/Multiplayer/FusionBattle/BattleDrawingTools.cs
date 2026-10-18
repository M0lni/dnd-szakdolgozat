using DnD.CombatUI.Details;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Multiplayer
{
    public static class BattleDrawingTools
    {
        // Drawing tools are located in the lower panel. The sidebar exposes
        // a compact drawing-only eraser.
        public static Button CreateEraser(BattleSidebarTabs sidebar)
        {
            var button = DetailUI.Button("SharedDrawingEraser", sidebar.transform, "Erase drawings", -1, 30);
            button.transform.SetSiblingIndex(sidebar.rosterButton.transform.parent.GetSiblingIndex() + 1);
            var text = button.GetComponentInChildren<TMP_Text>(); text.fontSize = 15; text.enableAutoSizing = true; text.fontSizeMin = 12; text.fontSizeMax = 15;
            button.onClick.AddListener(sidebar.EraseDrawings); return button;
        }
    }
}
