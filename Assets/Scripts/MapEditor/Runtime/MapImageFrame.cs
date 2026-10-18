using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class MapImageFrame : MaskableGraphic
{
    protected override void Awake() { base.Awake(); raycastTarget = false; color = new Color(0.05f, 0.65f, 1, 1); }
    protected override void OnPopulateMesh(VertexHelper helper)
    {
        helper.Clear(); Rect r = rectTransform.rect; float t = Mathf.Min(2, Mathf.Min(r.width, r.height) * 0.5f);
        Quad(helper, r.xMin, r.yMin, r.xMax, r.yMin + t); Quad(helper, r.xMin, r.yMax - t, r.xMax, r.yMax);
        Quad(helper, r.xMin, r.yMin + t, r.xMin + t, r.yMax - t); Quad(helper, r.xMax - t, r.yMin + t, r.xMax, r.yMax - t);
    }
    private void Quad(VertexHelper helper, float left, float bottom, float right, float top)
    {
        int i = helper.currentVertCount;
        helper.AddVert(new Vector3(left, bottom), color, Vector2.zero); helper.AddVert(new Vector3(left, top), color, Vector2.zero);
        helper.AddVert(new Vector3(right, top), color, Vector2.zero); helper.AddVert(new Vector3(right, bottom), color, Vector2.zero);
        helper.AddTriangle(i, i + 1, i + 2); helper.AddTriangle(i, i + 2, i + 3);
    }
}
