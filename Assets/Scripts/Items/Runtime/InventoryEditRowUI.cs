using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class InventoryEditRowUI : MonoBehaviour
    {
        public TMP_Text nameText;
        public TMP_Text metadataText;
        public TMP_Text damageText;
        public TMP_Text rangeText;
        public TMP_InputField quantityInput;
        public Button increaseButton;
        public Button decreaseButton;
        public Button upButton;
        public Button downButton;
        public Button detailsButton;
        public Button removeButton;
        public string EntryId { get; private set; }

        private Action<string, string> setQuantity;
        private Action<string, int> adjustQuantity;
        private Action<string, int> move;
        private Action<string> details;
        private Action<string> remove;

        private void Awake()
        {
            if (quantityInput != null) quantityInput.onEndEdit.AddListener(OnQuantity);
            if (increaseButton != null) increaseButton.onClick.AddListener(Increase);
            if (decreaseButton != null) decreaseButton.onClick.AddListener(Decrease);
            if (upButton != null) upButton.onClick.AddListener(Up);
            if (downButton != null) downButton.onClick.AddListener(Down);
            if (detailsButton != null) detailsButton.onClick.AddListener(Details);
            if (removeButton != null) removeButton.onClick.AddListener(Remove);
        }

        public void Bind(InventoryItemData item, int index, int count,
            Action<string, string> onSetQuantity, Action<string, int> onAdjustQuantity,
            Action<string, int> onMove, Action<string> onDetails, Action<string> onRemove)
        {
            EntryId = item.entryId;
            setQuantity = onSetQuantity;
            adjustQuantity = onAdjustQuantity;
            move = onMove;
            details = onDetails;
            remove = onRemove;
            SetText(nameText, item.name);
            SetText(metadataText, string.IsNullOrEmpty(item.itemId) ? "Legacy item" :
                item.source + " | " + item.type);
            SetText(damageText, item.damage);
            SetText(rangeText, item.range);
            if (quantityInput != null) quantityInput.SetTextWithoutNotify(item.quantity.ToString(CultureInfo.InvariantCulture));
            if (increaseButton != null) increaseButton.interactable = item.quantity < int.MaxValue;
            if (decreaseButton != null) decreaseButton.interactable = item.quantity > 1;
            if (upButton != null) upButton.interactable = index > 0;
            if (downButton != null) downButton.interactable = index + 1 < count;
            if (detailsButton != null) detailsButton.interactable = !string.IsNullOrEmpty(item.itemId) && onDetails != null;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null) { text.richText = false; text.text = value ?? "—"; }
        }

        private void OnQuantity(string value) => setQuantity?.Invoke(EntryId, value);
        private void Increase() => adjustQuantity?.Invoke(EntryId, 1);
        private void Decrease() => adjustQuantity?.Invoke(EntryId, -1);
        private void Up() => move?.Invoke(EntryId, -1);
        private void Down() => move?.Invoke(EntryId, 1);
        private void Details() => details?.Invoke(EntryId);
        private void Remove() => remove?.Invoke(EntryId);

        private void OnDestroy()
        {
            if (quantityInput != null) quantityInput.onEndEdit.RemoveListener(OnQuantity);
            if (increaseButton != null) increaseButton.onClick.RemoveListener(Increase);
            if (decreaseButton != null) decreaseButton.onClick.RemoveListener(Decrease);
            if (upButton != null) upButton.onClick.RemoveListener(Up);
            if (downButton != null) downButton.onClick.RemoveListener(Down);
            if (detailsButton != null) detailsButton.onClick.RemoveListener(Details);
            if (removeButton != null) removeButton.onClick.RemoveListener(Remove);
        }
    }
}
