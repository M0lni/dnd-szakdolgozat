using UnityEngine;
using UnityEngine.UI;
using System;
using TMPro;

/// <summary>
/// Egyetlen sor a jobb oldali panel "Combat Setup" listájában.
/// Ez a script a rosterItemPrefab-on van, amit a RightPanelManager Instantiate-ol.
/// 
/// A sor felületi elemei:
/// - TextMeshProUGUI név megjelenítéshez
/// - TMP_InputField initiative értékhez
/// - Button for removing an entry when the local player has permission
/// - Image (vagy GameObject Image komponenssel) "a térképen van" jelzőhöz
/// 
/// A szöveges elemek TextMeshPro-komponensek.
/// 
/// A kijelölés állapotát a CharacterSelectionManager kezeli.
/// A RosterItemUI nem állítja saját magát kijelöltre; az OnSelectionChanged eventre reagál.
/// </summary>
public class RosterItemUI : MonoBehaviour
{
    // ============================================================
    // UI REFERENCIÁK
    // ============================================================

    [Header("UI elements")]
    public TextMeshProUGUI nameText;        // Karakter neve
    public TMP_InputField initiativeInput;  // Initiative érték beviteli mező
    public Button removeButton;             // Visibility follows owner/DM removal permissions.

    [Header("Map placement indicator")]
    [Tooltip("White indicates an unplaced character; green indicates a character on the map.")]
    public Image onMapIndicator;            // Térképre helyezés állapotjelzője

    // ============================================================
    // ESEMÉNYEK (a RightPanelManager iratkozik fel rájuk)
    // ============================================================

    // Initiative érték változásakor: (characterId, új érték szövegként)
    public event Action<string, string> OnInitiativeChanged;

    // Törlés gomb megnyomásakor: (characterId)
    public event Action<string> OnRemoveClicked;

    // ============================================================
    // BELSŐ ADAT
    // ============================================================

    [HideInInspector]
    public string characterId = "";     // Melyik karakterhez tartozik ez a sor

    // Színek az állapot jelzésére
    [Header("Kijelölés színek")]
    public Color normalColor = Color.white;
    public Color selectedColor = new Color(1f, 0.7f, 0.2f); // Narancssárga
    public Color onMapColor = new Color(0.2f, 0.8f, 0.2f);   // Zöld

    private Image backgroundImage;
    private bool isSelected = false;

    // === ESEMÉNYEK ===
    public event Action<string> OnMapIndicatorClicked;
    public event Action<string> OnSelected; // characterId átadva
    private static readonly Color COLOR_OFF_MAP = Color.white;   // Nincs a térképen
    private static readonly Color COLOR_ON_MAP = new Color(0.2f, 0.8f, 0.2f); // Zöld - a térképen van

    // ============================================================
    // UNITY ÉLETCIKLUS
    // ============================================================

    void Start()
    {
        // Gomb- és beviteli események feliratkozásai
        if (removeButton != null)
            removeButton.onClick.AddListener(() => OnRemoveClicked?.Invoke(characterId));

        // A sorra kattintás az OnSelected eseményt küldi.
        // A vizuális kijelölést a CharacterSelectionManager OnSelectionChanged eventjére
        // reagálva állítjuk be (lásd: RightPanelManager.OnSelectionChanged).
        Button rowButton = GetComponent<Button>();
        if (rowButton != null)
        {
            rowButton.onClick.AddListener(() =>
            {
                OnSelected?.Invoke(characterId);
            });
        }

        backgroundImage = GetComponent<Image>();
        UpdateVisualState();

        if (initiativeInput != null)
        {
            // Amikor a játékos beír valamit és elhagyja a mezőt (Enter vagy kattintás máshova)
            initiativeInput.onEndEdit.AddListener((value) => OnInitiativeChanged?.Invoke(characterId, value));
        }

        if (onMapIndicator != null)
        {
            Button indicatorButton = onMapIndicator.GetComponent<Button>();
            if (indicatorButton != null)
            {
                indicatorButton.onClick.AddListener(() =>
                {
                    OnMapIndicatorClicked?.Invoke(characterId);
                });
            }
            else
            {
                // Ha nincs Button komponens az indicatoron, figyelmeztetünk
                Debug.LogWarning("[RosterItemUI] The map placement indicator has no Button component.");
            }
        }

        // Kezdeti állapot: ha nincs bedrótozva az indicator, figyelmeztetünk
        if (onMapIndicator == null)
        {
            Debug.LogWarning("[RosterItemUI] The map placement indicator reference is missing.");
        }
    }

    // ============================================================
    // KIJELÖLÉS KEZELÉS (kívülről hívva)
    // ============================================================

    /// <summary>
    /// Kijelölés beállítása. Ezt a RightPanelManager hívja a CharacterSelectionManager
    /// OnSelectionChanged eventjére reagálva. A kijelölés egyetlen
    /// igazságforrása a CharacterSelectionManager.
    /// </summary>
    public void SetSelected(bool selected)
    {
        isSelected = selected;
        UpdateVisualState();
    }

    void UpdateVisualState()
    {
        if (backgroundImage == null) return;

        if (isSelected)
            backgroundImage.color = selectedColor;
        else
            backgroundImage.color = normalColor;
    }

    void OnDestroy()
    {
        // Események leiratkozása
        if (removeButton != null)
            removeButton.onClick.RemoveAllListeners();
        if (initiativeInput != null)
            initiativeInput.onEndEdit.RemoveAllListeners();
        if (onMapIndicator != null)
        {
            Button indicatorButton = onMapIndicator.GetComponent<Button>();
            if (indicatorButton != null)
                indicatorButton.onClick.RemoveAllListeners();
        }
    }

    // ============================================================
    // PUBLIKUS BEÁLLÍTÓ METÓDUSOK (a RightPanelManager hívja őket)
    // ============================================================

    /// <summary>
    /// Karakternév beállítása.
    /// </summary>
    public void SetCharacterName(string name)
    {
        if (nameText != null)
            nameText.text = name;
    }

    /// <summary>
    /// Initiative mező értékének beállítása.
    /// </summary>
    public void SetInitiativeValue(string value)
    {
        if (initiativeInput != null)
            initiativeInput.text = value;
    }

    /// <summary>
    /// "A térképen van" jelző színének beállítása.
    /// Fehér = nincs a térképen, Zöld = ki van helyezve a térképre.
    /// </summary>
    public void SetOnMapIndicator(bool isOnMap)
    {
        if (onMapIndicator == null) return;

        onMapIndicator.color = isOnMap ? onMapColor : normalColor;
        onMapIndicator.gameObject.SetActive(true);

        // Frissítjük a háttér színét is
        UpdateVisualState();
    }

    /// <summary>
    /// Törlés gomb láthatóságának beállítása.
    /// Permission checks are supplied by the roster manager.
    /// </summary>
    public void SetRemoveButtonVisible(bool visible)
    {
        if (removeButton != null)
            removeButton.gameObject.SetActive(visible);
    }

    /// <summary>
    /// Az initiative input mező engedélyezése/tiltása.
    /// Combat közben letiltjuk, hogy ne lehessen módosítani.
    /// </summary>
    public void SetInputInteractable(bool interactable)
    {
        if (initiativeInput != null)
            initiativeInput.interactable = interactable;
    }
}
