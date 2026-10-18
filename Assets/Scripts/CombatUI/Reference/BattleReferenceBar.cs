using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Reference
{
    public sealed class BattleReferenceBar : MonoBehaviour
    {
        public Button backButton, spellsButton, itemsButton, actionsButton, conditionsButton, endTurnButton;
        public BattleSpellBrowser spellBrowser;
        public BattleItemBrowser itemBrowser;
        public BattleActionBrowser actionBrowser;
        public BattleConditionBrowser conditionBrowser;
        private void OnEnable() { if(spellsButton!=null)spellsButton.onClick.AddListener(OpenSpells); if(itemsButton!=null)itemsButton.onClick.AddListener(OpenItems); if(actionsButton!=null)actionsButton.onClick.AddListener(OpenActions); if(conditionsButton!=null)conditionsButton.onClick.AddListener(OpenConditions); }
        private void OnDisable() { if(spellsButton!=null)spellsButton.onClick.RemoveListener(OpenSpells); if(itemsButton!=null)itemsButton.onClick.RemoveListener(OpenItems); if(actionsButton!=null)actionsButton.onClick.RemoveListener(OpenActions); if(conditionsButton!=null)conditionsButton.onClick.RemoveListener(OpenConditions); }
        public void OpenSpells() { if(conditionBrowser!=null)conditionBrowser.Hide(); if(actionBrowser!=null)actionBrowser.Hide(); if(itemBrowser!=null)itemBrowser.Hide(); if(spellBrowser!=null)spellBrowser.Show(); }
        public void OpenItems() { if(conditionBrowser!=null)conditionBrowser.Hide(); if(actionBrowser!=null)actionBrowser.Hide(); if(spellBrowser!=null)spellBrowser.Hide(); if(itemBrowser!=null)itemBrowser.Show(); }
        public void OpenActions() { if(conditionBrowser!=null)conditionBrowser.Hide(); if(spellBrowser!=null)spellBrowser.Hide(); if(itemBrowser!=null)itemBrowser.Hide(); if(actionBrowser!=null)actionBrowser.Show(); }
        public void OpenConditions() { if(spellBrowser!=null)spellBrowser.Hide(); if(itemBrowser!=null)itemBrowser.Hide(); if(actionBrowser!=null)actionBrowser.Hide(); if(conditionBrowser!=null)conditionBrowser.Show(); }
        // Back and End Turn retain their existing persistent listeners and availability.
    }
}
