using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace DnD.Items
{
    public static class ItemStreamingAssets
    {
        public static string MakeUrl(string root, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(relativePath))
                throw new ArgumentException("Empty StreamingAssets path.");
            string path = relativePath.Replace('\\', '/');
            string[] parts = path.Split('/');
            if (parts.Any(p => p.Length == 0 || p == "." || p == ".." || p.Contains(":")))
                throw new ArgumentException("Invalid relative StreamingAssets path: " + relativePath);
            root = root.Replace('\\', '/').TrimEnd('/');
            if (root.Contains("://") || root.StartsWith("jar:", StringComparison.OrdinalIgnoreCase))
                return root + "/" + string.Join("/", parts.Select(Uri.EscapeDataString));
            return new Uri(Path.GetFullPath(Path.Combine(root, path))).AbsoluteUri;
        }

        public static IEnumerator ReadBytes(string path, Action<byte[]> onSuccess, Action<string> onError)
        {
            string url = null;
            string error = null;
            try { url = MakeUrl(Application.streamingAssetsPath, path); }
            catch (Exception ex) { error = ex.Message; }
            if (error != null) { onError?.Invoke(error); yield break; }
            using (var request = UnityWebRequest.Get(url))
            {
                request.timeout = 30;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                    onError?.Invoke("Unable to load: " + path + "\n" + request.error);
                else
                    onSuccess?.Invoke(request.downloadHandler.data);
            }
        }

        public static IEnumerator ReadText(string path, Action<string> onSuccess, Action<string> onError)
        {
            yield return ReadBytes(path, bytes =>
            {
                string text = Encoding.UTF8.GetString(bytes);
                onSuccess?.Invoke(text.TrimStart('\uFEFF'));
            }, onError);
        }
    }
}
