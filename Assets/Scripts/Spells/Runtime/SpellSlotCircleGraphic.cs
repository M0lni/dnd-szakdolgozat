using System;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    // A real circular UI graphic: no image files, Unicode glyphs or font dependencies.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class SpellSlotCircleGraphic : MaskableGraphic
    {
        public Color usedColor = new Color(0.79f, 0.56f, 0.29f, 1);
        public Color unusedColor = new Color(0.99f, 0.96f, 0.88f, 1);
        [SerializeField] private bool used;

        public void SetUsed(bool value) { used = value; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            float radius = Math.Min(rect.width, rect.height) * 0.46f;
            float inner = Math.Max(0, radius - 2f);
            const int segments = 32;
            for (int i = 0; i < segments; i++)
            {
                double a = i * Math.PI * 2 / segments, b = (i + 1) * Math.PI * 2 / segments;
                float ax = (float)Math.Cos(a), ay = (float)Math.Sin(a);
                float bx = (float)Math.Cos(b), by = (float)Math.Sin(b);
                int vertex = mesh.currentVertCount;
                var fill = used ? usedColor : unusedColor;
                mesh.AddVert(new Vector3(rect.center.x, rect.center.y, 0), fill, Vector2.zero);
                mesh.AddVert(new Vector3(rect.center.x + ax * inner, rect.center.y + ay * inner, 0), fill, Vector2.zero);
                mesh.AddVert(new Vector3(rect.center.x + bx * inner, rect.center.y + by * inner, 0), fill, Vector2.zero);
                mesh.AddTriangle(vertex, vertex + 1, vertex + 2);
                vertex = mesh.currentVertCount;
                mesh.AddVert(new Vector3(rect.center.x + ax * inner, rect.center.y + ay * inner, 0), color, Vector2.zero);
                mesh.AddVert(new Vector3(rect.center.x + ax * radius, rect.center.y + ay * radius, 0), color, Vector2.zero);
                mesh.AddVert(new Vector3(rect.center.x + bx * radius, rect.center.y + by * radius, 0), color, Vector2.zero);
                mesh.AddVert(new Vector3(rect.center.x + bx * inner, rect.center.y + by * inner, 0), color, Vector2.zero);
                mesh.AddTriangle(vertex, vertex + 1, vertex + 2);
                mesh.AddTriangle(vertex, vertex + 2, vertex + 3);
            }
        }
    }
}
