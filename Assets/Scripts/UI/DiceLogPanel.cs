using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class DiceLogPanel : MonoBehaviour
{
    [Header("UI references")]
    public ScrollRect scrollRect;
    public RectTransform contentTransform;
    public GameObject logEntryPrefab;
    public int maxEntries = 40;
    public event Action Cleared;
    private readonly List<GameObject> activeEntries = new List<GameObject>();
    private readonly Queue<GameObject> entryPool = new Queue<GameObject>();
    private bool rebuilding;
    private Coroutine scrollRoutine;
    private void EnsureReferences()
    {
        // Also called explicitly when the log tab has never been enabled.
        if (scrollRect == null) scrollRect = GetComponentInChildren<ScrollRect>(true);
        if (contentTransform == null && scrollRect != null) contentTransform = scrollRect.content;
    }
    private void Start()
    {
        EnsureReferences();
        if (scrollRect == null) Debug.LogError("[DiceLogPanel] ScrollRect is missing.", this);
        if (contentTransform == null) Debug.LogError("[DiceLogPanel] Content transform is missing.", this);
        if (logEntryPrefab == null) Debug.LogError("[DiceLogPanel] Log entry prefab is missing.", this);
    }
    public void AddEntry(string richText)
    {
        EnsureReferences();
        if (contentTransform == null || logEntryPrefab == null) return;
        var entryObj = GetPooledEntry();
        entryObj.transform.SetParent(contentTransform, false); entryObj.transform.SetAsLastSibling(); entryObj.SetActive(true);
        var entry = entryObj.GetComponent<DiceLogEntry>();
        if (entry != null) entry.SetText(richText);
        else
        {
            var text = entryObj.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) { text.text = richText; text.richText = true; }
        }
        activeEntries.Add(entryObj); TrimOldEntries();
        if (!rebuilding) ScrollToBottom();
    }
    public void ReplaceSharedEntries(IEnumerable<string> entries)
    {
        EnsureReferences(); rebuilding = true;
        try { ClearEntries(); foreach (string entry in entries) AddEntry(entry); }
        finally { rebuilding = false; }
        ScrollToBottom();
    }
    // Clearing is a local display choice. It never deletes another player's history.
    public void ClearLog() { ClearEntries(); Cleared?.Invoke(); }
    private void ClearEntries()
    {
        foreach (var entry in activeEntries)
            if (entry != null) { entry.SetActive(false); entryPool.Enqueue(entry); }
        activeEntries.Clear();
    }
    private GameObject GetPooledEntry()
    {
        while (entryPool.Count > 0) { var entry = entryPool.Dequeue(); if (entry != null) return entry; }
        return Instantiate(logEntryPrefab, contentTransform);
    }
    private void TrimOldEntries()
    {
        while (activeEntries.Count > Mathf.Max(1, maxEntries))
        {
            var oldest = activeEntries[0]; activeEntries.RemoveAt(0);
            if (oldest != null) { oldest.SetActive(false); entryPool.Enqueue(oldest); }
        }
    }
    private void ScrollToBottom()
    {
        if (!isActiveAndEnabled) return;
        if (scrollRoutine != null) StopCoroutine(scrollRoutine);
        scrollRoutine = StartCoroutine(ScrollAfterLayout());
    }
    private IEnumerator ScrollAfterLayout()
    {
        // DiceLogEntry measures its height after two frames, including when a hidden
        // tab first opens. Scroll only after those measurements have completed.
        yield return null; yield return null; yield return null;
        Canvas.ForceUpdateCanvases();
        if (scrollRect != null) scrollRect.verticalNormalizedPosition = 0;
        scrollRoutine = null;
    }
    private void OnEnable() { EnsureReferences(); ScrollToBottom(); }
    private void OnDisable()
    { if (scrollRoutine != null) StopCoroutine(scrollRoutine); scrollRoutine = null; }
}
