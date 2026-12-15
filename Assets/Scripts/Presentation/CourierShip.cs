using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OrbitalCourier
{
    // Корабль целиком построен вокруг места пилота, нос направлен вдоль положительной оси Z
    // Стенки кабины имеют толщину и видны по обе стороны окон
    public sealed class CourierShip : MonoBehaviour
    {
        private readonly List<Object> assets = new();
        private Material hull, trim, dark, light, amber, glass, upholstery;

        public static void Build(Transform parent)
        {
            var ship = new GameObject("Courier ship").AddComponent<CourierShip>();
            ship.transform.SetParent(parent, false);
            ship.Construct();
        }

        private void Construct()
        {
            hull = Surface("Blue grey armour", new Color(.24f, .34f, .42f));
            trim = Surface("Ivory panels", new Color(.68f, .72f, .66f));
            dark = Surface("Cabin graphite", new Color(.075f, .11f, .15f));
            upholstery = Surface("Seat fabric", new Color(.19f, .26f, .29f));
            light = Surface("Mint instruments", new Color(.25f, .88f, .72f), true);
            amber = Surface("Amber markings", new Color(.95f, .56f, .16f), true);
            // Явная ссылка на шейдер сохраняет прозрачность стёкол в сборке игры
            glass = new Material(Resources.Load<Shader>("Shaders/CockpitGlass"))
                { name = "Canopy glass", color = new Color(.18f, .43f, .51f, .045f) };
            assets.Add(glass);

            // Замкнутая нижняя часть корпуса включает нос и корму
            Loft("Lower fuselage", hull,
                new Vector4(-5.8f, 1.5f, -1.9f, -.65f),
                new Vector4(-2.3f, 2.25f, -2.05f, -1.32f),
                new Vector4(2.8f, 2.05f, -1.65f, -1.32f),
                new Vector4(5.2f, .85f, -1.35f, -.95f));
            Loft("Cargo compartment", hull,
                new Vector4(-5.65f, 1.45f, -1.2f, .65f),
                new Vector4(-4.8f, 1.85f, -1.2f, 1.2f),
                new Vector4(-2.2f, 2.1f, -1.2f, 1.65f));
            Box("Nose stripe", new Vector3(0, -1.1f, 4), new Vector3(.36f, .06f, 2.4f), trim)
                .localRotation = Quaternion.Euler(-8.8f, 0, 0);
            Box("Nose bumper", new Vector3(0, -1.1f, 5.22f), new Vector3(1.15f, .24f, .14f), dark);
            foreach (int side in new[] { -1, 1 }) BuildSide(side);
            BuildCabin();
        }

        private void BuildSide(int side)
        {
            // Крылья с четырьмя вершинами в плане замкнуты верхними, нижними и боковыми гранями
            var plan = new[] { new Vector2(1.8f, 1.3f), new Vector2(4.4f, -2.4f),
                new Vector2(4.15f, -4.9f), new Vector2(1.8f, -3.6f) };
            for (int i = 0; i < plan.Length; i++) plan[i].x *= side;
            if (side < 0) System.Array.Reverse(plan);
            Extrude("Swept wing", plan, -1.38f, -1.12f, hull);
            Box("Wingtip marker", new Vector3(side * 4.22f, -1.06f, -2.65f), new Vector3(.12f, .08f, .48f), side < 0 ? amber : light);
            Box("Wing reinforcement", new Vector3(side * 2.7f, -1.08f, -2.8f), new Vector3(.17f, .12f, 3.2f), trim);
            Loft("Engine housing", hull,
                new Vector4(-5.9f, .66f, -.8f, .8f),
                new Vector4(-5.4f, .8f, -.85f, .85f),
                new Vector4(-2.6f, .8f, -.85f, .85f),
                new Vector4(-1.8f, .48f, -.58f, .58f))
                .localPosition = new Vector3(side * 2.85f, -.45f, 0);
            Cylinder("Engine collar", new Vector3(side * 2.85f, -.45f, -5.85f), .65f, .3f, trim);
            Cylinder("Nozzle recess", new Vector3(side * 2.85f, -.45f, -6.03f), .53f, .12f, dark);
            Cylinder("Engine glow", new Vector3(side * 2.85f, -.45f, -6.11f), .37f, .04f, light);
            Cylinder("Nozzle core", new Vector3(side * 2.85f, -.45f, -6.14f), .16f, .04f, dark);
            for (int i = 0; i < 5; i++)
                Box("Engine cooling fin", new Vector3(side * 2.85f, .43f, -3 - i * .38f), new Vector3(1.05f, .08f, .12f), dark);
            Box("Cargo side panel", new Vector3(side * 2.02f, .05f, -3.05f), new Vector3(.12f, 1.25f, 1.4f), trim);
            for (int i = 0; i < 3; i++)
                Box("Cargo panel vent", new Vector3(side * 2.09f, .25f - i * .23f, -3.05f), new Vector3(.03f, .08f, .9f), dark);
        }

        private void BuildCabin()
        {
            Box("Cabin floor", new Vector3(0, -1.38f, .25f), new Vector3(4.2f, .18f, 5.1f), dark);
            Box("Ceiling", new Vector3(0, 1.72f, -.25f), new Vector3(4.3f, .18f, 4.1f), hull);
            Box("Ceiling inset", new Vector3(0, 1.61f, -.3f), new Vector3(2.2f, .06f, 3.2f), dark);
            Box("Rear bulkhead", new Vector3(0, .15f, -2.18f), new Vector3(4.2f, 3, .22f), hull);
            Box("Cargo door surround", new Vector3(0, .05f, -2.03f), new Vector3(1.7f, 2.6f, .12f), trim);
            Box("Cargo door", new Vector3(0, .05f, -1.94f), new Vector3(1.47f, 2.36f, .12f), dark);
            Box("Door seam", new Vector3(0, .05f, -1.87f), new Vector3(.025f, 2.3f, .02f), hull);
            Box("Door status", new Vector3(.9f, .35f, -2.02f), new Vector3(.12f, .2f, .04f), light);
            Box("Threshold", new Vector3(0, -1.23f, -1.78f), new Vector3(1.65f, .08f, .45f), amber);

            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 2.08f;
                Box("Side wall", new Vector3(x, -1.02f, .25f), new Vector3(.2f, .72f, 5.1f), hull);
                Box("Window sill", new Vector3(x, -.64f, .25f), new Vector3(.28f, .12f, 5.1f), trim);
                Box("Roof rail", new Vector3(x, 1.59f, -.25f), new Vector3(.22f, .18f, 4.1f), trim);
                foreach (float z in new[] { -2.05f, .2f })
                    Box("Canopy pillar", new Vector3(x, .48f, z), new Vector3(.16f, 2.25f, .14f), trim);
                Beam("Forward canopy pillar", new Vector3(x, -.66f, 2.75f), new Vector3(x, 1.59f, 1.8f), .16f, trim);
                Pane("Side glazing", new Vector3(x, -.59f, -2.05f), new Vector3(x, -.59f, 2.75f),
                    new Vector3(x, 1.55f, 1.8f), new Vector3(x, 1.55f, -2.05f));
                Box("Ceiling strip", new Vector3(side * 1.1f, 1.57f, -.2f), new Vector3(.07f, .03f, 2.8f), light);
                Box("Floor rail", new Vector3(side * 1.6f, -1.27f, .3f), new Vector3(.04f, .025f, 4.1f), light);
                Box("Side console", new Vector3(side * 1.77f, -.76f, .4f), new Vector3(.52f, .32f, 2.65f), dark);
                for (int i = 0; i < 7; i++)
                    Box("Console switch", new Vector3(side * 1.76f, -.59f, -.45f + i * .25f), new Vector3(.19f, .025f, .09f), i % 3 == 0 ? amber : light);
                Box("Seat armrest", new Vector3(side * .53f, -.65f, -.5f), new Vector3(.16f, .18f, .85f), dark);
                Box("Pedal", new Vector3(side * .28f, -1.18f, 1.1f), new Vector3(.3f, .1f, .48f), trim);
            }
            Box("Windscreen header", new Vector3(0, 1.58f, 1.8f), new Vector3(4.3f, .18f, .2f), trim);
            Box("Windscreen sill", new Vector3(0, -.66f, 2.75f), new Vector3(4.3f, .16f, .22f), trim);
            Box("Front apron", new Vector3(0, -1.03f, 2.76f), new Vector3(4.16f, .62f, .18f), hull);
            Pane("Front glazing", new Vector3(-2.08f, -.59f, 2.75f), new Vector3(2.08f, -.59f, 2.75f),
                new Vector3(2.08f, 1.55f, 1.8f), new Vector3(-2.08f, 1.55f, 1.8f));
            Box("Dashboard", new Vector3(0, -1.02f, 1.95f), new Vector3(3.95f, .58f, 1.5f), dark);
            // Козырёк частично перекрывает приборную панель по высоте
            // Выдвигаем его переднюю грань за плоскость панели на отметке Z = 1,2, чтобы поверхности не мерцали
            Box("Dashboard lip", new Vector3(0, -.72f, 1.22f), new Vector3(3.8f, .06f, .1f), trim);
            Box("Instrument light", new Vector3(0, -.68f, 1.33f), new Vector3(3.4f, .025f, .04f), light);
            for (int i = -1; i <= 1; i++)
            {
                var display = new GameObject("Navigation display").transform;
                display.SetParent(transform, false);
                display.localPosition = new Vector3(i * .95f, -.68f, 1.82f);
                display.localRotation = Quaternion.Euler(-14, 0, 0);
                Box("Display housing", Vector3.zero, new Vector3(.76f, .06f, .48f), hull).SetParent(display, false);
                // Наклон всех полосок совпадает с наклоном экрана
                // Между экраном и нижней гранью каждой полоски оставляем зазор в 0,014 единицы по всей её длине
                for (int bar = 0; bar < 4; bar++)
                    Box("Display bar", new Vector3(-.23f + bar * .15f, .05f, 0),
                        new Vector3(.07f, .012f, .12f + bar * .055f), i == 1 ? amber : light).SetParent(display, false);
            }
            Box("Seat base", new Vector3(0, -1.08f, -.48f), new Vector3(.85f, .36f, .85f), dark);
            Box("Seat cushion", new Vector3(0, -.86f, -.48f), new Vector3(.91f, .14f, .9f), upholstery);
            Box("Seat back", new Vector3(0, -.28f, -1.0f), new Vector3(.95f, 1.35f, .22f), upholstery);
            Box("Headrest", new Vector3(0, .48f, -1.0f), new Vector3(.55f, .34f, .24f), dark);
        }

        private Material Surface(string name, Color color, bool unlit = false)
        {
            var material = new Material(Shader.Find(unlit ? "Unlit/Color" : "Standard")) { name = name, color = color };
            if (!unlit) { material.SetFloat("_Metallic", .25f); material.SetFloat("_Glossiness", .2f); }
            assets.Add(material); return material;
        }

        private Transform Box(string name, Vector3 position, Vector3 size, Material material)
            => Primitive(name, PrimitiveType.Cube, position, size, material);

        private void Beam(string name, Vector3 start, Vector3 end, float width, Material material)
        {
            var beam = Box(name, (start + end) * .5f, new Vector3(width, Vector3.Distance(start, end), width), material);
            beam.localRotation = Quaternion.FromToRotation(Vector3.up, end - start);
        }

        private void Cylinder(string name, Vector3 position, float radius, float length, Material material)
        {
            var cylinder = Primitive(name, PrimitiveType.Cylinder, position, new Vector3(radius * 2, length * .5f, radius * 2), material);
            cylinder.localRotation = Quaternion.Euler(90, 0, 0);
        }

        private Transform Primitive(string name, PrimitiveType type, Vector3 position, Vector3 size, Material material)
        {
            var obj = GameObject.CreatePrimitive(type); obj.name = name;
            obj.transform.SetParent(transform, false); obj.transform.localPosition = position; obj.transform.localScale = size;
            obj.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(obj.GetComponent<Collider>());
            return obj.transform;
        }

        private void Pane(string name, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            Face(vertices, triangles, a, b, c, d);
            var t = MeshObject(name, vertices, triangles, glass);
            t.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            t.GetComponent<Renderer>().receiveShadows = false;
        }

        // Сечение задают продольная координата, половина ширины, нижняя и верхняя границы
        private Transform Loft(string name, Material material, params Vector4[] sections)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            var rings = new Vector3[sections.Length][];
            for (int i = 0; i < sections.Length; i++)
            {
                var s = sections[i]; float bevel = Mathf.Min(.22f, (s.w - s.z) * .25f);
                rings[i] = new[] { new Vector3(-s.y * .72f, s.z, s.x), new Vector3(s.y * .72f, s.z, s.x),
                    new Vector3(s.y, s.z + bevel, s.x), new Vector3(s.y, s.w - bevel, s.x),
                    new Vector3(s.y * .72f, s.w, s.x), new Vector3(-s.y * .72f, s.w, s.x),
                    new Vector3(-s.y, s.w - bevel, s.x), new Vector3(-s.y, s.z + bevel, s.x) };
            }
            for (int i = 0; i < rings.Length - 1; i++)
                for (int j = 0; j < 8; j++)
                    Face(vertices, triangles, rings[i][j], rings[i][(j + 1) % 8], rings[i + 1][(j + 1) % 8], rings[i + 1][j]);
            for (int j = 1; j < 7; j++)
            {
                Triangle(vertices, triangles, rings[0][0], rings[0][j + 1], rings[0][j]);
                Triangle(vertices, triangles, rings[^1][0], rings[^1][j], rings[^1][j + 1]);
            }
            return MeshObject(name, vertices, triangles, material);
        }

        private void Extrude(string name, Vector2[] plan, float bottom, float top, Material material)
        {
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            var low = new Vector3[plan.Length]; var high = new Vector3[plan.Length];
            for (int i = 0; i < plan.Length; i++)
            { low[i] = new Vector3(plan[i].x, bottom, plan[i].y); high[i] = new Vector3(plan[i].x, top, plan[i].y); }
            for (int i = 0; i < plan.Length; i++)
            { int next = (i + 1) % plan.Length; Face(vertices, triangles, low[i], low[next], high[next], high[i]); }
            for (int i = 1; i < plan.Length - 1; i++)
            { Triangle(vertices, triangles, high[0], high[i], high[i + 1]); Triangle(vertices, triangles, low[0], low[i + 1], low[i]); }
            MeshObject(name, vertices, triangles, material);
        }

        private Transform MeshObject(string name, List<Vector3> vertices, List<int> triangles, Material material)
        {
            var mesh = new Mesh { name = name }; mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); assets.Add(mesh);
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)); obj.transform.SetParent(transform, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh; obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }

        private static void Face(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        { Triangle(vertices, triangles, a, b, c); Triangle(vertices, triangles, a, c, d); }

        private static void Triangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        {
            int start = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
        }

        private void OnDestroy()
        { foreach (var asset in assets) if (asset) Destroy(asset); }
    }
}
