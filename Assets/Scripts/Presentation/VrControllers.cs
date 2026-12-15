using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OrbitalCourier
{
    // Модели контроллеров следуют за рукоятками и оформлены в стиле кабины
    // Луч меню следует направлению прицеливания OpenXR или направлению рукоятки Oculus
    public sealed class VrControllers : IDisposable
    {
        private readonly VrControllerInput input = new();
        private readonly HandView left, right;
        private readonly Transform origin;
        private readonly FlightHud hud;
        private bool available;
        public Ray? FireRay { get; private set; }
        public Vector2 Movement => available ? input.Left.Movement : Vector2.zero;
        public bool PausePressed => available && input.Right.SecondaryPressed;
        public bool RecenterPressed => input.Left.SecondaryPressed;
        public string Status => "Л: " + (input.Left.Tracked ? "OK" : "НЕТ") + "  П: " + (input.Right.Tracked ? "OK" : "НЕТ");

        public VrControllers(Transform origin, FlightHud hud)
        {
            this.origin = origin; this.hud = hud;
            left = new HandView(origin, false, new Color(.25f, .95f, .72f), -1001);
            right = new HandView(origin, true, new Color(1, .72f, .22f), -1002);
            Application.onBeforeRender += BeforeRender;
            Debug.Log("VR_CONTROLS_PREPARED Touch actions enabled before XR startup");
        }

        public void Sample(bool ready) { input.Sample(ready); }

        public void CargoPulse()
        {
            input.Left.Pulse(.20f, .055f);
            input.Right.Pulse(.20f, .055f);
        }

        public void DeliveryPulse(bool rightHand)
        {
            var hand = rightHand ? input.Right : input.Left;
            hand.Pulse(.32f, .12f);
        }

        public void Present(bool ready)
        {
            FireRay = null;
            available = ready;
            UpdateHand(left, input.Left, true);
            UpdateHand(right, input.Right, true);
        }

        private void BeforeRender()
        {
            UpdateHand(left, input.Left, false);
            UpdateHand(right, input.Right, false);
        }

        private void UpdateHand(HandView view, VrControllerInput.Hand hand, bool processInput)
        {
            bool tracked = available && hand.Tracked;
            view.SetTracked(tracked, hand.DeviceName);
            if (!tracked) { if (processInput) view.Pointer.Cancel(); return; }
            view.Root.localPosition = hand.Position; view.Root.localRotation = hand.Rotation;
            var ray = new Ray(origin.TransformPoint(hand.AimPosition), origin.rotation * hand.AimRotation * Vector3.forward);
            bool menu = hud != null && hud.MenuVisible;
            if (view.Barrel != null)
            {
                bool showCannon = hud != null && !menu;
                view.Barrel.gameObject.SetActive(showCannon);
                view.Barrel.SetPositionAndRotation(ray.origin, origin.rotation * hand.AimRotation);
                if (processInput && showCannon && hand.TriggerPressed && Application.isFocused)
                    FireRay = new Ray(view.Muzzle.position, view.Barrel.forward);
            }
            Vector3 hit = ray.GetPoint(2);
            Button target = menu ? hud.FindVrButton(ray, out hit) : null;
            if (processInput && view.Pointer.Step(target, hand.Trigger, menu))
            {
                if (Application.isFocused) hand.Pulse(.22f, .045f);
                Debug.Log("VR_UI_CLICK hand=" + view.Name + " button=" + target.name);
            }
            // В полёте луч короткий, а в меню и тестовой сцене показываем его целиком
            bool longRay = menu || hud == null;
            view.Beam.SetPosition(0, ray.origin + ray.direction * .04f);
            view.Beam.SetPosition(1, longRay ? hit : ray.GetPoint(.16f));
            view.Tip.gameObject.SetActive(target != null);
            view.Tip.position = hit - ray.direction * .003f;
            view.Accent.color = target != null ? Color.white : hand.Trigger ? new Color(1, .4f, .2f) : view.Color;
        }

        public void Dispose()
        {
            Application.onBeforeRender -= BeforeRender;
            left.Dispose(); right.Dispose(); input.Dispose();
        }

        private sealed class HandView : IDisposable
        {
            public readonly string Name;
            public readonly Color Color;
            public readonly Transform Root, Tip, Barrel, Muzzle;
            public readonly LineRenderer Beam;
            public readonly VrUiPointer Pointer;
            public readonly Material Accent;
            private readonly Material shell;
            private bool tracked;

            public HandView(Transform origin, bool rightHand, Color color, int pointerId)
            {
                Name = rightHand ? "Right" : "Left";
                Color = color;
                Root = new GameObject(Name + " Quest controller").transform;
                Root.SetParent(origin, false);
                var model = new GameObject("Model").transform;
                model.SetParent(Root, false);
                // Наклон площадки относительно хвата измерен по кнопке A модели Quest 2 из WebXR Input Profiles
                if (rightHand) model.localRotation = Quaternion.Euler(41, -9, 0);
                float side = rightHand ? -1 : 1;
                shell = new Material(Shader.Find("Unlit/Color")) { color = new Color(.13f, .18f, .27f) };
                Accent = new Material(Shader.Find("Unlit/Color")) { color = color };
                Box(model, "Grip", new Vector3(0, -.025f, -.015f), new Vector3(.035f, .07f, .045f), shell);
                Box(model, "Top", new Vector3(0, .012f, .012f), new Vector3(.065f, .022f, .075f), shell);
                Box(model, "Stripe", new Vector3(0, -.025f, -.039f), new Vector3(.024f, .055f, .004f), Accent);
                Box(model, "Stick", new Vector3(side * -.014f, .028f, .014f), new Vector3(.014f, .012f, .014f), Accent);
                Box(model, "Button one", new Vector3(side * .019f, .026f, .004f), Vector3.one * .008f, Accent);
                Box(model, "Button two", new Vector3(side * .017f, .026f, .023f), Vector3.one * .008f, Accent);
                Box(model, "Trigger", new Vector3(0, -.008f, .05f), new Vector3(.024f, .018f, .016f), Accent);
                if (!rightHand)
                {
                    Barrel = new GameObject("Courier cannon").transform;
                    Barrel.SetParent(Root, false);
                    Box(Barrel, "Housing", new Vector3(0, 0, .07f), new Vector3(.06f, .05f, .12f), shell);
                    Box(Barrel, "Barrel", new Vector3(0, 0, .15f), new Vector3(.036f, .036f, .10f), Accent);
                    Muzzle = new GameObject("Muzzle").transform;
                    Muzzle.SetParent(Barrel, false);
                    Muzzle.localPosition = new Vector3(0, 0, .20f);
                }
                Beam = new GameObject(Name + " UI ray", typeof(LineRenderer)).GetComponent<LineRenderer>();
                Beam.transform.SetParent(Root, false); Beam.sharedMaterial = Accent;
                Beam.useWorldSpace = true; Beam.positionCount = 2; Beam.startWidth = .002f; Beam.endWidth = .001f;
                Beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; Beam.receiveShadows = false;
                Tip = Box(Root, "UI cursor", Vector3.zero, Vector3.one * .009f, Accent);
                Pointer = new VrUiPointer(EventSystem.current, pointerId);
                Root.gameObject.SetActive(false);
            }

            public void SetTracked(bool value, string device)
            {
                Root.gameObject.SetActive(value);
                if (tracked != value) Debug.Log("VR_CONTROLLER hand=" + Name + " tracked=" + value + " device=" + device);
                tracked = value;
            }

            private static Transform Box(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
            {
                var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = name; box.transform.SetParent(parent, false);
                box.transform.localPosition = position; box.transform.localScale = scale;
                box.GetComponent<Renderer>().sharedMaterial = material;
                var collider = box.GetComponent<Collider>(); collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
                return box.transform;
            }

            public void Dispose()
            {
                Pointer.Cancel();
                if (Root != null) UnityEngine.Object.Destroy(Root.gameObject);
                UnityEngine.Object.Destroy(shell); UnityEngine.Object.Destroy(Accent);
            }
        }
    }
}
