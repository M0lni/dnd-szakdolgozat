using UnityEngine;
using UnityEngine.UI;

namespace DnD.UI
{
    // Scene backgrounds and runtime cards share one surface material.
    // DetailUI uses this helper when constructing paper-colored backgrounds.
    // It changes only the material: geometry, tint, raycasts and layout remain
    // owned by the original Image and its existing scripts.
    public static class ParchmentSurfaces
    {
        private const string MaterialResource = "DnDUI/ParchmentSurface";
        private static Material surface;
        private static bool attemptedLoad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            surface = null;
            attemptedLoad = false;
        }

        public static void ApplyToNewBackground(Image image)
        {
            if (image == null || image.sprite != null ||
                image.material != image.defaultMaterial ||
                image.GetComponent<Selectable>() != null ||
                !IsPaperColor(image.color)) return;

            if (!attemptedLoad)
            {
                attemptedLoad = true;
                surface = Resources.Load<Material>(MaterialResource);
                if (surface == null)
                    Debug.LogWarning("Parchment surface material is missing. Keeping the original UI background.");
            }
            if (surface != null) image.material = surface;
        }

        // Pale paper/card
        // shades qualify; dark overlays, gold accents, grey buttons, health
        // indicators and near-white input fields do not.
        private static bool IsPaperColor(Color color) =>
            color.a >= .8f && color.r >= .84f && color.g >= .76f &&
            color.b >= .65f && color.r >= color.g && color.g >= color.b &&
            color.r - color.b >= .069f && color.r - color.b <= .251f;
    }
}
