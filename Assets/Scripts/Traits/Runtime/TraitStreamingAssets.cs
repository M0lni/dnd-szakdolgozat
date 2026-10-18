using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace DnD.Traits
{
    public static class TraitStreamingAssets
    {
        public static IEnumerator ReadText(string relativePath, Action<string> success, Action<string> failure)
        {
            string url = null;
            try
            {
                string normalized = (relativePath ?? "").Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(normalized) || normalized.StartsWith("/") || normalized.Contains(":") ||
                    Array.Exists(normalized.Split('/'), part => part == ".."))
                    throw new ArgumentException("The data path must be relative to StreamingAssets.");
                string root = Application.streamingAssetsPath;
                url = root.Contains("://") ? root.TrimEnd('/') + "/" + normalized :
                    new Uri(Path.GetFullPath(Path.Combine(root, normalized))).AbsoluteUri;
            }
            catch (Exception ex) { failure?.Invoke(ex.Message); }
            if (url == null) yield break;
            using (var request = UnityWebRequest.Get(url))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                    failure?.Invoke("Unable to read " + relativePath + ": " + request.error);
                else success?.Invoke(request.downloadHandler.text);
            }
        }
    }
}
