using System;
using System.Collections.Generic;
using System.Linq;

namespace DnD.Traits
{
    [Serializable]
    public sealed class CharacterTraitData
    {
        public string traitId = "";
        public string name = "";
        public string source = "";
        public string kind = "";
        public string parentId = "";
        public string parentName = "";
        public string parentSource = "";
        public string category = "";
        public string optionCategory = "";
        public int level = -1;
        public bool isLegacy;
        public string description = "";
        public CharacterTraitData Clone() => (CharacterTraitData)MemberwiseClone();
        public string GroupKey => isLegacy ? "legacy" : !string.IsNullOrEmpty(parentId) ? parentId :
            kind + "|" + (kind == "optionalfeature" ? optionCategory : source);
        public string GroupTitle => isLegacy ? "Existing traits" : !string.IsNullOrEmpty(parentName) ?
            parentName + " [" + (string.IsNullOrEmpty(parentSource) ? source : parentSource) + "]" : kind == "optionalfeature" ?
            "Optional features · " + optionCategory : "Feats [" + source + "]";
        public static CharacterTraitData FromRecord(TraitRecord record) => new CharacterTraitData
        {
            traitId = record.Index.Id, name = record.Index.Name, source = record.Index.Source,
            kind = record.Index.Kind, parentId = record.Index.ParentId, parentName = record.Index.ParentName,
            parentSource = record.Index.Kind == "classFeature" ? record.Index.ClassSource :
                record.Index.Kind == "subclassFeature" ? record.Index.SubclassSource : record.Index.Source,
            category = record.Index.Category, optionCategory = string.Join(" / ", record.Index.FeatureTypes.Select(t => t.Name)),
            level = record.Index.Level ?? -1, description = record.Description
        };
    }

    public sealed class TraitEditSession
    {
        private readonly CharacterData target;
        public List<CharacterTraitData> Traits { get; }
        public TraitEditSession(CharacterData character)
        {
            target = character ?? throw new ArgumentNullException(nameof(character));
            Traits = ReadTraits(character);
        }
        // Legacy migration exists only in the draft until Apply. Original bestiary fields are retained.
        public static List<CharacterTraitData> ReadTraits(CharacterData character)
        {
            var result = new List<CharacterTraitData>();
            if (character == null) return result;
            if (character.characterTraits != null)
                foreach (var entry in character.characterTraits)
                    if (entry != null) result.Add(entry.Clone());
            if (character.traitsSchemaVersion < 1)
            {
                if (character.traits != null)
                    foreach (var entry in character.traits)
                        if (entry != null && (!string.IsNullOrWhiteSpace(entry.name) || !string.IsNullOrWhiteSpace(entry.description)))
                            result.Add(Legacy(entry.name, entry.description));
                if (character.features != null)
                    foreach (var text in character.features)
                        if (!string.IsNullOrWhiteSpace(text)) result.Add(Legacy("Existing feature", text));
            }
            return result;
        }
        private static CharacterTraitData Legacy(string name, string text) => new CharacterTraitData
        {
            traitId = "legacy_" + Guid.NewGuid().ToString("N"), isLegacy = true, kind = "legacy",
            name = string.IsNullOrWhiteSpace(name) ? "Existing trait" : name, description = text ?? ""
        };
        public bool Contains(string id) => Traits.Any(t => !t.isLegacy && t.traitId == id);
        public int AddRecords(IEnumerable<TraitRecord> records)
        {
            var ids = new HashSet<string>(Traits.Where(t => !t.isLegacy).Select(t => t.traitId), StringComparer.Ordinal);
            var incoming = records.Select(CharacterTraitData.FromRecord).Where(t => ids.Add(t.traitId)).ToList();
            Traits.AddRange(incoming);
            return incoming.Count;
        }
        public bool TryApply(CharacterData character, out string error)
        {
            error = null;
            if (!ReferenceEquals(character, target)) { error = "The current character changed. Reopen the trait editor."; return false; }
            var owned = Traits.Where(t => !t.isLegacy).ToList();
            if (owned.Any(t => string.IsNullOrWhiteSpace(t.traitId)) ||
                owned.Select(t => t.traitId).Distinct(StringComparer.Ordinal).Count() != owned.Count)
            { error = "The trait list contains an invalid or duplicate catalogue ID."; return false; }
            target.characterTraits = Traits.Select(t => t.Clone()).ToList();
            target.traitsSchemaVersion = 1;
            return true;
        }
    }
}
