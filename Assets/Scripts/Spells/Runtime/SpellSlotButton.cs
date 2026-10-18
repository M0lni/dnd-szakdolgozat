using System;
using UnityEngine;
using UnityEngine.UI;

namespace DnD.Spells
{
    public sealed class SpellSlotButton : MonoBehaviour
    {
        public Button button;
        public SpellSlotCircleGraphic circle;
        private Action clicked;
        private void Awake() { if (button != null) button.onClick.AddListener(Click); }
        public void Bind(bool used, Action onClick)
        { clicked = onClick; if (circle != null) circle.SetUsed(used); }
        private void Click() => clicked?.Invoke();
        private void OnDestroy() { if (button != null) button.onClick.RemoveListener(Click); }
    }
}
