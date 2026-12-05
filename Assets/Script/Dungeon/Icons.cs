using System.Collections.Generic;
using UnityEngine;

namespace Dungeon
{
    // Small pixel icons for the top bar, the help page and the tutorial arrow, drawn in code (12x12 texels).
    public static class Icons
    {
        static readonly Dictionary<string, Sprite> cache = new();

        static readonly Dictionary<char, Color> Pal = new()
        {
            ['k'] = new Color(0.1f, 0.07f, 0.06f), ['y'] = new Color(1f, 0.8f, 0.25f), ['Y'] = new Color(1f, 0.95f, 0.65f), ['o'] = new Color(0.7f, 0.45f, 0.1f),
            ['w'] = new Color(0.95f, 0.93f, 0.88f), ['g'] = new Color(0.6f, 0.6f, 0.66f), ['d'] = new Color(0.32f, 0.32f, 0.38f), ['r'] = new Color(0.85f, 0.15f, 0.12f),
            ['p'] = new Color(0.62f, 0.32f, 0.95f), ['P'] = new Color(0.88f, 0.7f, 1f), ['b'] = new Color(0.5f, 0.3f, 0.15f), ['B'] = new Color(0.72f, 0.47f, 0.22f),
            ['s'] = new Color(0.95f, 0.8f, 0.45f), ['c'] = new Color(0.55f, 0.78f, 1f),
        };

        static readonly Dictionary<string, string[]> Art = new()
        {
            ["skull"] = new[]
            {
                "...kkkkkk...", "..kwwwwwwk..", ".kwwwwwwwwk.", ".kwwwwwwwwk.", ".kwkkwwkkwk.", ".kwkkwwkkwk.",
                ".kwwwkkwwwk.", "..kwwwwwwk..", "..kwkwkwkk..", "..kkkkkkkk..", "............", "............",
            },
            ["hourglass"] = new[]
            {
                "kkkkkkkkkkkk", "kBBBBBBBBBBk", ".kssssssssk.", "..kssssssk..", "...kssssk...", "....kssk....",
                "....kwwk....", "...kwwswk...", "..kwwsswwk..", ".kwsssssswk.", "kBBBBBBBBBBk", "kkkkkkkkkkkk",
            },
            ["star"] = new[]
            {
                ".....kk.....", "....kyyk....", "....kyyk....", "kkkkkyykkkkk", "kyyyyYYyyyyk", ".kyyyYyyyyk.",
                "..kyyyyyyk..", "..kyyyyyyk..", ".kyyykkyyyk.", ".kyyk..kyyk.", ".kyk....kyk.", ".kk......kk.",
            },
            ["chest"] = new[]
            {
                "............", "..kkkkkkkk..", ".kBBBBBBBBk.", "kBbbbbbbbbBk", "kkkkkkkkkkkk", "kbbbyyyybbbk",
                "kbbbykkybbbk", "kBBByyyyBBBk", "kbbbbyybbbbk", "kbbbbbbbbbbk", "kkkkkkkkkkkk", "............",
            },
            ["scroll"] = new[]
            {
                "............", ".kkkkkkkkkk.", "kwwwwwwwwwwk", "kwkkwwkkkwwk", "kwwwwwwwwwwk", "kwkkkkwkkwwk",
                "kwwwwwwwwwwk", ".kkkwwkkkkk.", "...kwk......", "...kk.......", "............", "............",
            },
            ["bag"] = new[]
            {
                "....kkkk....", ".....kk.....", "....kBBk....", "...kbbbbk...", "..kbbBBbbk..", ".kbbBbbbbbk.",
                ".kbBbbyybbk.", "kbbbbyyybbbk", "kbbbbbyybbbk", "kbbbbbbbbbbk", ".kbbbbbbbbk.", "..kkkkkkkk..",
            },
            ["sword"] = new[]
            {
                "..........kk", ".........kwk", "........kwk.", ".......kwk..", "..k...kwk...", "..kk.kwk....",
                "...kkwk.....", "....kkk.....", "...kbkkk....", "..kbk..kk...", ".kbk........", ".kk.........",
            },
            ["cards"] = new[]
            {
                "..kkkkkk....", "..kwwwwk....", "kkkkkkwk....", "kwwwwkwkkk..", "kwrrwkwk....", "kwrrwkwk....",
                "kwwwwkkk....", "kwwwwk......", "kkkkkk......", "............", "............", "............",
            },
        };

        public static Sprite Get(string id)
        {
            if (cache.TryGetValue(id, out var s) && s) return s;
            Texture2D tex;
            if (Art.TryGetValue(id, out var rows)) tex = FromArt(rows);
            else tex = id switch
            {
                "coin" => Draw((x, y) => Disc(x, y, 5.6f) ? (Disc(x, y, 4.6f) ? (Ring(x, y, 3f, 3.8f) ? Pal['o'] : x + y < 9 ? Pal['Y'] : Pal['y']) : Pal['k']) : Color.clear),
                "sun" => Draw((x, y) => Disc(x, y, 3.6f) ? (Disc(x, y, 2.8f) ? Pal['y'] : Pal['o']) : Ray(x, y) ? Pal['y'] : Color.clear),
                "moon" => Draw((x, y) => Disc(x, y, 5.2f) && !(Dist(x, y, 8.2f, 7.4f) < 4.4f) ? (Disc(x, y, 4.4f) ? Pal['w'] : Pal['g']) : Color.clear),
                "seal" => Draw((x, y) => Disc(x, y, 5.6f) ? (Ring(x, y, 4f, 5f) || x == 5 && y > 2 && y < 9 || y == 6 && x > 2 && x < 9 || (x == 3 || x == 8) && y == 4 ? Pal['P'] : Pal['p']) : Color.clear),
                "orb" => Draw((x, y) => Disc(x, y, 5.4f) ? (Dist(x, y, 4f, 7.5f) < 1.5f ? Pal['P'] : Disc(x, y, 4.4f) ? Pal['p'] : Pal['k']) : Color.clear),
                "cage" => Draw((x, y) => y == 0 || y == 1 || y == 9 || (y < 9 && x is 1 or 4 or 7 or 10) ? Pal['g'] : y == 10 && x is 5 or 6 || y == 11 && x is 4 or 7 ? Pal['d'] : Color.clear),
                "map" => Draw((x, y) => x is 0 or 11 || y is 1 or 10 ? (y is 0 or 11 ? Color.clear : Pal['b']) : (y > 1 && y < 10 && (x - 1 + y) % 4 == 0 && x > 1 && x < 10 ? Pal['r'] : y > 0 && y < 11 ? Pal['s'] : Color.clear)),
                "egg" => Draw((x, y) => Dist(x * 1.15f - 0.8f, y, 5.5f, 5f) < 5f ? (Dist(x * 1.15f - 0.8f, y, 5.5f, 5f) < 4.1f ? (x + y % 3 == 7 ? Pal['c'] : Pal['w']) : Pal['k']) : Color.clear),
                "arrow" => Draw((x, y) => (y >= 5 && x >= 4 && x <= 7) || (y < 6 && Mathf.Abs(x - 5.5f) <= y) ? (y >= 5 && (x == 4 || x == 7) || y < 6 && Mathf.Abs(x - 5.5f) > y - 1 ? Pal['k'] : Pal['y']) : Color.clear),
                _ => Draw((x, y) => Color.clear),
            };
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            cache[id] = s;
            return s;
        }

        static float Dist(float x, float y, float cx, float cy) => Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
        static bool Disc(int x, int y, float r) => Dist(x, y, 5.5f, 5.5f) <= r;
        static bool Ring(int x, int y, float a, float b) { var d = Dist(x, y, 5.5f, 5.5f); return d >= a && d <= b; }
        static bool Ray(int x, int y) => Dist(x, y, 5.5f, 5.5f) is > 4.4f and < 5.9f && (x is 5 or 6 || y is 5 or 6 || x == y || x == 11 - y);

        static Texture2D Draw(System.Func<int, int, Color> f)
        {
            var tex = New(12, 12);
            for (var y = 0; y < 12; y++)
                for (var x = 0; x < 12; x++)
                    tex.SetPixel(x, y, f(x, y));
            tex.Apply();
            return tex;
        }

        // Rows are written top to bottom, like the picture looks.
        static Texture2D FromArt(string[] rows)
        {
            var tex = New(12, 12);
            for (var r = 0; r < 12; r++)
                for (var x = 0; x < 12; x++)
                {
                    var ch = r < rows.Length && x < rows[r].Length ? rows[r][x] : '.';
                    tex.SetPixel(x, 11 - r, Pal.TryGetValue(ch, out var c) ? c : Color.clear);
                }
            tex.Apply();
            return tex;
        }

        static Texture2D New(int w, int h) => new(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
    }
}
