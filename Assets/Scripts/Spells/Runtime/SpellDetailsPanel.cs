using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellDetailsPanel : MonoBehaviour
    {
        public GameObject panelRoot;
        public TMP_Text nameText;
        public TMP_Text descriptionText;
        public Button closeButton;
        public ScrollRect scrollRect;
        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        public int RequestVersion { get; private set; }

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (nameText != null) nameText.richText = false;
            if (descriptionText != null) descriptionText.richText = false;
            Hide();
        }

        // The token belongs to this shared panel; requests from either UI cannot overwrite newer requests.
        public int ShowLoading(string name)
        {
            RequestVersion++;
            if (panelRoot != null) { panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling(); }
            if (nameText != null) nameText.text = name;
            Text("Loading spell details…");
            return RequestVersion;
        }

        public void Show(SpellRecord record, int version)
        {
            if (!Accepts(version)) return;
            if (nameText != null) nameText.text = record.Name;
            Text(record.Description);
        }

        public void ShowError(string error, int version)
        {
            if (Accepts(version)) Text("Unable to load this spell.\n\n" + error);
        }

        public bool Accepts(int version) => this != null && isActiveAndEnabled && IsOpen && version == RequestVersion;

        public void Hide()
        {
            RequestVersion++;
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void Text(string value)
        {
            if (descriptionText != null) { descriptionText.richText = false; descriptionText.text = value; }
            Canvas.ForceUpdateCanvases();
            if (scrollRect != null) { scrollRect.StopMovement(); scrollRect.verticalNormalizedPosition = 1; }
        }

        private void OnDisable() => Hide();
        private void OnDestroy() { if (closeButton != null) closeButton.onClick.RemoveListener(Hide); }
    }
}
