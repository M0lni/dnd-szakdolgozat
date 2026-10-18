using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WebP; // a plugin namespace-e

public static class BestiaryImageLoader
{
    private static Dictionary<string, Texture2D> _textureCache = new Dictionary<string, Texture2D>();

    public static Texture2D LoadTokenImage(CharacterData characterData)
    {
        if (characterData == null || string.IsNullOrEmpty(characterData.tokenImagePath))
            return null;

        return LoadImage(characterData.tokenImagePath);
    }

    public static Texture2D LoadPortraitImage(CharacterData characterData)
    {
        if (characterData == null) return null;
        // Empty, missing and undecodable portraits all fall back to the token image.
        Texture2D portrait = LoadImage(characterData.portraitImagePath);
        return portrait != null ? portrait : LoadTokenImage(characterData);
    }

    public static Texture2D LoadImage(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
            return null;

        relativePath = relativePath.Replace('\\', '/');
        if (_textureCache.TryGetValue(relativePath, out var cachedTexture))
        {
            if (cachedTexture != null) return cachedTexture;
            _textureCache.Remove(relativePath);
        }

        // Teljes path összeállítása és normalizálása
        string fullPath = Path.Combine(Application.streamingAssetsPath, relativePath);
        fullPath = fullPath.Replace('\\', '/');

        if (!File.Exists(fullPath))
        {
            Debug.LogWarning($"[BestiaryImageLoader] Kép nem található: {fullPath}");
            return null;
        }

        try
        {
            byte[] fileData = File.ReadAllBytes(fullPath);
            Texture2D texture = null;
            bool success = false;

            // WebP formátum ellenőrzése és dekódolás
            if (IsWebP(fileData))
            {
                texture = Texture2DExt.CreateTexture2DFromWebP(
                    fileData, 
                    lMipmaps: false, 
                    lLinear: false, 
                    lError: out Error lError, 
                    makeNoLongerReadable: false
                );
                
                success = lError == Error.Success && texture != null;
                
                if (!success)
                {
                    Debug.LogError($"[BestiaryImageLoader] WebP dekódolási hiba ({fullPath}): {lError}");
                }
            }
            else
            {
                // PNG/JPG natív betöltés
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                success = texture.LoadImage(fileData);
            }

            if (!success)
            {
                if (texture != null)
                    UnityEngine.Object.Destroy(texture);
                return null;
            }

            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            _textureCache[relativePath] = texture;

            Debug.Log($"[BestiaryImageLoader] Kép betöltve: {relativePath} ({texture.width}x{texture.height})");

            return texture;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[BestiaryImageLoader] Hiba a kép betöltésekor ({fullPath}): {ex.Message}");
            return null;
        }
    }

    private static bool IsWebP(byte[] data)
    {
        return data.Length >= 12 && 
               data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
               data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P';
    }

    public static bool FileExists(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
            return false;

        string fullPath = Path.Combine(Application.streamingAssetsPath, relativePath);
        fullPath = fullPath.Replace('\\', '/');
        return File.Exists(fullPath);
    }

    public static void ClearCache()
    {
        foreach (var texture in _textureCache.Values)
        {
            if (texture != null)
                UnityEngine.Object.Destroy(texture);
        }
        _textureCache.Clear();

        Debug.Log("[BestiaryImageLoader] Cache kiürítve");
    }

    public static void RemoveFromCache(string relativePath)
    {
        if (string.IsNullOrEmpty(relativePath)) return;
        relativePath = relativePath.Replace('\\', '/');
        if (_textureCache.TryGetValue(relativePath, out var texture))
        {
            if (texture != null)
                UnityEngine.Object.Destroy(texture);
            _textureCache.Remove(relativePath);
        }
    }
}
