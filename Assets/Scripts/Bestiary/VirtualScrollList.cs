using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class VirtualScrollList : MonoBehaviour
{
    [Header("Beállítások")]
    public ScrollRect scrollRect;
    public RectTransform content;
    public GameObject itemPrefab;

    [Tooltip("Ennyi elemet tart extra bufferként felül és alul")]
    public int bufferCount = 3;

    [Tooltip("Egy listaelem fix magassága pixelben. Ha 0, a prefab RectTransform height-jét próbálja.")]
    public float explicitItemHeight = 0f;

    // --- Belső állapot ---
    private float _itemHeight;
    private int _visibleCount;
    private int _totalCount;
    private List<GameObject> _pool = new List<GameObject>();
    private Dictionary<int, GameObject> _activeByIndex = new Dictionary<int, GameObject>();
    private List<BestiaryIndexEntry> _data = new List<BestiaryIndexEntry>();
    private bool _initialized = false;

    public event Action<int, GameObject, BestiaryIndexEntry> OnItemUpdate;

    void Awake()
    {
        // Content anchor beállítása biztosan jóra
        if (content != null)
        {
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
        }
    }

    /// <summary>
    /// Lista inicializálása adatokkal. Ez hívja meg először.
    /// </summary>
    public void SetData(List<BestiaryIndexEntry> data)
    {

        foreach (var kvp in _activeByIndex)
            kvp.Value.SetActive(false);
        _activeByIndex.Clear();

        _data = data ?? new List<BestiaryIndexEntry>();
        _totalCount = _data.Count;

        // === Item height meghatározása ===
        // Most már a UI layoutolva van, a prefab mérete érvényes
        if (itemPrefab != null)
        {
            RectTransform prefabRect = itemPrefab.GetComponent<RectTransform>();
            if (explicitItemHeight > 0)
                _itemHeight = explicitItemHeight;
            else if (prefabRect != null)
            {
                // Stretch anchor esetén a rect.height a valós méret
                _itemHeight = prefabRect.rect.height;
                if (_itemHeight <= 0)
                    _itemHeight = prefabRect.sizeDelta.y;
            }
            if (_itemHeight <= 0) _itemHeight = 60f;
        }
        else
        {
            _itemHeight = 60f;
        }

        // === Content magasság beállítása ===
        float totalHeight = _totalCount * _itemHeight;
        content.sizeDelta = new Vector2(content.sizeDelta.x, totalHeight);

        // === Pool létrehozása (ha még nincs) ===
        if (_pool.Count == 0)
        {
            // Most már a viewport mérete érvényes
            Canvas.ForceUpdateCanvases();
            float viewportHeight = scrollRect.viewport.rect.height;
            _visibleCount = Mathf.CeilToInt(viewportHeight / _itemHeight) + bufferCount * 2;
            _visibleCount = Mathf.Max(_visibleCount, 5); // Minimum 5 elem

            for (int i = 0; i < _visibleCount; i++)
            {
                GameObject item = Instantiate(itemPrefab, content);
                RectTransform rt = item.GetComponent<RectTransform>();

                // Anchor top-left, pivot top-left
                rt.anchorMin = new Vector2(0, 1);
                rt.anchorMax = new Vector2(1, 1);
                rt.pivot = new Vector2(0.5f, 1);
                rt.sizeDelta = new Vector2(0, _itemHeight);

                item.SetActive(false);
                _pool.Add(item);
            }
        }

        // === Scroll vissza a tetejére ===
        // Csak a normalizedPosition-t állítjuk, az anchoredPosition-t nem!
        scrollRect.StopMovement();
        scrollRect.normalizedPosition = new Vector2(0, 1);
        content.anchoredPosition = Vector2.zero;

        // === Esemény ===
        scrollRect.onValueChanged.RemoveListener(OnScrollChanged);
        scrollRect.onValueChanged.AddListener(OnScrollChanged);

        // === Azonnali frissítés ===
        _initialized = true;
        UpdateVisibleItems();
    }

    void OnScrollChanged(Vector2 normalizedPos)
    {
        if (!_initialized) return;
        UpdateVisibleItems();
    }

    void UpdateVisibleItems()
    {
        if (_data.Count == 0 || _pool.Count == 0) return;

        // A Content anchoredPosition.y negatívba megy lefelé görgetéskor
        float contentY = Mathf.Abs(content.anchoredPosition.y);
        float viewportHeight = scrollRect.viewport.rect.height;

        int firstVisible = Mathf.FloorToInt(contentY / _itemHeight);
        firstVisible = Mathf.Max(0, firstVisible - bufferCount);

        int lastVisible = Mathf.CeilToInt((contentY + viewportHeight) / _itemHeight);
        lastVisible = Mathf.Min(_totalCount - 1, lastVisible + bufferCount);

        HashSet<int> neededIndices = new HashSet<int>();
        for (int i = firstVisible; i <= lastVisible; i++)
            neededIndices.Add(i);

        // Inaktiváljuk a felesleges elemeket
        List<int> toRemove = new List<int>();
        foreach (var kvp in _activeByIndex)
        {
            if (!neededIndices.Contains(kvp.Key))
            {
                kvp.Value.SetActive(false);
                toRemove.Add(kvp.Key);
            }
        }
        foreach (int idx in toRemove) _activeByIndex.Remove(idx);

        // Aktiváljuk a szükséges elemeket
        for (int i = firstVisible; i <= lastVisible; i++)
        {
            if (_activeByIndex.ContainsKey(i)) continue;

            GameObject item = GetFreePoolItem();
            if (item == null) continue;

            RectTransform rt = item.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(0, -i * _itemHeight);

            item.SetActive(true);
            _activeByIndex[i] = item;

            OnItemUpdate?.Invoke(i, item, _data[i]);
        }
    }

    GameObject GetFreePoolItem()
    {
        foreach (var item in _pool)
        {
            if (!item.activeInHierarchy) return item;
        }
        return null;
    }

    public void Clear()
    {
        foreach (var kvp in _activeByIndex) kvp.Value.SetActive(false);
        _activeByIndex.Clear();
        _data.Clear();
        _totalCount = 0;
        content.sizeDelta = new Vector2(content.sizeDelta.x, 0);
        _initialized = false;
    }
}