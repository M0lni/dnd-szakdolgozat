using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class InventoryPanelUI : MonoBehaviour
    {
        public CharacterSheetUI characterSheet;
        public ItemBrowser itemBrowser;
        public ItemCatalog catalog;
        public ItemDetailsPanel detailsPanel;
        public RectTransform summaryContent;
        public InventorySummaryRowUI summaryRowPrefab;
        public TMP_Text summaryEmptyText;
        public TMP_Text summaryMoneyText;
        public TMP_Text summaryStatusText;
        public Button editButton;
        public GameObject editorRoot;
        public RectTransform editContent;
        public InventoryEditRowUI editRowPrefab;
        public TMP_Text editEmptyText;
        public TMP_Text editStatusText;
        public TMP_InputField goldInput;
        public TMP_InputField silverInput;
        public TMP_InputField copperInput;
        public Button addItemsButton;
        public Button applyButton;
        public Button cancelButton;
        public Button closeButton;

        private readonly List<InventorySummaryRowUI> summaryRows = new List<InventorySummaryRowUI>();
        private readonly List<InventoryEditRowUI> editRows = new List<InventoryEditRowUI>();
        private CharacterData current;
        private InventoryEditSession session;
        private int contextVersion;
        private int detailsVersion;
        private int pendingAdds;
        private bool ready;

        private void Awake()
        {
            ready = itemBrowser != null && catalog != null && detailsPanel != null && summaryContent != null &&
                summaryRowPrefab != null && editorRoot != null && editContent != null && editRowPrefab != null &&
                goldInput != null && silverInput != null && copperInput != null;
            if (!ready)
            {
                Debug.LogError("[InventoryPanelUI] Missing inventory UI or catalogue references.", this);
                enabled = false;
                return;
            }
            if (editButton != null) editButton.onClick.AddListener(OpenEdit);
            if (addItemsButton != null) addItemsButton.onClick.AddListener(OpenItemBrowser);
            if (applyButton != null) applyButton.onClick.AddListener(ApplyEdit);
            if (cancelButton != null) cancelButton.onClick.AddListener(CancelEdit);
            if (closeButton != null) closeButton.onClick.AddListener(CancelEdit);
            editorRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (!ready) return;
            itemBrowser.AddRequested += AddRequested;
            if (characterSheet != null)
            {
                characterSheet.CurrentCharacterChanged += BindCharacter;
                characterSheet.CanSaveRequested += CanSaveCharacter;
                BindCharacter(characterSheet.CurrentCharacter);
            }
            else BindCharacter(current);
        }

        // A future combat adapter can bind the roster's live character here.
        public void BindCharacter(CharacterData character)
        {
            CancelEdit();
            current = character;
            if (current != null) InventoryData.EnsureInitialized(current);
            itemBrowser.SetAddEnabled(current != null);
            RefreshSummary();
            SetStatus("");
            UpdateButtons();
        }

        public void OpenEdit()
        {
            if (!ready || !isActiveAndEnabled || current == null || pendingAdds > 0 || session != null) return;
            contextVersion++;
            session = new InventoryEditSession(current);
            goldInput.SetTextWithoutNotify(session.Gold.ToString(CultureInfo.InvariantCulture));
            silverInput.SetTextWithoutNotify(session.Silver.ToString(CultureInfo.InvariantCulture));
            copperInput.SetTextWithoutNotify(session.Copper.ToString(CultureInfo.InvariantCulture));
            editorRoot.SetActive(true);
            editorRoot.transform.SetAsLastSibling();
            RefreshEditRows();
            SetStatus("Use Apply to update the character, then Save on the character sheet.");
            UpdateButtons();
        }

        public void ApplyEdit()
        {
            if (session == null || pendingAdds > 0 || !CommitQuantityInputs()) return;
            if (!session.TryApply(current, goldInput.text, silverInput.text, copperInput.text, out string error))
            {
                SetStatus(error);
                return;
            }
            CancelEdit();
            RefreshSummary();
            SetStatus("Inventory updated. Use Save to keep these changes.");
        }

        public void CancelEdit()
        {
            contextVersion++;
            detailsVersion++;
            pendingAdds = 0;
            session = null;
            StopAllCoroutines();
            if (editorRoot != null) editorRoot.SetActive(false);
            if (detailsPanel != null) detailsPanel.Hide();
            if (itemBrowser != null) itemBrowser.Hide();
            UpdateButtons();
        }

        private void OpenItemBrowser()
        {
            if (session != null && CommitQuantityInputs()) itemBrowser.Show();
        }

        private void AddRequested(ItemIndexEntry entry)
        {
            if (!ready || !isActiveAndEnabled || current == null) return;
            var target = current;
            var draft = session;
            int version = contextVersion;
            pendingAdds++;
            UpdateButtons();
            itemBrowser.ShowMessage("Loading " + entry.Name + "…");
            catalog.LoadItem(entry, record =>
            {
                if (!CanFinishAdd(target, draft, version)) return;
                pendingAdds--;
                var items = draft == null ? target.inventoryItems : draft.Items;
                if (InventoryData.TryAdd(items, entry, record, out var added, out string error))
                {
                    if (draft == null) RefreshSummary();
                    else RefreshEditRows();
                    string message = "Added " + added.name + ". Quantity: " + added.quantity +
                        (draft == null ? ". Use Save to keep changes." : ". Use Apply to keep this edit.");
                    SetStatus(message);
                    itemBrowser.ShowMessage(message);
                }
                else { SetStatus(error); itemBrowser.ShowMessage(error); }
                UpdateButtons();
            }, error =>
            {
                if (!CanFinishAdd(target, draft, version)) return;
                pendingAdds--;
                SetStatus("Unable to add item. " + error);
                itemBrowser.ShowMessage("Unable to add item. " + error);
                UpdateButtons();
            });
        }

        private bool CanFinishAdd(CharacterData target, InventoryEditSession draft, int version) =>
            this != null && isActiveAndEnabled && contextVersion == version &&
            ReferenceEquals(current, target) && ReferenceEquals(session, draft);

        private bool CanSaveCharacter()
        {
            if (pendingAdds > 0)
            {
                SetStatus("Items are still loading. Please wait, then Save.");
                return false;
            }
            if (session != null)
            {
                SetStatus("Apply or cancel the inventory edit before saving the character.");
                return false;
            }
            return true;
        }

        private void RefreshSummary()
        {
            int count = current == null ? 0 : current.inventoryItems.Count;
            while (summaryRows.Count < count)
                summaryRows.Add(Instantiate(summaryRowPrefab, summaryContent));
            for (int i = 0; i < summaryRows.Count; i++)
            {
                if (i < count) summaryRows[i].Bind(current.inventoryItems[i]);
                summaryRows[i].gameObject.SetActive(i < count);
            }
            if (summaryEmptyText != null)
            {
                summaryEmptyText.text = current == null ? "No character selected." : "Inventory is empty.";
                summaryEmptyText.gameObject.SetActive(count == 0);
            }
            if (summaryMoneyText != null)
            {
                summaryMoneyText.richText = false;
                summaryMoneyText.text = current == null ? "GP 0   SP 0   CP 0" :
                    "GP " + current.goldPieces + "   SP " + current.silverPieces + "   CP " + current.copperPieces;
            }
        }

        private void RefreshEditRows()
        {
            if (session == null) return;
            while (editRows.Count < session.Items.Count)
                editRows.Add(Instantiate(editRowPrefab, editContent));
            for (int i = 0; i < editRows.Count; i++)
            {
                if (i < session.Items.Count) BindEditRow(editRows[i], i);
                editRows[i].gameObject.SetActive(i < session.Items.Count);
            }
            if (editEmptyText != null) editEmptyText.gameObject.SetActive(session.Items.Count == 0);
        }

        private void BindEditRow(InventoryEditRowUI row, int index) => row.Bind(session.Items[index], index,
            session.Items.Count, SetQuantity, AdjustQuantity, Move, OpenDetails, Remove);

        private void SetQuantity(string id, string text)
        {
            if (session == null) return;
            if (!InventoryData.TrySetQuantity(session.Items, id, text, out string error)) { SetStatus(error); return; }
            for (int i = 0; i < session.Items.Count && i < editRows.Count; i++)
                if (session.Items[i].entryId == id) { BindEditRow(editRows[i], i); break; }
            SetStatus("");
        }

        private bool CommitQuantityInputs(string skipId = null)
        {
            if (session == null) return false;
            foreach (var row in editRows)
            {
                if (!row.gameObject.activeSelf || row.EntryId == skipId || row.quantityInput == null) continue;
                if (!InventoryData.TrySetQuantity(session.Items, row.EntryId, row.quantityInput.text, out string error))
                {
                    SetStatus(error);
                    return false;
                }
            }
            return true;
        }

        private void AdjustQuantity(string id, int delta)
        {
            if (!CommitQuantityInputs()) return;
            var item = InventoryData.Find(session.Items, id);
            if (item == null || (delta > 0 && item.quantity == int.MaxValue) || (delta < 0 && item.quantity == 1)) return;
            item.quantity += delta;
            RefreshEditRows();
            SetStatus("");
        }

        private void Move(string id, int direction)
        {
            if (CommitQuantityInputs() && InventoryData.Move(session.Items, id, direction)) RefreshEditRows();
        }

        private void Remove(string id)
        {
            if (CommitQuantityInputs(id) && InventoryData.Remove(session.Items, id))
            {
                RefreshEditRows();
                SetStatus("");
            }
        }

        private void OpenDetails(string id)
        {
            if (session == null) return;
            var item = InventoryData.Find(session.Items, id);
            if (item == null || string.IsNullOrEmpty(item.itemId)) return;
            int version = ++detailsVersion;
            detailsPanel.ShowLoading(item.ToIndexEntry());
            StartCoroutine(LoadDetails(item.Copy(), version, contextVersion));
        }

        private IEnumerator LoadDetails(InventoryItemData item, int version, int context)
        {
            if (!catalog.IsLoaded) catalog.LoadIndex();
            while (catalog.IsLoading)
            {
                if (!CanShowDetails(version, context)) yield break;
                yield return null;
            }
            if (!CanShowDetails(version, context)) yield break;
            if (!catalog.IsLoaded) { detailsPanel.ShowError(catalog.LastError ?? "Unable to load the item index."); yield break; }
            if (!catalog.TryGetEntry(item.itemId, out var entry) || entry.Source != item.source)
            {
                detailsPanel.ShowError("This item is no longer available in the installed catalogue.");
                yield break;
            }
            detailsPanel.ShowLoading(entry);
            catalog.LoadItem(entry,
                record => { if (CanShowDetails(version, context)) detailsPanel.Show(entry, record); },
                error => { if (CanShowDetails(version, context)) detailsPanel.ShowError(error); });
        }

        private bool CanShowDetails(int version, int context) => this != null && isActiveAndEnabled &&
            session != null && version == detailsVersion && context == contextVersion && detailsPanel.IsOpen;

        private void SetStatus(string text)
        {
            var label = session == null ? summaryStatusText : editStatusText;
            if (label != null)
            {
                label.richText = false;
                label.text = text;
                if (session == null) label.gameObject.SetActive(!string.IsNullOrEmpty(text));
            }
        }

        private void UpdateButtons()
        {
            if (editButton != null) editButton.interactable = current != null && pendingAdds == 0;
            if (applyButton != null) applyButton.interactable = session != null && pendingAdds == 0;
        }

        private void OnDisable()
        {
            if (characterSheet != null)
            {
                characterSheet.CurrentCharacterChanged -= BindCharacter;
                characterSheet.CanSaveRequested -= CanSaveCharacter;
            }
            if (itemBrowser != null) { itemBrowser.AddRequested -= AddRequested; itemBrowser.SetAddEnabled(false); }
            CancelEdit();
        }

        private void OnDestroy()
        {
            if (editButton != null) editButton.onClick.RemoveListener(OpenEdit);
            if (addItemsButton != null) addItemsButton.onClick.RemoveListener(OpenItemBrowser);
            if (applyButton != null) applyButton.onClick.RemoveListener(ApplyEdit);
            if (cancelButton != null) cancelButton.onClick.RemoveListener(CancelEdit);
            if (closeButton != null) closeButton.onClick.RemoveListener(CancelEdit);
        }
    }
}
