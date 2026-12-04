using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dungeon
{
    // Pixel-art pieces for the interface, drawn in code: stone buttons, brick panels, bronze frames, torches.
    // Light-grey art is tinted by the Image colour, so one sprite serves every button colour.
    public static class UiArt
    {
        static Sprite button, frame, bricks;
        static Sprite[] torch;

        public static Sprite Button => button ? button : button = MakeButton();
        public static Sprite Frame => frame ? frame : frame = MakeFrame();
        public static Sprite Bricks => bricks ? bricks : bricks = MakeBricks();
        public static Sprite[] Torch => torch != null && torch[0] ? torch : torch = MakeTorch();

        static Sprite glow;

        // Soft round light, white: tint it.
        public static Sprite Glow => glow ? glow : glow = Make(64, 64, (x, y) =>
        {
            var d = Mathf.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f)) / 32f;
            return new Color(1, 1, 1, Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d));
        }, Vector4.zero);

        static float Hash(int x, int y)
        {
            unchecked
            {
                var h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        static Sprite Make(int w, int h, Func<int, int, Color> px, Vector4 border, TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = wrap };
            var data = new Color[w * h];
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++)
                    data[y * w + x] = px(x, y);
            tex.SetPixels(data);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        static Color Grey(float v, float a = 1f) => new(v, v, v, a);

        // A carved stone block: dark outline, light top-left bevel, dark bottom-right, an inner groove and four rivets.
        static Sprite MakeButton()
        {
            const int s = 48;
            return Make(s, s, (x, y) =>
            {
                int top = s - 1 - y, left = x, bottom = y, right = s - 1 - x;
                var edge = Mathf.Min(Mathf.Min(top, left), Mathf.Min(bottom, right));
                foreach (var (cx, cy) in new[] { (7, 7), (s - 8, 7), (7, s - 8), (s - 8, s - 8) })
                {
                    var d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d <= 1.6f) return Grey(x < cx || y > cy ? 1f : 0.85f);
                    if (d <= 2.6f) return Grey(0.3f);
                }
                if (edge == 0) return new Color(0.1f, 0.08f, 0.07f);
                if (edge <= 3) return Grey(top == edge || left == edge ? 1f : 0.5f);
                if (edge == 4) return Grey(0.6f);
                return Grey(0.78f + 0.12f * Hash(x / 2, y / 2));
            }, new Vector4(12, 12, 12, 12));
        }

        // A bronze frame with corner studs; the centre is empty so the panel under it shows through.
        static Sprite MakeFrame()
        {
            const int s = 64;
            var bronzeLight = new Color(1f, 0.82f, 0.48f);
            var bronze = new Color(0.72f, 0.5f, 0.24f);
            var bronzeDark = new Color(0.32f, 0.2f, 0.09f);
            return Make(s, s, (x, y) =>
            {
                int top = s - 1 - y, left = x, bottom = y, right = s - 1 - x;
                var edge = Mathf.Min(Mathf.Min(top, left), Mathf.Min(bottom, right));
                foreach (var (cx, cy) in new[] { (8, 8), (s - 9, 8), (8, s - 9), (s - 9, s - 9) })
                {
                    var d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d <= 3f) return x < cx && y > cy ? bronzeLight : bronze;
                    if (d <= 4.2f) return bronzeDark;
                }
                if (edge == 0) return new Color(0.06f, 0.04f, 0.03f);
                if (edge <= 1) return bronzeLight;
                if (edge <= 4) return Color.Lerp(bronze, bronzeLight, Hash(x, y) * 0.35f);
                if (edge == 5) return bronzeDark;
                if (edge <= 7) return new Color(0, 0, 0, 0.45f - (edge - 6) * 0.2f);
                return Color.clear;
            }, new Vector4(16, 16, 16, 16));
        }

        // Dungeon wall: rows of bricks with mortar, each brick a little lighter or darker.
        static Sprite MakeBricks()
        {
            const int s = 64;
            return Make(s, s, (x, y) =>
            {
                var row = y / 16;
                var bx = (x + (row % 2) * 16) / 32;
                var inRow = y % 16;
                var inBrick = (x + (row % 2) * 16) % 32;
                if (inRow == 0 || inBrick == 0) return Grey(0.55f);
                if (inRow == 15 || inBrick == 31) return Grey(0.72f);
                return Grey(0.8f + 0.12f * Hash(bx, row) + 0.06f * Hash(x / 2, y / 2));
            }, Vector4.zero, TextureWrapMode.Repeat);
        }

        // An iron wall bracket with a burning torch, three flame shapes to flicker between.
        static Sprite[] MakeTorch()
        {
            var frames = new Sprite[3];
            for (var f = 0; f < 3; f++)
            {
                var sway = f - 1;
                var tall = 11 + f % 2 * 2;
                frames[f] = Make(16, 32, (x, y) =>
                {
                    if (y <= 3 && x >= 4 && x <= 11) return new Color(0.25f, 0.25f, 0.28f);            // bracket
                    if (y >= 4 && y <= 15 && x >= 7 && x <= 8) return new Color(0.45f, 0.28f, 0.14f);  // handle
                    if (y >= 14 && y <= 16 && x >= 5 && x <= 10) return new Color(0.3f, 0.3f, 0.33f);  // cup
                    var fy = y - 17;
                    if (fy < 0 || fy > tall) return Color.clear;
                    var t = fy / (float)tall;
                    var half = 3.6f * Mathf.Sin(Mathf.PI * (0.15f + 0.85f * (1f - t)) * 0.9f) * (1f - t * 0.6f);
                    var cx = 7.5f + sway * t * 1.5f;
                    var dx = Mathf.Abs(x - cx);
                    if (dx > half) return Color.clear;
                    var core = dx < half * 0.45f && t < 0.6f;
                    return core ? new Color(1f, 0.95f, 0.6f) : t > 0.7f ? new Color(0.95f, 0.3f, 0.08f) : new Color(1f, 0.6f, 0.12f);
                }, Vector4.zero);
            }
            return frames;
        }
    }

    // Flickers a UI torch: swaps flame frames and breathes its glow, also while the game is paused.
    public class TorchFlicker : MonoBehaviour
    {
        public Image glow;
        Image img;
        float seed;

        void Awake()
        {
            img = GetComponent<Image>();
            seed = UnityEngine.Random.value * 10f;
        }

        void Update()
        {
            var t = Time.unscaledTime + seed;
            img.sprite = UiArt.Torch[(int)(t * 8f) % 3];
            if (glow) glow.color = new Color(1f, 0.55f, 0.15f, 0.16f + 0.07f * Mathf.Sin(t * 9f) + 0.04f * Mathf.Sin(t * 23f));
        }
    }
}
