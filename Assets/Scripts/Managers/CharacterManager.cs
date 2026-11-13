using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public class CharacterManager : MonoBehaviour
{
    public static CharacterManager Instance { get; private set; }

    private string SaveFolder => Path.Combine(Application.persistentDataPath, "Characters");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (!Directory.Exists(SaveFolder))
            Directory.CreateDirectory(SaveFolder);
    }

    public string GetCharacterFolderPath(string characterId)
    {
        string path = Path.Combine(SaveFolder, characterId);
        if (!Directory.Exists(path))
            Directory.CreateDirectory(path);
        return path;
    }

    public void SaveCharacter(CharacterData data)
    {
        if (string.IsNullOrEmpty(data.id))
            data.id = Guid.NewGuid().ToString();

        string folderPath = GetCharacterFolderPath(data.id);
        string filePath = Path.Combine(folderPath, "data.json");
        SrdCatalogCompatibility.BackupBeforeSave(filePath);
        SrdCatalogCompatibility.Apply(data);
        string json = JsonUtility.ToJson(data, true);
        File.WriteAllText(filePath, json);

        Debug.Log($"Karakter mentve: {filePath}");
    }

    public CharacterData LoadCharacter(string id)
    {
        string filePath = Path.Combine(GetCharacterFolderPath(id), "data.json");
        if (!File.Exists(filePath))
            return null;

        string json = File.ReadAllText(filePath);
        var result = JsonUtility.FromJson<CharacterData>(json);
        SrdCatalogCompatibility.Apply(result);
        return result;
    }

    public List<CharacterData> GetAllCharacters()
    {
        List<CharacterData> list = new List<CharacterData>();
        string[] dirs = Directory.GetDirectories(SaveFolder);

        foreach (string dir in dirs)
        {
            string dataPath = Path.Combine(dir, "data.json");
            if (File.Exists(dataPath))
            {
                string json = File.ReadAllText(dataPath);
                CharacterData character = JsonUtility.FromJson<CharacterData>(json);
                if (character != null)
                {
                    SrdCatalogCompatibility.Apply(character);
                    list.Add(character);
                }
            }
        }
        return list;
    }

    public void DeleteCharacter(string id)
    {
        string folderPath = GetCharacterFolderPath(id);
        if (Directory.Exists(folderPath))
            Directory.Delete(folderPath, true);
    }

    public void SavePortrait(string characterId, string sourceFilePath, out string fileName, out string hash)
    {
        fileName = "";
        hash = "";

        if (!File.Exists(sourceFilePath))
            return;

        string folderPath = GetCharacterFolderPath(characterId);
        string ext = Path.GetExtension(sourceFilePath).ToLower();
        fileName = "portrait" + ext;
        string destPath = Path.Combine(folderPath, fileName);

        File.Copy(sourceFilePath, destPath, true);
        hash = ComputeFileHash(destPath);

        Debug.Log($"Portré mentve: {destPath} | Hash: {hash}");
    }

    public void SaveIcon(string characterId, string sourceFilePath, out string fileName, out string hash)
    {
        fileName = "";
        hash = "";

        if (!File.Exists(sourceFilePath))
            return;

        string folderPath = GetCharacterFolderPath(characterId);
        string ext = Path.GetExtension(sourceFilePath).ToLower();
        fileName = "icon" + ext;
        string destPath = Path.Combine(folderPath, fileName);

        File.Copy(sourceFilePath, destPath, true);
        hash = ComputeFileHash(destPath);

        Debug.Log($"Ikon mentve: {destPath} | Hash: {hash}");
    }

    public string ComputeFileHash(string filePath)
    {
        using (var md5 = MD5.Create())
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            byte[] hashBytes = md5.ComputeHash(bytes);
            StringBuilder sb = new StringBuilder();
            foreach (byte b in hashBytes)
                sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    public string GetPortraitPath(string characterId, string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return "";
        return Path.Combine(GetCharacterFolderPath(characterId), fileName);
    }

    public string GetIconPath(string characterId, string fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return "";
        return Path.Combine(GetCharacterFolderPath(characterId), fileName);
    }
}