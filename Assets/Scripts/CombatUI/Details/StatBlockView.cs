using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace DnD.CombatUI.Details
{
    public sealed class StatBlockView : MonoBehaviour
    {
        public RectTransform content;
        public TMP_Text heading, subtitle, source;
        public ScrollRect scrollRect;
        public TMP_Text statusText;
        private readonly List<TMP_InputField> inputs = new List<TMP_InputField>();
        private readonly List<GameObject> rows = new List<GameObject>();
        private int generation;
        public bool HasFocusedInput => inputs.Exists(input => input != null && input.isFocused);
        public string EditSuccessMessage { get; set; } = "Combat value updated.";
        public void CommitFocusedInputs()
        {
            foreach (var field in inputs.ToArray()) if (field != null && field.isFocused) field.DeactivateInputField();
        }
        public void Clear()
        {
            generation++;
            inputs.Clear();
            // Disable immediately: deferred Destroy must not leave old rows in the layout for a frame.
            foreach (var row in rows) if (row != null) { row.SetActive(false); Destroy(row); }
            rows.Clear();
        }
        public void Render(DetailDocument document)
        {
            Clear();
            if (document == null) return;
            Set(heading, document.Name); Set(subtitle, document.Subtitle); Set(source, document.Source);
            if (content == null) return;
            Metrics("CoreValues", document.Vitals, 3, 112);
            Metrics("AbilityScores", document.Abilities, 6, 102);
            foreach (var section in document.Sections) AppendSection(section);
            Canvas.ForceUpdateCanvases();
            foreach (var grid in content.GetComponentsInChildren<DetailMetricGrid>()) grid.Reflow();
            Canvas.ForceUpdateCanvases();
            if (scrollRect != null) { scrollRect.StopMovement(); scrollRect.verticalNormalizedPosition = 1; }
        }
        public void AppendSection(DetailSection section)
        {
                if (section == null || section.Entries.Count == 0 || content == null) return;
                var card = DetailUI.Card(section.Title, content); rows.Add(card.gameObject);
                var title = DetailUI.Label("SectionTitle", card, section.Title.ToUpperInvariant(), 21);
                title.fontStyle = FontStyles.Bold; title.color = new Color(.48f,.29f,.13f,1);
                var line = DetailUI.Rect("Separator", card); DetailUI.Background(line, DetailUI.Gold).raycastTarget = false; DetailUI.Layout(line, height:2);
                foreach (var entry in section.Entries)
                {
                    var block = DetailUI.Rect("Entry", card); DetailUI.Vertical(block, 4, 3);
                    if (!string.IsNullOrWhiteSpace(entry.Title)) DetailUI.Label("EntryTitle", block, entry.Title, 20).fontStyle = FontStyles.Bold;
                    DetailUI.Label("EntryBody", block, entry.Body, 20);
                }
        }
        private void Metrics(string name, List<DetailMetric> metrics, int columns, float height)
        {
            if (metrics.Count == 0) return;
            var row = DetailUI.Rect(name, content); rows.Add(row.gameObject);
            row.gameObject.AddComponent<GridLayoutGroup>(); DetailUI.Layout(row);
            var flow = row.gameObject.AddComponent<DetailMetricGrid>(); flow.maximumColumns = columns; flow.cellHeight = height;
            foreach (var metric in metrics)
            {
                var card = DetailUI.Card(metric.Label, row);
                var caption = DetailUI.Label("Caption", card, metric.Label, 15); caption.fontStyle = FontStyles.Bold;
                if (metric.Edit == null)
                    DetailUI.Label("Value", card, metric.Value, 29).fontStyle = FontStyles.Bold;
                else
                {
                    var input = DetailUI.Input("EditValue", card, "0", 28); DetailUI.Layout((RectTransform)input.transform, height:40);
                    input.SetTextWithoutNotify(metric.Value); inputs.Add(input);
                    int renderedGeneration = generation;
                    input.onEndEdit.AddListener(value => {
                        if (generation != renderedGeneration) return;
                        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && metric.Edit(number))
                        { metric.Value = number.ToString(CultureInfo.InvariantCulture); Set(statusText, EditSuccessMessage); }
                        else Set(statusText, "Enter a whole number. The previous value was kept.");
                        input.SetTextWithoutNotify(metric.Value);
                    });
                }
                if (!string.IsNullOrWhiteSpace(metric.Hint)) DetailUI.Muted(DetailUI.Label("Hint", card, metric.Hint, 16));
            }
            flow.Reflow();
        }
        private static void Set(TMP_Text text, string value) { if (text != null) { text.richText = false; text.text = value ?? ""; } }
        private void OnDestroy() => Clear();
    }
}
