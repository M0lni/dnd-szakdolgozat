using System;
using UnityEngine;
using WebP;

namespace DnD.Items
{
    // Uses the same installed WebP plugin API as BestiaryImageLoader.
    public static class ItemImageDecoder
    {
        public static Texture2D Decode(byte[] bytes, out string error)
        {
            error = null;
            Texture2D texture = null;
            try
            {
                bool webp = bytes != null && bytes.Length >= 12 &&
                    bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' &&
                    bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P';
                if (webp)
                {
                    texture = Texture2DExt.CreateTexture2DFromWebP(bytes, lMipmaps: false, lLinear: false,
                        lError: out Error decodeError, makeNoLongerReadable: false);
                    if (decodeError != Error.Success || texture == null)
                        error = "WebP decoding error: " + decodeError;
                }
                else
                {
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (bytes == null || !texture.LoadImage(bytes)) error = "Unable to read the image format.";
                }
                if (error == null)
                {
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    return texture;
                }
            }
            catch (Exception ex) { error = "Image decoding error: " + ex.Message; }
            if (texture != null) UnityEngine.Object.Destroy(texture);
            return null;
        }
    }
}
