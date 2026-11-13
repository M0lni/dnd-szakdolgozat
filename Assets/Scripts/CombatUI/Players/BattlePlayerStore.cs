using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

// Saves to the character file identified by its persistent ID. Images and unrelated JSON
// fields survive while the whole edited CharacterData is saved.
public sealed class BattlePlayerStore
{
    public string Folder { get; }
    public BattlePlayerStore(string persistentPath) { Folder = Path.Combine(persistentPath, "Characters"); }
    private static void ValidateId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id != id.Trim() || id == "." || id == ".." ||
            id.IndexOfAny(new[] { '/', '\\', ':', '\0' }) >= 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new FormatException("The character has an invalid saved ID.");
    }
    public string FilePath(string id) { ValidateId(id); return Path.Combine(Folder, id, "data.json"); }
    public bool Exists(string id) { try { return File.Exists(FilePath(id)); } catch (ArgumentException) { return false; } catch (FormatException) { return false; } }
    public List<CharacterData> List(out int skipped)
    {
        skipped = 0; var result = new List<CharacterData>();
        if (!Directory.Exists(Folder)) return result;
        foreach (var directory in Directory.GetDirectories(Folder))
        {
            if (!File.Exists(Path.Combine(directory, "data.json"))) continue;
            try { result.Add(Load(Path.GetFileName(directory))); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is FormatException || error is Newtonsoft.Json.JsonException || error is ArgumentException)
            { skipped++; Debug.LogWarning("Unable to list saved character " + Path.GetFileName(directory) + ": " + error.Message); }
        }
        return result.OrderBy(c => c.characterName, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.id, StringComparer.Ordinal).ToList();
    }
    private JObject Read(string id)
    {
        var record = JObject.Parse(File.ReadAllText(FilePath(id)));
        if (!string.Equals((string)record["id"], id, StringComparison.Ordinal))
            throw new FormatException("The character ID does not match its saved folder.");
        if (record["isMonster"]?.Value<bool>() == true || !string.IsNullOrWhiteSpace((string)record["bestiaryId"]))
            throw new FormatException("This file contains a bestiary monster, not a saved player character.");
        return record;
    }
    public CharacterData Load(string id)
    {
        var record = Read(id);
        var result = JsonUtility.FromJson<CharacterData>(record.ToString());
        if (result == null || string.IsNullOrWhiteSpace(result.characterName)) throw new FormatException("The saved character has no name.");
        SrdCatalogCompatibility.Apply(result);
        // No creator migrations or class rules run here. In particular retain currentHP,
        // manually entered stats, spell choices, item quantities and portrait filenames.
        return result;
    }
    // Combat-panel saves persist the complete character record.
    public void SaveCombatChanges(CharacterData character) => SaveCharacter(character);
    public void SaveCharacter(CharacterData character, string portraitPath = null, string iconPath = null)
    {
        if (character == null) throw new ArgumentNullException(nameof(character));
        var original = Read(character.id);
        SrdCatalogCompatibility.Apply(character);
        var serialized = JObject.Parse(JsonUtility.ToJson(character));
        var createdImages = new List<string>();
        var target = FilePath(character.id);
        var temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            StageImage(serialized, "portrait", portraitPath, Path.GetDirectoryName(target), createdImages);
            StageImage(serialized, "icon", iconPath, Path.GetDirectoryName(target), createdImages);
            var record = MergeKnown(original, serialized);
            byte[] bytes = new UTF8Encoding(false).GetBytes(record.ToString(Newtonsoft.Json.Formatting.Indented));
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes, 0, bytes.Length); stream.Flush(true); }
            SrdCatalogCompatibility.BackupBeforeSave(target);
            File.Replace(temporary, target, null);
            createdImages.Clear(); // New images become authoritative only with the committed JSON.
            character.portraitFileName = (string)record["portraitFileName"];
            character.portraitHash = (string)record["portraitHash"];
            character.iconFileName = (string)record["iconFileName"];
            character.iconHash = (string)record["iconHash"];
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
            foreach (var image in createdImages) if (File.Exists(image)) File.Delete(image);
        }
    }
    private static void StageImage(JObject record, string kind, string source, string folder, List<string> created)
    {
        if (string.IsNullOrEmpty(source)) return;
        string ext = Path.GetExtension(source).ToLowerInvariant();
        if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") throw new FormatException("Use PNG or JPEG for character images.");
        byte[] bytes = File.ReadAllBytes(source);
        string name = kind + "-" + Guid.NewGuid().ToString("N") + ext;
        string path = Path.Combine(folder, name); created.Add(path);
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        { file.Write(bytes, 0, bytes.Length); file.Flush(true); }
        record[kind + "FileName"] = name;
        using (var md5 = MD5.Create()) record[kind + "Hash"] = BitConverter.ToString(md5.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
    }
    // Unknown fields survive, including fields on retained inventory/spell/trait records.
    // Known arrays follow the edited list exactly, so removals and order changes are saved.
    public static JObject MergeKnown(JObject original, JObject edited)
    {
        var result = (JObject)original.DeepClone();
        foreach (var property in edited.Properties()) result[property.Name] = MergeValue(original[property.Name], property.Value);
        return result;
    }
    private static JToken MergeValue(JToken old, JToken value)
    {
        if (old is JObject oldObject && value is JObject newObject) return MergeKnown(oldObject, newObject);
        if (value is JArray array)
        {
            var result = new JArray(); var previous = old as JArray;
            foreach (var item in array)
            {
                JToken match = null;
                if (previous != null && item is JObject obj)
                {
                    string key = new[] { "entryId", "spellId", "traitId", "level", "name" }.FirstOrDefault(k => obj[k] != null);
                    if (key != null) match = previous.OfType<JObject>().FirstOrDefault(p => JToken.DeepEquals(p[key], obj[key]));
                }
                result.Add(MergeValue(match, item));
            }
            return result;
        }
        return value.DeepClone();
    }
}
