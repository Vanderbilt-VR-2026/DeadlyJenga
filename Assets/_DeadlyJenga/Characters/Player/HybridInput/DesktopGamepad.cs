using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace DeadlyJenga.CandyPlayers
{
    public static class DesktopGamepad
    {
        // OpenXR 1.16 registers an XR device named DPad over the standard control.
        // Native pads redeclare the D-pad in their own layouts, so override them together.
        [Serializable]
        sealed class GamepadLayoutOverride
        {
            public string name = "CandyGamepadControls";
            public string extend = "Gamepad";
            public string[] extendMultiple;
            public Control[] controls = { new Control() };

            [Serializable]
            public sealed class Control
            {
                public string name = "dpad";
                public string layout = "CandyGamepadDpad";
            }
        }

        // Keep the workaround local to gamepads so OpenXR's D-Pad device is still available.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        static void RegisterLayouts()
        {
            InputSystem.RegisterLayout<UnityEngine.InputSystem.Controls.DpadControl>("CandyGamepadDpad");
            var layouts = new GamepadLayoutOverride
            {
                extendMultiple = InputSystem.ListLayoutsBasedOn("Gamepad").ToArray()
            };
            InputSystem.RegisterLayoutOverride(JsonUtility.ToJson(layouts));
        }
        public static Gamepad Current
        {
            get
            {
                int mode=PlayerPrefs.GetInt("DeadlyJenga.PreferredControlMode",0);
                if(mode!=4&&(mode!=0||XRSettings.isDeviceActive))return null;
                var pad=Gamepad.current;
                if(pad!=null&&pad.added&&pad.enabled)return pad;
                foreach(var device in Gamepad.all)if(device.added&&device.enabled)return device;
                return null;
            }
        }
        public static Vector2 Move=>Current?.leftStick.ReadValue()??Vector2.zero;
        public static Vector2 Look=>Current?.rightStick.ReadValue()??Vector2.zero;
        // Raw values avoid applying Unity's default dead zone before the player's own.
        public static Vector2 ShapeStick(Vector2 raw, float inner, float curve)
        {
            float length = raw.magnitude;
            inner = Mathf.Clamp(inner, .02f, .35f);
            if (length <= inner) return Vector2.zero;
            float t = Mathf.InverseLerp(inner, .95f, length);
            float gain = Mathf.Lerp(t, t * t, curve);
            return raw * (gain / length);
        }

        public static Vector2 DesktopLookDelta(Vector2 mousePixels, Vector2 stick, float mouseGain,
            float degreesPerSecond, float dt, float lensScale, float verticalScale)
        {
            // Pointer events already accumulate per frame. Only stick input is a rate.
            Vector2 pad = stick * (degreesPerSecond * Mathf.Clamp(dt, 0, .05f));
            pad.y *= verticalScale;
            return (mousePixels * mouseGain + pad) * lensScale;
        }

        public static float ZoomScale(float normalFov, float currentFov, float aimGain)
        {
            if (normalFov < 1f || currentFov >= normalFov) return 1f;
            float ratio = Mathf.Tan(currentFov * Mathf.Deg2Rad * .5f) /
                Mathf.Tan(normalFov * Mathf.Deg2Rad * .5f);
            return ratio * Mathf.Lerp(1, aimGain, Mathf.SmoothStep(0, 1, (1 - ratio) * 5));
        }

        public static bool JumpPressed=>Current?.buttonSouth.wasPressedThisFrame==true;
        public static bool JumpHeld=>Current?.buttonSouth.isPressed==true;
        public static bool SprintPressed=>Current?.leftStickButton.wasPressedThisFrame==true;
        public static bool SprintHeld=>Current?.leftStickButton.isPressed==true;
        public static bool FirePressed=>Current?.rightTrigger.wasPressedThisFrame==true;
        public static bool FireHeld=>Current?.rightTrigger.isPressed==true;
        public static bool ReadDesktopFire(bool armed, out bool pressed)
        {
            var mouse = Cursor.lockState == CursorLockMode.Locked ? Mouse.current : null;
            var pad = Current;
            pressed = mouse?.leftButton.wasPressedThisFrame == true || pad?.rightTrigger.wasPressedThisFrame == true;
            // Keep a press/release inside one input update for exactly this frame.
            return mouse?.leftButton.isPressed == true || pad?.rightTrigger.isPressed == true || (armed && pressed);
        }

        public static bool AimHeld=>Current?.leftTrigger.isPressed==true;
        public static bool InteractPressed=>Current?.buttonWest.wasPressedThisFrame==true;
        public static bool InteractHeld=>Current?.buttonWest.isPressed==true;
        public static bool HolsterPressed=>Current?.buttonNorth.wasPressedThisFrame==true;
        public static bool DropPressed=>Current?.leftShoulder.wasPressedThisFrame==true;
        public static bool ModePressed=>Current?.rightShoulder.wasPressedThisFrame==true;
        public static bool ReloadPressed=>Current?.dpad.down.wasPressedThisFrame==true;
        public static bool BashPressed=>Current?.rightStickButton.wasPressedThisFrame==true;
        public static bool MenuPressed=>Current?.startButton.wasPressedThisFrame==true;
        public static bool MenuHeld=>Current?.startButton.isPressed==true;
        public static bool SelectPressed=>InteractPressed||JumpPressed;
        public static bool SelectHeld=>Current?.buttonWest.isPressed==true||JumpHeld;
        public static float Lift=>(JumpHeld?1:0)-(Current?.buttonEast.isPressed==true?1:0);
        public static bool Moving=>Move.sqrMagnitude>.001f||JumpHeld||SprintHeld;
    }
}
