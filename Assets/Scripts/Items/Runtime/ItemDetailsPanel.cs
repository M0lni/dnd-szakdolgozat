using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Items
{
    public sealed class ItemDetailsPanel : MonoBehaviour
    {
        public GameObject panelRoot;
        public Button closeButton;
        public TMP_Text nameText;
        public TMP_Text subtitleText;
        public TMP_Text descriptionText;
        public ScrollRect scrollRect;
        public GameObject imageSection;
        public RawImage itemImage;
        public AspectRatioFitter imageAspect;
        public TMP_Text imageStatusText;
        public TMP_Text imageCaptionText;
        public TMP_Text imageCounterText;
        public Button previousImageButton;
        public Button nextImageButton;

        private List<ItemImageInfo> images = new List<ItemImageInfo>();
        private int imageIndex;
        private int imageVersion;
        private Texture2D ownedTexture;

        private void Awake()
        {
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (previousImageButton != null) previousImageButton.onClick.AddListener(PreviousImage);
            if (nextImageButton != null) nextImageButton.onClick.AddListener(NextImage);
            if (nameText != null) nameText.richText = false;
            if (subtitleText != null) subtitleText.richText = false;
            if (descriptionText != null) descriptionText.richText = false;
            if (imageCaptionText != null) imageCaptionText.richText = false;
            Hide();
        }

        public void ShowLoading(ItemIndexEntry entry)
        {
            ClearImage();
            if (panelRoot != null) { panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling(); }
            if (nameText != null) nameText.text = entry.Name;
            if (subtitleText != null) subtitleText.text = MakeSubtitle(entry, null);
            if (descriptionText != null) descriptionText.text = "Loading item details…";
            if (imageSection != null) imageSection.SetActive(false);
            ScrollToTop();
        }

        public void Show(ItemIndexEntry entry, ItemRecord record)
        {
            if (panelRoot != null) panelRoot.SetActive(true);
            if (nameText != null) nameText.text = record.Name;
            if (subtitleText != null) subtitleText.text = MakeSubtitle(entry, record);
            // The converter already includes stats, rules, fluff and related descriptions.
            if (descriptionText != null) descriptionText.text = record.Description;
            images = record.Images ?? new List<ItemImageInfo>();
            imageIndex = 0;
            if (imageSection != null) imageSection.SetActive(images.Count > 0);
            ShowCurrentImage();
            ScrollToTop();
        }

        public void ShowError(string error)
        {
            if (descriptionText != null) descriptionText.text = "Unable to load this item.\n\n" + error;
            ClearImage();
            if (imageSection != null) imageSection.SetActive(false);
            ScrollToTop();
        }

        public void Hide()
        {
            ClearImage();
            images = new List<ItemImageInfo>();
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        private static string MakeSubtitle(ItemIndexEntry entry, ItemRecord record)
        {
            string page = record != null && record.Page.HasValue ? ", p. " + record.Page.Value : "";
            return entry.Source + page + "  |  " + ItemCatalogData.RarityLabel(entry.Rarity) + "  |  " + entry.Type;
        }

        private void PreviousImage() { if (imageIndex > 0) { imageIndex--; ShowCurrentImage(); } }
        private void NextImage() { if (imageIndex + 1 < images.Count) { imageIndex++; ShowCurrentImage(); } }

        private void ShowCurrentImage()
        {
            ClearImage();
            if (previousImageButton != null) previousImageButton.interactable = imageIndex > 0;
            if (nextImageButton != null) nextImageButton.interactable = imageIndex + 1 < images.Count;
            if (imageCounterText != null) imageCounterText.text = images.Count == 0 ? "" : (imageIndex + 1) + " / " + images.Count;
            if (images.Count == 0) return;
            var image = images[imageIndex];
            if (imageCaptionText != null)
                imageCaptionText.text = image == null ? "" : (image.Title ?? "") +
                    (string.IsNullOrEmpty(image.Credit) ? "" : "\nCredit: " + image.Credit);
            if (image == null || string.IsNullOrWhiteSpace(image.Path) || image.Kind != "internal")
            {
                SetImageStatus("No local image available.");
                return;
            }
            SetImageStatus("Loading image…");
            StartCoroutine(LoadImageRoutine(image.Path, imageVersion));
        }

        private IEnumerator LoadImageRoutine(string path, int version)
        {
            byte[] bytes = null;
            string error = null;
            yield return ItemStreamingAssets.ReadBytes(path, value => bytes = value, value => error = value);
            // Closing/changing an item or image invalidates older requests.
            if (version != imageVersion || !IsOpen) yield break;
            if (error == null) ownedTexture = ItemImageDecoder.Decode(bytes, out error);
            if (error != null || ownedTexture == null)
            {
                SetImageStatus("Unable to load this image.");
                Debug.LogWarning("[ItemDetailsPanel] " + path + ": " + error, this);
                yield break;
            }
            if (itemImage != null)
            {
                itemImage.texture = ownedTexture;
                itemImage.enabled = true;
            }
            if (imageAspect != null) imageAspect.aspectRatio = (float)ownedTexture.width / ownedTexture.height;
            SetImageStatus("");
        }

        private void SetImageStatus(string status)
        {
            if (imageStatusText != null)
            {
                imageStatusText.text = status;
                imageStatusText.gameObject.SetActive(!string.IsNullOrEmpty(status));
            }
        }

        private void ClearImage()
        {
            imageVersion++;
            StopAllCoroutines();
            if (itemImage != null) { itemImage.texture = null; itemImage.enabled = false; }
            if (ownedTexture != null) Destroy(ownedTexture);
            ownedTexture = null;
        }

        private void ScrollToTop()
        {
            Canvas.ForceUpdateCanvases();
            if (scrollRect == null) return;
            scrollRect.StopMovement();
            scrollRect.verticalNormalizedPosition = 1;
        }

        private void OnDisable() => ClearImage();

        private void OnDestroy()
        {
            ClearImage();
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (previousImageButton != null) previousImageButton.onClick.RemoveListener(PreviousImage);
            if (nextImageButton != null) nextImageButton.onClick.RemoveListener(NextImage);
        }
    }
}
