using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DnD.Spells
{
    public sealed class SpellCatalog : MonoBehaviour
    {
        [Tooltip("Path relative to the StreamingAssets root.")]
        public string indexPath = "Data/Spells/Jsons/index.json";
        public string booksPath = "Data/Spells/Jsons";
        [Min(1)] public int maxCachedBooks = 3;

        private List<SpellIndexEntry> entries = new List<SpellIndexEntry>();
        private readonly Dictionary<string, SpellIndexEntry> byId = new Dictionary<string, SpellIndexEntry>();
        private readonly Dictionary<string, BookCache> books = new Dictionary<string, BookCache>();
        private readonly Dictionary<string, List<Action<Dictionary<string, SpellRecord>, string>>> pending =
            new Dictionary<string, List<Action<Dictionary<string, SpellRecord>, string>>>();
        private long useCounter;

        private sealed class BookCache
        {
            public Dictionary<string, SpellRecord> Records;
            public long LastUse;
        }

        public IReadOnlyList<SpellIndexEntry> Entries => entries;
        public bool IsLoaded { get; private set; }
        public bool IsLoading { get; private set; }
        public string LastError { get; private set; }
        public int CachedBookCount => books.Count;
        public event Action Loaded;
        public event Action<string> LoadFailed;

        public bool TryGetEntry(string spellId, out SpellIndexEntry entry)
        {
            entry = null;
            return IsLoaded && !string.IsNullOrEmpty(spellId) && byId.TryGetValue(spellId, out entry);
        }

        public void LoadIndex()
        {
            if (IsLoaded || IsLoading) return;
            if (!isActiveAndEnabled)
            {
                ReportIndexError("The SpellCatalog object must be active.");
                return;
            }
            IsLoading = true;
            LastError = null;
            StartCoroutine(LoadIndexRoutine());
        }

        private IEnumerator LoadIndexRoutine()
        {
            string json = null;
            string error = null;
            yield return DnD.Items.ItemStreamingAssets.ReadText(indexPath, value => json = value, value => error = value);
            List<SpellIndexEntry> parsed = null;
            if (error == null)
            {
                try { parsed = SpellCatalogData.ParseIndex(json); }
                catch (Exception ex) { error = "Unable to parse the spell index: " + ex.Message; }
            }
            IsLoading = false;
            if (error != null) { ReportIndexError(error); yield break; }
            entries = parsed;
            byId.Clear();
            foreach (var entry in entries) byId.Add(entry.Id, entry);
            IsLoaded = true;
            Loaded?.Invoke();
        }

        private void ReportIndexError(string error)
        {
            LastError = error;
            Debug.LogError("[SpellCatalog] " + error, this);
            LoadFailed?.Invoke(error);
        }

        // Returned records are catalogue definitions. Treat them as read-only.
        public void LoadSpell(SpellIndexEntry entry, Action<SpellRecord> onSuccess, Action<string> onError)
        {
            if (!IsLoaded || entry == null || !byId.TryGetValue(entry.Id, out var canonical) ||
                canonical.Source != entry.Source)
            {
                onError?.Invoke("The spell was not found in the loaded index.");
                return;
            }
            if (!isActiveAndEnabled) { onError?.Invoke("SpellCatalog is not active."); return; }
            Action<Dictionary<string, SpellRecord>, string> complete = (records, error) =>
            {
                if (error != null) { onError?.Invoke(error); return; }
                if (!records.TryGetValue(canonical.Id, out var spell) || !SpellCatalogData.MatchesIndex(spell, canonical))
                    onError?.Invoke("The index and book data differ, or the spell is missing: " + canonical.Name);
                else
                    onSuccess?.Invoke(spell);
            };
            if (books.TryGetValue(canonical.Source, out var cached))
            {
                cached.LastUse = ++useCounter;
                complete(cached.Records, null);
                return;
            }
            if (pending.TryGetValue(canonical.Source, out var callbacks))
            {
                callbacks.Add(complete);
                return;
            }
            pending.Add(canonical.Source, new List<Action<Dictionary<string, SpellRecord>, string>> { complete });
            StartCoroutine(LoadBookRoutine(canonical.Source));
        }

        private IEnumerator LoadBookRoutine(string source)
        {
            string json = null;
            string error = null;
            string path = booksPath.TrimEnd('/', '\\') + "/" + source + "/spells.json";
            yield return DnD.Items.ItemStreamingAssets.ReadText(path, value => json = value, value => error = value);
            Dictionary<string, SpellRecord> records = null;
            if (error == null)
            {
                try { records = SpellCatalogData.ParseBook(json, source); }
                catch (Exception ex) { error = "Unable to parse the book data (" + source + "): " + ex.Message; }
            }
            if (error == null)
            {
                books[source] = new BookCache { Records = records, LastUse = ++useCounter };
                while (books.Count > Mathf.Max(1, maxCachedBooks))
                    books.Remove(books.OrderBy(pair => pair.Value.LastUse).First().Key);
            }
            else Debug.LogWarning("[SpellCatalog] " + error, this);
            var callbacks = pending[source];
            pending.Remove(source);
            foreach (var callback in callbacks)
            {
                try { callback(records, error); }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }
        }

        public void ClearBookCache() => books.Clear();

        private void OnDisable()
        {
            StopAllCoroutines();
            IsLoading = false;
            var interrupted = pending.Values.SelectMany(value => value).ToArray();
            pending.Clear();
            foreach (var callback in interrupted)
            {
                try { callback(null, "Spell loading was interrupted."); }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }
        }
    }
}
