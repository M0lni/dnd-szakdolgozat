using DnD.CombatUI.Details;
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Bestiary
{
    public sealed class BestiaryDetailsPanel : MonoBehaviour
    {
        public GameObject panelRoot;
        public StatBlockView structuredView;
        public TMP_Text nameText;
        public TMP_Text descriptionText;
        public TMP_Text statusText;
        public Button closeButton;
        public Button addButton;
        public ScrollRect scrollRect;
        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;
        private BestiaryIndexEntry selected;
        private Action<BestiaryIndexEntry> add;
        private bool ready;
        private bool shown;
        private void Awake() => Initialize();
        private void Start() { if (!shown) Hide(); }
        private void Initialize()
        {
            if (ready) return;
            ready = true;
            if (closeButton != null) closeButton.onClick.AddListener(Hide);
            if (addButton != null) addButton.onClick.AddListener(Add);
        }
        public void Show(BestiaryIndexEntry entry, JObject record, string error, Action<BestiaryIndexEntry> onAdd)
        {
            Initialize(); shown = true; selected = entry; add = record == null || entry == null ? null : onAdd;
            if (panelRoot != null) { panelRoot.SetActive(true); panelRoot.transform.SetAsLastSibling(); }
            Set(nameText, entry?.Name);
            if (structuredView != null)
            {
                var document = record == null ? new DetailDocument { Name = entry?.Name ?? "Monster details", Subtitle = "Unable to load monster details." } : DetailDocuments.Bestiary(record);
                if (record == null) document.Section("Load error").Add("", error ?? "No record was supplied.");
                structuredView.Render(document);
            }
            if (structuredView == null) Set(descriptionText, record == null ? "Unable to load monster details.\n\n" + error : Description(record, entry));
            Set(statusText, record == null ? "Check the bestiary data files." : "Add creates a separate monster in the roster.");
            if (addButton != null) addButton.interactable = add != null;
            Canvas.ForceUpdateCanvases();
            if (scrollRect != null) { scrollRect.StopMovement(); scrollRect.verticalNormalizedPosition = 1; }
        }
        public void ShowMessage(string message) => Set(statusText, message);
        public void Hide() { shown = false; structuredView?.Clear(); selected = null; add = null; if (panelRoot != null) panelRoot.SetActive(false); }
        private void Add() { if (selected != null && add != null && addButton != null && addButton.interactable) add(selected); }
        private static void Set(TMP_Text text, string value) { if (text != null) { text.richText = false; text.text = value; } }
        private static string Description(JObject record, BestiaryIndexEntry entry)
        {
            string description = record["description"]?.Value<string>();
            if (!string.IsNullOrWhiteSpace(description)) return description;
            // Older segments do not have the complete description field.
            var parts = new List<string> { BestiaryBrowserData.Metadata(entry) };
            foreach (string field in new[] { "trait", "action", "bonus", "reaction", "legendary", "mythic", "variant" })
            {
                if (!(record[field] is JArray blocks) || blocks.Count == 0) continue;
                parts.Add(field.ToUpperInvariant());
                foreach (var block in blocks)
                    parts.Add((block["name"]?.Value<string>() ?? "") + "\n" + Entries(block["entries"]));
            }
            foreach (string field in new[] { "spellcastingText", "lairActionsText", "regionalEffectsText", "fluffText" })
            {
                string text = record[field]?.Value<string>();
                if (!string.IsNullOrWhiteSpace(text)) parts.Add(text);
            }
            return string.Join("\n\n", parts);
        }
        private static string Entries(JToken value)
        {
            if (value == null) return "";
            if (value.Type == JTokenType.String) return value.Value<string>();
            if (value is JArray array)
            {
                var lines = new List<string>(); foreach (var item in array) lines.Add(Entries(item));
                return string.Join("\n", lines);
            }
            if (value is JObject obj) return (obj["name"]?.Value<string>() ?? "") + "\n" + Entries(obj["entries"] ?? obj["entry"]);
            return value.ToString();
        }
        private void OnDisable() => Hide();
        private void OnDestroy()
        {
            if (closeButton != null) closeButton.onClick.RemoveListener(Hide);
            if (addButton != null) addButton.onClick.RemoveListener(Add);
        }
    }
}
