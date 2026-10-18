using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DnD.Traits
{
    public sealed class TraitCatalog : MonoBehaviour
    {
        [Tooltip("Path relative to the StreamingAssets root.")]
        public string indexPath = "Data/Traits/Jsons/index.json";
        public string booksPath = "Data/Traits/Jsons";
        [Min(1)] public int maxCachedBooks = 3;

        private List<TraitIndexEntry> entries = new List<TraitIndexEntry>();
        private readonly Dictionary<string, TraitIndexEntry> byId = new Dictionary<string, TraitIndexEntry>();
        private readonly Dictionary<string, BookCache> books = new Dictionary<string, BookCache>();
        private readonly Dictionary<string, List<Action<Dictionary<string, TraitRecord>, string>>> pending =
            new Dictionary<string, List<Action<Dictionary<string, TraitRecord>, string>>>();
        private long useCounter;
        public IReadOnlyDictionary<string, TraitIndexEntry> ById => byId;
        public IReadOnlyList<TraitParent> Parents { get; private set; } = new List<TraitParent>();

        private sealed class BookCache
        {
            public Dictionary<string, TraitRecord> Records;
            public long LastUse;
        }

        public IReadOnlyList<TraitIndexEntry> Entries => entries;
        public bool IsLoaded { get; private set; }
        public bool IsLoading { get; private set; }
        public string LastError { get; private set; }
        public int CachedBookCount => books.Count;
        public event Action Loaded;
        public event Action<string> LoadFailed;

        public bool TryGetEntry(string traitId, out TraitIndexEntry entry)
        {
            entry = null;
            return IsLoaded && !string.IsNullOrEmpty(traitId) && byId.TryGetValue(traitId, out entry);
        }

        public void LoadIndex()
        {
            if (IsLoaded || IsLoading) return;
            if (!isActiveAndEnabled)
            {
                ReportIndexError("The TraitCatalog object must be active.");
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
            yield return TraitStreamingAssets.ReadText(indexPath, value => json = value, value => error = value);
            List<TraitIndexEntry> parsed = null;
            if (error == null)
            {
                try { parsed = TraitData.ParseIndex(json); }
                catch (Exception ex) { error = "Unable to parse the trait index: " + ex.Message; }
            }
            List<TraitParent> parents = null;
            if (error == null)
            {
                string parentJson = null;
                yield return TraitStreamingAssets.ReadText(booksPath.TrimEnd('/', '\\') + "/parents.json",
                    value => parentJson = value, value => error = value);
                if (error == null)
                {
                    try { parents = TraitData.ParseParents(parentJson, parsed.ToDictionary(t => t.Id)); }
                    catch (Exception ex) { error = "Unable to parse trait profiles: " + ex.Message; }
                }
            }
            IsLoading = false;
            if (error != null) { ReportIndexError(error); yield break; }
            entries = parsed; Parents = parents;
            byId.Clear();
            foreach (var entry in entries) byId.Add(entry.Id, entry);
            IsLoaded = true;
            Loaded?.Invoke();
        }

        private void ReportIndexError(string error)
        {
            LastError = error;
            Debug.LogError("[TraitCatalog] " + error, this);
            LoadFailed?.Invoke(error);
        }

        // Returned records are catalogue definitions. Treat them as read-only.
        public void LoadTrait(TraitIndexEntry entry, Action<TraitRecord> onSuccess, Action<string> onError)
        {
            if (!IsLoaded || entry == null || !byId.TryGetValue(entry.Id, out var canonical) ||
                canonical.Source != entry.Source)
            {
                onError?.Invoke("The trait was not found in the loaded index.");
                return;
            }
            if (!isActiveAndEnabled) { onError?.Invoke("TraitCatalog is not active."); return; }
            Action<Dictionary<string, TraitRecord>, string> complete = (records, error) =>
            {
                if (error != null) { onError?.Invoke(error); return; }
                if (!records.TryGetValue(canonical.Id, out var trait) || !TraitData.Matches(trait.Index, canonical))
                    onError?.Invoke("The index and book data differ, or the trait is missing: " + canonical.Name);
                else
                    onSuccess?.Invoke(trait);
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
            pending.Add(canonical.Source, new List<Action<Dictionary<string, TraitRecord>, string>> { complete });
            StartCoroutine(LoadBookRoutine(canonical.Source));
        }

        private IEnumerator LoadBookRoutine(string source)
        {
            string json = null;
            string error = null;
            string path = booksPath.TrimEnd('/', '\\') + "/" + source + "/traits.json";
            yield return TraitStreamingAssets.ReadText(path, value => json = value, value => error = value);
            Dictionary<string, TraitRecord> records = null;
            if (error == null)
            {
                try { records = TraitData.ParseBook(json, source); }
                catch (Exception ex) { error = "Unable to parse the book data (" + source + "): " + ex.Message; }
            }
            if (error == null)
            {
                books[source] = new BookCache { Records = records, LastUse = ++useCounter };
                while (books.Count > Mathf.Max(1, maxCachedBooks))
                    books.Remove(books.OrderBy(pair => pair.Value.LastUse).First().Key);
            }
            else Debug.LogWarning("[TraitCatalog] " + error, this);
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
                try { callback(null, "Trait loading was interrupted."); }
                catch (Exception ex) { Debug.LogException(ex, this); }
            }
        }
    }
}
