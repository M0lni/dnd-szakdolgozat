using TMPro;
using UnityEngine;

namespace DnD.Items
{
    public sealed class InventorySummaryRowUI : MonoBehaviour
    {
        public TMP_Text nameText;
        public TMP_Text quantityText;

        public void Bind(InventoryItemData item)
        {
            if (nameText != null) { nameText.richText = false; nameText.text = item.name; }
            if (quantityText != null) { quantityText.richText = false; quantityText.text = "×" + item.quantity; }
        }
    }
}
