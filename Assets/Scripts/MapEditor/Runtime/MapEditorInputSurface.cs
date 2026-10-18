using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Map-owned interactive graphics (for example battle tokens) can contain a Button.
public interface IMapPointerTarget { }

// Viewport pointer handling prevents toolbar clicks from editing the map.
public class MapEditorInputSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    public MapManager manager;
    private int pointerId;
    private bool captured, panning, dragged;
    private Vector2 lastPosition;
    private bool NativeScrollRectReceivesEvents => manager != null && manager.scrollRect.gameObject == gameObject;

    public void OnPointerDown(PointerEventData data)
    {
        if (manager == null || !manager.isActiveAndEnabled || captured || data.button != PointerEventData.InputButton.Left) return;
        GameObject hit = data.pointerCurrentRaycast.gameObject;
        if (hit != null && hit.GetComponentInParent<Selectable>() != null &&
            !(manager.Mode == MapEditorMode.Select && hit.GetComponentInParent<IMapPointerTarget>() != null)) return;
        if (!manager.TryPointer(data, out var point)) return;
        captured = true; dragged = false; pointerId = data.pointerId; lastPosition = data.position;
        panning = manager.Mode == MapEditorMode.Select;
        manager.PointerDown(point);
    }
    public void OnBeginDrag(PointerEventData data)
    {
        if (!Matches(data)) return;
        dragged = true;
        if (panning && !NativeScrollRectReceivesEvents) manager.scrollRect.OnBeginDrag(data);
    }
    public void OnDrag(PointerEventData data)
    {
        if (!Matches(data)) return;
        dragged = true;
        lastPosition = data.position;
        if (panning) { if (!NativeScrollRectReceivesEvents) manager.scrollRect.OnDrag(data); return; }
        if (manager.TryPointer(data, out var point) || manager.TryClampedDrawingPointer(data, out point)) manager.PointerDrag(point);
        else manager.PointerOutside();
    }
    public void OnPointerUp(PointerEventData data) { Finish(data); }
    public void OnEndDrag(PointerEventData data) { Finish(data); }
    private bool Matches(PointerEventData data) => captured && data.pointerId == pointerId;
    private void Finish(PointerEventData data)
    {
        if (!Matches(data)) return;
        if (panning)
        {
            if (!NativeScrollRectReceivesEvents) manager.scrollRect.OnEndDrag(data);
            if (!dragged) manager.PointerClick(data);
        }
        else
        {
            if (manager.TryPointer(data, out var point) || manager.TryClampedDrawingPointer(data, out point)) manager.PointerDrag(point, true);
            manager.PointerUp();
        }
        captured = panning = dragged = false;
    }
    public void OnScroll(PointerEventData data)
    {
        if (manager != null && manager.isActiveAndEnabled && manager.Mode == MapEditorMode.Select &&
            !NativeScrollRectReceivesEvents && !captured && manager.TryPointer(data, out _))
            manager.scrollRect.OnScroll(data);
    }
    public void CancelCapture()
    {
        if (captured && manager != null && EventSystem.current != null)
            manager.scrollRect.OnEndDrag(new PointerEventData(EventSystem.current)
                { pointerId = pointerId, position = lastPosition, button = PointerEventData.InputButton.Left });
        captured = panning = dragged = false;
    }
    private void Update()
    {
        if (!captured || panning) return;
#if ENABLE_INPUT_SYSTEM
        bool cancel = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame ||
            Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        bool cancel = Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1);
#else
        bool cancel = false;
#endif
        if (cancel) { CancelCapture(); if (manager != null) manager.CancelEditing(); }
    }
    private void OnApplicationFocus(bool focus) { if (!focus) { CancelCapture(); if (manager != null) manager.CancelEditing(); } }
    private void OnDisable() { CancelCapture(); if (manager != null) manager.CancelEditing(); }
}
