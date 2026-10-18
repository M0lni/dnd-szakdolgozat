using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Traits
{
    public sealed class TraitDetailsPanel : MonoBehaviour
    {
        public GameObject panelRoot;
        public TMP_Text titleText, descriptionText;
        public Button closeButton;
        public ScrollRect scrollRect;
        private int version;
        private void Awake() { closeButton.onClick.AddListener(Hide); panelRoot.SetActive(false); }
        public int ShowLoading(string name) { ShowText(name, "Loading…"); return version; }
        public bool Accepts(int token) => token == version && panelRoot.activeSelf;
        public void Show(TraitRecord record, int token)
        { if (Accepts(token)) SetText(record.Index.Name + " [" + record.Index.Source + "]", record.Description); }
        public void ShowError(string error, int token) { if (Accepts(token)) SetText("Unable to load trait", error); }
        public void ShowText(string name, string description)
        { version++; panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling(); SetText(name, description); }
        private void SetText(string name, string description)
        {
            titleText.richText = descriptionText.richText = false;
            titleText.text = name; descriptionText.text = description;
            Canvas.ForceUpdateCanvases(); scrollRect.verticalNormalizedPosition = 1;
        }
        public void Hide() { version++; if (panelRoot != null) panelRoot.SetActive(false); }
        private void OnDestroy() { if (closeButton != null) closeButton.onClick.RemoveListener(Hide); }
    }
}
