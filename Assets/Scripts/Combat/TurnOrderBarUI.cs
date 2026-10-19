using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DnD.Multiplayer;
using DnD.CombatUI.Details;

public class TurnOrderBarUI : MonoBehaviour
{
    public GameObject cardPrefab;
    public RectTransform contentContainer;
    public Color normalColor = new Color(.55f, .45f, .33f, 1);
    public Color activeColor = new Color(1, .84f, 0, 1);
    public Color selectedColor = new Color(1, .7f, .2f, 1);
    public InitiativeManager initiativeManager;
    public TokenManager tokenManager;
    public ScrollRect scrollRect;
    public RectTransform viewport;
    private string selectedCharacterId, presentedTurnId;
    private RectTransform currentTurnCard;
    private RectTransform roundBadge, reservedRoundViewport;
    private Vector2 originalRoundViewportMin;
    private TMP_Text roundText;
    private readonly List<GameObject> activeCards = new List<GameObject>();
    private readonly List<Sprite> cardSprites = new List<Sprite>();
    private readonly Dictionary<string, string> iconPaths = new Dictionary<string, string>();
    private InitiativeManager boundInitiative;
    private CharacterSelectionManager selection;
    private bool dirty = true;
    private float nextImageCheck;
    private void OnEnable() { Bind(); RefreshRoundCounter(); dirty = true; }
    private void Start() { Bind(); RefreshRoundCounter(); dirty = true; }
    private void Bind()
    {
        if (initiativeManager == null) initiativeManager = FindFirstObjectByType<InitiativeManager>();
        if (tokenManager == null) tokenManager = FindFirstObjectByType<TokenManager>();
        if (boundInitiative != initiativeManager)
        {
            if (boundInitiative != null) { boundInitiative.OnTurnOrderChanged -= ScheduleRefresh; boundInitiative.OnCurrentTurnChanged -= ScheduleRefresh; }
            boundInitiative = initiativeManager;
            if (boundInitiative != null) { boundInitiative.OnTurnOrderChanged += ScheduleRefresh; boundInitiative.OnCurrentTurnChanged += ScheduleRefresh; }
        }
        if (selection != CharacterSelectionManager.Instance)
        {
            if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
            selection = CharacterSelectionManager.Instance;
            if (selection != null) selection.OnSelectionChanged += OnSelectionChanged;
        }
        selectedCharacterId = selection?.SelectedCharacterId;
    }
    private void ScheduleRefresh() { dirty = true; }
    private void OnSelectionChanged(string id) { selectedCharacterId = id; dirty = true; }
    private void LateUpdate()
    {
        if (selection != CharacterSelectionManager.Instance) Bind();
        RefreshRoundCounter();
        if (Time.unscaledTime >= nextImageCheck && initiativeManager != null)
        {
            nextImageCheck = Time.unscaledTime + .5f;
            foreach (var entry in initiativeManager.entries)
            {
                string path = IconPath(entry);
                if (!iconPaths.TryGetValue(entry.characterId, out string old) || old != path) dirty = true;
            }
        }
        if (dirty) { dirty = false; RefreshBar(); }
    }
    // The bar owns BOTH its fixed round badge and transient actor cards. Card
    // rebuilds never remove the badge, and offline combat uses the same display.
    public void RefreshRoundCounter()
    {
        if (roundBadge == null)
        {
            var root = transform as RectTransform;
            if (viewport == null && scrollRect != null) viewport = scrollRect.viewport;
            if (root == null || viewport == null) return;
            if (reservedRoundViewport == null)
            {
                reservedRoundViewport = viewport; originalRoundViewportMin = viewport.offsetMin;
                // A minimum fixed column also handles a viewport which already has
                // reserved space; repeated refreshes never add padding again.
                viewport.offsetMin = new Vector2(Mathf.Max(136, originalRoundViewportMin.x), originalRoundViewportMin.y);
            }
            roundBadge = DetailUI.Rect("SharedCombatRound", root);
            DetailUI.Layout(roundBadge).ignoreLayout = true;
            roundBadge.anchorMin = roundBadge.anchorMax = new Vector2(0, .5f);
            roundBadge.pivot = new Vector2(0, .5f); roundBadge.anchoredPosition = new Vector2(12, 0);
            roundBadge.sizeDelta = new Vector2(112, 54);
            DetailUI.Background(roundBadge, DetailUI.CardColor).raycastTarget = false;
            DetailUI.Border(roundBadge);
            roundText = DetailUI.Label("Value", roundBadge, "", 20);
            var textRect = (RectTransform)roundText.transform; DetailUI.Stretch(textRect);
            textRect.offsetMin = new Vector2(8, 6); textRect.offsetMax = new Vector2(-8, -6);
            roundText.textWrappingMode = TextWrappingModes.NoWrap; roundText.alignment = TextAlignmentOptions.Center;
            roundText.fontStyle = FontStyles.Bold; roundText.enableAutoSizing = true;
            roundText.fontSizeMin = 12; roundText.fontSizeMax = 20;
            roundText.overflowMode = TextOverflowModes.Ellipsis;
        }
        int round = initiativeManager == null ? 0 : initiativeManager.RoundNumber;
        roundBadge.gameObject.SetActive(round > 0);
        if (roundText != null) roundText.text = round > 0 ? "Round " + round : "";
    }
    private static string IconPath(InitiativeManager.InitiativeEntry entry)
    {
        if (DnDFusionBattleImages.TryGetPath(entry.characterId, true, out string shared)) return shared;
        if (DnDFusionSession.Current != null && DnDFusionSession.Current.Connected) return "";
        var data = CharacterDataProvider.GetCharacterData(entry.characterId);
        if (!string.IsNullOrEmpty(data?.iconFileName) && CharacterManager.Instance != null)
            return CharacterManager.Instance.GetIconPath(data.id, data.iconFileName);
        if (!string.IsNullOrEmpty(data?.tokenImagePath)) return data.tokenImagePath;
        return entry.tokenImagePath ?? "";
    }
    private void RefreshBar()
    {
        string currentId = initiativeManager == null ? null : initiativeManager.GetCurrentTurnEntry()?.characterId;
        bool revealTurn = !string.IsNullOrEmpty(currentId) && currentId != presentedTurnId;
        ClearCards();
        if (initiativeManager == null) return;
        for (int i = 0; i < initiativeManager.entries.Count; i++)
        {
            var entry = initiativeManager.entries[i];
            CreateCard(entry, i == initiativeManager.currentTurnIndex, entry.characterId == selectedCharacterId);
        }
        Canvas.ForceUpdateCanvases(); UpdateScrollability();
        if (revealTurn) RevealCurrentTurn();
        presentedTurnId = currentId;
    }
    private void UpdateScrollability()
    {
        if (scrollRect == null || viewport == null || contentContainer == null) return;
        scrollRect.horizontal = contentContainer.rect.width > viewport.rect.width;
        if (!scrollRect.horizontal) scrollRect.normalizedPosition = new Vector2(0, scrollRect.normalizedPosition.y);
    }
    private void CreateCard(InitiativeManager.InitiativeEntry entry, bool active, bool selected)
    {
        if (cardPrefab == null || contentContainer == null) return;
        var card = Instantiate(cardPrefab, contentContainer); activeCards.Add(card);
        var image = card.transform.Find("TokenImage")?.GetComponent<Image>();
        string path = IconPath(entry); iconPaths[entry.characterId] = path;
        Texture2D texture = string.IsNullOrEmpty(path) ? null : BestiaryImageLoader.LoadImage(path);
        TextMeshProUGUI fallback = null;
        if (texture != null && image != null)
        {
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f));
            image.sprite = sprite; image.enabled = true; image.preserveAspect = true; image.raycastTarget = false; cardSprites.Add(sprite);
        }
        else
        {
            if (image != null) image.enabled = false;
            fallback = DetailUI.Label("CharacterName", card.transform, entry.displayName, 14);
            DetailUI.Stretch((RectTransform)fallback.transform); fallback.alignment = TextAlignmentOptions.Center;
            fallback.enableAutoSizing = true; fallback.fontSizeMin = 9; fallback.fontSizeMax = 14;
            fallback.color = active ? DetailUI.Ink : Color.white; fallback.overflowMode = TextOverflowModes.Ellipsis;
        }
        var background = card.GetComponent<Image>();
        if (active && background == null) background = card.AddComponent<Image>();
        if (background != null) background.color = active ? activeColor : selected ? selectedColor : normalColor;
        var rect = card.GetComponent<RectTransform>();
        if (rect != null) rect.sizeDelta = active ? new Vector2(116, 104) : new Vector2(65, 65);
        var button = card.GetComponent<Button>() ?? card.AddComponent<Button>();
        if (active && rect != null)
        {
            currentTurnCard = rect;
            // Keep active styling legible even while a different card is selected.
            button.transition = Selectable.Transition.None;
            button.targetGraphic = background;
            if (background != null) background.canvasRenderer.SetColor(Color.white);
            StyleCurrentTurn(rect, image, fallback, entry.displayName);
        }
        string id = entry.characterId; button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() =>
        {
            CharacterSelectionManager.Instance?.Select(id);
            if (tokenManager != null && tokenManager.CanControl(id) && tokenManager.FindTokenByCharacterId(id) == null)
                tokenManager.SetPendingRosterPlacement(id);
        });
    }
    private void StyleCurrentTurn(RectTransform card, Image portrait, TextMeshProUGUI fallback, string characterName)
    {
        // The viewport is 110 units tall. The entire 104-unit card,
        // including its frame and labels, stays within that viewport.
        var backing = DetailUI.Rect("CurrentTurnBackground", card);
        DetailUI.Layout(backing).ignoreLayout = true; DetailUI.Stretch(backing);
        backing.offsetMin = new Vector2(3, 3); backing.offsetMax = new Vector2(-3, -3);
        DetailUI.Background(backing, DetailUI.Ink).raycastTarget = false;
        backing.SetAsFirstSibling();

        // Reserve a separate portrait area between the two text strips.
        if (portrait != null) PlacePortrait((RectTransform)portrait.transform);
        if (fallback != null)
        {
            PlacePortrait((RectTransform)fallback.transform);
            fallback.color = Color.white;
        }
        var banner = DetailUI.Rect("CurrentTurnBanner", card);
        DetailUI.Layout(banner).ignoreLayout = true;
        banner.anchorMin = new Vector2(0, 1); banner.anchorMax = Vector2.one;
        banner.pivot = new Vector2(.5f, 1); banner.anchoredPosition = new Vector2(0, -2);
        banner.sizeDelta = new Vector2(-4, 18);
        DetailUI.Background(banner, activeColor).raycastTarget = false;
        var title = DetailUI.Label("Label", banner, "CURRENT TURN", 13);
        DetailUI.Stretch((RectTransform)title.transform);
        title.alignment = TextAlignmentOptions.Center; title.fontStyle = FontStyles.Bold;
        title.textWrappingMode = TextWrappingModes.NoWrap;

        var name = DetailUI.Label("CurrentTurnName", card, characterName, 12);
        var nameRect = (RectTransform)name.transform;
        DetailUI.Layout(nameRect).ignoreLayout = true;
        nameRect.anchorMin = Vector2.zero; nameRect.anchorMax = new Vector2(1, 0);
        nameRect.pivot = new Vector2(.5f, 0); nameRect.anchoredPosition = new Vector2(0, 2);
        nameRect.sizeDelta = new Vector2(-10, 16);
        name.color = DetailUI.CardColor; name.fontStyle = FontStyles.Bold;
        name.alignment = TextAlignmentOptions.Center; name.textWrappingMode = TextWrappingModes.NoWrap;
        name.enableAutoSizing = true; name.fontSizeMin = 10; name.fontSizeMax = 12;
        name.overflowMode = TextOverflowModes.Ellipsis;
    }
    private static void PlacePortrait(RectTransform portrait)
    {
        DetailUI.Layout(portrait).ignoreLayout = true;
        portrait.anchorMin = portrait.anchorMax = new Vector2(.5f, .5f);
        portrait.pivot = new Vector2(.5f, .5f);
        portrait.anchoredPosition = new Vector2(0, -1); portrait.sizeDelta = new Vector2(64, 64);
    }
    private void RevealCurrentTurn()
    {
        if (scrollRect == null || !scrollRect.horizontal || viewport == null || currentTurnCard == null ||
            contentContainer == null || contentContainer.parent != viewport || viewport.rect.width <= 0) return;
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, currentTurnCard);
        float shift = bounds.min.x < viewport.rect.xMin ? viewport.rect.xMin - bounds.min.x :
            bounds.max.x > viewport.rect.xMax ? viewport.rect.xMax - bounds.max.x : 0;
        if (Mathf.Abs(shift) < .1f) return;
        scrollRect.StopMovement();
        contentContainer.anchoredPosition += new Vector2(shift, 0);
    }
    private void ClearCards()
    {
        foreach (var card in activeCards) if (card != null) { card.SetActive(false); Destroy(card); }
        foreach (var sprite in cardSprites) if (sprite != null) Destroy(sprite);
        activeCards.Clear(); cardSprites.Clear(); iconPaths.Clear(); currentTurnCard = null;
    }
    private void OnDisable()
    {
        if (boundInitiative != null) { boundInitiative.OnTurnOrderChanged -= ScheduleRefresh; boundInitiative.OnCurrentTurnChanged -= ScheduleRefresh; }
        if (selection != null) selection.OnSelectionChanged -= OnSelectionChanged;
        boundInitiative = null; selection = null; presentedTurnId = null; ClearCards();
    }
    private void OnDestroy()
    {
        ClearCards();
        if (reservedRoundViewport != null) reservedRoundViewport.offsetMin = originalRoundViewportMin;
        if (roundBadge != null) Destroy(roundBadge.gameObject);
    }
}
