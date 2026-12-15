using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OrbitalCourier
{
    public sealed class SpaceWorld
    {
        public Camera Camera { get; }
        public bool VrMode { get; set; }
        private readonly Transform rig;
        private readonly Transform scenery;
        private readonly Transform station;
        private readonly Material rock;
        private readonly Material cargo;
        private readonly Material accent;
        private readonly Mesh asteroidMesh;
        private readonly Transform projectileRoot;
        private readonly List<Transform> projectileViews = new();
        private readonly Transform[] gates = new Transform[12];

        public SpaceWorld(Transform root)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.23f, .31f, .42f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(.015f, .025f, .055f);
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 270;
            RenderSettings.fogEndDistance = 650;
            rock = Material("Asteroid", new Color(.29f, .32f, .39f));
            cargo = Material("Cargo", new Color(.92f, .62f, .13f));
            accent = Material("Guidance", new Color(.12f, .85f, .79f), true);
            var edge = Material("Cockpit edging", new Color(.09f, .17f, .21f));
            var dim = Material("Route markers", new Color(.06f, .22f, .29f), true);
            var starMaterial = Material("Stars", new Color(.42f, .66f, .82f), true);

            projectileRoot = Node("Cannon shots", root);
            rig = Node("Pilot", root);
            Camera = new GameObject("Pilot camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
            Camera.transform.SetParent(rig, false);
            Camera.tag = "MainCamera";
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(.008f, .015f, .035f);
            Camera.fieldOfView = 68;
            Camera.nearClipPlane = .08f;
            Camera.farClipPlane = 1400;
            var light = new GameObject("Starlight", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(root);
            light.type = LightType.Directional;
            light.color = new Color(.65f, .8f, 1);
            light.intensity = 1.35f;
            light.transform.rotation = Quaternion.Euler(35, -35, 0);

            CourierShip.Build(rig);

            scenery = Node("Distant space", root);
            // Фиксированное зерно генератора задаёт декорации, а игровой маршрут строится отдельно
            var random = new System.Random(47);
            for (int i = 0; i < 200; i++)
            {
                float x = (float)(random.NextDouble() - .5) * 1500;
                float y = (float)(random.NextDouble() - .5) * 900;
                float z = 350 + (float)random.NextDouble() * 650;
                float size = .35f + (float)random.NextDouble() * 1.1f;
                Primitive("Star", PrimitiveType.Quad, scenery, new Vector3(x, y, z), Vector3.one * size, starMaterial);
            }
            var planetMat = Material("Planet", new Color(.06f, .19f, .26f));
            Primitive("Planet", PrimitiveType.Sphere, scenery, new Vector3(-350, 180, 950), Vector3.one * 270, planetMat);
            var moonMat = Material("Moon", new Color(.34f, .27f, .25f));
            Primitive("Moon", PrimitiveType.Sphere, scenery, new Vector3(390, -80, 1050), Vector3.one * 90, moonMat);

            for (int i = 0; i < gates.Length; i++)
            {
                gates[i] = Node("Flight corridor marker", root);
                foreach (int side in new[] { -1, 1 })
                {
                    Box("Lower beacon", gates[i], new Vector3(side * 9, -5.5f, 0), new Vector3(.18f, .8f, .18f), dim);
                    Box("Upper beacon", gates[i], new Vector3(side * 9, 5.5f, 0), new Vector3(.18f, .8f, .18f), dim);
                }
            }
            station = Node("Delivery station", root);
            Box("Station spine", station, Vector3.zero, new Vector3(12, 3, 8), edge);
            foreach (int side in new[] { -1, 1 })
            {
                Box("Solar panel", station, new Vector3(side * 17, 0, 0), new Vector3(18, .3f, 11), planetMat);
                Box("Dock guide", station, new Vector3(side * 7, 1, -6), new Vector3(.4f, 10, .4f), accent);
            }
            Box("Dock header", station, new Vector3(0, 6, -6), new Vector3(14, .4f, .4f), accent);
            station.gameObject.SetActive(false);

            var source = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            asteroidMesh = Object.Instantiate(source.GetComponent<MeshFilter>().sharedMesh);
            asteroidMesh.name = "Irregular asteroid";
            var vertices = asteroidMesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                float noise = Mathf.PerlinNoise(v.x * 7 + v.z * 3 + 15, v.y * 7 + 22);
                vertices[i] = v * (.72f + noise * .42f);
            }
            asteroidMesh.vertices = vertices;
            asteroidMesh.RecalculateNormals(); asteroidMesh.RecalculateBounds();
            Object.Destroy(source);
        }

        public GameObject CreateObject(RouteObject item, Transform root)
        {
            Transform t = Primitive(item.IsCargo ? "Cargo " + (item.CargoId + 1) : "Asteroid",
                item.IsCargo ? PrimitiveType.Cube : PrimitiveType.Sphere, root, Vector3.zero,
                Vector3.one * item.Radius * (item.IsCargo ? 1.15f : 2), item.IsCargo ? cargo : rock);
            if (item.IsCargo)
            {
                foreach (float z in new[] { -.52f, .52f })
                    Box("Container band", t, new Vector3(0, 0, z), new Vector3(1.12f, 1.12f, .06f), accent);
            }
            else t.GetComponent<MeshFilter>().sharedMesh = asteroidMesh;
            t.gameObject.SetActive(false);
            return t.gameObject;
        }

        public void ShowProjectiles(IReadOnlyList<FlightSimulation.Projectile> shots)
        {
            while (projectileViews.Count < shots.Count)
                projectileViews.Add(Box("Plasma bolt", projectileRoot, Vector3.zero, new Vector3(.12f, .12f, .8f), accent));

            for (int i = 0; i < projectileViews.Count; i++)
            {
                var view = projectileViews[i];
                view.gameObject.SetActive(i < shots.Count);
                if (i < shots.Count)
                    view.SetPositionAndRotation(shots[i].Position, Quaternion.FromToRotation(Vector3.forward, shots[i].Direction));
            }
        }

        public void UpdateView(Vector2 ship, double elapsed, double duration, Vector2 look, float pitch, float roll)
        {
            rig.position = new Vector3(ship.x, ship.y, 0);
            rig.rotation = VrMode ? Quaternion.identity : Quaternion.Euler(pitch * .3f, 0, roll * .3f);
            if (!VrMode) Camera.transform.localRotation = Quaternion.Euler(-look.y, look.x, 0);
            scenery.position = new Vector3(ship.x * .96f, ship.y * .96f, 0);
            for (int i = 0; i < gates.Length; i++)
                gates[i].position = new Vector3(0, 0, 20 + Mathf.Repeat(i * 35 - (float)(elapsed * Mission.Speed), 420));
            station.gameObject.SetActive(elapsed > duration - 30);
            station.position = new Vector3(0, 0, 60 + (float)(duration - elapsed) * Mission.Speed);
        }

        private static Transform Node(string name, Transform parent)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false); return t;
        }

        private static Transform Box(string name, Transform parent, Vector3 position, Vector3 size, Material material)
            => Primitive(name, PrimitiveType.Cube, parent, position, size, material);

        private static Transform Primitive(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = name;
            obj.transform.SetParent(parent, false); obj.transform.localPosition = position; obj.transform.localScale = size;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            var collider = obj.GetComponent<Collider>();
            if (collider) Object.Destroy(collider);
            return obj.transform;
        }

        private static Material Material(string name, Color color, bool unlit = false)
        {
            var m = new Material(Shader.Find(unlit ? "Unlit/Color" : "Standard")) { name = name, color = color };
            if (!unlit) { m.SetFloat("_Metallic", .18f); m.SetFloat("_Glossiness", .23f); }
            return m;
        }
    }
}
