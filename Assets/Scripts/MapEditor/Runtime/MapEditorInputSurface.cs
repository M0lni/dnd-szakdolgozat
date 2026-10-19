using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Map-owned interactive graphics (for example battle tokens) can contain a Button.
public interface IMapPointerTarget { }

// Viewport pointer handling prevents toolbar clicks from editing the map.
[DefaultExecutionOrder(-9000)]
public class MapEditorInputSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
{
    public MapManager manager;
    private int pointerId;
    private bool captured, panning, dragged;
    private Vector2 lastPosition;
    private readonly List<RaycastResult> wheelHits = new List<RaycastResult>();
    private PointerEventData wheelProbe;
    private EventSystem wheelEventSystem;
    private ScrollRect mutedScrollRect;
    private float previousScrollSensitivity;
    private bool NativeScrollRectReceivesEvents => manager != null && manager.scrollRect != null && manager.scrollRect.gameObject == gameObject;

    public void OnPointerDown(PointerEventData data)
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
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
    private bool Matches(PointerEventData data) => !DnD.UI.ApplicationMenu.BlocksSceneInput && captured && data.pointerId == pointerId;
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
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
        if (ControlHeld())
        {
            if (!captured && PointerIsOverMap(data) && MapCoordinates.Finite(data.scrollDelta.y))
            {
                if (data.scrollDelta.y > 0) manager.ZoomIn();
                else if (data.scrollDelta.y < 0) manager.ZoomOut();
                data.Use();
            }
            return;
        }
        if (manager != null && manager.isActiveAndEnabled && manager.Mode == MapEditorMode.Select &&
            !NativeScrollRectReceivesEvents && !captured && manager.TryPointer(data, out _))
            manager.scrollRect.OnScroll(data);
    }

    private static bool ControlHeld()
    {
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        return keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
#else
        return false;
#endif
    }

    private bool PointerIsOverMap(PointerEventData data)
    {
        if (data == null || manager == null || !manager.isActiveAndEnabled || !manager.IsReady ||
            manager.scrollRect == null || manager.scrollRect.viewport == null || manager.contentRect == null) return false;
        var hit = data.pointerCurrentRaycast.gameObject;
        if (hit == null) return false;
        var target = hit.transform;
        if (target != manager.scrollRect.viewport && target != manager.contentRect &&
            !target.IsChildOf(manager.contentRect)) return false;
        if (hit.GetComponentInParent<Selectable>() != null && hit.GetComponentInParent<IMapPointerTarget>() == null) return false;
        var module = data.pointerCurrentRaycast.module;
        var camera = module != null ? module.eventCamera : data.enterEventCamera;
        return RectTransformUtility.RectangleContainsScreenPoint(manager.scrollRect.viewport, data.position, camera);
    }

    private void PrepareNativeScroll()
    {
        if (manager == null || !manager.isActiveAndEnabled || !manager.IsReady ||
            !NativeScrollRectReceivesEvents || !ControlHeld() || EventSystem.current == null) return;
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null) return;
        Vector2 position = Mouse.current.position.ReadValue();
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (!Input.mousePresent) return;
        Vector2 position = Input.mousePosition;
#else
        return;
#endif
#if ENABLE_INPUT_SYSTEM || ENABLE_LEGACY_INPUT_MANAGER
        if (wheelProbe == null || wheelEventSystem != EventSystem.current)
        {
            wheelEventSystem = EventSystem.current;
            wheelProbe = new PointerEventData(wheelEventSystem);
        }
        wheelProbe.Reset();
        wheelProbe.position = position;
        wheelHits.Clear();
        wheelEventSystem.RaycastAll(wheelProbe, wheelHits);
        if (wheelHits.Count == 0) return;
        wheelProbe.pointerCurrentRaycast = wheelHits[0];
        wheelHits.Clear();
        if (!PointerIsOverMap(wheelProbe)) return;

        // EventSystem invokes both scroll handlers when they share an object.
        // Mute native wheel movement before dispatch, then restore it afterward.
        mutedScrollRect = manager.scrollRect;
        previousScrollSensitivity = mutedScrollRect.scrollSensitivity;
        mutedScrollRect.scrollSensitivity = 0;
#endif
    }

    private void RestoreNativeScroll()
    {
        if (mutedScrollRect != null) mutedScrollRect.scrollSensitivity = previousScrollSensitivity;
        mutedScrollRect = null;
    }

    private void LateUpdate() { RestoreNativeScroll(); }
    public void CancelCapture()
    {
        if (captured && manager != null && EventSystem.current != null)
            manager.scrollRect.OnEndDrag(new PointerEventData(EventSystem.current)
                { pointerId = pointerId, position = lastPosition, button = PointerEventData.InputButton.Left });
        captured = panning = dragged = false;
    }
    private void Update()
    {
        RestoreNativeScroll();
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return;
        PrepareNativeScroll();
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
    private void OnApplicationFocus(bool focus) { if (!focus) { RestoreNativeScroll(); CancelCapture(); if (manager != null) manager.CancelEditing(); } }
    private void OnDisable() { RestoreNativeScroll(); CancelCapture(); if (manager != null) manager.CancelEditing(); }
}
