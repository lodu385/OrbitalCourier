using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbitalCourier
{
    // В тестовой сцене только камера, объекты для ориентации и часы
    // Игровой интерфейс, симуляция, сохранение прогресса и подключение кресла здесь не нужны
    public sealed class VrCheckScene : MonoBehaviour
    {
        private VrRuntime vr;
        private Transform cube;
        private TextMesh clock, status;
        private double began;
        private readonly List<Material> materials = new();

        public static void Create(GameObject owner, bool preview = false)
        {
            var check = owner.AddComponent<VrCheckScene>();
            check.Build(preview);
        }

        private void Build(bool preview)
        {
            began = Time.realtimeSinceStartupAsDouble;
            var camera = new GameObject("VR check camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            camera.transform.SetParent(transform, false);
            camera.tag = "MainCamera";
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.015f, .025f, .05f);
            camera.nearClipPlane = .08f; camera.farClipPlane = 50;
            camera.fieldOfView = 68;

            var floor = Material(new Color(.06f, .10f, .15f));
            var mint = Material(new Color(.2f, .9f, .7f));
            var gold = Material(new Color(1, .65f, .12f));
            var blue = Material(new Color(.2f, .5f, 1));
            Box("Floor", new Vector3(0, -1.25f, 0), new Vector3(12, .1f, 12), floor);
            for (int i = -5; i <= 5; i++)
            {
                Box("Grid X", new Vector3(i, -1.19f, 0), new Vector3(.012f, .01f, 12), blue);
                Box("Grid Z", new Vector3(0, -1.19f, i), new Vector3(12, .01f, .012f), blue);
            }
            Box("Left landmark", new Vector3(-1.8f, -.1f, 3), new Vector3(.18f, 2, .18f), mint);
            Box("Right landmark", new Vector3(1.8f, -.1f, 3), new Vector3(.18f, 2, .18f), gold);
            Box("Side left", new Vector3(-3, -.1f, 0), new Vector3(.3f, 2, .3f), mint);
            Box("Side right", new Vector3(3, -.1f, 0), new Vector3(.3f, 2, .3f), gold);
            cube = Box("Rotating cube", new Vector3(0, -.1f, 2.5f), Vector3.one * .55f, mint);
            var stripe = Box("Cube stripe", Vector3.zero, new Vector3(1.02f, .18f, 1.02f), gold);
            stripe.SetParent(cube, false);
            Label("ПРОВЕРКА VR", new Vector3(0, 1, 3), .075f);
            clock = Label("00:00.0", new Vector3(0, .65f, 3), .08f);
            Label("Куб вращается, время меняется.", new Vector3(0, -.7f, 3), .027f);
            Label("Поверните голову: столбы остаются на месте.", new Vector3(0, -.93f, 3), .025f);
            Label("Y или F6: центр   ESC: выход\nВозьмите контроллеры, нажмите курки: цвет луча изменится.", new Vector3(0, -1.3f, 3), .02f);
            status = Label("Подключение Quest Link...", new Vector3(0, 1.3f, 3), .028f);
            vr = VrRuntime.Create(gameObject, camera, null, preview);
            Debug.Log("VR_CHECK_SCENE preview=" + preview + " chair=disabled canvas=none");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            int capture = Array.IndexOf(args, "--vr-check-capture");
            if (preview && capture >= 0 && capture + 1 < args.Length)
                StartCoroutine(Capture(args[capture + 1]));
#endif
        }

        private void Update()
        {
            vr?.Step(true);
            double seconds = Time.realtimeSinceStartupAsDouble - began;
            cube.localRotation = Quaternion.Euler(20, (float)(seconds * 55 % 360), 15);
            clock.text = $"{(int)seconds / 60:00}:{seconds % 60:00.0}";
            status.text = vr != null ? (vr.Ready ? "QUEST LINK | " + vr.ControllerStatus : vr.Status) : "ПРЕДПРОСМОТР БЕЗ ШЛЕМА";
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Application.Quit();
        }

        private Material Material(Color color)
        {
            var material = new Material(Shader.Find("Unlit/Color")) { color = color };
            materials.Add(material);
            return material;
        }

        private Transform Box(string name, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name; obj.transform.SetParent(transform, false);
            obj.transform.localPosition = position; obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(obj.GetComponent<Collider>());
            return obj.transform;
        }

        private TextMesh Label(string text, Vector3 position, float size)
        {
            var obj = new GameObject("VR check label", typeof(TextMesh));
            obj.transform.SetParent(transform, false); obj.transform.localPosition = position;
            var label = obj.GetComponent<TextMesh>();
            label.font = Resources.Load<Font>("Fonts/Tiny5-Regular");
            label.fontSize = 64; label.characterSize = size;
            label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center;
            label.color = new Color(.86f, .95f, 1); label.text = text;
            obj.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            return label;
        }

        private void OnDestroy()
        {
            foreach (var material in materials) if (material != null) Destroy(material);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IEnumerator Capture(string path)
        {
            yield return new WaitForSecondsRealtime(3);
            ScreenCapture.CaptureScreenshot(path + "-first.png");
            yield return new WaitForSecondsRealtime(2);
            ScreenCapture.CaptureScreenshot(path + "-second.png");
            yield return new WaitForSecondsRealtime(1);
            Debug.Log("VR_CHECK_CAPTURE_COMPLETE");
            Application.Quit();
        }
#endif
    }
}
