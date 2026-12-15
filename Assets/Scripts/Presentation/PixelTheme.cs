using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OrbitalCourier
{
    // Пиксельные рисунки созданы для игры без сторонних наборов спрайтов и ресурсов Terraria
    public sealed class PixelTheme : MonoBehaviour
    {
        public static readonly Color Ink = Hex("101426"), PanelColor = Hex("293452"), Edge = Hex("7185b5");
        public static readonly Color Cream = Hex("fff0c5"), Gold = Hex("f5ca75"), Muted = Hex("a0b5d4");
        public static readonly Color Mint = Hex("8fe0bc");
        private readonly List<Object> owned = new();
        public Sprite Frame { get; private set; }
        public Sprite ArmorPlate { get; private set; }
        public Sprite DamagedArmorPlate { get; private set; }
        public Sprite Crate { get; private set; }
        public Sprite Star { get; private set; }
        public Sprite Landscape { get; private set; }

        public void Initialize()
        {
            var t = Texture(16, 16);
            for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
            {
                int edge = Mathf.Min(x, y, 15 - x, 15 - y);
                Color c = edge == 0 ? Ink : edge == 1 ? Hex("7185b5") : edge == 2 ? Hex("404e75") : PanelColor;
                if (edge == 1 && (y == 1 || x == 14)) c = Hex("19223b");
                if (edge == 0 && (x == 0 || x == 15) && (y == 0 || y == 15)) c = Color.clear;
                t.SetPixel(x, y, c);
            }
            Frame = Sprite(t, new Vector4(4, 4, 4, 4));
            ArmorPlate = Drawing(new[] {
                "..oooooooo..", ".ohhhhhhhho.", "ohbbbbbbbbso", "ohblbggblbso", "ohbbbggbbbso",
                "ohbbbggbbbso", "ohblbggblbso", "osbbbbbbbbso", ".osssssssso.", "..oooooooo.." },
                new Dictionary<char, Color> { ['o'] = Ink, ['h'] = Hex("c5e0eb"), ['b'] = Hex("527b91"),
                    ['s'] = Hex("30465e"), ['l'] = Hex("a0b5c5"), ['g'] = Mint });
            DamagedArmorPlate = Drawing(new[] {
                "..oooooooo..", ".osssssssso.", "osbbbbobbbso", "osblbooblbso", "osbbboabbbso",
                "osbbbobbbbso", "osbloooblbso", "osbbbboabbso", ".osssssssso.", "..oooooooo.." },
                new Dictionary<char, Color> { ['o'] = Ink, ['s'] = Hex("39445b"), ['b'] = Hex("283146"),
                    ['l'] = Hex("526078"), ['a'] = Hex("9a644b") });
            Crate = Drawing(new[] { "oooooooo", "oggggggo", "ogyygygo", "oggggggo", "ogyygygo", "ogyygygo", "oggggggo", "oooooooo" },
                new Dictionary<char, Color> { ['o'] = Ink, ['g'] = Hex("bd8953"), ['y'] = Gold });
            Star = Drawing(new[] { "...g...", "...g...", "..ggg..", "gggcggg", "..ggg..", "...g...", "...g..." },
                new Dictionary<char, Color> { ['g'] = Gold, ['c'] = Cream });
            Landscape = SpaceArt();
        }

        public RectTransform Box(Transform parent, string name, Vector2 position, Vector2 size, Color? tint = null)
        {
            var r = Rect(parent, name, position, size);
            var i = r.gameObject.AddComponent<Image>(); i.sprite = Frame; i.type = Image.Type.Sliced;
            i.pixelsPerUnitMultiplier = .25f; i.color = tint ?? Color.white; i.raycastTarget = false;
            return r;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var obj = new GameObject(name, typeof(RectTransform)); obj.transform.SetParent(parent, false);
            var r = obj.GetComponent<RectTransform>(); r.anchorMin = r.anchorMax = new Vector2(0, 1);
            r.pivot = new Vector2(0, 1); r.anchoredPosition = position; r.sizeDelta = size; return r;
        }

        public static Image Picture(Transform parent, Sprite sprite, Vector2 position, Vector2 size, Color? tint = null)
        {
            var r = Rect(parent, "Pixel art", position, size); var i = r.gameObject.AddComponent<Image>();
            i.sprite = sprite; i.color = tint ?? Color.white; i.raycastTarget = false; return i;
        }

        private Texture2D Texture(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels(new Color[w * h]); owned.Add(t); return t;
        }

        private Sprite Sprite(Texture2D t, Vector4 border = default)
        {
            t.Apply(); var s = UnityEngine.Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect, border);
            owned.Add(s); return s;
        }

        private Sprite Drawing(string[] rows, Dictionary<char, Color> palette)
        {
            var t = Texture(rows[0].Length, rows.Length);
            for (int y = 0; y < rows.Length; y++) for (int x = 0; x < rows[y].Length; x++)
                if (palette.TryGetValue(rows[y][x], out var c)) t.SetPixel(x, rows.Length - y - 1, c);
            return Sprite(t);
        }

        private Sprite SpaceArt()
        {
            var t = Texture(120, 84); var random = new System.Random(7);
            void Fill(int x, int y, int w, int h, Color c)
            { for (int iy = y; iy < y + h; iy++) for (int ix = x; ix < x + w; ix++) if (ix >= 0 && ix < 120 && iy >= 0 && iy < 84) t.SetPixel(ix, iy, c); }
            Fill(0, 0, 120, 84, Hex("141c35"));
            for (int i = 0; i < 75; i++) Fill(random.Next(120), random.Next(84), 1, 1, i % 4 == 0 ? Cream : Hex("4b6385"));
            // Полосатая луна со ступенчатым контуром
            for (int y = 14; y < 78; y++) for (int x = 49; x < 113; x++)
            {
                int dx = x - 81, dy = y - 46;
                if (dx * dx + dy * dy > 30 * 30) continue;
                Color c = dx + dy > 18 ? Hex("527b9a") : Hex("91bec1");
                if ((y / 5 + x / 13) % 5 == 0) c = dx + dy > 18 ? Hex("416580") : Hex("71a4b3");
                if ((dx + 11) * (dx + 11) + (dy - 8) * (dy - 8) < 36) c = Hex("628d9e");
                t.SetPixel(x, y, c);
            }
            // Орбитальный след и грузовой буксир нарисованы на одной пиксельной сетке
            for (int x = 8; x < 111; x++)
            {
                int y = 20 + x / 5;
                if ((x / 3) % 2 == 0) Fill(x, y, 1, 1, Hex("d6b77c"));
            }
            Fill(26, 33, 21, 11, Ink); Fill(30, 30, 8, 17, Ink);
            Fill(27, 34, 18, 9, Hex("cfb997")); Fill(31, 31, 5, 15, Hex("e4d4b0"));
            Fill(37, 36, 7, 5, Hex("3f637e")); Fill(38, 39, 5, 2, Mint);
            Fill(24, 35, 4, 7, Hex("7c879d")); Fill(18, 36, 6, 5, Hex("ee9771")); Fill(14, 37, 8, 3, Gold);
            Fill(30, 45, 6, 2, Hex("ef7286")); Fill(30, 30, 6, 2, Hex("ef7286"));
            Fill(13, 12, 8, 8, Ink); Fill(14, 13, 6, 6, Gold); Fill(17, 13, 1, 6, Hex("986143"));
            Fill(100, 66, 9, 3, Gold); Fill(103, 63, 3, 9, Gold); Fill(104, 66, 1, 3, Cream);
            return Sprite(t);
        }

        public static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#" + hex, out var c); return c; }
        private void OnDestroy() { foreach (var item in owned) if (item) Destroy(item); }
    }
}
