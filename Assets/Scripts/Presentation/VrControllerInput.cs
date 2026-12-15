using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.OpenXR.Input;

namespace OrbitalCourier
{
    public sealed class VrControllerInput : IDisposable
    {
        private readonly InputActionAsset actions;
        public Hand Left { get; }
        public Hand Right { get; }

        public VrControllerInput()
        {
            // Включаем действия до InitializeLoader, поскольку OpenXR привязывает их при создании сеанса
            // Обе сборки используют одну и ту же раскладку контроллеров Touch
            var source = Resources.Load<InputActionAsset>("Input/QuestControls");
            if (source == null) throw new InvalidOperationException("Missing QuestControls input asset");
            actions = UnityEngine.Object.Instantiate(source);
            Left = new Hand(actions.FindActionMap("Left", true));
            Right = new Hand(actions.FindActionMap("Right", true));
            actions.Enable();
        }

        public void Sample(bool available) { Left.Sample(available); Right.Sample(available); }

        public void Dispose()
        {
            actions.Disable();
            if (Application.isPlaying) UnityEngine.Object.Destroy(actions);
            else UnityEngine.Object.DestroyImmediate(actions);
        }

        public sealed class Hand
        {
            private readonly InputAction position, rotation, aimPosition, aimRotation, tracked, trackingState, trigger, stick, secondary;
            private readonly InputAction haptic;
            public bool Tracked { get; private set; }
            public bool Trigger { get; private set; }
            public bool TriggerPressed { get; private set; }
            public bool SecondaryPressed { get; private set; }
            public Vector2 Movement { get; private set; }
            public Vector3 Position => position.ReadValue<Vector3>();
            public Quaternion Rotation => rotation.ReadValue<Quaternion>();
            public Vector3 AimPosition => HasAim ? aimPosition.ReadValue<Vector3>() : Position;
            public Quaternion AimRotation => HasAim ? aimRotation.ReadValue<Quaternion>() : Rotation;
            public string DeviceName => position.activeControl?.device.displayName ?? "none";
            private bool HasAim => aimPosition.controls.Count > 0 && aimRotation.controls.Count > 0;

            public Hand(InputActionMap map)
            {
                position = map.FindAction("Position", true); rotation = map.FindAction("Rotation", true);
                aimPosition = map.FindAction("AimPosition", true); aimRotation = map.FindAction("AimRotation", true);
                tracked = map.FindAction("Tracked", true); trackingState = map.FindAction("TrackingState", true);
                trigger = map.FindAction("Trigger", true); stick = map.FindAction("Stick", true);
                secondary = map.FindAction("Secondary", true);
                haptic = map.FindAction("Haptic", true);
            }

            public void Pulse(float amplitude, float duration)
            {
                if (!Tracked) return;
                if (haptic.controls.Count > 0)
                    OpenXRInput.SendHapticImpulse(haptic, amplitude, duration, haptic.controls[0].device);
                else if (tracked.activeControl?.device is XRControllerWithRumble touch)
                    touch.SendImpulse(amplitude, duration);
            }

            public void Sample(bool available)
            {
                bool wasTracked = Tracked;
                // Учитываем руку и луч только при наличии данных и о положении, и о повороте
                // Так луч не застывает на прежнем месте, когда контроллер засыпает или отключается
                Tracked = available && tracked.IsPressed() && (trackingState.ReadValue<int>() & 3) == 3;
                bool pressed = Tracked && trigger.IsPressed();
                TriggerPressed = wasTracked && pressed && !Trigger;
                Trigger = pressed;
                SecondaryPressed = Tracked && wasTracked && secondary.WasPressedThisFrame();
                Movement = Tracked ? Vector2.ClampMagnitude(stick.ReadValue<Vector2>(), 1) : Vector2.zero;
            }
        }
    }
}
