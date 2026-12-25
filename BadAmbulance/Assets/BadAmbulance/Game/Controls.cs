using UnityEngine;
using UnityEngine.InputSystem;

namespace BadAmbulance
{
    /// <summary>
    /// Every key the game reads, in one place. WASD moves and drives, the mouse looks,
    /// click uses the tool in hand, E is the action key, Q throws.
    /// </summary>
    public static class Controls
    {
        /// <summary>False while a menu is open.</summary>
        public static bool Enabled { get; private set; }

        public static float mouseSpeed = 0.09f; // degrees per pixel

        public static void SetEnabled(bool on)
        {
            Enabled = on;
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        static Keyboard Keys => Enabled ? Keyboard.current : null;
        static Mouse Pointer => Enabled ? Mouse.current : null;

        /// <summary>x = D minus A, y = W minus S. Never longer than 1.</summary>
        public static Vector2 Move
        {
            get
            {
                Keyboard k = Keys;
                if (k == null) return Vector2.zero;
                float x = (k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0);
                float y = (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0);
                return Vector2.ClampMagnitude(new Vector2(x, y), 1);
            }
        }

        public static Vector2 Look => Pointer != null ? Pointer.delta.ReadValue() * mouseSpeed : Vector2.zero;
        public static bool Run => Keys != null && Keys.leftShiftKey.isPressed;
        public static bool Handbrake => Keys != null && Keys.spaceKey.isPressed;
        public static bool ActPressed => Keys != null && Keys.eKey.wasPressedThisFrame;
        public static bool ThrowPressed => Keys != null && Keys.qKey.wasPressedThisFrame;
        public static bool UsePressed => Pointer != null && Pointer.leftButton.wasPressedThisFrame;

        /// <summary>Works in menus too.</summary>
        public static bool MenuPressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
    }
}
