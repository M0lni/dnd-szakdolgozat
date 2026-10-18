using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DnD.Items
{
    // Public fields are intentional: CharacterManager saves CharacterData using JsonUtility.
    [Serializable]
    public sealed class InventoryItemData
    {
        public string entryId = "";
        public string itemId = "";
        public string name = "";
        public string source = "";
        public string rarity = "";
        public string type = "";
        public int quantity = 1;
        public string damage = "—";
        public string range = "—";

        public InventoryItemData Copy() => new InventoryItemData
        {
            entryId = entryId, itemId = itemId, name = name, source = source,
            rarity = rarity, type = type, quantity = quantity, damage = damage, range = range
        };

        public ItemIndexEntry ToIndexEntry() => new ItemIndexEntry
        {
            Id = itemId, Name = name, Source = source, Rarity = rarity, Type = type
        };
    }

    public static class InventoryData
    {
        public static void EnsureInitialized(CharacterData character)
        {
            if (character == null) throw new ArgumentNullException(nameof(character));
            if (character.inventoryItems == null) character.inventoryItems = new List<InventoryItemData>();
            if (character.inventory == null) character.inventory = new List<string>();
            if (character.inventorySchemaVersion < 1)
            {
                foreach (string oldName in character.inventory)
                {
                    if (string.IsNullOrWhiteSpace(oldName)) continue;
                    var existing = character.inventoryItems.FirstOrDefault(item => item != null &&
                        string.IsNullOrEmpty(item.itemId) && item.name == oldName);
                    if (existing != null && existing.quantity < int.MaxValue) existing.quantity++;
                    else character.inventoryItems.Add(new InventoryItemData { name = oldName });
                }
                character.inventory.Clear();
                character.inventorySchemaVersion = 1;
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            character.inventoryItems.RemoveAll(item => item == null);
            foreach (var item in character.inventoryItems)
            {
                if (string.IsNullOrWhiteSpace(item.entryId) || !ids.Add(item.entryId))
                {
                    item.entryId = Guid.NewGuid().ToString("N");
                    ids.Add(item.entryId);
                }
                if (item.quantity < 1) item.quantity = 1;
                if (string.IsNullOrWhiteSpace(item.name)) item.name = "Unnamed item";
                if (string.IsNullOrWhiteSpace(item.damage)) item.damage = "—";
                if (string.IsNullOrWhiteSpace(item.range)) item.range = "—";
            }
            character.goldPieces = Math.Max(0, character.goldPieces);
            character.silverPieces = Math.Max(0, character.silverPieces);
            character.copperPieces = Math.Max(0, character.copperPieces);
        }

        public static List<InventoryItemData> CopyItems(IEnumerable<InventoryItemData> items) =>
            items.Select(item => item.Copy()).ToList();

        public static bool TryAdd(List<InventoryItemData> items, ItemIndexEntry index, ItemRecord record,
            out InventoryItemData added, out string error)
        {
            added = null;
            error = null;
            if (index == null || record == null || string.IsNullOrWhiteSpace(index.Id) ||
                index.Id != record.Id || index.Source != record.Source || index.Name != record.Name)
            {
                error = "The item definition does not match the catalogue entry.";
                return false;
            }
            var existing = items.FirstOrDefault(item => item.itemId == index.Id && item.source == index.Source);
            if (existing != null && existing.quantity == int.MaxValue)
            {
                error = "This item has reached the maximum quantity.";
                return false;
            }
            added = existing ?? new InventoryItemData { entryId = Guid.NewGuid().ToString("N"), quantity = 0 };
            added.itemId = index.Id;
            added.name = index.Name;
            added.source = index.Source;
            added.rarity = index.Rarity;
            added.type = index.Type;
            added.damage = DamageLabel(record);
            added.range = RangeLabel(record);
            added.quantity++;
            if (existing == null) items.Add(added);
            return true;
        }

        public static InventoryItemData Find(List<InventoryItemData> items, string entryId) =>
            items.FirstOrDefault(item => item.entryId == entryId);

        public static bool TrySetQuantity(List<InventoryItemData> items, string entryId, string text, out string error)
        {
            var item = Find(items, entryId);
            if (item == null) { error = "The inventory item no longer exists."; return false; }
            if (!TryWholeNumber(text, 1, out int quantity))
            {
                error = "Quantity must be a whole number from 1 to 2147483647. Use Remove to delete an item.";
                return false;
            }
            item.quantity = quantity;
            error = null;
            return true;
        }

        public static bool Move(List<InventoryItemData> items, string entryId, int direction)
        {
            if (direction != -1 && direction != 1) return false;
            int from = items.FindIndex(item => item.entryId == entryId);
            int to = from + direction;
            if (from < 0 || to < 0 || to >= items.Count) return false;
            var item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            return true;
        }

        public static bool Remove(List<InventoryItemData> items, string entryId) =>
            items.RemoveAll(item => item.entryId == entryId) > 0;

        public static bool TryWholeNumber(string text, int minimum, out int value) =>
            int.TryParse((text ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= minimum;

        private static string Scalar(JToken value) => value != null && value.Type != JTokenType.Null &&
            value is JValue ? value.ToString() : "";

        public static string DamageLabel(ItemRecord record)
        {
            string first = Scalar(record.Mechanics?["dmg1"]);
            if (string.IsNullOrWhiteSpace(first)) return "—";
            string second = Scalar(record.Mechanics?["dmg2"]);
            string kind = Scalar(record.Mechanics?["dmgType"]);
            return first + (string.IsNullOrWhiteSpace(second) ? "" : " / " + second) +
                (string.IsNullOrWhiteSpace(kind) ? "" : " " + kind);
        }

        public static string RangeLabel(ItemRecord record)
        {
            var parts = new List<string>();
            bool melee = record.Type != null && record.Type.Code == "M";
            var properties = record.ExtraData != null && record.ExtraData.TryGetValue("properties", out var token)
                ? token as JArray : null;
            bool reach = properties != null && properties.OfType<JObject>().Any(p => Scalar(p["code"]) == "R");
            bool thrown = properties != null && properties.OfType<JObject>().Any(p => Scalar(p["code"]) == "T");
            if (melee) parts.Add(reach ? "Melee (reach +5 ft.)" : "Melee");
            string range = Scalar(record.Mechanics?["range"]);
            if (!string.IsNullOrWhiteSpace(range)) parts.Add(range + " ft." + (thrown ? " (thrown)" : ""));
            return parts.Count == 0 ? "—" : string.Join(" / ", parts);
        }
    }

    // An independent draft: changes and additions can be cancelled together.
    public sealed class InventoryEditSession
    {
        private readonly CharacterData target;
        public List<InventoryItemData> Items { get; }
        public int Gold { get; }
        public int Silver { get; }
        public int Copper { get; }

        public InventoryEditSession(CharacterData character)
        {
            InventoryData.EnsureInitialized(character);
            target = character;
            Items = InventoryData.CopyItems(character.inventoryItems);
            Gold = character.goldPieces;
            Silver = character.silverPieces;
            Copper = character.copperPieces;
        }

        public bool TryApply(CharacterData current, string gold, string silver, string copper, out string error)
        {
            if (!ReferenceEquals(current, target)) { error = "The selected character has changed."; return false; }
            if (!InventoryData.TryWholeNumber(gold, 0, out int gp) ||
                !InventoryData.TryWholeNumber(silver, 0, out int sp) ||
                !InventoryData.TryWholeNumber(copper, 0, out int cp))
            {
                error = "GP, SP and CP must be whole numbers from 0 to 2147483647.";
                return false;
            }
            if (Items.Any(item => item == null || item.quantity < 1))
            {
                error = "Every item must have a positive quantity.";
                return false;
            }
            var copy = InventoryData.CopyItems(Items);
            target.inventoryItems = copy;
            target.goldPieces = gp;
            target.silverPieces = sp;
            target.copperPieces = cp;
            error = null;
            return true;
        }
    }
}
