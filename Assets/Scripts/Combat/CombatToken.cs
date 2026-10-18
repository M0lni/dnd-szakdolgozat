using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.IO;
using UnityEngine.EventSystems;

[RequireComponent(typeof(RectTransform), typeof(Image))]
public class CombatToken : MonoBehaviour, IMapPointerTarget, IPointerDownHandler, IPointerUpHandler
{
    public string characterId = "";
    public int gridX;
    public int gridY;
    public bool isPlayerCharacter = true;
    public uint ownerNetId;

    private RectTransform rectTransform;
    private Image image;
    private MapManager mapManager;
    private bool isSelected;
    private Sprite defaultIconSprite;
    private Sprite currentIconSprite;
    // Non-null only for textures loaded privately from a player icon file.
    // Bestiary textures belong to BestiaryImageLoader, never to this token.
    private Texture2D ownedIconTexture;
    private string loadedCharacterId;
    private TMP_Text fallbackLabel;

    void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        image = GetComponent<Image>();
        defaultIconSprite = image.sprite;
        image.raycastTarget = true;
        image.preserveAspect = true;
    }
    void Start() { UpdateVisualPosition(); LoadIconFromLocalData(); }
    void OnDestroy() { ClearCurrentIcon(); }

    public void SetMapManager(MapManager owner) { mapManager = owner; }
    // A Button on the token can stop EventSystem's normal parent dispatch.
    // Forward the gesture to the same surface used by empty map cells.
    public void OnPointerDown(PointerEventData data)
    {
        GetComponentInParent<MapEditorInputSurface>()?.OnPointerDown(data);
    }
    public void OnPointerUp(PointerEventData data)
    {
        GetComponentInParent<MapEditorInputSurface>()?.OnPointerUp(data);
    }
    public void UpdateVisualPosition()
    {
        if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
        if (mapManager == null) mapManager = FindObjectOfType<MapManager>();
        float cellSize = mapManager != null ? mapManager.cellBaseSize * mapManager.GetCurrentZoom() : 64f;
        rectTransform.anchorMin = rectTransform.anchorMax = new Vector2(0, 1);
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.anchoredPosition = new Vector2((gridX + 0.5f) * cellSize, -(gridY + 0.5f) * cellSize);
        rectTransform.sizeDelta = Vector2.one * cellSize * 0.85f;
        rectTransform.localRotation = Quaternion.identity;
    }

    public void RefreshIcon()
    { loadedCharacterId = null; LoadIconFromLocalData(); }

    void LoadIconFromLocalData()
    {
        // Explicit refresh and Start can both run; do not load the same icon twice.
        if (loadedCharacterId == characterId && currentIconSprite != null) return;
        ClearCurrentIcon();
        ShowFallbackName();
        if (string.IsNullOrEmpty(characterId)) return;
        CharacterData data = CharacterDataProvider.GetCharacterData(characterId);
        if (data == null) return;
        if (DnD.Multiplayer.DnDFusionBattleImages.TryGetPath(characterId, true, out string sharedPath) && TryLoadImagePath(sharedPath))
        { loadedCharacterId = characterId; return; }
        if (TryLoadPlayerIcon(data) || TryLoadBestiaryToken(data))
        { loadedCharacterId = characterId; return; }
        // Missing/receiving images retain a named placeholder until the cache is ready.
    }

    bool TryLoadPlayerIcon(CharacterData data)
    {
        if (string.IsNullOrEmpty(data.iconFileName) || CharacterManager.Instance == null) return false;
        string path = CharacterManager.Instance.GetIconPath(data.id, data.iconFileName);
        return TryLoadImagePath(path);
    }
    bool TryLoadImagePath(string path)
    {
        if (!File.Exists(path)) return false;
        Texture2D texture = null;
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            texture = new Texture2D(2, 2);
            if (!texture.LoadImage(bytes)) { Destroy(texture); return false; }
            ApplyTextureAsSprite(texture);
            ownedIconTexture = texture;
            return true;
        }
        catch (System.Exception ex)
        {
            if (texture != null) Destroy(texture);
            Debug.LogWarning($"[CombatToken] Unable to load the character icon: {ex.Message}");
            return false;
        }
    }
    bool TryLoadBestiaryToken(CharacterData data)
    {
        Texture2D texture = BestiaryImageLoader.LoadTokenImage(data);
        if (texture == null) return false;
        ApplyTextureAsSprite(texture);
        return true;
    }
    void ApplyTextureAsSprite(Texture2D texture)
    {
        currentIconSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        image.sprite = currentIconSprite;
        if (fallbackLabel != null) fallbackLabel.gameObject.SetActive(false);
    }
    void ClearCurrentIcon()
    {
        if (image != null) image.sprite = defaultIconSprite;
        if (currentIconSprite != null) Destroy(currentIconSprite);
        if (ownedIconTexture != null) Destroy(ownedIconTexture);
        currentIconSprite = null;
        ownedIconTexture = null;
        loadedCharacterId = null;
    }
    public void SetSelected(bool selected)
    {
        isSelected = selected;
        rectTransform.localScale = selected ? Vector3.one * 1.15f : Vector3.one;
    }
    public bool IsSelected() => isSelected;

    void ShowFallbackName()
    {
        var data = CharacterDataProvider.GetCharacterData(characterId);
        if (fallbackLabel == null)
        {
            var label = new GameObject("TokenNamePlaceholder", typeof(RectTransform), typeof(CanvasRenderer));
            label.transform.SetParent(transform, false);
            fallbackLabel = label.AddComponent<TextMeshProUGUI>();
            fallbackLabel.raycastTarget = false; fallbackLabel.richText = false;
            fallbackLabel.alignment = TextAlignmentOptions.Center;
            fallbackLabel.enableAutoSizing = true; fallbackLabel.fontSizeMin = 8; fallbackLabel.fontSizeMax = 24;
            fallbackLabel.color = new Color(.12f, .09f, .06f, 1);
            var rect = (RectTransform)label.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        string name = data?.characterName ?? "?";
        fallbackLabel.text = name.Length <= 3 ? name : name.Substring(0, 3);
        fallbackLabel.gameObject.SetActive(true);
    }
}
