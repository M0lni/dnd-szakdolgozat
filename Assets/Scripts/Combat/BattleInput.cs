using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// EventSystem handles map clicks; polling covers cancellation and keyboard shortcuts.
public static class BattleInput
{
    public static bool RightMousePressed()
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return false;
#if ENABLE_INPUT_SYSTEM
        return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetMouseButtonDown(1);
#else
        return false;
#endif
    }
    public static bool GetKeyDown(KeyCode key)
    {
        if (DnD.UI.ApplicationMenu.BlocksSceneInput) return false;
        GameObject focused = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        if (focused != null && (focused.GetComponentInParent<TMP_InputField>() != null ||
            focused.GetComponentInParent<InputField>() != null)) return false;
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard == null) return false;
        switch (key)
        {
            case KeyCode.Alpha3: return keyboard.digit3Key.wasPressedThisFrame;
            case KeyCode.Alpha4: return keyboard.digit4Key.wasPressedThisFrame;
            case KeyCode.Alpha5: return keyboard.digit5Key.wasPressedThisFrame;
            case KeyCode.P: return keyboard.pKey.wasPressedThisFrame;
            case KeyCode.M: return keyboard.mKey.wasPressedThisFrame;
            case KeyCode.I: return keyboard.iKey.wasPressedThisFrame;
            case KeyCode.R: return keyboard.rKey.wasPressedThisFrame;
            case KeyCode.N: return keyboard.nKey.wasPressedThisFrame;
            case KeyCode.C: return keyboard.cKey.wasPressedThisFrame;
            case KeyCode.S: return keyboard.sKey.wasPressedThisFrame;
            default: return false;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(key);
#else
        return false;
#endif
    }
}
